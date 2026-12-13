import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import Alert from '../../components/ui/Alert';
import DataTable from '../../components/ui/DataTable';
import Icon from '../../components/ui/Icon';
import ProcedureMachineFormModal from '../../components/payroll/ProcedureMachineFormModal';
import { procedureMachineApi } from '../../services/procedureMachineApi';
import { procedureSlipApi } from '../../services/procedureSlipApi';
import {
  MACHINE_STATUS_LABELS,
  MACHINE_TYPE_LABELS,
  type MachineStatus,
  type MachineType,
  type ProcedureMachineItem,
  type SaveProcedureMachineInput,
} from '../../types/procedureMachine';
import type { ProcedureLookups } from '../../types/procedureSlip';
import { formatDateOnly, normalize } from '../../utils/format';

export default function ProcedureMachineListPage() {
  const [machines, setMachines] = useState<ProcedureMachineItem[]>([]);
  const [lookups, setLookups] = useState<ProcedureLookups | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const [search, setSearch] = useState('');
  const [facilityFilter, setFacilityFilter] = useState('');
  const [departmentFilter, setDepartmentFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ProcedureMachineItem | undefined>();
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [copiedId, setCopiedId] = useState<string>('');

  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const [machineList, lookupData] = await Promise.all([
        procedureMachineApi.list(),
        procedureSlipApi.getLookups('/procedure-machines/lookups'),
      ]);
      setMachines(machineList);
      setLookups(lookupData);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không tải được danh sách máy thủ thuật.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const filtered = useMemo(() => {
    const q = normalize(search);
    return machines.filter((m) => {
      if (facilityFilter && m.facilityId !== facilityFilter) return false;
      if (departmentFilter && m.departmentId !== departmentFilter) return false;
      if (statusFilter && m.status !== statusFilter) return false;
      if (q) {
        const hay = normalize(
          `${m.machineCode} ${m.machineName} ${m.roomName || ''} ${m.departmentName || ''} ${m.facilityName || ''}`
        );
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }, [machines, search, facilityFilter, departmentFilter, statusFilter]);

  async function handleSave(input: SaveProcedureMachineInput) {
    setSaving(true);
    setSaveError('');
    try {
      if (editing) {
        await procedureMachineApi.update(editing.machineId, input);
        setNotice(`Đã cập nhật máy ${input.code}.`);
      } else {
        const created = await procedureMachineApi.create(input);
        setNotice(`Đã tạo máy ${created.machineCode} thành công (đã cấp Machine API Key).`);
      }
      setFormOpen(false);
      await load();
    } catch (err) {
      setSaveError(err instanceof Error ? err.message : 'Không lưu được thông tin máy.');
    } finally {
      setSaving(false);
    }
  }

  async function handleStatusToggle(m: ProcedureMachineItem) {
    const next: 'active' | 'maintenance' = m.status === 'active' ? 'maintenance' : 'active';
    setError('');
    try {
      await procedureMachineApi.setStatus(m.machineId, next);
      setNotice(
        next === 'maintenance'
          ? `Đã chuyển máy ${m.machineCode} sang chế độ Bảo trì.`
          : `Đã kích hoạt lại máy ${m.machineCode}.`
      );
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không đổi được trạng thái máy.');
    }
  }

  async function handleCopyKey(m: ProcedureMachineItem) {
    if (!m.machineApiKey) return;
    try {
      await navigator.clipboard.writeText(m.machineApiKey);
      setCopiedId(m.machineId);
      window.setTimeout(() => setCopiedId(''), 2000);
    } catch {
      // ignore clipboard errors
    }
  }

  return (
    <section className="directory-page workspace-list-page">
      <header className="directory-heading">
        <div>
          <span className="eyebrow">THIẾT BỊ Y TẾ & ĐỒNG BỘ THỦ THUẬT</span>
          <h1>Danh mục Máy thủ thuật</h1>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Link
            to="/machine-simulator"
            target="_blank"
            rel="noopener noreferrer"
            className="button"
          >
            Mở Máy Giả Lập (Tab mới) ↗
          </Link>
          <button
            type="button"
            className="button primary"
            disabled={loading}
            onClick={() => {
              setEditing(undefined);
              setSaveError('');
              setFormOpen(true);
            }}
          >
            <Icon name="plus" size={16} />
            Thêm máy mới
          </button>
        </div>
      </header>

      {error && <Alert>{error}</Alert>}
      {notice && (
        <Alert variant="success">
          {notice}
          <button className="icon-button" aria-label="Đóng" onClick={() => setNotice('')}>
            <Icon name="close" size={15} />
          </button>
        </Alert>
      )}

      <div className="directory-card">
        <div className="directory-filters">
          <label className="directory-search">
            Tìm kiếm máy
            <span>
              <Icon name="search" size={16} />
              <input
                type="search"
                placeholder="Mã máy, tên máy, phòng đặt máy..."
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </span>
          </label>
          <label>
            Cơ sở
            <select value={facilityFilter} onChange={(e) => setFacilityFilter(e.target.value)}>
              <option value="">Tất cả cơ sở</option>
              {(lookups?.facilities || []).map((f) => (
                <option key={f.facilityId} value={f.facilityId}>
                  {f.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            Khoa quản lý
            <select value={departmentFilter} onChange={(e) => setDepartmentFilter(e.target.value)}>
              <option value="">Tất cả khoa</option>
              {(lookups?.departments || []).map((d) => (
                <option key={d.departmentId} value={d.departmentId}>
                  {d.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            Trạng thái
            <select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
              <option value="">Tất cả</option>
              <option value="active">Hoạt động</option>
              <option value="maintenance">Đang bảo trì</option>
              <option value="retired">Ngừng sử dụng</option>
            </select>
          </label>
        </div>

        {loading ? (
          <div className="py-8 text-center text-sm text-slate-500">Đang tải danh sách máy…</div>
        ) : filtered.length === 0 ? (
          <div className="py-8 text-center text-sm text-slate-500">
            Chưa có máy thủ thuật nào. Bấm <strong>+ Thêm máy mới</strong> để khai báo thiết bị.
          </div>
        ) : (
        <DataTable<ProcedureMachineItem>
          rows={filtered}
          rowKey={(m) => m.machineId}
          emptyMessage="Chưa có máy thủ thuật nào."
          columns={[
            {
              key: 'machine',
              label: 'Máy thủ thuật',
              render: (m) => (
                <div>
                  <div className="font-semibold text-slate-900">{m.machineName}</div>
                  <div className="text-xs text-slate-500 font-mono">
                    {m.machineCode} · {MACHINE_TYPE_LABELS[m.machineType as MachineType] || m.machineType}
                  </div>
                </div>
              ),
            },
            {
              key: 'location',
              label: 'Vị trí (Cơ sở / Khoa / Phòng)',
              render: (m) => (
                <div className="text-xs space-y-0.5">
                  <div className="font-medium text-slate-800">{m.roomName || 'Chưa ghi tên phòng'}</div>
                  <div className="text-slate-500">
                    {m.departmentName || 'Dùng chung'} · {m.facilityName || 'Mọi cơ sở'}
                  </div>
                </div>
              ),
            },
            {
              key: 'services',
              label: 'Dịch vụ hỗ trợ',
              render: (m) =>
                m.supportedServiceNames.length > 0 ? (
                  <div className="text-xs text-slate-700 max-w-xs truncate" title={m.supportedServiceNames.join(', ')}>
                    {m.supportedServiceNames.join(', ')}
                  </div>
                ) : (
                  <span className="text-xs text-slate-400 italic">Mọi dịch vụ dùng máy</span>
                ),
            },
            {
              key: 'calibration',
              label: 'Kiểm định',
              render: (m) =>
                m.calibrationExpiryDate ? (
                  <span
                    className={`text-xs font-medium ${
                      m.isCalibrationExpired ? 'text-rose-700 font-semibold' : 'text-slate-700'
                    }`}
                  >
                    {formatDateOnly(m.calibrationExpiryDate)}
                    {m.isCalibrationExpired ? ' (Hết hạn)' : ''}
                  </span>
                ) : (
                  <span className="text-xs text-slate-400">Không giới hạn</span>
                ),
            },
            {
              key: 'runtime',
              label: 'Trạng thái',
              render: (m) => (
                <div className="space-y-1 text-xs">
                  <span
                    className={`inline-flex items-center px-2 py-0.5 rounded border font-medium ${
                      m.status === 'active'
                        ? 'bg-emerald-50 text-emerald-700 border-emerald-200'
                        : m.status === 'maintenance'
                          ? 'bg-amber-50 text-amber-800 border-amber-200'
                          : 'bg-slate-100 text-slate-600 border-slate-200'
                    }`}
                  >
                    {MACHINE_STATUS_LABELS[m.status as MachineStatus] || m.status}
                  </span>
                  {m.activeSession && (
                    <div className="text-indigo-700 font-semibold">
                      ● Đang nạp {m.activeSession.slipNumber} ({m.activeSession.sessionStatus})
                    </div>
                  )}
                </div>
              ),
            },
            {
              key: 'apiKey',
              label: 'Machine Key',
              render: (m) =>
                m.machineApiKey ? (
                  <button
                    type="button"
                    className="text-xs font-mono text-sky-700 hover:underline"
                    onClick={() => void handleCopyKey(m)}
                    title="Bấm để sao chép khóa thiết bị"
                  >
                    {copiedId === m.machineId
                      ? 'Đã sao chép!'
                      : `${m.machineApiKey.slice(0, 10)}…`}
                  </button>
                ) : (
                  <span className="text-xs text-slate-400">—</span>
                ),
            },
            {
              key: 'actions',
              label: 'Thao tác',
              render: (m) => (
                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    className="button text-xs"
                    onClick={() => {
                      setEditing(m);
                      setSaveError('');
                      setFormOpen(true);
                    }}
                  >
                    Sửa
                  </button>
                  {m.status !== 'retired' && (
                    <button
                      type="button"
                      className="button text-xs"
                      onClick={() => void handleStatusToggle(m)}
                    >
                      {m.status === 'active' ? 'Bảo trì' : 'Kích hoạt'}
                    </button>
                  )}
                </div>
              ),
            },
          ]}
        />
        )}
      </div>

      {formOpen && lookups && (
        <ProcedureMachineFormModal
          initial={editing}
          facilities={lookups.facilities || []}
          departments={lookups.departments || []}
          services={lookups.services || []}
          busy={saving}
          error={saveError}
          onSave={handleSave}
          onClose={() => setFormOpen(false)}
        />
      )}
    </section>
  );
}
