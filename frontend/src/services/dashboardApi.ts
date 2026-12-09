import { axiosClient } from './axiosClient';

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
};
