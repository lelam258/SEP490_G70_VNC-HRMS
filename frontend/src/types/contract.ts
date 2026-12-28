export const employmentGroupLabels = {
  official: 'Nhân viên chính thức',
  part_time: 'Bán thời gian / Chuyên gia / Hợp tác chuyên môn',
  intern: 'Thực tập sinh',
} as const;

export type EmploymentGroup = keyof typeof employmentGroupLabels;
export function employmentGroupLabel(group: EmploymentGroup | null) {
  return group ? employmentGroupLabels[group] : 'Chưa phân nhóm';
}

export type ContractDisplayStatus = 'active' | 'expiring' | 'expired' | 'upcoming' | 'inactive';

/** One row of the contract list. Intentionally carries no salary amounts. */
export interface ContractListItem {
  contractId: string;
  contractCode: string | null;
  staffId: string;
  staffCode: string;
  staffName: string;
  departmentId: string | null;
  departmentName: string | null;
  positionName: string | null;
  siteName: string | null;
  contractType: string;
  employmentGroup: EmploymentGroup | null;
  salaryType: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  status: string;
  fileUrl: string | null;
  displayStatus: ContractDisplayStatus;
}

export interface ContractDetail {
  probationPercent: number | null;
  contractId: string;
  contractCode: string | null;
  staffId: string;
  staffCode: string;
  staffName: string;
  staffEmail: string | null;
  departmentName: string | null;
  positionName: string | null;
  siteName: string | null;
  contractType: string;
  employmentGroup: EmploymentGroup | null;
  salaryType: string;
  dailyRate: number;
  monthlySalary: number | null;
  standardWorkingDays: number | null;
  isInsuranceEligible: boolean;
  insuranceSalaryBasis: number | null;
  taxMethod: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  status: string;
  fileUrl: string | null;
  createdAt: string;
  updatedAt: string;
  displayStatus: ContractDisplayStatus;
}

export interface CreateContractInput {
  probationPercent?: number | null;
  staffId: string;
  contractCode: string;
  contractType: string;
  employmentGroup: EmploymentGroup | null;
  salaryType: string;
  baseSalary: number;
  standardWorkingDays: number | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  fileUrl: string | null;
}

export interface UpdateContractInput {
  probationPercent?: number | null;
  contractCode: string;
  contractType: string;
  employmentGroup: EmploymentGroup | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  status: string;
  fileUrl: string | null;
}

export const CONTRACT_TYPES = [
  'Hợp đồng không xác định thời hạn',
  'Hợp đồng xác định thời hạn',
  'Hợp đồng thử việc',
] as const;

/**
 * Tên hiển thị của loại hợp đồng. Giá trị lưu trong DB giữ nguyên
 * ("Hợp đồng không xác định thời hạn" / "Hợp đồng xác định thời hạn ..."), chỉ đổi cách gọi trên giao diện.
 */
export function contractTypeLabel(contractType: string | null | undefined): string {
  if (!contractType) return '';
  if (/^Hợp đồng không xác định thời hạn/i.test(contractType)) return contractType.replace(/^Hợp đồng không xác định thời hạn/i, 'Hợp đồng vô thời hạn');
  if (/^Hợp đồng xác định thời hạn/i.test(contractType)) return contractType.replace(/^Hợp đồng xác định thời hạn/i, 'Hợp đồng có thời hạn');
  return contractType;
}

export function isIndefiniteContract(contractType: string) {
  return contractType.toLowerCase().includes('không xác định');
}

export const contractStatusLabels: Record<ContractDisplayStatus, string> = {
  active: 'Đang hiệu lực',
  expiring: 'Sắp hết hạn',
  expired: 'Hết hạn',
  upcoming: 'Chưa hiệu lực',
  inactive: 'Ngừng hiệu lực',
};

export function grossPayFormula(salaryType: string, percent?: number | null) {
  const rate = salaryType === 'daily' ? 'Đơn giá ngày thỏa thuận' : '(Lương tháng ÷ ngày công chuẩn)';
  const income = `${rate} × số công hưởng lương + tiền thủ thuật + tiền trực + OT + phụ cấp đã gán`;
  return percent ? `Gross = (${income}) × ${percent}%.` : `Gross = ${income}.`;
}

export const salaryTypeLabels: Record<string, string> = {
  daily: 'Theo ngày',
  monthly: 'Theo tháng',
};
