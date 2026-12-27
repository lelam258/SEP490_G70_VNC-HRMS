export type ExcuseType = 'late' | 'early' | 'both';
export type ExcuseShiftSession = 'morning' | 'afternoon' | 'full_day';
export type ExcuseStatus = 'recorded' | 'invalidated';

export type AttendanceExcuseItem = {
  excuseId: string;
  staffId: string;
  staffCode: string;
  staffName: string;
  departmentId: string | null;
  departmentName: string | null;
  positionName: string | null;
  facilityId: string | null;
  facilityName: string | null;
  excuseDate: string;
  excuseType: ExcuseType | string;
  shiftSession: ExcuseShiftSession | string;
  reason: string;
  proofImageUrl: string;
  status: ExcuseStatus | string;
  monthlyUsedCount: number;
  monthlyLimit: number;
  remainingCountInMonth: number;
  attendanceRecordId: string | null;
  actualCheckIn: string | null;
  actualCheckOut: string | null;
  lateMinutes: number | null;
  earlyMinutes: number | null;
  reviewedByName: string | null;
  reviewedAt: string | null;
  reviewNote: string | null;
  createdAt: string;
};

export type MyAttendanceExcuseOverview = {
  month: string;
  today: string;
  monthlyLimit: number;
  usedCount: number;
  remainingCount: number;
  hasSubmittedToday: boolean;
  todayExcuseTypes: string[];
  payrollLocked: boolean;
  hasScheduleToday: boolean;
  todayScheduledShifts: string[];
  hasApprovedFullDayLeaveToday: boolean;
  items: AttendanceExcuseItem[];
};

export type AttendanceExcuseList = {
  month: string;
  monthlyLimit: number;
  total: number;
  page: number;
  pageSize: number;
  recordedCount: number;
  invalidatedCount: number;
  items: AttendanceExcuseItem[];
  canReviewMonth?: boolean;
  reviewLockReason?: string | null;
};

export type AttendanceExcuseFilterParams = {
  month?: string;
  facilityId?: string;
  departmentId?: string;
  staffId?: string;
  excuseType?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
};

export type CreateAttendanceExcusePayload = {
  excuseDate?: string;
  excuseType: ExcuseType;
  shiftSession: ExcuseShiftSession;
  reason: string;
  proofImage: File;
};

export const EXCUSE_TYPE_LABELS: Record<string, string> = {
  late: 'Đi muộn',
  early: 'Về sớm',
  both: 'Đi muộn & Về sớm',
};

export const EXCUSE_SESSION_LABELS: Record<string, string> = {
  morning: 'Ca sáng',
  afternoon: 'Ca chiều',
  full_day: 'Cả ngày',
};

export const EXCUSE_STATUS_LABELS: Record<string, string> = {
  recorded: 'Đã ghi nhận · Miễn phạt',
  invalidated: 'Không hợp lệ',
};
