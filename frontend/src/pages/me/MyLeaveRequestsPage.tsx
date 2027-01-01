import { useCallback, useEffect, useMemo, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import Alert from '../../components/ui/Alert';
import DataTable, { type Column } from '../../components/ui/DataTable';
import Icon from '../../components/ui/Icon';
import Modal from '../../components/ui/Modal';
import { leaveApi } from '../../services/leaveApi';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import type { StaffLeaveQuotaSummaryDto } from '../../types/laborPolicy';
import type { LeaveRequestDetail, LeaveRequestSummary } from '../../types/leave';
import { formatDateOnly } from '../../utils/format';
import { formatVietnamDateTime } from '../../utils/leaveRules';

const STATUS_LABELS: Record<string, string> = {
  pending: 'Chờ duyệt',
  approved: 'Đã duyệt',
  rejected: 'Từ chối',
  withdrawn: 'Đã thu hồi',
};

const STATUS_BADGES: Record<string, string> = {
  pending: 'badge-warning',
  approved: 'badge-success',
  rejected: 'badge-danger',
  withdrawn: 'badge-secondary',
};

export default function MyLeaveRequestsPage() {
  const navigate = useNavigate();
  const location = useLocation();

  const [requests, setRequests] = useState<LeaveRequestSummary[]>([]);
  const [quotaSummary, setQuotaSummary] = useState<StaffLeaveQuotaSummaryDto | null>(null);
  const [statusFilter, setStatusFilter] = useState('all');
  const [searchTerm, setSearchTerm] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState<string>((location.state as { notice?: string })?.notice || '');

  // Detail Modal
  const [selectedDetail, setSelectedDetail] = useState<LeaveRequestDetail | null>(null);
  const [detailModalOpen, setDetailModalOpen] = useState(false);
  const [loadingDetail, setLoadingDetail] = useState(false);

  // Withdraw Modal
  const [withdrawingRequest, setWithdrawingRequest] = useState<LeaveRequestSummary | null>(null);
  const [isWithdrawing, setIsWithdrawing] = useState(false);
  const [withdrawError, setWithdrawError] = useState('');

  const loadRequests = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const data = await leaveApi.listMyLeaveRequests(statusFilter);
      setRequests(data);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không tải được danh sách đơn nghỉ phép.');
    } finally {
      setLoading(false);
    }
  }, [statusFilter]);

  useEffect(() => {
    void loadRequests();
  }, [loadRequests]);

  useEffect(() => {
    laborPolicyApi
      .getMyQuotaSummary()
      .then((q) => setQuotaSummary(q))
      .catch(() => {});
  }, []);

  const isFilterActive = Boolean(searchTerm.trim() || fromDate || toDate || statusFilter !== 'all');

  const handleResetFilters = () => {
    setSearchTerm('');
    setFromDate('');
    setToDate('');
    setStatusFilter('all');
  };

  const filteredRequests = useMemo(() => {
    const query = searchTerm.trim().toLowerCase();
    return requests.filter((r) => {
      if (query) {
        const matchType = r.leaveTypeName?.toLowerCase().includes(query);
        const matchReason = r.reason?.toLowerCase().includes(query);
        const matchStatus = STATUS_LABELS[r.status]?.toLowerCase().includes(query);
        if (!matchType && !matchReason && !matchStatus) return false;
      }
      if (fromDate && r.endDate < fromDate) return false;
      if (toDate && r.startDate > toDate) return false;
      return true;
    });
  }, [requests, searchTerm, fromDate, toDate]);

  const handleOpenDetail = async (requestId: string) => {
    setLoadingDetail(true);
    setDetailModalOpen(true);
    try {
      const detail = await leaveApi.getLeaveRequestDetail(requestId);
      setSelectedDetail(detail);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không tải được chi tiết đơn.');
      setDetailModalOpen(false);
    } finally {
      setLoadingDetail(false);
    }
  };

  const handleConfirmWithdraw = async () => {
    if (!withdrawingRequest) return;
    setIsWithdrawing(true);
    setWithdrawError('');
    try {
      await leaveApi.withdrawLeaveRequest(withdrawingRequest.requestId);
      setWithdrawingRequest(null);
      setNotice('Thu hồi đơn nghỉ phép thành công.');
      await loadRequests();
    } catch (err: unknown) {
      setWithdrawError(err instanceof Error ? err.message : 'Không thể thu hồi đơn nghỉ phép.');
    } finally {
      setIsWithdrawing(false);
    }
  };

  const columns: Column<LeaveRequestSummary>[] = [
    {
      key: 'leaveTypeName',
      label: 'Loại nghỉ / Chế độ',
      render: (r: LeaveRequestSummary) => (
        <div>
          <strong style={{ color: '#294656' }}>{r.leaveTypeName}</strong>
          {r.policyRuleName && (
            <div style={{ fontSize: '11.5px', color: '#0f766e', marginTop: '2px' }}>
              {r.policyRuleName}
            </div>
          )}
          {r.halfDaySession === 'morning' && (
            <span className="badge badge-secondary" style={{ fontSize: '10px', marginTop: '2px' }}>
              Buổi sáng (0.5)
            </span>
          )}
          {r.halfDaySession === 'afternoon' && (
            <span className="badge badge-secondary" style={{ fontSize: '10px', marginTop: '2px' }}>
              Buổi chiều (0.5)
            </span>
          )}
        </div>
      ),
    },
    {
      key: 'dates',
      label: 'Khoảng thời gian',
      render: (r: LeaveRequestSummary) => (
        <div style={{ display: 'flex', alignItems: 'center', gap: '8px', flexWrap: 'wrap' }}>
          <span style={{ fontWeight: 500, color: '#294656' }}>
            {formatDateOnly(r.startDate)} — {formatDateOnly(r.endDate)}
          </span>
          <span
            className="badge badge-secondary"
            style={{ fontSize: '11px', fontWeight: 600, padding: '2px 8px', borderRadius: '12px' }}
          >
            {r.totalDays} ngày làm việc
          </span>
        </div>
      ),
    },
    {
      key: 'reason',
      label: 'Lý do',
      render: (r: LeaveRequestSummary) => (
        <span
          style={{
            maxWidth: '260px',
            display: 'inline-block',
            overflow: 'hidden',
            textOverflow: 'ellipsis',
            whiteSpace: 'nowrap',
            color: r.reason ? '#526a7a' : '#94a2ac',
            fontStyle: r.reason ? 'normal' : 'italic',
          }}
          title={r.reason || ''}
        >
          {r.reason || 'Chưa cập nhật'}
        </span>
      ),
    },
    {
      key: 'status',
      label: 'Trạng thái',
      render: (r: LeaveRequestSummary) => (
        <span className={`badge ${STATUS_BADGES[r.status] || 'badge-secondary'}`}>
          {STATUS_LABELS[r.status] || r.status}
        </span>
      ),
    },
    {
      key: 'createdAt',
      label: 'Ngày tạo (VN)',
      render: (r: LeaveRequestSummary) => (
        <span style={{ color: '#748793', fontSize: '12px' }}>
          {formatVietnamDateTime(r.createdAt)}
        </span>
      ),
    },
    {
      key: 'actions',
      label: 'Thao tác',
      className: 'text-center',
      headerClassName: 'text-center',
      render: (r: LeaveRequestSummary) => (
        <div style={{ display: 'inline-flex', gap: '6px', alignItems: 'center', justifyContent: 'center' }}>
          <button
            type="button"
            onClick={() => handleOpenDetail(r.requestId)}
            title="Xem chi tiết"
            style={{
              height: '28px',
              minHeight: 'unset',
              width: '74px',
              padding: '0 6px',
              fontSize: '11px',
              fontWeight: 500,
              display: 'inline-flex',
              alignItems: 'center',
              justifyContent: 'center',
              gap: '4px',
              borderRadius: '6px',
              border: '1px solid #d1d5db',
              background: '#ffffff',
              color: '#374151',
              cursor: 'pointer',
              boxSizing: 'border-box',
              transition: 'all 0.15s ease',
            }}
            className="hover:bg-slate-100 hover:border-slate-400"
          >
            <Icon name="eye" size={12} />
            <span>Chi tiết</span>
          </button>
          {r.status === 'pending' && (
            <button
              type="button"
              onClick={() => navigate(`/me/leave-requests/${r.requestId}/edit`)}
              title="Sửa đơn"
              style={{
                height: '28px',
                minHeight: 'unset',
                width: '74px',
                padding: '0 6px',
                fontSize: '11px',
                fontWeight: 500,
                display: 'inline-flex',
                alignItems: 'center',
                justifyContent: 'center',
                gap: '4px',
                borderRadius: '6px',
                border: '1px solid #93c5fd',
                background: '#eff6ff',
                color: '#1d4ed8',
                cursor: 'pointer',
                boxSizing: 'border-box',
                transition: 'all 0.15s ease',
              }}
              className="hover:bg-blue-100 hover:border-blue-400"
            >
              <Icon name="edit" size={12} />
              <span>Sửa</span>
            </button>
          )}
          {r.status === 'pending' && (
            <button
              type="button"
              onClick={() => {
                setWithdrawingRequest(r);
                setWithdrawError('');
              }}
              title="Thu hồi đơn"
              style={{
                height: '28px',
                minHeight: 'unset',
                width: '74px',
                padding: '0 6px',
                fontSize: '11px',
                fontWeight: 500,
                display: 'inline-flex',
                alignItems: 'center',
                justifyContent: 'center',
                gap: '4px',
                borderRadius: '6px',
                border: '1px solid #fca5a5',
                background: '#fef2f2',
                color: '#b91c1c',
                cursor: 'pointer',
                boxSizing: 'border-box',
                transition: 'all 0.15s ease',
              }}
              className="hover:bg-rose-100 hover:border-rose-400"
            >
              <Icon name="close" size={12} />
              <span>Thu hồi</span>
            </button>
          )}
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-6 workspace-list-page">
      {notice && <Alert variant="success">{notice}</Alert>}
      {error && <Alert variant="error">{error}</Alert>}

      <div className="panel workspace-list-panel" style={{ padding: '1.25rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap', gap: '1rem' }}>
          <h1 style={{ fontSize: '1.25rem', fontWeight: 600, margin: 0 }}>Đơn nghỉ phép của tôi</h1>

          <button
            type="button"
            className="button primary"
            onClick={() => navigate('/me/leave-requests/new')}
            style={{ height: '34px', minHeight: '34px', padding: '0 12px', fontSize: '12px', gap: '6px' }}
          >
            <Icon name="plus" size={14} /> Tạo đơn nghỉ phép
          </button>
        </div>

        {quotaSummary && (
          <div className="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3">
            <div className="rounded-lg border border-teal-200 bg-teal-50/50 px-3.5 py-2.5 text-xs">
              <div className="text-slate-600 font-medium">Quỹ phép năm {quotaSummary.year}</div>
              {quotaSummary.isAnnualLeaveEligible === false ? (
                <>
                  <div className="mt-0.5 text-sm font-bold text-slate-700">
                    Chưa áp dụng phép năm
                  </div>
                  <div className="text-[11px] text-slate-500 mt-0.5">
                    {quotaSummary.ineligibleReason || 'Chỉ áp dụng cho hợp đồng chính thức dài hạn.'}
                  </div>
                </>
              ) : (
                <>
                  <div className="mt-0.5 text-base font-bold text-teal-900">
                    Còn {Math.max(0, quotaSummary.remainingDays)} / {quotaSummary.totalEntitlementDays} ngày
                  </div>
                  <div className="text-[11px] text-slate-500 mt-0.5">
                    Chuẩn: {quotaSummary.proratedBaseDays} · Thâm niên: +{quotaSummary.seniorityBonusDays}
                    {quotaSummary.carryOverDays > 0 ? ` · Bảo lưu: +${quotaSummary.carryOverDays}` : ''}
                  </div>
                </>
              )}
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs">
              <div className="text-slate-600 font-medium">Phép năm đã dùng / chờ duyệt</div>
              <div className="mt-0.5 text-base font-bold text-slate-900">
                {quotaSummary.usedApprovedDays} đã duyệt · {quotaSummary.pendingDays} chờ duyệt
              </div>
              <div className="text-[11px] text-slate-500 mt-0.5">
                Phòng khám làm cả tuần (T2–CN), tự động trừ ngày Lễ, Tết
              </div>
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs">
              <div className="text-slate-600 font-medium">Giờ làm thêm (OT) lũy kế</div>
              <div className="mt-0.5 text-base font-bold text-slate-900">
                Tháng: {quotaSummary.monthlyOvertimeHours} / {quotaSummary.monthlyOvertimeCapHours}h
              </div>
              <div className="text-[11px] text-slate-500 mt-0.5">
                Năm {quotaSummary.year}: {quotaSummary.yearlyOvertimeHours} / {quotaSummary.yearlyOvertimeCapHours}h (Điều 107 BLLĐ)
              </div>
            </div>
          </div>
        )}

        {/* Filter Toolbar */}
        <div className="leave-filter-container">
          <div className="leave-filter-item leave-filter-search">
            <label htmlFor="leave-search-input">Tìm kiếm</label>
            <div className="input-icon" style={{ minHeight: '39px', background: 'white' }}>
              <Icon name="search" size={16} />
              <input
                id="leave-search-input"
                type="text"
                placeholder="Tìm loại nghỉ, lý do..."
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
                style={{ fontSize: '12px' }}
              />
              {isFilterActive && (
                <button
                  type="button"
                  className="icon-button"
                  onClick={handleResetFilters}
                  title="Xóa tìm kiếm & đặt lại bộ lọc"
                  style={{ width: '28px', height: '28px', padding: '4px' }}
                >
                  <Icon name="close" size={14} />
                </button>
              )}
            </div>
          </div>

          <div className="leave-filter-item leave-filter-status">
            <label htmlFor="leave-status-select">Trạng thái</label>
            <select
              id="leave-status-select"
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              style={{ minHeight: '39px', fontSize: '12px' }}
            >
              <option value="all">Tất cả trạng thái</option>
              <option value="pending">Chờ duyệt</option>
              <option value="approved">Đã duyệt</option>
              <option value="rejected">Từ chối</option>
              <option value="withdrawn">Đã thu hồi</option>
            </select>
          </div>

          <div className="leave-filter-item leave-filter-date">
            <label htmlFor="leave-from-date">Từ ngày</label>
            <input
              id="leave-from-date"
              type="date"
              value={fromDate}
              onChange={(e) => setFromDate(e.target.value)}
              style={{ minHeight: '39px', fontSize: '12px' }}
            />
          </div>

          <div className="leave-filter-item leave-filter-date">
            <label htmlFor="leave-to-date">Đến ngày</label>
            <input
              id="leave-to-date"
              type="date"
              value={toDate}
              min={fromDate || undefined}
              onChange={(e) => setToDate(e.target.value)}
              style={{ minHeight: '39px', fontSize: '12px' }}
            />
          </div>
        </div>

        {/* Result summary */}
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.875rem', fontSize: '12px', color: '#748793' }}>
          <span>
            {isFilterActive
              ? `Tìm thấy ${filteredRequests.length} đơn nghỉ phép (trên tổng số ${requests.length})`
              : `Tổng cộng ${requests.length} đơn nghỉ phép`}
          </span>
          {isFilterActive && (
            <button
              type="button"
              className="text-button"
              onClick={handleResetFilters}
              style={{ fontSize: '12px' }}
            >
              Đặt lại bộ lọc
            </button>
          )}
        </div>

        {loading ? (
          <div className="loading-state" style={{ padding: '60px 20px', textAlign: 'center' }}>
            <p style={{ color: '#8a9ca7', margin: 0 }}>Đang tải danh sách đơn nghỉ phép...</p>
          </div>
        ) : filteredRequests.length === 0 ? (
          <div className="empty-state" style={{ padding: '56px 20px', display: 'flex', flexDirection: 'column', alignItems: 'center', textAlign: 'center' }}>
            <div style={{ width: '56px', height: '56px', borderRadius: '50%', background: '#edf5f4', display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#398980', marginBottom: '16px' }}>
              <Icon name={isFilterActive ? 'search' : 'calendar'} size={26} />
            </div>
            <h3 style={{ fontSize: '16px', fontWeight: 600, color: '#294656', margin: '0 0 6px' }}>
              {isFilterActive ? 'Không tìm thấy đơn nghỉ phép phù hợp' : 'Chưa có đơn nghỉ phép nào'}
            </h3>
            <p style={{ fontSize: '13px', color: '#8a9ca7', margin: '0 0 18px', maxWidth: '420px', lineHeight: 1.5 }}>
              {isFilterActive
                ? 'Không có đơn nào khớp với từ khóa tìm kiếm hoặc khoảng thời gian bạn đã chọn.'
                : 'Bạn chưa gửi đơn xin nghỉ phép nào. Hãy tạo đơn mới khi có nhu cầu xin nghỉ phép.'}
            </p>
            {isFilterActive ? (
              <button type="button" className="button small secondary" onClick={handleResetFilters}>
                <Icon name="close" size={14} /> Xóa bộ lọc
              </button>
            ) : (
              <button type="button" className="button primary" onClick={() => navigate('/me/leave-requests/new')}>
                <Icon name="plus" size={16} /> Tạo đơn nghỉ phép đầu tiên
              </button>
            )}
          </div>
        ) : (
          <DataTable
            columns={columns}
            rows={filteredRequests}
            rowKey={(r) => r.requestId}
            emptyMessage=""
          />
        )}
      </div>

      {/* Detail Modal */}
      {detailModalOpen && (
        <Modal
          title="Chi tiết đơn nghỉ phép"
          onClose={() => {
            setDetailModalOpen(false);
            setSelectedDetail(null);
          }}
        >
          <div style={{ padding: '1.25rem 1.5rem' }}>
            {loadingDetail || !selectedDetail ? (
              <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', padding: '2.5rem 1rem', gap: '0.75rem' }}>
                <span className="vnc-spinner" style={{ width: '28px', height: '28px', borderColor: 'rgba(8, 127, 122, 0.25)', borderTopColor: '#087f7a' }} />
                <span style={{ color: '#64748b', fontSize: '0.875rem' }}>Đang tải thông tin chi tiết...</span>
              </div>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: '1.15rem' }}>
                {/* Highlight Card */}
                <div style={{
                  padding: '1rem 1.25rem',
                  borderRadius: '12px',
                  backgroundColor: '#f8fafc',
                  border: '1px solid #e2e8f0',
                  display: 'flex',
                  flexDirection: 'column',
                  gap: '0.75rem'
                }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <span style={{ fontSize: '1.05rem', fontWeight: 650, color: '#0f172a' }}>
                      {selectedDetail.leaveTypeName}
                    </span>
                    <span className={`badge ${STATUS_BADGES[selectedDetail.status] || 'badge-secondary'}`} style={{ padding: '4px 10px', fontSize: '0.75rem', fontWeight: 600 }}>
                      {STATUS_LABELS[selectedDetail.status] || selectedDetail.status}
                    </span>
                  </div>

                  <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', paddingTop: '0.625rem', borderTop: '1px solid #edf2f7' }}>
                    <div>
                      <span style={{ display: 'block', fontSize: '0.75rem', color: '#64748b', textTransform: 'uppercase', letterSpacing: '0.04em', fontWeight: 600, marginBottom: '2px' }}>
                        Khoảng thời gian
                      </span>
                      <strong style={{ fontSize: '0.925rem', color: '#1e293b' }}>
                        {formatDateOnly(selectedDetail.startDate)} — {formatDateOnly(selectedDetail.endDate)}
                      </strong>
                    </div>
                    <div>
                      <span style={{ display: 'block', fontSize: '0.75rem', color: '#64748b', textTransform: 'uppercase', letterSpacing: '0.04em', fontWeight: 600, marginBottom: '2px' }}>
                        Tổng số ngày nghỉ
                      </span>
                      <strong style={{ fontSize: '0.925rem', color: '#087f7a' }}>
                        {selectedDetail.totalDays} ngày làm việc
                      </strong>
                    </div>
                  </div>
                </div>

                {/* Additional Information */}
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.65rem', fontSize: '0.875rem' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '0.4rem 0', borderBottom: '1px solid #f1f5f9' }}>
                    <span style={{ color: '#64748b' }}>Ngày gửi đơn (VN):</span>
                    <span style={{ color: '#1e293b', fontWeight: 500 }}>{formatVietnamDateTime(selectedDetail.createdAt)}</span>
                  </div>

                  {selectedDetail.attachmentUrl && (
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '0.4rem 0', borderBottom: '1px solid #f1f5f9' }}>
                      <span style={{ color: '#64748b' }}>Tệp đính kèm:</span>
                      <a
                        href={selectedDetail.attachmentUrl}
                        target="_blank"
                        rel="noopener noreferrer"
                        style={{
                          display: 'inline-flex',
                          alignItems: 'center',
                          gap: '6px',
                          color: '#2563eb',
                          fontWeight: 500,
                          fontSize: '0.875rem',
                          textDecoration: 'none'
                        }}
                      >
                        <Icon name="file" /> Xem tệp đính kèm ↗
                      </a>
                    </div>
                  )}

                  {/* Reason Box */}
                  <div style={{ marginTop: '0.25rem' }}>
                    <span style={{ display: 'block', color: '#64748b', fontSize: '0.8125rem', fontWeight: 600, marginBottom: '0.375rem' }}>
                      Lý do xin nghỉ:
                    </span>
                    <div style={{
                      padding: '0.75rem 1rem',
                      backgroundColor: '#f8fafc',
                      border: '1px solid #e2e8f0',
                      borderLeft: '3px solid #087f7a',
                      borderRadius: '6px',
                      color: '#334155',
                      fontSize: '0.875rem',
                      lineHeight: 1.5,
                      whiteSpace: 'pre-wrap'
                    }}>
                      {selectedDetail.reason || '—'}
                    </div>
                  </div>

                  {/* Approver info if approved */}
                  {selectedDetail.approvedByName && (
                    <div style={{
                      marginTop: '0.5rem',
                      padding: '0.75rem 1rem',
                      backgroundColor: '#f0fdf4',
                      border: '1px solid #bbf7d0',
                      borderRadius: '8px',
                      display: 'flex',
                      flexDirection: 'column',
                      gap: '0.35rem'
                    }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.8125rem' }}>
                        <span style={{ color: '#166534', fontWeight: 600 }}>Người duyệt:</span>
                        <strong style={{ color: '#14532d' }}>{selectedDetail.approvedByName}</strong>
                      </div>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.8125rem' }}>
                        <span style={{ color: '#166534' }}>Thời gian duyệt:</span>
                        <span style={{ color: '#166534' }}>{formatVietnamDateTime(selectedDetail.approvedAt)}</span>
                      </div>
                    </div>
                  )}

                  {/* Reject info if rejected */}
                  {selectedDetail.rejectedReason && (
                    <div style={{
                      marginTop: '0.5rem',
                      padding: '0.75rem 1rem',
                      backgroundColor: '#fef2f2',
                      border: '1px solid #fecaca',
                      borderRadius: '8px'
                    }}>
                      <span style={{ color: '#b91c1c', display: 'block', fontSize: '0.8125rem', fontWeight: 600, marginBottom: '0.25rem' }}>
                        Lý do từ chối:
                      </span>
                      <p style={{ margin: 0, color: '#991b1b', fontSize: '0.875rem', lineHeight: 1.45 }}>
                        {selectedDetail.rejectedReason}
                      </p>
                    </div>
                  )}
                </div>

                {/* Modal Footer Actions */}
                <div style={{
                  display: 'flex',
                  justifyContent: 'flex-end',
                  alignItems: 'center',
                  gap: '0.75rem',
                  paddingTop: '1rem',
                  borderTop: '1px solid #f1f5f9',
                  marginTop: '0.25rem'
                }}>
                  {selectedDetail.status === 'pending' && (
                    <button
                      type="button"
                      className="button secondary small"
                      style={{ color: '#dc2626', borderColor: '#fca5a5' }}
                      onClick={() => {
                        const summary = requests.find((r) => r.requestId === selectedDetail.requestId);
                        if (summary) {
                          setDetailModalOpen(false);
                          setSelectedDetail(null);
                          setWithdrawingRequest(summary);
                        }
                      }}
                    >
                      Thu hồi đơn này
                    </button>
                  )}
                  {selectedDetail.status === 'pending' && (
                    <button
                      type="button"
                      className="button secondary small"
                      onClick={() => navigate(`/me/leave-requests/${selectedDetail.requestId}/edit`)}
                    >
                      <Icon name="edit" size={14} /> Sửa đơn
                    </button>
                  )}
                  <button
                    type="button"
                    className="button primary small"
                    onClick={() => {
                      setDetailModalOpen(false);
                      setSelectedDetail(null);
                    }}
                  >
                    Đóng
                  </button>
                </div>
              </div>
            )}
          </div>
        </Modal>
      )}

      {/* Withdraw Confirmation Modal */}
      {withdrawingRequest && (
        <Modal
          title="Xác nhận thu hồi đơn nghỉ phép"
          onClose={() => setWithdrawingRequest(null)}
          busy={isWithdrawing}
          maxWidth="460px"
          className="leave-withdraw-dialog"
        >
          <div className="px-5 py-4">
            {withdrawError && <Alert variant="error">{withdrawError}</Alert>}
            <div className="flex items-start gap-2.5 rounded-lg border border-amber-100 bg-amber-50 px-3 py-2.5 mb-4">
              <span className="text-sm leading-5 shrink-0" aria-hidden="true">⚠️</span>
              <p className="m-0 text-xs leading-5 text-amber-800">
                Bạn có chắc chắn muốn thu hồi đơn{' '}
                <strong>{withdrawingRequest.leaveTypeName.charAt(0).toLowerCase() + withdrawingRequest.leaveTypeName.slice(1)}</strong>{' '}
                {withdrawingRequest.startDate === withdrawingRequest.endDate
                  ? `ngày ${formatDateOnly(withdrawingRequest.startDate)}`
                  : `từ ngày ${formatDateOnly(withdrawingRequest.startDate)} đến ngày ${formatDateOnly(withdrawingRequest.endDate)}`}{' '}
                không? Sau khi thu hồi, đơn sẽ không thể khôi phục.
              </p>
            </div>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                className="button secondary"
                onClick={() => setWithdrawingRequest(null)}
                disabled={isWithdrawing}
              >
                Hủy bỏ
              </button>
              <button
                type="button"
                className="button danger"
                onClick={handleConfirmWithdraw}
                disabled={isWithdrawing}
              >
                {isWithdrawing ? 'Đang thu hồi...' : 'Xác nhận thu hồi'}
              </button>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}
