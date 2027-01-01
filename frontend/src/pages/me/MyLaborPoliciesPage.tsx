import { useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import Alert from '../../components/ui/Alert';
import Icon from '../../components/ui/Icon';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import {
  contractScopeLabelVi,
  type EmployeeLaborPolicyOverviewDto,
  type LaborPolicyConfigDto,
  type LeavePolicyRuleDto,
  type PolicyChangeNoticeDto,
} from '../../types/laborPolicy';
import { getTodayInVietnam } from '../../utils/leaveRules';

type TabKey = 'leave_rules' | 'annual_quota' | 'overtime_bhxh' | 'holidays';

const VALID_TABS: TabKey[] = ['leave_rules', 'annual_quota', 'overtime_bhxh', 'holidays'];

const PAYER_LABELS: Record<string, { label: string; cls: string }> = {
  employer: {
    label: 'Đơn vị trả lương',
    cls: 'bg-emerald-50 text-emerald-700 border-emerald-200',
  },
  social_insurance: {
    label: 'Quỹ BHXH chi trả',
    cls: 'bg-sky-50 text-sky-700 border-sky-200',
  },
  unpaid: {
    label: 'Không hưởng lương',
    cls: 'bg-slate-100 text-slate-600 border-slate-200',
  },
};

const UNIT_LABELS: Record<string, string> = {
  days: 'ngày',
  hours: 'giờ',
  percent: '%',
  years: 'năm',
  months: 'tháng',
  boolean: '',
};

const LEAVE_TYPE_GROUPS = [
  { key: 'all', label: 'Tất cả chế độ' },
  { key: 'annual', label: 'Phép năm' },
  { key: 'personal_paid', label: 'Hiếu / Hỉ / Nghỉ bù' },
  { key: 'sick', label: 'Ốm đau (BHXH)' },
  { key: 'maternity', label: 'Thai sản (BHXH)' },
  { key: 'unpaid', label: 'Không lương' },
  { key: 'other', label: 'Chế độ khác' },
];

function formatDateVi(d?: string | null): string {
  if (!d) return '—';
  const parts = d.slice(0, 10).split('-');
  if (parts.length !== 3) return d;
  return `${parts[2]}/${parts[1]}/${parts[0]}`;
}

function formatConfigValue(cfg: LaborPolicyConfigDto): string {
  if (cfg.unit === 'boolean') {
    return cfg.numericValue === 1 ? 'Chặn cứng khi vượt trần' : 'Cho phép kèm giải trình';
  }
  const unitLabel = UNIT_LABELS[cfg.unit] ?? cfg.unit;
  return `${cfg.numericValue}${unitLabel ? ` ${unitLabel}` : ''}`;
}

export default function MyLaborPoliciesPage() {
  const todayStr = getTodayInVietnam();
  const currentYear = Number(todayStr.slice(0, 4)) || 2026;

  const [searchParams, setSearchParams] = useSearchParams();
  const tabParam = searchParams.get('tab') as TabKey | null;
  const highlightParam = searchParams.get('highlight') || '';
  const yearParam = Number(searchParams.get('year'));

  const [activeTab, setActiveTab] = useState<TabKey>(
    tabParam && VALID_TABS.includes(tabParam) ? tabParam : 'leave_rules'
  );
  const [selectedYear, setSelectedYear] = useState<number>(
    yearParam >= 2020 && yearParam <= 2050 ? yearParam : currentYear
  );
  const [leaveFilter, setLeaveFilter] = useState<string>('all');
  const [searchTerm, setSearchTerm] = useState<string>('');
  const [showRecentChanges, setShowRecentChanges] = useState<boolean>(true);

  const [data, setData] = useState<EmployeeLaborPolicyOverviewDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  // Sync tab & year when user clicks another notification while already on /me/policies
  useEffect(() => {
    if (tabParam && VALID_TABS.includes(tabParam)) {
      setActiveTab(tabParam);
    }
    if (yearParam >= 2020 && yearParam <= 2050) {
      setSelectedYear(yearParam);
    }
  }, [tabParam, yearParam]);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError('');
    laborPolicyApi
      .getMyPolicyOverview(selectedYear)
      .then((res) => {
        if (active) setData(res);
      })
      .catch((err: unknown) => {
        if (active) {
          setError(
            err instanceof Error ? err.message : 'Không thể tải thông tin chính sách & quy định.'
          );
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [selectedYear]);

  // Smoothly scroll highlighted item into view after data renders
  useEffect(() => {
    if (!highlightParam || loading || !data) return;
    const timer = window.setTimeout(() => {
      const el = document.getElementById(`policy-item-${highlightParam}`);
      if (el) {
        el.scrollIntoView({ behavior: 'smooth', block: 'center' });
      }
    }, 120);
    return () => window.clearTimeout(timer);
  }, [highlightParam, activeTab, loading, data]);

  const changeByKey = useMemo(() => {
    const map = new Map<string, PolicyChangeNoticeDto>();
    for (const c of data?.recentChanges ?? []) {
      map.set(c.key.toLowerCase(), c);
    }
    return map;
  }, [data?.recentChanges]);

  const filteredLeaveRules = useMemo(() => {
    const rules = data?.leaveRules ?? [];
    const q = searchTerm.trim().toLowerCase();
    return rules.filter((r) => {
      if (leaveFilter !== 'all' && r.leaveTypeCode !== leaveFilter) return false;
      if (!q) return true;
      return (
        r.name.toLowerCase().includes(q) ||
        (r.description || '').toLowerCase().includes(q) ||
        (r.legalReference || '').toLowerCase().includes(q)
      );
    });
  }, [data?.leaveRules, leaveFilter, searchTerm]);

  const annualConfigs = useMemo(
    () => (data?.configs ?? []).filter((c) => c.category === 'annual_quota'),
    [data?.configs]
  );

  const workAndOtGroups = useMemo(() => {
    const all = data?.configs ?? [];
    return [
      {
        category: 'working_hours',
        title: 'Thời giờ làm việc & Nghỉ ngơi',
        items: all.filter((c) => c.category === 'working_hours'),
      },
      {
        category: 'overtime',
        title: 'Trần làm thêm giờ (OT) & Hệ số lương OT',
        items: all.filter((c) => c.category === 'overtime'),
      },
      {
        category: 'social_insurance',
        title: 'Bảo hiểm xã hội & Bảo vệ lao động nữ',
        items: all.filter((c) => c.category === 'social_insurance'),
      },
    ].filter((g) => g.items.length > 0);
  }, [data?.configs]);

  function handleTabChange(nextTab: TabKey) {
    setActiveTab(nextTab);
    const next = new URLSearchParams(searchParams);
    next.set('tab', nextTab);
    next.delete('highlight');
    setSearchParams(next, { replace: true });
  }

  function handleJumpToChange(change: PolicyChangeNoticeDto) {
    const target: TabKey = VALID_TABS.includes(change.targetTab as TabKey)
      ? (change.targetTab as TabKey)
      : 'leave_rules';
    setActiveTab(target);
    if (target === 'leave_rules') {
      setLeaveFilter('all');
      setSearchTerm('');
    }
    const next = new URLSearchParams(searchParams);
    next.set('tab', target);
    next.set('highlight', change.key);
    setSearchParams(next, { replace: true });
  }

  function renderEffectiveBadge(effectiveFrom: string) {
    if (effectiveFrom > todayStr) {
      return (
        <span className="inline-flex items-center rounded-full bg-indigo-50 px-2 py-0.5 text-[11px] font-semibold text-indigo-700 border border-indigo-200">
          Sắp áp dụng từ {formatDateVi(effectiveFrom)}
        </span>
      );
    }
    return null;
  }

  function isHighlighted(key: string): boolean {
    return Boolean(highlightParam) && highlightParam.toLowerCase() === key.toLowerCase();
  }

  const quota = data?.quotaSummary ?? null;
  const upcomingHolidayId = useMemo(() => {
    const next = (data?.holidays ?? []).find((h) => h.holidayDate >= todayStr);
    return next?.holidayId ?? null;
  }, [data?.holidays, todayStr]);

  return (
    <div className="mx-auto max-w-7xl space-y-5 pb-12">
      {/* Header */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <span className="inline-flex items-center gap-1.5 rounded-full bg-teal-50 px-3 py-1 text-xs font-semibold text-teal-700 border border-teal-200">
              <Icon name="shield" size={14} />
              Tra cứu Chính sách & Quy định áp dụng (Chỉ đọc)
            </span>
            {quota?.contractScope && (
              <span className="inline-flex items-center rounded-full bg-slate-100 px-3 py-1 text-xs font-semibold text-slate-700 border border-slate-200">
                Nhóm hợp đồng: {contractScopeLabelVi(quota.contractScope)}
              </span>
            )}
          </div>
          <h1 className="mt-2 text-2xl font-bold tracking-tight text-slate-900">
            Chính sách Nghỉ phép, Giờ làm thêm & Lịch nghỉ Lễ
          </h1>
          <p className="mt-1 text-xs text-slate-500">
            Tổng hợp chế độ nghỉ phù hợp với hồ sơ của bạn, quỹ phép năm, trần OT & hệ số lương OT hiện hành và lịch nghỉ Lễ, Tết.
          </p>
        </div>

        <div className="flex items-center gap-2.5">
          <select
            aria-label="Chọn năm tra cứu"
            value={selectedYear}
            onChange={(e) => setSelectedYear(Number(e.target.value))}
            style={{ width: 'auto' }}
            className="shrink-0 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-semibold text-slate-800"
          >
            {[2025, 2026, 2027, 2028, 2029].map((yr) => (
              <option key={yr} value={yr}>
                Năm {yr}
              </option>
            ))}
          </select>

          <Link
            to="/me/leave-requests/new"
            className="inline-flex items-center gap-1.5 rounded-lg bg-teal-700 px-3.5 py-2 text-sm font-semibold text-white shadow-xs hover:bg-teal-800 transition-colors"
            style={{ textDecoration: 'none' }}
          >
            + Tạo đơn nghỉ phép
          </Link>
        </div>
      </div>

      {error && <Alert variant="error">{error}</Alert>}

      {/* Recent / Upcoming Policy Changes Banner */}
      {data && data.recentChanges.length > 0 && (
        <div className="rounded-xl border border-amber-200 bg-amber-50/70 p-4 space-y-2.5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2 text-sm font-bold text-amber-950">
              <Icon name="bell" size={16} />
              Cập nhật chính sách trong 30 ngày gần đây & sắp có hiệu lực ({data.recentChanges.length})
            </div>
            <div className="flex items-center gap-3">
              {showRecentChanges && (
                <span className="hidden sm:inline text-[11px] text-amber-800">
                  Bấm vào từng mục để xem chi tiết vị trí áp dụng
                </span>
              )}
              <button
                type="button"
                onClick={() => setShowRecentChanges((v) => !v)}
                className="rounded-md border border-amber-300 bg-white px-2.5 py-1 text-xs font-semibold text-amber-900 hover:bg-amber-100/70 transition cursor-pointer"
              >
                {showRecentChanges ? 'Ẩn bớt' : `Hiện cập nhật (${data.recentChanges.length})`}
              </button>
            </div>
          </div>
          {showRecentChanges && (
            <div className="grid grid-cols-1 gap-2 md:grid-cols-2 lg:grid-cols-3">
              {data.recentChanges.slice(0, 6).map((ch) => (
                <button
                  key={`${ch.itemType}-${ch.key}-${ch.effectiveFrom}`}
                  type="button"
                  onClick={() => handleJumpToChange(ch)}
                  className={`text-left rounded-lg border p-3 transition hover:shadow-xs cursor-pointer ${
                    isHighlighted(ch.key)
                      ? 'border-amber-500 bg-white ring-2 ring-amber-300'
                      : 'border-amber-200/80 bg-white/90 hover:border-amber-400'
                  }`}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="text-xs font-bold text-slate-900 line-clamp-1">{ch.title}</div>
                    <span
                      className={`shrink-0 rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                        ch.isUpcoming
                          ? 'bg-indigo-100 text-indigo-800'
                          : 'bg-emerald-100 text-emerald-800'
                      }`}
                    >
                      {ch.isUpcoming ? `Từ ${formatDateVi(ch.effectiveFrom)}` : formatDateVi(ch.effectiveFrom)}
                    </span>
                  </div>
                  <div className="mt-1 text-[11px] font-medium text-amber-900 line-clamp-2">
                    {ch.summary}
                  </div>
                  {ch.legalReference && (
                    <div className="mt-1 text-[10px] text-slate-500 truncate">
                      ⚖ {ch.legalReference}
                    </div>
                  )}
                </button>
              ))}
            </div>
          )}
        </div>
      )}

      {/* 4 Tabs */}
      <div className="border-b border-slate-200">
        <nav className="-mb-px flex flex-wrap gap-2">
          {[
            {
              key: 'leave_rules' as TabKey,
              label: `1. Chế độ Nghỉ áp dụng (${data?.leaveRules.length ?? 0})`,
            },
            {
              key: 'annual_quota' as TabKey,
              label: '2. Quỹ Phép Năm & Công thức tính',
            },
            {
              key: 'overtime_bhxh' as TabKey,
              label: '3. Trần OT, Hệ số OT & BHXH',
            },
            {
              key: 'holidays' as TabKey,
              label: `4. Lịch nghỉ Lễ, Tết ${selectedYear} (${data?.holidays.length ?? 0})`,
            },
          ].map((t) => (
            <button
              key={t.key}
              type="button"
              onClick={() => handleTabChange(t.key)}
              className={`border-b-2 px-4 py-2.5 text-sm font-semibold transition-colors cursor-pointer ${
                activeTab === t.key
                  ? 'border-teal-700 text-teal-800'
                  : 'border-transparent text-slate-500 hover:border-slate-300 hover:text-slate-700'
              }`}
            >
              {t.label}
            </button>
          ))}
        </nav>
      </div>

      {loading && !data ? (
        <div className="rounded-xl border border-slate-200 bg-white p-10 text-center text-sm text-slate-500">
          Đang tải chính sách & quy định áp dụng...
        </div>
      ) : (
        <>
          {/* TAB 1: LEAVE RULES */}
          {activeTab === 'leave_rules' && data && (
            <div className="space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex flex-wrap gap-1.5">
                  {LEAVE_TYPE_GROUPS.map((g) => (
                    <button
                      key={g.key}
                      type="button"
                      onClick={() => setLeaveFilter(g.key)}
                      className={`rounded-full px-3 py-1 text-xs font-semibold border transition cursor-pointer ${
                        leaveFilter === g.key
                          ? 'bg-teal-700 text-white border-teal-700'
                          : 'bg-white text-slate-600 border-slate-200 hover:bg-slate-50'
                      }`}
                    >
                      {g.label}
                    </button>
                  ))}
                </div>
                <input
                  type="text"
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  placeholder="Tìm nhanh theo tên chế độ hoặc căn cứ..."
                  className="w-full sm:w-72 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs"
                />
              </div>

              <div className="rounded-xl border border-slate-200 bg-white shadow-xs overflow-x-auto">
                <table className="w-full text-left text-sm">
                  <thead className="bg-slate-50 border-b border-slate-200 text-xs font-semibold uppercase text-slate-600">
                    <tr>
                      <th className="px-4 py-3">Chế độ nghỉ</th>
                      <th className="px-4 py-3">Nguồn chi trả & Tỷ lệ</th>
                      <th className="px-4 py-3">Định mức tối đa</th>
                      <th className="px-4 py-3">Quy tắc tính ngày</th>
                      <th className="px-4 py-3">Hiệu lực</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {filteredLeaveRules.length === 0 ? (
                      <tr>
                        <td colSpan={5} className="px-4 py-8 text-center text-xs text-slate-500">
                          Không tìm thấy chế độ nghỉ phù hợp với bộ lọc hiện tại.
                        </td>
                      </tr>
                    ) : (
                      filteredLeaveRules.map((rule: LeavePolicyRuleDto) => {
                        const payer = PAYER_LABELS[rule.payerType] ?? PAYER_LABELS.employer;
                        const highlighted = isHighlighted(rule.subCode);
                        const changeInfo = changeByKey.get(rule.subCode.toLowerCase());
                        return (
                          <tr
                            key={rule.ruleId}
                            id={`policy-item-${rule.subCode}`}
                            className={`align-top transition-colors ${
                              highlighted
                                ? 'bg-amber-50/90 ring-2 ring-inset ring-amber-400'
                                : 'hover:bg-slate-50/60'
                            }`}
                          >
                            <td
                              className="px-4 py-3.5 max-w-md break-words"
                              style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}
                            >
                              <div className="flex flex-wrap items-center gap-2">
                                <span className="font-bold text-slate-900">{rule.name}</span>
                                {renderEffectiveBadge(rule.effectiveFrom)}
                              </div>
                              {rule.description && (
                                <p className="mt-1 text-xs text-slate-600 leading-relaxed whitespace-normal">
                                  {rule.description}
                                </p>
                              )}
                              {changeInfo && (
                                <div className="mt-2 rounded-md border border-amber-300 bg-amber-50 px-2.5 py-1.5 text-[11px] font-medium text-amber-950 whitespace-normal">
                                  Thay đổi: <strong>{changeInfo.summary}</strong> (Hiệu lực từ{' '}
                                  {formatDateVi(changeInfo.effectiveFrom)})
                                </div>
                              )}
                              {rule.legalReference && (
                                <div className="mt-1.5 text-[11px] font-medium text-teal-700 whitespace-normal">
                                  ⚖ {rule.legalReference}
                                </div>
                              )}
                            </td>

                            <td className="px-4 py-3.5 whitespace-nowrap">
                              <span
                                className={`inline-flex rounded-full border px-2.5 py-0.5 text-xs font-semibold ${payer.cls}`}
                              >
                                {payer.label}
                              </span>
                              <div className="mt-1 text-xs font-bold text-slate-800">
                                Hưởng {rule.benefitRatePercent}%
                              </div>
                            </td>

                            <td className="px-4 py-3.5 text-xs text-slate-700 whitespace-nowrap space-y-1">
                              <div>
                                Mỗi lần:{' '}
                                <strong>
                                  {rule.maxDaysPerRequest != null
                                    ? `${rule.maxDaysPerRequest} ngày`
                                    : 'Theo quỹ / chứng từ'}
                                </strong>
                              </div>
                              {rule.maxDaysPerYear != null && (
                                <div>
                                  Trần năm: <strong>{rule.maxDaysPerYear} ngày/năm</strong>
                                </div>
                              )}
                              {rule.claimWindowDays != null && (
                                <div className="text-sky-800">
                                  Thời hạn: trong <strong>{rule.claimWindowDays} ngày</strong>
                                </div>
                              )}
                            </td>

                            <td
                              className="px-4 py-3.5 text-xs text-slate-600 space-y-1"
                              style={{ whiteSpace: 'normal' }}
                            >
                              <div>
                                {rule.countingMode === 'calendar_days'
                                  ? 'Tính ngày dương lịch (kể cả Lễ, Tết)'
                                  : 'Ngày làm việc (T2–CN, trừ Lễ, Tết)'}
                              </div>
                              <div>
                                {rule.allowHalfDay ? '✓ Hỗ trợ nghỉ 0.5 ngày' : '• Nghỉ nguyên ngày'}
                              </div>
                              <div>
                                {rule.requireAttachment
                                  ? '📎 Bắt buộc đính kèm chứng từ'
                                  : '• Chứng từ tùy chọn'}
                              </div>
                              {rule.allowRetroactiveDays > 0 && (
                                <div className="text-slate-500">
                                  Nộp bổ sung lùi tối đa {rule.allowRetroactiveDays} ngày
                                </div>
                              )}
                            </td>

                            <td className="px-4 py-3.5 whitespace-nowrap text-xs font-mono text-slate-600">
                              {formatDateVi(rule.effectiveFrom)}
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {/* TAB 2: ANNUAL QUOTA & FORMULA */}
          {activeTab === 'annual_quota' && data && (
            <div className="space-y-5">
              {quota ? (
                <div className="rounded-xl border border-teal-200 bg-gradient-to-br from-teal-50/80 to-white p-5 shadow-xs space-y-4">
                  <div className="flex flex-wrap items-start justify-between gap-4">
                    <div>
                      <div className="text-xs font-semibold uppercase tracking-wide text-teal-700">
                        Quỹ phép năm {quota.year} của bạn
                      </div>
                      <h2 className="mt-1 text-lg font-bold text-slate-900">
                        {quota.fullName} ({quota.staffCode})
                        {quota.departmentName ? ` · ${quota.departmentName}` : ''}
                      </h2>
                    </div>

                    <div className="text-right">
                      <div className="text-xs text-slate-500">Số ngày phép còn lại</div>
                      <div className="text-3xl font-extrabold text-teal-800 tabular-nums">
                        {Math.max(0, quota.remainingDays)}{' '}
                        <span className="text-sm font-semibold text-slate-500">
                          / {quota.totalEntitlementDays} ngày
                        </span>
                      </div>
                    </div>
                  </div>

                  {quota.isAnnualLeaveEligible === false && (
                    <div className="rounded-lg border border-amber-200 bg-amber-50 px-3.5 py-2.5 text-xs text-amber-900">
                      <strong>Lưu ý áp dụng theo hợp đồng:</strong>{' '}
                      {quota.ineligibleReason || 'Chỉ hợp đồng chính thức dài hạn mới áp dụng quỹ phép năm.'}
                    </div>
                  )}

                  {/* Quota Breakdown */}
                  <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-6">
                    {[
                      {
                        label: 'Phép chuẩn năm',
                        value: `${quota.proratedBaseDays}`,
                        cls: 'bg-white border-slate-200 text-slate-900',
                      },
                      {
                        label: 'Thưởng thâm niên',
                        value: `+${quota.seniorityBonusDays}`,
                        cls: 'bg-white border-slate-200 text-emerald-700',
                      },
                      {
                        label: 'Phép tồn bảo lưu',
                        value: `+${quota.carryOverDays}`,
                        cls: 'bg-white border-slate-200 text-sky-700',
                      },
                      {
                        label: 'Điều chỉnh HR',
                        value:
                          quota.manualAdjustmentDays >= 0
                            ? `+${quota.manualAdjustmentDays}`
                            : `${quota.manualAdjustmentDays}`,
                        cls: 'bg-white border-slate-200 text-slate-800',
                      },
                      {
                        label: 'Đã nghỉ (đã duyệt)',
                        value: `-${quota.usedApprovedDays}`,
                        cls: 'bg-rose-50/60 border-rose-200 text-rose-700',
                      },
                      {
                        label: 'Đang chờ duyệt',
                        value: `-${quota.pendingDays}`,
                        cls: 'bg-amber-50/70 border-amber-200 text-amber-800',
                      },
                    ].map((box) => (
                      <div
                        key={box.label}
                        className={`rounded-lg border px-3 py-2.5 ${box.cls}`}
                      >
                        <div className="text-[11px] font-medium text-slate-500">{box.label}</div>
                        <div className="mt-0.5 text-lg font-extrabold tabular-nums">
                          {box.value} <span className="text-[11px] font-normal">ngày</span>
                        </div>
                      </div>
                    ))}
                  </div>
                </div>
              ) : (
                <div className="rounded-xl border border-slate-200 bg-slate-50 p-4 text-xs text-slate-600">
                  Tài khoản hiện tại không liên kết sổ phép cá nhân; bên dưới là các tham số tính phép năm đang áp dụng chung tại đơn vị.
                </div>
              )}

              <div>
                <h3 className="text-sm font-bold text-slate-900 mb-3">
                  Tham số định lượng Quỹ phép năm đang áp dụng
                </h3>
                <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
                  {annualConfigs.map((cfg) => {
                    const highlighted = isHighlighted(cfg.policyKey);
                    const changeInfo = changeByKey.get(cfg.policyKey.toLowerCase());
                    return (
                      <div
                        key={cfg.configId}
                        id={`policy-item-${cfg.policyKey}`}
                        className={`rounded-xl border p-4 shadow-2xs flex flex-col justify-between gap-3 transition ${
                          highlighted
                            ? 'border-amber-400 bg-amber-50/80 ring-2 ring-amber-300'
                            : 'border-slate-200 bg-white'
                        }`}
                      >
                        <div>
                          <div className="flex flex-wrap items-center justify-between gap-2">
                            <h4 className="text-sm font-bold text-slate-900">{cfg.displayName}</h4>
                            {renderEffectiveBadge(cfg.effectiveFrom)}
                          </div>
                          {cfg.description && (
                            <p className="mt-1 text-xs text-slate-500">{cfg.description}</p>
                          )}
                          {changeInfo && (
                            <div className="mt-2 rounded-md border border-amber-300 bg-amber-50 px-2.5 py-1 text-[11px] font-medium text-amber-950">
                              Thay đổi: <strong>{changeInfo.summary}</strong>
                            </div>
                          )}
                        </div>
                        <div className="border-t border-slate-100 pt-2.5 flex items-end justify-between">
                          <div>
                            <div className="text-xl font-extrabold text-teal-800">
                              {formatConfigValue(cfg)}
                            </div>
                            <div className="text-[11px] text-slate-400">
                              Hiệu lực từ {formatDateVi(cfg.effectiveFrom)}
                            </div>
                          </div>
                          {cfg.legalReference && (
                            <div className="text-[11px] text-teal-700 font-medium text-right max-w-[55%]">
                              ⚖ {cfg.legalReference}
                            </div>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            </div>
          )}

          {/* TAB 3: OVERTIME, WORKING HOURS & BHXH */}
          {activeTab === 'overtime_bhxh' && data && (
            <div className="space-y-5">
              {quota && (
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  {[
                    {
                      title: 'Giờ làm thêm (OT) tháng này của bạn',
                      used: quota.monthlyOvertimeHours,
                      cap: quota.monthlyOvertimeCapHours,
                      note: 'Theo trần làm thêm giờ hàng tháng (Điều 107 BLLĐ 2019)',
                    },
                    {
                      title: `Lũy kế giờ làm thêm (OT) năm ${quota.year}`,
                      used: quota.yearlyOvertimeHours,
                      cap: quota.yearlyOvertimeCapHours,
                      note: 'Tổng số giờ OT đã xác nhận trong năm',
                    },
                  ].map((ot) => {
                    const pct = ot.cap > 0 ? Math.min(100, Math.round((ot.used / ot.cap) * 100)) : 0;
                    const over = ot.cap > 0 && ot.used >= ot.cap;
                    return (
                      <div
                        key={ot.title}
                        className="rounded-xl border border-slate-200 bg-white p-4 shadow-2xs"
                      >
                        <div className="flex items-center justify-between text-xs font-semibold text-slate-700">
                          <span>{ot.title}</span>
                          <span className={over ? 'text-rose-700 font-bold' : 'text-teal-800 font-bold'}>
                            {ot.used} / {ot.cap} giờ ({pct}%)
                          </span>
                        </div>
                        <div className="mt-2 h-2 w-full rounded-full bg-slate-100 overflow-hidden">
                          <div
                            className={`h-full rounded-full transition-all ${
                              over ? 'bg-rose-500' : pct >= 80 ? 'bg-amber-500' : 'bg-teal-600'
                            }`}
                            style={{ width: `${pct}%` }}
                          />
                        </div>
                        <div className="mt-1.5 text-[11px] text-slate-500">{ot.note}</div>
                      </div>
                    );
                  })}
                </div>
              )}

              {workAndOtGroups.map((group) => (
                <div
                  key={group.category}
                  className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs space-y-4"
                >
                  <h3 className="text-base font-bold text-slate-900">{group.title}</h3>
                  <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
                    {group.items.map((cfg) => {
                      const highlighted = isHighlighted(cfg.policyKey);
                      const changeInfo = changeByKey.get(cfg.policyKey.toLowerCase());
                      return (
                        <div
                          key={cfg.configId}
                          id={`policy-item-${cfg.policyKey}`}
                          className={`rounded-lg border p-4 flex flex-col justify-between gap-3 transition ${
                            highlighted
                              ? 'border-amber-400 bg-amber-50/80 ring-2 ring-amber-300'
                              : 'border-slate-200 bg-slate-50/50'
                          }`}
                        >
                          <div>
                            <div className="flex flex-wrap items-start justify-between gap-2">
                              <div className="text-sm font-semibold text-slate-900">
                                {cfg.displayName}
                              </div>
                              {renderEffectiveBadge(cfg.effectiveFrom)}
                            </div>
                            {cfg.description && (
                              <p className="mt-1 text-xs text-slate-500">{cfg.description}</p>
                            )}
                            {changeInfo && (
                              <div className="mt-2 rounded-md border border-amber-300 bg-amber-50 px-2.5 py-1 text-[11px] font-medium text-amber-950">
                                Thay đổi: <strong>{changeInfo.summary}</strong>
                              </div>
                            )}
                            {cfg.legalReference && (
                              <div className="mt-1.5 text-[11px] font-medium text-teal-700">
                                ⚖ {cfg.legalReference}
                              </div>
                            )}
                          </div>
                          <div className="border-t border-slate-200/80 pt-2.5 flex items-baseline justify-between">
                            <span className="text-lg font-extrabold text-slate-900">
                              {formatConfigValue(cfg)}
                            </span>
                            <span className="text-[11px] text-slate-400">
                              Từ {formatDateVi(cfg.effectiveFrom)}
                            </span>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                </div>
              ))}
            </div>
          )}

          {/* TAB 4: PUBLIC HOLIDAYS */}
          {activeTab === 'holidays' && data && (
            <div className="rounded-xl border border-slate-200 bg-white shadow-xs overflow-hidden">
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-5 py-4">
                <div>
                  <h3 className="text-base font-bold text-slate-900">
                    Lịch nghỉ Lễ, Tết hưởng nguyên lương năm {selectedYear}
                  </h3>
                  <p className="text-xs text-slate-500 mt-0.5">
                    Các ngày Lễ, Tết dưới đây tự động không bị trừ vào quỹ phép năm và được tính hệ số lương làm thêm 300% nếu có phân công trực.
                  </p>
                </div>
                <span className="rounded-full bg-teal-50 px-3 py-1 text-xs font-semibold text-teal-800 border border-teal-200">
                  Tổng {data.holidays.length} ngày nghỉ lễ
                </span>
              </div>

              {data.holidays.length === 0 ? (
                <div className="p-8 text-center text-sm text-slate-500">
                  Chưa có lịch nghỉ Lễ, Tết công bố cho năm {selectedYear}.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead className="bg-slate-50 border-b border-slate-200 text-xs font-semibold uppercase text-slate-600">
                      <tr>
                        <th className="px-4 py-3 whitespace-nowrap">Ngày</th>
                        <th className="px-4 py-3">Tên dịp nghỉ Lễ / Tết</th>
                        <th className="px-4 py-3 whitespace-nowrap">Phân loại</th>
                        <th className="px-4 py-3 whitespace-nowrap">Trạng thái</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-200">
                      {data.holidays.map((h) => {
                        const highlighted = isHighlighted(h.holidayDate);
                        const isNextUpcoming = h.holidayId === upcomingHolidayId;
                        const isPast = h.holidayDate < todayStr;
                        return (
                          <tr
                            key={h.holidayId}
                            id={`policy-item-${h.holidayDate}`}
                            className={`transition-colors ${
                              highlighted
                                ? 'bg-amber-50/90 ring-2 ring-inset ring-amber-400'
                                : isNextUpcoming
                                ? 'bg-teal-50/40'
                                : 'hover:bg-slate-50/60'
                            }`}
                          >
                            <td className="px-4 py-3 font-mono font-semibold text-teal-800 whitespace-nowrap">
                              {formatDateVi(h.holidayDate)}
                            </td>
                            <td
                              className="px-4 py-3 min-w-[200px]"
                              style={{ whiteSpace: 'normal' }}
                            >
                              <div className="flex flex-wrap items-center gap-2">
                                <span className="font-semibold text-slate-900">{h.name}</span>
                                {isNextUpcoming && (
                                  <span className="rounded-full bg-teal-100 px-2 py-0.5 text-[10px] font-semibold text-teal-800">
                                    Sắp tới
                                  </span>
                                )}
                              </div>
                              {h.note && <div className="text-xs text-slate-500 mt-0.5">{h.note}</div>}
                            </td>
                            <td className="px-4 py-3 whitespace-nowrap">
                              {h.isCompensatoryDay ? (
                                <span className="inline-flex whitespace-nowrap rounded-full bg-amber-50 px-2.5 py-0.5 text-xs font-medium text-amber-800 border border-amber-200">
                                  Nghỉ bù ngày lễ
                                </span>
                              ) : (
                                <span className="inline-flex whitespace-nowrap rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700 border border-emerald-200">
                                  Lễ chính thức (OT 300%)
                                </span>
                              )}
                            </td>
                            <td className="px-4 py-3 whitespace-nowrap text-xs">
                              {isPast ? (
                                <span className="text-slate-400">Đã qua</span>
                              ) : h.holidayDate === todayStr ? (
                                <span className="font-semibold text-teal-700">Hôm nay</span>
                              ) : (
                                <span className="font-medium text-sky-700">Sắp diễn ra</span>
                              )}
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}
        </>
      )}
    </div>
  );
}
