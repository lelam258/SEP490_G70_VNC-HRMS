import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import Alert from '../../components/ui/Alert';
import Icon from '../../components/ui/Icon';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import { leaveApi } from '../../services/leaveApi';
import {
  contractScopeLabelVi,
  type HalfDaySession,
  type LeaveConflictPreviewDto,
  type LeavePolicyRuleDto,
  type PolicyChangeNoticeDto,
  type StaffLeaveQuotaSummaryDto,
} from '../../types/laborPolicy';
import type { LeaveRequestDetail, LeaveType } from '../../types/leave';
import { getTodayInVietnam } from '../../utils/leaveRules';

const MSG14 =
  'Tệp đính kèm không hợp lệ. Vui lòng chọn tệp PDF, JPG hoặc PNG và dung lượng không vượt quá 10 MB.';

function fileNameFromUrl(url: string): string {
  const stored = decodeURIComponent(url.split('?')[0].split('/').pop() || url);
  return stored.replace(/^\d+_[0-9a-f]{32}_/i, '');
}

function shiftDateString(dateStr: string, deltaDays: number): string {
  const [y, m, d] = dateStr.split('-').map(Number);
  const dt = new Date(Date.UTC(y, m - 1, d + deltaDays));
  return dt.toISOString().slice(0, 10);
}

function formatDateVi(d?: string | null): string {
  if (!d) return '';
  const parts = d.slice(0, 10).split('-');
  return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : d;
}

