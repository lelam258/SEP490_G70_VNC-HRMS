import type { PayslipDetail } from './payrollPeriod';

export interface MyPayslipSummary {
  payslipId: string;
  payMonth: string;
  finalizedAt: string | null;
  workDays: number;
  basePay: number;
  allowanceTotal: number;
  commissionTotal: number;
  grossPay: number;
  totalDeductions: number;
  netPay: number;
  /** Kỳ đã phát hành nhưng chưa chốt: nhân viên còn được gửi thắc mắc. */
  inquiryOpen: boolean;
}

export type MyPayslipAvailability = 'available' | 'not_finalized' | 'not_found' | 'unpaid_intern';

export interface MyPayslipMonthLookup {
  payMonth: string;
  availability: MyPayslipAvailability;
  message: string | null;
  payslip: PayslipDetail | null;
}
