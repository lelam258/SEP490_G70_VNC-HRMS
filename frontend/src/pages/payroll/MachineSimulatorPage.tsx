import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import Alert from '../../components/ui/Alert';
import { useProcedureSessionHub } from '../../hooks/useProcedureSessionHub';
import { machineGatewayApi } from '../../services/procedureMachineApi';
import { isDepartmentInFacility } from '../../services/procedureSlipApi';
import {
  computeLiveElapsedSeconds,
  formatDigitalTimer,
  MACHINE_STATUS_LABELS,
  MACHINE_TYPE_LABELS,
  SESSION_STATUS_LABELS,
  type MachinePreCheckResult,
  type MachineStatus,
  type MachineType,
  type ProcedureExecutionSessionSync,
  type ProcedureMachineItem,
  type SessionStatus,
  type SimulatorDashboardResponse,
  type SimulatorQueuedSlip,
} from '../../types/procedureMachine';
import { formatDateOnly, normalize } from '../../utils/format';

interface SyncLogEntry {
  id: string;
  time: string;
  tag: string;
  message: string;
  tone: 'info' | 'success' | 'warn' | 'error';
}

function nowTimeStr(): string {
  const d = new Date();
  return d.toLocaleTimeString('vi-VN', { hour12: false });
}

function generateTelemetryValues(
  machine: ProcedureMachineItem,
  tickSeed: number
): Record<string, string> {
  const out: Record<string, string> = {};
  for (const field of machine.telemetryFields) {
    const min = field.min ?? 10;
    const max = field.max ?? 100;
    const mid = (min + max) / 2;
    const span = Math.max(1, (max - min) * 0.18);
    const wave = Math.sin(tickSeed * 0.7 + field.key.length * 1.3);
    const rawVal = Math.max(min, Math.min(max, mid + wave * span));
    const formatted = Number.isInteger(min) && Number.isInteger(max) && max - min > 20
      ? Math.round(rawVal).toString()
      : rawVal.toFixed(1);
    out[field.key] = `${formatted} ${field.unit}`.trim();
  }
  return out;
}

