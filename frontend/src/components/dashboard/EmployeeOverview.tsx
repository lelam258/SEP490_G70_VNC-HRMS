import { useEffect, useState, type ComponentProps, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import Icon from '../ui/Icon';
import { dashboardApi } from '../../services/dashboardApi';
import { laborPolicyApi } from '../../services/laborPolicyApi';
import { leaveApi } from '../../services/leaveApi';
import { myPayslipApi } from '../../services/myPayslipApi';
import { myCmeApi } from '../../services/myCmeApi';
import { procedureSlipApi } from '../../services/procedureSlipApi';
import type { ScheduleRow } from '../../types/schedules';
import type { LeaveRequestSummary } from '../../types/leave';
import type { PolicyChangeNoticeDto } from '../../types/laborPolicy';
import type { MyPayslipSummary } from '../../types/myPayslip';
import type { CertificateCycle } from '../../types/cme';
import type { ProcedureSlipListResponse } from '../../types/procedureSlip';
import type { AttendanceList } from '../../types/attendance';
import { PROCEDURE_STATUS_LABELS, getProcedureStatusBadgeClass } from '../../utils/procedureHelpers';
import { addDays, clinicToday, dayNames, shiftNames, shortDate, weekStart } from '../../utils/schedule';

type IconName = ComponentProps<typeof Icon>['name'];
type OverviewData = {
  today: string;
  month: string;
  shifts: ScheduleRow[] | null;
  leaves: LeaveRequestSummary[] | null;
  payslips: MyPayslipSummary[] | null;
  cycles: CertificateCycle[] | null;
  procedures: ProcedureSlipListResponse | null;
  attendance: AttendanceList | null;
  policyChanges: PolicyChangeNoticeDto[] | null;
};

const leaveStatusLabels: Record<string, string> = {
  pending: 'Chờ duyệt', approved: 'Đã duyệt', rejected: 'Từ chối', withdrawn: 'Đã thu hồi',
};

/** Dữ liệu trang chủ nhân viên y tế. Backend tự giới hạn về dữ liệu của chính người đăng nhập. */
export function useEmployeeOverview(enabled: boolean) {
  const [data, setData] = useState<OverviewData | null>(null);
  useEffect(() => {
    if (!enabled) return;
    let mounted = true;
    const today = clinicToday();
    const month = today.slice(0, 7);
    const [year, monthNumber] = month.split('-').map(Number);
    const monday = weekStart(today);
    Promise.all([
      // 7 ngày tới có thể rơi vào 2 tuần lịch nên lấy cả tuần này và tuần sau
      Promise.all([dashboardApi.mySchedule(monday), dashboardApi.mySchedule(addDays(monday, 7))])
        .then(([current, next]) => [...current, ...next]).catch(() => null),
      leaveApi.listMyLeaveRequests().catch(() => null),
      myPayslipApi.listMyPayslips().catch(() => null),
      myCmeApi.listCycles().catch(() => null),
      procedureSlipApi.listSlips({ scope: 'assigned', periodType: 'month', year, month: monthNumber, page: 1, pageSize: 5 }).catch(() => null),
      dashboardApi.attendanceCounts(month).catch(() => null),
      laborPolicyApi.getMyPolicyOverview(year).then(r => r.recentChanges).catch(() => null),
    ]).then(([shifts, leaves, payslips, cycles, procedures, attendance, policyChanges]) => {
      if (mounted) setData({ today, month, shifts, leaves, payslips, cycles, procedures, attendance, policyChanges });
    });
    return () => { mounted = false; };
  }, [enabled]);
  return data;
}

const monthLabel = (month: string) => `${month.slice(5)}/${month.slice(0, 4)}`;
const dayName = (date: string) => dayNames[(new Date(`${date}T12:00:00`).getDay() + 6) % 7];
const activeShifts = (data: OverviewData | null, date: string) =>
  (data?.shifts ?? []).filter(s => s.assignment.date === date && !s.assignment.cancelled)
    .sort((a, b) => a.start.localeCompare(b.start));
const shiftText = (s: ScheduleRow) => `${shiftNames[s.assignment.shift] || s.assignment.shift} ${s.start}–${s.end}`;

const toneClasses = {
  sky: { icon: 'bg-sky-50 text-sky-600', hover: 'hover:border-sky-300' },
  amber: { icon: 'bg-amber-50 text-amber-600', hover: 'hover:border-amber-300' },
  emerald: { icon: 'bg-emerald-50 text-emerald-600', hover: 'hover:border-emerald-300' },
  rose: { icon: 'bg-rose-50 text-rose-600', hover: 'hover:border-rose-300' },
  indigo: { icon: 'bg-indigo-50 text-indigo-600', hover: 'hover:border-indigo-300' },
};

function StatCard({ to, label, value, unit, note, icon, tone }: {
  to: string; label: string; value: ReactNode; unit?: string; note: string; icon: IconName; tone: keyof typeof toneClasses;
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
        {value ?? '—'} {unit && <span className="text-[11px] font-normal text-slate-500">{unit}</span>}
      </div>
      <div className="text-[10px] text-slate-500 mt-0.5 truncate">{note}</div>
    </Link>
  );
}

/** Hàng 4 thẻ: ca hôm nay, đơn nghỉ phép, phiếu lương gần nhất, chứng chỉ & CME. */
export function EmployeeStats({ data }: { data: OverviewData | null }) {
  const todayShifts = data ? activeShifts(data, data.today) : [];
  const onLeaveToday = todayShifts.some(s => s.onLeave);
  const weekCount = data?.shifts
    ? data.shifts.filter(s => !s.assignment.cancelled && s.assignment.date >= data.today && s.assignment.date <= addDays(data.today, 6)).length
    : 0;

  const leaves = data?.leaves;
  const pendingLeaves = leaves?.filter(l => l.status === 'pending').length ?? 0;
  const latestLeave = leaves?.slice().sort((a, b) => (b.createdAt ?? '').localeCompare(a.createdAt ?? ''))[0];

  const latestPayslip = data?.payslips?.slice().sort((a, b) => b.payMonth.localeCompare(a.payMonth))[0];

  const cycles = (data?.cycles ?? []).filter(c => c.isCurrentCycle !== false);
  const nearestExpiry = cycles.filter(c => c.hasExpiryDate && c.expiryDate)
    .sort((a, b) => (a.expiryDate ?? '').localeCompare(b.expiryDate ?? ''))[0];
  const cmeCycle = cycles.find(c => c.hasCmeCreditsRequirement !== false && c.requiredCredits > 0);
  const certNote = nearestExpiry?.expiryDate
    ? `Chứng chỉ hết hạn ${shortDate(nearestExpiry.expiryDate.slice(0, 10), true)}`
    : 'Chứng chỉ không có ngày hết hạn';

  return (
    <section className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
      <StatCard to="/schedules" label="Ca làm hôm nay" tone={onLeaveToday ? 'amber' : 'sky'} icon="calendar"
        value={!data?.shifts ? null : onLeaveToday ? 'Nghỉ phép' : todayShifts.length === 0 ? 'Không có ca' : todayShifts.length}
        unit={data?.shifts && !onLeaveToday && todayShifts.length > 0 ? 'ca' : undefined}
        note={!data ? 'Đang tải…' : !data.shifts ? 'Không tải được lịch làm việc'
          : todayShifts.length > 0 && !onLeaveToday ? `${todayShifts.map(shiftText).join(', ')} · ${todayShifts[0].facility}`
          : `${weekCount} ca trong 7 ngày tới`} />
      <StatCard to="/me/leave-requests" label="Đơn nghỉ phép chờ duyệt" tone="amber" icon="fileText" unit="đơn"
        value={leaves ? pendingLeaves : null}
        note={!data ? 'Đang tải…' : !leaves ? 'Không tải được đơn nghỉ phép'
          : latestLeave ? `Đơn gần nhất: ${shortDate(latestLeave.startDate.slice(0, 10), true)} · ${leaveStatusLabels[latestLeave.status] || latestLeave.status}`
          : 'Chưa có đơn nghỉ phép nào'} />
      <StatCard to="/me/payslips" label="Phiếu lương gần nhất" tone="emerald" icon="fileText"
        value={!data?.payslips ? null : latestPayslip ? `Tháng ${monthLabel(latestPayslip.payMonth)}` : 'Chưa có'}
        note={!data ? 'Đang tải…' : !data.payslips ? 'Không tải được phiếu lương'
          : !latestPayslip ? 'Chưa có phiếu lương được phát hành'
          : latestPayslip.finalizedAt ? 'Đã chốt · Bấm để xem chi tiết'
          : latestPayslip.inquiryOpen ? 'Đã phát hành · Còn nhận thắc mắc' : 'Đã phát hành'} />
      <StatCard to="/me/cme-records" label="CME chu kỳ hiện tại" tone={cmeCycle?.statusBadge === 'At risk' ? 'rose' : 'indigo'} icon="award"
        value={!data?.cycles ? null : cmeCycle ? `${cmeCycle.earnedCredits}/${cmeCycle.requiredCredits}` : 'Không yêu cầu'}
        unit={cmeCycle ? 'tín chỉ' : undefined}
        note={!data ? 'Đang tải…' : !data.cycles ? 'Không tải được chứng chỉ' : certNote} />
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

/** Cột trái: lịch 7 ngày tới, thủ thuật được giao, chấm công tháng này. */
export function EmployeePanels({ data }: { data: OverviewData | null }) {
  const days = data ? Array.from({ length: 7 }, (_, i) => addDays(data.today, i)) : [];
  const procedures = data?.procedures?.items ?? [];
  const counts = data?.attendance?.counts;
  const policyChanges = (data?.policyChanges ?? []).slice(0, 5);
  return (
    <>
      {policyChanges.length > 0 && (
        <Panel
          title="Cập nhật chính sách gần đây"
          icon="shield"
          action={panelLink('/me/policies', 'Xem toàn bộ chính sách →')}
        >
          <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
            {policyChanges.map((ch) => (
              <li key={`${ch.itemType}-${ch.key}-${ch.effectiveFrom}`}>
                <Link
                  to={`/me/policies?tab=${encodeURIComponent(ch.targetTab)}&highlight=${encodeURIComponent(ch.key)}`}
                  className="py-1.5 flex items-start justify-between gap-3 text-[11px] hover:bg-slate-50 rounded"
                  style={{ textDecoration: 'none' }}
                >
                  <div className="min-w-0">
                    <div className="font-semibold text-slate-800 truncate">{ch.title}</div>
                    <div className="text-[10px] text-amber-800 truncate">{ch.summary}</div>
                  </div>
                  <span
                    className={`shrink-0 text-[10px] font-semibold px-2 py-0.5 rounded-full ${
                      ch.isUpcoming
                        ? 'bg-indigo-50 text-indigo-700'
                        : 'bg-emerald-50 text-emerald-700'
                    }`}
                  >
                    {ch.isUpcoming ? `Từ ${shortDate(ch.effectiveFrom, true)}` : shortDate(ch.effectiveFrom, true)}
                  </span>
                </Link>
              </li>
            ))}
          </ul>
        </Panel>
      )}

      <Panel title="Lịch làm việc 7 ngày tới" icon="calendar" action={panelLink('/schedules', 'Xem lịch →')}>
        {!data ? emptyText('Đang tải…')
          : !data.shifts ? emptyText('Không tải được lịch làm việc.')
          : (
            <>
              <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
                {days.map(date => {
                  const shifts = activeShifts(data, date);
                  const onLeave = shifts.some(s => s.onLeave);
                  return (
                    <li key={date} className={`py-1.5 flex items-center justify-between gap-3 text-[11px] ${date === data.today ? 'font-semibold' : ''}`}>
                      <span className="text-slate-700 whitespace-nowrap">
                        {dayName(date)}, {shortDate(date)}{date === data.today ? ' (hôm nay)' : ''}
                      </span>
                      {onLeave ? (
                        <span className="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-amber-50 text-amber-700">Nghỉ phép</span>
                      ) : shifts.length === 0 ? (
                        <span className="text-slate-400">Không có ca</span>
                      ) : (
                        <span className="text-right text-slate-700 truncate">
                          {shifts.map(shiftText).join(', ')}
                          <span className="text-slate-500"> · {shifts[0].facility}</span>
                        </span>
                      )}
                    </li>
                  );
                })}
              </ul>
              <p className="text-[10px] text-slate-400 m-0 mt-2">Chỉ hiển thị lịch của các tuần đã công bố.</p>
            </>
          )}
      </Panel>

      <Panel title={data ? `Thủ thuật được giao tháng ${monthLabel(data.month)}` : 'Thủ thuật được giao'} icon="fileText"
        action={panelLink('/procedures', 'Tất cả thủ thuật →')}>
        {!data ? emptyText('Đang tải…')
          : !data.procedures ? emptyText('Không tải được thủ thuật được giao.')
          : procedures.length === 0 ? emptyText('Bạn chưa được giao thủ thuật nào trong tháng này.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {procedures.map(slip => (
                <li key={slip.slipId}>
                  <Link to={`/procedures/${slip.slipId}`} className="py-1.5 flex items-center justify-between gap-3 text-[11px] hover:bg-slate-50 rounded">
                    <div className="min-w-0">
                      <strong className="text-slate-800">{slip.slipNumber}</strong>
                      <span className="text-slate-500"> · {slip.serviceName}</span>
                      <div className="text-[10px] text-slate-500">{shortDate(slip.procedureDate.slice(0, 10), true)}</div>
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

      <Panel title={data ? `Chấm công tháng ${monthLabel(data.month)}` : 'Chấm công tháng này'} icon="clock"
        action={panelLink('/attendance/records', 'Chi tiết chấm công →')}>
        {!data ? emptyText('Đang tải…')
          : !counts ? emptyText('Không tải được dữ liệu chấm công.')
          : (data.attendance?.total ?? 0) === 0 ? emptyText('Chưa có bản ghi chấm công trong tháng này.')
          : (
            <div className="grid grid-cols-3 gap-2">
              {[
                { label: 'Đã xác nhận', value: counts.confirmed, color: 'text-emerald-700' },
                { label: 'Chưa xác nhận', value: counts.unconfirmed, color: 'text-slate-800' },
                { label: 'Cần đối chiếu', value: counts.flagged, color: counts.flagged > 0 ? 'text-rose-700' : 'text-slate-800' },
              ].map(item => (
                <div key={item.label} className="rounded-lg border border-slate-100 bg-slate-50/60 px-3 py-2">
                  <div className="text-[10px] text-slate-500">{item.label}</div>
                  <div className={`text-sm font-bold tabular-nums ${item.color}`}>{item.value} <span className="text-[10px] font-normal text-slate-500">bản ghi</span></div>
                </div>
              ))}
            </div>
          )}
      </Panel>
    </>
  );
}
