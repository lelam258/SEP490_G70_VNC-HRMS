import { useMemo, useState, type FormEvent } from 'react';
import type { Department, FacilityOption } from '../../services/departmentApi';
import Alert from '../ui/Alert';

function collapseSpaces(val: string): string {
  return val.trim().replace(/\s+/g, ' ');
}

export default function DepartmentForm({
  initial,
  facilities = [],
  existingDepartments = [],
  onSave,
  onClose,
  busy,
  error,
}: {
  initial?: { code: string; name: string; status: string; facilityIds?: string[] };
  facilities?: FacilityOption[];
  existingDepartments?: Department[];
  onSave: (value: {
    code: string;
    name: string;
    status: string;
    facilityIds?: string[];
    activeNameConflictResolution?: 'keep_old_code' | 'use_new_code';
  }) => Promise<void>;
  onClose: () => void;
  busy: boolean;
  error: string;
}) {
  const [code, setCode] = useState(initial?.code || '');
  const [name, setName] = useState(initial?.name || '');
  const [status, setStatus] = useState(initial?.status || 'active');
  const [activeConflictChoice, setActiveConflictChoice] = useState<
    'keep_old_code' | 'use_new_code'
  >('keep_old_code');

  const allFacIds = facilities.map((f) => f.id);
  const initialSelection =
    initial?.facilityIds && initial.facilityIds.length > 0
      ? initial.facilityIds.length >= allFacIds.length && allFacIds.length >= 2
        ? 'BOTH'
        : initial.facilityIds[0]
      : 'BOTH';

  const [facilityChoice, setFacilityChoice] = useState<string>(initialSelection);
  const [validationError, setValidationError] = useState('');

  const matchedSameNameDept = useMemo(() => {
    if (initial) return undefined;
    const cleanName = collapseSpaces(name).toLowerCase();
    const cleanCode = code.trim().toUpperCase();
    if (!cleanName) return undefined;
    return existingDepartments.find(
      (d) =>
        collapseSpaces(d.name).toLowerCase() === cleanName &&
        d.code.toUpperCase() !== cleanCode
    );
  }, [initial, name, code, existingDepartments]);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!code.trim() || !name.trim()) {
      setValidationError('Mã và tên khoa/phòng không được để trống.');
      return;
    }
    setValidationError('');
    const resolvedFacilityIds =
      facilities.length === 0
        ? undefined
        : facilityChoice === 'BOTH'
          ? allFacIds
          : [facilityChoice];

    const activeNameConflictResolution =
      matchedSameNameDept && matchedSameNameDept.status === 'active'
        ? activeConflictChoice
        : undefined;

    if (!busy) {
      void onSave({
        code: code.trim(),
        name: name.trim(),
        status,
        facilityIds: resolvedFacilityIds,
        activeNameConflictResolution,
      });
    }
  }

  return (
    <form onSubmit={submit}>
      <div className="form-section">
        <div className="form-grid">
          <div>
            <label htmlFor="department-code">Mã khoa/phòng</label>
            <input
              id="department-code"
              required
              maxLength={20}
              value={code}
              onChange={(e) => setCode(e.target.value)}
            />
          </div>
          <div>
            <label htmlFor="department-name">Tên khoa/phòng</label>
            <input
              id="department-name"
              required
              maxLength={100}
              value={name}
              onChange={(e) => setName(e.target.value)}
            />
          </div>
        </div>

        {matchedSameNameDept && matchedSameNameDept.status === 'inactive' && (
          <div className="mt-3 rounded-md border border-sky-200 bg-sky-50 px-3 py-2 text-xs text-sky-900">
            Khoa <strong>{matchedSameNameDept.name}</strong> đang ở trạng thái ngừng hoạt động (mã cũ:{' '}
            <code className="font-mono font-semibold">{matchedSameNameDept.code}</code>). Khi lưu, hệ
            thống sẽ <strong>đổi trực tiếp sang mã mới</strong>{' '}
            <code className="font-mono font-semibold">{code.trim().toUpperCase() || '...'}</code> và
            kích hoạt lại.
          </div>
        )}

        {matchedSameNameDept && matchedSameNameDept.status === 'active' && (
          <div className="mt-3 rounded-md border border-amber-300 bg-amber-50 px-3 py-2.5 text-xs text-amber-950 space-y-2">
            <div>
              Khoa <strong>{matchedSameNameDept.name}</strong> hiện đang hoạt động với mã{' '}
              <code className="font-mono font-semibold">{matchedSameNameDept.code}</code>. Bạn muốn xử
              lý mã như thế nào?
            </div>
            <div className="flex flex-wrap items-center gap-4">
              <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                <input
                  type="radio"
                  name="single-dept-active-conflict"
                  checked={activeConflictChoice === 'keep_old_code'}
                  onChange={() => setActiveConflictChoice('keep_old_code')}
                />
                Giữ mã cũ ({matchedSameNameDept.code})
              </label>
              <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                <input
                  type="radio"
                  name="single-dept-active-conflict"
                  checked={activeConflictChoice === 'use_new_code'}
                  onChange={() => setActiveConflictChoice('use_new_code')}
                />
                Đổi sang mã mới ({code.trim().toUpperCase() || '...'})
              </label>
            </div>
          </div>
        )}

        {facilities.length > 0 && (
          <div className="mt-4">
            <label htmlFor="department-facility">Thuộc cơ sở</label>
            <select
              id="department-facility"
              value={facilityChoice}
              onChange={(e) => setFacilityChoice(e.target.value)}
            >
              {facilities.length >= 2 && (
                <option value="BOTH">
                  Cả hai ({facilities.map((f) => f.name).join(' & ')})
                </option>
              )}
              {facilities.map((f) => (
                <option key={f.id} value={f.id}>
                  Chỉ thuộc {f.name}
                </option>
              ))}
            </select>
          </div>
        )}

        {initial && (
          <div className="mt-4">
            <label htmlFor="department-status">Trạng thái</label>
            <select
              id="department-status"
              value={status}
              onChange={(e) => setStatus(e.target.value)}
            >
              <option value="active">Hoạt động</option>
              <option value="inactive">Ngừng hoạt động</option>
            </select>
          </div>
        )}
        {(validationError || error) && <Alert>{validationError || error}</Alert>}
      </div>
      <div className="form-actions">
        <button className="button" type="button" disabled={busy} onClick={onClose}>
          Hủy
        </button>
        <button className="button primary" disabled={busy}>
          {busy ? 'Đang lưu…' : 'Lưu khoa/phòng'}
        </button>
      </div>
    </form>
  );
}
