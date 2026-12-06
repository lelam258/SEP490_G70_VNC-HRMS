import { useEffect, useState, type ComponentProps, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import Icon from '../ui/Icon';
import { leaveApprovalApi } from '../../services/leaveApprovalApi';
import { complianceApi } from '../../services/complianceApi';
import { procedureSlipApi } from '../../services/procedureSlipApi';
import type { LeaveApprovalSummary } from '../../types/leaveApproval';
import type { ComplianceAttentionRow, ComplianceDashboardResponse } from '../../types/compliance';
import type { ProcedureSlipListResponse } from '../../types/procedureSlip';
import { PROCEDURE_STATUS_LABELS, getProcedureStatusBadgeClass } from '../../utils/procedureHelpers';
import { clinicToday, shortDate } from '../../utils/schedule';

type IconName = ComponentProps<typeof Icon>['name'];
type OverviewData = {
  month: string;
  pendingLeaves: LeaveApprovalSummary[] | null;
  compliance: ComplianceDashboardResponse | null;
  slips: ProcedureSlipListResponse | null;
};

const complianceStatusLabels: Record<string, string> = {
  Expired: 'Đã hết hạn', Expiring: 'Sắp hết hạn', 'At risk': 'Có nguy cơ', Legacy: 'CCHN cũ',
};

/** Dữ liệu trang chủ trưởng khoa. Backend tự giới hạn theo khoa được giao (GB-41). */
export function useDepartmentHeadOverview(enabled: boolean) {
  const [data, setData] = useState<OverviewData | null>(null);
  useEffect(() => {
    if (!enabled) return;
    let mounted = true;
    const month = clinicToday().slice(0, 7);
    const [year, monthNumber] = month.split('-').map(Number);
    Promise.all([
      leaveApprovalApi.getQueue({ status: 'pending' }).catch(() => null),
      complianceApi.getDashboard().catch(() => null),
      procedureSlipApi.listSlips({ scope: 'department', periodType: 'month', year, month: monthNumber, page: 1, pageSize: 5 }).catch(() => null),
    ]).then(([pendingLeaves, compliance, slips]) => {
      if (mounted) setData({ month, pendingLeaves, compliance, slips });
    });
    return () => { mounted = false; };
  }, [enabled]);
  return data;
}

const monthLabel = (month: string) => `${month.slice(5)}/${month.slice(0, 4)}`;

const toneClasses = {
  amber: { icon: 'bg-amber-50 text-amber-600', hover: 'hover:border-amber-300' },
  rose: { icon: 'bg-rose-50 text-rose-600', hover: 'hover:border-rose-300' },
  indigo: { icon: 'bg-indigo-50 text-indigo-600', hover: 'hover:border-indigo-300' },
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

/** Hàng 3 thẻ: đơn nghỉ phép chờ duyệt, chứng chỉ cần xử lý, phiếu thủ thuật của khoa trong tháng. */
export function DepartmentHeadStats({ data }: { data: OverviewData | null }) {
  const kpis = data?.compliance?.kpis;
  const slips = data?.slips;
  return (
    <section className="grid grid-cols-1 sm:grid-cols-3 gap-3">
      <StatCard to="/leave-approvals" label="Đơn nghỉ phép chờ duyệt" tone="amber" icon="calendar" unit="đơn"
        value={data?.pendingLeaves ? data.pendingLeaves.length : null}
        note={data?.pendingLeaves ? `${data.pendingLeaves.filter(l => l.hasShiftConflict).length} đơn trùng ca đã xếp` : 'Không tải được đơn nghỉ phép'} />
      <StatCard to="/compliance" label="Chứng chỉ cần xử lý" tone="rose" icon="shield" unit="nhân viên"
        value={kpis ? kpis.expiredCount + kpis.expiringCount : null}
        note={kpis ? `${kpis.expiredCount} đã hết hạn · ${kpis.expiringCount} sắp hết hạn · ${kpis.cmeAtRiskCount} CME có nguy cơ` : 'Không tải được dữ liệu tuân thủ'} />
      <StatCard to="/procedures" label={data ? `Phiếu thủ thuật tháng ${monthLabel(data.month)}` : 'Phiếu thủ thuật'} tone="indigo" icon="fileText" unit="phiếu"
        value={slips ? slips.allCount : null}
        note={slips ? `${slips.pendingCount} chờ Kế toán duyệt · ${slips.verifiedCount} đã duyệt` : 'Không tải được phiếu thủ thuật'} />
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
const panelLink = (to: string, text: string) => <Link to={to} className="text-[11px] font-semibold text-sky-700 hover:underline whitespace-nowrap">{text}</Link>;

/** Cột trái: đơn nghỉ phép chờ duyệt, nhân sự cần chú ý tuân thủ, phiếu thủ thuật gần đây của khoa. */
export function DepartmentHeadPanels({ data }: { data: OverviewData | null }) {
  const leaves = (data?.pendingLeaves ?? []).slice().sort((a, b) => a.startDate.localeCompare(b.startDate)).slice(0, 5);
  const compliance = data?.compliance;
  const attention: ComplianceAttentionRow[] = compliance
    ? [...compliance.staffItems, ...compliance.cmeItems]
      .filter(row => row.requiresAttention)
      .sort((a, b) => (a.daysLeft ?? Number.MAX_SAFE_INTEGER) - (b.daysLeft ?? Number.MAX_SAFE_INTEGER))
      .slice(0, 5)
    : [];
  const slips = data?.slips?.items ?? [];
  return (
    <>
      <Panel title="Đơn nghỉ phép chờ duyệt" icon="calendar" action={panelLink('/leave-approvals', 'Duyệt nghỉ phép →')}>
        {!data ? emptyText('Đang tải…')
          : !data.pendingLeaves ? emptyText('Không tải được đơn nghỉ phép.')
          : leaves.length === 0 ? emptyText('Không có đơn nghỉ phép nào chờ duyệt.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {leaves.map(leave => (
                <li key={leave.requestId}>
                  <Link to="/leave-approvals" className="py-1.5 flex items-center justify-between gap-3 text-[11px] hover:bg-slate-50 rounded">
                    <div className="min-w-0">
                      <strong className="text-slate-800">{leave.staffName}</strong>
                      <span className="text-slate-500"> · {leave.staffCode} · {leave.leaveTypeName}</span>
                      <div className="text-[10px] text-slate-500">
                        {shortDate(leave.startDate.slice(0, 10), true)} – {shortDate(leave.endDate.slice(0, 10), true)} · {leave.totalDays} ngày
                      </div>
                    </div>
                    {leave.hasShiftConflict && (
                      <span className="shrink-0 text-[10px] font-semibold px-2 py-0.5 rounded-full bg-amber-50 text-amber-700">Trùng {leave.shiftConflictCount} ca</span>
                    )}
                  </Link>
                </li>
              ))}
            </ul>
          )}
      </Panel>

      <Panel title="Nhân sự cần chú ý về tuân thủ" icon="shield" action={panelLink('/compliance', 'Xem tuân thủ →')}>
        {!data ? emptyText('Đang tải…')
          : !compliance ? emptyText('Không tải được dữ liệu tuân thủ.')
          : attention.length === 0 ? emptyText('Không có nhân sự nào cần chú ý.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {attention.map(row => (
                <li key={`${row.staffId}-${row.certificateId ?? row.cmeCycleId ?? row.item}`} className="py-1.5 flex items-center justify-between gap-3 text-[11px]">
                  <div className="min-w-0">
                    <strong className="text-slate-800">{row.staffName}</strong>
                    <span className="text-slate-500"> · {row.staffCode}</span>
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

      <Panel title={data ? `Phiếu thủ thuật của khoa tháng ${monthLabel(data.month)}` : 'Phiếu thủ thuật của khoa'} icon="fileText" action={panelLink('/procedures', 'Tất cả phiếu →')}>
        {!data ? emptyText('Đang tải…')
          : !data.slips ? emptyText('Không tải được phiếu thủ thuật.')
          : slips.length === 0 ? emptyText('Khoa chưa có phiếu thủ thuật nào trong tháng này.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {slips.map(slip => (
                <li key={slip.slipId}>
                  <Link to={`/procedures/${slip.slipId}`} className="py-1.5 flex items-center justify-between gap-3 text-[11px] hover:bg-slate-50 rounded">
                    <div className="min-w-0">
                      <strong className="text-slate-800">{slip.slipNumber}</strong>
                      <span className="text-slate-500"> · {slip.serviceName}</span>
                      <div className="text-[10px] text-slate-500 truncate">
                        {shortDate(slip.procedureDate.slice(0, 10), true)}{slip.performingStaffName ? ` · Thực hiện: ${slip.performingStaffName}` : ''}
                      </div>
                    </div>
                    <span className={`shrink-0 text-[10px] px-2 py-0.5 rounded-full ${getProcedureStatusBadgeClass(slip.status)}`}>
                      {PROCEDURE_STATUS_LABELS[slip.status] || slip.status}
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
      </Panel>
    </>
  );
}
