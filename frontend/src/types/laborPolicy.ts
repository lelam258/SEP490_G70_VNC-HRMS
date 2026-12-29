export type LeavePayerType = 'employer' | 'social_insurance' | 'unpaid';
export type LeaveCountingMode = 'working_days' | 'calendar_days';
export type DepartmentHazardLevel = 'normal_12' | 'hazardous_14' | 'special_16';
export type HalfDaySession = 'full' | 'morning' | 'afternoon';
export type ApplicableGender = 'all' | 'male' | 'female';

export interface LeavePolicyRuleDto {
  ruleId: string;
  leaveTypeCode: string;
  leaveTypeName: string;
  subCode: string;
  name: string;
  description: string | null;
  payerType: LeavePayerType;
  benefitRatePercent: number;
  maxDaysPerRequest: number | null;
  maxDaysPerYear: number | null;
  applicableGender: ApplicableGender;
  countingMode: LeaveCountingMode;
  allowHalfDay: boolean;
  requireAttachment: boolean;
  claimWindowDays: number | null;
  allowRetroactiveDays: number;
  eventDateLabel: string | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  legalReference: string | null;
  displayOrder: number;
  isActive: boolean;
}

export interface SaveLeavePolicyRuleRequest {
  leaveTypeCode: string;
  subCode: string;
  name: string;
  description?: string | null;
  payerType: LeavePayerType;
  benefitRatePercent: number;
  maxDaysPerRequest?: number | null;
  maxDaysPerYear?: number | null;
  applicableGender?: ApplicableGender;
  countingMode: LeaveCountingMode;
  allowHalfDay: boolean;
  requireAttachment: boolean;
  claimWindowDays?: number | null;
  allowRetroactiveDays: number;
  eventDateLabel?: string | null;
  effectiveFrom: string;
  legalReference?: string | null;
  displayOrder?: number;
  isActive?: boolean;
  isCreate?: boolean;
  notifyEmployees?: boolean;
}

export interface LaborPolicyConfigDto {
  configId: string;
  category: 'annual_quota' | 'overtime' | 'working_hours' | 'social_insurance';
  policyKey: string;
  displayName: string;
  description: string | null;
  numericValue: number;
  unit: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  legalReference: string | null;
  isActive: boolean;
}

export interface UpdateLaborPolicyConfigRequest {
  policyKey: string;
  displayName: string;
  description?: string | null;
  numericValue: number;
  unit: string;
  category: string;
  effectiveFrom: string;
  legalReference?: string | null;
  notifyEmployees?: boolean;
}

export interface PublicHolidayDto {
  holidayId: string;
  holidayDate: string;
  year: number;
  name: string;
  isCompensatoryDay: boolean;
  note: string | null;
  isActive: boolean;
}

export interface SavePublicHolidayRequest {
  holidayDate: string;
  name: string;
  isCompensatoryDay: boolean;
  note?: string | null;
  notifyEmployees?: boolean;
}

export interface DepartmentHazardDto {
  departmentId: string;
  deptCode: string;
  name: string;
  hazardLevel: DepartmentHazardLevel;
  status: string;
}

export interface StaffLeaveQuotaSummaryDto {
  staffId: string;
  staffCode: string;
  fullName: string;
  departmentName: string | null;
  year: number;
  hazardLevel: DepartmentHazardLevel;
  baseAnnualDays: number;
  proratedBaseDays: number;
  seniorityYears: number;
  seniorityBonusDays: number;
  carryOverDays: number;
  manualAdjustmentDays: number;
  totalEntitlementDays: number;
  usedApprovedDays: number;
  pendingDays: number;
  remainingDays: number;
  monthlyOvertimeHours: number;
  monthlyOvertimeCapHours: number;
  yearlyOvertimeHours: number;
  yearlyOvertimeCapHours: number;
}

export interface LeaveConflictPreviewDto {
  includesUnpaidInternship: boolean;
  calculatedDays: number;
  countingMode: LeaveCountingMode;
  excludedSundays: number;
  excludedHolidays: string[];
  payerType: LeavePayerType;
  benefitRatePercent: number;
  requireAttachment: boolean;
  quotaExceeded: boolean;
  quotaWarning: string | null;
  conflictingShifts: { date: string; shiftName: string; facilityName: string }[];
  conflictingProcedures: { slipNumber: string; procedureDate: string; serviceName: string; role: string }[];
}

export interface StaffLeaveLedgerRowDto {
  staffId: string;
  staffCode: string;
  fullName: string;
  departmentName: string | null;
  departmentHazardLevel: DepartmentHazardLevel;
  year: number;
  hazardLevelOverride: DepartmentHazardLevel | null;
  effectiveHazardLevel: DepartmentHazardLevel;
  carryOverDays: number;
  manualAdjustmentDays: number;
  totalEntitlementDays: number;
  usedApprovedDays: number;
  pendingDays: number;
  remainingDays: number;
  note: string | null;
}

export interface SaveStaffLeaveLedgerRequest {
  year: number;
  hazardLevelOverride?: DepartmentHazardLevel | null;
  carryOverDays: number;
  manualAdjustmentDays: number;
  note?: string | null;
}

export interface LaborPolicyDashboardDto {
  activeLeaveRules: LeavePolicyRuleDto[];
  historicalLeaveRules: LeavePolicyRuleDto[];
  activeConfigs: LaborPolicyConfigDto[];
  historicalConfigs: LaborPolicyConfigDto[];
  holidays: PublicHolidayDto[];
  departments: DepartmentHazardDto[];
}

export interface PolicyChangeNoticeDto {
  itemType: 'leave_rule' | 'config' | string;
  key: string;
  title: string;
  summary: string;
  effectiveFrom: string;
  legalReference: string | null;
  isUpcoming: boolean;
  targetTab: 'leave_rules' | 'annual_quota' | 'overtime_bhxh' | 'holidays' | string;
}

export interface EmployeeLaborPolicyOverviewDto {
  year: number;
  quotaSummary: StaffLeaveQuotaSummaryDto | null;
  leaveRules: LeavePolicyRuleDto[];
  configs: LaborPolicyConfigDto[];
  holidays: PublicHolidayDto[];
  recentChanges: PolicyChangeNoticeDto[];
}
