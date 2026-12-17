import type { ReactNode } from 'react';
import { attendanceLabel } from '../../utils/attendance';

const labels: Record<string, string> = {
  staffId: 'Nhân viên', facilityId: 'Cơ sở', departmentId: 'Khoa/phòng', userId: 'Tài khoản',
  confirmedBy: 'Người xác nhận', reconciledBy: 'Người đối chiếu', correctedBy: 'Người điều chỉnh',
  lockedBy: 'Người khóa', recordedBy: 'Người ghi nhận', actorId: 'Người thao tác',
  workDate: 'Ngày làm việc', payMonth: 'Tháng công', shiftType: 'Ca làm việc', shift: 'Ca làm việc',
  status: 'Trạng thái', pairs: 'Các cặp Vào/Ra', correctionReason: 'Lý do điều chỉnh',
  reason: 'Lý do', note: 'Ghi chú', rowId: 'Mã dòng nhập', actualHours: 'Giờ làm thực tế',
  source: 'Nguồn', checkIn: 'Giờ vào', checkOut: 'Giờ ra', in: 'Vào', out: 'Ra',
  action: 'Phương án xử lý', reconcileNote: 'Ghi chú đối chiếu', fullName: 'Họ tên',
  staffCode: 'Mã nhân viên', username: 'Tên đăng nhập', role: 'Vai trò', detail: 'Nội dung',
  date: 'Ngày', actualEndAt: 'Giờ kết thúc thực tế', patientConfirmed: 'Có bệnh nhân xác nhận', transferConsent: 'Đồng ý điều chuyển',
  confirmedAt: 'Thời điểm xác nhận', reconciledAt: 'Thời điểm đối chiếu', lockedAt: 'Thời điểm khóa', importDate: 'Thời điểm nhập',
  importedBy: 'Người nhập', fileName: 'Tên tệp', deviceSource: 'Nguồn máy chấm công', dateOrder: 'Định dạng ngày',
  totalRows: 'Tổng số dòng', successRows: 'Số dòng hợp lệ', errorRows: 'Số dòng lỗi',
  deviationReason: 'Lý do chênh lệch', reviewNote: 'Ghi chú duyệt', supervisorEvidence: 'Xác nhận của người phụ trách',
  sourceReference: 'Tham chiếu nguồn', shiftCategory: 'Loại ca trực', shiftDate: 'Ngày trực', shiftStart: 'Giờ bắt đầu ca', shiftEnd: 'Giờ kết thúc ca',
  // Tổng hợp khi khóa bảng công tháng
  totals: 'Tổng hợp tháng', departmentTotals: 'Tổng theo khoa/phòng', facilityTotals: 'Tổng theo cơ sở', staffSummaries: 'Tổng theo nhân viên',
  totalStaff: 'Tổng số nhân viên', staffCount: 'Số nhân viên', name: 'Tên', staffName: 'Họ tên', departmentName: 'Khoa/phòng', facilityName: 'Cơ sở',
  plannedMainDays: 'Ngày công theo lịch', confirmedMainDays: 'Ngày công chính đã xác nhận',
  confirmedNoonDuties: 'Ca trực trưa đã xác nhận', confirmedEveningDuties: 'Ca trực tối đã xác nhận',
  confirmedHours: 'Giờ công đã xác nhận', overtimeHours: 'Giờ tăng ca', paidLeaveDays: 'Ngày nghỉ có lương', unpaidLeaveDays: 'Ngày nghỉ không lương',
  machineRecords: 'Bản ghi từ máy chấm công', manualRecords: 'Bản ghi nhập tay', confirmedRecords: 'Bản ghi đã xác nhận',
  flaggedRecords: 'Bản ghi cần đối chiếu', unconfirmedRecords: 'Bản ghi chưa xác nhận', missingPunchRecords: 'Bản ghi thiếu giờ vào/ra',
  pendingOnCalls: 'Ca trực chờ xác nhận', unaccountedScheduledShifts: 'Ca theo lịch chưa có chấm công',
  machineRecordCount: 'Bản ghi từ máy chấm công', manualRecordCount: 'Bản ghi nhập tay', flaggedCount: 'Bản ghi cần đối chiếu',
  unconfirmedCount: 'Bản ghi chưa xác nhận', missingPunchCount: 'Bản ghi thiếu giờ vào/ra', unaccountedScheduleCount: 'Ca theo lịch chưa có chấm công',
  completed: 'Hoàn tất', readyForPayroll: 'Sẵn sàng tính lương',
};

