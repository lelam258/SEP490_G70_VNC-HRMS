import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import Alert from '../../components/ui/Alert';
import Modal from '../../components/ui/Modal';
import DataTable, { type Column } from '../../components/ui/DataTable';
import ProcedureReviewModal from '../../components/payroll/ProcedureReviewModal';
import ProcedureCompleteModal from '../../components/payroll/ProcedureCompleteModal';
import { useProcedureSessionHub } from '../../hooks/useProcedureSessionHub';
import { procedureSlipApi } from '../../services/procedureSlipApi';
import { useAuthStore } from '../../store/useAuthStore';
import {
  computeLiveElapsedSeconds,
  formatDigitalTimer,
  SESSION_STATUS_LABELS,
  type ProcedureExecutionSessionSync,
  type SessionStatus,
} from '../../types/procedureMachine';
import type {
  ProcedureAssignmentItem,
  ProcedureSlipDetail,
} from '../../types/procedureSlip';
import { formatDateOnly, formatVnd } from '../../utils/format';
import { formatVietnamDateTime } from '../../utils/leaveRules';
import {
  AUDIT_ACTION_LABELS,
  formatRuleFormula,
  formatTimeRangeVn,
  getProcedureStatusBadgeClass,
  PROCEDURE_ROLE_LABELS,
  PROCEDURE_STATUS_LABELS,
  RULE_SOURCE_LABELS,
} from '../../utils/procedureHelpers';