export default function MachineSimulatorPage() {
  const [dashboard, setDashboard] = useState<SimulatorDashboardResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [actionBusy, setActionBusy] = useState(false);

  const [facilityId, setFacilityId] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const [queueSearch, setQueueSearch] = useState('');

  const [selectedMachineId, setSelectedMachineId] = useState<string>('');
  const [operatorStaffCode, setOperatorStaffCode] = useState<string>('');
  const [bindTimeScale, setBindTimeScale] = useState<number>(60);
  const [preCheckResult, setPreCheckResult] = useState<MachinePreCheckResult | null>(null);

  const [abortOpen, setAbortOpen] = useState(false);
  const [abortReason, setAbortReason] = useState('');

  const [clockOffsetMs, setClockOffsetMs] = useState<number>(0);
  const [tick, setTick] = useState<number>(0);
  const [logs, setLogs] = useState<SyncLogEntry[]>([]);

  const pushLog = useCallback(
    (tag: string, message: string, tone: SyncLogEntry['tone'] = 'info') => {
      setLogs((prev) => [
        {
          id: `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
          time: nowTimeStr(),
          tag,
          message,
          tone,
        },
        ...prev.slice(0, 49),
      ]);
    },
    []
  );

  const loadDashboard = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    setError('');
    try {
      const data = await machineGatewayApi.getDashboard();
      const serverMs = Date.parse(
        data.serverNowUtc.endsWith('Z') ? data.serverNowUtc : `${data.serverNowUtc}Z`
      );
      if (!Number.isNaN(serverMs)) {
        setClockOffsetMs(serverMs - Date.now());
      }
      setDashboard(data);
      setSelectedMachineId((prev) => {
        if (prev && data.machines.some((m) => m.machineId === prev)) return prev;
        return data.machines[0]?.machineId || '';
      });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không tải được dữ liệu Trạm Giả Lập.');
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadDashboard(false);
  }, [loadDashboard]);

  // 500ms UI tick for smooth multi-machine digital timers & simulated telemetry oscillation
  useEffect(() => {
    const id = window.setInterval(() => {
      setTick((t) => t + 1);
    }, 500);
    return () => window.clearInterval(id);
  }, []);

  // SignalR real-time subscription in standalone simulator mode
  const hubStatus = useProcedureSessionHub({
    enabled: true,
    simulatorRoom: true,
    onSessionUpdated: (payload: ProcedureExecutionSessionSync) => {
      const serverMs = Date.parse(
        payload.serverNowUtc.endsWith('Z') ? payload.serverNowUtc : `${payload.serverNowUtc}Z`
      );
      if (!Number.isNaN(serverMs)) {
        setClockOffsetMs(serverMs - Date.now());
      }

      if (payload.eventType !== 'heartbeat' && payload.eventMessage) {
        pushLog('SIGNALR', payload.eventMessage, payload.eventType === 'aborted' ? 'warn' : 'success');
      }

      setDashboard((prev) => {
        if (!prev) return prev;
        const isTerminal =
          payload.sessionStatus === 'machine_completed' || payload.sessionStatus === 'aborted';
        const nextMachines = prev.machines.map((m) => {
          if (m.machineId !== payload.machineId) return m;
          return {
            ...m,
            runtimeState: isTerminal ? 'idle' : payload.sessionStatus,
            isOnline: true,
            lastHeartbeatAt: payload.lastHeartbeatAt ?? payload.serverNowUtc,
            activeSession: isTerminal ? null : payload,
          };
        });
        const nextQueue = isTerminal
          ? prev.verifiedQueue
          : prev.verifiedQueue.filter((q) => q.slipId !== payload.slipId);
        return { ...prev, machines: nextMachines, verifiedQueue: nextQueue };
      });

      if (payload.sessionStatus === 'aborted' || payload.sessionStatus === 'machine_completed') {
        void loadDashboard(true);
      }
    },
    onSlipChanged: (payload) => {
      pushLog(
        'HRMS',
        payload.message || `Phiếu cập nhật trạng thái: ${payload.status}`,
        'info'
      );
      void loadDashboard(true);
    },
  });

  // Periodic heartbeat every 12s for any machine currently running a session
  const dashboardRef = useRef(dashboard);
  dashboardRef.current = dashboard;
  const tickRef = useRef(tick);
  tickRef.current = tick;

  useEffect(() => {
    const id = window.setInterval(() => {
      const current = dashboardRef.current;
      if (!current) return;
      const runningMachines = current.machines.filter(
        (m) => m.machineApiKey && m.activeSession?.sessionStatus === 'running'
      );
      for (const m of runningMachines) {
        const telemetry = generateTelemetryValues(m, tickRef.current);
        void machineGatewayApi
          .heartbeat(m.machineApiKey!, {
            sessionId: m.activeSession!.sessionId,
            telemetryJson: JSON.stringify(telemetry),
          })
          .catch(() => {});
      }
    }, 12_000);
    return () => window.clearInterval(id);
  }, []);

  const filteredDepartments = useMemo(() => {
    if (!dashboard) return [];
    return facilityId
      ? dashboard.departments.filter((d) => isDepartmentInFacility(d, facilityId))
      : dashboard.departments;
  }, [dashboard, facilityId]);

  const visibleMachines = useMemo(() => {
    if (!dashboard) return [];
    return dashboard.machines.filter((m) => {
      if (facilityId && m.facilityId && m.facilityId !== facilityId) return false;
      if (departmentId && m.departmentId && m.departmentId !== departmentId) return false;
      return true;
    });
  }, [dashboard, facilityId, departmentId]);

  const selectedMachine = useMemo(
    () =>
      visibleMachines.find((m) => m.machineId === selectedMachineId) ||
      dashboard?.machines.find((m) => m.machineId === selectedMachineId) ||
      visibleMachines[0] ||
      null,
    [visibleMachines, dashboard, selectedMachineId]
  );

  const visibleQueue = useMemo(() => {
    if (!dashboard) return [];
    const q = normalize(queueSearch);
    return dashboard.verifiedQueue.filter((sl) => {
      if (facilityId && sl.facilityId && sl.facilityId !== facilityId) return false;
      if (departmentId && sl.departmentId && sl.departmentId !== departmentId) return false;
      if (q) {
        const hay = normalize(
          `${sl.slipNumber} ${sl.serviceName} ${sl.patientCode || ''} ${sl.performingStaffName || ''} ${sl.indicatingStaffName || ''}`
        );
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }, [dashboard, facilityId, departmentId, queueSearch]);

  // Keep track of crew info for the currently bound slip so operator staff code can be picked easily
  const boundQueueRef = useRef<Record<string, SimulatorQueuedSlip>>({});
  useEffect(() => {
    if (!dashboard) return;
    for (const sl of dashboard.verifiedQueue) {
      boundQueueRef.current[sl.slipId] = sl;
    }
  }, [dashboard]);

  const activeSession = selectedMachine?.activeSession || null;
  const boundSlipInfo = activeSession ? boundQueueRef.current[activeSession.slipId] : undefined;

  useEffect(() => {
    if (activeSession?.sessionStatus === 'ready' && boundSlipInfo?.performingStaffCode) {
      setOperatorStaffCode((prev) => prev || boundSlipInfo.performingStaffCode || '');
    }
  }, [activeSession?.sessionId, activeSession?.sessionStatus, boundSlipInfo]);

  const liveTelemetry = useMemo(() => {
    if (!selectedMachine || activeSession?.sessionStatus !== 'running') return null;
    return generateTelemetryValues(selectedMachine, tick);
  }, [selectedMachine, activeSession?.sessionStatus, tick]);

  async function runMachineAction(fn: () => Promise<void>) {
    setError('');
    setActionBusy(true);
    try {
      await fn();
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Thao tác máy thất bại.';
      setError(msg);
      pushLog('ERROR', msg, 'error');
    } finally {
      setActionBusy(false);
    }
  }

  async function handlePreCheck(slipId?: string) {
    if (!selectedMachine?.machineApiKey) return;
    await runMachineAction(async () => {
      const res = await machineGatewayApi.preCheck(selectedMachine.machineApiKey!, slipId);
      setPreCheckResult(res);
      pushLog(
        'PRE-CHECK',
        `${res.machineCode}: ${res.allPassed ? 'Tất cả kiểm tra ĐẠT' : 'Có hạng mục CHƯA ĐẠT'}`,
        res.allPassed ? 'success' : 'warn'
      );
    });
  }

  async function handleBindSlip(slip: SimulatorQueuedSlip) {
    if (!selectedMachine?.machineApiKey) return;
    await runMachineAction(async () => {
      const ses = await machineGatewayApi.bindSlip(selectedMachine.machineApiKey!, {
        slipId: slip.slipId,
        timeScale: bindTimeScale,
        isSimulated: true,
      });
      setOperatorStaffCode(slip.performingStaffCode || slip.crew[0]?.staffCode || '');
      setPreCheckResult(null);
      pushLog(
        'BIND',
        `Đã nạp ${slip.slipNumber} (${slip.serviceName}) vào ${selectedMachine.machineCode} (Tốc độ ${ses.timeScale}x)`,
        'success'
      );
      await loadDashboard(true);
    });
  }

  async function handleStart() {
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    if (!operatorStaffCode.trim()) {
      setError('Vui lòng chọn hoặc nhập Mã nhân viên trong kíp thực hiện trước khi bấm Bắt đầu.');
      return;
    }
    await runMachineAction(async () => {
      const ses = await machineGatewayApi.startSession(selectedMachine.machineApiKey!, {
        sessionId: activeSession.sessionId,
        operatorStaffCode: operatorStaffCode.trim().toUpperCase(),
        timeScale: bindTimeScale,
      });
      pushLog(
        'START',
        `${selectedMachine.machineCode} bắt đầu ca ${ses.slipNumber} (Vận hành: ${ses.operatorStaffName || operatorStaffCode})`,
        'success'
      );
    });
  }

  async function handlePause() {
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    await runMachineAction(async () => {
      await machineGatewayApi.pauseSession(selectedMachine.machineApiKey!, activeSession.sessionId);
      pushLog('PAUSE', `Đã tạm dừng ${selectedMachine.machineCode}`, 'warn');
    });
  }

  async function handleResume() {
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    await runMachineAction(async () => {
      await machineGatewayApi.resumeSession(selectedMachine.machineApiKey!, activeSession.sessionId);
      pushLog('RESUME', `Tiếp tục chạy ${selectedMachine.machineCode}`, 'info');
    });
  }

  async function handleChangeSpeed(scale: number) {
    setBindTimeScale(scale);
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    await runMachineAction(async () => {
      await machineGatewayApi.changeTimeScale(
        selectedMachine.machineApiKey!,
        activeSession.sessionId,
        scale
      );
      pushLog('SPEED', `${selectedMachine.machineCode} chuyển tốc độ mô phỏng sang ${scale}x`, 'info');
    });
  }

  async function handleComplete() {
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    await runMachineAction(async () => {
      const telemetry = generateTelemetryValues(selectedMachine, tick);
      const ses = await machineGatewayApi.completeSession(selectedMachine.machineApiKey!, {
        sessionId: activeSession.sessionId,
        telemetrySummaryJson: JSON.stringify(telemetry),
      });
      pushLog(
        'COMPLETE',
        `${selectedMachine.machineCode} hoàn tất ${ses.slipNumber} (${ses.actualDurationMinutes} phút, ${ses.actualStartTimeText}-${ses.actualEndTimeText}). Đã đồng bộ sang HRMS!`,
        'success'
      );
      await loadDashboard(true);
    });
  }

  async function handleAbortSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!selectedMachine?.machineApiKey || !activeSession) return;
    await runMachineAction(async () => {
      await machineGatewayApi.abortSession(selectedMachine.machineApiKey!, {
        sessionId: activeSession.sessionId,
        reason: abortReason.trim(),
      });
      setAbortOpen(false);
      setAbortReason('');
      pushLog('ABORT', `Dừng khẩn cấp ${selectedMachine.machineCode}: ${abortReason.trim()}`, 'error');
      await loadDashboard(true);
    });
  }

  const activeElapsedSec = activeSession
    ? computeLiveElapsedSeconds(activeSession, clockOffsetMs)
    : 0;
  const plannedSeconds = (activeSession?.plannedDurationMinutes || 30) * 60;
  const progressPct = activeSession
    ? Math.min(100, Math.round((activeElapsedSec / Math.max(60, plannedSeconds)) * 100))
    : 0;
  const isOvertime = activeSession ? activeElapsedSec > plannedSeconds : false;

  return (
    <div className="min-h-screen bg-slate-950 text-slate-100 p-4 md:p-6 space-y-5">
      {/* Top Console Header */}
      <header className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-slate-800 bg-slate-900/90 px-5 py-4">
        <div>
          <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-sky-400">
            <span>VNC-HRMS · PROCEDURE MACHINE SIMULATOR</span>
            <span className="rounded bg-amber-500/20 px-2 py-0.5 text-amber-300 border border-amber-500/40">
              CHẾ ĐỘ ĐỘC LẬP (X-Machine-Key)
            </span>
          </div>
          <h1 className="text-xl font-bold text-white mt-1">
            Trạm Điều Phối & Giả Lập Đa Máy Thủ Thuật
          </h1>
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <div
            className={`inline-flex items-center gap-2 rounded-full px-3 py-1 text-xs font-semibold border ${
              hubStatus === 'connected'
                ? 'bg-emerald-500/15 text-emerald-300 border-emerald-500/40'
                : hubStatus === 'reconnecting' || hubStatus === 'connecting'
                  ? 'bg-amber-500/15 text-amber-300 border-amber-500/40'
                  : 'bg-rose-500/15 text-rose-300 border-rose-500/40'
            }`}
          >
            <span
              className={`h-2 w-2 rounded-full ${
                hubStatus === 'connected'
                  ? 'bg-emerald-400 animate-pulse'
                  : hubStatus === 'reconnecting' || hubStatus === 'connecting'
                    ? 'bg-amber-400'
                    : 'bg-rose-400'
              }`}
            />
            SignalR:{' '}
            {hubStatus === 'connected'
              ? 'Đang đồng bộ trực tiếp'
              : hubStatus === 'reconnecting'
                ? 'Đang kết nối lại…'
                : hubStatus === 'connecting'
                  ? 'Đang kết nối…'
                  : 'Mất kết nối'}
          </div>

          <button
            type="button"
            onClick={() => void loadDashboard(false)}
            disabled={loading}
            className="rounded-lg border border-slate-700 bg-slate-800 px-3 py-1.5 text-xs font-medium text-slate-200 hover:bg-slate-700"
          >
            {loading ? 'Đang tải…' : '↻ Làm mới'}
          </button>
        </div>
      </header>

      {/* 3-level Cascading Filter Bar */}
      <div className="grid grid-cols-1 md:grid-cols-4 gap-3 rounded-xl border border-slate-800 bg-slate-900/70 p-3.5 text-xs">
        <label className="space-y-1">
          <span className="text-slate-400 font-medium">1. Cơ sở thực hiện</span>
          <select
            value={facilityId}
            onChange={(e) => {
              setFacilityId(e.target.value);
              setDepartmentId('');
            }}
            className="w-full h-9 rounded-lg border border-slate-700 bg-slate-950 px-2.5 text-slate-100"
          >
            <option value="">Tất cả cơ sở</option>
            {(dashboard?.facilities || []).map((f) => (
              <option key={f.facilityId} value={f.facilityId}>
                {f.name}
              </option>
            ))}
          </select>
        </label>

        <label className="space-y-1">
          <span className="text-slate-400 font-medium">2. Khoa chuyên môn</span>
          <select
            value={departmentId}
            onChange={(e) => setDepartmentId(e.target.value)}
            className="w-full h-9 rounded-lg border border-slate-700 bg-slate-950 px-2.5 text-slate-100"
          >
            <option value="">Tất cả khoa</option>
            {filteredDepartments.map((d) => (
              <option key={d.departmentId} value={d.departmentId}>
                {d.deptCode} - {d.name}
              </option>
            ))}
          </select>
        </label>

        <label className="space-y-1">
          <span className="text-slate-400 font-medium">3. Tìm phiếu / mã BN</span>
          <input
            type="search"
            placeholder="TT-2026..., BN001, tên dịch vụ..."
            value={queueSearch}
            onChange={(e) => setQueueSearch(e.target.value)}
            className="w-full h-9 rounded-lg border border-slate-700 bg-slate-950 px-3 text-slate-100"
          />
        </label>

        <div className="space-y-1">
          <span className="text-slate-400 font-medium block">Tốc độ mô phỏng (Demo)</span>
          <div className="flex gap-1.5">
            {[1, 10, 60].map((s) => (
              <button
                key={s}
                type="button"
                disabled={actionBusy}
                onClick={() => void handleChangeSpeed(s)}
                className={`flex-1 h-9 rounded-lg font-mono font-bold border transition ${
                  (activeSession?.timeScale ?? bindTimeScale) === s
                    ? 'bg-sky-600 border-sky-400 text-white'
                    : 'bg-slate-950 border-slate-700 text-slate-300 hover:bg-slate-800'
                }`}
              >
                {s}x
              </button>
            ))}
          </div>
        </div>
      </div>

      {error && <Alert>{error}</Alert>}

      {/* Multi-Machine Live Grid */}
      <section className="space-y-2">
        <div className="flex items-center justify-between text-xs text-slate-400">
          <span className="font-semibold uppercase tracking-wider">
            Danh sách máy thủ thuật ({visibleMachines.length} máy)
          </span>
          <span>Bấm vào máy bất kỳ để điều khiển phiên chạy</span>
        </div>

        {visibleMachines.length === 0 ? (
          <div className="rounded-xl border border-slate-800 bg-slate-900/60 p-6 text-center text-sm text-slate-400">
            Chưa có máy thủ thuật nào trong phạm vi lọc. Hãy vào màn hình{' '}
            <strong className="text-sky-400">Danh mục Máy thủ thuật</strong> trên HRMS để tạo máy mới.
          </div>
        ) : (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
            {visibleMachines.map((m) => {
              const isSelected = selectedMachine?.machineId === m.machineId;
              const ses = m.activeSession;
              const elapsed = ses ? computeLiveElapsedSeconds(ses, clockOffsetMs) : 0;
              const stateBadge =
                m.runtimeState === 'running'
                  ? 'bg-indigo-500/20 text-indigo-300 border-indigo-400/40'
                  : m.runtimeState === 'paused'
                    ? 'bg-amber-500/20 text-amber-300 border-amber-400/40'
                    : m.runtimeState === 'ready'
                      ? 'bg-sky-500/20 text-sky-300 border-sky-400/40'
                      : m.status === 'maintenance'
                        ? 'bg-orange-500/20 text-orange-300 border-orange-400/40'
                        : 'bg-emerald-500/15 text-emerald-300 border-emerald-500/30';

              return (
                <button
                  key={m.machineId}
                  type="button"
                  onClick={() => {
                    setSelectedMachineId(m.machineId);
                    setPreCheckResult(null);
                    setAbortOpen(false);
                  }}
                  className={`text-left rounded-xl border p-3.5 transition ${
                    isSelected
                      ? 'border-sky-400 bg-slate-800/90 ring-2 ring-sky-500/30'
                      : 'border-slate-800 bg-slate-900/80 hover:border-slate-600'
                  }`}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <div className="font-mono text-xs text-sky-400 font-bold">{m.machineCode}</div>
                      <div className="font-semibold text-sm text-white line-clamp-1">
                        {m.machineName}
                      </div>
                    </div>
                    <span className={`shrink-0 rounded px-2 py-0.5 text-[11px] font-semibold border ${stateBadge}`}>
                      {m.runtimeState === 'running'
                        ? '● RUNNING'
                        : m.runtimeState === 'paused'
                          ? '⏸ PAUSED'
                          : m.runtimeState === 'ready'
                            ? 'READY'
                            : m.status === 'maintenance'
                              ? 'BẢO TRÌ'
                              : 'IDLE'}
                    </span>
                  </div>

                  <div className="mt-1.5 text-[11px] text-slate-400 truncate">
                    {m.roomName || 'Chưa gắn phòng'} · {m.departmentName || 'Dùng chung'}
                  </div>

                  {ses ? (
                    <div className="mt-2.5 flex items-center justify-between rounded-lg bg-slate-950/80 px-2.5 py-1.5 border border-slate-800">
                      <span className="font-mono text-xs text-slate-200 truncate">{ses.slipNumber}</span>
                      <span className="font-mono text-sm font-bold text-emerald-400">
                        {formatDigitalTimer(elapsed)}
                      </span>
                    </div>
                  ) : (
                    <div className="mt-2.5 text-[11px] text-slate-500">
                      {m.isCalibrationExpired
                        ? '⚠ Hết hạn kiểm định'
                        : 'Sẵn sàng nạp ca thủ thuật'}
                    </div>
                  )}
                </button>
              );
            })}
          </div>
        )}
      </section>

      {/* Main 3-Column Console */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        {/* Left: Verified Slips Queue */}
        <div className="lg:col-span-4 rounded-xl border border-slate-800 bg-slate-900/80 p-4 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <h2 className="text-sm font-bold text-white">
              Hàng đợi ca đã duyệt ({visibleQueue.length})
            </h2>
            <span className="text-[11px] text-slate-400">Chỉ hiện ca dùng máy</span>
          </div>

          <div className="space-y-2.5 max-h-[540px] overflow-auto pr-1">
            {visibleQueue.length === 0 ? (
              <div className="rounded-lg border border-dashed border-slate-700 p-5 text-center text-xs text-slate-400">
                Chưa có phiếu <strong>Đã giao (verified)</strong> nào cần chạy máy trong hôm nay.
                Hãy duyệt 1 phiếu có dịch vụ <em>Bắt buộc / Tùy chọn máy</em> từ tài khoản Kế toán.
              </div>
            ) : (
              visibleQueue.map((sl) => {
                const machineBusy = !!selectedMachine?.activeSession;
                const machineInactive = selectedMachine?.status !== 'active';
                const supported =
                  !selectedMachine ||
                  selectedMachine.supportedServiceIds.length === 0 ||
                  selectedMachine.supportedServiceIds.includes(sl.serviceId);
                const isPreferred =
                  selectedMachine && sl.assignedMachineId === selectedMachine.machineId;

                return (
                  <div
                    key={sl.slipId}
                    className={`rounded-lg border p-3 space-y-1.5 text-xs ${
                      isPreferred
                        ? 'border-sky-500/60 bg-sky-950/30'
                        : 'border-slate-800 bg-slate-950/70'
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-1.5 flex-wrap">
                        <span className="font-mono font-bold text-sky-300">{sl.slipNumber}</span>
                        {sl.status === 'in_progress' ? (
                          <span className="rounded bg-emerald-500/20 px-1.5 py-0.5 text-[10px] font-semibold text-emerald-300 border border-emerald-500/40">
                            ✓ BS đã bấm Thực hiện
                          </span>
                        ) : (
                          <span className="rounded bg-amber-500/20 px-1.5 py-0.5 text-[10px] font-semibold text-amber-300 border border-amber-500/40">
                            ⏳ Chờ BS bấm Thực hiện
                          </span>
                        )}
                      </div>
                      <span className="rounded bg-slate-800 px-2 py-0.5 text-[11px] text-slate-300 shrink-0">
                        {sl.startTime && sl.endTime
                          ? `${sl.startTime} - ${sl.endTime}`
                          : formatDateOnly(sl.procedureDate)}
                      </span>
                    </div>

                    <div className="font-semibold text-slate-100">{sl.serviceName}</div>
                    <div className="text-[11px] text-slate-400">
                      {sl.departmentName || '—'} · {sl.facilityName || '—'}
                      {sl.patientCode ? ` · BN: ${sl.patientCode}` : ''}
                    </div>
                    <div className="text-[11px] text-slate-400">
                      CĐ: <span className="text-slate-200">{sl.indicatingStaffName || '—'}</span> | TH:{' '}
                      <span className="text-emerald-300">{sl.performingStaffName || '—'}</span>
                    </div>

                    <div className="pt-1 flex items-center justify-between gap-2">
                      {!supported ? (
                        <span className="text-[11px] text-amber-400">
                          Máy đang chọn không hỗ trợ dịch vụ này
                        </span>
                      ) : isPreferred ? (
                        <span className="text-[11px] text-sky-400 font-medium">
                          ★ Đã phân sẵn vào máy này
                        </span>
                      ) : (
                        <span className="text-[11px] text-slate-500">
                          Dự kiến: {sl.durationHours ? `${Math.round(sl.durationHours * 60)}p` : '30p'}
                        </span>
                      )}

                      <button
                        type="button"
                        disabled={!selectedMachine || machineBusy || machineInactive || !supported || actionBusy}
                        onClick={() => void handleBindSlip(sl)}
                        className="rounded-md bg-sky-600 px-2.5 py-1 text-xs font-semibold text-white hover:bg-sky-500 disabled:opacity-40"
                      >
                        Nạp vào máy
                      </button>
                    </div>
                  </div>
                );
              })
            )}
          </div>
        </div>

        {/* Center: Selected Machine Control Console */}
        <div className="lg:col-span-5 rounded-xl border border-slate-800 bg-slate-900/80 p-4 space-y-4">
          {!selectedMachine ? (
            <div className="py-16 text-center text-sm text-slate-400">
              Chọn một máy thủ thuật ở danh sách phía trên để điều khiển.
            </div>
          ) : (
            <>
              <div className="flex flex-wrap items-start justify-between gap-2 border-b border-slate-800 pb-3">
                <div>
                  <div className="text-xs font-mono text-sky-400">
                    {selectedMachine.machineCode} ·{' '}
                    {MACHINE_TYPE_LABELS[selectedMachine.machineType as MachineType] ||
                      selectedMachine.machineType}
                  </div>
                  <h2 className="text-lg font-bold text-white">{selectedMachine.machineName}</h2>
                  <div className="text-xs text-slate-400">
                    {selectedMachine.roomName || 'Chưa ghi phòng'} ·{' '}
                    {selectedMachine.departmentName || 'Dùng chung'} ·{' '}
                    {selectedMachine.facilityName || 'Mọi cơ sở'}
                  </div>
                </div>
                <button
                  type="button"
                  disabled={actionBusy}
                  onClick={() => void handlePreCheck(activeSession?.slipId)}
                  className="rounded-lg border border-slate-700 bg-slate-800 px-3 py-1.5 text-xs font-semibold text-sky-300 hover:bg-slate-700"
                >
                  🔍 Kiểm tra máy (Pre-check)
                </button>
              </div>

              {preCheckResult && (
                <div
                  className={`rounded-lg border p-3 text-xs space-y-1.5 ${
                    preCheckResult.allPassed
                      ? 'border-emerald-500/40 bg-emerald-950/30'
                      : 'border-rose-500/40 bg-rose-950/30'
                  }`}
                >
                  <div className="font-bold">
                    Kết quả tự kiểm tra: {preCheckResult.allPassed ? 'ĐẠT TẤT CẢ' : 'CÓ CẢNH BÁO'}
                  </div>
                  {preCheckResult.checks.map((c) => (
                    <div key={c.code} className="flex items-start gap-2">
                      <span>{c.passed ? '✅' : '❌'}</span>
                      <div>
                        <span className="font-semibold">{c.label}:</span>{' '}
                        <span className="text-slate-300">{c.detail}</span>
                      </div>
                    </div>
                  ))}
                </div>
              )}

              {!activeSession ? (
                <div className="rounded-xl border border-dashed border-slate-700 bg-slate-950/50 p-8 text-center space-y-2">
                  <div className="text-sm font-semibold text-slate-200">
                    Máy đang ở trạng thái{' '}
                    {MACHINE_STATUS_LABELS[selectedMachine.status as MachineStatus] ||
                      selectedMachine.status}{' '}
                    (Chưa nạp ca)
                  </div>
                  <div className="text-xs text-slate-400">
                    Chọn một phiếu <strong>Đã giao</strong> từ Hàng đợi bên trái và bấm{' '}
                    <strong>Nạp vào máy</strong> để bắt đầu phiên đồng bộ.
                  </div>
                </div>
              ) : (
                <div className="space-y-4">
                  {/* Bound Slip Summary */}
                  <div className="rounded-lg border border-slate-800 bg-slate-950/80 p-3 text-xs space-y-1">
                    <div className="flex items-center justify-between">
                      <span className="font-mono font-bold text-sky-300 text-sm">
                        {activeSession.slipNumber}
                      </span>
                      <span className="rounded bg-indigo-500/20 px-2 py-0.5 text-indigo-300 font-semibold border border-indigo-400/30">
                        {SESSION_STATUS_LABELS[activeSession.sessionStatus as SessionStatus] ||
                          activeSession.sessionStatus}
                      </span>
                    </div>
                    <div className="text-sm font-semibold text-white">
                      {activeSession.serviceName}
                    </div>
                    {activeSession.operatorStaffName && (
                      <div className="text-slate-400">
                        Người vận hành:{' '}
                        <strong className="text-emerald-300">
                          {activeSession.operatorStaffCode} - {activeSession.operatorStaffName}
                        </strong>
                      </div>
                    )}
                    {activeSession.actualStartTimeText && (
                      <div className="text-slate-400">
                        Tính giờ từ lúc bấm máy:{' '}
                        <strong className="font-mono text-sky-300">
                          {activeSession.actualStartTimeText}
                        </strong>
                        {activeSession.actualEndTimeText && (
                          <>
                            {' → '}
                            <strong className="font-mono text-emerald-300">
                              {activeSession.actualEndTimeText}
                            </strong>
                          </>
                        )}
                      </div>
                    )}
                  </div>

                  {/* Digital Timer Display */}
                  <div className="rounded-xl border border-slate-800 bg-black/70 p-5 text-center space-y-3">
                    <div className="text-[11px] uppercase tracking-widest text-slate-400">
                      Đồng hồ phiên thực hiện (Tốc độ {activeSession.timeScale}x)
                    </div>
                    <div
                      className={`font-mono text-4xl md:text-5xl font-extrabold tracking-wider ${
                        activeSession.sessionStatus === 'running'
                          ? isOvertime
                            ? 'text-amber-400'
                            : 'text-emerald-400'
                          : activeSession.sessionStatus === 'paused'
                            ? 'text-amber-300'
                            : 'text-slate-300'
                      }`}
                    >
                      {formatDigitalTimer(activeElapsedSec)}
                    </div>

                    <div className="space-y-1">
                      <div className="h-2.5 w-full overflow-hidden rounded-full bg-slate-800">
                        <div
                          className={`h-full transition-all duration-300 ${
                            isOvertime ? 'bg-amber-500' : 'bg-emerald-500'
                          }`}
                          style={{ width: `${progressPct}%` }}
                        />
                      </div>
                      <div className="flex justify-between text-[11px] text-slate-400">
                        <span>{progressPct}% tiến độ</span>
                        <span>
                          Dự kiến: {activeSession.plannedDurationMinutes || 30} phút
                          {isOvertime ? ' (Vượt dự kiến)' : ''}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Doctor Start Gate before Machine Start */}
                  {activeSession.sessionStatus === 'ready' && (
                    activeSession.slipStatus !== 'in_progress' ? (
                      <div className="rounded-lg border border-amber-500/50 bg-amber-950/40 p-3 text-xs text-amber-200 space-y-1">
                        <div className="font-bold text-amber-300">
                          ⏳ Chưa có quyền bấm chạy máy — Chờ Bác sĩ / Kíp thực hiện bắt đầu
                        </div>
                        <div>
                          Bác sĩ hoặc nhân sự trong kíp cần bấm <strong>"Bắt đầu thực hiện"</strong> trên phiếu{' '}
                          <span className="font-mono font-semibold">{activeSession.slipNumber}</span> trong HRMS
                          (được phép sớm tối đa 30 phút trước giờ hẹn). Ngay khi bấm, nút chạy máy sẽ tự động mở khóa và tính giờ từ thời điểm bấm máy.
                        </div>
                      </div>
                    ) : (
                      <div className="rounded-lg border border-emerald-500/40 bg-emerald-950/30 px-3 py-2 text-xs text-emerald-200">
                        ✅ Bác sĩ / Kíp thực hiện đã bấm <strong>Bắt đầu thực hiện</strong>. Máy đã được mở quyền khởi chạy (giờ chạy sẽ tính từ thời điểm bấm nút bên dưới).
                      </div>
                    )
                  )}

                  {/* Operator Check before Start */}
                  {activeSession.sessionStatus === 'ready' && (
                    <div className="rounded-lg border border-sky-500/40 bg-sky-950/30 p-3 space-y-2 text-xs">
                      <label className="block font-semibold text-sky-200">
                        Xác nhận Mã nhân viên trong kíp vận hành máy (StaffCode):
                      </label>
                      <input
                        value={operatorStaffCode}
                        onChange={(e) => setOperatorStaffCode(e.target.value.toUpperCase())}
                        placeholder="VD: NV005..."
                        className="w-full h-9 rounded border border-slate-700 bg-slate-950 px-3 font-mono uppercase text-white"
                      />
                      {boundSlipInfo && boundSlipInfo.crew.length > 0 && (
                        <div className="flex flex-wrap gap-1.5 pt-0.5">
                          {boundSlipInfo.crew.map((c) => (
                            <button
                              key={c.staffId}
                              type="button"
                              onClick={() => setOperatorStaffCode(c.staffCode)}
                              className={`rounded px-2 py-0.5 text-[11px] border ${
                                operatorStaffCode === c.staffCode
                                  ? 'bg-sky-600 border-sky-400 text-white'
                                  : 'bg-slate-900 border-slate-700 text-slate-300 hover:bg-slate-800'
                              }`}
                            >
                              {c.staffCode} · {c.fullName}
                            </button>
                          ))}
                        </div>
                      )}
                    </div>
                  )}

                  {/* Kiosk Control Buttons */}
                  <div className="grid grid-cols-2 gap-2.5">
                    {activeSession.sessionStatus === 'ready' && (
                      <button
                        type="button"
                        disabled={actionBusy || activeSession.slipStatus !== 'in_progress'}
                        onClick={() => void handleStart()}
                        className="col-span-2 h-11 rounded-lg bg-emerald-600 font-bold text-sm text-white hover:bg-emerald-500 disabled:opacity-40 disabled:cursor-not-allowed"
                      >
                        {activeSession.slipStatus !== 'in_progress'
                          ? '🔒 CHỜ BÁC SĨ BẤM BẮT ĐẦU TRÊN PHIẾU'
                          : '▶ BẮT ĐẦU CHẠY MÁY'}
                      </button>
                    )}

                    {activeSession.sessionStatus === 'running' && (
                      <>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void handlePause()}
                          className="h-11 rounded-lg bg-amber-600 font-bold text-sm text-white hover:bg-amber-500 disabled:opacity-50"
                        >
                          ⏸ TẠM DỪNG
                        </button>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void handleComplete()}
                          className="h-11 rounded-lg bg-emerald-600 font-bold text-sm text-white hover:bg-emerald-500 disabled:opacity-50"
                        >
                          ✔ HOÀN TẤT MÁY
                        </button>
                      </>
                    )}

                    {activeSession.sessionStatus === 'paused' && (
                      <>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void handleResume()}
                          className="h-11 rounded-lg bg-sky-600 font-bold text-sm text-white hover:bg-sky-500 disabled:opacity-50"
                        >
                          ▶ TIẾP TỤC CHẠY
                        </button>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void handleComplete()}
                          className="h-11 rounded-lg bg-emerald-600 font-bold text-sm text-white hover:bg-emerald-500 disabled:opacity-50"
                        >
                          ✔ HOÀN TẤT MÁY
                        </button>
                      </>
                    )}

                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={() => setAbortOpen((v) => !v)}
                      className="col-span-2 h-9 rounded-lg border border-rose-500/50 bg-rose-950/40 text-xs font-semibold text-rose-300 hover:bg-rose-900/50"
                    >
                      ⚠ Dừng khẩn cấp / Giả lập lỗi máy
                    </button>
                  </div>

                  {abortOpen && (
                    <form
                      onSubmit={(e) => void handleAbortSubmit(e)}
                      className="rounded-lg border border-rose-500/40 bg-rose-950/30 p-3 space-y-2 text-xs"
                    >
                      <label className="block font-semibold text-rose-200">
                        Lý do dừng khẩn cấp / lỗi thiết bị:
                      </label>
                      <input
                        required
                        minLength={3}
                        placeholder="VD: Quá nhiệt đầu phát, bệnh nhân yêu cầu dừng..."
                        value={abortReason}
                        onChange={(e) => setAbortReason(e.target.value)}
                        className="w-full h-9 rounded border border-rose-500/40 bg-slate-950 px-3 text-white"
                      />
                      <div className="flex justify-end gap-2">
                        <button
                          type="button"
                          onClick={() => setAbortOpen(false)}
                          className="rounded border border-slate-700 px-3 py-1 text-slate-300"
                        >
                          Hủy
                        </button>
                        <button
                          type="submit"
                          disabled={actionBusy}
                          className="rounded bg-rose-600 px-3 py-1 font-semibold text-white hover:bg-rose-500"
                        >
                          Xác nhận Dừng máy
                        </button>
                      </div>
                    </form>
                  )}

                  {/* Dynamic Telemetry Cards */}
                  {liveTelemetry && (
                    <div className="space-y-1.5">
                      <div className="text-[11px] uppercase tracking-wider text-slate-400 font-semibold">
                        Thông số thiết bị trực tiếp (Telemetry)
                      </div>
                      <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                        {selectedMachine.telemetryFields.map((f) => (
                          <div
                            key={f.key}
                            className="rounded-lg border border-slate-800 bg-slate-950 p-2.5 text-center"
                          >
                            <div className="text-[11px] text-slate-400 truncate">{f.label}</div>
                            <div className="font-mono text-sm font-bold text-sky-300 mt-0.5">
                              {liveTelemetry[f.key] || '—'}
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </div>
              )}
            </>
          )}
        </div>

        {/* Right: Live Sync Event Log */}
        <div className="lg:col-span-3 rounded-xl border border-slate-800 bg-slate-900/80 p-4 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <h2 className="text-sm font-bold text-white">Nhật ký đồng bộ trực tiếp</h2>
            <button
              type="button"
              onClick={() => setLogs([])}
              className="text-[11px] text-slate-400 hover:text-slate-200"
            >
              Xóa log
            </button>
          </div>

          <div className="space-y-2 max-h-[540px] overflow-auto pr-1 font-mono text-[11px]">
            {logs.length === 0 ? (
              <div className="text-slate-500 italic">
                Chờ sự kiện từ Máy hoặc SignalR…
              </div>
            ) : (
              logs.map((entry) => (
                <div
                  key={entry.id}
                  className={`rounded border p-2 ${
                    entry.tone === 'error'
                      ? 'border-rose-500/30 bg-rose-950/30 text-rose-200'
                      : entry.tone === 'warn'
                        ? 'border-amber-500/30 bg-amber-950/30 text-amber-200'
                        : entry.tone === 'success'
                          ? 'border-emerald-500/30 bg-emerald-950/30 text-emerald-200'
                          : 'border-slate-800 bg-slate-950/70 text-slate-300'
                  }`}
                >
                  <div className="flex items-center justify-between opacity-75">
                    <span className="font-bold">[{entry.tag}]</span>
                    <span>{entry.time}</span>
                  </div>
                  <div className="mt-0.5 font-sans text-xs">{entry.message}</div>
                </div>
              ))
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