/** Thời điểm dạng ISO hiển thị theo giờ Việt Nam: dd/MM/yyyy HH:mm. */
function formatDateTime(value: string): string | null {
  const match = value.match(/^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/);
  if (!match) return null;
  if (/(Z|[+-]\d{2}:?\d{2})$/.test(value)) {
    const date = new Date(value);
    if (!Number.isNaN(date.getTime())) {
      return new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false })
        .format(date).replace(',', '');
    }
  }
  return `${match[3]}/${match[2]}/${match[1]} ${match[4]}:${match[5]}`;
}
const aliases: Record<string, string> = { validationstatus: 'status', timepairsjson: 'pairs' };

function normalize(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(normalize);
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.entries(value).map(([key, item]) => {
      const name = key.charAt(0).toLowerCase() + key.slice(1);
      if (name.toLowerCase() === 'timepairsjson' && typeof item === 'string') {
        try { item = JSON.parse(item); } catch { /* Preserve legacy text that is not JSON. */ }
      }
      return [aliases[name.toLowerCase()] || name, normalize(item)];
    }));
  }
  return value;
}

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const technicalFields = new Set(['id', 'rowId', 'entityId', 'importId', 'weekId', 'coverageId', 'attendanceId', 'onCallShiftId', 'version', 'expectedVersion',
  'timesheetId', 'scheduleAssignmentId', 'attendanceEvidenceId']);

function display(value: unknown, field = '', references: Record<string, string> = {}): ReactNode {
  if (value === null || value === undefined || value === '') return 'Chưa có';
  if (typeof value === 'boolean') return value ? 'Có' : 'Không';
  if (Array.isArray(value)) return value.length
    ? <ol className="audit-value-list">{value.map((item, index) => <li key={index}>{display(item, field, references)}</li>)}</ol> : 'Không có';
  if (typeof value === 'object') return <dl className="audit-value-fields">{Object.entries(value).filter(([key]) => !technicalFields.has(key)).map(([key, item]) =>
    <div key={key}><dt>{labels[key] || key}</dt><dd>{display(item, key, references)}</dd></div>)}</dl>;
  if (typeof value === 'string') {
    if (uuid.test(value)) return references[`${field.toLowerCase()}:${value.toLowerCase()}`] || 'Không có thông tin tên';
    if (field === 'in' || field === 'out' || field === 'checkIn' || field === 'checkOut') {
      const match = value.match(/^\d{4}-\d{2}-\d{2}T(\d{2}:\d{2}(?::\d{2})?)/);
      if (match) return match[1];
    }
    if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return value.split('-').reverse().join('/');
    const dateTime = formatDateTime(value);
    if (dateTime) return dateTime;
    if (field === 'payMonth' && /^\d{4}-\d{2}$/.test(value)) return value.split('-').reverse().join('/');
    if (['status', 'shiftType', 'shift', 'source', 'action'].includes(field)) return attendanceLabel(value);
  }
  return String(value);
}

function fields(value: unknown): Record<string, unknown> {
  const normalized = normalize(value);
  return normalized && typeof normalized === 'object' && !Array.isArray(normalized)
    ? normalized as Record<string, unknown> : normalized == null ? {} : { detail: normalized };
}

export default function AuditChanges({ before, after, references = {} }: { before: unknown; after: unknown; references?: Record<string, string> }) {
  const oldFields = fields(before);
  const newFields = fields(after);
  const keys = [...new Set([...Object.keys(oldFields), ...Object.keys(newFields)])].filter(key => !technicalFields.has(key));
  return <section aria-label="So sánh thay đổi">
    <h3>Nội dung thay đổi</h3>
    <p className="operations-note">“Không ghi nhận” nghĩa là sự kiện không lưu trường này, không đồng nghĩa dữ liệu đã bị xóa. Hàng tô màu có giá trị thay đổi ở cả hai phía.</p>
    {keys.length ? <div className="audit-comparison-scroll"><table className="audit-comparison">
      <thead><tr><th scope="col">Thông tin</th><th scope="col">Trước thay đổi</th><th scope="col">Sau thay đổi</th></tr></thead>
      <tbody>{keys.map(key => <tr key={key} className={key in oldFields && key in newFields && JSON.stringify(oldFields[key]) !== JSON.stringify(newFields[key]) ? 'audit-changed' : undefined}>
        <th scope="row">{labels[key] || key}</th>
        <td>{key in oldFields ? display(oldFields[key], key, references) : 'Không ghi nhận'}</td>
        <td>{key in newFields ? display(newFields[key], key, references) : 'Không ghi nhận'}</td>
      </tr>)}</tbody>
    </table></div> : <p>Sự kiện không lưu nội dung trước/sau thay đổi.</p>}
  </section>;
}
