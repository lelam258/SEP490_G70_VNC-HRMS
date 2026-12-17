import { useEffect, useState, type ComponentProps, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import Icon from '../ui/Icon';
import { accountApi } from '../../services/accountApi';
import { dashboardApi } from '../../services/dashboardApi';
import { roleLabels, roles, type Account, type Employee } from '../../types/accounts';
import type { AuditEvent } from '../../types/attendance';
import { attendanceLabel, instant } from '../../utils/attendance';

type OverviewData = { accounts: Account[]; employees: Employee[]; changes: AuditEvent[] };
type IconName = ComponentProps<typeof Icon>['name'];

const toneClasses = {
  sky: { icon: 'bg-sky-50 text-sky-600', hover: 'hover:border-sky-300' },
  emerald: { icon: 'bg-emerald-50 text-emerald-600', hover: 'hover:border-emerald-300' },
  amber: { icon: 'bg-amber-50 text-amber-600', hover: 'hover:border-amber-300' },
  rose: { icon: 'bg-rose-50 text-rose-600', hover: 'hover:border-rose-300' },
};

/** Dữ liệu trang chủ Admin: tài khoản, nhân viên và nhật ký quản lý tài khoản (dữ liệu thật). */
export function useAdminAccountOverview(enabled: boolean) {
  const [data, setData] = useState<OverviewData | null>(null);
  const [error, setError] = useState('');
  useEffect(() => {
    if (!enabled) return;
    let mounted = true;
    Promise.all([accountApi.list(), accountApi.employeeOptions(), dashboardApi.recentAccountChanges(5)])
      .then(([accounts, employees, changes]) => { if (mounted) setData({ accounts, employees, changes }); })
      .catch(() => { if (mounted) setError('Không tải được dữ liệu quản lý tài khoản.'); });
    return () => { mounted = false; };
  }, [enabled]);
  return { data, error };
}

function StatCard({ to, label, value, unit, note, icon, tone }: {
  to: string; label: string; value: number | null; unit: string; note: string; icon: IconName; tone: keyof typeof toneClasses;
}) {
  const tones = toneClasses[tone];
  return (
    <Link to={to} className={`panel px-3 py-2.5 rounded-xl bg-white border border-slate-200 shadow-2xs hover:shadow-md transition-all block ${tones.hover}`}>
      <div className="flex items-center justify-between mb-1">
        <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wide">{label}</span>
        <div className={`w-7 h-7 rounded-lg flex items-center justify-center ${tones.icon}`}>
          <Icon name={icon} size={14} />
        </div>
      </div>
      <div className="text-base font-bold text-slate-900 leading-tight tabular-nums">
        {value ?? '—'} <span className="text-[11px] font-normal text-slate-500">{unit}</span>
      </div>
      <div className="text-[10px] text-slate-500 mt-0.5">{note}</div>
    </Link>
  );
}

/** Hàng 4 thẻ chỉ số quản lý tài khoản. */
export function AdminAccountStats({ data }: { data: OverviewData | null }) {
  const accounts = data?.accounts ?? [];
  const active = data ? accounts.filter(a => a.status === 'active').length : null;
  const inactive = data ? accounts.filter(a => a.status !== 'active').length : null;
  const neverSignedIn = data ? accounts.filter(a => a.status === 'active' && !a.lastLogin).length : null;
  const withoutAccount = data
    ? data.employees.filter(e => e.status === 'active' && !accounts.some(a => a.employeeId === e.id)).length
    : null;
  return (
    <section className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
      <StatCard to="/accounts" label="Tổng tài khoản" value={data ? accounts.length : null} unit="tài khoản" note={`${active ?? '—'} đang hoạt động`} icon="users" tone="sky" />
      <StatCard to="/accounts" label="Ngừng hoạt động / Đã khóa" value={inactive} unit="tài khoản" note="Không thể đăng nhập hệ thống" icon="lock" tone="rose" />
      <StatCard to="/accounts" label="Chưa đăng nhập lần nào" value={neverSignedIn} unit="tài khoản" note="Đã cấp nhưng nhân viên chưa sử dụng" icon="power" tone="amber" />
      <StatCard to="/accounts/new" label="Nhân viên chưa có tài khoản" value={withoutAccount} unit="nhân viên" note="Đang làm việc, cần cấp tài khoản" icon="plus" tone="emerald" />
    </section>
  );
}

function Panel({ title, icon, action, children }: { title: string; icon: IconName; action?: ReactNode; children: ReactNode }) {
  return (
    <section className="panel bg-white border border-slate-200 rounded-xl shadow-2xs overflow-hidden">
      <div className="px-4 py-2.5 border-b border-slate-200 flex items-center justify-between">
        <h2 className="text-[13px] font-semibold text-slate-900 m-0 flex items-center gap-2"><Icon name={icon} size={15} />{title}</h2>
        {action}
      </div>
      <div className="px-4 py-3">{children}</div>
    </section>
  );
}

/** Cột trái trang chủ Admin: phân quyền theo vai trò và thay đổi tài khoản gần đây. */
export function AdminAccountPanels({ data, error }: { data: OverviewData | null; error: string }) {
  if (error) return <Panel title="Quản lý tài khoản" icon="users"><p className="text-xs text-rose-600 m-0">{error}</p></Panel>;
  const accounts = data?.accounts ?? [];
  const usernames = new Map(accounts.map(a => [a.id, a.username]));
  return (
    <>
      <Panel title="Phân quyền theo vai trò" icon="shield"
        action={<Link to="/roles" className="text-[11px] font-semibold text-sky-700 hover:underline">Quản lý vai trò →</Link>}>
        {!data ? <p className="text-xs text-slate-500 m-0">Đang tải…</p> : (
          <div className="grid grid-cols-2 sm:grid-cols-3 gap-2.5">
            {roles.map(role => {
              const total = accounts.filter(a => a.role === role).length;
              const active = accounts.filter(a => a.role === role && a.status === 'active').length;
              return (
                <Link key={role} to="/roles" className="rounded-lg border border-slate-200/80 bg-slate-50/60 px-3 py-2 hover:border-sky-300 hover:bg-sky-50/50 transition-colors block">
                  <div className="text-[11px] font-medium text-slate-600 truncate">{roleLabels[role]}</div>
                  <div className="text-base font-bold text-slate-900 leading-tight tabular-nums">
                    {total} <span className="text-[11px] font-normal text-slate-500">tài khoản</span>
                  </div>
                  <div className="text-[10px] text-emerald-700">{active} đang hoạt động</div>
                </Link>
              );
            })}
          </div>
        )}
      </Panel>

      <Panel title="Thay đổi tài khoản gần đây" icon="fileText"
        action={<Link to="/audit-logs" className="text-[11px] font-semibold text-sky-700 hover:underline">Xem nhật ký hệ thống →</Link>}>
        {!data ? <p className="text-xs text-slate-500 m-0">Đang tải…</p>
          : data.changes.length === 0 ? <p className="text-xs text-slate-500 m-0 text-center">Chưa có thay đổi tài khoản nào.</p>
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {data.changes.map(change => (
                <li key={change.id} className="py-1.5 flex items-center justify-between gap-3 text-[11px]">
                  <div className="min-w-0">
                    <strong className="text-slate-800">{attendanceLabel(change.action)}</strong>
                    <span className="text-slate-500"> · {(change.entityId && usernames.get(change.entityId)) || 'Tài khoản'}</span>
                    <div className="text-[10px] text-slate-500">Người thao tác: {change.actor || 'Hệ thống'}</div>
                  </div>
                  <span className="shrink-0 text-[10px] text-slate-500 tabular-nums">{instant(change.createdAt)}</span>
                </li>
              ))}
            </ul>
          )}
      </Panel>
    </>
  );
}
