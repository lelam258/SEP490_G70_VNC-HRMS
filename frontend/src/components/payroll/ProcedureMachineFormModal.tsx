import { useState, type FormEvent } from 'react';
import Alert from '../ui/Alert';
import Modal from '../ui/Modal';
import {
  MACHINE_TYPE_LABELS,
  type MachineTelemetryField,
  type MachineType,
  type ProcedureMachineItem,
  type SaveProcedureMachineInput,
} from '../../types/procedureMachine';
import type { ProcedureLookupDepartment, ProcedureLookupFacility } from '../../types/procedureSlip';
import type { ProcedureServiceOption } from '../../types/payroll';
import { isDepartmentInFacility } from '../../services/procedureSlipApi';

interface Props {
  initial?: ProcedureMachineItem;
  facilities: ProcedureLookupFacility[];
  departments: ProcedureLookupDepartment[];
  services: ProcedureServiceOption[];
  busy: boolean;
  error: string;
  onSave: (input: SaveProcedureMachineInput) => Promise<void>;
  onClose: () => void;
}

const DEFAULT_FIELDS_BY_TYPE: Record<string, MachineTelemetryField[]> = {
  laser: [
    { key: 'power', label: 'Công suất phát', unit: 'W', min: 10, max: 100 },
    { key: 'pulses', label: 'Số xung tích lũy', unit: 'xung', min: 0, max: 5000 },
    { key: 'temp', label: 'Nhiệt độ đầu chiếu', unit: '°C', min: 20, max: 42 },
  ],
  ultrasound: [
    { key: 'freq', label: 'Tần số đầu dò', unit: 'MHz', min: 3, max: 12 },
    { key: 'depth', label: 'Độ sâu khảo sát', unit: 'cm', min: 4, max: 24 },
    { key: 'gain', label: 'Độ khuếch đại', unit: '%', min: 40, max: 95 },
  ],
  endoscopy: [
    { key: 'light', label: 'Cường độ sáng', unit: '%', min: 50, max: 100 },
    { key: 'pressure', label: 'Áp lực bơm hơi', unit: 'mmHg', min: 5, max: 20 },
  ],
  xray: [
    { key: 'kvp', label: 'Điện áp bóng (kVp)', unit: 'kV', min: 40, max: 125 },
    { key: 'mas', label: 'Dòng - Thời gian', unit: 'mAs', min: 1, max: 200 },
  ],
  physiotherapy: [
    { key: 'intensity', label: 'Cường độ xung', unit: 'mA', min: 5, max: 80 },
    { key: 'temp', label: 'Nhiệt trị liệu', unit: '°C', min: 35, max: 45 },
  ],
  other: [
    { key: 'power', label: 'Mức công suất', unit: '%', min: 20, max: 100 },
    { key: 'temp', label: 'Nhiệt độ thiết bị', unit: '°C', min: 25, max: 45 },
  ],
};

