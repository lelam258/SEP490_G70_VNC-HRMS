export type ScheduleRow = {
  assignment: {
    id: string; staffId: string; coverageId: string; date: string; shift: string;
    cancelled: boolean; patientConfirmed: boolean; actualEndAt: string | null;
    reason?: string; transferConsent?: string | null;
    isTemporaryFromAttendance?: boolean;
  };
  published: boolean; fullName: string; facility: string; facilityId: string; departmentId?: string; coverage: string;
  start: string; end: string; dutyCredit: boolean;
  /** Nhân viên có đơn nghỉ phép đã duyệt trùng ngày/ca. */
  onLeave?: boolean;
  /** Nhân viên đã có dữ liệu chấm công cho ca làm việc này. */
  attended?: boolean;
  /** Bản ghi chấm công của ca này đã được xác nhận (confirmed). */
  attendanceConfirmed?: boolean;
  version?: string;
};

export type ScheduleOption = { id: string; name: string; departmentId?: string; facilityId?: string; status?: string };
export type ScheduleOptions = {
  facilities: ScheduleOption[];
  coverage: ScheduleOption[];
  departments: (ScheduleOption & { facilityIds: string[] })[];
  staff: { id: string; fullName: string; departmentId: string | null; facilityId: string | null; dateJoined?: string; dateLeft?: string | null }[];
};
export type ScheduleWeekStatus = {
  monday: string; closed: boolean; assignmentCount: number; isCorrection: boolean;
  serverNow: string; planningStartsAt: string; publishDeadline: string; correctionEndsAt: string;
};
export type ScheduleDraft = { staffId: string; facilityId: string; date: string; shift: string; reason: string; transferConsent: string; mode: 'week' | 'day' | 'edit'; monday: string; days: number[]; shifts: string[] };

export type ScheduleAvailabilityLeave = {
  startDate: string;
  endDate: string;
  halfDaySession?: 'full' | 'morning' | 'afternoon' | string | null;
  leaveType?: string | null;
};

export type ScheduleAvailability = {
  staffId: string; monday: string;
  assignments: { id: string; date: string; shift: string; facilityId: string; facility: string }[];
  leave: ScheduleAvailabilityLeave[];
  pendingLeave?: ScheduleAvailabilityLeave[];
};
