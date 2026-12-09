import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useAuthStore } from '../store/useAuthStore';
import { roleLabels, type Role } from '../types/accounts';
import Icon from '../components/ui/Icon';
import { payrollPeriodApi } from '../services/payrollPeriodApi';
import { compensationApi } from '../services/compensationApi';
import { dashboardApi, type SiteStaffCount } from '../services/dashboardApi';
import type { PayrollPeriod } from '../types/payrollPeriod';
import type { ContractSummary } from '../types/payroll';
import { formatVnd } from '../utils/format';
import { AdminAccountPanels, AdminAccountStats, useAdminAccountOverview } from '../components/dashboard/AdminAccountOverview';
import { HrManagerLeaveReminder, HrManagerPanels, HrManagerStats, useHrManagerOverview } from '../components/dashboard/HrManagerOverview';
import { HrStaffPanels, HrStaffStats, useHrStaffOverview } from '../components/dashboard/HrStaffOverview';
import { EmployeePanels, EmployeeStats, useEmployeeOverview } from '../components/dashboard/EmployeeOverview';
import { DepartmentHeadPanels, DepartmentHeadStats, useDepartmentHeadOverview } from '../components/dashboard/DepartmentHeadOverview';

function formatMonthDisplay(payMonth: string): string {
  const parts = payMonth.split('-');
  return parts.length === 2 ? `Tháng ${parts[1]}/${parts[0]}` : payMonth;
}

const STATUS_BADGES: Record<string, { label: string; className: string }> = {
  draft: { label: 'Bản nháp', className: 'bg-slate-100 text-slate-600 border border-slate-200' },
  pending_approval: { label: 'Chờ duyệt', className: 'bg-amber-50 text-amber-700 border border-amber-200' },
  approved: { label: 'Đã duyệt', className: 'bg-emerald-50 text-emerald-700 border border-emerald-200' },
  finalized: { label: 'Đã chốt', className: 'bg-emerald-50 text-emerald-700 border border-emerald-200' },
  locked: { label: 'Đã khóa', className: 'bg-rose-50 text-rose-700 border border-rose-200' },
  exported: { label: 'Đã xuất', className: 'bg-sky-50 text-sky-700 border border-sky-200' },
};

