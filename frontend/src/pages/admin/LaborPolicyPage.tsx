import { useCallback, useEffect, useMemo, useState } from 'react';
import Alert from '../../components/ui/Alert';
import Icon from '../../components/ui/Icon';
import Modal from '../../components/ui/Modal';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import {
  CONTRACT_LEAVE_SCOPE_OPTIONS,
  contractScopeLabelVi,
  type ApplicableGender,
  type ContractLeaveScope,
  type DepartmentHazardLevel,
  type LaborPolicyConfigDto,
  type LaborPolicyDashboardDto,
  type LeaveCountingMode,
  type LeavePayerType,
  type LeavePolicyRuleDto,
  type SaveLeavePolicyRuleRequest,
  type StaffLeaveLedgerRowDto,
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

const CONTRACT_SCOPE_BADGE_CLS: Record<ContractLeaveScope, string> = {
  official_longterm: 'bg-teal-50 text-teal-800 border border-teal-200',
  probation: 'bg-amber-50 text-amber-800 border border-amber-200',
  part_time: 'bg-indigo-50 text-indigo-800 border border-indigo-200',
  intern: 'bg-slate-100 text-slate-700 border border-slate-200',
};

function parseContractScopes(raw?: string | null): ContractLeaveScope[] {
  const all = CONTRACT_LEAVE_SCOPE_OPTIONS.map((o) => o.code);
  if (!raw || raw.trim().toLowerCase() === 'all') return all;
  const tokens = raw
    .split(',')
    .map((t) => t.trim().toLowerCase())
    .filter((t): t is ContractLeaveScope => all.includes(t as ContractLeaveScope));
  return tokens.length > 0 ? tokens : all;
}

function serializeContractScopes(scopes: ContractLeaveScope[]): string {
  const all = CONTRACT_LEAVE_SCOPE_OPTIONS.map((o) => o.code);
  const uniq = all.filter((c) => scopes.includes(c));
  if (uniq.length === 0 || uniq.length === all.length) return 'all';
  return uniq.join(',');
}

const UNIT_LABELS: Record<string, string> = {
  days: 'ngày',
  hours: 'giờ',
  percent: '%',
  years: 'năm',
  months: 'tháng',
  boolean: 'chế độ (1=Chặn cứng, 0=Giải trình)',
};

interface ConfigConstraint {
  min: number;
  max: number;
  step: number;
  integerOnly?: boolean;
  zeroImpact?: string;
}

const CONFIG_CONSTRAINTS: Record<string, ConfigConstraint> = {
  annual_base_normal: { min: 0.5, max: 60, step: 0.5 },
  annual_base_hazardous: { min: 0.5, max: 60, step: 0.5 },
  annual_base_special: { min: 0.5, max: 60, step: 0.5 },
  seniority_years_step: { min: 1, max: 50, step: 1, integerOnly: true },
  seniority_bonus_days_per_step: {
    min: 0,
    max: 30,
    step: 0.5,
    zeroImpact:
      'Đặt số ngày phép cộng thêm mỗi chu kỳ thâm niên = 0 sẽ tắt hoàn toàn việc cộng phép thâm niên cho toàn bộ nhân sự khi hệ thống tính quỹ phép năm.',
  },
  standard_hours_per_day: { min: 0.5, max: 24, step: 0.5 },
  max_hours_per_week: { min: 0.5, max: 168, step: 0.5 },
  min_rest_hours_between_shifts: {
    min: 0,
    max: 48,
    step: 0.5,
    zeroImpact:
      'Đặt thời gian nghỉ chuyển ca tối thiểu = 0 sẽ tắt ngưỡng tham chiếu nghỉ ngơi giữa 2 ca liên tiếp trong kiểm soát lịch trực.',
  },
  min_weekly_off_days_per_month: {
    min: 0,
    max: 15,
    step: 1,
    integerOnly: true,
    zeroImpact:
      'Đặt số ngày nghỉ hằng tuần tối thiểu/tháng = 0 sẽ tắt ngưỡng đối chiếu số ngày nghỉ tối thiểu trong tháng.',
  },
  ot_cap_daily_hours: {
    min: 0,
    max: 24,
    step: 0.5,
    zeroImpact:
      'Đặt trần giờ làm thêm ngày thường = 0 sẽ khiến mọi giờ làm thêm phát sinh trong ngày thường đều bị đánh dấu vượt trần.',
  },
  ot_cap_monthly_hours: {
    min: 0,
    max: 744,
    step: 0.5,
    zeroImpact:
      'Đặt trần giờ làm thêm tháng = 0 sẽ khiến mọi phát sinh làm thêm giờ trong tháng bị chặn cứng hoặc yêu cầu giải trình tại màn hình Chấm công và Sổ quỹ OT.',
  },
  ot_cap_yearly_hours: {
    min: 0,
    max: 8760,
    step: 0.5,
    zeroImpact:
      'Đặt trần giờ làm thêm chuẩn/năm = 0 sẽ khiến toàn bộ giờ OT phát sinh trong năm bị đánh dấu vượt trần quy định.',
  },
  ot_cap_yearly_special_hours: {
    min: 0,
    max: 8760,
    step: 0.5,
    zeroImpact:
      'Đặt trần giờ làm thêm đặc thù/năm = 0 sẽ vô hiệu hóa hạn mức tăng ca đặc thù chuyên môn cao của đơn vị.',
  },
  ot_rate_weekday_percent: { min: 100, max: 500, step: 5 },
  ot_rate_weekend_percent: { min: 100, max: 500, step: 5 },
  ot_rate_holiday_percent: { min: 100, max: 500, step: 5 },
  ot_strict_monthly_block: {
    min: 0,
    max: 1,
    step: 1,
    integerOnly: true,
    zeroImpact:
      'Chuyển sang 0 (Giải trình) sẽ bỏ chế độ chặn cứng khi vượt trần OT tháng — cho phép lưu giờ làm thêm vượt trần tại màn hình Chấm công nếu có lý do giải trình.',
  },
  bhxh_unpaid_days_threshold: { min: 1, max: 31, step: 0.5 },
  pregnancy_no_ot_from_month: { min: 1, max: 9, step: 1, integerOnly: true },
};

function isHalfStep(v: number): boolean {
  return Math.abs(Math.round(v * 2) - v * 2) < 1e-6;
}

function isEffectiveYearValid(dateStr: string): boolean {
  const yr = Number(dateStr.slice(0, 4));
  return Number.isInteger(yr) && yr >= 2020 && yr <= 2050;
}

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
  const [contractScopeFilter, setContractScopeFilter] = useState<'all' | ContractLeaveScope>('all');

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
    originalCarryOverDays: number;
    manualAdjustmentDays: string;
    note: string;
  } | null>(null);

  const [data, setData] = useState<LaborPolicyDashboardDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [modalError, setModalError] = useState('');
  const [notice, setNotice] = useState('');

  // Confirmation dialog when entering 0 on a field affecting downstream logic
  const [zeroConfirm, setZeroConfirm] = useState<{
    title: string;
    message: string;
    onConfirm: () => Promise<void>;
  } | null>(null);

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
    notifyEmployees: boolean;
  } | null>(null);

  // Holiday quick add state
  const [holDate, setHolDate] = useState(`${selectedYear}-01-01`);
  const [holName, setHolName] = useState('');
  const [holComp, setHolComp] = useState(false);
  const [holNote, setHolNote] = useState('');
  const [holNotify, setHolNotify] = useState(true);

  // Department hazard change notification toggle
  const [notifyDeptHazard, setNotifyDeptHazard] = useState(true);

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
    setModalError('');
    setEditingLedger({
      staffId: row.staffId,
      staffCode: row.staffCode,
      fullName: row.fullName,
      departmentHazardLevel: row.departmentHazardLevel,
      year: row.year,
      hazardLevelOverride: row.hazardLevelOverride || '',
      carryOverDays: String(row.carryOverDays),
      originalCarryOverDays: row.carryOverDays,
      manualAdjustmentDays: String(row.manualAdjustmentDays),
      note: row.note || '',
    });
    setLedgerModalOpen(true);
  }

  async function executeSaveLedger() {
    if (!editingLedger) return;
    const carry = Number(editingLedger.carryOverDays);
    const adj = Number(editingLedger.manualAdjustmentDays);
    try {
      setBusy(true);
      setError('');
      setModalError('');
      await laborPolicyApi.saveStaffLedger(editingLedger.staffId, {
        year: editingLedger.year,
        hazardLevelOverride: (editingLedger.hazardLevelOverride || null) as DepartmentHazardLevel | null,
        carryOverDays: carry,
        manualAdjustmentDays: adj,
        note: editingLedger.note.trim() || null,
      });
      setLedgerModalOpen(false);
      setNotice(`Đã cập nhật sổ phép năm ${editingLedger.year} cho ${editingLedger.staffCode} - ${editingLedger.fullName}.`);
      await loadLedgers(ledgerYear, ledgerSearch);
    } catch (err: unknown) {
      setModalError(err instanceof Error ? err.message : 'Không thể lưu sổ phép cá nhân.');
    } finally {
      setBusy(false);
    }
  }

  async function handleSaveLedger(e: React.FormEvent) {
    e.preventDefault();
    if (!editingLedger) return;
    setModalError('');
    const carry = Number(editingLedger.carryOverDays);
    const adj = Number(editingLedger.manualAdjustmentDays);

    if (Number.isNaN(carry) || carry < 0 || carry > 60 || !isHalfStep(carry)) {
      setModalError('Số ngày phép tồn bảo lưu phải từ 0 đến 60 ngày (bội số 0.5).');
      return;
    }
    if (Number.isNaN(adj) || adj < -30 || adj > 60 || !isHalfStep(adj)) {
      setModalError('Số ngày điều chỉnh thủ công phải từ -30 đến +60 ngày (bội số 0.5).');
      return;
    }
    if (editingLedger.note.trim().length > 300) {
      setModalError('Lý do / Ghi chú điều chỉnh không được vượt quá 300 ký tự.');
      return;
    }

    if (carry === 0 && editingLedger.originalCarryOverDays > 0) {
      setZeroConfirm({
        title: 'Xác nhận đặt Phép tồn bảo lưu về 0',
        message: `Nhân sự ${editingLedger.staffCode} — ${editingLedger.fullName} hiện đang có ${editingLedger.originalCarryOverDays} ngày phép tồn bảo lưu. Đặt về 0 sẽ trừ thẳng phần phép bảo lưu này khỏi quỹ phép năm ${editingLedger.year} còn lại của nhân sự. Bạn có chắc muốn thực hiện không?`,
        onConfirm: executeSaveLedger,
      });
      return;
    }

    await executeSaveLedger();
  }

  const filteredLeaveRules = useMemo(() => {
    if (!data) return [];
    return data.activeLeaveRules.filter((r) => {
      if (leaveFilter !== 'all' && r.leaveTypeCode !== leaveFilter) return false;
      if (contractScopeFilter !== 'all') {
        const scopes = parseContractScopes(r.applicableContractScopes);
        if (!scopes.includes(contractScopeFilter)) return false;
      }
      return true;
    });
  }, [data, leaveFilter, contractScopeFilter]);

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
    setModalError('');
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
      applicableContractScopes: rule.applicableContractScopes || 'all',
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
      notifyEmployees: true,
    });
    setRuleModalOpen(true);
  }

  function openCreateRuleModal() {
    setModalError('');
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
      applicableContractScopes: 'official_longterm',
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
      notifyEmployees: true,
    });
    setRuleModalOpen(true);
  }

  async function executeSaveRule() {
    if (!editingRule) return;
    try {
      setBusy(true);
      setError('');
      setModalError('');
      const saved = await laborPolicyApi.saveLeaveRuleVersion({
        ...editingRule,
        isCreate: isNewSubRule,
      });
      setRuleModalOpen(false);
      setNotice(
        `Đã lưu phiên bản quy tắc "${saved.name}" (áp dụng từ ${formatDateVi(saved.effectiveFrom)}).${
          editingRule.notifyEmployees ? ' Đã gửi thông báo đến nhân sự bị ảnh hưởng.' : ''
        }`
      );
      await loadDashboard(selectedYear);
    } catch (err: unknown) {
      setModalError(err instanceof Error ? err.message : 'Không thể lưu quy tắc nghỉ phép.');
    } finally {
      setBusy(false);
    }
  }

  async function handleSaveRule(e: React.FormEvent) {
    e.preventDefault();
    if (!editingRule) return;
    setModalError('');

    const subCode = editingRule.subCode.trim().toLowerCase();
    const name = editingRule.name.trim();
    if (!subCode || !/^[a-z0-9_]+$/.test(subCode) || subCode.length > 80) {
      setModalError('Mã quy tắc (SubCode) chỉ được chứa chữ thường không dấu, chữ số, dấu gạch dưới (_) và tối đa 80 ký tự.');
      return;
    }
    if (!name || name.length > 180) {
      setModalError('Tên chế độ nghỉ không được để trống và tối đa 180 ký tự.');
      return;
    }
    if (!isEffectiveYearValid(editingRule.effectiveFrom)) {
      setModalError('Ngày bắt đầu hiệu lực phải nằm trong khoảng năm 2020–2050.');
      return;
    }
    if (
      Number.isNaN(editingRule.benefitRatePercent) ||
      editingRule.benefitRatePercent < 0 ||
      editingRule.benefitRatePercent > 300
    ) {
      setModalError('Tỷ lệ hưởng phải nằm trong khoảng 0% đến 300%.');
      return;
    }
    if (editingRule.payerType === 'unpaid' && editingRule.benefitRatePercent !== 0) {
      setModalError('Chế độ không hưởng lương bắt buộc có tỷ lệ hưởng bằng 0%.');
      return;
    }
    if (editingRule.payerType !== 'unpaid' && editingRule.benefitRatePercent <= 0) {
      setModalError('Chế độ có hưởng lương hoặc BHXH chi trả phải có tỷ lệ hưởng lớn hơn 0%.');
      return;
    }

    const maxReq = editingRule.maxDaysPerRequest;
    const maxYr = editingRule.maxDaysPerYear;
    if (maxReq != null) {
      if (Number.isNaN(maxReq) || maxReq <= 0 || maxReq > 366) {
        setModalError('Số ngày tối đa mỗi lần phải lớn hơn 0 và không vượt quá 366 ngày.');
        return;
      }
      if (!editingRule.allowHalfDay && !Number.isInteger(maxReq)) {
        setModalError('Chế độ chỉ cho nghỉ nguyên ngày nên Số ngày tối đa/lần phải là số nguyên.');
        return;
      }
      if (editingRule.allowHalfDay && !isHalfStep(maxReq)) {
        setModalError('Số ngày tối đa/lần phải là bội số của 0.5 ngày.');
        return;
      }
    }
    if (maxYr != null) {
      if (Number.isNaN(maxYr) || maxYr <= 0 || maxYr > 366) {
        setModalError('Trần tối đa mỗi năm phải lớn hơn 0 và không vượt quá 366 ngày.');
        return;
      }
      if (!editingRule.allowHalfDay && !Number.isInteger(maxYr)) {
        setModalError('Chế độ chỉ cho nghỉ nguyên ngày nên Trần tối đa/năm phải là số nguyên.');
        return;
      }
      if (editingRule.allowHalfDay && !isHalfStep(maxYr)) {
        setModalError('Trần tối đa/năm phải là bội số của 0.5 ngày.');
        return;
      }
    }
    if (maxReq != null && maxYr != null && maxReq > maxYr) {
      setModalError('Số ngày tối đa mỗi lần không được lớn hơn trần tối đa mỗi năm.');
      return;
    }
    if (editingRule.claimWindowDays != null) {
      if (
        !Number.isInteger(editingRule.claimWindowDays) ||
        editingRule.claimWindowDays < 1 ||
        editingRule.claimWindowDays > 730
      ) {
        setModalError('Thời hạn hưởng từ ngày sự kiện phải là số nguyên từ 1 đến 730 ngày.');
        return;
      }
      if (!editingRule.eventDateLabel?.trim()) {
        setModalError('Khi thiết lập thời hạn hưởng từ ngày sự kiện, vui lòng nhập Nhãn trường Ngày sự kiện.');
        return;
      }
    }
    if (
      !Number.isInteger(editingRule.allowRetroactiveDays) ||
      editingRule.allowRetroactiveDays < 0 ||
      editingRule.allowRetroactiveDays > 90
    ) {
      setModalError('Số ngày cho phép nộp bổ sung lùi phải là số nguyên từ 0 đến 90 ngày.');
      return;
    }
    if ((editingRule.description?.trim().length ?? 0) > 600) {
      setModalError('Mô tả hướng dẫn không được vượt quá 600 ký tự.');
      return;
    }
    if ((editingRule.legalReference?.trim().length ?? 0) > 250) {
      setModalError('Căn cứ văn bản pháp luật không được vượt quá 250 ký tự.');
      return;
    }
    if ((editingRule.eventDateLabel?.trim().length ?? 0) > 120) {
      setModalError('Nhãn trường Ngày sự kiện không được vượt quá 120 ký tự.');
      return;
    }

    if (editingRule.allowRetroactiveDays === 0) {
      setZeroConfirm({
        title: 'Xác nhận tắt nộp bổ sung lùi ngày (0 ngày)',
        message: `Đặt "Cho phép nộp bổ sung lùi = 0" cho chế độ "${name}" sẽ không cho phép nhân viên nộp đơn nghỉ cho các ngày trong quá khứ (chỉ được nộp từ ngày hiện tại trở đi). Bạn có muốn tiếp tục lưu không?`,
        onConfirm: executeSaveRule,
      });
      return;
    }

    await executeSaveRule();
  }

  function openConfigModal(cfg: LaborPolicyConfigDto) {
    setModalError('');
    setEditingCfg({
      category: cfg.category,
      policyKey: cfg.policyKey,
      displayName: cfg.displayName,
      description: cfg.description || '',
      numericValue: String(cfg.numericValue),
      unit: cfg.unit,
      effectiveFrom: todayStr,
      legalReference: cfg.legalReference || '',
      notifyEmployees: true,
    });
    setCfgModalOpen(true);
  }

  async function executeSaveConfig(num: number) {
    if (!editingCfg) return;
    try {
      setBusy(true);
      setError('');
      setModalError('');
      const saved = await laborPolicyApi.saveConfigVersion({
        category: editingCfg.category,
        policyKey: editingCfg.policyKey,
        displayName: editingCfg.displayName,
        description: editingCfg.description,
        numericValue: num,
        unit: editingCfg.unit,
        effectiveFrom: editingCfg.effectiveFrom,
        legalReference: editingCfg.legalReference,
        notifyEmployees: editingCfg.notifyEmployees,
      });
      setCfgModalOpen(false);
      setNotice(
        `Đã cập nhật tham số "${saved.displayName}" = ${saved.numericValue} (${UNIT_LABELS[saved.unit] || saved.unit}) có hiệu lực từ ${formatDateVi(saved.effectiveFrom)}.${
          editingCfg.notifyEmployees ? ' Đã gửi thông báo đến toàn bộ nhân sự đang hoạt động.' : ''
        }`
      );
      await loadDashboard(selectedYear);
      if (activeTab === 'annual_quota') {
        await loadLedgers(ledgerYear, ledgerSearch);
      }
    } catch (err: unknown) {
      setModalError(err instanceof Error ? err.message : 'Không thể cập nhật tham số.');
    } finally {
      setBusy(false);
    }
  }

  async function handleSaveConfig(e: React.FormEvent) {
    e.preventDefault();
    if (!editingCfg) return;
    setModalError('');

    const num = Number(editingCfg.numericValue);
    if (editingCfg.numericValue.trim() === '' || Number.isNaN(num) || num < 0) {
      setModalError('Giá trị số không hợp lệ.');
      return;
    }
    if (!isEffectiveYearValid(editingCfg.effectiveFrom)) {
      setModalError('Ngày áp dụng phải nằm trong khoảng năm 2020–2050.');
      return;
    }
    if (editingCfg.legalReference.trim().length > 250) {
      setModalError('Căn cứ pháp lý / Ghi chú sửa đổi không được vượt quá 250 ký tự.');
      return;
    }

    const constraint = CONFIG_CONSTRAINTS[editingCfg.policyKey];
    if (constraint) {
      if (num < constraint.min || num > constraint.max) {
        setModalError(
          `Giá trị cho "${editingCfg.displayName}" phải nằm trong khoảng từ ${constraint.min} đến ${constraint.max} (${UNIT_LABELS[editingCfg.unit] || editingCfg.unit}).`
        );
        return;
      }
      if (constraint.integerOnly && !Number.isInteger(num)) {
        setModalError(`Giá trị cho "${editingCfg.displayName}" phải là số nguyên.`);
        return;
      }
      if (constraint.step === 0.5 && !isHalfStep(num)) {
        setModalError(`Giá trị cho "${editingCfg.displayName}" phải là bội số của 0.5.`);
        return;
      }
    }

    // Client-side cross-field checks using current active configs
    const activeMap = new Map((data?.activeConfigs || []).map((c) => [c.policyKey, c.numericValue]));
    const valOf = (k: string, fallback: number) =>
      editingCfg.policyKey === k ? num : (activeMap.get(k) ?? fallback);

    if (['standard_hours_per_day', 'ot_cap_daily_hours', 'max_hours_per_week'].includes(editingCfg.policyKey)) {
      const stdDay = valOf('standard_hours_per_day', 8);
      const otDaily = valOf('ot_cap_daily_hours', 4);
      const maxWeek = valOf('max_hours_per_week', 48);
      if (stdDay + otDaily > 24) {
        setModalError(`Tổng giờ làm bình thường/ngày (${stdDay}h) và trần OT/ngày (${otDaily}h) không được vượt quá 24 giờ.`);
        return;
      }
      if (maxWeek < stdDay) {
        setModalError(`Giờ làm tối đa/tuần (${maxWeek}h) không được nhỏ hơn giờ làm bình thường/ngày (${stdDay}h).`);
        return;
      }
    }

    if (['ot_cap_daily_hours', 'ot_cap_monthly_hours', 'ot_cap_yearly_hours', 'ot_cap_yearly_special_hours'].includes(editingCfg.policyKey)) {
      const otDaily = valOf('ot_cap_daily_hours', 4);
      const otMonthly = valOf('ot_cap_monthly_hours', 40);
      const otYearly = valOf('ot_cap_yearly_hours', 200);
      const otYearlySpecial = valOf('ot_cap_yearly_special_hours', 300);
      if (otDaily > otMonthly) {
        setModalError(`Trần OT/ngày (${otDaily}h) không được lớn hơn trần OT/tháng (${otMonthly}h).`);
        return;
      }
      if (otMonthly > otYearly) {
        setModalError(`Trần OT/tháng (${otMonthly}h) không được lớn hơn trần OT chuẩn/năm (${otYearly}h).`);
        return;
      }
      if (otYearly > otYearlySpecial) {
        setModalError(`Trần OT chuẩn/năm (${otYearly}h) không được lớn hơn trần OT đặc thù/năm (${otYearlySpecial}h).`);
        return;
      }
    }

    if (['ot_rate_weekday_percent', 'ot_rate_weekend_percent', 'ot_rate_holiday_percent'].includes(editingCfg.policyKey)) {
      const wd = valOf('ot_rate_weekday_percent', 150);
      const we = valOf('ot_rate_weekend_percent', 200);
      const hol = valOf('ot_rate_holiday_percent', 300);
      if (wd > we) {
        setModalError(`Hệ số OT ngày thường (${wd}%) không được lớn hơn hệ số OT ngày nghỉ hằng tuần (${we}%).`);
        return;
      }
      if (we > hol) {
        setModalError(`Hệ số OT ngày nghỉ hằng tuần (${we}%) không được lớn hơn hệ số OT ngày Lễ/Tết (${hol}%).`);
        return;
      }
    }

    if (['annual_base_normal', 'annual_base_hazardous', 'annual_base_special'].includes(editingCfg.policyKey)) {
      const normal = valOf('annual_base_normal', 12);
      const hazardous = valOf('annual_base_hazardous', 14);
      const special = valOf('annual_base_special', 16);
      if (normal > hazardous) {
        setModalError(`Phép năm điều kiện bình thường (${normal} ngày) không được lớn hơn mức nặng nhọc/độc hại (${hazardous} ngày).`);
        return;
      }
      if (hazardous > special) {
        setModalError(`Phép năm mức nặng nhọc/độc hại (${hazardous} ngày) không được lớn hơn mức đặc biệt độc hại (${special} ngày).`);
        return;
      }
    }

    // Prompt confirmation if value === 0 and this key affects downstream business logic
    if (num === 0 && constraint?.zeroImpact) {
      setZeroConfirm({
        title: `Xác nhận đặt "${editingCfg.displayName}" = 0`,
        message: `${constraint.zeroImpact} Bạn có chắc chắn muốn thực hiện thay đổi này không?`,
        onConfirm: () => executeSaveConfig(num),
      });
      return;
    }

    await executeSaveConfig(num);
  }

  async function handleDeptHazardChange(departmentId: string, level: DepartmentHazardLevel) {
    try {
      setBusy(true);
      setError('');
      await laborPolicyApi.updateDepartmentHazard(departmentId, level, notifyDeptHazard);
      setNotice(
        `Đã cập nhật mức điều kiện lao động tính phép năm cho Khoa / Phòng.${
          notifyDeptHazard ? ' Đã gửi thông báo đến nhân sự thuộc Khoa / Phòng này.' : ''
        }`
      );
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
    if (!isEffectiveYearValid(holDate)) {
      setError('Ngày nghỉ Lễ, Tết phải nằm trong khoảng năm 2020–2050.');
      return;
    }
    if (holName.trim().length > 180) {
      setError('Tên ngày nghỉ Lễ, Tết không được vượt quá 180 ký tự.');
      return;
    }
    if (holNote.trim().length > 300) {
      setError('Ghi chú ngày nghỉ lễ không được vượt quá 300 ký tự.');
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
        notifyEmployees: holNotify,
      });
      const savedName = holName.trim();
      setHolName('');
      setHolNote('');
      setHolComp(false);
      const yr = Number(holDate.slice(0, 4)) || selectedYear;
      setSelectedYear(yr);
      setNotice(
        `Đã lưu ngày nghỉ Lễ / Tết "${savedName}" (${formatDateVi(holDate)}).${
          holNotify ? ' Đã gửi thông báo đến toàn bộ nhân sự đang hoạt động.' : ''
        }`
      );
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
                    { code: 'other', label: 'Chế độ khác' },
                  ].map((f) => (
                    <button
                      key={f.code}
                      type="button"
                      onClick={() => setLeaveFilter(f.code)}
                      className={`rounded-full px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer ${
                        leaveFilter === f.code
                          ? 'bg-teal-700 text-white'
                          : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
                      }`}
                    >
                      {f.label}
                    </button>
                  ))}
                </div>

                <div className="flex flex-wrap items-center gap-3">
                  <select
                    aria-label="Lọc theo nhóm hợp đồng"
                    value={contractScopeFilter}
                    onChange={(e) => setContractScopeFilter(e.target.value as 'all' | ContractLeaveScope)}
                    style={{ width: 'auto' }}
                    className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-700"
                  >
                    <option value="all">Lọc HĐ: Tất cả 4 nhánh</option>
                    {CONTRACT_LEAVE_SCOPE_OPTIONS.map((opt) => (
                      <option key={opt.code} value={opt.code}>
                        Áp dụng cho: {opt.shortLabel}
                      </option>
                    ))}
                  </select>

                  {data.historicalLeaveRules.length > 0 && (
                    <button
                      type="button"
                      onClick={() => setShowHistory((s) => !s)}
                      className="text-xs font-semibold text-teal-700 hover:underline cursor-pointer"
                    >
                      {showHistory
                        ? 'Ẩn lịch sử phiên bản cũ'
                        : `Xem lịch sử phiên bản luật cũ (${data.historicalLeaveRules.length})`}
                    </button>
                  )}
                </div>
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
                    {filteredLeaveRules.length === 0 ? (
                      <tr>
                        <td colSpan={5} className="px-4 py-10 text-center text-xs text-slate-500">
                          Không có chế độ nghỉ nào khớp với bộ lọc loại nghỉ và nhóm hợp đồng đang chọn.
                        </td>
                      </tr>
                    ) : (
                      filteredLeaveRules.map((rule) => {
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
                            <div className="mt-1 flex flex-wrap gap-1">
                              {!rule.applicableContractScopes || rule.applicableContractScopes === 'all' ? (
                                <span className="inline-flex rounded bg-slate-100 px-1.5 py-0.5 text-[10px] font-medium text-slate-600 border border-slate-200">
                                  Tất cả hợp đồng
                                </span>
                              ) : (
                                parseContractScopes(rule.applicableContractScopes).map((sc) => {
                                  const opt = CONTRACT_LEAVE_SCOPE_OPTIONS.find((o) => o.code === sc);
                                  return (
                                    <span
                                      key={sc}
                                      className={`inline-flex rounded px-1.5 py-0.5 text-[10px] font-semibold ${CONTRACT_SCOPE_BADGE_CLS[sc]}`}
                                    >
                                      {opt?.shortLabel || sc}
                                    </span>
                                  );
                                })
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
                                : 'T2–CN, trừ Lễ Tết'}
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
                    }))}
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
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-5 py-4">
                  <div>
                    <h3 className="text-base font-bold text-slate-900">
                      Phân nhóm điều kiện lao động theo Khoa / Phòng (Điều 113 BLLĐ & TT 11/2020)
                    </h3>
                    <p className="text-xs text-slate-500 mt-0.5">
                      Nhân sự thuộc Khoa/Phòng nào sẽ tự động hưởng mức phép năm chuẩn tương ứng (cộng thêm phép thâm niên tự động theo ngày vào làm).
                    </p>
                  </div>
                  <label className="inline-flex items-center gap-2 rounded-lg border border-teal-200 bg-teal-50/70 px-3 py-2 text-xs font-medium text-teal-900 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={notifyDeptHazard}
                      onChange={(e) => setNotifyDeptHazard(e.target.checked)}
                      className="rounded border-teal-400 text-teal-700"
                    />
                    Gửi thông báo tới nhân sự Khoa/Phòng khi đổi mức
                  </label>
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
                            <tr
                              key={lg.staffId}
                              className={
                                lg.isAnnualLeaveEligible === false
                                  ? 'bg-slate-50/70 text-slate-500 hover:bg-slate-100/60'
                                  : 'hover:bg-slate-50/60'
                              }
                            >
                              <td className="px-3 py-2.5" style={{ whiteSpace: 'normal', wordBreak: 'break-word' }}>
                                <div className="font-semibold text-slate-900">
                                  {lg.staffCode} — {lg.fullName}
                                </div>
                                <div className="mt-0.5 flex flex-wrap items-center gap-1.5 text-[11px] text-slate-500">
                                  <span>{lg.departmentName || '—'}</span>
                                  {lg.contractScope && (
                                    <span
                                      className={`inline-flex rounded px-1.5 py-0.5 text-[10px] font-semibold ${
                                        lg.contractScope in CONTRACT_SCOPE_BADGE_CLS
                                          ? CONTRACT_SCOPE_BADGE_CLS[lg.contractScope as ContractLeaveScope]
                                          : 'bg-slate-100 text-slate-600 border border-slate-200'
                                      }`}
                                    >
                                      {contractScopeLabelVi(lg.contractScope)}
                                    </span>
                                  )}
                                </div>
                                {lg.isAnnualLeaveEligible === false && (
                                  <div className="mt-0.5 text-[10px] font-medium text-amber-700">
                                    Không áp dụng quỹ phép năm
                                  </div>
                                )}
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
              <div className="lg:col-span-2 min-w-0 rounded-xl border border-slate-200 bg-white shadow-sm overflow-hidden">
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-4 py-3.5">
                  <div className="flex flex-wrap items-center gap-2.5">
                    <h3 className="text-base font-bold text-slate-900 whitespace-nowrap m-0">
                      Danh sách ngày nghỉ Lễ, Tết
                    </h3>
                    <select
                      value={selectedYear}
                      onChange={(e) => {
                        const yr = Number(e.target.value);
                        setSelectedYear(yr);
                        setHolDate(`${yr}-01-01`);
                      }}
                      style={{ width: 'auto' }}
                      className="shrink-0 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-semibold text-slate-800"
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
                    className="shrink-0 whitespace-nowrap rounded-lg bg-teal-50 px-3 py-1.5 text-xs font-semibold text-teal-800 border border-teal-200 hover:bg-teal-100"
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
                  <div className="overflow-x-auto">
                    <table className="w-full text-left text-sm">
                      <thead className="bg-slate-50 border-b border-slate-200 text-xs font-semibold uppercase text-slate-600">
                        <tr>
                          <th className="px-4 py-3 whitespace-nowrap">Ngày</th>
                          <th className="px-4 py-3">Tên dịp nghỉ Lễ / Tết</th>
                          <th className="px-4 py-3 whitespace-nowrap">Phân loại</th>
                          <th className="px-4 py-3 text-right whitespace-nowrap">Xóa</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-200">
                        {data.holidays.map((h) => (
                          <tr key={h.holidayId} className="hover:bg-slate-50/60">
                            <td className="px-4 py-3 font-mono font-semibold text-teal-800 whitespace-nowrap">
                              {formatDateVi(h.holidayDate)}
                            </td>
                            <td className="px-4 py-3 min-w-[180px]">
                              <div className="font-medium text-slate-900">{h.name}</div>
                              {h.note && <div className="text-xs text-slate-500">{h.note}</div>}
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
                            <td className="px-4 py-3 text-right whitespace-nowrap">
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
                  </div>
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

                <label className="flex items-start gap-2 rounded-lg border border-teal-200 bg-teal-50/60 p-3 text-xs text-teal-950 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={holNotify}
                    onChange={(e) => setHolNotify(e.target.checked)}
                    className="mt-0.5 rounded border-teal-400 text-teal-700"
                  />
                  <span>
                    <strong className="font-semibold">Thông báo cho toàn bộ nhân sự</strong> khi lưu lịch nghỉ Lễ, Tết này (nhân viên bấm thông báo sẽ mở thẳng trang Lịch nghỉ Lễ).
                  </span>
                </label>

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
            {modalError && <Alert variant="error">{modalError}</Alert>}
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
                  <option value="other">Nghỉ chế độ khác (other)</option>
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
                      applicableContractScopes:
                        isNewSubRule && p === 'social_insurance'
                          ? 'official_longterm'
                          : isNewSubRule && p === 'unpaid'
                          ? 'all'
                          : editingRule.applicableContractScopes,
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
                  <option value="working_days">Ngày làm việc (T2–CN, trừ Lễ Tết)</option>
                  <option value="calendar_days">Ngày dương lịch (Tính cả Lễ Tết)</option>
                </select>
              </div>

              <div className="sm:col-span-2">
                <div className="flex flex-wrap items-center justify-between gap-2 mb-1.5">
                  <label className="block text-xs font-semibold text-slate-700">
                    Nhóm hợp đồng được phép áp dụng *
                  </label>
                  <button
                    type="button"
                    onClick={() =>
                      setEditingRule({
                        ...editingRule,
                        applicableContractScopes:
                          editingRule.applicableContractScopes === 'all' ? 'official_longterm' : 'all',
                      })
                    }
                    className="text-[11px] font-semibold text-teal-700 hover:underline cursor-pointer"
                  >
                    {editingRule.applicableContractScopes === 'all'
                      ? 'Chỉ chọn Chính thức dài hạn'
                      : 'Chọn tất cả (4 nhánh)'}
                  </button>
                </div>
                <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 rounded-lg border border-slate-200 bg-slate-50/70 p-3">
                  {CONTRACT_LEAVE_SCOPE_OPTIONS.map((opt) => {
                    const selectedScopes = parseContractScopes(editingRule.applicableContractScopes);
                    const checked = selectedScopes.includes(opt.code);
                    const isLastChecked = checked && selectedScopes.length === 1;
                    return (
                      <label
                        key={opt.code}
                        className={`flex items-center gap-2 text-xs text-slate-800 ${isLastChecked ? 'opacity-80 cursor-not-allowed' : 'cursor-pointer'}`}
                        title={isLastChecked ? 'Phải chọn ít nhất 1 nhóm hợp đồng' : undefined}
                      >
                        <input
                          type="checkbox"
                          checked={checked}
                          disabled={isLastChecked}
                          onChange={(e) => {
                            const next = e.target.checked
                              ? [...selectedScopes, opt.code]
                              : selectedScopes.filter((s) => s !== opt.code);
                            if (next.length === 0) return;
                            setEditingRule({
                              ...editingRule,
                              applicableContractScopes: serializeContractScopes(next),
                            });
                          }}
                        />
                        <span>{opt.label}</span>
                      </label>
                    );
                  })}
                </div>
                {editingRule.payerType === 'social_insurance' &&
                  parseContractScopes(editingRule.applicableContractScopes).some((s) => s !== 'official_longterm') && (
                    <p className="mt-1.5 text-[11px] font-medium text-amber-700">
                      ⚠️ Lưu ý: Các nhóm Thử việc, Bán thời gian/CTV và Thực tập sinh không thuộc diện đóng BHXH bắt buộc tại phòng khám.
                    </p>
                  )}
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

            <label className="flex items-start gap-2.5 rounded-lg border border-teal-200 bg-teal-50/60 p-3 text-xs text-teal-950 cursor-pointer">
              <input
                type="checkbox"
                checked={editingRule.notifyEmployees ?? true}
                onChange={(e) =>
                  setEditingRule({ ...editingRule, notifyEmployees: e.target.checked })
                }
                className="mt-0.5 rounded border-teal-400 text-teal-700"
              />
              <span>
                <strong className="font-semibold">Thông báo cho nhân sự bị ảnh hưởng khi lưu</strong>
                <span className="block text-[11px] text-teal-800 mt-0.5">
                  Gửi thông báo in-app tới nhân sự đang hoạt động khớp{' '}
                  {editingRule.applicableGender === 'female'
                    ? 'giới tính Nữ'
                    : editingRule.applicableGender === 'male'
                    ? 'giới tính Nam'
                    : 'mọi giới tính'}{' '}
                  và phạm vi hợp đồng:{' '}
                  <strong>
                    {!editingRule.applicableContractScopes || editingRule.applicableContractScopes === 'all'
                      ? 'Tất cả 4 nhánh'
                      : parseContractScopes(editingRule.applicableContractScopes)
                          .map((s) => CONTRACT_LEAVE_SCOPE_OPTIONS.find((o) => o.code === s)?.shortLabel || s)
                          .join(', ')}
                  </strong>
                  .
                </span>
              </span>
            </label>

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
      {cfgModalOpen && editingCfg && (() => {
        const cfgConstraint = CONFIG_CONSTRAINTS[editingCfg.policyKey];
        const isBooleanCfg = editingCfg.unit === 'boolean';
        return (
        <Modal
          title={`Cập nhật tham số: ${editingCfg.displayName}`}
          onClose={() => setCfgModalOpen(false)}
          maxWidth="540px"
          busy={busy}
        >
          <form onSubmit={handleSaveConfig} style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            {modalError && <Alert variant="error">{modalError}</Alert>}
            {editingCfg.description && (
              <p className="text-xs text-slate-600">{editingCfg.description}</p>
            )}

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1">
                  Giá trị mới ({UNIT_LABELS[editingCfg.unit] || editingCfg.unit}) *
                </label>
                {isBooleanCfg ? (
                  <select
                    value={editingCfg.numericValue}
                    onChange={(e) =>
                      setEditingCfg({ ...editingCfg, numericValue: e.target.value })
                    }
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm font-semibold text-teal-800"
                  >
                    <option value="1">1 — Chặn cứng khi vượt trần</option>
                    <option value="0">0 — Cho phép lưu kèm lý do giải trình</option>
                  </select>
                ) : (
                  <input
                    type="number"
                    required
                    min={cfgConstraint?.min ?? 0}
                    max={cfgConstraint?.max}
                    step={cfgConstraint?.step ?? 0.5}
                    value={editingCfg.numericValue}
                    onChange={(e) =>
                      setEditingCfg({ ...editingCfg, numericValue: e.target.value })
                    }
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-base font-bold text-teal-800"
                  />
                )}
                {!isBooleanCfg && cfgConstraint && (
                  <p className="mt-1 text-[11px] text-slate-400">
                    Khoảng hợp lệ: {cfgConstraint.min} – {cfgConstraint.max} {UNIT_LABELS[editingCfg.unit] || editingCfg.unit}
                    {cfgConstraint.integerOnly ? ' (số nguyên)' : ''}
                  </p>
                )}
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
                maxLength={250}
                value={editingCfg.legalReference}
                onChange={(e) =>
                  setEditingCfg({ ...editingCfg, legalReference: e.target.value })
                }
                placeholder="VD: Luật sửa đổi bổ sung..."
                className="w-full rounded-lg border border-slate-300 px-3 py-2"
              />
            </div>

            <label className="flex items-start gap-2.5 rounded-lg border border-teal-200 bg-teal-50/60 p-3 text-xs text-teal-950 cursor-pointer">
              <input
                type="checkbox"
                checked={editingCfg.notifyEmployees}
                onChange={(e) =>
                  setEditingCfg({ ...editingCfg, notifyEmployees: e.target.checked })
                }
                className="mt-0.5 rounded border-teal-400 text-teal-700"
              />
              <span>
                <strong className="font-semibold">Thông báo cho nhân sự bị ảnh hưởng khi lưu</strong>
                <span className="block text-[11px] text-teal-800 mt-0.5">
                  Gửi thông báo in-app nêu rõ giá trị cũ → mới, ngày bắt đầu hiệu lực và căn cứ pháp lý.
                </span>
              </span>
            </label>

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
        );
      })()}
      {/* MODAL: EDIT STAFF ANNUAL LEAVE LEDGER */}
      {ledgerModalOpen && editingLedger && (
        <Modal
          title={`Điều chỉnh Sổ phép năm ${editingLedger.year}: ${editingLedger.staffCode} — ${editingLedger.fullName}`}
          onClose={() => setLedgerModalOpen(false)}
          maxWidth="540px"
          busy={busy}
        >
          <form onSubmit={handleSaveLedger} style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            {modalError && <Alert variant="error">{modalError}</Alert>}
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

      {/* CONFIRMATION MODAL: ZERO-VALUE IMPACT WARNING */}
      {zeroConfirm && (
        <Modal
          title={zeroConfirm.title}
          onClose={() => !busy && setZeroConfirm(null)}
          maxWidth="480px"
          busy={busy}
        >
          <div style={{ padding: '20px 24px 24px' }} className="space-y-4 text-sm">
            <div className="rounded-lg border border-amber-300 bg-amber-50 p-3.5 text-amber-950 leading-relaxed">
              <div className="font-semibold text-amber-900 mb-1">
                ⚠️ Cảnh báo ảnh hưởng đến logic vận hành
              </div>
              <p className="text-xs text-amber-900">{zeroConfirm.message}</p>
            </div>
            <div className="flex justify-end gap-3 border-t border-slate-200 pt-4">
              <button
                type="button"
                disabled={busy}
                onClick={() => setZeroConfirm(null)}
                className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
              >
                Hủy bỏ
              </button>
              <button
                type="button"
                disabled={busy}
                onClick={async () => {
                  const action = zeroConfirm.onConfirm;
                  setZeroConfirm(null);
                  await action();
                }}
                className="rounded-lg bg-amber-600 px-5 py-2 text-sm font-semibold text-white hover:bg-amber-700 disabled:opacity-50"
              >
                {busy ? 'Đang thực hiện...' : 'Vẫn thực hiện'}
              </button>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}
