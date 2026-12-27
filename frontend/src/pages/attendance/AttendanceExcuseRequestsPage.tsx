import { useCallback, useEffect, useState, type FormEvent } from 'react';
import AttendanceShell from '../../components/attendance/AttendanceShell';
import DataTable from '../../components/ui/DataTable';
import Pagination from '../../components/ui/Pagination';
import Modal from '../../components/ui/Modal';
import useApiResource from '../../hooks/useApiResource';
import { attendanceExcuseApi, resolveUploadUrl } from '../../services/attendanceExcuseApi';
import { useAuthStore } from '../../store/useAuthStore';
import type { AttendanceOptions } from '../../types/attendance';
import {
  EXCUSE_SESSION_LABELS,
  EXCUSE_STATUS_LABELS,
  EXCUSE_TYPE_LABELS,
  type AttendanceExcuseItem,
  type AttendanceExcuseList,
} from '../../types/attendanceExcuse';
import { clockTime } from '../../utils/attendance';
import { clinicToday, shortDate } from '../../utils/schedule';
import { formatVietnamDateTime } from '../../utils/leaveRules';
import '../../styles/attendance-excuse.css';

export default function AttendanceExcuseRequestsPage() {
  const role = useAuthStore(state => state.session?.user.role || '');
  const canReview = role === 'admin' || role === 'accountant';

  const [month, setMonth] = useState(() => clinicToday().slice(0, 7));
  const [facilityId, setFacilityId] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const [excuseType, setExcuseType] = useState('');
  const [status, setStatus] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const [data, setData] = useState<AttendanceExcuseList | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const [lightbox, setLightbox] = useState<AttendanceExcuseItem | null>(null);
  const [reviewTarget, setReviewTarget] = useState<{ item: AttendanceExcuseItem; action: 'invalidate' | 'restore' } | null>(null);
  const [reviewNote, setReviewNote] = useState('');
  const [reviewBusy, setReviewBusy] = useState(false);
  const [reviewError, setReviewError] = useState('');

  const options = useApiResource<AttendanceOptions>('/attendance/options');

  const loadList = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const result = await attendanceExcuseApi.listAll({
        month,
        facilityId: facilityId || undefined,
        departmentId: departmentId || undefined,
        excuseType: excuseType || undefined,
        status: status || undefined,
        search: search.trim() || undefined,
        page,
        pageSize,
      });
      setData(result);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Không tải được danh sách đơn xin đi muộn / về sớm.');
    } finally {
      setLoading(false);
    }
  }, [month, facilityId, departmentId, excuseType, status, search, page, pageSize]);

  useEffect(() => {
    void loadList();
  }, [loadList]);

  async function submitReview(event: FormEvent) {
    event.preventDefault();
    if (!reviewTarget || reviewBusy) return;
    if (reviewTarget.action === 'invalidate' && reviewNote.trim().length < 5) {
      setReviewError('Vui lòng nhập lý do đánh dấu không hợp lệ (tối thiểu 5 ký tự).');
      return;
    }

    setReviewBusy(true);
    setReviewError('');
    try {
      await attendanceExcuseApi.review(reviewTarget.item.excuseId, reviewTarget.action, reviewNote);
      setNotice(
        reviewTarget.action === 'invalidate'
          ? `Đã đánh dấu không hợp lệ đơn của ${reviewTarget.item.staffName} ngày ${shortDate(reviewTarget.item.excuseDate, true)}.`
          : `Đã khôi phục hiệu lực miễn phạt đơn của ${reviewTarget.item.staffName} ngày ${shortDate(reviewTarget.item.excuseDate, true)}.`
      );
      setReviewTarget(null);
      setReviewNote('');
      await loadList();
    } catch (cause) {
      setReviewError(cause instanceof Error ? cause.message : 'Không cập nhật được trạng thái đơn xin phép.');
    } finally {
      setReviewBusy(false);
    }
  }

  return (
    <AttendanceShell
      layout="list"
      title="Đơn xin phép đi muộn / về sớm"
      description="Lưu trữ và hậu kiểm toàn bộ đơn xin phép đi muộn / về sớm của nhân sự trên cả 2 cơ sở (tối đa 4 lượt/tháng, nộp đúng ngày kèm ảnh minh chứng)."
    >
      <section className="operations-panel workspace-list-panel">
        <div className="operations-filters">
          <label htmlFor="excuse-filter-month">
            Tháng
            <input
              id="excuse-filter-month"
              type="month"
              value={month}
              onChange={e => { if (e.target.value) { setMonth(e.target.value); setPage(1); } }}
            />
          </label>
          <label htmlFor="excuse-filter-facility">
            Cơ sở
            <select
              id="excuse-filter-facility"
              value={facilityId}
              onChange={e => { setFacilityId(e.target.value); setPage(1); }}
            >
              <option value="">Tất cả cơ sở</option>
              {options.data?.facilities.map(f => (
                <option key={f.id} value={f.id}>{f.name}</option>
              ))}
            </select>
          </label>
          <label htmlFor="excuse-filter-dept">
            Khoa / phòng
            <select
              id="excuse-filter-dept"
              value={departmentId}
              onChange={e => { setDepartmentId(e.target.value); setPage(1); }}
            >
              <option value="">Tất cả khoa / phòng</option>
              {options.data?.departments.map(d => (
                <option key={d.id} value={d.id}>{d.name}</option>
              ))}
            </select>
          </label>
          <label htmlFor="excuse-filter-type">
            Loại xin phép
            <select
              id="excuse-filter-type"
              value={excuseType}
              onChange={e => { setExcuseType(e.target.value); setPage(1); }}
            >
              <option value="">Tất cả loại</option>
              <option value="late">Đi muộn</option>
              <option value="early">Về sớm</option>
              <option value="both">Đi muộn &amp; Về sớm</option>
            </select>
          </label>
          <label htmlFor="excuse-filter-status">
            Trạng thái
            <select
              id="excuse-filter-status"
              value={status}
              onChange={e => { setStatus(e.target.value); setPage(1); }}
            >
              <option value="">Tất cả trạng thái</option>
              <option value="recorded">Đã ghi nhận · Miễn phạt</option>
              <option value="invalidated">Không hợp lệ</option>
            </select>
          </label>
          <label htmlFor="excuse-filter-search">
            Tìm kiếm
            <input
              id="excuse-filter-search"
              type="search"
              value={search}
              onChange={e => { setSearch(e.target.value); setPage(1); }}
              placeholder="Tên, mã NV hoặc lý do..."
            />
          </label>
        </div>

        {notice && <p className="alert success" role="status">{notice}</p>}
        {error && (
          <div className="alert error" role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <span>{error}</span>
            <button type="button" className="button" onClick={() => void loadList()}>Tải lại</button>
          </div>
        )}

        {data && (
          <div className="operations-stats">
            <span><strong>{data.total}</strong>Tổng đơn lọc</span>
            <span><strong>{data.recordedCount}</strong>Đã ghi nhận (miễn phạt)</span>
            <span><strong>{data.invalidatedCount}</strong>Đánh dấu không hợp lệ</span>
            <span><strong>{data.monthlyLimit} lượt</strong>Hạn mức / tháng</span>
          </div>
        )}
        {data && data.canReviewMonth === false && data.reviewLockReason && (
          <p className="alert warning" role="status">{data.reviewLockReason}</p>
        )}

        <DataTable
          rows={data?.items ?? []}
          rowKey={item => item.excuseId}
          emptyMessage={loading ? 'Đang tải danh sách đơn xin phép…' : 'Không có đơn xin phép đi muộn / về sớm nào phù hợp.'}
          columns={[
            {
              key: 'staff',
              label: 'Nhân viên',
              render: item => (
                <>
                  <strong>{item.staffName}</strong>
                  <small className="table-secondary">
                    {item.staffCode} · {item.positionName || 'Nhân sự'}
                  </small>
                  <small className="table-secondary">
                    {item.departmentName || 'Chưa phân khoa'}{item.facilityName ? ` · ${item.facilityName}` : ''}
                  </small>
                </>
              ),
            },
            {
              key: 'date',
              label: 'Ngày & Loại',
              render: item => (
                <>
                  <strong>{shortDate(item.excuseDate, true)}</strong>
                  <div style={{ marginTop: 3 }}>
                    <span className={`excuse-badge type-${item.excuseType}`}>
                      {EXCUSE_TYPE_LABELS[item.excuseType] || item.excuseType}
                    </span>
                  </div>
                  <small className="table-secondary">{EXCUSE_SESSION_LABELS[item.shiftSession] || item.shiftSession}</small>
                </>
              ),
            },
            {
              key: 'quota',
              label: 'Hạn mức tháng',
              render: item => (
                <>
                  <strong>{item.monthlyUsedCount}/{item.monthlyLimit} đã dùng</strong>
                  <small className="table-secondary">Còn {item.remainingCountInMonth} lượt</small>
                </>
              ),
            },
            {
              key: 'attendance',
              label: 'Chấm công thực tế',
              render: item => (
                item.attendanceRecordId ? (
                  <>
                    <span>{clockTime(item.actualCheckIn)} – {clockTime(item.actualCheckOut)}</span>
                    <small className="table-secondary" style={{ color: ((item.lateMinutes ?? 0) + (item.earlyMinutes ?? 0)) > 5 ? '#b45309' : undefined }}>
                      Muộn {item.lateMinutes ?? 0}p · Sớm {item.earlyMinutes ?? 0}p
                    </small>
                  </>
                ) : (
                  <small className="table-secondary">Chưa có dữ liệu máy</small>
                )
              ),
            },
            {
              key: 'reason',
              label: 'Lý do & Thời điểm gửi',
              render: item => (
                <>
                  <div style={{ maxWidth: 240, wordBreak: 'break-word' }}>{item.reason}</div>
                  <small className="table-secondary">Gửi lúc {formatVietnamDateTime(item.createdAt)}</small>
                </>
              ),
            },
            {
              key: 'proof',
              label: 'Ảnh xin phép',
              render: item => (
                <button
                  type="button"
                  className="excuse-thumb-btn"
                  onClick={() => setLightbox(item)}
                  title="Bấm để xem ảnh minh chứng kích thước lớn"
                >
                  <img
                    src={resolveUploadUrl(item.proofImageUrl)}
                    alt={`Minh chứng của ${item.staffName}`}
                    className="excuse-thumb-img"
                  />
                  <span>Xem ảnh</span>
                </button>
              ),
            },
            {
              key: 'status',
              label: 'Trạng thái',
              render: item => (
                <>
                  <span className={`excuse-badge ${item.status}`}>
                    {EXCUSE_STATUS_LABELS[item.status] || item.status}
                  </span>
                  {item.reviewedByName && (
                    <small className="table-secondary">
                      {item.reviewedByName}{item.reviewedAt ? ` · ${formatVietnamDateTime(item.reviewedAt)}` : ''}
                    </small>
                  )}
                  {item.reviewNote && (
                    <small className="table-secondary" style={{ color: item.status === 'invalidated' ? '#b91c1c' : undefined }}>
                      Ghi chú: {item.reviewNote}
                    </small>
                  )}
                </>
              ),
            },
            ...(canReview
              ? [
                  {
                    key: 'actions',
                    label: 'Hậu kiểm',
                    render: (item: AttendanceExcuseItem) => (
                      data?.canReviewMonth === false ? (
                        <span
                          className="excuse-badge"
                          style={{ background: '#f1f5f9', color: '#64748b' }}
                          title={data.reviewLockReason || 'Tháng này đã khóa hậu kiểm'}
                        >
                          Đã khóa
                        </span>
                      ) : (
                        <div className="operations-actions">
                          {item.status === 'recorded' ? (
                            <button
                              type="button"
                              className="button"
                              style={{ color: '#b91c1c', borderColor: '#fecaca' }}
                              onClick={() => {
                                setReviewTarget({ item, action: 'invalidate' });
                                setReviewNote('');
                                setReviewError('');
                              }}
                            >
                              Không hợp lệ
                            </button>
                          ) : (
                            <button
                              type="button"
                              className="button"
                              onClick={() => {
                                setReviewTarget({ item, action: 'restore' });
                                setReviewNote('');
                                setReviewError('');
                              }}
                            >
                              Khôi phục
                            </button>
                          )}
                        </div>
                      )
                    ),
                  },
                ]
              : []),
          ]}
        />

        {data && (
          <Pagination
            total={data.total}
            page={data.page}
            pageSize={data.pageSize}
            label="đơn xin phép"
            disabled={loading}
            onPageChange={setPage}
            onPageSizeChange={size => {
              setPageSize(size);
              setPage(1);
            }}
          />
        )}
      </section>

      {lightbox && (
        <div
          className="excuse-lightbox-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label="Ảnh minh chứng xin phép"
          onClick={() => setLightbox(null)}
        >
          <div className="excuse-lightbox-card" onClick={e => e.stopPropagation()}>
            <div className="excuse-lightbox-bar">
              <span>
                {lightbox.staffName} ({lightbox.staffCode}) · {shortDate(lightbox.excuseDate, true)} · {EXCUSE_TYPE_LABELS[lightbox.excuseType] || lightbox.excuseType}
              </span>
              <button
                type="button"
                onClick={() => setLightbox(null)}
                style={{ border: 'none', background: 'transparent', cursor: 'pointer', fontSize: 18 }}
              >
                ×
              </button>
            </div>
            <div className="excuse-lightbox-body">
              <img src={resolveUploadUrl(lightbox.proofImageUrl)} alt="Ảnh minh chứng xin phép" />
            </div>
          </div>
        </div>
      )}

      {reviewTarget && (
        <Modal
          title={reviewTarget.action === 'invalidate' ? 'Đánh dấu đơn không hợp lệ' : 'Khôi phục hiệu lực đơn xin phép'}
          busy={reviewBusy}
          onClose={() => { if (!reviewBusy) setReviewTarget(null); }}
        >
          <form className="operations-panel operations-form" onSubmit={e => void submitReview(e)}>
            <p>
              <strong>{reviewTarget.item.staffName}</strong> ({reviewTarget.item.staffCode}) · Ngày{' '}
              <strong>{shortDate(reviewTarget.item.excuseDate, true)}</strong> ·{' '}
              {EXCUSE_TYPE_LABELS[reviewTarget.item.excuseType] || reviewTarget.item.excuseType}
            </p>
            {reviewTarget.action === 'invalidate' ? (
              <p className="alert warning">
                Sau khi đánh dấu không hợp lệ, hệ thống sẽ <strong>không miễn phạt</strong> cho ngày này khi tính bảng lương tháng {month} và hoàn lại 1 lượt hạn mức nếu cần kiểm soát.
              </p>
            ) : (
              <p>
                Khôi phục đơn về trạng thái <strong>Đã ghi nhận · Miễn phạt</strong> (chỉ thành công nếu nhân sự chưa vượt quá 4 lượt trong tháng).
              </p>
            )}
            <label htmlFor="excuse-review-note">
              {reviewTarget.action === 'invalidate' ? 'Lý do đánh dấu không hợp lệ (bắt buộc) *' : 'Ghi chú khôi phục (không bắt buộc)'}
              <textarea
                id="excuse-review-note"
                required={reviewTarget.action === 'invalidate'}
                minLength={reviewTarget.action === 'invalidate' ? 5 : 0}
                maxLength={500}
                disabled={reviewBusy}
                value={reviewNote}
                onChange={e => setReviewNote(e.target.value)}
                placeholder={
                  reviewTarget.action === 'invalidate'
                    ? 'Ví dụ: Ảnh minh chứng không đúng ngày / không có xác nhận của quản lý trực tiếp...'
                    : 'Nhập ghi chú (nếu có)...'
                }
              />
            </label>
            {reviewError && <p className="alert error" role="alert">{reviewError}</p>}
            <div className="form-actions">
              <button type="button" className="button" disabled={reviewBusy} onClick={() => setReviewTarget(null)}>
                Đóng
              </button>
              <button type="submit" className="button primary" disabled={reviewBusy}>
                {reviewBusy ? 'Đang lưu…' : reviewTarget.action === 'invalidate' ? 'Xác nhận không hợp lệ' : 'Xác nhận khôi phục'}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </AttendanceShell>
  );
}
