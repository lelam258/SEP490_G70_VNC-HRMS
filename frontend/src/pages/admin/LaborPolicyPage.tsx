import { useCallback, useEffect, useMemo, useState } from 'react';
import Alert from '../../components/ui/Alert';
import Icon from '../../components/ui/Icon';
import Modal from '../../components/ui/Modal';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import type {
  ApplicableGender,
  DepartmentHazardLevel,
  LaborPolicyConfigDto,
  LaborPolicyDashboardDto,
  LeaveCountingMode,
  LeavePayerType,
  LeavePolicyRuleDto,
  SaveLeavePolicyRuleRequest,
  StaffLeaveLedgerRowDto,
} from '../../types/laborPolicy';
import { getTodayInVietnam } from '../../utils/leaveRules';

type TabKey = 'leave_rules' | 'annual_quota' | 'overtime_bhxh' | 'holidays';

const PAYER_LABELS: Record<LeavePayerType, { label: string; cls: string }> = {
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
    cls: 'bg-slate-100 text-slate-700 border-slate-200',
  },
};

const HAZARD_LABELS: Record<DepartmentHazardLevel, string> = {
  normal_12: 'Điều kiện bình thường (Chuẩn 12 ngày/năm)',
  hazardous_14: 'Nặng nhọc, độc hại, nguy hiểm y tế (Chuẩn 14 ngày/năm)',
  special_16: 'Đặc biệt nặng nhọc, độc hại, nguy hiểm (Chuẩn 16 ngày/năm)',
};

const GENDER_BADGES: Record<ApplicableGender, { label: string; cls: string }> = {
  all: { label: 'Mọi giới tính', cls: 'bg-slate-100 text-slate-600' },
  male: { label: 'Chỉ Nam', cls: 'bg-blue-50 text-blue-700 border border-blue-200' },
  female: { label: 'Chỉ Nữ', cls: 'bg-pink-50 text-pink-700 border border-pink-200' },
};

const UNIT_LABELS: Record<string, string> = {
  days: 'ngày',
  hours: 'giờ',
  percent: '%',
  years: 'năm',
  months: 'tháng',
  boolean: 'chế độ (1=Chặn cứng, 0=Giải trình)',
};

function formatDateVi(d?: string | null): string {
  if (!d) return 'Đang áp dụng';
  const parts = d.split('-');
  return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : d;
}

