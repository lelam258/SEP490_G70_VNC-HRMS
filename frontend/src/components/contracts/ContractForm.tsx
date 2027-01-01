import { useState, type ChangeEvent, type FormEvent } from 'react';
import Icon from '../ui/Icon';
import Alert from '../ui/Alert';
import MoneyInput from '../ui/MoneyInput';
import { fileApi } from '../../services/fileApi';
import type { Employee } from '../../types/accounts';
import {
  CONTRACT_TYPES, employmentGroupLabels, grossPayFormula, type EmploymentGroup, contractTypeLabel, isIndefiniteContract, salaryTypeLabels,
  type ContractDetail, type CreateContractInput, type UpdateContractInput,
} from '../../types/contract';
import { formatVnd } from '../../utils/format';

const MAX_FILE_BYTES = 10 * 1024 * 1024;
const ACCEPTED_FILES = '.pdf,.png,.jpg,.jpeg';
const MAX_PROBATION_DAYS = 180;
const STANDARD_PROBATION_DAYS = 60;

function isProbationType(type: string) {
  return ['hợp đồng thử việc', 'probation'].includes(type.toLowerCase());
}

function inclusiveDaysBetween(from: string, to: string): number | null {
  if (!from || !to || to < from) return null;
  const start = Date.parse(`${from}T00:00:00Z`);
  const end = Date.parse(`${to}T00:00:00Z`);
  if (Number.isNaN(start) || Number.isNaN(end)) return null;
  return Math.round((end - start) / 86_400_000) + 1;
}

type Props =
  | { mode: 'create'; employees: Employee[]; contract?: undefined; onSave: (value: CreateContractInput) => Promise<string | null>; onBack: () => void }
  | { mode: 'edit'; contract: ContractDetail; employees?: undefined; onSave: (value: UpdateContractInput) => Promise<string | null>; onBack: () => void };

