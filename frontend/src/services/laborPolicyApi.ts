import { axiosClient } from './axiosClient';
import type {
  DepartmentHazardLevel,
  EmployeeLaborPolicyOverviewDto,
  LaborPolicyDashboardDto,
  LeaveConflictPreviewDto,
  LeavePolicyRuleDto,
  PublicHolidayDto,
  SaveLeavePolicyRuleRequest,
  SavePublicHolidayRequest,
  SaveStaffLeaveLedgerRequest,
  StaffLeaveLedgerRowDto,
  StaffLeaveQuotaSummaryDto,
  UpdateLaborPolicyConfigRequest,
  LaborPolicyConfigDto,
} from '../types/laborPolicy';

export const laborPolicyApi = {
  getDashboard: async (year?: number): Promise<LaborPolicyDashboardDto> => {
    const res = await axiosClient.get<LaborPolicyDashboardDto>('/labor-policies/dashboard', {
      params: year ? { year } : undefined,
    });
    return res.data;
  },

  saveLeaveRuleVersion: async (input: SaveLeavePolicyRuleRequest): Promise<LeavePolicyRuleDto> => {
    const res = await axiosClient.post<LeavePolicyRuleDto>('/labor-policies/leave-rules', input);
    return res.data;
  },

  toggleLeaveRuleActive: async (ruleId: string, isActive: boolean): Promise<void> => {
    await axiosClient.patch(`/labor-policies/leave-rules/${ruleId}/status`, { isActive });
  },

  saveConfigVersion: async (input: UpdateLaborPolicyConfigRequest): Promise<LaborPolicyConfigDto> => {
    const res = await axiosClient.post<LaborPolicyConfigDto>('/labor-policies/configs', input);
    return res.data;
  },

  updateDepartmentHazard: async (
    departmentId: string,
    hazardLevel: DepartmentHazardLevel,
    notifyEmployees = false
  ): Promise<void> => {
    await axiosClient.patch(`/labor-policies/departments/${departmentId}/hazard-level`, {
      hazardLevel,
      notifyEmployees,
    });
  },

  addHoliday: async (input: SavePublicHolidayRequest): Promise<PublicHolidayDto> => {
    const res = await axiosClient.post<PublicHolidayDto>('/labor-policies/holidays', input);
    return res.data;
  },

  deleteHoliday: async (holidayId: string): Promise<void> => {
    await axiosClient.delete(`/labor-policies/holidays/${holidayId}`);
  },

  seedStandardHolidays: async (year: number): Promise<PublicHolidayDto[]> => {
    const res = await axiosClient.post<PublicHolidayDto[]>(
      `/labor-policies/holidays/seed-standard/${year}`
    );
    return res.data;
  },

  listStaffLedgers: async (year: number, search?: string): Promise<StaffLeaveLedgerRowDto[]> => {
    const res = await axiosClient.get<StaffLeaveLedgerRowDto[]>('/labor-policies/staff-ledgers', {
      params: { year, search: search?.trim() || undefined },
    });
    return res.data;
  },

  saveStaffLedger: async (
    staffId: string,
    input: SaveStaffLeaveLedgerRequest
  ): Promise<StaffLeaveLedgerRowDto> => {
    const res = await axiosClient.put<StaffLeaveLedgerRowDto>(
      `/labor-policies/staff-ledgers/${staffId}`,
      input
    );
    return res.data;
  },

  // Self-service endpoints for staff creating leave requests & viewing policies
  getMyPolicyOverview: async (year?: number): Promise<EmployeeLaborPolicyOverviewDto> => {
    const res = await axiosClient.get<EmployeeLaborPolicyOverviewDto>('/me/labor-policies', {
      params: year ? { year } : undefined,
    });
    return res.data;
  },

  getMyApplicableRules: async (asOfDate?: string): Promise<LeavePolicyRuleDto[]> => {
    const res = await axiosClient.get<LeavePolicyRuleDto[]>('/me/leave-requests/policy-rules', {
      params: asOfDate ? { asOfDate } : undefined,
    });
    return res.data;
  },

  getMyQuotaSummary: async (year?: number): Promise<StaffLeaveQuotaSummaryDto> => {
    const res = await axiosClient.get<StaffLeaveQuotaSummaryDto>('/me/leave-requests/quota-summary', {
      params: year ? { year } : undefined,
    });
    return res.data;
  },

  previewLeaveRequest: async (params: {
    leaveType: string;
    policyRuleId?: string;
    startDate: string;
    endDate: string;
    halfDaySession?: string;
    eventDate?: string;
    excludeRequestId?: string;
  }): Promise<LeaveConflictPreviewDto> => {
    const res = await axiosClient.get<LeaveConflictPreviewDto>('/me/leave-requests/preview-impact', {
      params,
    });
    return res.data;
  },
};
