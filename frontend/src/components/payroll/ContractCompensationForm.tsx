import { useState, useMemo, useEffect, type FormEvent } from 'react';
import { employmentGroupLabel, grossPayFormula } from '../../types/contract';
import Alert from '../ui/Alert';
import MoneyInput from '../ui/MoneyInput';
import { formatDateOnly, formatVnd, todayVn } from '../../utils/format';
import type { ContractSummary, UpdateContractCompensationInput, SiteOption } from '../../types/payroll';

interface ContractCompensationFormProps {
  contract: ContractSummary;
  sites: SiteOption[];
  onSave: (value: UpdateContractCompensationInput) => Promise<void>;
  onClose?: () => void;
  busy: boolean;
  error?: string;
  onDirtyChange?: (dirty: boolean) => void;
  /** Configured standard working days, used when the contract has none. */
  defaultWorkingDays: number;
}

/** Ngày kế tiếp của một ngày dạng YYYY-MM-DD. */
function nextDay(date: string): string {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + 1);
  return d.toISOString().slice(0, 10);
}

export default function ContractCompensationForm({
  contract,
  sites,
  onSave,
  busy,
  error,
  onDirtyChange,
  defaultWorkingDays,
}: ContractCompensationFormProps) {
  // A scheduled change is the latest salary entry, so the form edits it rather than today's salary.
  const pending = contract.pendingSalaryChange ?? null;
  const isProbation = ['hợp đồng thử việc', 'probation'].includes((contract.contractType || '').trim().toLowerCase());
  const canConfigureInsurance = contract.employmentGroup !== 'intern' && !isProbation;
  const canConfigureUnion = canConfigureInsurance;

  const base = useMemo(() => ({
    salaryType: ((pending?.salaryType ?? contract.salaryType) || 'daily') as 'daily' | 'monthly',
    dailyRate: (pending ? pending.dailyRate : contract.dailyRate) || 0,
    monthlySalary: pending ? pending.monthlySalary : contract.monthlySalary,
    standardWorkingDays: (pending ? pending.standardWorkingDays : contract.standardWorkingDays) || defaultWorkingDays,
    taxMethod: ((pending?.taxMethod ?? contract.taxMethod) || 'progressive') as 'progressive' | 'flat_10',
    isInsuranceEligible: canConfigureInsurance
      ? (pending ? pending.insuranceSalaryBasis != null : contract.isInsuranceEligible)
      : false,
    insuranceSalaryBasis: (pending ? pending.insuranceSalaryBasis : contract.insuranceSalaryBasis) ?? null,
    isUnionMember: canConfigureUnion ? contract.isUnionMember : false,
  }), [contract, pending, defaultWorkingDays, canConfigureInsurance, canConfigureUnion]);

  const [salaryType, setSalaryType] = useState<'daily' | 'monthly'>(base.salaryType);
  const [standardWorkingDays, setStandardWorkingDays] = useState<string>(String(base.standardWorkingDays));
  const [dailyRate, setDailyRate] = useState<number | null>(base.dailyRate);
  const [monthlySalary, setMonthlySalary] = useState<number | null>(
    base.monthlySalary ? base.monthlySalary : base.dailyRate * base.standardWorkingDays
  );
  const [taxMethod, setTaxMethod] = useState<'progressive' | 'flat_10'>(base.taxMethod);
  const [siteId, setSiteId] = useState<string>(contract.siteId || (sites[0]?.id || ''));
  const [isInsuranceEligible, setIsInsuranceEligible] = useState<boolean>(base.isInsuranceEligible);
  const [isUnionMember, setIsUnionMember] = useState<boolean>(base.isUnionMember);
  const [insuranceSalaryBasis, setInsuranceSalaryBasis] = useState<number | null>(base.insuranceSalaryBasis);

  const today = todayVn();
  // Kỳ lương đã chốt không được đổi: mức lương mới chỉ áp dụng từ ngày sau kỳ đã chốt gần nhất.
  const firstOpenDate = contract.lockedThrough ? nextDay(contract.lockedThrough) : null;
  // The new salary must start inside the contract period and not before a scheduled change.
  const baseMinDate = pending ? pending.effectiveFrom : contract.effectiveFrom;
  const minEffectiveDate = firstOpenDate && firstOpenDate > baseMinDate ? firstOpenDate : baseMinDate;
  const maxEffectiveDate = contract.effectiveTo ?? undefined;
  const [effectiveFrom, setEffectiveFrom] = useState<string>(() => {
    if (pending && pending.effectiveFrom >= minEffectiveDate) return pending.effectiveFrom;
    if (today < minEffectiveDate) return minEffectiveDate;
    if (contract.effectiveTo && today > contract.effectiveTo) return contract.effectiveTo;
    return today;
  });
  const [note, setNote] = useState<string>('');

  function handleSalaryTypeChange(type: 'daily' | 'monthly') {
    setSalaryType(type);
    const days = Number(standardWorkingDays) || defaultWorkingDays;
    if (type === 'monthly') {
      const currentDaily = dailyRate || 0;
      setMonthlySalary(currentDaily * days);
    } else {
      const currentMonthly = monthlySalary || 0;
      setDailyRate(Math.round(currentMonthly / days));
    }
  }

  function handleDailyRateChange(val: number | null) {
    setDailyRate(val);
    const days = Number(standardWorkingDays) || defaultWorkingDays;
    setMonthlySalary(Math.round((val || 0) * days));
  }

  function handleMonthlySalaryChange(val: number | null) {
    setMonthlySalary(val);
    const days = Number(standardWorkingDays) || defaultWorkingDays;
    setDailyRate(Math.round((val || 0) / days));
  }

  function handleToggleInsurance(checked: boolean) {
    setIsInsuranceEligible(checked);
    if (checked && (!insuranceSalaryBasis || insuranceSalaryBasis <= 0)) {
      const days = Number(standardWorkingDays) || defaultWorkingDays;
      const estimated = monthlySalary || Math.round((dailyRate || 0) * days);
      setInsuranceSalaryBasis(estimated > 0 ? estimated : 5_000_000);
    }
  }

  const isDirty = useMemo(() => {
    if (salaryType !== base.salaryType) return true;
    if (Number(standardWorkingDays) !== base.standardWorkingDays) return true;
    if (dailyRate !== base.dailyRate) return true;
    if (monthlySalary !== (base.monthlySalary ?? base.dailyRate * base.standardWorkingDays)) return true;
    if (taxMethod !== base.taxMethod) return true;
    if ((siteId || '') !== (contract.siteId || (sites[0]?.id || ''))) return true;
    if (isInsuranceEligible !== base.isInsuranceEligible) return true;
    if (isUnionMember !== base.isUnionMember) return true;
    if (isInsuranceEligible && insuranceSalaryBasis !== base.insuranceSalaryBasis) return true;
    if (note.trim() !== '') return true;

    return false;
  }, [contract, base, salaryType, standardWorkingDays, dailyRate, monthlySalary, taxMethod, siteId, sites, isInsuranceEligible, isUnionMember, insuranceSalaryBasis, note]);

  useEffect(() => {
    onDirtyChange?.(isDirty);
  }, [isDirty, onDirtyChange]);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (busy || !isDirty) return;

    void onSave({
      salaryType,
      dailyRate: dailyRate || 0,
      monthlySalary: monthlySalary || 0,
      standardWorkingDays: Number(standardWorkingDays) || defaultWorkingDays,
      isInsuranceEligible,
      insuranceSalaryBasis: isInsuranceEligible ? insuranceSalaryBasis : null,
      taxMethod,
      siteId: siteId || null,
      isUnionMember,
      effectiveFrom: effectiveFrom || null,
      note: note.trim() || null,
    });
  }

  return (
    <form onSubmit={submit} className="flex flex-col">
      {/* Form Body */}
      <div className="space-y-5">
        {pending && (
          <div className="rounded-lg bg-sky-50 dark:bg-sky-950/40 border border-sky-200 dark:border-sky-800 p-3.5 text-xs text-sky-900 dark:text-sky-200 leading-relaxed">
            Đang áp dụng: <strong>{contract.salaryType === 'monthly' ? `${formatVnd(contract.monthlySalary)}/tháng` : `${formatVnd(contract.dailyRate)}/ngày`}</strong>.
            {' '}Đã lên lịch mức lương mới từ <strong>{formatDateOnly(pending.effectiveFrom)}</strong>; form dưới đây đang hiển thị mức lương mới đó.
            Giữ nguyên ngày để sửa lần điều chỉnh này.
          </div>
        )}

        {/* GROUP 1: MỨC LƯƠNG CHÍNH */}
        <div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-4 gap-y-4">
            <div>
              <label htmlFor="comp-salarytype" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Kiểu lương hợp đồng <span className="text-rose-500">*</span>
              </label>
              <select
                id="comp-salarytype"
                value={salaryType}
                onChange={e => handleSalaryTypeChange(e.target.value as any)}
                className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
              >
                <option value="daily">Theo ngày</option>
                <option value="monthly">Theo tháng</option>
              </select>
            </div>

            <div>
              <label htmlFor="comp-standarddays" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Số ngày công chuẩn <span className="text-rose-500">*</span>
              </label>
              <div className="relative w-full">
                <input
                  id="comp-standarddays"
                  type="number"
                  min="1"
                  max="31"
                  required
                  value={standardWorkingDays}
                  onChange={e => {
                    const days = e.target.value;
                    setStandardWorkingDays(days);
                    const d = Number(days) || defaultWorkingDays;
                    if (salaryType === 'daily') {
                      setMonthlySalary((dailyRate || 0) * d);
                    } else {
                      setDailyRate(Math.round((monthlySalary || 0) / d));
                    }
                  }}
                  style={{ paddingRight: '56px', boxSizing: 'border-box' }}
                  className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-left tabular-nums text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
                />
                <span className="absolute inset-y-0 right-3 flex items-center pointer-events-none text-slate-400 text-xs font-medium select-none">
                  ngày
                </span>
              </div>
            </div>

            <div>
              <label htmlFor="comp-dailyrate" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                {salaryType === 'daily' ? 'Tiền công thỏa thuận / ngày' : 'Lương ngày'} {salaryType === 'daily' ? <span className="text-rose-500">*</span> : <span className="text-slate-400">(Tự quy đổi)</span>}
              </label>
              <MoneyInput
                id="comp-dailyrate"
                value={dailyRate}
                onChange={handleDailyRateChange}
                disabled={salaryType === 'monthly'}
              />
            </div>

            <div>
              <label htmlFor="comp-monthlysalary" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Mức lương tháng {salaryType === 'monthly' ? <span className="text-rose-500">*</span> : <span className="text-slate-400">(Ước tính)</span>}
              </label>
              <MoneyInput
                id="comp-monthlysalary"
                value={monthlySalary}
                onChange={handleMonthlySalaryChange}
                disabled={salaryType === 'daily'}
              />
            </div>
          </div>
        </div>

        {contract.probationPercent != null && <p className="text-sm font-medium text-teal-800">Nhập mức lương gốc 100%. Thử việc hưởng {contract.probationPercent}% tổng thu nhập. Riêng tiền công là {formatVnd(((salaryType === 'daily' ? dailyRate : monthlySalary) ?? 0) * contract.probationPercent / 100)} / {salaryType === 'daily' ? 'ngày' : 'tháng'}. Tiền trực, thủ thuật, làm thêm và phụ cấp cùng áp dụng tỷ lệ này.</p>}
        <p className="text-xs text-slate-600 dark:text-slate-300">{grossPayFormula(salaryType, contract.probationPercent)}</p>

        {/* GROUP 2: THUẾ, BẢO HIỂM & CƠ SỞ */}
        <div>
          <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400 pb-1.5 border-b border-slate-200 dark:border-slate-800 mb-3.5">
            Thuế, Bảo hiểm & Cơ sở
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-4 gap-y-4">
            <div>
              <label htmlFor="comp-taxmethod" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Phương pháp tính thuế TNCN <span className="text-rose-500">*</span>
              </label>
              <select
                id="comp-taxmethod"
                value={taxMethod}
                onChange={e => setTaxMethod(e.target.value as any)}
                className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
              >
                <option value="progressive">Lũy tiến từng phần (HĐ dài hạn)</option>
                <option value="flat_10">Khấu trừ cố định 10% (HĐ thử việc/thời vụ)</option>
              </select>
            </div>

            <div>
              <label htmlFor="comp-site" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Cơ sở làm việc
              </label>
              <select
                id="comp-site"
                value={siteId}
                onChange={e => setSiteId(e.target.value)}
                className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
              >
                {sites.map(s => (
                  <option key={s.id} value={s.id}>{s.name}</option>
                ))}
              </select>
            </div>

            <div className="col-span-1 sm:col-span-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50/70 dark:bg-slate-800/40 p-3.5 space-y-2.5 text-sm text-slate-700 dark:text-slate-300">
              <div className="flex items-center justify-between gap-2">
                <strong className="text-slate-900 dark:text-slate-100">{employmentGroupLabel(contract.employmentGroup)}</strong>
                {!canConfigureInsurance && (
                  <span className="text-[11px] font-medium px-2 py-0.5 rounded bg-slate-200/80 text-slate-600">
                    Không áp dụng BHXH / CĐ
                  </span>
                )}
              </div>

              {canConfigureInsurance ? (
                <div className="space-y-2">
                  <label className="flex items-start gap-2.5 cursor-pointer select-none">
                    <input
                      id="comp-insurance-eligible"
                      type="checkbox"
                      checked={isInsuranceEligible}
                      onChange={e => handleToggleInsurance(e.target.checked)}
                      className="mt-0.5 h-4 w-4 rounded border-slate-300 text-sky-600 focus:ring-sky-500 cursor-pointer"
                    />
                    <span className="text-xs leading-relaxed">
                      <span className="font-semibold text-slate-800 dark:text-slate-100 block">
                        Tham gia BHXH, BHYT, BHTN bắt buộc
                      </span>
                      <span className="text-slate-500 dark:text-slate-400">
                        {contract.employmentGroup === 'part_time'
                          ? 'Mặc định không đóng. Bật khi ký HĐLĐ không trọn thời gian từ 1 tháng trở lên thuộc diện Luật BHXH 2024 (đồng thời mở quyền nghỉ ốm đau / thai sản BHXH).'
                          : 'Mặc định tham gia. Có thể tắt nếu đây là HĐLĐ thứ 2 của nhân sự đã đóng BHXH bắt buộc tại đơn vị khác.'}
                      </span>
                    </span>
                  </label>

                  <label className="flex items-start gap-2.5 cursor-pointer select-none pt-1 border-t border-slate-200/80 dark:border-slate-700/80">
                    <input
                      id="comp-union-member"
                      type="checkbox"
                      checked={isUnionMember}
                      onChange={e => setIsUnionMember(e.target.checked)}
                      className="mt-0.5 h-4 w-4 rounded border-slate-300 text-sky-600 focus:ring-sky-500 cursor-pointer"
                    />
                    <span className="text-xs leading-relaxed">
                      <span className="font-semibold text-slate-800 dark:text-slate-100 block">
                        Tham gia Công đoàn (khấu trừ đoàn phí)
                      </span>
                      <span className="text-slate-500 dark:text-slate-400">
                        Cấu hình độc lập với BHXH, áp dụng khi có thu nhập phát sinh trong kỳ.
                      </span>
                    </span>
                  </label>
                </div>
              ) : (
                <p className="text-xs text-slate-500 dark:text-slate-400 m-0">
                  Hợp đồng thử việc và thực tập không thuộc diện tham gia BHXH bắt buộc và không khấu trừ đoàn phí công đoàn.
                </p>
              )}
            </div>

            {/* Insurance basis if eligible */}
            {isInsuranceEligible && (
              <div className="col-span-1 sm:col-span-2">
                <label htmlFor="comp-insbasis" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                  Mức lương làm căn cứ đóng BHXH/BHYT/BHTN <span className="text-rose-500">*</span>
                </label>
                <MoneyInput
                  id="comp-insbasis"
                  value={insuranceSalaryBasis}
                  onChange={setInsuranceSalaryBasis}
                />
              </div>
            )}
          </div>
        </div>

        {/* GROUP 3: HIỆU LỰC & GHI CHÚ */}
        <div>
          <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400 pb-1.5 border-b border-slate-200 dark:border-slate-800 mb-3.5">
            Thời hạn & Ghi chú
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-4 gap-y-4">
            <div>
              <label htmlFor="comp-eff-date" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Ngày bắt đầu áp dụng mức lương mới <span className="text-rose-500">*</span>
              </label>
              <input
                id="comp-eff-date"
                type="date"
                required
                min={minEffectiveDate}
                max={maxEffectiveDate}
                value={effectiveFrom}
                onChange={e => setEffectiveFrom(e.target.value)}
                className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
              />
              {firstOpenDate && firstOpenDate > baseMinDate && (
                <p className="text-[11px] text-slate-500 mt-1">
                  Kỳ lương đến hết {formatDateOnly(contract.lockedThrough)} đã chốt nên mức lương mới chỉ áp dụng từ {formatDateOnly(firstOpenDate)}.
                </p>
              )}
            </div>

            <div>
              <label htmlFor="comp-note" className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">
                Ghi chú điều chỉnh
              </label>
              <input
                id="comp-note"
                type="text"
                maxLength={200}
                value={note}
                onChange={e => setNote(e.target.value)}
                placeholder="VD: Điều chỉnh theo thỏa thuận mới"
                className="w-full h-10 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 text-sm text-slate-900 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-sky-500 box-border"
              />
            </div>
          </div>
        </div>

        {error && <Alert variant="error">{error}</Alert>}
      </div>

      {/* Modal Footer */}
      <div className="pt-4 mt-4 border-t border-slate-200 dark:border-slate-800 flex items-center justify-end flex-shrink-0">
        <button
          type="submit"
          disabled={busy || !isDirty}
          className="h-10 px-6 rounded-lg bg-sky-600 hover:bg-sky-700 text-white font-medium text-sm whitespace-nowrap shadow-sm transition-colors disabled:opacity-50 disabled:cursor-not-allowed inline-flex items-center justify-center gap-2 focus:outline-none focus:ring-2 focus:ring-sky-500 focus:ring-offset-1"
        >
          {busy && (
            <span className="w-4 h-4 border-2 border-white border-t-transparent rounded-full animate-spin flex-shrink-0" />
          )}
          <span>{busy ? 'Đang lưu…' : 'Lưu đãi ngộ'}</span>
        </button>
      </div>
    </form>
  );
}