export default function ProcedureDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const user = useAuthStore((s) => s.session?.user);
  const role = user?.role || 'employee';
  const isReviewerRole = role === 'hr_staff' || role === 'accountant';

  const [detail, setDetail] = useState<ProcedureSlipDetail | null>(null);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string>('');
  const [notice, setNotice] = useState<string>('');

  const [reviewOpen, setReviewOpen] = useState<boolean>(false);
  const [reviewMode, setReviewMode] = useState<'hr_check' | 'accountant_verify'>('accountant_verify');
  const [reviewDecision, setReviewDecision] = useState<'approve' | 'reject'>('approve');
  const [completeOpen, setCompleteOpen] = useState<boolean>(false);
  const [starting, setStarting] = useState<boolean>(false);
  const [cancelOpen, setCancelOpen] = useState<boolean>(false);
  const [cancelReason, setCancelReason] = useState<string>('');
  const [cancelSubmitting, setCancelSubmitting] = useState<boolean>(false);
  const [cancelError, setCancelError] = useState<string>('');
  const [clockOffsetMs, setClockOffsetMs] = useState<number>(0);
  const [liveTick, setLiveTick] = useState<number>(0);

  const handleStartProcedure = async () => {
    if (!detail) return;
    setError('');
    setNotice('');
    setStarting(true);
    try {
      const updated = await procedureSlipApi.startSlip(detail.slipId);
      setDetail(updated);
      setNotice(`Đã bắt đầu thực hiện ca thủ thuật ${detail.slipNumber}. Nút đã chuyển sang Hoàn thành.`);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể bắt đầu thực hiện ca thủ thuật.');
    } finally {
      setStarting(false);
    }
  };

  const handleCancelSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detail) return;
    setCancelError('');
    setCancelSubmitting(true);
    try {
      const updated = await procedureSlipApi.cancelSlip(detail.slipId, {
        reason: cancelReason.trim(),
      });
      setCancelOpen(false);
      setDetail(updated);
      setNotice(`Đã hủy ca thủ thuật ${detail.slipNumber} thành công.`);
    } catch (err: unknown) {
      setCancelError(err instanceof Error ? err.message : 'Không thể hủy ca thủ thuật.');
    } finally {
      setCancelSubmitting(false);
    }
  };

  const loadDetail = useCallback(async () => {
    if (!id) return;
    setLoading(true);
    setError('');
    try {
      const data = await procedureSlipApi.getSlipDetail(id);
      setDetail(data);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không tải được chi tiết phiếu thủ thuật.');
    } finally {
      setLoading(false);
    }
  }, [id]);

  useEffect(() => {
    void loadDetail();
  }, [loadDetail]);

  // Sync live clock offset whenever detail.activeOrLatestSession arrives
  useEffect(() => {
    const serverNow = detail?.activeOrLatestSession?.serverNowUtc;
    if (!serverNow) return;
    const ms = Date.parse(serverNow.endsWith('Z') ? serverNow : `${serverNow}Z`);
    if (!Number.isNaN(ms)) {
      setClockOffsetMs(ms - Date.now());
    }
  }, [detail?.activeOrLatestSession?.serverNowUtc]);

  // Smooth 500ms timer tick when machine session is running
  useEffect(() => {
    if (detail?.activeOrLatestSession?.sessionStatus !== 'running') return;
    const timer = window.setInterval(() => setLiveTick((t) => t + 1), 500);
    return () => window.clearInterval(timer);
  }, [detail?.activeOrLatestSession?.sessionStatus]);

  // Real-time SignalR subscription for this slip (Indicating Doctor, Performing Doctor, Accountant)
  const hubStatus = useProcedureSessionHub({
    enabled: Boolean(id),
    slipId: id,
    onSessionUpdated: (payload: ProcedureExecutionSessionSync) => {
      const ms = Date.parse(
        payload.serverNowUtc.endsWith('Z') ? payload.serverNowUtc : `${payload.serverNowUtc}Z`
      );
      if (!Number.isNaN(ms)) {
        setClockOffsetMs(ms - Date.now());
      }
      setDetail((prev) => {
        if (!prev || prev.slipId !== payload.slipId) return prev;
        return {
          ...prev,
          status: (payload.slipStatus as ProcedureSlipDetail['status']) || prev.status,
          activeOrLatestSession: payload,
        };
      });
      if (payload.eventMessage && payload.eventType !== 'heartbeat') {
        setNotice(payload.eventMessage);
      }
      if (
        payload.eventType === 'started' ||
        payload.eventType === 'machine_completed' ||
        payload.eventType === 'aborted'
      ) {
        void loadDetail();
      }
    },
    onSlipChanged: (payload) => {
      if (payload.slipId === id) {
        if (payload.message) setNotice(payload.message);
        void loadDetail();
      }
    },
  });

  const assignmentColumns: Column<ProcedureAssignmentItem>[] = [
    {
      key: 'staff',
      label: 'Nhân sự tham gia',
      render: (r) => (
        <div>
          <div className="font-semibold text-slate-900 text-[13px]">{r.staffName}</div>
          <div className="text-[11px] text-slate-500">
            <span className="font-mono font-medium text-slate-700">{r.staffCode}</span>
            {r.positionName && ` • ${r.positionName}`}
            {r.departmentName && ` • ${r.departmentName}`}
          </div>
        </div>
      ),
    },
    {
      key: 'role',
      label: 'Vai trò trong kíp',
      render: (r) => (
        <span className="inline-block px-2.5 py-0.5 rounded bg-slate-100 text-slate-800 text-[11px] font-medium border border-slate-200">
          {PROCEDURE_ROLE_LABELS[r.role] || r.role}
        </span>
      ),
    },
    {
      key: 'ruleSource',
      label: 'Quy tắc áp dụng',
      render: (r) => (
        <div>
          <div className="text-[11px] font-medium text-slate-700">
            {RULE_SOURCE_LABELS[r.ruleSource] || r.ruleSource}
          </div>
          <div className="text-[11px] text-slate-500 font-mono">
            Định mức: {formatRuleFormula(r.valueType, r.ruleValue)}
          </div>
        </div>
      ),
    },
    {
      key: 'commissionAmount',
      label: 'Số tiền hoa hồng',
      render: (r) => (
        <span className="text-[13px] font-bold text-emerald-700 tabular-nums">
          {formatVnd(r.commissionAmount)}
        </span>
      ),
    },
    {
      key: 'status',
      label: 'Trạng thái & Payslip',
      render: (r) => (
        <div>
          <span
            className={`inline-block text-[10px] px-2 py-0.5 rounded-full font-medium ${getProcedureStatusBadgeClass(
              r.status
            )}`}
          >
            {PROCEDURE_STATUS_LABELS[r.status] || r.status}
          </span>
          {r.payslipId && (
            <div className="text-[10px] text-emerald-700 font-medium mt-0.5">
              ✓ Đã kết chuyển Payslip
            </div>
          )}
        </div>
      ),
    },
  ];

  if (loading) {
    return (
      <div className="p-8 text-center text-slate-500">
        Đang tải thông tin chi tiết phiếu thủ thuật...
      </div>
    );
  }

  if (error || !detail) {
    return (
      <div className="space-y-4">
        <Alert variant="error">{error || 'Không tìm thấy phiếu thủ thuật.'}</Alert>
        <button
          type="button"
          className="button"
          onClick={() => navigate(role === 'accountant' ? '/payroll/procedures' : '/procedures')}
        >
          ← Quay lại danh sách
        </button>
      </div>
    );
  }

  const creatorLabel =
    detail.indicatingStaffName || detail.recordedByName || 'Nhân viên y tế';
  const performingAssignment =
    detail.assignments.find((a) => a.role === 'performing') || detail.assignments[0];
  const performingLabel =
    detail.performingStaffName ||
    performingAssignment?.staffName ||
    'Chưa xác định';
  const performingCode =
    detail.performingStaffCode || performingAssignment?.staffCode || null;

  const isAccountant = role === 'accountant';
  const canShowEditButton =
    (detail.canEdit && !isReviewerRole) ||
    (isAccountant && (detail.status === 'pending' || detail.status === 'hr_checked') && !detail.isPeriodLocked);
  const hasAssignedMachine = Boolean(
    detail.assignedMachineId || detail.assignedMachineName || detail.activeOrLatestSession
  );
  const shouldShowMachineSection =
    detail.serviceExecutionMode === 'machine_required' ||
    (detail.serviceExecutionMode === 'machine_optional' && hasAssignedMachine) ||
    Boolean(detail.activeOrLatestSession);
  const canShowMachineSimulatorButton =
    shouldShowMachineSection &&
    (detail.status === 'verified' || detail.status === 'in_progress');

  return (
    <div className="space-y-4 workspace-content-page procedure-detail-page">
      {/* Header & Action Bar */}
      <div className="page-heading flex flex-col md:flex-row md:items-center md:justify-between gap-4">
        <div>
          <div className="flex items-center gap-2 mb-1">
            <button
              type="button"
              onClick={() => navigate(role === 'accountant' ? '/payroll/procedures' : '/procedures')}
              className="text-[11px] font-medium text-sky-700 hover:underline cursor-pointer"
            >
              ← Danh sách phiếu thủ thuật
            </button>
            <span className="text-[11px] text-slate-400">/</span>
            <span className="text-[11px] font-mono text-slate-500">{detail.slipNumber}</span>
          </div>
          <div className="flex items-center gap-3 flex-wrap">
            <h1 className="m-0">Phiếu thủ thuật: {detail.slipNumber}</h1>
            <span
              className={`text-[11px] px-3 py-1 rounded-full font-semibold ${getProcedureStatusBadgeClass(
                detail.status
              )}`}
            >
              {PROCEDURE_STATUS_LABELS[detail.status] || detail.status}
            </span>
            {detail.isAfterHours && (
              <span className="text-[11px] px-2.5 py-1 rounded-full bg-purple-100 text-purple-800 font-medium border border-purple-200">
                Ca ngoài giờ / Trực
              </span>
            )}
            {detail.isPeriodLocked && (
              <span className="text-[11px] px-2.5 py-1 rounded-full bg-rose-100 text-rose-800 font-medium border border-rose-200">
                🔒 Kỳ lương đã khóa
              </span>
            )}
          </div>
        </div>

        {/* Action Buttons */}
        <div className="flex items-center gap-2 flex-wrap">
          {canShowEditButton && !isAccountant && (
            <button
              type="button"
              onClick={() => navigate(`/procedures/${detail.slipId}/edit`)}
              className="proc-action-btn lg adjust"
            >
              {detail.status === 'rejected' ? 'Chỉnh sửa & Gửi lại' : 'Chỉnh sửa phiếu'}
            </button>
          )}

          {detail.canStart && (
            <button
              type="button"
              disabled={starting}
              onClick={handleStartProcedure}
              className="proc-action-btn lg approve"
            >
              {starting ? 'Đang xử lý...' : 'Thực hiện'}
            </button>
          )}

          {detail.canComplete && (
            <button
              type="button"
              onClick={() => setCompleteOpen(true)}
              className="proc-action-btn lg approve"
            >
              {detail.activeOrLatestSession?.sessionStatus === 'machine_completed'
                ? 'Xác nhận hoàn thành (Đã đồng bộ máy)'
                : 'Hoàn thành'}
            </button>
          )}

          {canShowMachineSimulatorButton && (
              <Link
                to="/machine-simulator"
                target="_blank"
                rel="noopener noreferrer"
                className="proc-action-btn lg adjust"
              >
                Mở Máy Giả Lập ↗
              </Link>
            )}

          {detail.canAccountantVerify && role === 'accountant' && (
            <>
              <button
                type="button"
                onClick={() => {
                  setReviewMode('accountant_verify');
                  setReviewDecision('approve');
                  setReviewOpen(true);
                }}
                className="proc-action-btn lg approve"
              >
                Duyệt viện phí
              </button>
              <button
                type="button"
                onClick={() => navigate(`/procedures/${detail.slipId}/edit`)}
                className="proc-action-btn lg adjust"
              >
                Điều chỉnh ca
              </button>
              <button
                type="button"
                onClick={() => {
                  setReviewMode('accountant_verify');
                  setReviewDecision('reject');
                  setReviewOpen(true);
                }}
                className="proc-action-btn lg reject"
              >
                Từ chối
              </button>
            </>
          )}

          {detail.canCancel && detail.status !== 'cancelled' && (
            <button
              type="button"
              onClick={() => {
                setCancelReason('');
                setCancelError('');
                setCancelOpen(true);
              }}
              className="proc-action-btn lg"
            >
              Hủy ca
            </button>
          )}
        </div>
      </div>
      <div className="workspace-section-body">

      {notice && <Alert variant="success">{notice}</Alert>}

      {/* Live Machine Execution Session Banner (Real-time SignalR sync) */}
      {shouldShowMachineSection && (() => {
        const ses = detail.activeOrLatestSession;
        void liveTick;
        const elapsedSec = ses ? computeLiveElapsedSeconds(ses, clockOffsetMs) : 0;
        const plannedSec =
          (ses?.plannedDurationMinutes ||
            (detail.durationHours ? Math.round(detail.durationHours * 60) : 30)) * 60;
        const pct = ses
          ? Math.min(100, Math.round((elapsedSec / Math.max(60, plannedSec)) * 100))
          : 0;

        return (
          <div
            className={`rounded-xl border p-4 shadow-xs space-y-2.5 ${
              ses?.sessionStatus === 'running'
                ? 'border-indigo-300 bg-indigo-50/70'
                : ses?.sessionStatus === 'machine_completed'
                  ? 'border-emerald-300 bg-emerald-50/80'
                  : ses?.sessionStatus === 'aborted'
                    ? 'border-rose-300 bg-rose-50/80'
                    : 'border-sky-200 bg-sky-50/60'
            }`}
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2 flex-wrap">
                <span className="text-xs font-bold uppercase tracking-wide text-slate-700">
                  Phiên thực hiện Máy thủ thuật
                </span>
                {ses ? (
                  <span className="inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold bg-white border border-slate-200 text-indigo-800">
                    {SESSION_STATUS_LABELS[ses.sessionStatus as SessionStatus] || ses.sessionStatus}
                  </span>
                ) : (
                  <span className="inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium bg-white border border-slate-200 text-slate-600">
                    {detail.serviceExecutionMode === 'machine_required'
                      ? 'Bắt buộc chạy trên máy'
                      : 'Tùy chọn chạy máy'}
                  </span>
                )}
              </div>
              <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-slate-600">
                <span
                  className={`h-2 w-2 rounded-full ${
                    hubStatus === 'connected' ? 'bg-emerald-500 animate-pulse' : 'bg-amber-400'
                  }`}
                />
                {hubStatus === 'connected' ? 'Đồng bộ trực tiếp (SignalR)' : 'Đang kết nối đồng bộ…'}
              </span>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-4">
              <div className="text-xs text-slate-700 space-y-1">
                <div>
                  Thiết bị:{' '}
                  <strong className="text-slate-900">
                    {ses
                      ? `${ses.machineCode} — ${ses.machineName}${ses.roomName ? ` (${ses.roomName})` : ''}`
                      : detail.assignedMachineName
                        ? `${detail.assignedMachineCode} — ${detail.assignedMachineName}${detail.assignedMachineRoomName ? ` (${detail.assignedMachineRoomName})` : ''}`
                        : 'Chưa gán máy cụ thể (sẽ chọn khi nạp vào máy)'}
                  </strong>
                </div>
                {ses?.operatorStaffName && (
                  <div>
                    Kíp vận hành máy:{' '}
                    <strong className="text-slate-900">
                      {ses.operatorStaffCode} - {ses.operatorStaffName}
                    </strong>
                    {ses.isSimulated && (
                      <span className="ml-2 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800">
                        Mô phỏng {ses.timeScale}x
                      </span>
                    )}
                  </div>
                )}
                {ses?.sessionStatus === 'machine_completed' && (
                  <div className="text-emerald-800 font-semibold">
                    ✔ Máy đã ghi nhận {ses.actualDurationMinutes} phút ({ses.actualStartTimeText} -{' '}
                    {ses.actualEndTimeText}).{' '}
                    {detail.canComplete
                      ? 'Bác sĩ thực hiện vui lòng bấm "Xác nhận hoàn thành" để chốt ca.'
                      : 'Đang chờ Bác sĩ thực hiện xác nhận chốt ca.'}
                  </div>
                )}
                {ses?.sessionStatus === 'aborted' && ses.abortReason && (
                  <div className="text-rose-700 font-semibold">
                    ⚠ Lý do dừng máy: {ses.abortReason}
                  </div>
                )}
              </div>

              {ses && (
                <div className="min-w-[160px] text-right">
                  <div className="font-mono text-2xl font-extrabold text-slate-900">
                    {formatDigitalTimer(elapsedSec)}
                  </div>
                  <div className="mt-1 h-1.5 w-40 ml-auto overflow-hidden rounded-full bg-white/80 border border-slate-200">
                    <div
                      className={`h-full transition-all duration-300 ${
                        ses.sessionStatus === 'machine_completed' ? 'bg-emerald-500' : 'bg-indigo-600'
                      }`}
                      style={{ width: `${pct}%` }}
                    />
                  </div>
                </div>
              )}
            </div>
          </div>
        );
      })()}

      {/* Banner Cảnh báo khi Phiếu bị Hủy ca */}
      {detail.status === 'cancelled' && (
        <div className="bg-slate-100 border border-slate-300 rounded-xl p-4 text-slate-800 flex items-start gap-3">
          <span className="text-lg shrink-0">🚫</span>
          <div>
            <div className="font-bold text-[13px] text-slate-900">
              Ca thủ thuật này đã bị hủy
            </div>
            <div className="text-[13px] mt-1">
              <strong>Lý do hủy:</strong>{' '}
              {detail.rejectedReason?.replace('[Đã hủy ca]', '').trim() || 'Bệnh nhân hoặc kíp thực hiện đã xin hủy ca.'}
            </div>
          </div>
        </div>
      )}

      {/* Banner Cảnh báo khi Phiếu bị Từ chối */}
      {detail.status === 'rejected' && (
        <div className="bg-rose-50 border border-rose-200 rounded-xl p-4 text-rose-900 flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
          <div>
            <div className="font-bold text-[13px] text-rose-800">
              ⚠ Phiếu thủ thuật đã bị từ chối
            </div>
            <div className="text-[13px] mt-1">
              <strong>Lý do từ chối:</strong>{' '}
              {detail.rejectedReason || 'Không đạt yêu cầu đối soát.'}
            </div>
          </div>
          {canShowEditButton && (
            <button
              type="button"
              onClick={() => navigate(`/procedures/${detail.slipId}/edit`)}
              className="button bg-rose-600 hover:bg-rose-700 text-white border-rose-600 shrink-0"
            >
              Cập nhật & Gửi duyệt lại ngay →
            </button>
          )}
        </div>
      )}

      {/* Sơ đồ Quy trình ghi nhận & Luân chuyển 3 bước (Người lập → Kế toán duyệt → Bác sĩ thực hiện) */}
      <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-xs space-y-4">
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-2 border-b border-slate-100 pb-3">
          <div>
            <h2 className="text-[11px] font-bold uppercase tracking-wider text-slate-600">
              Quy trình ghi nhận & Luân chuyển phiếu (Medical Staff → Accountant → Performing Doctor)
            </h2>
            <p className="text-[11px] text-slate-500 mt-0.5">
              Theo dõi chi tiết phiếu được lập từ ai, Kế toán xác minh viện phí và Bác sĩ xác nhận hoàn thành ca.
            </p>
          </div>
          <div className="text-[11px] bg-slate-50 border border-slate-200 rounded-lg px-3 py-1.5 text-slate-700">
            Luồng chuyển:{' '}
            <strong className="text-slate-900">{creatorLabel}</strong>
            {' → '}
            <strong className="text-sky-700">
              {detail.verifiedByName || 'Phòng Kế toán'}
            </strong>
            {' → '}
            <strong className="text-emerald-700">
              {performingLabel}
            </strong>
          </div>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
          {/* Bước 1: Medical Staff (Người lập / Bác sĩ chỉ định) */}
          <div className="p-4 rounded-xl border border-emerald-200 bg-emerald-50/40">
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-bold text-emerald-800">
                1. Người lập / Bác sĩ chỉ định
              </span>
              <span className="text-[10px] px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 font-semibold">
                Đã khởi tạo
              </span>
            </div>
            <div className="text-[13px] font-semibold text-slate-900 mt-2">
              {creatorLabel}
            </div>
            <div className="text-[11px] text-slate-600 mt-1">
              Chuyển sang: <strong>Kế toán xác minh viện phí</strong>
            </div>
            <div className="text-[10px] text-slate-500 mt-1">
              Thời gian lập: {formatVietnamDateTime(detail.createdAt)}
            </div>
          </div>

          {/* Bước 2: Accountant Verify (Kế toán xác minh viện phí) */}
          <div
            className={`p-4 rounded-xl border ${
              detail.status === 'verified' || detail.status === 'in_progress' || detail.status === 'completed'
                ? 'border-emerald-200 bg-emerald-50/40'
                : detail.status === 'rejected'
                ? 'border-rose-200 bg-rose-50/50'
                : 'border-amber-200 bg-amber-50/40'
            }`}
          >
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-bold text-slate-800">
                2. Kế toán xác minh viện phí (Accountant)
              </span>
              <span
                className={`text-[10px] px-2 py-0.5 rounded-full font-semibold ${
                  detail.status === 'verified' || detail.status === 'in_progress' || detail.status === 'completed'
                    ? 'bg-emerald-100 text-emerald-800'
                    : detail.status === 'rejected'
                    ? 'bg-rose-100 text-rose-800'
                    : 'bg-amber-100 text-amber-800'
                }`}
              >
                {detail.status === 'verified' || detail.status === 'in_progress' || detail.status === 'completed'
                  ? 'Đã duyệt viện phí'
                  : detail.status === 'rejected'
                  ? 'Từ chối'
                  : 'Chờ xác minh'}
              </span>
            </div>

            {detail.status === 'verified' || detail.status === 'in_progress' || detail.status === 'completed' ? (
              <>
                <div className="text-[13px] font-semibold text-emerald-800 mt-2">
                  Người duyệt: {detail.verifiedByName || 'Kế toán'}
                </div>
                <div className="text-[11px] text-slate-600 mt-1">
                  Nhận từ: <strong>{creatorLabel}</strong> → Chuyển sang:{' '}
                  <strong>{performingLabel}</strong>
                </div>
                {detail.verifiedAt && (
                  <div className="text-[10px] text-slate-500 mt-0.5">
                    Lúc: {formatVietnamDateTime(detail.verifiedAt)}
                  </div>
                )}
                {detail.verifyNote && (
                  detail.verifyNote.includes('[Kế toán đã điều chỉnh ca]') ? (
                    <div className="mt-2 p-2.5 rounded-lg bg-amber-50 border border-amber-300 text-[11px] text-amber-950 space-y-1">
                      <div className="font-bold flex items-center gap-1.5 text-amber-900">
                        <span>🔄</span>
                        <span>Kế toán đã điều chỉnh ca:</span>
                      </div>
                      <div className="text-[10px] font-medium leading-relaxed">
                        {detail.verifyNote.replace('[Kế toán đã điều chỉnh ca]', '').replace('(Chuyển Bác sĩ thực hiện).', '').trim()}
                      </div>
                    </div>
                  ) : (
                    <div className="text-[11px] text-slate-600 mt-1 italic">
                      Ghi chú: &ldquo;{detail.verifyNote}&rdquo;
                    </div>
                  )
                )}
              </>
            ) : detail.status === 'rejected' ? (
              <>
                <div className="text-[13px] font-semibold text-rose-800 mt-2">
                  Người từ chối: {detail.verifiedByName || 'Kế toán'}
                </div>
                <div className="text-[11px] text-rose-700 font-medium mt-1">
                  {detail.rejectedReason}
                </div>
              </>
            ) : (
              <div className="text-[11px] text-amber-800 mt-2">
                Phiếu từ <strong>{creatorLabel}</strong> đang chờ Kế toán đối soát viện phí & xác minh hợp lệ.
              </div>
            )}
          </div>

          {/* Bước 3: Performing Doctor (Bác sĩ thực hiện thủ thuật) */}
          <div
            className={`p-4 rounded-xl border ${
              detail.status === 'completed'
                ? 'border-emerald-200 bg-emerald-50/40'
                : detail.status === 'in_progress'
                ? 'border-indigo-300 bg-indigo-50/50'
                : detail.status === 'verified'
                ? 'border-sky-300 bg-sky-50/50'
                : 'border-slate-200 bg-slate-50'
            }`}
          >
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-bold text-slate-800">
                3. Bác sĩ thực hiện (Performing Doctor)
              </span>
              <span
                className={`text-[10px] px-2 py-0.5 rounded-full font-semibold ${
                  detail.status === 'completed'
                    ? 'bg-emerald-100 text-emerald-800'
                    : detail.status === 'in_progress'
                    ? 'bg-indigo-100 text-indigo-800'
                    : detail.status === 'verified'
                    ? 'bg-sky-100 text-sky-800'
                    : detail.status === 'cancelled'
                    ? 'bg-slate-200 text-slate-700'
                    : 'bg-slate-200 text-slate-600'
                }`}
              >
                {detail.status === 'completed'
                  ? 'Đã hoàn thành'
                  : detail.status === 'in_progress'
                  ? 'Đang thực hiện'
                  : detail.status === 'verified'
                  ? 'Đã giao'
                  : detail.status === 'cancelled'
                  ? 'Đã hủy ca'
                  : 'Chưa đến bước'}
              </span>
            </div>

            {detail.status === 'cancelled' ? (
              <div className="text-[11px] text-slate-500 mt-2">
                Ca thủ thuật đã bị hủy trước khi hoàn tất.
              </div>
            ) : detail.status === 'completed' ? (
              <>
                <div className="text-[13px] font-semibold text-emerald-800 mt-2">
                  Người hoàn thành: {detail.completedByName || performingLabel}
                </div>
                {detail.completedAt && (
                  <div className="text-[10px] text-slate-500 mt-0.5">
                    Lúc: {formatVietnamDateTime(detail.completedAt)}
                  </div>
                )}
                {detail.completeNote && (
                  <div className="text-[11px] text-emerald-700 mt-1 italic">
                    Ghi chú: &ldquo;{detail.completeNote}&rdquo;
                  </div>
                )}
              </>
            ) : detail.status === 'in_progress' ? (
              <>
                <div className="text-[13px] font-semibold text-indigo-900 mt-2">
                  Bác sĩ đang thực hiện: {detail.startedByName || performingLabel}
                </div>
                {detail.startedAt && (
                  <div className="text-[10px] text-slate-500 mt-0.5">
                    Bắt đầu lúc: {formatVietnamDateTime(detail.startedAt)}
                  </div>
                )}
                <div className="text-[11px] text-indigo-700 mt-1">
                  Ca thủ thuật đang được tiến hành. Nhấn <strong>Hoàn thành</strong> khi kết thúc để ghi nhận thời lượng thực tế.
                </div>
              </>
            ) : detail.status === 'verified' ? (
              <>
                <div className="text-[13px] font-semibold text-sky-900 mt-2">
                  Bác sĩ chính: {performingLabel}
                </div>
                <div className="text-[11px] text-sky-700 mt-1">
                  Kế toán đã duyệt viện phí và giao ca cho Bác sĩ. Nút <strong>Thực hiện</strong> sẽ mở từ trước giờ lịch hẹn tối đa 30 phút.
                </div>
              </>
            ) : (
              <div className="text-[11px] text-slate-400 mt-2">
                Chờ hoàn tất bước Kế toán xác minh viện phí trước.
              </div>
            )}
          </div>
        </div>
      </div>

      {/* Khối Thông tin hành chính & Chi phí dịch vụ */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-xs space-y-4">
          <h2 className="text-sm font-bold text-slate-900 border-b border-slate-100 pb-2.5">
            Thông tin ca thủ thuật & Nhân sự chính
          </h2>
          <dl className="grid grid-cols-2 gap-y-3 gap-x-4 text-[13px]">
            <div>
              <dt className="text-[11px] text-slate-500">Số phiếu thủ thuật</dt>
              <dd className="font-mono font-semibold text-slate-900 mt-0.5">{detail.slipNumber}</dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Ngày thực hiện</dt>
              <dd className="font-semibold text-slate-900 mt-0.5">
                {formatDateOnly(detail.procedureDate)}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Mã bệnh nhân</dt>
              <dd className="font-mono font-semibold text-slate-900 mt-0.5">
                {detail.patientCode || '—'}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Khoa / Phòng & Cơ sở thực hiện</dt>
              <dd className="font-medium text-slate-900 mt-0.5">
                {detail.facilityName ? `${detail.facilityName} • ` : ''}
                {detail.departmentName || 'Chưa phân khoa'}
                {detail.departmentCode ? ` (${detail.departmentCode})` : ''}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Bác sĩ chỉ định (Người lập)</dt>
              <dd className="font-semibold text-slate-900 mt-0.5">
                {creatorLabel}
                {detail.indicatingStaffCode ? ` (${detail.indicatingStaffCode})` : ''}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Người thực hiện chính</dt>
              <dd className="font-semibold text-sky-800 mt-0.5">
                {performingLabel}
                {performingCode ? ` (${performingCode})` : ''}
              </dd>
            </div>
            <div className="col-span-2">
              <dt className="text-[11px] text-slate-500">Thời gian thực hiện & Khung giờ</dt>
              <dd className="font-medium text-slate-900 mt-0.5">
                {detail.startTime && detail.endTime
                  ? `${formatTimeRangeVn(detail.startTime, detail.endTime)}${
                      detail.durationHours ? ` (${detail.durationHours} giờ)` : ''
                    }`
                  : detail.durationHours
                  ? `${detail.durationHours} giờ`
                  : 'Theo ca chuẩn'}{' '}
                • {detail.isAfterHours ? 'Ca ngoài giờ / Trực' : 'Giờ hành chính'}
              </dd>
            </div>
          </dl>
        </div>

        <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-xs space-y-4">
          <h2 className="text-sm font-bold text-slate-900 border-b border-slate-100 pb-2.5">
            Dịch vụ kỹ thuật & Chi phí tài chính
          </h2>
          <dl className="grid grid-cols-2 gap-y-3 gap-x-4 text-[13px]">
            <div className="col-span-2">
              <dt className="text-[11px] text-slate-500">Dịch vụ kỹ thuật</dt>
              <dd className="font-semibold text-slate-900 mt-0.5">
                {detail.serviceName}{' '}
                <span className="font-mono text-[11px] text-slate-500">({detail.serviceCode})</span>
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Nhóm dịch vụ</dt>
              <dd className="font-medium text-slate-800 mt-0.5">{detail.serviceCategory || '—'}</dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Đơn giá niêm yết</dt>
              <dd className="font-medium text-slate-800 mt-0.5 tabular-nums">
                {detail.serviceBasePrice ? formatVnd(detail.serviceBasePrice) : '—'}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Số tiền thu viện phí (Charged)</dt>
              <dd className="text-sm font-bold text-slate-900 mt-0.5 tabular-nums">
                {formatVnd(detail.chargedAmount)}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Chi phí vật tư trực tiếp (Direct Cost)</dt>
              <dd className="text-sm font-semibold text-slate-700 mt-0.5 tabular-nums">
                {formatVnd(detail.directCost)}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Doanh thu thuần</dt>
              <dd className="text-sm font-bold text-sky-700 mt-0.5 tabular-nums">
                {formatVnd(detail.netRevenue)}
              </dd>
            </div>
            <div>
              <dt className="text-[11px] text-slate-500">Tổng hoa hồng kíp thực hiện</dt>
              <dd className="text-sm font-bold text-emerald-700 mt-0.5 tabular-nums">
                {formatVnd(detail.totalCommissionAmount)}
              </dd>
            </div>
          </dl>
        </div>
      </div>

      {/* Bảng Kíp thực hiện & Phân bổ hoa hồng */}
      <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-xs space-y-4 procedure-table-wrap">
        <div className="flex items-center justify-between">
          <div>
            <h2 className="text-sm font-bold text-slate-900">
              Danh sách nhân sự tham gia & Phân bổ hoa hồng ({detail.assignments.length} người)
            </h2>
            <p className="text-[11px] text-slate-500">
              Thù lao được tính theo thứ tự ưu tiên: Đơn giá riêng của nhân viên → Quy tắc theo dịch vụ → Quy tắc nhóm dịch vụ.
            </p>
          </div>
          <div className="text-right">
            <span className="text-[11px] text-slate-500 block">Tổng cộng hoa hồng ca:</span>
            <strong className="text-base text-emerald-700 tabular-nums">
              {formatVnd(detail.totalCommissionAmount)}
            </strong>
          </div>
        </div>

        <DataTable<ProcedureAssignmentItem>
          columns={assignmentColumns}
          rows={detail.assignments}
          rowKey={(r) => r.assignmentId}
          emptyMessage="Chưa có nhân sự nào trong kíp thực hiện."
        />
      </div>

      {/* Nhật ký xử lý & thay đổi phiếu thủ thuật */}
      {detail.auditHistory && detail.auditHistory.length > 0 && (
        <div className="bg-white border border-slate-200 rounded-xl p-5 shadow-xs space-y-3">
          <h2 className="text-sm font-bold text-slate-900">
            Nhật ký xử lý & Luân chuyển phiếu ({detail.auditHistory.length})
          </h2>
          <div className="space-y-2.5">
            {detail.auditHistory.map((item) => (
              <div
                key={item.logId}
                className="flex flex-col sm:flex-row sm:items-start sm:justify-between gap-2 p-3 rounded-lg border border-slate-200 bg-slate-50/50 text-[11px]"
              >
                <div>
                  <div className="font-semibold text-slate-800">
                    {AUDIT_ACTION_LABELS[item.action] || item.action}
                  </div>
                  {item.detail && <div className="text-slate-600 mt-0.5">{item.detail}</div>}
                  <div className="text-slate-500 mt-1">
                    Thực hiện bởi:{' '}
                    <span className="font-medium text-slate-700">
                      {item.actorFullName || item.username || 'Hệ thống'}
                    </span>
                  </div>
                </div>
                <div className="text-slate-500 font-mono whitespace-nowrap">
                  {item.createdAt ? formatVietnamDateTime(item.createdAt) : '—'}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {/* Modal HR Check / Accountant Verify */}
      <ProcedureReviewModal
        open={reviewOpen}
        mode={reviewMode}
        slip={detail}
        defaultDecision={reviewDecision}
        onClose={() => setReviewOpen(false)}
        onSuccess={(updated, message) => {
          setReviewOpen(false);
          setDetail(updated);
          setNotice(message);
        }}
      />

      {/* Modal Xác nhận hoàn thành ca thủ thuật */}
      <ProcedureCompleteModal
        open={completeOpen}
        slip={detail}
        onClose={() => setCompleteOpen(false)}
        onSuccess={(updated, message) => {
          setCompleteOpen(false);
          setDetail(updated);
          setNotice(message);
        }}
      />

      {/* Modal Hủy ca thủ thuật */}
      {cancelOpen && (
        <Modal
          title={`Hủy ca thủ thuật: ${detail.slipNumber}`}
          onClose={() => setCancelOpen(false)}
          busy={cancelSubmitting}
        >
          <form onSubmit={handleCancelSubmit} className="px-6 py-5 space-y-4 text-[13px]">
            {cancelError && <Alert variant="error">{cancelError}</Alert>}

            <div className="bg-rose-50 border border-rose-200 rounded-xl p-3 text-[11px] text-rose-900 leading-relaxed">
              <strong>Lưu ý:</strong> Khi hủy ca thủ thuật, phiếu sẽ chuyển sang trạng thái <strong>Đã hủy ca</strong>, không tính hoa hồng và hệ thống sẽ gửi thông báo đến Bác sĩ chỉ định, Bác sĩ thực hiện và Kế toán.
            </div>

            <div>
              <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                Lý do hủy ca thủ thuật *
              </label>
              <textarea
                rows={3}
                required
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
                placeholder="VD: Bệnh nhân xin hoãn, không đủ điều kiện sức khỏe làm thủ thuật..."
                className="w-full rounded-lg border border-slate-300 p-2.5 text-[13px] focus:border-rose-500 focus:ring-1 focus:ring-rose-500"
              />
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-slate-100">
              <button
                type="button"
                className="button"
                disabled={cancelSubmitting}
                onClick={() => setCancelOpen(false)}
              >
                Đóng
              </button>
              <button
                type="submit"
                disabled={cancelSubmitting || cancelReason.trim().length < 3}
                className="button bg-rose-600 hover:bg-rose-700 text-white font-semibold border-rose-600"
              >
                {cancelSubmitting ? 'Đang hủy...' : 'Xác nhận hủy ca'}
              </button>
            </div>
          </form>
        </Modal>
      )}
      </div>
    </div>
  );
}