export default function LeaveRequestFormPage() {
  const navigate = useNavigate();
  const { id: requestId } = useParams<{ id: string }>();
  const isEdit = Boolean(requestId);
  const todayStr = getTodayInVietnam();
  const fileInputRef = useRef<HTMLInputElement>(null);
  const loadedRulesDateRef = useRef<string>('');

  const [original, setOriginal] = useState<LeaveRequestDetail | null>(null);
  const [removeExistingAttachment, setRemoveExistingAttachment] = useState(false);
  const [notEditable, setNotEditable] = useState('');

  const [leaveTypes, setLeaveTypes] = useState<LeaveType[]>([]);
  const [policyRules, setPolicyRules] = useState<LeavePolicyRuleDto[]>([]);
  const [quotaSummary, setQuotaSummary] = useState<StaffLeaveQuotaSummaryDto | null>(null);
  const [recentPolicyChanges, setRecentPolicyChanges] = useState<PolicyChangeNoticeDto[]>([]);

  const [leaveType, setLeaveType] = useState('annual');
  const [policyRuleId, setPolicyRuleId] = useState<string>('');
  const [halfDaySession, setHalfDaySession] = useState<HalfDaySession>('full');
  const [eventDate, setEventDate] = useState<string>('');
  const [startDate, setStartDate] = useState(todayStr);
  const [endDate, setEndDate] = useState(todayStr);
  const [reason, setReason] = useState('');
  const [reasonTouched, setReasonTouched] = useState(false);
  const [attachment, setAttachment] = useState<File | null>(null);

  const [preview, setPreview] = useState<LeaveConflictPreviewDto | null>(null);
  const [daysError, setDaysError] = useState<string>('');

  const [loadingTypes, setLoadingTypes] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    async function load() {
      try {
        const [types, rules, quota, policyOverview, detail] = await Promise.all([
          leaveApi.getLeaveTypes(),
          laborPolicyApi.getMyApplicableRules(todayStr),
          laborPolicyApi.getMyQuotaSummary().catch(() => null),
          laborPolicyApi.getMyPolicyOverview().catch(() => null),
          requestId ? leaveApi.getLeaveRequestDetail(requestId) : Promise.resolve(null),
        ]);
        setLeaveTypes(types);
        setPolicyRules(rules);
        loadedRulesDateRef.current = todayStr;
        setQuotaSummary(quota);
        setRecentPolicyChanges(policyOverview?.recentChanges ?? []);

        if (detail) {
          setOriginal(detail);
          setLeaveType(detail.leaveType);
          setPolicyRuleId(detail.policyRuleId || '');
          setHalfDaySession((detail.halfDaySession as HalfDaySession) || 'full');
          setEventDate(detail.eventDate || '');
          setStartDate(detail.startDate);
          setEndDate(detail.endDate);
          setReason(detail.reason || '');
          if (detail.status !== 'pending') {
            setNotEditable('Chỉ có thể sửa đơn ở trạng thái chờ duyệt.');
          }
        } else if (types.length > 0) {
          const allowedCodes = new Set(rules.map((r) => r.leaveTypeCode));
          const initialType =
            rules.length > 0
              ? types.find((t) => allowedCodes.has(t.code)) ?? types[0]
              : types[0];
          const initialCode = initialType.code;
          setLeaveType(initialCode);
          const firstRule = rules.find((r) => r.leaveTypeCode === initialCode);
          if (firstRule) setPolicyRuleId(firstRule.ruleId);
        }
      } catch (err: unknown) {
        setError(err instanceof Error ? err.message : 'Không tải được dữ liệu đơn xin nghỉ.');
      } finally {
        setLoadingTypes(false);
      }
    }
    void load();
  }, [requestId, todayStr]);

  // Reload applicable rules only when startDate actually moves to another date
  useEffect(() => {
    if (!startDate || loadingTypes || startDate === loadedRulesDateRef.current) return;
    let cancelled = false;
    laborPolicyApi
      .getMyApplicableRules(startDate)
      .then((rules) => {
        if (cancelled) return;
        loadedRulesDateRef.current = startDate;
        setPolicyRules(rules);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [startDate, loadingTypes]);

  const availableLeaveTypes = useMemo(() => {
    if (policyRules.length === 0) return leaveTypes;
    const allowedCodes = new Set(policyRules.map((r) => r.leaveTypeCode));
    const filtered = leaveTypes.filter((t) => allowedCodes.has(t.code));
    return filtered.length > 0 ? filtered : leaveTypes;
  }, [leaveTypes, policyRules]);

  // If the current leaveType is no longer permitted on the chosen startDate (e.g. contract changed), switch automatically
  useEffect(() => {
    if (isEdit || availableLeaveTypes.length === 0) return;
    if (!availableLeaveTypes.some((t) => t.code === leaveType)) {
      setLeaveType(availableLeaveTypes[0].code);
    }
  }, [availableLeaveTypes, leaveType, isEdit]);

  const rulesForSelectedType = useMemo(
    () => policyRules.filter((r) => r.leaveTypeCode === leaveType),
    [policyRules, leaveType]
  );

  // Auto-select first matching sub-rule when leaveType changes
  useEffect(() => {
    if (rulesForSelectedType.length === 0) {
      setPolicyRuleId('');
      return;
    }
    if (!rulesForSelectedType.some((r) => r.ruleId === policyRuleId)) {
      setPolicyRuleId(rulesForSelectedType[0].ruleId);
    }
  }, [rulesForSelectedType, policyRuleId]);

  const selectedRule = useMemo(
    () => rulesForSelectedType.find((r) => r.ruleId === policyRuleId) || rulesForSelectedType[0] || null,
    [rulesForSelectedType, policyRuleId]
  );

  const recentCutoffStr = useMemo(() => shiftDateString(todayStr, -30), [todayStr]);

  const selectedRulePolicyNotice = useMemo(() => {
    if (!selectedRule) return null;
    const matchedChange = recentPolicyChanges.find(
      (c) => c.itemType === 'leave_rule' && c.key.toLowerCase() === selectedRule.subCode.toLowerCase()
    );
    const isAppliedNewRule = selectedRule.effectiveFrom >= recentCutoffStr;
    if (isAppliedNewRule) {
      return {
        label: `Áp dụng quy định mới từ ${formatDateVi(selectedRule.effectiveFrom)}`,
        summary: matchedChange?.summary || null,
        isUpcomingFuture: false,
      };
    }
    if (matchedChange && matchedChange.isUpcoming) {
      return {
        label: `Quy định sắp thay đổi từ ${formatDateVi(matchedChange.effectiveFrom)}`,
        summary: matchedChange.summary,
        isUpcomingFuture: true,
      };
    }
    return null;
  }, [selectedRule, recentPolicyChanges, recentCutoffStr]);

  // Reset half-day to full if multi-day or rule disallows half-day
  useEffect(() => {
    if (startDate !== endDate || (selectedRule && !selectedRule.allowHalfDay)) {
      if (halfDaySession !== 'full') setHalfDaySession('full');
    }
  }, [startDate, endDate, selectedRule, halfDaySession]);

  const minAllowedStartDate = useMemo(() => {
    const retro = selectedRule?.allowRetroactiveDays ?? 0;
    return retro > 0 ? shiftDateString(todayStr, -retro) : todayStr;
  }, [selectedRule, todayStr]);

  const isChildDobRequired = useMemo(
    () =>
      selectedRule?.subCode === 'sick_child_under3' ||
      selectedRule?.subCode === 'sick_child_3to7',
    [selectedRule?.subCode]
  );
  const isEventDateRequired = Boolean(
    selectedRule && (selectedRule.claimWindowDays != null || isChildDobRequired)
  );

  // Fetch server-side live calculation & conflict preview
  useEffect(() => {
    if (!startDate || !endDate || endDate < startDate) {
      setPreview(null);
      setDaysError(endDate < startDate ? 'Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.' : '');
      return;
    }

    if (startDate < minAllowedStartDate) {
      setPreview(null);
      const retro = selectedRule?.allowRetroactiveDays ?? 0;
      setDaysError(
        retro <= 0
          ? 'Ngày bắt đầu nghỉ không được ở trong quá khứ.'
          : `Chế độ "${selectedRule?.name || ''}" chỉ cho phép nộp bổ sung lùi tối đa ${retro} ngày (từ ${formatDateVi(minAllowedStartDate)}).`
      );
      return;
    }

    let cancelled = false;
    setPreview(null);
    const timer = window.setTimeout(() => {
      laborPolicyApi
        .previewLeaveRequest({
          leaveType,
          policyRuleId: selectedRule?.ruleId || undefined,
          startDate,
          endDate,
          halfDaySession,
          eventDate: eventDate || undefined,
          excludeRequestId: requestId,
        })
        .then((res) => {
          if (cancelled) return;
          setPreview(res);
          if (res.calculatedDays <= 0) {
            setDaysError('Khoảng thời gian chọn trùng toàn bộ ngày Lễ, Tết.');
          } else if (res.quotaExceeded && res.quotaWarning) {
            setDaysError(res.quotaWarning);
          } else {
            setDaysError('');
          }
        })
        .catch((err: unknown) => {
          if (cancelled) return;
          setPreview(null);
          setDaysError(err instanceof Error ? err.message : 'Khoảng ngày không hợp lệ.');
        });
    }, 180);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [leaveType, selectedRule?.ruleId, selectedRule?.name, selectedRule?.allowRetroactiveDays, startDate, endDate, minAllowedStartDate, halfDaySession, eventDate, requestId]);

  const handleStartDateChange = (val: string) => {
    setStartDate(val);
    if (endDate && val > endDate) {
      setEndDate(val);
    }
  };

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) {
      setAttachment(null);
      return;
    }
    if (file.size > 10 * 1024 * 1024) {
      setError(MSG14);
      e.target.value = '';
      setAttachment(null);
      return;
    }
    setError('');
    setAttachment(file);
  };

  const handleRemoveFile = () => {
    setAttachment(null);
    if (fileInputRef.current) {
      fileInputRef.current.value = '';
    }
  };

  const existingAttachmentUrl =
    !attachment && !removeExistingAttachment ? original?.attachmentUrl ?? null : null;
  const hasAnyAttachment = Boolean(attachment || existingAttachmentUrl);

  const isDirty = useMemo(() => {
    if (!original) return true;
    return (
      leaveType !== original.leaveType ||
      (selectedRule?.ruleId || null) !== (original.policyRuleId || null) ||
      halfDaySession !== (original.halfDaySession || 'full') ||
      (eventDate || null) !== (original.eventDate || null) ||
      startDate !== original.startDate ||
      endDate !== original.endDate ||
      reason.trim() !== (original.reason || '').trim() ||
      attachment !== null ||
      removeExistingAttachment
    );
  }, [
    original,
    leaveType,
    selectedRule?.ruleId,
    halfDaySession,
    eventDate,
    startDate,
    endDate,
    reason,
    attachment,
    removeExistingAttachment,
  ]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting || notEditable) return;
    setError('');

    if (daysError || !preview || preview.calculatedDays <= 0) {
      setError(daysError || 'Khoảng thời gian đã chọn không có ngày tính nghỉ hợp lệ.');
      return;
    }

    if (selectedRule?.requireAttachment && !hasAnyAttachment) {
      setError(
        `Chế độ "${selectedRule.name}" bắt buộc đính kèm tệp chứng từ minh chứng (PDF/JPG/PNG).`
      );
      return;
    }

    if (isEventDateRequired && !eventDate) {
      setError(
        isChildDobRequired
          ? `Vui lòng nhập "${selectedRule?.eventDateLabel || 'Ngày sinh của con'}" để kiểm tra độ tuổi hưởng chế độ chăm con ốm.`
          : `Vui lòng nhập "${selectedRule?.eventDateLabel || 'Ngày sự kiện'}" để đối chiếu thời hạn ${selectedRule?.claimWindowDays} ngày theo luật.`
      );
      return;
    }

    const trimmedReason = reason.trim();
    if (trimmedReason.length < 10 || trimmedReason.length > 500) {
      setReasonTouched(true);
      setError('Lý do xin nghỉ phải từ 10 đến 500 ký tự.');
      return;
    }

    setSubmitting(true);
    try {
      const input = {
        leaveType,
        policyRuleId: selectedRule?.ruleId || null,
        halfDaySession,
        eventDate: eventDate || null,
        startDate,
        endDate,
        reason: trimmedReason,
        attachment,
      };
      if (requestId) {
        await leaveApi.updateLeaveRequest(requestId, {
          ...input,
          removeAttachment: removeExistingAttachment && !attachment,
        });
      } else {
        await leaveApi.createLeaveRequest(input);
      }

      navigate('/me/leave-requests', {
        state: {
          notice: isEdit ? 'Cập nhật đơn xin nghỉ thành công.' : 'Gửi đơn xin nghỉ thành công.',
        },
      });
    } catch (err: unknown) {
      setError(
        err instanceof Error
          ? err.message
          : isEdit
          ? 'Không thể cập nhật đơn xin nghỉ.'
          : 'Không thể tạo đơn xin nghỉ.'
      );
    } finally {
      setSubmitting(false);
    }
  };

  const reasonLength = reason.trim().length;
  const isReasonValid = reasonLength >= 10 && reasonLength <= 500;
  const showReasonError = (reasonTouched && !isReasonValid) || reasonLength > 500;
  const isSubmitDisabled =
    submitting ||
    !!notEditable ||
    !isDirty ||
    !!daysError ||
    !preview ||
    preview.calculatedDays <= 0 ||
    !isReasonValid;

  return (
    <div
      className="panel leave-request-form-container workspace-content-page"
      style={{
        maxWidth: '820px',
        width: '100%',
        margin: '0 auto',
        padding: '1rem 1.25rem',
        height: '100%',
        maxHeight: 'calc(100vh - 96px)',
        display: 'flex',
        flexDirection: 'column',
        overflow: 'hidden',
      }}
    >
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          borderBottom: '1px solid var(--color-border, #e5e7eb)',
          paddingBottom: '0.6rem',
          flexShrink: 0,
        }}
      >
        <h1 style={{ fontSize: '1.1rem', fontWeight: 600, margin: 0 }}>
          {isEdit ? 'Sửa đơn xin nghỉ' : 'Tạo đơn xin nghỉ theo chế độ'}
        </h1>
        <button
          type="button"
          className="button secondary small"
          onClick={() => navigate('/me/leave-requests')}
          disabled={submitting}
        >
          <Icon name="arrow" size={14} /> Quay lại
        </button>
      </div>

      <div
        className="workspace-section-body"
        style={{
          display: 'flex',
          flexDirection: 'column',
          gap: '0.75rem',
          paddingTop: '0.75rem',
          paddingRight: '6px',
          paddingBottom: '1.5rem',
          flex: 1,
          minHeight: 0,
          overflowY: 'auto',
          overscrollBehavior: 'contain',
        }}
      >
        {/* Live Annual Quota & Monthly OT Summary Strip */}
        {quotaSummary && (
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div
              className={`rounded-lg border px-3.5 py-2.5 text-xs ${
                quotaSummary.isAnnualLeaveEligible === false
                  ? 'border-slate-200 bg-slate-50'
                  : 'border-teal-200 bg-teal-50/50'
              }`}
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-slate-600 font-medium">
                  Quỹ phép năm {quotaSummary.year} của bạn
                </span>
                {quotaSummary.contractScope && (
                  <span className="rounded-full border border-slate-200 bg-white px-2 py-0.5 text-[10px] font-semibold text-slate-700">
                    {contractScopeLabelVi(quotaSummary.contractScope)}
                  </span>
                )}
              </div>
              {quotaSummary.isAnnualLeaveEligible === false ? (
                <>
                  <div className="mt-0.5 text-sm font-bold text-slate-700">
                    Chưa áp dụng quỹ phép năm
                  </div>
                  <div className="text-[11px] text-slate-500 mt-0.5">
                    {quotaSummary.ineligibleReason || 'Chỉ áp dụng cho hợp đồng chính thức dài hạn.'}
                  </div>
                </>
              ) : (
                <>
                  <div className="mt-0.5 text-sm font-bold text-teal-900">
                    Còn lại: {Math.max(0, quotaSummary.remainingDays)} / {quotaSummary.totalEntitlementDays} ngày
                  </div>
                  <div className="text-[11px] text-slate-500 mt-0.5">
                    Chuẩn: {quotaSummary.proratedBaseDays} ngày
                    {quotaSummary.seniorityBonusDays > 0
                      ? ` + Thâm niên (${quotaSummary.seniorityYears} năm): ${quotaSummary.seniorityBonusDays} ngày`
                      : ''}{' '}
                    · Đã dùng: {quotaSummary.usedApprovedDays} · Chờ duyệt: {quotaSummary.pendingDays}
                  </div>
                </>
              )}
            </div>

            <div className="rounded-lg border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs">
              <div className="text-slate-600 font-medium">
                Theo dõi giờ làm thêm (OT) hiện hành
              </div>
              <div className="mt-0.5 text-sm font-bold text-slate-900">
                Tháng này: {quotaSummary.monthlyOvertimeHours} / {quotaSummary.monthlyOvertimeCapHours} giờ
              </div>
              <div className="text-[11px] text-slate-500 mt-0.5">
                Lũy kế năm: {quotaSummary.yearlyOvertimeHours} / {quotaSummary.yearlyOvertimeCapHours} giờ (Điều 107 BLLĐ)
              </div>
            </div>
          </div>
        )}

        {error && <Alert variant="error">{error}</Alert>}
        {notEditable && <Alert variant="error">{notEditable}</Alert>}

        <form
          onSubmit={handleSubmit}
          style={{
            display: 'flex',
            flexDirection: 'column',
            gap: '0.9rem',
            overflow: 'visible',
            flexShrink: 0,
          }}
        >
          <div className="workspace-form-stack" style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', overflow: 'visible' }}>
            {/* Step 1: Main Leave Category */}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="field">
                <label
                  htmlFor="leave-type-select"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  Nhóm loại nghỉ <span style={{ color: '#dc2626' }}>*</span>
                </label>
                <select
                  id="leave-type-select"
                  className="input"
                  value={leaveType}
                  onChange={(e) => setLeaveType(e.target.value)}
                  disabled={loadingTypes || submitting}
                >
                  {availableLeaveTypes.map((t) => (
                    <option key={t.code} value={t.code}>
                      {t.name}
                    </option>
                  ))}
                </select>
              </div>

              {/* Step 2: Specific Statutory Sub-Rule */}
              <div className="field">
                <label
                  htmlFor="policy-rule-select"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  Chế độ / Trường hợp cụ thể <span style={{ color: '#dc2626' }}>*</span>
                </label>
                <select
                  id="policy-rule-select"
                  className="input"
                  value={selectedRule?.ruleId || ''}
                  onChange={(e) => setPolicyRuleId(e.target.value)}
                  disabled={loadingTypes || submitting || rulesForSelectedType.length === 0}
                >
                  {rulesForSelectedType.length === 0 ? (
                    <option value="">Áp dụng quy định mặc định</option>
                  ) : (
                    rulesForSelectedType.map((r) => (
                      <option key={r.ruleId} value={r.ruleId}>
                        {r.name}
                        {r.maxDaysPerRequest != null ? ` (Tối đa ${r.maxDaysPerRequest} ngày)` : ''}
                      </option>
                    ))
                  )}
                </select>
              </div>
            </div>

            {/* Dynamic Policy Guide Box */}
            {selectedRule && (
              <div className="rounded-lg border border-sky-200 bg-sky-50/60 px-3.5 py-2.5 text-xs text-slate-800 space-y-1">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-bold text-sky-900">{selectedRule.name}</span>
                    {selectedRulePolicyNotice && (
                      <Link
                        to={`/me/policies?tab=leave_rules&highlight=${encodeURIComponent(selectedRule.subCode)}`}
                        className={`inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-semibold border transition hover:opacity-85 ${
                          selectedRulePolicyNotice.isUpcomingFuture
                            ? 'bg-indigo-50 text-indigo-800 border-indigo-200'
                            : 'bg-amber-100 text-amber-900 border-amber-300'
                        }`}
                        style={{ textDecoration: 'none' }}
                        title="Xem chi tiết quy định áp dụng"
                      >
                        {selectedRulePolicyNotice.label}
                      </Link>
                    )}
                  </div>
                  <span className="rounded bg-white px-2 py-0.5 text-[11px] font-semibold text-teal-800 border border-sky-200">
                    {!preview ? 'Đang kiểm tra chế độ' : preview.includesUnpaidInternship
                      ? 'Thực tập không lương'
                      : selectedRule.payerType === 'employer'
                      ? `Đơn vị trả ${selectedRule.benefitRatePercent}% lương`
                      : selectedRule.payerType === 'social_insurance'
                      ? `Quỹ BHXH trả ${selectedRule.benefitRatePercent}%`
                      : 'Nghỉ không hưởng lương'}
                  </span>
                </div>
                {selectedRulePolicyNotice?.summary && (
                  <div className="text-[11px] font-medium text-amber-900">
                    • Cập nhật: {selectedRulePolicyNotice.summary}{' '}
                    <Link
                      to={`/me/policies?tab=leave_rules&highlight=${encodeURIComponent(selectedRule.subCode)}`}
                      className="text-teal-700 underline font-semibold"
                    >
                      Xem chính sách →
                    </Link>
                  </div>
                )}
                {preview?.includesUnpaidInternship ? (
                  <p className="text-teal-800">Bạn vẫn có thể gửi đơn xin nghỉ. Các ngày thuộc thời gian thực tập không được tính lương.</p>
                ) : (
                  <>
                    {preview && selectedRule.description && (
                      <p className="text-slate-600">{selectedRule.description}</p>
                    )}
                    {preview?.contractScope === 'probation' && selectedRule.payerType === 'employer' && (
                      <p className="text-[11px] font-medium text-amber-800">
                        • Lưu ý hợp đồng thử việc: ngày nghỉ hưởng lương được tính theo tỷ lệ hưởng thử việc trên hợp đồng.
                      </p>
                    )}
                    {selectedRule.payerType === 'social_insurance' && selectedRule.leaveTypeCode === 'sick' && (
                      <p className="text-[11px] font-medium text-sky-800">
                        • Lưu ý chi trả: trợ cấp ốm đau do Cơ quan BHXH chi trả theo giấy nghỉ C65-HD, không cộng vào lương công phòng khám.
                      </p>
                    )}
                  </>
                )}
                <div className="flex flex-wrap gap-x-4 gap-y-1 text-[11px] text-slate-600 pt-0.5">
                  {selectedRule.maxDaysPerRequest != null && (
                    <span>
                      • Tối đa: <strong>{selectedRule.maxDaysPerRequest} ngày/lần</strong>
                    </span>
                  )}
                  {selectedRule.claimWindowDays != null && (
                    <span>
                      • Thời hạn: <strong>Trong {selectedRule.claimWindowDays} ngày</strong> từ ngày sự kiện
                    </span>
                  )}
                  {selectedRule.allowRetroactiveDays > 0 && (
                    <span>
                      • Cho phép nộp bổ sung lùi: <strong>{selectedRule.allowRetroactiveDays} ngày</strong>
                    </span>
                  )}
                  {selectedRule.legalReference && (
                    <span className="text-sky-800 font-medium">• ⚖ {selectedRule.legalReference}</span>
                  )}
                </div>
              </div>
            )}

            {/* Optional Event Date (e.g. Baby's Birth Date for Paternity Leave) */}
            {selectedRule && (selectedRule.claimWindowDays != null || selectedRule.eventDateLabel) && (
              <div className="field">
                <label
                  htmlFor="event-date"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  {selectedRule.eventDateLabel || 'Ngày diễn ra sự kiện'}{' '}
                  {isEventDateRequired && <span style={{ color: '#dc2626' }}>*</span>}
                </label>
                <input
                  id="event-date"
                  type="date"
                  className="input"
                  value={eventDate}
                  onChange={(e) => setEventDate(e.target.value)}
                  disabled={submitting}
                  required={isEventDateRequired}
                />
              </div>
            )}

            {/* Start / End Dates + Half-day Session */}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <div className="field">
                <label
                  htmlFor="start-date"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  Từ ngày <span style={{ color: '#dc2626' }}>*</span>
                </label>
                <input
                  id="start-date"
                  type="date"
                  className="input"
                  value={startDate}
                  min={minAllowedStartDate}
                  onChange={(e) => handleStartDateChange(e.target.value)}
                  disabled={submitting}
                  required
                />
              </div>

              <div className="field">
                <label
                  htmlFor="end-date"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  Đến ngày <span style={{ color: '#dc2626' }}>*</span>
                </label>
                <input
                  id="end-date"
                  type="date"
                  className="input"
                  value={endDate}
                  min={startDate || minAllowedStartDate}
                  onChange={(e) => setEndDate(e.target.value)}
                  disabled={submitting}
                  required
                />
              </div>

              <div className="field">
                <label
                  htmlFor="half-day-select"
                  style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
                >
                  Hình thức trong ngày
                </label>
                <select
                  id="half-day-select"
                  className="input"
                  value={halfDaySession}
                  disabled={
                    submitting ||
                    startDate !== endDate ||
                    (selectedRule != null && !selectedRule.allowHalfDay)
                  }
                  onChange={(e) => setHalfDaySession(e.target.value as HalfDaySession)}
                >
                  <option value="full">Nghỉ nguyên ngày (1.0)</option>
                  <option value="morning">Nghỉ buổi sáng (0.5 ngày)</option>
                  <option value="afternoon">Nghỉ buổi chiều (0.5 ngày)</option>
                </select>
              </div>
            </div>

            {/* Live Policy Calculation & Conflict Preview */}
            <div
              style={{
                padding: '0.55rem 0.75rem',
                borderRadius: '8px',
                backgroundColor: daysError ? '#fef2f2' : '#f0fdf4',
                border: `1px solid ${daysError ? '#fecaca' : '#bbf7d0'}`,
                fontSize: '0.8rem',
              }}
            >
              {daysError ? (
                <span style={{ color: '#dc2626', fontWeight: 600 }}>{daysError}</span>
              ) : preview ? (
                <div className="space-y-1 text-emerald-900">
                  <div>
                    Số ngày tính nghỉ:{' '}
                    <strong>{preview.calculatedDays} ngày</strong> (
                    {preview.countingMode === 'calendar_days'
                      ? 'Tính theo ngày dương lịch (kể cả Lễ, Tết)'
                      : 'Ngày làm việc (T2–CN) — đã trừ ngày Lễ, Tết'}
                    )
                  </div>
                  {preview.excludedHolidays.length > 0 && (
                    <div className="text-xs text-teal-800">
                      🎉 Đã tự động trừ ngày nghỉ Lễ, Tết không tính vào phép:{' '}
                      <strong>{preview.excludedHolidays.join(', ')}</strong>
                    </div>
                  )}
                </div>
              ) : (
                <span style={{ color: '#475569' }}>Đang tính số ngày nghỉ theo chính sách...</span>
              )}
            </div>

            {/* Schedule & Procedure Conflict Warnings */}
            {preview &&
              (preview.conflictingShifts.length > 0 || preview.conflictingProcedures.length > 0) && (
                <div className="rounded-lg border border-amber-300 bg-amber-50 p-3 text-xs text-amber-900 space-y-1">
                  <div className="font-bold">
                    ⚠️ Cảnh báo trùng lịch phân công ({preview.conflictingShifts.length} ca trực,{' '}
                    {preview.conflictingProcedures.length} phiếu thủ thuật):
                  </div>
                  {preview.conflictingShifts.map((sh, idx) => (
                    <div key={idx}>
                      • Ca {sh.shiftName} ngày {sh.date} ({sh.facilityName})
                    </div>
                  ))}
                  {preview.conflictingProcedures.map((pr, idx) => (
                    <div key={idx}>
                      • Phiếu thủ thuật <strong>{pr.slipNumber}</strong> ({pr.serviceName}) ngày{' '}
                      {pr.procedureDate}
                    </div>
                  ))}
                  <div className="text-[11px] text-amber-800 pt-0.5">
                    Bạn vẫn có thể gửi đơn; Trưởng khoa sẽ nhìn thấy cảnh báo này để bố trí nhân sự trực thay.
                  </div>
                </div>
              )}

            {/* Reason Field */}
            <div className="field">
              <div
                style={{
                  display: 'flex',
                  alignItems: 'baseline',
                  justifyContent: 'space-between',
                  marginBottom: '4px',
                }}
              >
                <label htmlFor="reason" style={{ fontWeight: 600, fontSize: '12px', margin: 0 }}>
                  Lý do xin nghỉ & bàn giao công việc <span style={{ color: '#dc2626' }}>*</span>
                </label>
                <small
                  style={{
                    fontSize: '11px',
                    fontWeight: showReasonError ? 600 : 400,
                    color: showReasonError ? '#dc2626' : '#64748b',
                  }}
                >
                  {reasonLength} / 500 ký tự {reasonLength < 10 ? '(tối thiểu 10)' : ''}
                </small>
              </div>
              <textarea
                id="reason"
                className="input"
                rows={3}
                value={reason}
                onChange={(e) => {
                  setReason(e.target.value);
                  if (!reasonTouched) setReasonTouched(true);
                }}
                onBlur={() => setReasonTouched(true)}
                placeholder="Mô tả cụ thể lý do xin nghỉ và người nhận bàn giao ca (nếu có)..."
                disabled={submitting}
                required
              />
            </div>

            {/* File Attachment */}
            <div className="field">
              <label
                style={{ fontWeight: 600, fontSize: '12px', marginBottom: '4px', display: 'block' }}
              >
                Tệp chứng từ đính kèm{' '}
                {selectedRule?.requireAttachment ? (
                  <span style={{ color: '#dc2626', fontWeight: 700 }}>
                    * (Bắt buộc đối với chế độ này)
                  </span>
                ) : (
                  <span style={{ fontWeight: 400, color: '#64748b' }}>(tùy chọn)</span>
                )}
              </label>
              <input
                ref={fileInputRef}
                type="file"
                accept=".pdf,image/png,image/jpeg"
                onChange={handleFileChange}
                disabled={submitting}
                style={{ display: 'none' }}
              />
              {existingAttachmentUrl ? (
                <div
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'space-between',
                    gap: '10px',
                    background: '#f8fafc',
                    border: '1px solid #cbd5e1',
                    borderRadius: '8px',
                    padding: '6px 10px',
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: '8px', minWidth: 0 }}>
                    <Icon name="file" size={15} />
                    <a
                      href={existingAttachmentUrl}
                      target="_blank"
                      rel="noreferrer"
                      style={{
                        fontSize: '12.5px',
                        fontWeight: 500,
                        color: '#0f172a',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                      }}
                      title={fileNameFromUrl(existingAttachmentUrl)}
                    >
                      {fileNameFromUrl(existingAttachmentUrl)}
                    </a>
                  </div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '6px', flexShrink: 0 }}>
                    <button
                      type="button"
                      className="button secondary small"
                      onClick={() => fileInputRef.current?.click()}
                      disabled={submitting}
                      style={{ minHeight: '28px', padding: '2px 10px', fontSize: '11.5px' }}
                    >
                      Thay tệp
                    </button>
                    <button
                      type="button"
                      className="icon-button"
                      onClick={() => setRemoveExistingAttachment(true)}
                      disabled={submitting}
                      title="Xóa tệp đính kèm"
                      style={{ width: '26px', height: '26px', padding: '2px', color: '#dc2626' }}
                    >
                      <Icon name="close" size={14} />
                    </button>
                  </div>
                </div>
              ) : !attachment ? (
                <div
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'space-between',
                    gap: '10px',
                    flexWrap: 'wrap',
                    background: '#f8fafc',
                    border: `1px dashed ${selectedRule?.requireAttachment ? '#f87171' : '#cbd5e1'}`,
                    borderRadius: '8px',
                    padding: '6px 10px',
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: '10px', flexWrap: 'wrap' }}>
                    <button
                      type="button"
                      className="button secondary small"
                      onClick={() => fileInputRef.current?.click()}
                      disabled={submitting}
                      style={{ minHeight: '30px', padding: '4px 12px', fontSize: '12px' }}
                    >
                      <Icon name="file" size={14} /> Chọn tệp chứng từ
                    </button>
                    <span style={{ fontSize: '12px', color: '#64748b' }}>
                      PDF, JPG, PNG (tối đa 10 MB — Giấy nghỉ BHXH, Giấy chứng sinh, Kết hôn/Chứng tử...)
                    </span>
                  </div>
                  {removeExistingAttachment && (
                    <button
                      type="button"
                      className="button secondary small"
                      onClick={() => setRemoveExistingAttachment(false)}
                      disabled={submitting}
                      style={{ minHeight: '26px', padding: '2px 10px', fontSize: '11px' }}
                    >
                      Hoàn tác xóa tệp cũ
                    </button>
                  )}
                </div>
              ) : (
                <div
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'space-between',
                    gap: '10px',
                    background: '#f8fafc',
                    border: '1px solid #cbd5e1',
                    borderRadius: '8px',
                    padding: '6px 10px',
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: '8px', minWidth: 0 }}>
                    <Icon name="file" size={15} />
                    <span
                      style={{
                        fontSize: '12.5px',
                        fontWeight: 500,
                        color: '#0f172a',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                      }}
                      title={attachment.name}
                    >
                      {attachment.name}
                    </span>
                    <span style={{ fontSize: '11.5px', color: '#64748b', flexShrink: 0 }}>
                      ({(attachment.size / (1024 * 1024)).toFixed(2)} MB)
                    </span>
                  </div>
                  <button
                    type="button"
                    className="icon-button"
                    onClick={handleRemoveFile}
                    disabled={submitting}
                    title="Xóa tệp đính kèm"
                    style={{
                      width: '26px',
                      height: '26px',
                      padding: '2px',
                      color: '#dc2626',
                      flexShrink: 0,
                    }}
                  >
                    <Icon name="close" size={14} />
                  </button>
                </div>
              )}
            </div>
          </div>

          <div
            className="form-actions"
            style={{
              display: 'flex',
              justifyContent: 'flex-end',
              gap: '0.65rem',
              marginTop: '0.5rem',
              paddingTop: '0.75rem',
              borderTop: '1px solid #e2e8f0',
              position: 'static',
            }}
          >
            <button
              type="button"
              className="button secondary"
              onClick={() => navigate('/me/leave-requests')}
              disabled={submitting}
            >
              Hủy
            </button>
            <button
              type="submit"
              className="button primary"
              disabled={isSubmitDisabled}
              style={{ minWidth: '145px' }}
            >
              {submitting ? (
                <>
                  <span className="vnc-spinner" aria-hidden="true" />
                  <span>{isEdit ? 'Đang lưu...' : 'Đang gửi đơn...'}</span>
                </>
              ) : isEdit ? (
                'Lưu thay đổi'
              ) : (
                'Gửi đơn xin nghỉ'
              )}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
