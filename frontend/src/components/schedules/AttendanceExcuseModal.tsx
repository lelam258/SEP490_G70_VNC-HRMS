import { useCallback, useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import Modal from '../ui/Modal';
import Icon from '../ui/Icon';
import { attendanceExcuseApi, resolveUploadUrl } from '../../services/attendanceExcuseApi';
import {
  EXCUSE_SESSION_LABELS,
  EXCUSE_STATUS_LABELS,
  EXCUSE_TYPE_LABELS,
  type AttendanceExcuseItem,
  type ExcuseShiftSession,
  type ExcuseType,
  type MyAttendanceExcuseOverview,
} from '../../types/attendanceExcuse';
import { formatVietnamDateTime } from '../../utils/leaveRules';
import '../../styles/attendance-excuse.css';

function formatVnDate(isoDate?: string | null) {
  if (!isoDate) return '—';
  const parts = isoDate.split('-');
  return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : isoDate;
}

function formatFileSize(bytes: number) {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

function currentMonthVn() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Bangkok' }).format(new Date()).slice(0, 7);
}

type Props = {
  open: boolean;
  onClose: () => void;
  onUpdated?: (overview: MyAttendanceExcuseOverview) => void;
};

export default function AttendanceExcuseModal({ open, onClose, onUpdated }: Props) {
  const [activeTab, setActiveTab] = useState<'form' | 'history'>('form');
  const [month, setMonth] = useState(currentMonthVn);
  const [overview, setOverview] = useState<MyAttendanceExcuseOverview | null>(null);
  const [loading, setLoading] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');

  const [excuseType, setExcuseType] = useState<ExcuseType>('late');
  const [shiftSession, setShiftSession] = useState<ExcuseShiftSession>('morning');
  const [reason, setReason] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [previewUrl, setPreviewUrl] = useState('');
  const [lightbox, setLightbox] = useState<AttendanceExcuseItem | null>(null);
  const [previewLightbox, setPreviewLightbox] = useState(false);

  const fileInputRef = useRef<HTMLInputElement>(null);

  const isCurrentMonth = !overview || month === overview.today.slice(0, 7);

  const loadOverview = useCallback(async (targetMonth: string) => {
    setLoading(true);
    setError('');
    try {
      const data = await attendanceExcuseApi.getMyOverview(targetMonth);
      setOverview(data);
      const shifts = data.todayScheduledShifts ?? [];
      if (shifts.length === 1) {
        setShiftSession(shifts[0] === 'afternoon' ? 'afternoon' : 'morning');
      }
      if (targetMonth === data.today.slice(0, 7)) {
        onUpdated?.(data);
      }
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Không tải được thông tin xin phép đi muộn / về sớm.');
    } finally {
      setLoading(false);
    }
  }, [onUpdated]);

  useEffect(() => {
    if (!open) return;
    setSuccess('');
    void loadOverview(month);
  }, [open, month, loadOverview]);

  useEffect(() => {
    return () => {
      if (previewUrl) URL.revokeObjectURL(previewUrl);
    };
  }, [previewUrl]);

  if (!open) return null;

  function clearSelectedFile() {
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    setFile(null);
    setPreviewUrl('');
    if (fileInputRef.current) fileInputRef.current.value = '';
  }

  function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
    const selected = event.target.files?.[0] ?? null;
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    if (!selected) {
      setFile(null);
      setPreviewUrl('');
      return;
    }
    if (!['image/jpeg', 'image/png'].includes(selected.type)) {
      setError('Chỉ hỗ trợ tệp ảnh JPG hoặc PNG.');
      event.target.value = '';
      setFile(null);
      setPreviewUrl('');
      return;
    }
    if (selected.size > 5 * 1024 * 1024) {
      setError('Ảnh minh chứng vượt quá dung lượng tối đa 5 MB.');
      event.target.value = '';
      setFile(null);
      setPreviewUrl('');
      return;
    }
    setError('');
    setFile(selected);
    setPreviewUrl(URL.createObjectURL(selected));
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (!overview) return;
    if (reason.trim().length < 5) {
      setError('Vui lòng nhập lý do cụ thể (tối thiểu 5 ký tự).');
      return;
    }
    if (!file) {
      setError('Vui lòng chọn ảnh chụp minh chứng đã xin phép để hệ thống miễn trừ lỗi phạt.');
      return;
    }

    setSubmitting(true);
    setError('');
    setSuccess('');
    try {
      await attendanceExcuseApi.createMyExcuse({
        excuseDate: overview.today,
        excuseType,
        shiftSession,
        reason: reason.trim(),
        proofImage: file,
      });
      setReason('');
      clearSelectedFile();
      setSuccess('Đã ghi nhận đơn xin phép hôm nay (miễn phạt tự động, đã lưu để Admin / Kế toán hậu kiểm).');
      const currentM = overview.today.slice(0, 7);
      setMonth(currentM);
      await loadOverview(currentM);
      setActiveTab('history');
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Không thể gửi đơn xin phép.');
    } finally {
      setSubmitting(false);
    }
  }

  const remaining = overview?.remainingCount ?? 0;
  const limit = overview?.monthlyLimit ?? 4;
  const used = overview?.usedCount ?? 0;
  const todayShifts = overview?.todayScheduledShifts ?? [];
  const hasMorningToday = todayShifts.includes('morning');
  const hasAfternoonToday = todayShifts.includes('afternoon');
  const hasScheduleToday = overview?.hasScheduleToday ?? false;
  const canSubmit = !!overview && isCurrentMonth && hasScheduleToday && remaining > 0 && !overview.payrollLocked && !submitting;
  const formattedMonthLabel = month.split('-').reverse().join('/');
  const todayScheduleSummary = !overview
    ? ''
    : overview.hasApprovedFullDayLeaveToday
      ? 'Đang nghỉ phép đã duyệt'
      : !hasScheduleToday
        ? 'Không có lịch làm việc'
        : hasMorningToday && hasAfternoonToday
          ? 'Ca sáng & Ca chiều'
          : hasMorningToday
            ? 'Ca sáng'
            : 'Ca chiều';

  return (
    <>
      <Modal
        className="excuse-dialog"
        maxWidth="880px"
        title="Xin phép đi muộn / về sớm"
        subtitle="Nộp đúng ngày kèm ảnh minh chứng để miễn phạt tự động (tối đa 4 lượt/tháng, làm mới mùng 1)."
        busy={submitting}
        onClose={onClose}
      >
        <div className="excuse-modal-wrap">
          <div className={`excuse-quota-banner${overview && remaining <= 0 ? ' exhausted' : ''}`}>
            <div className="excuse-quota-left">
              <div className="excuse-quota-top">
                <span className="excuse-quota-pill">
                  <Icon name="clock" size={15} />
                  {overview
                    ? `Còn ${remaining} / ${limit} lượt · Tháng ${overview.month.split('-').reverse().join('/')}`
                    : 'Đang tải hạn mức…'}
                </span>
                {overview && (
                  <span className="excuse-quota-dots" aria-hidden="true" title={`Đã dùng ${used}/${limit} lượt`}>
                    {Array.from({ length: limit }).map((_, idx) => (
                      <span
                        key={idx}
                        className={`excuse-quota-dot${idx < used ? ' used' : ''}`}
                      />
                    ))}
                  </span>
                )}
              </div>
            </div>
            {overview && (
              <div className="excuse-date-chip">
                <Icon name="calendar" size={14} />
                <span>
                  Hôm nay: <strong>{formatVnDate(overview.today)}</strong> ·{' '}
                  <strong style={{ color: hasScheduleToday ? '#0f766e' : '#b45309' }}>
                    {todayScheduleSummary}
                  </strong>
                </span>
              </div>
            )}
          </div>

          <div className="excuse-tabs" role="tablist" aria-label="Chế độ xem đơn xin phép">
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'form'}
              className={`excuse-tab-btn${activeTab === 'form' ? ' active' : ''}`}
              onClick={() => {
                setActiveTab('form');
                if (overview && !isCurrentMonth) setMonth(overview.today.slice(0, 7));
              }}
            >
              <Icon name="plus" size={15} />
              <span>Nộp đơn hôm nay</span>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'history'}
              className={`excuse-tab-btn${activeTab === 'history' ? ' active' : ''}`}
              onClick={() => setActiveTab('history')}
            >
              <Icon name="fileText" size={15} />
              <span>Lịch sử tháng {formattedMonthLabel}</span>
              <span className="excuse-tab-count">{overview?.items.length ?? 0}</span>
            </button>
          </div>

          {error && <div className="alert error" role="alert">{error}</div>}
          {success && <div className="alert success" role="status">{success}</div>}
          {overview?.payrollLocked && (
            <div className="alert warning" role="status">
              Kỳ chấm công / lương tháng {overview.month} đã khóa nên không thể nộp thêm đơn xin phép.
            </div>
          )}

          {activeTab === 'form' ? (
            <form className="excuse-form-card" onSubmit={event => void handleSubmit(event)}>
              <div className="excuse-form-grid">
                <label className="excuse-field">
                  <span>Ngày xin phép</span>
                  <input
                    type="text"
                    value={overview ? `${formatVnDate(overview.today)} (Hôm nay)` : 'Hôm nay'}
                    disabled
                  />
                </label>

                <label className="excuse-field">
                  <span>Loại xin phép *</span>
                  <select
                    value={excuseType}
                    disabled={!canSubmit}
                    onChange={e => setExcuseType(e.target.value as ExcuseType)}
                  >
                    <option value="late">Đi muộn</option>
                    <option value="early">Về sớm</option>
                    <option value="both">Đi muộn &amp; Về sớm</option>
                  </select>
                </label>

                <label className="excuse-field">
                  <span>Ca áp dụng *</span>
                  <select
                    value={shiftSession}
                    disabled={!canSubmit}
                    onChange={e => setShiftSession(e.target.value as ExcuseShiftSession)}
                  >
                    <option value="morning" disabled={hasScheduleToday && !hasMorningToday}>
                      Ca sáng{hasScheduleToday && !hasMorningToday ? ' (không có lịch)' : ''}
                    </option>
                    <option value="afternoon" disabled={hasScheduleToday && !hasAfternoonToday}>
                      Ca chiều{hasScheduleToday && !hasAfternoonToday ? ' (không có lịch)' : ''}
                    </option>
                    <option value="full_day" disabled={hasScheduleToday && (!hasMorningToday || !hasAfternoonToday)}>
                      Cả ngày{hasScheduleToday && (!hasMorningToday || !hasAfternoonToday) ? ' (cần đủ 2 ca)' : ''}
                    </option>
                  </select>
                </label>
              </div>

              <label className="excuse-field">
                <span className="excuse-field-label-row">
                  <span>Lý do cụ thể *</span>
                  <span className="excuse-char-count">{reason.length}/500</span>
                </span>
                <textarea
                  required
                  minLength={5}
                  maxLength={500}
                  disabled={!canSubmit}
                  value={reason}
                  onChange={e => setReason(e.target.value)}
                  placeholder="Ví dụ: Đã báo Trưởng khoa xin đến muộn 15 phút do kẹt xe / có việc gia đình đột xuất..."
                />
              </label>

              <div className="excuse-field">
                <span>Ảnh minh chứng đã xin phép *</span>
                <input
                  ref={fileInputRef}
                  type="file"
                  accept="image/jpeg,image/png"
                  className="excuse-hidden-file"
                  disabled={!canSubmit}
                  onChange={handleFileChange}
                />
                <div className={`excuse-upload-dropzone${file ? ' has-file' : ''}${!canSubmit ? ' disabled' : ''}`}>
                  <div className="excuse-upload-info">
                    {previewUrl ? (
                      <img
                        src={previewUrl}
                        alt="Ảnh minh chứng xem trước"
                        className="excuse-upload-preview"
                        title="Bấm để phóng to ảnh"
                        onClick={() => setPreviewLightbox(true)}
                      />
                    ) : (
                      <div className="excuse-upload-icon">
                        <Icon name="camera" size={20} />
                      </div>
                    )}
                    <div className="excuse-upload-text">
                      <span className="excuse-upload-title">
                        {file ? file.name : 'Chưa chọn ảnh minh chứng'}
                      </span>
                      <span className="excuse-upload-sub">
                        {file
                          ? `${formatFileSize(file.size)} · Bấm vào ảnh để xem rõ hơn`
                          : 'Chụp tin nhắn Zalo / SMS đã báo quản lý · Hỗ trợ JPG, PNG tối đa 5 MB'}
                      </span>
                    </div>
                  </div>
                  <div className="excuse-upload-actions">
                    <button
                      type="button"
                      className="excuse-pick-btn"
                      disabled={!canSubmit}
                      onClick={() => fileInputRef.current?.click()}
                    >
                      <Icon name="camera" size={14} />
                      <span>{file ? 'Đổi ảnh' : 'Chọn ảnh'}</span>
                    </button>
                    {file && (
                      <button
                        type="button"
                        className="excuse-remove-btn"
                        disabled={!canSubmit}
                        onClick={clearSelectedFile}
                      >
                        Xóa
                      </button>
                    )}
                  </div>
                </div>
              </div>

              <div className="excuse-form-footer">
                <span style={{ fontSize: 12.5, color: (overview && (remaining <= 0 || !hasScheduleToday)) ? '#b91c1c' : '#64748b' }}>
                  {overview && !hasScheduleToday
                    ? 'Không có lịch làm việc hôm nay nên không thể nộp đơn.'
                    : overview && remaining <= 0
                      ? 'Bạn đã sử dụng hết 4/4 lượt xin phép trong tháng này.'
                      : 'Chỉ chấp nhận đơn gửi đúng ngày hôm nay.'}
                </span>
                <div className="excuse-footer-actions">
                  <button type="button" className="excuse-secondary-btn" disabled={submitting} onClick={onClose}>
                    Đóng
                  </button>
                  <button type="submit" className="excuse-submit-btn" disabled={!canSubmit}>
                    <Icon name="check" size={15} />
                    <span>{submitting ? 'Đang gửi…' : 'Nộp đơn xin phép hôm nay'}</span>
                  </button>
                </div>
              </div>
            </form>
          ) : (
            <div className="excuse-history-section">
              <div className="excuse-history-header">
                <h4>
                  Danh sách đơn tháng {formattedMonthLabel} ({overview?.items.length ?? 0} đơn)
                </h4>
                <div className="excuse-month-picker">
                  <span>Xem tháng:</span>
                  <input
                    type="month"
                    value={month}
                    onChange={e => { if (e.target.value) setMonth(e.target.value); }}
                  />
                </div>
              </div>

              <div className="excuse-table-wrap">
                {loading && !overview ? (
                  <div className="excuse-empty-state">
                    <p>Đang tải danh sách đơn xin phép…</p>
                  </div>
                ) : !overview || overview.items.length === 0 ? (
                  <div className="excuse-empty-state">
                    <Icon name="fileText" size={28} />
                    <p>Chưa có đơn xin phép đi muộn / về sớm nào trong tháng {formattedMonthLabel}.</p>
                    {isCurrentMonth && hasScheduleToday && remaining > 0 && !overview?.payrollLocked && (
                      <button
                        type="button"
                        className="excuse-pick-btn"
                        style={{ marginTop: 4 }}
                        onClick={() => setActiveTab('form')}
                      >
                        <Icon name="plus" size={14} />
                        <span>Nộp đơn xin phép hôm nay</span>
                      </button>
                    )}
                  </div>
                ) : (
                  <table className="excuse-table">
                    <thead>
                      <tr>
                        <th>Ngày</th>
                        <th>Loại &amp; Ca</th>
                        <th>Lý do</th>
                        <th>Ảnh xin phép</th>
                        <th>Còn lại</th>
                        <th>Thời gian gửi</th>
                        <th>Trạng thái</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.items.map(item => (
                        <tr key={item.excuseId}>
                          <td style={{ whiteSpace: 'nowrap', fontWeight: 600 }}>{formatVnDate(item.excuseDate)}</td>
                          <td>
                            <span className={`excuse-badge type-${item.excuseType}`}>
                              {EXCUSE_TYPE_LABELS[item.excuseType] || item.excuseType}
                            </span>
                            <div style={{ fontSize: 11.5, color: '#64748b', marginTop: 3 }}>
                              {EXCUSE_SESSION_LABELS[item.shiftSession] || item.shiftSession}
                            </div>
                          </td>
                          <td style={{ maxWidth: 210, wordBreak: 'break-word' }}>
                            {item.reason}
                            {item.status === 'invalidated' && item.reviewNote && (
                              <div style={{ fontSize: 11.5, color: '#b91c1c', marginTop: 3 }}>
                                Lý do hủy hiệu lực: {item.reviewNote}
                              </div>
                            )}
                          </td>
                          <td>
                            <button
                              type="button"
                              className="excuse-thumb-btn"
                              onClick={() => setLightbox(item)}
                              title="Xem ảnh minh chứng kích thước lớn"
                            >
                              <img
                                src={resolveUploadUrl(item.proofImageUrl)}
                                alt="Minh chứng"
                                className="excuse-thumb-img"
                              />
                              <span>Xem ảnh</span>
                            </button>
                          </td>
                          <td style={{ whiteSpace: 'nowrap', fontWeight: 700, color: '#0f766e' }}>
                            {item.remainingCountInMonth}/{item.monthlyLimit}
                          </td>
                          <td style={{ whiteSpace: 'nowrap', fontSize: 12, color: '#475569' }}>
                            {formatVietnamDateTime(item.createdAt)}
                          </td>
                          <td>
                            <span className={`excuse-badge ${item.status}`}>
                              {EXCUSE_STATUS_LABELS[item.status] || item.status}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>
            </div>
          )}
        </div>
      </Modal>

      {(lightbox || (previewLightbox && previewUrl)) && (
        <div
          className="excuse-lightbox-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label="Ảnh minh chứng xin phép"
          onClick={() => { setLightbox(null); setPreviewLightbox(false); }}
        >
          <div className="excuse-lightbox-card" onClick={e => e.stopPropagation()}>
            <div className="excuse-lightbox-bar">
              <span>
                {lightbox
                  ? `Ảnh minh chứng · ${formatVnDate(lightbox.excuseDate)} · ${EXCUSE_TYPE_LABELS[lightbox.excuseType] || lightbox.excuseType}`
                  : `Xem trước ảnh minh chứng · ${file?.name || ''}`}
              </span>
              <button
                type="button"
                onClick={() => { setLightbox(null); setPreviewLightbox(false); }}
                style={{ border: 'none', background: 'transparent', cursor: 'pointer', fontSize: 18 }}
              >
                ×
              </button>
            </div>
            <div className="excuse-lightbox-body">
              <img
                src={lightbox ? resolveUploadUrl(lightbox.proofImageUrl) : previewUrl}
                alt="Ảnh minh chứng xin phép"
              />
            </div>
          </div>
        </div>
      )}
    </>
  );
}
