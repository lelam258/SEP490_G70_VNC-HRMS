import { axiosClient } from './axiosClient';
import type { ScheduleRow } from '../types/schedules';
import type { AttendanceList, AttendanceOptions, AuditEvent, ImportBatch, MonthlyAttendanceSummary, PageResult } from '../types/attendance';

export type ScheduleWeekStatus = { monday: string; closed: boolean; assignmentCount: number; publishDeadline: string };

export interface SiteStaffCount {
  siteId: string | null;
  name: string;
  staffCount: number;
}

export const dashboardApi = {
  /** Số nhân viên đang làm việc theo từng cơ sở. */
  siteStaff: async (): Promise<SiteStaffCount[]> => {
    const res = await axiosClient.get<SiteStaffCount[]>('/dashboard/site-staff');
    return res.data;
  },
  /** Các thao tác quản lý tài khoản gần nhất trong nhật ký hệ thống (chỉ Admin). */
  recentAccountChanges: async (pageSize = 5): Promise<AuditEvent[]> => {
    const res = await axiosClient.get<PageResult<AuditEvent>>('/audit-logs', { params: { module: 'accounts', page: 1, pageSize } });
    return res.data.items;
  },
  /** Trạng thái lịch của tuần chứa ngày truyền vào (công bố, số ca đã xếp, hạn công bố). */
  /** Các ca của tuần chứa ngày truyền vào. Với nhân viên, backend chỉ trả ca của chính họ trong tuần đã công bố. */
  mySchedule: async (date: string) => (await axiosClient.get<ScheduleRow[]>('/schedules', { params: { date } })).data,
  scheduleWeekStatus: async (date: string) => (await axiosClient.get<ScheduleWeekStatus>('/schedules/week-status', { params: { date } })).data,
  /** Bộ đếm trạng thái chấm công trong tháng (chỉ lấy 1 dòng để đọc counts/total). */
  attendanceCounts: async (month: string) => (await axiosClient.get<AttendanceList>('/attendance/records', { params: { month, page: 1, pageSize: 1 } })).data,
  /** Tổng hợp bảng công tháng (trạng thái chốt, hạn chốt, người chốt). */
  monthlyTimesheet: async (month: string) => (await axiosClient.get<MonthlyAttendanceSummary>(`/attendance/monthly-timesheets/${month}`)).data,
  /** Các đợt nhập chấm công mới nhất. */
  recentImports: async (pageSize = 5) => (await axiosClient.get<PageResult<ImportBatch>>('/attendance/imports', { params: { page: 1, pageSize } })).data.items,
  /** Danh sách cơ sở để hiển thị tên cơ sở của đợt nhập. */
  attendanceFacilities: async () => (await axiosClient.get<AttendanceOptions>('/attendance/options')).data.facilities,
};