export default function LaborPolicyPage() {
  const todayStr = getTodayInVietnam();
  const currentYear = Number(todayStr.slice(0, 4)) || 2026;

  const [activeTab, setActiveTab] = useState<TabKey>('leave_rules');
  const [selectedYear, setSelectedYear] = useState<number>(currentYear);
  const [leaveFilter, setLeaveFilter] = useState<string>('all');
  const [showHistory, setShowHistory] = useState(false);
  const [showConfigHistory, setShowConfigHistory] = useState(false);

  // Pagination (10 rows / page) for Tab 2 tables
  const PAGE_SIZE = 10;
  const [deptPage, setDeptPage] = useState(1);
  const [ledgerPage, setLedgerPage] = useState(1);

  // Staff Annual Leave Ledgers (Tab 2)
  const [ledgerYear, setLedgerYear] = useState<number>(currentYear);
  const [ledgerSearch, setLedgerSearch] = useState('');
  const [ledgers, setLedgers] = useState<StaffLeaveLedgerRowDto[]>([]);
  const [loadingLedgers, setLoadingLedgers] = useState(false);
  const [ledgerModalOpen, setLedgerModalOpen] = useState(false);
  const [editingLedger, setEditingLedger] = useState<{
    staffId: string;
    staffCode: string;
    fullName: string;
    departmentHazardLevel: DepartmentHazardLevel;
    year: number;
    hazardLevelOverride: string;
    carryOverDays: string;
    manualAdjustmentDays: string;
    note: string;
  } | null>(null);

  const [data, setData] = useState<LaborPolicyDashboardDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  // Modal: Create / Update Leave Policy Rule Version
  const [ruleModalOpen, setRuleModalOpen] = useState(false);
  const [editingRule, setEditingRule] = useState<SaveLeavePolicyRuleRequest | null>(null);
  const [isNewSubRule, setIsNewSubRule] = useState(false);

  // Modal: Update Numeric Config Version
  const [cfgModalOpen, setCfgModalOpen] = useState(false);
  const [editingCfg, setEditingCfg] = useState<{
    category: string;
    policyKey: string;
    displayName: string;
    description: string;
    numericValue: string;
    unit: string;
    effectiveFrom: string;
    legalReference: string;
  } | null>(null);

  // Holiday quick add state
  const [holDate, setHolDate] = useState(`${selectedYear}-01-01`);
  const [holName, setHolName] = useState('');
  const [holComp, setHolComp] = useState(false);
  const [holNote, setHolNote] = useState('');

  const loadDashboard = useCallback(async (yr: number) => {
    try {
      setLoading(true);
      setError('');
      const res = await laborPolicyApi.getDashboard(yr);
      setData(res);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể tải cấu hình chính sách lao động.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadDashboard(selectedYear);
  }, [loadDashboard, selectedYear]);

  const loadLedgers = useCallback(async (yr: number, q: string) => {
    try {
      setLoadingLedgers(true);
      const rows = await laborPolicyApi.listStaffLedgers(yr, q);
      setLedgers(rows);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không tải được sổ phép năm cá nhân.');
    } finally {
      setLoadingLedgers(false);
    }
  }, []);

  useEffect(() => {
    if (activeTab !== 'annual_quota') return;
    setLedgerPage(1);
    const t = window.setTimeout(() => {
      void loadLedgers(ledgerYear, ledgerSearch);
    }, 200);
    return () => window.clearTimeout(t);
  }, [activeTab, ledgerYear, ledgerSearch, loadLedgers]);

  function openLedgerModal(row: StaffLeaveLedgerRowDto) {
    setEditingLedger({
      staffId: row.staffId,
      staffCode: row.staffCode,
      fullName: row.fullName,
      departmentHazardLevel: row.departmentHazardLevel,
      year: row.year,
      hazardLevelOverride: row.hazardLevelOverride || '',
      carryOverDays: String(row.carryOverDays),
      manualAdjustmentDays: String(row.manualAdjustmentDays),
      note: row.note || '',
    });
    setLedgerModalOpen(true);
  }

  async function handleSaveLedger(e: React.FormEvent) {
    e.preventDefault();
    if (!editingLedger) return;
    try {
      setBusy(true);
      setError('');
      await laborPolicyApi.saveStaffLedger(editingLedger.staffId, {
        year: editingLedger.year,
        hazardLevelOverride: (editingLedger.hazardLevelOverride || null) as DepartmentHazardLevel | null,
        carryOverDays: Number(editingLedger.carryOverDays) || 0,
        manualAdjustmentDays: Number(editingLedger.manualAdjustmentDays) || 0,
        note: editingLedger.note.trim() || null,
      });
      setLedgerModalOpen(false);
      setNotice(`Đã cập nhật sổ phép năm ${editingLedger.year} cho ${editingLedger.staffCode} - ${editingLedger.fullName}.`);
      await loadLedgers(ledgerYear, ledgerSearch);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể lưu sổ phép cá nhân.');
    } finally {
      setBusy(false);
    }
  }

  const filteredLeaveRules = useMemo(() => {
    if (!data) return [];
    if (leaveFilter === 'all') return data.activeLeaveRules;
    return data.activeLeaveRules.filter((r) => r.leaveTypeCode === leaveFilter);
  }, [data, leaveFilter]);

  const annualConfigs = useMemo(
    () => (data?.activeConfigs || []).filter((c) => c.category === 'annual_quota'),
    [data]
  );

  const workAndOtConfigs = useMemo(
    () =>
      (data?.activeConfigs || []).filter(
        (c) =>
          c.category === 'working_hours' ||
          c.category === 'overtime' ||
          c.category === 'social_insurance'
      ),
    [data]
  );

  function openEditRuleModal(rule: LeavePolicyRuleDto) {
    setIsNewSubRule(false);
    setEditingRule({
      leaveTypeCode: rule.leaveTypeCode,
      subCode: rule.subCode,
      name: rule.name,
      description: rule.description || '',
      payerType: rule.payerType,
      benefitRatePercent: rule.benefitRatePercent,
      maxDaysPerRequest: rule.maxDaysPerRequest,
      maxDaysPerYear: rule.maxDaysPerYear,
      applicableGender: rule.applicableGender || 'all',
      countingMode: rule.countingMode,
      allowHalfDay: rule.allowHalfDay,
      requireAttachment: rule.requireAttachment,
      claimWindowDays: rule.claimWindowDays,
      allowRetroactiveDays: rule.allowRetroactiveDays,
      eventDateLabel: rule.eventDateLabel || '',
      effectiveFrom: todayStr,
      legalReference: rule.legalReference || '',
      displayOrder: rule.displayOrder,
      isActive: rule.isActive,
    });
    setRuleModalOpen(true);
  }

  function openCreateRuleModal() {
    setIsNewSubRule(true);
    setEditingRule({
      leaveTypeCode: 'personal_paid',
      subCode: '',
      name: '',
      description: '',
      payerType: 'employer',
      benefitRatePercent: 100,
      maxDaysPerRequest: 3,
      maxDaysPerYear: null,
      applicableGender: 'all',
      countingMode: 'working_days',
      allowHalfDay: false,
      requireAttachment: true,
      claimWindowDays: null,
      allowRetroactiveDays: 3,
      eventDateLabel: '',
      effectiveFrom: todayStr,
      legalReference: '',
      displayOrder: 60,
      isActive: true,
    });
    setRuleModalOpen(true);
  }

  async function handleSaveRule(e: React.FormEvent) {
    e.preventDefault();
    if (!editingRule) return;
    try {
      setBusy(true);
      setError('');
      const saved = await laborPolicyApi.saveLeaveRuleVersion(editingRule);
      setRuleModalOpen(false);
      setNotice(
        `Đã lưu phiên bản quy tắc "${saved.name}" (áp dụng từ ${formatDateVi(saved.effectiveFrom)}). Các kỳ lương và đơn nghỉ trước ngày này vẫn giữ nguyên lịch sử cũ.`
      );
      await loadDashboard(selectedYear);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể lưu quy tắc nghỉ phép.');
    } finally {
      setBusy(false);
    }
  }

  function openConfigModal(cfg: LaborPolicyConfigDto) {
    setEditingCfg({
      category: cfg.category,
      policyKey: cfg.policyKey,
      displayName: cfg.displayName,
      description: cfg.description || '',
      numericValue: String(cfg.numericValue),
      unit: cfg.unit,
      effectiveFrom: todayStr,
      legalReference: cfg.legalReference || '',
    });
    setCfgModalOpen(true);
  }

  async function handleSaveConfig(e: React.FormEvent) {
    e.preventDefault();
    if (!editingCfg) return;
    const num = Number(editingCfg.numericValue);
    if (Number.isNaN(num) || num < 0) {
      setError('Giá trị số không hợp lệ.');
      return;
    }
    try {
      setBusy(true);
      setError('');
      const saved = await laborPolicyApi.saveConfigVersion({
        category: editingCfg.category,
        policyKey: editingCfg.policyKey,
        displayName: editingCfg.displayName,
        description: editingCfg.description,
        numericValue: num,
        unit: editingCfg.unit,
        effectiveFrom: editingCfg.effectiveFrom,
        legalReference: editingCfg.legalReference,
      });
      setCfgModalOpen(false);
      setNotice(
        `Đã cập nhật tham số "${saved.displayName}" = ${saved.numericValue} (${UNIT_LABELS[saved.unit] || saved.unit}) có hiệu lực từ ${formatDateVi(saved.effectiveFrom)}.`
      );
      await loadDashboard(selectedYear);
      if (activeTab === 'annual_quota') {
        await loadLedgers(ledgerYear, ledgerSearch);
      }
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể cập nhật tham số.');
    } finally {
      setBusy(false);
    }
  }

  async function handleDeptHazardChange(departmentId: string, level: DepartmentHazardLevel) {
    try {
      setBusy(true);
      setError('');
      await laborPolicyApi.updateDepartmentHazard(departmentId, level);
      setNotice('Đã cập nhật mức điều kiện lao động tính phép năm cho Khoa / Phòng.');
      await Promise.all([loadDashboard(selectedYear), loadLedgers(ledgerYear, ledgerSearch)]);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể cập nhật mức độc hại khoa phòng.');
    } finally {
      setBusy(false);
    }
  }

  async function handleToggleRuleStatus(rule: LeavePolicyRuleDto) {
    try {
      setBusy(true);
      await laborPolicyApi.toggleLeaveRuleActive(rule.ruleId, !rule.isActive);
      setNotice(
        `Đã ${!rule.isActive ? 'kích hoạt lại' : 'tạm ngưng'} chế độ "${rule.name}".`
      );
      await loadDashboard(selectedYear);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể đổi trạng thái chế độ nghỉ.');
    } finally {
      setBusy(false);
    }
  }

  async function handleAddHoliday(e: React.FormEvent) {
    e.preventDefault();
    if (!holName.trim()) {
      setError('Vui lòng nhập tên ngày nghỉ Lễ, Tết.');
      return;
    }
    try {
      setBusy(true);
      setError('');
      await laborPolicyApi.addHoliday({
        holidayDate: holDate,
        name: holName.trim(),
        isCompensatoryDay: holComp,
        note: holNote.trim() || null,
      });
      setHolName('');
      setHolNote('');
      setHolComp(false);
      const yr = Number(holDate.slice(0, 4)) || selectedYear;
      setSelectedYear(yr);
      setNotice(`Đã lưu ngày nghỉ Lễ / Tết "${holName.trim()}" (${formatDateVi(holDate)}).`);
      await loadDashboard(yr);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể thêm ngày nghỉ lễ.');
    } finally {
      setBusy(false);
    }
  }

  async function handleDeleteHoliday(holidayId: string, name: string) {
    try {
      setBusy(true);
      await laborPolicyApi.deleteHoliday(holidayId);
      setNotice(`Đã xóa ngày nghỉ lễ "${name}".`);
      await loadDashboard(selectedYear);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể xóa ngày nghỉ lễ.');
    } finally {
      setBusy(false);
    }
  }

  async function handleSeedStandardHolidays() {
    try {
      setBusy(true);
      await laborPolicyApi.seedStandardHolidays(selectedYear);
      setNotice(`Đã khởi tạo bộ ngày nghỉ Lễ, Tết chuẩn cho năm ${selectedYear}.`);
      await loadDashboard(selectedYear);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Không thể khởi tạo lịch lễ chuẩn.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-7xl space-y-6 pb-12">
      {/* Page Header */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <span className="inline-flex items-center gap-1.5 rounded-full bg-teal-50 px-3 py-1 text-xs font-semibold text-teal-700 border border-teal-200">
            <Icon name="shield" size={14} />
            Quản trị Chính sách Pháp quy Động (Effective-Dated Policy Engine)
          </span>
          <h1 className="mt-2 text-2xl font-bold tracking-tight text-slate-900">
            Chính sách Nghỉ phép, Giờ làm thêm & Bảo hiểm
          </h1>
          <p className="mt-1 text-sm text-slate-600 max-w-3xl">
            Điều chỉnh định mức nghỉ phép (Hiếu/Hỉ, Thai sản nam/nữ, Ốm đau, Phép năm), trần làm thêm giờ, hệ số OT và lịch Lễ Tết khi Nhà nước sửa đổi luật — tự động lưu phiên bản theo ngày hiệu lực, bảo toàn 100% lịch sử kỳ lương cũ.
          </p>
        </div>

        {activeTab === 'leave_rules' && (
          <button
            type="button"
            onClick={openCreateRuleModal}
            className="inline-flex items-center gap-2 rounded-lg bg-teal-700 px-4 py-2.5 text-sm font-semibold text-white shadow-sm hover:bg-teal-800 transition-colors"
          >
            + Thêm chế độ nghỉ mới
          </button>
        )}
      </div>

      {error && <Alert variant="error">{error}</Alert>}
      {notice && <Alert variant="success">{notice}</Alert>}

      {/* 4 Main Policy Tabs */}
      <div className="border-b border-slate-200">
        <nav className="-mb-px flex flex-wrap gap-2">
          {[
            {
              key: 'leave_rules' as TabKey,
              label: '1. Chế độ Nghỉ & Sự kiện (Hiếu/Hỉ, Thai sản, Ốm)',
            },
            {
              key: 'annual_quota' as TabKey,
              label: '2. Quỹ Phép Năm & Độc Hại Khoa Phòng',
            },
            {
              key: 'overtime_bhxh' as TabKey,
              label: '3. Giờ Làm, Trần OT & Ngưỡng BHXH',
            },
            {
              key: 'holidays' as TabKey,
              label: '4. Lịch Nghỉ Lễ, Tết Hằng Năm',
            },
          ].map((tab) => (
            <button
              key={tab.key}
              type="button"
              onClick={() => setActiveTab(tab.key)}
              className={`border-b-2 px-4 py-3 text-sm font-semibold transition-colors ${
                activeTab === tab.key
                  ? 'border-teal-700 text-teal-800 bg-teal-50/40'
                  : 'border-transparent text-slate-500 hover:border-slate-300 hover:text-slate-800'
              }`}
            >
              {tab.label}
            </button>
          ))}
        </nav>
      </div>

      {loading ? (
        <div className="rounded-xl border border-slate-200 bg-white p-12 text-center text-sm text-slate-500">
          Đang tải cấu hình chính sách lao động...
        </div>
      ) : (
        <>
          {/* TAB 1: LEAVE POLICY RULES */}
          {activeTab === 'leave_rules' && data && (
            <div className="space-y-5">
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 bg-white p-4">
                <div className="flex flex-wrap items-center gap-2">
                  {[
                    { code: 'all', label: 'Tất cả chế độ' },
                    { code: 'annual', label: 'Nghỉ phép năm' },
                    { code: 'personal_paid', label: 'Hiếu / Hỉ / Nghỉ bù (Có lương)' },
                    { code: 'maternity', label: 'Thai sản Nam & Nữ (BHXH)' },
                    { code: 'sick', label: 'Ốm đau & Con ốm (BHXH)' },
                    { code: 'unpaid', label: 'Nghỉ không lương' },
                  ].map((f) => (
                    <button
                      key={f.code}
                      type="button"
                      onClick={() => setLeaveFilter(f.code)}
                      className={`rounded-full px-3 py-1.5 text-xs font-semibold transition-colors ${
                        leaveFilter === f.code
                          ? 'bg-teal-700 text-white'
                          : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
                      }`}
                    >
                      {f.label}
                    </button>
                  ))}
                </div>

                {data.historicalLeaveRules.length > 0 && (
                  <button
                    type="button"
                    onClick={() => setShowHistory((s) => !s)}
                    className="text-xs font-semibold text-teal-700 hover:underline"
                  >
                    {showHistory
                      ? 'Ẩn lịch sử phiên bản cũ'
                      : `Xem lịch sử phiên bản luật cũ (${data.historicalLeaveRules.length})`}
                  </button>
                )}
              </div>

              <div className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm">
                <table className="w-full table-fixed text-left text-sm">
                  <thead className="border-b border-slate-200 bg-slate-50 text-[11px] font-semibold uppercase tracking-wide text-slate-600">
                    <tr>
                      <th className="w-[29%] px-4 py-3">Chế độ nghỉ / Sự kiện</th>
                      <th className="w-[22%] px-3 py-3">Nguồn trả & Định mức</th>
                      <th className="w-[19%] px-3 py-3">Quy tắc kiểm tra</th>
                      <th className="w-[18%] px-3 py-3">Hiệu lực & Căn cứ luật</th>
                      <th className="w-[12%] px-3 py-3 text-center">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {filteredLeaveRules.map((rule) => {
                      const payer = PAYER_LABELS[rule.payerType] || PAYER_LABELS.unpaid;
                      return (
                        <tr
                          key={rule.ruleId}
                          className={!rule.isActive ? 'bg-slate-50/70 opacity-60' : 'hover:bg-slate-50/70 transition-colors'}
                        >
                          <td
                            className="px-4 py-3.5 align-top"
                            style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}
                          >
                            <div className="font-semibold text-slate-900 leading-snug flex flex-wrap items-center gap-1.5">
                              <span>{rule.name}</span>
                              {rule.applicableGender && rule.applicableGender !== 'all' && (
                                <span
                                  className={`inline-flex rounded px-1.5 py-0.5 text-[10px] font-semibold ${
                                    GENDER_BADGES[rule.applicableGender]?.cls || ''
                                  }`}
                                >
                                  {GENDER_BADGES[rule.applicableGender]?.label}
                                </span>
                              )}
                            </div>
                            {rule.description && (
                              <p className="mt-1 text-xs text-slate-500 leading-relaxed line-clamp-2">
                                {rule.description}
                              </p>
                            )}
                          </td>

                          <td
                            className="px-3 py-3.5 align-top space-y-1"
                            style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}
                          >
                            <span
                              className={`inline-flex items-center rounded-md border px-2 py-0.5 text-[11px] font-semibold ${payer.cls}`}
                            >
                              {payer.label} ({rule.benefitRatePercent}%)
                            </span>
                            <div className="font-bold text-slate-900 text-xs pt-0.5">
                              {rule.maxDaysPerRequest != null
                                ? `Tối đa ${rule.maxDaysPerRequest} ngày / lần`
                                : 'Theo quỹ phép / giấy y tế'}
                            </div>
                            {rule.maxDaysPerYear != null && (
                              <div className="text-[11px] text-slate-500">
                                Trần năm: {rule.maxDaysPerYear} ngày/năm
                              </div>
                            )}
                            {rule.claimWindowDays != null && (
                              <div className="text-[11px] text-amber-700 font-medium">
                                Trong {rule.claimWindowDays} ngày từ sự kiện
                              </div>
                            )}
                          </td>

                          <td
                            className="px-3 py-3.5 align-top text-xs space-y-1"
                            style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}
                          >
                            <div>
                              {rule.requireAttachment ? (
                                <span className="font-semibold text-rose-700">
                                  📎 Bắt buộc chứng từ
                                </span>
                              ) : (
                                <span className="text-slate-500">Chứng từ tùy chọn</span>
                              )}
                            </div>
                            <div className="text-slate-600">
                              {rule.allowHalfDay ? '✓ Nghỉ nửa ngày (0.5)' : '✕ Nghỉ nguyên ngày'}
                            </div>
                            <div className="text-slate-500">
                              {rule.countingMode === 'calendar_days'
                                ? 'Tính ngày dương lịch'
                                : 'Trừ CN & Lễ Tết'}
                            </div>
                            <div className="text-slate-500">
                              Nộp lùi: tối đa {rule.allowRetroactiveDays} ngày
                            </div>
                          </td>

                          <td
                            className="px-3 py-3.5 align-top text-xs"
                            style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}
                          >
                            <div className="font-semibold text-teal-800">
                              Từ {formatDateVi(rule.effectiveFrom)}
                            </div>
                            {rule.legalReference && (
                              <div className="mt-1 text-slate-500 leading-snug">
                                {rule.legalReference}
                              </div>
                            )}
                          </td>

                          <td className="px-3 py-3.5 align-top">
                            <div className="flex flex-col gap-1.5">
                              <button
                                type="button"
                                disabled={busy}
                                onClick={() => openEditRuleModal(rule)}
                                className="w-full rounded-md bg-teal-50 px-2.5 py-1.5 text-xs font-semibold text-teal-800 border border-teal-200 hover:bg-teal-100 transition-colors"
                              >
                                Cập nhật
                              </button>
                              <button
                                type="button"
                                disabled={busy}
                                onClick={() => void handleToggleRuleStatus(rule)}
                                className="w-full rounded-md bg-slate-100 px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-200 transition-colors"
                              >
                                {rule.isActive ? 'Tạm ngưng' : 'Kích hoạt'}
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              {showHistory && data.historicalLeaveRules.length > 0 && (
                <div className="rounded-xl border border-amber-200 bg-amber-50/40 p-4 space-y-3">
                  <h3 className="text-sm font-bold text-amber-900">
                    Lịch sử phiên bản quy tắc cũ đã đóng hiệu lực
                  </h3>
                  <div className="overflow-x-auto">
                    <table className="w-full text-left text-xs">
                      <thead className="border-b border-amber-200 text-amber-800">
                        <tr>
                          <th className="py-2 pr-3">Chế độ</th>
                          <th className="py-2 pr-3">Định mức cũ</th>
                          <th className="py-2 pr-3">Giai đoạn hiệu lực</th>
                          <th className="py-2">Căn cứ pháp lý lúc áp dụng</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-amber-200/60 text-slate-700">
                        {data.historicalLeaveRules.map((h) => (
                          <tr key={h.ruleId}>
                            <td className="py-2 pr-3 font-medium">
                              {h.name}
                            </td>
                            <td className="py-2 pr-3">
                              {h.maxDaysPerRequest != null ? `${h.maxDaysPerRequest} ngày/lần` : '—'} ·{' '}
                              {h.benefitRatePercent}%
                            </td>
                            <td className="py-2 pr-3 font-mono">
                              {formatDateVi(h.effectiveFrom)} → {formatDateVi(h.effectiveTo)}
                            </td>
                            <td className="py-2">{h.legalReference || '—'}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* TAB 2: ANNUAL QUOTA & DEPARTMENT HAZARD TIERS */}
          {activeTab === 'annual_quota' && data && (
            <div className="space-y-6">
              <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                {annualConfigs.map((cfg) => (
                  <div
                    key={cfg.configId}
                    className="rounded-xl border border-slate-200 bg-white p-5 shadow-sm flex flex-col justify-between gap-3"
                  >
                    <div>
                      <h3 className="text-sm font-bold text-slate-900">{cfg.displayName}</h3>
                      {cfg.description && (
                        <p className="mt-1 text-xs text-slate-500">{cfg.description}</p>
                      )}
                    </div>
                    <div className="flex items-end justify-between border-t border-slate-100 pt-3">
                      <div>
                        <span className="text-2xl font-extrabold text-teal-700">
                          {cfg.numericValue}
                        </span>{' '}
                        <span className="text-xs font-medium text-slate-500">
                          {UNIT_LABELS[cfg.unit] || cfg.unit}
                        </span>
                        <div className="text-[11px] text-slate-400 mt-0.5">
                          Hiệu lực: {formatDateVi(cfg.effectiveFrom)}
                        </div>
                      </div>
                      <button
                        type="button"
                        onClick={() => openConfigModal(cfg)}
                        className="rounded-lg border border-teal-200 bg-teal-50 px-3 py-1.5 text-xs font-semibold text-teal-800 hover:bg-teal-100"
                      >
                        Điều chỉnh
                      </button>
                    </div>
                  </div>
                ))}
              </div>

              <div className="rounded-xl border border-slate-200 bg-white shadow-sm overflow-hidden">
                <div className="border-b border-slate-200 px-5 py-4">
                  <h3 className="text-base font-bold text-slate-900">
                    Phân nhóm điều kiện lao động theo Khoa / Phòng (Điều 113 BLLĐ & TT 11/2020)
                  </h3>
                  <p className="text-xs text-slate-500 mt-0.5">
                    Nhân sự thuộc Khoa/Phòng nào sẽ tự động hưởng mức phép năm chuẩn tương ứng (cộng thêm phép thâm niên tự động theo ngày vào làm).
                  </p>
                </div>
                <table className="w-full text-left text-sm">
                  <thead className="bg-slate-50 border-b border-slate-200 text-xs font-semibold uppercase text-slate-600">
                    <tr>
                      <th className="px-5 py-3">Mã Khoa/Phòng</th>
                      <th className="px-5 py-3">Tên Khoa / Phòng</th>
                      <th className="px-5 py-3">Trạng thái</th>
                      <th className="px-5 py-3">Mức điều kiện lao động (Quỹ phép năm mặc định)</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-200">
                    {data.departments
                      .slice((deptPage - 1) * PAGE_SIZE, deptPage * PAGE_SIZE)
                      .map((dept) => (
                        <tr key={dept.departmentId} className="hover:bg-slate-50/60">
                          <td className="px-5 py-3 font-mono font-semibold text-slate-700">
                            {dept.deptCode}
                          </td>
                          <td className="px-5 py-3 font-medium text-slate-900">{dept.name}</td>
                          <td className="px-5 py-3">
                            <span
                              className={`inline-flex rounded-full px-2.5 py-0.5 text-xs font-medium ${
                                dept.status === 'active'
                                  ? 'bg-emerald-50 text-emerald-700'
                                  : 'bg-slate-100 text-slate-500'
                              }`}
                            >
                              {dept.status === 'active' ? 'Đang hoạt động' : 'Ngừng hoạt động'}
                            </span>
                          </td>
                          <td className="px-5 py-3">
                            <select
                              disabled={busy}
                              value={dept.hazardLevel || 'normal_12'}
                              onChange={(e) =>
                                void handleDeptHazardChange(
                                  dept.departmentId,
                                  e.target.value as DepartmentHazardLevel
                                )
                              }
                              className="w-full max-w-md rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-800 focus:border-teal-600 focus:outline-none"
                            >
                              {(Object.keys(HAZARD_LABELS) as DepartmentHazardLevel[]).map((lv) => (
                                <option key={lv} value={lv}>
                                  {HAZARD_LABELS[lv]}
                                </option>
                              ))}
                            </select>
                          </td>
                        </tr>
                      ))}
                  </tbody>
                </table>
                {data.departments.length > PAGE_SIZE && (() => {
                  const totalPages = Math.ceil(data.departments.length / PAGE_SIZE);
                  const startIdx = (deptPage - 1) * PAGE_SIZE + 1;
                  const endIdx = Math.min(deptPage * PAGE_SIZE, data.departments.length);
                  return (
                    <div className="flex flex-wrap items-center justify-between gap-3 border-t border-slate-200 bg-slate-50/60 px-5 py-3 text-xs text-slate-600">
                      <span>
                        Hiển thị <strong>{startIdx}–{endIdx}</strong> / <strong>{data.departments.length}</strong> khoa phòng
                      </span>
                      <div className="flex items-center gap-1.5">
                        <button
                          type="button"
                          disabled={deptPage <= 1}
                          onClick={() => setDeptPage((p) => Math.max(1, p - 1))}
                          className="rounded-md border border-slate-300 bg-white px-2.5 py-1 font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-40"
                        >
                          Trước
                        </button>
                        <span className="px-2 font-semibold text-slate-800">
                          Trang {deptPage} / {totalPages}
                        </span>
                        <button
                          type="button"
                          disabled={deptPage >= totalPages}
                          onClick={() => setDeptPage((p) => Math.min(totalPages, p + 1))}
                          className="rounded-md border border-slate-300 bg-white px-2.5 py-1 font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-40"
                        >
                          Sau
                        </button>
                      </div>
                    </div>
                  );
                })()}
              </div>
              <div className="rounded-xl border border-slate-200 bg-white shadow-sm overflow-hidden">
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-5 py-4">
                  <div>
                    <h3 className="text-base font-bold text-slate-900">
                      Sổ Quỹ Phép Năm Cá Nhân (Phép tồn bảo lưu & Ghi đè độc hại từng nhân sự)
                    </h3>
                    <p className="text-xs text-slate-500 mt-0.5">
                      Cộng phép năm trước bảo lưu sang năm mới, điều chỉnh thủ công hoặc ghi đè mức độc hại riêng biệt so với Khoa/Phòng.
                    </p>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <select
                      value={ledgerYear}
                      onChange={(e) => setLedgerYear(Number(e.target.value))}
                      className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs font-semibold text-slate-800"
                    >
                      {[2025, 2026, 2027, 2028].map((yr) => (
                        <option key={yr} value={yr}>
                          Năm {yr}
                        </option>
                      ))}
                    </select>
                    <input
                      type="search"
                      value={ledgerSearch}
                      onChange={(e) => setLedgerSearch(e.target.value)}
                      placeholder="Tìm mã NV, tên, khoa..."
                      className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs w-52"
                    />
                  </div>
                </div>

                {loadingLedgers ? (
                  <div className="p-6 text-center text-xs text-slate-500">Đang tải sổ phép năm...</div>
                ) : (
                  <div>
                    <table className="w-full table-fixed text-left text-xs">
                      <thead className="bg-slate-50 border-b border-slate-200 font-semibold uppercase text-slate-600">
                        <tr>
                          <th className="w-[22%] px-3 py-3">Nhân sự</th>
                          <th className="w-[21%] px-3 py-3">Mức độc hại</th>
                          <th className="w-[10%] px-2 py-3 text-right">Bảo lưu</th>
                          <th className="w-[10%] px-2 py-3 text-right">Điều chỉnh</th>
                          <th className="w-[9%] px-2 py-3 text-right">Tổng</th>
                          <th className="w-[10%] px-2 py-3 text-right">Dùng / Chờ</th>
                          <th className="w-[8%] px-2 py-3 text-right">Còn</th>
                          <th className="w-[10%] px-3 py-3 text-center">Thao tác</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-200">
                        {ledgers
                          .slice((ledgerPage - 1) * PAGE_SIZE, ledgerPage * PAGE_SIZE)
                          .map((lg) => (
                            <tr key={lg.staffId} className="hover:bg-slate-50/60">
                              <td className="px-3 py-2.5" style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}>
                                <div className="font-semibold text-slate-900">
                                  {lg.staffCode} — {lg.fullName}
                                </div>
                                <div className="text-[11px] text-slate-500">{lg.departmentName || '—'}</div>
                              </td>
                              <td className="px-3 py-2.5" style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}>
                                <span className="font-medium text-slate-700">
                                  {lg.effectiveHazardLevel === 'special_16'
                                    ? 'Đặc biệt độc hại (16)'
                                    : lg.effectiveHazardLevel === 'hazardous_14'
                                    ? 'Nặng nhọc độc hại (14)'
                                    : 'Bình thường (12)'}
                                </span>
                                {lg.hazardLevelOverride && (
                                  <span className="ml-1 rounded bg-amber-50 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800 border border-amber-200">
                                    Ghi đè
                                  </span>
                                )}
                              </td>
                              <td className="px-2 py-2.5 text-right font-mono">{lg.carryOverDays}</td>
                              <td className="px-2 py-2.5 text-right font-mono">
                                {lg.manualAdjustmentDays > 0 ? `+${lg.manualAdjustmentDays}` : lg.manualAdjustmentDays}
                              </td>
                              <td className="px-2 py-2.5 text-right font-mono font-bold text-slate-900">
                                {lg.totalEntitlementDays}
                              </td>
                              <td className="px-2 py-2.5 text-right font-mono text-slate-600">
                                {lg.usedApprovedDays} / {lg.pendingDays}
                              </td>
                              <td className="px-2 py-2.5 text-right font-mono font-bold text-teal-800">
                                {Math.max(0, lg.remainingDays)}
                              </td>
                              <td className="px-3 py-2.5 text-center">
                                <button
                                  type="button"
                                  onClick={() => openLedgerModal(lg)}
                                  className="rounded-md border border-teal-200 bg-teal-50 px-2.5 py-1 text-xs font-semibold text-teal-800 hover:bg-teal-100"
                                >
                                  Sửa
                                </button>
                              </td>
                            </tr>
                          ))}
                      </tbody>
                    </table>
                    {ledgers.length > PAGE_SIZE && (() => {
                      const totalPages = Math.ceil(ledgers.length / PAGE_SIZE);
                      const startIdx = (ledgerPage - 1) * PAGE_SIZE + 1;
                      const endIdx = Math.min(ledgerPage * PAGE_SIZE, ledgers.length);
                      return (
                        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-slate-200 bg-slate-50/60 px-5 py-3 text-xs text-slate-600">
                          <span>
                            Hiển thị <strong>{startIdx}–{endIdx}</strong> / <strong>{ledgers.length}</strong> nhân sự
                          </span>
                          <div className="flex items-center gap-1.5">
                            <button
                              type="button"
                              disabled={ledgerPage <= 1}
                              onClick={() => setLedgerPage((p) => Math.max(1, p - 1))}
                              className="rounded-md border border-slate-300 bg-white px-2.5 py-1 font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-40"
                            >
                              Trước
                            </button>
                            <span className="px-2 font-semibold text-slate-800">
                              Trang {ledgerPage} / {totalPages}
                            </span>
                            <button
                              type="button"
                              disabled={ledgerPage >= totalPages}
                              onClick={() => setLedgerPage((p) => Math.min(totalPages, p + 1))}
                              className="rounded-md border border-slate-300 bg-white px-2.5 py-1 font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-40"
                            >
                              Sau
                            </button>
                          </div>
                        </div>
                      );
                    })()}
                  </div>
                )}
              </div>
            </div>
          )}
          {activeTab === 'overtime_bhxh' && data && (
            <div className="space-y-6">
              {[
                {
                  cat: 'overtime',
                  title: 'Trần Giờ Làm Thêm & Hệ Số Lương OT (Điều 98, 107, 108 BLLĐ 2019)',
                  subtitle:
                    'Hệ thống tự động tách phần phụ trội làm thêm giờ (50% / 100% / 200%) để miễn thuế TNCN khi tính bảng lương tháng.',
                },
                {
                  cat: 'working_hours',
                  title: 'Thời Giờ Làm Việc Chuẩn & Nghỉ Ngơi Trong Tuần / Tháng (Điều 105, 110, 111)',
                  subtitle: 'Chuẩn tham chiếu đối chiếu chấm công và lịch trực tuần.',
                },
                {
                  cat: 'social_insurance',
                  title: 'Ngưỡng Bảo Hiểm Xã Hội & Bảo Vệ Thai Sản (Luật BHXH 2024 & Điều 137 BLLĐ)',
                  subtitle:
                    'Xét miễn đóng BHXH khi nghỉ không lương / nghỉ ốm dài ngày trong tháng và bảo vệ lao động nữ mang thai.',
                },
              ].map((section) => {
                const items = workAndOtConfigs.filter((x) => x.category === section.cat);
                return (
                  <div
                    key={section.cat}
                    className="rounded-xl border border-slate-200 bg-white p-5 shadow-sm space-y-4"
                  >
                    <div>
                      <h3 className="text-base font-bold text-slate-900">{section.title}</h3>
                      <p className="text-xs text-slate-500 mt-0.5">{section.subtitle}</p>
                    </div>
                    <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
                      {items.map((cfg) => (
                        <div
                          key={cfg.configId}
                          className="rounded-lg border border-slate-200 bg-slate-50/50 p-4 flex flex-col justify-between gap-3"
                        >
                          <div>
                            <div className="text-sm font-semibold text-slate-900">
                              {cfg.displayName}
                            </div>
                            {cfg.description && (
                              <p className="mt-1 text-xs text-slate-500">{cfg.description}</p>
                            )}
                            {cfg.legalReference && (
                              <div className="mt-1.5 text-[11px] font-medium text-teal-700">
                                ⚖ {cfg.legalReference}
                              </div>
                            )}
                          </div>
                          <div className="flex items-center justify-between border-t border-slate-200/80 pt-3">
                            <div>
                              <span className="text-xl font-extrabold text-slate-900">
                                {cfg.numericValue}
                              </span>{' '}
                              <span className="text-xs text-slate-500">
                                {UNIT_LABELS[cfg.unit] || cfg.unit}
                              </span>
                              <div className="text-[11px] text-slate-400">
                                Từ {formatDateVi(cfg.effectiveFrom)}
                              </div>
                            </div>
                            <button
                              type="button"
                              onClick={() => openConfigModal(cfg)}
                              className="rounded-md border border-teal-200 bg-white px-2.5 py-1.5 text-xs font-semibold text-teal-800 hover:bg-teal-50"
                            >
                              Cập nhật luật
                            </button>
                          </div>
                        </div>
                      ))}
                    </div>
                  </div>
                );
              })}
              {data.historicalConfigs.length > 0 && (
                <div className="space-y-3">
                  <button
                    type="button"
                    onClick={() => setShowConfigHistory((v) => !v)}
                    className="text-xs font-semibold text-teal-700 hover:underline"
                  >
                    {showConfigHistory
                      ? 'Ẩn lịch sử phiên bản tham số cũ'
                      : `Xem lịch sử phiên bản tham số luật đã đóng (${data.historicalConfigs.length})`}
                  </button>

                  {showConfigHistory && (
                    <div className="rounded-xl border border-amber-200 bg-amber-50/40 p-4 overflow-x-auto">
                      <table className="w-full text-left text-xs">
                        <thead className="border-b border-amber-200 text-amber-900">
                          <tr>
                            <th className="py-2 pr-3">Tham số</th>
                            <th className="py-2 pr-3">Giá trị cũ</th>
                            <th className="py-2 pr-3">Giai đoạn hiệu lực</th>
                            <th className="py-2">Căn cứ pháp lý</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-amber-200/60 text-slate-700">
                          {data.historicalConfigs.map((hc) => (
                            <tr key={hc.configId}>
                              <td className="py-2 pr-3 font-medium">
                                {hc.displayName}
                              </td>
                              <td className="py-2 pr-3 font-mono font-bold">
                                {hc.numericValue} {UNIT_LABELS[hc.unit] || hc.unit}
                              </td>
                              <td className="py-2 pr-3 font-mono">
                                {formatDateVi(hc.effectiveFrom)} → {formatDateVi(hc.effectiveTo)}
                              </td>
                              <td className="py-2">{hc.legalReference || '—'}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              )}
            </div>
          )}

          {/* TAB 4: PUBLIC HOLIDAYS CALENDAR */}
          {activeTab === 'holidays' && data && (
            <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
              <div className="lg:col-span-2 rounded-xl border border-slate-200 bg-white shadow-sm overflow-hidden">
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-5 py-4">
                  <div className="flex items-center gap-3">
                    <h3 className="text-base font-bold text-slate-900">
                      Danh sách ngày nghỉ Lễ, Tết năm
                    </h3>
                    <select
                      value={selectedYear}
                      onChange={(e) => {
                        const yr = Number(e.target.value);
                        setSelectedYear(yr);
                        setHolDate(`${yr}-01-01`);
                      }}
                      className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm font-semibold text-slate-800"
                    >
                      {[2025, 2026, 2027, 2028, 2029].map((yr) => (
                        <option key={yr} value={yr}>
                          Năm {yr}
                        </option>
                      ))}
                    </select>
                  </div>

                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => void handleSeedStandardHolidays()}
                    className="rounded-lg bg-teal-50 px-3 py-1.5 text-xs font-semibold text-teal-800 border border-teal-200 hover:bg-teal-100"
                  >
                    ⚡ Khởi tạo nhanh Lễ Tết chuẩn {selectedYear}
                  </button>
                </div>

                {data.holidays.length === 0 ? (
                  <div className="p-8 text-center text-sm text-slate-500">
                    Chưa khai báo lịch nghỉ Lễ, Tết cho năm {selectedYear}. Bấm{' '}
                    <strong>Khởi tạo nhanh Lễ Tết chuẩn</strong> để tạo tự động.
                  </div>
                ) : (
                  <table className="w-full text-left text-sm">
                    <thead className="bg-slate-50 border-b border-slate-200 text-xs font-semibold uppercase text-slate-600">
                      <tr>
                        <th className="px-5 py-3">Ngày</th>
                        <th className="px-5 py-3">Tên dịp nghỉ Lễ / Tết</th>
                        <th className="px-5 py-3">Phân loại</th>
                        <th className="px-5 py-3 text-right">Xóa</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-200">
                      {data.holidays.map((h) => (
                        <tr key={h.holidayId} className="hover:bg-slate-50/60">
                          <td className="px-5 py-3 font-mono font-semibold text-teal-800">
                            {formatDateVi(h.holidayDate)}
                          </td>
                          <td className="px-5 py-3">
                            <div className="font-medium text-slate-900">{h.name}</div>
                            {h.note && <div className="text-xs text-slate-500">{h.note}</div>}
                          </td>
                          <td className="px-5 py-3">
                            {h.isCompensatoryDay ? (
                              <span className="inline-flex rounded-full bg-amber-50 px-2.5 py-0.5 text-xs font-medium text-amber-800 border border-amber-200">
                                Nghỉ bù ngày lễ
                              </span>
                            ) : (
                              <span className="inline-flex rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700 border border-emerald-200">
                                Lễ chính thức (OT 300%)
                              </span>
                            )}
                          </td>
                          <td className="px-5 py-3 text-right">
                            <button
                              type="button"
                              disabled={busy}
                              onClick={() => void handleDeleteHoliday(h.holidayId, h.name)}
                              className="text-xs font-medium text-rose-600 hover:underline"
                            >
                              Xóa
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>

              <form
                onSubmit={handleAddHoliday}
                className="rounded-xl border border-slate-200 bg-white p-5 shadow-sm space-y-4 h-fit"
              >
                <h3 className="text-base font-bold text-slate-900">
                  Thêm / Điều chỉnh ngày nghỉ Lễ, Tết
                </h3>
                <p className="text-xs text-slate-500">
                  Ngày được thêm vào đây sẽ <strong>không bị trừ vào quỹ phép năm</strong> khi nhân viên xin nghỉ và tự động tính hệ số <strong>300%</strong> nếu phát sinh làm thêm giờ.
                </p>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Ngày nghỉ *
                  </label>
                  <input
                    type="date"
                    required
                    value={holDate}
                    onChange={(e) => setHolDate(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Tên ngày Lễ / Tết *
                  </label>
                  <input
                    type="text"
                    required
                    placeholder="VD: Nghỉ Tết Âm lịch / Nghỉ hoán đổi..."
                    value={holName}
                    onChange={(e) => setHolName(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                </div>

                <label className="flex items-center gap-2 text-xs text-slate-700">
                  <input
                    type="checkbox"
                    checked={holComp}
                    onChange={(e) => setHolComp(e.target.checked)}
                    className="rounded border-slate-300 text-teal-700"
                  />
                  Là ngày nghỉ bù (do ngày lễ chính trùng ngày nghỉ hằng tuần)
                </label>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Ghi chú / Thông báo của Chính phủ
                  </label>
                  <input
                    type="text"
                    placeholder="VD: Theo Thông báo Bộ Nội vụ..."
                    value={holNote}
                    onChange={(e) => setHolNote(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                </div>

                <button
                  type="submit"
                  disabled={busy}
                  className="w-full rounded-lg bg-teal-700 py-2.5 text-sm font-semibold text-white hover:bg-teal-800 disabled:opacity-50"
                >
                  Lưu ngày nghỉ Lễ / Tết
                </button>
              </form>
            </div>
          )}
        </>
      )}

      {/* MODAL: UPDATE / CREATE LEAVE RULE VERSION */}
      {ruleModalOpen && editingRule && (
        <Modal
          title={
            isNewSubRule
              ? 'Thêm chế độ / sự kiện nghỉ phép mới'
              : `Cập nhật quy định: ${editingRule.name}`
          }
          onClose={() => setRuleModalOpen(false)}
          maxWidth="720px"
          busy={busy}
        >
          <form onSubmit={handleSaveRule} style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            <div className="rounded-lg border border-teal-200 bg-teal-50/60 p-3 text-xs text-teal-900">
              💡 <strong>Cơ chế bảo toàn lịch sử:</strong> Nếu bạn chọn <em>Ngày bắt đầu hiệu lực</em> mới (VD: khi luật mới có hiệu lực), phiên bản cũ sẽ tự động đóng lại ở ngày liền trước và toàn bộ đơn nghỉ / bảng lương cũ vẫn giữ nguyên định mức cũ.
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Nhóm loại nghỉ gốc *
                </label>
                <select
                  value={editingRule.leaveTypeCode}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, leaveTypeCode: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                >
                  <option value="annual">Nghỉ phép năm (annual)</option>
                  <option value="personal_paid">Nghỉ chế độ có lương — Hiếu/Hỉ/Nghỉ bù</option>
                  <option value="maternity">Nghỉ thai sản Nam & Nữ (maternity)</option>
                  <option value="sick">Nghỉ ốm đau & Chăm con ốm (sick)</option>
                  <option value="unpaid">Nghỉ không hưởng lương (unpaid)</option>
                </select>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Mã định danh quy tắc (SubCode) *
                </label>
                <input
                  type="text"
                  required
                  disabled={!isNewSubRule}
                  placeholder="VD: paternity_csection"
                  value={editingRule.subCode}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      subCode: e.target.value.toLowerCase().replace(/[^a-z0-9_]/g, '_'),
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 font-mono disabled:bg-slate-100"
                />
              </div>

              <div className="sm:col-span-2">
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Tên chế độ hiển thị cho nhân viên *
                </label>
                <input
                  type="text"
                  required
                  value={editingRule.name}
                  onChange={(e) => setEditingRule({ ...editingRule, name: e.target.value })}
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Nguồn chi trả *
                </label>
                <select
                  value={editingRule.payerType}
                  onChange={(e) => {
                    const p = e.target.value as LeavePayerType;
                    setEditingRule({
                      ...editingRule,
                      payerType: p,
                      benefitRatePercent:
                        p === 'unpaid' ? 0 : p === 'social_insurance' && editingRule.leaveTypeCode === 'sick' ? 75 : 100,
                    });
                  }}
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                >
                  <option value="employer">Đơn vị (Phòng khám) trả lương</option>
                  <option value="social_insurance">Quỹ Bảo hiểm xã hội chi trả</option>
                  <option value="unpaid">Không hưởng lương</option>
                </select>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Tỷ lệ hưởng (%) *
                </label>
                <input
                  type="number"
                  min={0}
                  max={300}
                  step="0.5"
                  value={editingRule.benefitRatePercent}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, benefitRatePercent: Number(e.target.value) })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Số ngày tối đa / lần xin nghỉ (Để trống = theo quỹ phép)
                </label>
                <input
                  type="number"
                  min={0.5}
                  step="0.5"
                  placeholder="VD: 7"
                  value={editingRule.maxDaysPerRequest ?? ''}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      maxDaysPerRequest: e.target.value === '' ? null : Number(e.target.value),
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 font-semibold text-teal-800"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Trần tối đa / năm (Để trống = không giới hạn cứng)
                </label>
                <input
                  type="number"
                  min={0.5}
                  step="0.5"
                  placeholder="VD: 20"
                  value={editingRule.maxDaysPerYear ?? ''}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      maxDaysPerYear: e.target.value === '' ? null : Number(e.target.value),
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Giới tính được phép áp dụng *
                </label>
                <select
                  value={editingRule.applicableGender || 'all'}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      applicableGender: e.target.value as ApplicableGender,
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                >
                  <option value="all">Tất cả giới tính (Nam & Nữ)</option>
                  <option value="male">Chỉ áp dụng cho Nam (VD: Vợ sinh con)</option>
                  <option value="female">Chỉ áp dụng cho Nữ (VD: Khám thai, Sinh con 6 tháng)</option>
                </select>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Cách tính ngày nghỉ *
                </label>
                <select
                  value={editingRule.countingMode}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      countingMode: e.target.value as LeaveCountingMode,
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                >
                  <option value="working_days">Ngày làm việc (Trừ Chủ nhật & Lễ Tết)</option>
                  <option value="calendar_days">Ngày dương lịch (Tính cả Lễ Tết & Chủ nhật)</option>
                </select>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Cho phép nộp bổ sung lùi tối đa (ngày)
                </label>
                <input
                  type="number"
                  min={0}
                  max={90}
                  value={editingRule.allowRetroactiveDays}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      allowRetroactiveDays: Number(e.target.value),
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Thời hạn hưởng từ ngày sự kiện (VD: 60 ngày kể từ ngày vợ sinh)
                </label>
                <input
                  type="number"
                  min={1}
                  placeholder="Để trống nếu không ràng buộc"
                  value={editingRule.claimWindowDays ?? ''}
                  onChange={(e) =>
                    setEditingRule({
                      ...editingRule,
                      claimWindowDays: e.target.value === '' ? null : Number(e.target.value),
                    })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Nhãn trường Ngày sự kiện (nếu có)
                </label>
                <input
                  type="text"
                  placeholder="VD: Ngày sinh của con"
                  value={editingRule.eventDateLabel ?? ''}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, eventDateLabel: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Áp dụng từ ngày (EffectiveFrom) *
                </label>
                <input
                  type="date"
                  required
                  value={editingRule.effectiveFrom}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, effectiveFrom: e.target.value })
                  }
                  className="w-full rounded-lg border border-teal-500 bg-teal-50/30 px-3 py-2 font-semibold"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Căn cứ văn bản pháp luật
                </label>
                <input
                  type="text"
                  placeholder="VD: Khoản 2 Điều 53 Luật BHXH 2024..."
                  value={editingRule.legalReference ?? ''}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, legalReference: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2"
                />
              </div>
            </div>

            <div className="flex flex-wrap gap-6 pt-1">
              <label className="flex items-center gap-2 text-xs font-medium text-slate-700">
                <input
                  type="checkbox"
                  checked={editingRule.allowHalfDay}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, allowHalfDay: e.target.checked })
                  }
                />
                Cho phép đăng ký nghỉ nửa ngày (0.5 ngày — Sáng / Chiều)
              </label>

              <label className="flex items-center gap-2 text-xs font-medium text-slate-700">
                <input
                  type="checkbox"
                  checked={editingRule.requireAttachment}
                  onChange={(e) =>
                    setEditingRule({ ...editingRule, requireAttachment: e.target.checked })
                  }
                />
                Bắt buộc đính kèm tệp chứng từ minh chứng
              </label>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1">
                Mô tả hướng dẫn hiển thị cho nhân viên
              </label>
              <textarea
                rows={2}
                value={editingRule.description ?? ''}
                onChange={(e) =>
                  setEditingRule({ ...editingRule, description: e.target.value })
                }
                className="w-full rounded-lg border border-slate-300 px-3 py-2"
              />
            </div>

            <div className="flex justify-end gap-3 border-t border-slate-200 pt-4">
              <button
                type="button"
                onClick={() => setRuleModalOpen(false)}
                className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
              >
                Hủy
              </button>
              <button
                type="submit"
                disabled={busy}
                className="rounded-lg bg-teal-700 px-5 py-2 text-sm font-semibold text-white hover:bg-teal-800 disabled:opacity-50"
              >
                {busy ? 'Đang lưu...' : 'Lưu phiên bản quy định'}
              </button>
            </div>
          </form>
        </Modal>
      )}

      {/* MODAL: UPDATE NUMERIC LABOR CONFIG VERSION */}
      {cfgModalOpen && editingCfg && (
        <Modal
          title={`Cập nhật tham số: ${editingCfg.displayName}`}
          onClose={() => setCfgModalOpen(false)}
          maxWidth="540px"
          busy={busy}
        >
          <form onSubmit={handleSaveConfig} style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            {editingCfg.description && (
              <p className="text-xs text-slate-600">{editingCfg.description}</p>
            )}

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Giá trị mới ({UNIT_LABELS[editingCfg.unit] || editingCfg.unit}) *
                </label>
                <input
                  type="number"
                  required
                  min={0}
                  step="0.5"
                  value={editingCfg.numericValue}
                  onChange={(e) =>
                    setEditingCfg({ ...editingCfg, numericValue: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 text-base font-bold text-teal-800"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Áp dụng từ ngày (EffectiveFrom) *
                </label>
                <input
                  type="date"
                  required
                  value={editingCfg.effectiveFrom}
                  onChange={(e) =>
                    setEditingCfg({ ...editingCfg, effectiveFrom: e.target.value })
                  }
                  className="w-full rounded-lg border border-teal-500 bg-teal-50/30 px-3 py-2 font-semibold"
                />
              </div>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1">
                Căn cứ pháp lý / Ghi chú sửa đổi
              </label>
              <input
                type="text"
                value={editingCfg.legalReference}
                onChange={(e) =>
                  setEditingCfg({ ...editingCfg, legalReference: e.target.value })
                }
                placeholder="VD: Luật sửa đổi bổ sung..."
                className="w-full rounded-lg border border-slate-300 px-3 py-2"
              />
            </div>

            <div className="flex justify-end gap-3 border-t border-slate-200 pt-4">
              <button
                type="button"
                onClick={() => setCfgModalOpen(false)}
                className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700"
              >
                Hủy
              </button>
              <button
                type="submit"
                disabled={busy}
                className="rounded-lg bg-teal-700 px-5 py-2 text-sm font-semibold text-white hover:bg-teal-800 disabled:opacity-50"
              >
                Lưu phiên bản tham số
              </button>
            </div>
          </form>
        </Modal>
      )}
      {/* MODAL: EDIT STAFF ANNUAL LEAVE LEDGER */}
      {ledgerModalOpen && editingLedger && (
        <Modal
          title={`Điều chỉnh Sổ phép năm ${editingLedger.year}: ${editingLedger.staffCode} — ${editingLedger.fullName}`}
          onClose={() => setLedgerModalOpen(false)}
          maxWidth="540px"
          busy={busy}
        >
          <form onSubmit={handleSaveLedger} style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1">
                Ghi đè mức điều kiện lao động cá nhân
              </label>
              <select
                value={editingLedger.hazardLevelOverride}
                onChange={(e) =>
                  setEditingLedger({ ...editingLedger, hazardLevelOverride: e.target.value })
                }
                className="w-full rounded-lg border border-slate-300 px-3 py-2"
              >
                <option value="">
                  Kế thừa theo Khoa/Phòng ({HAZARD_LABELS[editingLedger.departmentHazardLevel]})
                </option>
                {(Object.keys(HAZARD_LABELS) as DepartmentHazardLevel[]).map((lv) => (
                  <option key={lv} value={lv}>
                    {HAZARD_LABELS[lv]}
                  </option>
                ))}
              </select>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Phép tồn năm cũ bảo lưu sang (ngày)
                </label>
                <input
                  type="number"
                  min={0}
                  max={60}
                  step="0.5"
                  value={editingLedger.carryOverDays}
                  onChange={(e) =>
                    setEditingLedger({ ...editingLedger, carryOverDays: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 font-mono font-bold"
                />
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Điều chỉnh cộng / trừ thủ công (ngày)
                </label>
                <input
                  type="number"
                  min={-30}
                  max={60}
                  step="0.5"
                  value={editingLedger.manualAdjustmentDays}
                  onChange={(e) =>
                    setEditingLedger({ ...editingLedger, manualAdjustmentDays: e.target.value })
                  }
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 font-mono font-bold"
                />
              </div>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1">
                Lý do / Ghi chú điều chỉnh
              </label>
              <input
                type="text"
                placeholder="VD: Chuyển phép tồn 2025 theo phê duyệt Ban Giám đốc..."
                value={editingLedger.note}
                onChange={(e) => setEditingLedger({ ...editingLedger, note: e.target.value })}
                className="w-full rounded-lg border border-slate-300 px-3 py-2"
              />
            </div>

            <div className="flex justify-end gap-3 border-t border-slate-200 pt-4">
              <button
                type="button"
                onClick={() => setLedgerModalOpen(false)}
                className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700"
              >
                Hủy
              </button>
              <button
                type="submit"
                disabled={busy}
                className="rounded-lg bg-teal-700 px-5 py-2 text-sm font-semibold text-white hover:bg-teal-800 disabled:opacity-50"
              >
                Lưu sổ phép cá nhân
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
}
