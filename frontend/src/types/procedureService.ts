import type { ProcedureSlipAuditItem } from './procedureSlip';

export type ProcedureExecutionMode = 'manual' | 'machine_optional' | 'machine_required';

export const EXECUTION_MODE_LABELS: Record<ProcedureExecutionMode, string> = {
  manual: 'Thủ công (không dùng máy)',
  machine_optional: 'Tùy chọn dùng máy',
  machine_required: 'Bắt buộc dùng máy',
};

export interface ProcedureServiceItem {
  serviceId: string;
  serviceCode: string;
  serviceName: string;
  category?: string | null;
  basePrice?: number | null;
  status: string;
  slipCount: number;
  activeRuleCount: number;
  executionMode?: ProcedureExecutionMode | string;
}

export interface ProcedureServiceSlipSummary {
  slipId: string;
  slipNumber: string;
  procedureDate: string;
  patientCode?: string | null;
  departmentName?: string | null;
  chargedAmount: number;
  directCost: number;
  isAfterHours: boolean;
  totalCommissionAmount: number;
  status: string;
}

export interface ProcedureServiceRuleSummary {
  ruleId: string;
  isDirectRule: boolean;
  positionName?: string | null;
  role: string;
  timeCondition: string;
  valueType: string;
  commissionValue: number;
  effectiveFrom: string;
  effectiveTo?: string | null;
  status: string;
}

export interface ProcedureServiceOverrideSummary {
  overrideId: string;
  staffId: string;
  staffCode: string;
  staffName: string;
  isDirectRule: boolean;
  role: string;
  timeCondition: string;
  valueType: string;
  commissionValue: number;
  effectiveFrom: string;
  effectiveTo?: string | null;
  status: string;
}

export interface ProcedureServiceDetail {
  serviceId: string;
  serviceCode: string;
  serviceName: string;
  category?: string | null;
  basePrice?: number | null;
  status: string;
  totalSlips: number;
  pendingSlips: number;
  hrCheckedSlips: number;
  verifiedSlips: number;
  rejectedSlips: number;
  totalChargedAmount: number;
  totalCommissionAmount: number;
  directRuleCount: number;
  activeDirectRuleCount: number;
  categoryRuleCount: number;
  overrideCount: number;
  recentSlips: ProcedureServiceSlipSummary[];
  commissionRules: ProcedureServiceRuleSummary[];
  staffOverrides: ProcedureServiceOverrideSummary[];
  auditHistory: ProcedureSlipAuditItem[];
  executionMode?: ProcedureExecutionMode | string;
}

export interface SaveProcedureServiceInput {
  code: string;
  name: string;
  category?: string | null;
  basePrice?: number | null;
  status?: string;
  executionMode?: ProcedureExecutionMode | string;
}

export interface ProcedureServiceFilter {
  q?: string;
  category?: string;
  status?: string;
  executionMode?: string;
}

export interface ProcedureServiceInactiveMatch {
  serviceCode: string;
  existingName: string;
  existingBasePrice?: number | null;
  importedBasePrice?: number | null;
}

export interface ProcedureServiceImportPreviewRow {
  rowNumber: number;
  serviceCode: string;
  serviceName: string;
  category?: string | null;
  basePrice?: number | null;
  executionMode: string;
  status: string;
  rowStatus: 'valid' | 'warning' | 'error';
  existsInDb: boolean;
  existingIsInactive: boolean;
  isNewCategory: boolean;
  errors: string[];
  warnings: string[];
}

export interface ProcedureServiceImportPreviewResponse {
  totalRows: number;
  validCount: number;
  warningCount: number;
  errorCount: number;
  existingCount: number;
  inactiveItems: ProcedureServiceInactiveMatch[];
  newCategories: string[];
  rows: ProcedureServiceImportPreviewRow[];
}

export interface ProcedureServiceImportConfirmResponse {
  createdCount: number;
  updatedCount: number;
  skippedCount: number;
  createdCategoriesCount: number;
  createdCategories: string[];
  reactivatedCount?: number;
}