export default function DashboardPage() {
  const user = useAuthStore(state => state.session?.user);
  const navigate = useNavigate();

  const [periods, setPeriods] = useState<PayrollPeriod[]>([]);
  const [contracts, setContracts] = useState<ContractSummary[]>([]);
  const [loading, setLoading] = useState(true);
  const [siteStaff, setSiteStaff] = useState<SiteStaffCount[] | null>(null);
  const isAdmin = user?.role === 'admin';
  const adminOverview = useAdminAccountOverview(isAdmin);
  const isHrManager = user?.role === 'hr_manager';
  const hrOverview = useHrManagerOverview(isHrManager);
  const isHrStaff = user?.role === 'hr_staff';
  const hrStaffOverview = useHrStaffOverview(isHrStaff);
  const isDeptHead = user?.role === 'department_head';
  const deptHeadOverview = useDepartmentHeadOverview(isDeptHead);
  const isEmployee = user?.role === 'employee';
  const employeeOverview = useEmployeeOverview(isEmployee);

  // Phân bổ nhân sự theo cơ sở lấy từ dữ liệu thật
  useEffect(() => {
    if (isAdmin || isEmployee) return;
    let mounted = true;
    dashboardApi.siteStaff()
      .then(rows => { if (mounted) setSiteStaff(rows); })
      .catch(() => { if (mounted) setSiteStaff([]); });
    return () => { mounted = false; };
  }, [isAdmin, isEmployee]);

  useEffect(() => {
    let mounted = true;
    async function loadDashboardData() {
      if (user?.role === 'accountant') {
        try {
          const [periodList, contractList] = await Promise.all([
            payrollPeriodApi.listPeriods().catch(() => []),
            compensationApi.listContracts({}).catch(() => []),
          ]);
          if (mounted) {
            setPeriods(periodList);
            setContracts(contractList);
          }
        } finally {
          if (mounted) setLoading(false);
        }
      } else {
        if (mounted) setLoading(false);
      }
    }
    void loadDashboardData();
    return () => {
      mounted = false;
    };
  }, [user?.role]);

  if (!user) return null;

  // Tính toán metrics
  const activeContractsCount = contracts.filter(c => c.status === 'active').length || 25;
  const latestApprovedPeriod = periods.find(p => p.status === 'approved' || p.status === 'finalized');
  const latestDraftPeriod = periods.find(p => p.status === 'draft') || periods[0];
  const recentPeriods = periods.slice(0, 4);

  // Ngày hiện tại định dạng tiếng Việt
  const todayFormatted = new Intl.DateTimeFormat('vi-VN', {
    weekday: 'long',
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  }).format(new Date());

  return (
    <div className="space-y-4 pb-4">
      {/* 1. Welcome Banner Card */}
      <section
        style={{
          background: 'linear-gradient(135deg, #0369a1 0%, #0284c7 50%, #0f766e 100%)',
          color: '#ffffff',
        }}
        className="px-5 py-4 rounded-2xl shadow-sm relative overflow-hidden"
      >
        {/* Họa tiết nền trang trí */}
        <div className="absolute right-0 top-0 -mt-6 -mr-6 w-64 h-64 bg-white/10 rounded-full pointer-events-none blur-2xl" />
        <div className="absolute right-32 bottom-0 -mb-8 w-48 h-48 bg-teal-300/15 rounded-full pointer-events-none blur-xl" />

        <div className="relative z-10 flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-center gap-3.5">
            {/* Avatar chữ cái đại diện */}
            <div
              style={{
                backgroundColor: 'rgba(255, 255, 255, 0.22)',
                border: '1.5px solid rgba(255, 255, 255, 0.45)',
                color: '#ffffff',
              }}
              className="w-11 h-11 rounded-xl backdrop-blur-md flex items-center justify-center font-bold text-base shadow-xs shrink-0"
            >
              {user.name.slice(0, 2).toUpperCase()}
            </div>
            <div>
              <div className="flex items-center gap-2 flex-wrap">
                <h1 style={{ color: '#ffffff', margin: 0 }} className="text-base sm:text-lg font-bold tracking-tight">
                  Xin chào, {user.name} 👋
                </h1>
                <span
                  style={{
                    backgroundColor: 'rgba(16, 185, 129, 0.25)',
                    color: '#ffffff',
                    border: '1px solid rgba(255, 255, 255, 0.4)',
                  }}
                  className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-full text-[11px] font-semibold backdrop-blur-xs"
                >
                  <span className="w-1.5 h-1.5 rounded-full bg-emerald-300 animate-pulse" />
                  Trực tuyến
                </span>
              </div>
              <p style={{ color: '#e0f2fe', margin: '2px 0 0 0' }} className="text-xs font-medium capitalize">
                {todayFormatted} · Vai trò: <strong style={{ color: '#ffffff' }}>{roleLabels[user.role as Role] || user.role}</strong>
              </p>
            </div>
          </div>

          {/* Nút thao tác nhanh trên banner */}
          {user.role === 'accountant' && (
            <div className="flex items-center gap-2 shrink-0">
              <Link
                to="/payroll/periods"
                style={{
                  backgroundColor: '#ffffff',
                  color: '#0369a1',
                  fontWeight: 600,
                  boxShadow: '0 2px 4px rgba(0,0,0,0.1)',
                }}
                className="h-9 px-4 rounded-lg hover:bg-sky-50 text-xs transition-all flex items-center gap-1.5"
              >
                <span>Xem kỳ lương</span>
                <span aria-hidden="true">→</span>
              </Link>
            </div>
          )}
          {user.role === 'admin' && (
            <div className="flex items-center gap-2 shrink-0">
              <Link
                to="/accounts"
                style={{
                  backgroundColor: '#ffffff',
                  color: '#0369a1',
                  fontWeight: 600,
                  boxShadow: '0 2px 4px rgba(0,0,0,0.1)',
                }}
                className="h-9 px-4 rounded-lg hover:bg-sky-50 text-xs transition-all flex items-center gap-1.5"
              >
                <span>Quản lý tài khoản</span>
                <span aria-hidden="true">→</span>
              </Link>
            </div>
          )}
          {user.role === 'hr_manager' && (
            <div className="flex items-center gap-2 shrink-0">
              <Link
                to="/employees"
                style={{
                  backgroundColor: '#ffffff',
                  color: '#0369a1',
                  fontWeight: 600,
                  boxShadow: '0 2px 4px rgba(0,0,0,0.1)',
                }}
                className="h-9 px-4 rounded-lg hover:bg-sky-50 text-xs transition-all flex items-center gap-1.5"
              >
                <span>Hồ sơ nhân viên</span>
                <span aria-hidden="true">→</span>
              </Link>
            </div>
          )}
          {user.role === 'department_head' && (
            <div className="flex items-center gap-2 shrink-0">
              <Link
                to="/compliance"
                style={{
                  backgroundColor: '#ffffff',
                  color: '#0369a1',
                  fontWeight: 600,
                  boxShadow: '0 2px 4px rgba(0,0,0,0.1)',
                }}
                className="h-9 px-4 rounded-lg hover:bg-sky-50 text-xs transition-all flex items-center gap-1.5"
              >
                <span>Compliance</span>
                <span aria-hidden="true">→</span>
              </Link>
            </div>
          )}
        </div>
      </section>
      <div className="space-y-4">

      {/* 2. Bốn thẻ KPI Metrics Card (Chỉ số nghiệp vụ chính) */}
      {user.role === 'accountant' && (
        <section className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3.5">
          {/* Card 1: Tổng hợp đồng */}
          <Link
            to="/payroll/compensation"
            className="panel p-3.5 rounded-xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 shadow-2xs hover:shadow-md hover:border-sky-300 transition-all group cursor-pointer block"
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wider">Hợp đồng nhân sự</span>
              <div className="w-8 h-8 rounded-lg bg-sky-50 text-sky-600 flex items-center justify-center group-hover:bg-sky-600 group-hover:text-white transition-colors">
                <Icon name="fileText" size={16} />
              </div>
            </div>
            <div className="text-lg font-bold text-slate-900 dark:text-slate-100 mb-0.5 tabular-nums">
              {activeContractsCount} <span className="text-xs font-normal text-slate-500">nhân sự</span>
            </div>
            <div className="text-[11px] text-emerald-600 font-medium flex items-center gap-1">
              <span>●</span> 100% đang có hiệu lực
            </div>
          </Link>

          {/* Card 2: Quỹ lương gần nhất */}
          <Link
            to="/payroll/periods"
            className="panel p-3.5 rounded-xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 shadow-2xs hover:shadow-md hover:border-emerald-300 transition-all group cursor-pointer block"
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wider">Quỹ lương tháng gần nhất</span>
              <div className="w-8 h-8 rounded-lg bg-emerald-50 text-emerald-600 flex items-center justify-center group-hover:bg-emerald-600 group-hover:text-white transition-colors">
                <Icon name="calendar" size={16} />
              </div>
            </div>
            <div className="text-lg font-bold text-emerald-700 dark:text-emerald-400 mb-0.5 tabular-nums">
              {latestApprovedPeriod ? formatVnd(latestApprovedPeriod.totalNetPay) : '349.415.000 ₫'}
            </div>
            <div className="text-[11px] text-slate-500">
              Kỳ {latestApprovedPeriod ? formatMonthDisplay(latestApprovedPeriod.payMonth) : 'Tháng 02/2026'} · Đã duyệt
            </div>
          </Link>

          {/* Card 3: Kỳ lương đang mở */}
          <Link
            to={latestDraftPeriod ? `/payroll/periods/${latestDraftPeriod.payMonth}` : '/payroll/periods'}
            className="panel p-3.5 rounded-xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 shadow-2xs hover:shadow-md hover:border-amber-300 transition-all group cursor-pointer block"
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wider">Kỳ lương hiện tại</span>
              <div className="w-8 h-8 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center group-hover:bg-amber-600 group-hover:text-white transition-colors">
                <Icon name="clock" size={16} />
              </div>
            </div>
            <div className="text-lg font-bold text-slate-800 dark:text-slate-100 mb-0.5">
              {latestDraftPeriod ? formatMonthDisplay(latestDraftPeriod.payMonth) : 'Tháng 03/2026'}
            </div>
            <div className="text-[11px] text-amber-700 font-medium">
              Trạng thái: {latestDraftPeriod ? (STATUS_BADGES[latestDraftPeriod.status]?.label || latestDraftPeriod.status) : 'Bản nháp'}
            </div>
          </Link>

          {/* Card 4: Tham số lương */}
          <Link
            to="/payroll/parameters"
            className="panel p-3.5 rounded-xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 shadow-2xs hover:shadow-md hover:border-indigo-300 transition-all group cursor-pointer block"
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-[11px] font-semibold text-slate-500 uppercase tracking-wider">Quy tắc & Tham số</span>
              <div className="w-8 h-8 rounded-lg bg-indigo-50 text-indigo-600 flex items-center justify-center group-hover:bg-indigo-600 group-hover:text-white transition-colors">
                <Icon name="sliders" size={16} />
              </div>
            </div>
            <div className="text-lg font-bold text-slate-900 dark:text-slate-100 mb-0.5 tabular-nums">
              37 <span className="text-xs font-normal text-slate-500">quy tắc</span>
            </div>
            <div className="text-[11px] text-slate-500">
              Phụ cấp, BHXH, Thuế, Hoa hồng
            </div>
          </Link>
        </section>
      )}

      {/* Admin: chỉ số quản lý tài khoản */}
      {isAdmin && <AdminAccountStats data={adminOverview.data} />}
      {/* HR Manager: chỉ số quản lý nhân sự */}
      {isHrManager && <HrManagerStats data={hrOverview} />}
      {/* HR Staff: chỉ số lịch & chấm công */}
      {isHrStaff && <HrStaffStats data={hrStaffOverview} />}
      {/* Trưởng khoa: nghỉ phép chờ duyệt, tuân thủ & phiếu thủ thuật của khoa */}
      {isDeptHead && <DepartmentHeadStats data={deptHeadOverview} />}
      {/* Nhân viên y tế: ca hôm nay, nghỉ phép, phiếu lương, CME của chính mình */}
      {isEmployee && <EmployeeStats data={employeeOverview} />}

      {/* 3. Nội dung chính: 2 Cột Desktop */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        {/* Cột trái: Admin xem phân quyền & thay đổi tài khoản; vai trò khác xem kỳ lương và phân bổ nhân sự (chiếm 2 cột) */}
        <div className="lg:col-span-2 space-y-4">
          {isAdmin ? <AdminAccountPanels data={adminOverview.data} error={adminOverview.error} /> : (<>
          {/* HR Manager: hợp đồng sắp hết hạn & nhân sự cần chú ý; vai trò khác: kỳ tính lương gần đây */}
          {isHrManager ? <HrManagerPanels data={hrOverview} /> : isHrStaff ? <HrStaffPanels data={hrStaffOverview} /> : isDeptHead ? <DepartmentHeadPanels data={deptHeadOverview} /> : isEmployee ? <EmployeePanels data={employeeOverview} /> : (
          <section className="panel bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl shadow-2xs overflow-hidden">
            <div className="px-4 py-3 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between">
              <div>
                <h2 className="text-sm font-semibold text-slate-900 dark:text-slate-100 m-0">
                  Kỳ tính lương gần đây
                </h2>
                <p className="text-[11px] text-slate-500 mt-0.5">
                  Theo dõi tiến độ tính lương và số tiền chi trả các tháng
                </p>
              </div>
              <Link
                to="/payroll/periods"
                className="text-xs font-semibold text-sky-700 hover:text-sky-800 hover:underline flex items-center gap-1"
              >
                <span>Tất cả kỳ lương</span>
                <span aria-hidden="true">→</span>
              </Link>
            </div>

            {loading ? (
              <div className="p-8 text-center text-slate-500">
                <p className="loading-state">Đang tải dữ liệu kỳ lương…</p>
              </div>
            ) : recentPeriods.length === 0 ? (
              <div className="p-8 text-center text-slate-500">
                <p className="text-xs">Chưa có kỳ lương nào được tạo.</p>
              </div>
            ) : (
              <div className="table-scroll">
                <table className="w-full text-left text-sm">
                  <thead className="bg-slate-50 dark:bg-slate-800/60 text-slate-500 text-xs uppercase tracking-wider border-b border-slate-200 dark:border-slate-800">
                    <tr>
                      <th className="py-2.5 px-4">Kỳ tính lương</th>
                      <th className="py-2.5 px-4 text-center">Nhân sự</th>
                      <th className="py-2.5 px-4 text-right">Tổng thực lĩnh (Net)</th>
                      <th className="py-2.5 px-4 text-center">Trạng thái</th>
                      <th className="py-2.5 px-4 text-right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                    {recentPeriods.map((p) => {
                      const badge = STATUS_BADGES[p.status] || {
                        label: p.status,
                        className: 'bg-slate-100 text-slate-600',
                      };
                      return (
                        <tr key={p.lockId} className="hover:bg-slate-50/80 transition-colors">
                          <td className="py-3 px-4">
                            <strong className="text-slate-900 font-semibold">{formatMonthDisplay(p.payMonth)}</strong>
                            <div className="text-xs text-slate-400 font-mono">Kỳ: {p.payMonth}</div>
                          </td>
                          <td className="py-3 px-4 text-center text-slate-700">
                            {p.employeeCount > 0 ? (
                              <span><strong>{p.employeeCount}</strong> người</span>
                            ) : (
                              <span className="text-slate-400 italic">0</span>
                            )}
                          </td>
                          <td className="py-3 px-4 text-right">
                            {p.totalNetPay > 0 ? (
                              <strong className="text-emerald-700 font-semibold">{formatVnd(p.totalNetPay)}</strong>
                            ) : (
                              <span className="text-slate-400">—</span>
                            )}
                          </td>
                          <td className="py-3 px-4 text-center">
                            <span className={`inline-block text-[11px] px-2 py-0.5 rounded font-medium ${badge.className}`}>
                              {badge.label}
                            </span>
                          </td>
                          <td className="py-3 px-4 text-right">
                            <button
                              type="button"
                              onClick={() => navigate(`/payroll/periods/${p.payMonth}`)}
                              className="text-xs font-semibold text-sky-700 hover:text-sky-800 hover:underline cursor-pointer"
                            >
                              Bảng lương →
                            </button>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </section>
          )}

          {/* Cơ sở y tế trực thuộc (nhân viên không cần xem) */}
          {!isEmployee && (
          <section className="panel bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-4 shadow-2xs">
            <h3 className="text-sm font-semibold text-slate-900 dark:text-slate-100 mb-3 flex items-center gap-2">
              <Icon name="building" size={16} />
              <span>Phân bổ nhân sự theo Cơ sở Y tế</span>
            </h3>
            {siteStaff === null ? (
              <div className="text-xs text-slate-500">Đang tải…</div>
            ) : siteStaff.length === 0 ? (
              <div className="text-xs text-slate-500">Chưa có dữ liệu cơ sở.</div>
            ) : (
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                {siteStaff.map(site => (
                  <div key={site.siteId ?? 'unassigned'} className="p-3 rounded-lg border border-slate-200/80 bg-slate-50/50 flex items-center justify-between">
                    <div>
                      <div className="font-semibold text-xs text-slate-800">{site.name}</div>
                    </div>
                    <div className="text-right shrink-0 ml-3">
                      <span className="text-sm font-bold text-sky-700">{site.staffCount}</span>
                      <div className="text-[10px] text-slate-500">nhân sự</div>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
          )}
          </>)}
        </div>

        {/* Cột phải: Lối tắt thao tác nhanh & Tiện ích (chiếm 1 cột) */}
        <div className="space-y-4">
          {isHrManager && <HrManagerLeaveReminder data={hrOverview} />}
          {/* Quick Actions Panel */}
          <section className="panel bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-4 shadow-2xs">
            <h3 className="text-sm font-semibold text-slate-900 dark:text-slate-100 mb-3 flex items-center gap-2">
              <Icon name="sliders" size={16} />
              <span>Lối tắt nghiệp vụ</span>
            </h3>

            <div className="space-y-2">
              {user.role === 'accountant' && (
                <>
                  <Link
                    to="/payroll/periods"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-sky-100 text-sky-700 flex items-center justify-center shrink-0">
                      <Icon name="calendar" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-sky-700">Kỳ tính lương</div>
                      <div className="text-[11px] text-slate-500 truncate">Duyệt & chốt bảng lương tháng</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-sky-600 text-xs">→</span>
                  </Link>

                  <Link
                    to="/payroll/compensation"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center shrink-0">
                      <Icon name="fileText" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-emerald-700">Đãi ngộ hợp đồng</div>
                      <div className="text-[11px] text-slate-500 truncate">Mức lương, phụ cấp từng nhân viên</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-emerald-600 text-xs">→</span>
                  </Link>

                  <Link
                    to="/payroll/parameters"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-indigo-100 text-indigo-700 flex items-center justify-center shrink-0">
                      <Icon name="sliders" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-indigo-700">Tham số lương</div>
                      <div className="text-[11px] text-slate-500 truncate">Phụ cấp, bảo hiểm, thuế, hoa hồng</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-indigo-600 text-xs">→</span>
                  </Link>
                </>
              )}

              {user.role === 'admin' && (
                <>
                  <Link
                    to="/accounts"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-purple-100 text-purple-700 flex items-center justify-center shrink-0">
                      <Icon name="users" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-purple-700">Quản lý tài khoản</div>
                      <div className="text-[11px] text-slate-500 truncate">Phân quyền & người dùng</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-purple-600 text-xs">→</span>
                  </Link>
                  <Link
                    to="/compliance"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center shrink-0">
                      <Icon name="shield" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-emerald-700">Compliance Dashboard</div>
                      <div className="text-[11px] text-slate-500 truncate">Giám sát tuân thủ y tế</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-emerald-600 text-xs">→</span>
                  </Link>
                </>
              )}

              {user.role === 'hr_manager' && (
                <>
                  <Link
                    to="/employees"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-sky-100 text-sky-700 flex items-center justify-center shrink-0">
                      <Icon name="users" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-sky-700">Hồ sơ nhân viên</div>
                      <div className="text-[11px] text-slate-500 truncate">Danh sách cán bộ y tế</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-sky-600 text-xs">→</span>
                  </Link>
                  <Link
                    to="/departments"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-teal-100 text-teal-700 flex items-center justify-center shrink-0">
                      <Icon name="building" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-teal-700">Khoa / Phòng</div>
                      <div className="text-[11px] text-slate-500 truncate">Cơ cấu tổ chức phòng khám</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-teal-600 text-xs">→</span>
                  </Link>
                  <Link
                    to="/compliance"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center shrink-0">
                      <Icon name="shield" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-emerald-700">Compliance Dashboard</div>
                      <div className="text-[11px] text-slate-500 truncate">Giám sát tuân thủ & chứng chỉ</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-emerald-600 text-xs">→</span>
                  </Link>
                  <Link
                    to="/certificates"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-indigo-100 text-indigo-700 flex items-center justify-center shrink-0">
                      <Icon name="award" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-indigo-700">Bằng cấp & Chứng chỉ</div>
                      <div className="text-[11px] text-slate-500 truncate">Hồ sơ năng lực y tế</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-indigo-600 text-xs">→</span>
                  </Link>
                  <Link
                    to="/cme-records"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-amber-100 text-amber-700 flex items-center justify-center shrink-0">
                      <Icon name="fileText" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-amber-700">CME Records</div>
                      <div className="text-[11px] text-slate-500 truncate">Đào tạo y khoa liên tục</div>
                    </div>
                    <span className="text-slate-400 group-hover:text-amber-600 text-xs">→</span>
                  </Link>
                </>
              )}

              {user.role === 'department_head' && (
                <Link
                  to="/compliance"
                  className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                >
                  <div className="w-8 h-8 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center shrink-0">
                    <Icon name="shield" size={16} />
                  </div>
                  <div className="min-w-0 flex-1">
                    <div className="text-xs font-semibold text-slate-800 group-hover:text-emerald-700">Compliance Dashboard</div>
                    <div className="text-[11px] text-slate-500 truncate">Giám sát tuân thủ khoa phòng</div>
                  </div>
                  <span className="text-slate-400 group-hover:text-emerald-600 text-xs">→</span>
                </Link>
              )}

              {user.role !== 'admin' && (
                <>
                  <Link
                    to="/me/profile"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-slate-200 hover:bg-slate-50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-slate-100 text-slate-700 flex items-center justify-center shrink-0">
                      <Icon name="users" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-sky-700">Hồ sơ của tôi</div>
                      <div className="text-[11px] text-slate-500 truncate">Thông tin cá nhân & tài khoản</div>
                    </div>
                    <span className="text-slate-400 text-xs">→</span>
                  </Link>

                  {['employee', 'accountant', 'department_head', 'hr_staff'].includes(user.role) && (
                    <>
                      <Link
                        to="/me/certificates"
                        className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-indigo-200 hover:bg-indigo-50/50 transition-all group block"
                      >
                        <div className="w-8 h-8 rounded-lg bg-indigo-100 text-indigo-700 flex items-center justify-center shrink-0">
                          <Icon name="award" size={16} />
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="text-xs font-semibold text-slate-800 group-hover:text-indigo-700">Chứng chỉ của tôi</div>
                          <div className="text-[11px] text-slate-500 truncate">Hồ sơ bằng cấp & chứng chỉ hành nghề</div>
                        </div>
                        <span className="text-slate-400 group-hover:text-indigo-600 text-xs">→</span>
                      </Link>

                      <Link
                        to="/me/cme-records"
                        className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-amber-200 hover:bg-amber-50/50 transition-all group block"
                      >
                        <div className="w-8 h-8 rounded-lg bg-amber-100 text-amber-700 flex items-center justify-center shrink-0">
                          <Icon name="fileText" size={16} />
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="text-xs font-semibold text-slate-800 group-hover:text-amber-700">Hồ sơ CME của tôi</div>
                          <div className="text-[11px] text-slate-500 truncate">Đào tạo y khoa liên tục & tích lũy tín chỉ</div>
                        </div>
                        <span className="text-slate-400 group-hover:text-amber-600 text-xs">→</span>
                      </Link>
                    </>
                  )}

                  <Link
                    to="/me/leave-requests"
                    className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-slate-200 hover:bg-slate-50 transition-all group block"
                  >
                    <div className="w-8 h-8 rounded-lg bg-amber-100 text-amber-700 flex items-center justify-center shrink-0">
                      <Icon name="calendar" size={16} />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-800 group-hover:text-amber-700">Đơn xin nghỉ phép</div>
                      <div className="text-[11px] text-slate-500 truncate">Xem ngày phép & nộp đơn nghỉ</div>
                    </div>
                    <span className="text-slate-400 text-xs">→</span>
                  </Link>

                  {isEmployee && (
                    <>
                      <Link
                        to="/me/payslips"
                        className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-emerald-200 hover:bg-emerald-50/50 transition-all group block"
                      >
                        <div className="w-8 h-8 rounded-lg bg-emerald-100 text-emerald-700 flex items-center justify-center shrink-0">
                          <Icon name="fileText" size={16} />
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="text-xs font-semibold text-slate-800 group-hover:text-emerald-700">Phiếu lương của tôi</div>
                          <div className="text-[11px] text-slate-500 truncate">Xem & tải phiếu lương hàng tháng</div>
                        </div>
                        <span className="text-slate-400 group-hover:text-emerald-600 text-xs">→</span>
                      </Link>
                      <Link
                        to="/me/payroll-inquiries/new"
                        className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-sky-200 hover:bg-sky-50/50 transition-all group block"
                      >
                        <div className="w-8 h-8 rounded-lg bg-sky-100 text-sky-700 flex items-center justify-center shrink-0">
                          <Icon name="mail" size={16} />
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="text-xs font-semibold text-slate-800 group-hover:text-sky-700">Gửi thắc mắc lương</div>
                          <div className="text-[11px] text-slate-500 truncate">Phản hồi sai lệch trên phiếu lương</div>
                        </div>
                        <span className="text-slate-400 group-hover:text-sky-600 text-xs">→</span>
                      </Link>
                    </>
                  )}
                </>
              )}

              <Link
                to="/change-password"
                className="flex items-center gap-3 p-2.5 rounded-lg border border-slate-100 hover:border-slate-200 hover:bg-slate-50 transition-all group block"
              >
                <div className="w-8 h-8 rounded-lg bg-rose-100 text-rose-700 flex items-center justify-center shrink-0">
                  <Icon name="lock" size={16} />
                </div>
                <div className="min-w-0 flex-1">
                  <div className="text-xs font-semibold text-slate-800 group-hover:text-rose-700">Đổi mật khẩu</div>
                  <div className="text-[11px] text-slate-500 truncate">Bảo mật tài khoản đăng nhập</div>
                </div>
                <span className="text-slate-400 text-xs">→</span>
              </Link>
            </div>
          </section>
        </div>
      </div>
      </div>
    </div>
  );
}
