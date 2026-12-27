import { axiosClient } from './axiosClient';
import type {
  AttendanceExcuseFilterParams,
  AttendanceExcuseItem,
  AttendanceExcuseList,
  CreateAttendanceExcusePayload,
  MyAttendanceExcuseOverview,
} from '../types/attendanceExcuse';

/** Resolve a backend static path (e.g. /uploads/...) against VITE_API_BASE_URL when running cross-origin. */
export function resolveUploadUrl(path?: string | null): string {
  if (!path) return '';
  if (/^https?:\/\//i.test(path) || path.startsWith('data:') || path.startsWith('blob:')) {
    return path;
  }
  const apiBase = (import.meta.env.VITE_API_BASE_URL || '/api').replace(/\/+$/, '');
  const originBase = apiBase.endsWith('/api') ? apiBase.slice(0, -4) : apiBase;
  if (!originBase || originBase === '/') {
    return path.startsWith('/') ? path : `/${path}`;
  }
  return `${originBase}${path.startsWith('/') ? path : `/${path}`}`;
}

export const attendanceExcuseApi = {
  async getMyOverview(month?: string) {
    const params = month ? { month } : undefined;
    return (await axiosClient.get<MyAttendanceExcuseOverview>('/me/attendance-excuses', { params })).data;
  },

  async createMyExcuse(payload: CreateAttendanceExcusePayload) {
    const form = new FormData();
    if (payload.excuseDate) form.append('excuseDate', payload.excuseDate);
    form.append('excuseType', payload.excuseType);
    form.append('shiftSession', payload.shiftSession);
    form.append('reason', payload.reason);
    form.append('proofImage', payload.proofImage);
    return (
      await axiosClient.post<AttendanceExcuseItem>('/me/attendance-excuses', form, {
        headers: { 'Content-Type': undefined },
        timeout: 60_000,
      })
    ).data;
  },

  async listAll(params: AttendanceExcuseFilterParams) {
    const cleanParams = Object.fromEntries(
      Object.entries(params).filter(([, value]) => value !== undefined && value !== null && value !== '')
    );
    return (await axiosClient.get<AttendanceExcuseList>('/attendance/excuses', { params: cleanParams })).data;
  },

  async review(excuseId: string, action: 'invalidate' | 'restore', note?: string) {
    return (
      await axiosClient.patch<AttendanceExcuseItem>(`/attendance/excuses/${excuseId}/review`, {
        action,
        note: note?.trim() || null,
      })
    ).data;
  },
};