export default function ProcedureMachineFormModal({
  initial,
  facilities,
  departments,
  services,
  busy,
  error,
  onSave,
  onClose,
}: Props) {
  const [code, setCode] = useState(initial?.machineCode || '');
  const [name, setName] = useState(initial?.machineName || '');
  const [machineType, setMachineType] = useState<string>(initial?.machineType || 'laser');
  const [model, setModel] = useState(initial?.model || '');
  const [serialNumber, setSerialNumber] = useState(initial?.serialNumber || '');
  const [facilityId, setFacilityId] = useState(initial?.facilityId || facilities[0]?.facilityId || '');
  const [departmentId, setDepartmentId] = useState(initial?.departmentId || '');
  const [roomName, setRoomName] = useState(initial?.roomName || '');
  const [calibrationExpiryDate, setCalibrationExpiryDate] = useState(
    initial?.calibrationExpiryDate ? initial.calibrationExpiryDate.slice(0, 10) : ''
  );
  const [status, setStatus] = useState(initial?.status || 'active');
  const [selectedServiceIds, setSelectedServiceIds] = useState<string[]>(
    initial?.supportedServiceIds || []
  );
  const [telemetryFields, setTelemetryFields] = useState<MachineTelemetryField[]>(
    initial?.telemetryFields?.length
      ? initial.telemetryFields
      : DEFAULT_FIELDS_BY_TYPE.laser
  );
  const [validationError, setValidationError] = useState('');

  const machineServices = services.filter((s) => (s.executionMode || 'manual') !== 'manual');
  const filteredDepartments = facilityId
    ? departments.filter((d) => isDepartmentInFacility(d, facilityId))
    : departments;

  function handleTypeChange(nextType: string) {
    setMachineType(nextType);
    if (!initial) {
      setTelemetryFields(DEFAULT_FIELDS_BY_TYPE[nextType] || DEFAULT_FIELDS_BY_TYPE.other);
    }
  }

  function toggleService(svcId: string) {
    setSelectedServiceIds((prev) =>
      prev.includes(svcId) ? prev.filter((id) => id !== svcId) : [...prev, svcId]
    );
  }

  function addTelemetryField() {
    setTelemetryFields((prev) => [
      ...prev,
      { key: `param_${prev.length + 1}`, label: '', unit: '', min: 0, max: 100 },
    ]);
  }

  function updateTelemetryField(idx: number, patch: Partial<MachineTelemetryField>) {
    setTelemetryFields((prev) => prev.map((f, i) => (i === idx ? { ...f, ...patch } : f)));
  }

  function removeTelemetryField(idx: number) {
    setTelemetryFields((prev) => prev.filter((_, i) => i !== idx));
  }

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    const cleanCode = code.trim().toUpperCase();
    const cleanName = name.trim();
    if (!cleanCode || !cleanName) {
      setValidationError('Mã máy và tên máy thủ thuật không được để trống.');
      return;
    }
    setValidationError('');
    const validTelemetry = telemetryFields.filter((f) => f.key.trim() && f.label.trim());
    void onSave({
      code: cleanCode,
      name: cleanName,
      machineType,
      model: model.trim() || null,
      serialNumber: serialNumber.trim() || null,
      facilityId: facilityId || null,
      departmentId: departmentId || null,
      roomName: roomName.trim() || null,
      calibrationExpiryDate: calibrationExpiryDate || null,
      status,
      supportedServiceIds: selectedServiceIds,
      telemetryFields: validTelemetry,
    });
  }

  return (
    <Modal
      title={initial ? `Cập nhật máy: ${initial.machineCode}` : 'Thêm máy thủ thuật mới'}
      maxWidth="780px"
      busy={busy}
      onClose={onClose}
    >
      <form
        onSubmit={handleSubmit}
        className="space-y-4"
        style={{ padding: '20px 24px 24px' }}
      >
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">
              Mã máy <span className="text-rose-500">*</span>
            </label>
            <input
              required
              maxLength={30}
              disabled={busy}
              placeholder="VD: LASER-CS1-01"
              value={code}
              onChange={(e) => setCode(e.target.value.toUpperCase())}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm font-mono uppercase"
            />
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">
              Tên máy thủ thuật <span className="text-rose-500">*</span>
            </label>
            <input
              required
              maxLength={150}
              disabled={busy}
              placeholder="VD: Máy Laser CO2 Fractional #01"
              value={name}
              onChange={(e) => setName(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm"
            />
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">Loại thiết bị</label>
            <select
              disabled={busy}
              value={machineType}
              onChange={(e) => handleTypeChange(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm bg-white"
            >
              {(Object.keys(MACHINE_TYPE_LABELS) as MachineType[]).map((t) => (
                <option key={t} value={t}>
                  {MACHINE_TYPE_LABELS[t]}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">
              Phòng đặt máy (RoomName)
            </label>
            <input
              maxLength={100}
              disabled={busy}
              placeholder="VD: Phòng Laser 01, Phòng Siêu âm 02..."
              value={roomName}
              onChange={(e) => setRoomName(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm"
            />
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">Cơ sở</label>
            <select
              disabled={busy}
              value={facilityId}
              onChange={(e) => {
                setFacilityId(e.target.value);
                setDepartmentId('');
              }}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm bg-white"
            >
              <option value="">-- Tất cả / Chưa gắn cơ sở --</option>
              {facilities.map((f) => (
                <option key={f.facilityId} value={f.facilityId}>
                  {f.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">Khoa quản lý</label>
            <select
              disabled={busy}
              value={departmentId}
              onChange={(e) => setDepartmentId(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm bg-white"
            >
              <option value="">-- Dùng chung / Chưa gắn khoa --</option>
              {filteredDepartments.map((d) => (
                <option key={d.departmentId} value={d.departmentId}>
                  {d.deptCode} - {d.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">Model / Hãng</label>
            <input
              maxLength={100}
              disabled={busy}
              placeholder="VD: GE Voluson E10, Fotona SP..."
              value={model}
              onChange={(e) => setModel(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm"
            />
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">Số Serial</label>
            <input
              maxLength={100}
              disabled={busy}
              placeholder="VD: SN-2026-00981"
              value={serialNumber}
              onChange={(e) => setSerialNumber(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm font-mono"
            />
          </div>

          <div>
            <label className="block text-sm font-medium text-slate-700 mb-1">
              Hạn kiểm định an toàn
            </label>
            <input
              type="date"
              disabled={busy}
              value={calibrationExpiryDate}
              onChange={(e) => setCalibrationExpiryDate(e.target.value)}
              className="w-full h-10 rounded border border-slate-300 px-3 text-sm"
            />
          </div>

          {initial && (
            <div>
              <label className="block text-sm font-medium text-slate-700 mb-1">Trạng thái</label>
              <select
                disabled={busy}
                value={status}
                onChange={(e) => setStatus(e.target.value)}
                className="w-full h-10 rounded border border-slate-300 px-3 text-sm bg-white"
              >
                <option value="active">Hoạt động</option>
                <option value="maintenance">Đang bảo trì</option>
                <option value="retired">Ngừng sử dụng</option>
              </select>
            </div>
          )}
        </div>

        {/* Supported Services */}
        <div className="rounded-lg border border-slate-200 bg-slate-50/70 p-3">
          <div className="text-sm font-medium text-slate-800 mb-1">
            Dịch vụ thủ thuật hỗ trợ ({selectedServiceIds.length} đã chọn)
          </div>
          <p className="text-xs text-slate-500 mb-2">
            Chỉ liệt kê các dịch vụ có hình thức <strong>Bắt buộc máy</strong> hoặc{' '}
            <strong>Tùy chọn máy</strong>. Nếu không chọn dịch vụ nào, máy sẽ nhận mọi dịch vụ dùng
            máy trong khoa.
          </p>
          {machineServices.length === 0 ? (
            <div className="text-xs text-amber-700 italic">
              Chưa có dịch vụ thủ thuật nào cấu hình dùng máy. Hãy vào Danh mục thủ thuật để chọn
              &quot;Bắt buộc dùng máy&quot; hoặc &quot;Tùy chọn dùng máy&quot;.
            </div>
          ) : (
            <div className="max-h-36 overflow-auto grid grid-cols-1 sm:grid-cols-2 gap-1.5">
              {machineServices.map((svc) => (
                <label
                  key={svc.id}
                  className="flex items-center gap-2 rounded border border-slate-200 bg-white px-2.5 py-1.5 text-xs cursor-pointer hover:bg-sky-50"
                >
                  <input
                    type="checkbox"
                    className="shrink-0"
                    checked={selectedServiceIds.includes(svc.id)}
                    onChange={() => toggleService(svc.id)}
                  />
                  <span className="font-mono font-semibold text-slate-700 whitespace-nowrap shrink-0">
                    {svc.code}
                  </span>
                  <span className="truncate text-slate-800">{svc.name}</span>
                </label>
              ))}
            </div>
          )}
        </div>

        {/* Dynamic Telemetry Schema */}
        <div className="rounded-lg border border-slate-200 bg-slate-50/70 p-3 space-y-2">
          <div className="flex items-center justify-between">
            <div>
              <div className="text-sm font-medium text-slate-800">
                Thông số hiển thị trên Máy giả lập
              </div>
              <div className="text-xs text-slate-500">
                Khai báo các chỉ số đặc trưng của dòng máy này (tự động render trên màn hình Simulator).
              </div>
            </div>
            <button
              type="button"
              className="button text-xs"
              disabled={busy}
              onClick={addTelemetryField}
            >
              + Thêm thông số
            </button>
          </div>
          <div className="space-y-1.5">
            {telemetryFields.map((f, idx) => (
              <div key={idx} className="grid grid-cols-12 gap-1.5 items-center text-xs">
                <input
                  placeholder="Mã (power)"
                  value={f.key}
                  onChange={(e) => updateTelemetryField(idx, { key: e.target.value })}
                  className="col-span-2 h-8 rounded border border-slate-300 px-2 font-mono"
                />
                <input
                  placeholder="Tên hiển thị (Công suất)"
                  value={f.label}
                  onChange={(e) => updateTelemetryField(idx, { label: e.target.value })}
                  className="col-span-4 h-8 rounded border border-slate-300 px-2"
                />
                <input
                  placeholder="Đơn vị (W)"
                  value={f.unit}
                  onChange={(e) => updateTelemetryField(idx, { unit: e.target.value })}
                  className="col-span-2 h-8 rounded border border-slate-300 px-2"
                />
                <input
                  type="number"
                  placeholder="Min"
                  value={f.min ?? ''}
                  onChange={(e) =>
                    updateTelemetryField(idx, {
                      min: e.target.value === '' ? null : Number(e.target.value),
                    })
                  }
                  className="col-span-1 h-8 rounded border border-slate-300 px-1.5"
                />
                <input
                  type="number"
                  placeholder="Max"
                  value={f.max ?? ''}
                  onChange={(e) =>
                    updateTelemetryField(idx, {
                      max: e.target.value === '' ? null : Number(e.target.value),
                    })
                  }
                  className="col-span-2 h-8 rounded border border-slate-300 px-1.5"
                />
                <button
                  type="button"
                  className="col-span-1 text-rose-600 hover:text-rose-800 font-bold"
                  onClick={() => removeTelemetryField(idx)}
                  title="Xóa"
                >
                  ×
                </button>
              </div>
            ))}
          </div>
        </div>

        {(validationError || error) && <Alert>{validationError || error}</Alert>}

        <div className="form-actions pt-2">
          <button type="button" className="button" disabled={busy} onClick={onClose}>
            Hủy
          </button>
          <button type="submit" className="button primary" disabled={busy}>
            {busy ? 'Đang lưu…' : initial ? 'Cập nhật máy' : 'Tạo máy thủ thuật'}
          </button>
        </div>
      </form>
    </Modal>
  );
}