/** Create (task 21) and edit (task 23) form. Salary is only set at creation; later changes go through compensation settings. */
export default function ContractForm(props: Props) {
  const { mode, contract, onBack } = props;
  const isCreate = mode === 'create';
  const initialType = contract?.contractType || CONTRACT_TYPES[0];

  const [staffId, setStaffId] = useState('');
  const [contractCode, setContractCode] = useState(contract?.contractCode || '');
  const [employmentGroup, setEmploymentGroup] = useState<EmploymentGroup | null>(isCreate ? 'official' : contract.employmentGroup);
  const [contractType, setContractType] = useState(initialType);
  const [chosenSalaryType, setSalaryType] = useState<string | null>(null);
  const salaryType = contract?.salaryType ?? chosenSalaryType ?? (employmentGroup === 'part_time' ? 'daily' : 'monthly');
  const intern = employmentGroup === 'intern';
  const partTime = employmentGroup === 'part_time';
  const probation = isProbationType(contractType);
  const legacyProbation = !!contract && isProbationType(contract.contractType) && contract.probationPercent == null;
  const [percent, setPercent] = useState(String(contract?.probationPercent ?? 85));
  const probationPercent = probation && !legacyProbation ? Number(percent) : null;
  const [baseSalary, setBaseSalary] = useState<number | null>(null);
  const [standardWorkingDays, setStandardWorkingDays] = useState('');
  const [effectiveFrom, setEffectiveFrom] = useState(contract?.effectiveFrom || '');
  const [effectiveTo, setEffectiveTo] = useState(contract?.effectiveTo || '');
  const [status, setStatus] = useState(contract?.status || 'active');
  const [fileUrl, setFileUrl] = useState(contract?.fileUrl || '');
  const [uploading, setUploading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const indefinite = isIndefiniteContract(contractType);
  const probationDays = probation ? inclusiveDaysBetween(effectiveFrom, effectiveTo) : null;
  const typeOptions = CONTRACT_TYPES.includes(initialType as typeof CONTRACT_TYPES[number]) ? [...CONTRACT_TYPES] : [initialType, ...CONTRACT_TYPES];
  const activeEmployees = props.employees?.filter(e => e.status === 'active') || [];
  const referencePay = isCreate ? baseSalary : salaryType === 'daily' ? contract.dailyRate : contract.monthlySalary;
  const isDirty = isCreate
    ? employmentGroup !== 'official' || salaryType !== 'monthly' || !!(staffId || contractCode || baseSalary || effectiveFrom || effectiveTo || fileUrl)
    : percent !== String(contract.probationPercent ?? 85) || employmentGroup !== contract.employmentGroup || contractCode !== (contract.contractCode || '') || contractType !== contract.contractType || effectiveFrom !== contract.effectiveFrom
      || effectiveTo !== (contract.effectiveTo || '') || status !== contract.status || fileUrl !== (contract.fileUrl || '');

  function handleBack() {
    if (!isDirty || window.confirm('Bạn có thay đổi chưa lưu. Bạn có chắc muốn quay lại?')) onBack();
  }

  function changeType(value: string) {
    setContractType(value);
    if (isIndefiniteContract(value)) setEffectiveTo('');
  }

  async function uploadFile(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    if (!/\.(pdf|png|jpe?g)$/i.test(file.name) || file.size > MAX_FILE_BYTES) {
      setError('Tệp hợp đồng phải là PDF, PNG hoặc JPG và không quá 10 MB.');
      return;
    }
    setUploading(true); setError('');
    try { setFileUrl((await fileApi.upload(file)).url); }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Không tải được tệp hợp đồng.'); }
    finally { setUploading(false); }
  }

  function validate() {
    if (isCreate && !staffId) return 'Vui lòng chọn nhân viên.';
    if (!contractCode.trim()) return 'Số hợp đồng là bắt buộc.';
    if (!effectiveFrom) return 'Ngày bắt đầu hiệu lực là bắt buộc.';
    if (!indefinite && !effectiveTo) return 'Hợp đồng có thời hạn phải có ngày kết thúc.';
    if (effectiveTo && effectiveTo < effectiveFrom) return 'Ngày kết thúc phải sau hoặc bằng ngày bắt đầu.';
    if (intern && indefinite) return 'Thực tập sinh không áp dụng hợp đồng vô thời hạn; vui lòng chọn hợp đồng có thời hạn.';
    if (intern && probation) return 'Thực tập không lương không áp dụng hợp đồng thử việc.';
    if (partTime && probation) return 'Nhóm bán thời gian / chuyên gia / hợp tác chuyên môn không áp dụng hợp đồng thử việc.';
    if (probation && probationDays != null && probationDays > MAX_PROBATION_DAYS) {
      return `Thời hạn hợp đồng thử việc không được vượt quá ${MAX_PROBATION_DAYS} ngày theo Bộ luật Lao động.`;
    }
    if (probationPercent != null && (probationPercent < 85 || probationPercent > 100)) return 'Tỷ lệ thử việc từ 85% đến 100%.';
    if (isCreate && !intern && (!baseSalary || baseSalary <= 0)) return 'Mức lương cơ bản phải lớn hơn 0.';
    const days = Number(standardWorkingDays);
    if (isCreate && !intern && standardWorkingDays && (!(days > 0) || days > 31)) return 'Số ngày công chuẩn phải từ 1 đến 31.';
    return '';
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    if (saving || uploading) return;
    const invalid = validate();
    if (invalid) { setError(invalid); return; }
    setSaving(true); setError('');
    try {
      const common = { contractCode: contractCode.trim(), contractType, employmentGroup, probationPercent, effectiveFrom, effectiveTo: indefinite ? null : effectiveTo || null, fileUrl: fileUrl || null };
      const err = props.mode === 'create'
        ? await props.onSave({ ...common, staffId, salaryType: intern ? 'monthly' : salaryType, baseSalary: intern ? 0 : baseSalary!, standardWorkingDays: !intern && standardWorkingDays ? Number(standardWorkingDays) : null })
        : await props.onSave({ ...common, status });
      if (err) setError(err);
    } finally {
      setSaving(false);
    }
  }

  const busy = saving || uploading;
  return (
    <section className="account-form-page workspace-content-page">
      <button className="text-button back-button" type="button" onClick={handleBack}>
        <Icon name="arrow" size={18} /> {isCreate ? 'Danh sách hợp đồng' : 'Chi tiết hợp đồng'}
      </button>

      <div className="page-heading">
        <div>
          <span className="eyebrow">HỢP ĐỒNG LAO ĐỘNG</span>
          <h1>{isCreate ? 'Tạo hợp đồng' : 'Chỉnh sửa hợp đồng'}</h1>
          {!isCreate && <p className="muted">{`${contract.staffName} · ${contract.staffCode}`}</p>}
        </div>
      </div>
      <div className="workspace-section-body">

      <div className="form-layout">
        <form onSubmit={handleSubmit} className="panel account-form workspace-form-panel" aria-label={isCreate ? 'Tạo hợp đồng' : 'Chỉnh sửa hợp đồng'} noValidate>
          <div className="workspace-form-fields">
          <div className="panel-heading divided">
            <span className="section-number">01</span>
            <div><h2>Thông tin hợp đồng</h2><p>Người lao động, số hợp đồng, loại và thời hạn.</p></div>
          </div>
          <div className="form-section">
            <div className="form-grid" style={{ marginTop: 0 }}>
              <div>
                <label htmlFor="contract-staff">Nhân viên {isCreate && <span className="required">*</span>}</label>
                {isCreate ? (
                  <select id="contract-staff" value={staffId} required onChange={e => setStaffId(e.target.value)}>
                    <option value="">Chọn nhân viên</option>
                    {activeEmployees.map(e => <option key={e.id} value={e.id}>{e.code} — {e.name}</option>)}
                  </select>
                ) : (
                  <input id="contract-staff" readOnly value={`${contract.staffCode} — ${contract.staffName}`} />
                )}
              </div>
              <div>
                <label htmlFor="contract-code">Số hợp đồng <span className="required">*</span></label>
                <input id="contract-code" value={contractCode} required maxLength={30} placeholder="Ví dụ: 0925/HĐLĐ-VN" onChange={e => setContractCode(e.target.value)} />
              </div>
            </div>
            <div className="form-grid">
              <div>
                <label htmlFor="contract-type">Loại hợp đồng <span className="required">*</span></label>
                <select id="contract-type" value={contractType} onChange={e => changeType(e.target.value)}>
                  {typeOptions.map(t => (
                    <option
                      key={t}
                      value={t}
                      disabled={
                        (intern && (isProbationType(t) || isIndefiniteContract(t)))
                        || (partTime && isProbationType(t))
                      }
                    >
                      {contractTypeLabel(t)}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="contract-group">Nhóm nhân sự <span className="required">*</span></label>
                <select id="contract-group" required={isCreate} value={employmentGroup ?? ''} onChange={e => {
                    const nextGroup = (e.target.value || null) as EmploymentGroup | null;
                    setEmploymentGroup(nextGroup);
                    if (nextGroup === 'intern' && (probation || indefinite)) changeType('Hợp đồng xác định thời hạn');
                    else if (nextGroup === 'part_time' && probation) changeType('Hợp đồng xác định thời hạn');
                  }}>
                  {!isCreate && !contract.employmentGroup && <option value="">Chưa phân nhóm</option>}
                  {Object.entries(employmentGroupLabels).map(([code, label]) => <option key={code} value={code}>{label}</option>)}
                </select>
                <small className="directory-secondary">
                  {intern
                    ? 'Thực tập không hưởng lương; chỉ áp dụng hợp đồng có thời hạn.'
                    : employmentGroup === 'official' && !probation
                      ? 'Có đóng bảo hiểm và phí công đoàn; thuế TNCN mặc định theo biểu lũy tiến.'
                      : 'Không trừ bảo hiểm và phí công đoàn; thuế TNCN mặc định khấu trừ 10%.'}
                </small>
              </div>
              {!isCreate && (
                <div>
                  <label htmlFor="contract-status">Trạng thái <span className="required">*</span></label>
                  <select id="contract-status" value={status} onChange={e => setStatus(e.target.value)}>
                    <option value="active">Đang áp dụng</option>
                    <option value="inactive">Ngừng hiệu lực</option>
                  </select>
                </div>
              )}
            </div>
            <div className="form-grid">
              <div>
                <label htmlFor="contract-from">Hiệu lực từ <span className="required">*</span></label>
                <input id="contract-from" type="date" value={effectiveFrom} required onChange={e => setEffectiveFrom(e.target.value)} />
              </div>
              <div>
                <label htmlFor="contract-to">Hiệu lực đến {!indefinite && <span className="required">*</span>}</label>
                <input id="contract-to" type="date" value={indefinite ? '' : effectiveTo} min={effectiveFrom || undefined} disabled={indefinite} onChange={e => setEffectiveTo(e.target.value)} />
                {indefinite && <p className="field-hint">Hợp đồng vô thời hạn không có ngày kết thúc.</p>}
                {probation && probationDays != null && probationDays > STANDARD_PROBATION_DAYS && probationDays <= MAX_PROBATION_DAYS && (
                  <p className="field-hint text-amber-700">
                    Thời gian thử việc là {probationDays} ngày. Theo Điều 25 BLLĐ 2019, thử việc thông thường tối đa {STANDARD_PROBATION_DAYS} ngày (tối đa {MAX_PROBATION_DAYS} ngày đối với chức danh quản lý doanh nghiệp).
                  </p>
                )}
              </div>
            </div>
          </div>

          <div className="panel-heading divided">
            <span className="section-number">02</span>
            <div><h2>Mức lương thỏa thuận</h2><p>{intern ? 'Thực tập không hưởng lương.' : probationPercent ? 'Nhập mức lương 100% của vị trí trước khi áp dụng tỷ lệ thử việc.' : isCreate ? 'Mức lương cơ bản ghi trên hợp đồng.' : 'Điều chỉnh lương do Kế toán thực hiện ở màn Đãi ngộ hợp đồng.'}</p></div>
          </div>
          <div className="form-section">
            {intern ? (
              <p className="rounded-lg bg-teal-50 p-3 text-teal-900">Vẫn được xếp lịch, chấm công và xin nghỉ. Không tính lương, tiền trực, thủ thuật, phụ cấp hoặc phát hành phiếu lương cho thời gian thực tập.</p>
            ) : isCreate ? (
              <div className="form-grid" style={{ marginTop: 0 }}>
                <div>
                  <label htmlFor="contract-salary-type">Kiểu lương <span className="required">*</span></label>
                  <select id="contract-salary-type" value={salaryType} onChange={e => setSalaryType(e.target.value)}>
                    <option value="monthly">{salaryTypeLabels.monthly}</option>
                    <option value="daily">{salaryTypeLabels.daily}</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="contract-base-salary">{salaryType === 'daily' ? 'Tiền công thỏa thuận / ngày' : 'Lương cơ bản / tháng'} <span className="required">*</span></label>
                  <MoneyInput id="contract-base-salary" value={baseSalary} onChange={value => {
                    // Changing the group must not reinterpret an amount already entered.
                    if (value != null) setSalaryType(salaryType);
                    setBaseSalary(value);
                  }} placeholder={salaryType === 'daily' ? 'Ví dụ: 900.000' : 'Ví dụ: 4.718.700'} />
                </div>
                <div>
                  <label htmlFor="contract-standard-days">Ngày công chuẩn</label>
                  <input id="contract-standard-days" type="number" min={1} max={31} step="0.5" value={standardWorkingDays} placeholder="Theo cấu hình (mặc định 26)" onChange={e => setStandardWorkingDays(e.target.value)} />
                </div>
              </div>
            ) : (
              <div className="form-grid" style={{ marginTop: 0 }}>
                <div>
                  <label htmlFor="contract-salary-readonly">Kiểu lương</label>
                  <input id="contract-salary-readonly" readOnly value={salaryTypeLabels[contract.salaryType] || contract.salaryType} />
                </div>
                <div>
                  <label htmlFor="contract-amount-readonly">Mức lương hiện tại</label>
                  <input id="contract-amount-readonly" readOnly value={contract.salaryType === 'daily' ? `${formatVnd(contract.dailyRate)} / ngày` : `${formatVnd(contract.monthlySalary)} / tháng`} />
                </div>
              </div>
            )}
            {probation && !intern && (legacyProbation ? (
              <p className="field-hint">Hợp đồng cũ dùng mức lương đã thỏa thuận, giữ nguyên số tiền đã nhập.</p>
            ) : (
              <div className="form-grid">
                <div>
                  <label htmlFor="contract-probation-percent">Tỷ lệ hưởng tổng thu nhập (%)</label>
                  <input id="contract-probation-percent" type="number" min={85} max={100} step="0.01" required value={percent} onChange={e => setPercent(e.target.value)} />
                </div>
                <div>
                  <label htmlFor="contract-probation-pay">Lương cơ bản thử việc / {salaryType === 'daily' ? 'ngày' : 'tháng'}</label>
                  <output id="contract-probation-pay" className="block font-bold text-teal-800">{referencePay && probationPercent ? formatVnd(referencePay * probationPercent / 100) : '—'}</output>
                  <small>Mức trên chỉ gồm tiền công. Tiền trực, thủ thuật, làm thêm và phụ cấp cũng áp dụng tỷ lệ thử việc.</small>
                </div>
              </div>
            ))}
            {!intern && <p className="field-hint">{grossPayFormula(salaryType, probationPercent)}</p>}
          </div>

          <div className="panel-heading divided">
            <span className="section-number">03</span>
            <div><h2>Bản scan hợp đồng</h2><p>Bản hợp đồng đã ký, định dạng PDF, PNG hoặc JPG, tối đa 10 MB.</p></div>
          </div>
          <div className="form-section">
            <div style={{ display: 'flex', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
              <label className="button" htmlFor="contract-file" style={{ margin: 0 }}>
                <Icon name="file" size={16} />{uploading ? 'Đang tải lên…' : fileUrl ? 'Thay tệp' : 'Chọn tệp'}
              </label>
              <input id="contract-file" type="file" accept={ACCEPTED_FILES} disabled={busy} onChange={uploadFile} style={{ display: 'none' }} />
              {fileUrl
                ? <><a href={fileUrl} target="_blank" rel="noreferrer">Xem tệp đã tải</a><button type="button" className="text-button" disabled={busy} onClick={() => setFileUrl('')}>Gỡ tệp</button></>
                : <span className="field-hint">Chưa có tệp</span>}
            </div>
            {error && <div style={{ marginTop: 20 }}><Alert variant="error">{error}</Alert></div>}
          </div>

          </div>
          <div className="form-actions">
            <button type="button" className="button" disabled={busy} onClick={handleBack}>Hủy</button>
            <button type="submit" className="button primary" disabled={busy}>
              <Icon name="check" size={18} />{saving ? 'Đang lưu…' : isCreate ? 'Tạo hợp đồng' : 'Lưu thay đổi'}
            </button>
          </div>
        </form>

        <aside className="form-guide">
          <span className="guide-icon"><Icon name="fileText" size={26} /></span>
          <h3>Quy tắc hợp đồng</h3>
          <ul>
            <li><strong>Số hợp đồng</strong> là duy nhất trong hệ thống.</li>
            <li>Mỗi nhân viên chỉ có <strong>một hợp đồng đang áp dụng</strong> tại một thời điểm; thời hạn không được chồng lấn.</li>
            <li>Hợp đồng <strong>vô thời hạn</strong> không có ngày kết thúc; các loại khác bắt buộc có.</li>
            <li><strong>Thực tập sinh</strong> chỉ dùng hợp đồng có thời hạn; <strong>thử việc</strong> chỉ áp dụng cho nhân viên chính thức và tối đa {MAX_PROBATION_DAYS} ngày.</li>
            <li>Hợp đồng đã dùng để tính kỳ lương đã khóa không được đổi ngày bắt đầu hoặc rút ngắn qua tháng đó.</li>
          </ul>
          <div className="guide-note">Bảo hiểm, thuế, phụ cấp và điều chỉnh lương được Kế toán cấu hình ở màn Đãi ngộ hợp đồng.</div>
        </aside>
      </div>
      </div>
    </section>
  );
}
