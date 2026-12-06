import { useEffect, useState, type ComponentProps, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import Icon from '../ui/Icon';
import { employeeApi } from '../../services/employeeApi';
import { contractApi } from '../../services/contractApi';
import { certificateApi } from '../../services/certificateApi';
import { complianceApi } from '../../services/complianceApi';
import type { Employee } from '../../types/accounts';
import { contractTypeLabel, type ContractListItem } from '../../types/contract';
import type { Certificate } from '../../types/certificates';
import type { ComplianceAttentionRow, ComplianceDashboardResponse } from '../../types/compliance';
import { clinicToday, shortDate } from '../../utils/schedule';

type IconName = ComponentProps<typeof Icon>['name'];
type OverviewData = {
  employees: Employee[] | null;
  contracts: ContractListItem[] | null;
  pendingCertificates: Certificate[] | null;
  compliance: ComplianceDashboardResponse | null;
};

const complianceStatusLabels: Record<string, string> = {
  Expired: 'Đã hết hạn', Expiring: 'Sắp hết hạn', 'At risk': 'Có nguy cơ', Legacy: 'CCHN cũ',
};

/** Dữ liệu trang chủ HR Manager (dữ liệu thật). Mỗi nguồn lỗi riêng thì chỉ phần đó hiện "—". */
export function useHrManagerOverview(enabled: boolean) {
  const [data, setData] = useState<OverviewData | null>(null);
  useEffect(() => {
    if (!enabled) return;
    let mounted = true;
    Promise.all([
      employeeApi.list().catch(() => null),
      contractApi.list().catch(() => null),
      certificateApi.listPending().catch(() => null),
      complianceApi.getDashboard().catch(() => null),
    ]).then(([employees, contracts, pendingCertificates, compliance]) => {
      if (mounted) setData({ employees, contracts, pendingCertificates, compliance });
    });
    return () => { mounted = false; };
  }, [enabled]);
  return data;
}

function daysUntil(date: string) {
  const today = new Date(`${clinicToday()}T12:00:00`);
  return Math.round((new Date(`${date.slice(0, 10)}T12:00:00`).getTime() - today.getTime()) / 86_400_000);
}

function expiringContracts(data: OverviewData | null) {
  return (data?.contracts ?? [])
    .filter(c => c.displayStatus === 'expiring' && c.effectiveTo)
    .sort((a, b) => (a.effectiveTo ?? '').localeCompare(b.effectiveTo ?? ''));
}

const toneClasses = {
  sky: { icon: 'bg-sky-50 text-sky-600', hover: 'hover:border-sky-300' },
  amber: { icon: 'bg-amber-50 text-amber-600', hover: 'hover:border-amber-300' },
  indigo: { icon: 'bg-indigo-50 text-indigo-600', hover: 'hover:border-indigo-300' },
  rose: { icon: 'bg-rose-50 text-rose-600', hover: 'hover:border-rose-300' },
};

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

/** Hàng 4 thẻ chỉ số quản lý nhân sự. */
export function HrManagerStats({ data }: { data: OverviewData | null }) {
  const kpis = data?.compliance?.kpis;
  const activeStaff = data?.employees ? data.employees.filter(e => e.status === 'active').length : null;
  const expiring = data?.contracts ? expiringContracts(data).length : null;
  const pending = data?.pendingCertificates ? data.pendingCertificates.length : null;
  const certIssues = kpis ? kpis.expiredCount + kpis.expiringCount : null;
  return (
    <section className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
      <StatCard to="/employees" label="Nhân sự đang làm việc" value={activeStaff} unit="nhân viên" note={`Tổng ${data?.employees?.length ?? '—'} hồ sơ nhân viên`} icon="users" tone="sky" />
      <StatCard to="/contracts" label="Hợp đồng sắp hết hạn" value={expiring} unit="hợp đồng" note="Còn hiệu lực tối đa 60 ngày" icon="fileText" tone="amber" />
      <StatCard to="/certificates" label="Bằng cấp/CCHN chờ duyệt" value={pending} unit="hồ sơ" note="Nhân viên đã khai báo, cần HR xác minh" icon="award" tone="indigo" />
      <StatCard to="/compliance" label="Chứng chỉ cần xử lý" value={certIssues} unit="nhân viên"
        note={kpis ? `${kpis.expiredCount} đã hết hạn · ${kpis.expiringCount} sắp hết hạn · ${kpis.cmeAtRiskCount} CME có nguy cơ` : 'Chưa tải được dữ liệu tuân thủ'} icon="shield" tone="rose" />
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

const emptyText = (text: string) => <p className="text-[11px] text-slate-500 m-0 text-center">{text}</p>;

/** Cột trái trang chủ HR Manager: hợp đồng sắp hết hạn và nhân sự cần chú ý về tuân thủ. */
export function HrManagerPanels({ data }: { data: OverviewData | null }) {
  const contracts = expiringContracts(data).slice(0, 5);
  const compliance = data?.compliance;
  const attention: ComplianceAttentionRow[] = compliance
    ? [...compliance.staffItems, ...compliance.cmeItems]
      .filter(row => row.requiresAttention)
      .sort((a, b) => (a.daysLeft ?? Number.MAX_SAFE_INTEGER) - (b.daysLeft ?? Number.MAX_SAFE_INTEGER))
      .slice(0, 5)
    : [];
  return (
    <>
      <Panel title="Hợp đồng sắp hết hạn" icon="fileText"
        action={<Link to="/contracts" className="text-[11px] font-semibold text-sky-700 hover:underline whitespace-nowrap">Tất cả hợp đồng →</Link>}>
        {!data ? emptyText('Đang tải…')
          : !data.contracts ? emptyText('Không tải được danh sách hợp đồng.')
          : contracts.length === 0 ? emptyText('Không có hợp đồng nào sắp hết hạn.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {contracts.map(c => {
                const left = daysUntil(c.effectiveTo!);
                return (
                  <li key={c.contractId}>
                    <Link to={`/contracts/${c.contractId}`} className="py-1.5 flex items-center justify-between gap-3 text-[11px] hover:bg-slate-50 rounded">
                      <div className="min-w-0">
                        <strong className="text-slate-800">{c.staffName}</strong>
                        <span className="text-slate-500"> · {c.staffCode} · {c.departmentName || 'Chưa phân khoa'}</span>
                        <div className="text-[10px] text-slate-500 truncate">{contractTypeLabel(c.contractType)}</div>
                      </div>
                      <div className="shrink-0 text-right">
                        <div className="text-[11px] text-slate-700 tabular-nums">{shortDate(c.effectiveTo!.slice(0, 10), true)}</div>
                        <div className={`text-[10px] font-semibold ${left <= 15 ? 'text-rose-600' : 'text-amber-600'}`}>Còn {left} ngày</div>
                      </div>
                    </Link>
                  </li>
                );
              })}
            </ul>
          )}
      </Panel>

      <Panel title="Nhân sự cần chú ý về tuân thủ" icon="shield"
        action={<Link to="/compliance" className="text-[11px] font-semibold text-sky-700 hover:underline whitespace-nowrap">Xem tuân thủ →</Link>}>
        {!data ? emptyText('Đang tải…')
          : !compliance ? emptyText('Không tải được dữ liệu tuân thủ.')
          : attention.length === 0 ? emptyText('Không có nhân sự nào cần chú ý.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {attention.map(row => (
                <li key={`${row.staffId}-${row.certificateId ?? row.cmeCycleId ?? row.item}`} className="py-1.5 flex items-center justify-between gap-3 text-[11px]">
                  <div className="min-w-0">
                    <strong className="text-slate-800">{row.staffName}</strong>
                    <span className="text-slate-500"> · {row.departmentName}</span>
                    <div className="text-[10px] text-slate-500 truncate">{row.item}{row.deadlineDisplay ? ` · Hạn ${row.deadlineDisplay}` : ''}</div>
                  </div>
                  <span className={`shrink-0 text-[10px] font-semibold px-2 py-0.5 rounded-full ${row.status === 'Expired' ? 'bg-rose-50 text-rose-700' : 'bg-amber-50 text-amber-700'}`}>
                    {complianceStatusLabels[row.status] || row.status}
                  </span>
                </li>
              ))}
            </ul>
          )}
      </Panel>
    </>
  );
}

/** Dòng nhắc đơn nghỉ phép chờ duyệt ở cột phải. */
export function HrManagerLeaveReminder({ data }: { data: OverviewData | null }) {
  const count = data?.compliance?.operationalKpis?.pendingLeaveRequestsCount;
  if (count === undefined) return null;
  return (
    <Link to="/leave-approvals" className="panel flex items-center justify-between gap-3 px-4 py-2.5 rounded-xl bg-white border border-slate-200 shadow-2xs hover:border-amber-300 transition-all">
      <span className="flex items-center gap-2 text-[12px] font-semibold text-slate-800">
        <span className="w-7 h-7 rounded-lg bg-amber-50 text-amber-600 flex items-center justify-center"><Icon name="calendar" size={14} /></span>
        Đơn nghỉ phép chờ duyệt
      </span>
      <span className="text-base font-bold text-amber-700 tabular-nums">{count}</span>
    </Link>
  );
}
