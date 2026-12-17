import { useEffect, useState, type ComponentProps, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import Icon from '../ui/Icon';
import { dashboardApi, type ScheduleWeekStatus } from '../../services/dashboardApi';
import type { AttendanceList, AttendanceOptions, ImportBatch, MonthlyAttendanceSummary } from '../../types/attendance';
import { attendanceLabel, instant } from '../../utils/attendance';
import { addDays, clinicToday, shortDate, weekStart } from '../../utils/schedule';

type IconName = ComponentProps<typeof Icon>['name'];
type OverviewData = {
  month: string;
  previousMonth: string;
  nextWeek: ScheduleWeekStatus | null;
  records: AttendanceList | null;
  previousSummary: MonthlyAttendanceSummary | null;
  imports: ImportBatch[] | null;
  facilities: AttendanceOptions['facilities'];
};

function previousMonthOf(month: string) {
  const [year, m] = month.split('-').map(Number);
  return m === 1 ? `${year - 1}-12` : `${year}-${String(m - 1).padStart(2, '0')}`;
}

/** Dữ liệu trang chủ HR Staff: lịch tuần tới, chấm công tháng này, bảng công tháng trước, đợt nhập gần đây (dữ liệu thật). */
export function useHrStaffOverview(enabled: boolean) {
  const [data, setData] = useState<OverviewData | null>(null);
  useEffect(() => {
    if (!enabled) return;
    let mounted = true;
    const today = clinicToday();
    const month = today.slice(0, 7);
    const previousMonth = previousMonthOf(month);
    const nextMonday = addDays(weekStart(today), 7);
    Promise.all([
      dashboardApi.scheduleWeekStatus(nextMonday).catch(() => null),
      dashboardApi.attendanceCounts(month).catch(() => null),
      dashboardApi.monthlyTimesheet(previousMonth).catch(() => null),
      dashboardApi.recentImports(5).catch(() => null),
      dashboardApi.attendanceFacilities().catch((): AttendanceOptions['facilities'] => []),
    ]).then(([nextWeek, records, previousSummary, imports, facilities]) => {
      if (mounted) setData({ month, previousMonth, nextWeek, records, previousSummary, imports, facilities });
    });
    return () => { mounted = false; };
  }, [enabled]);
  return data;
}

const monthLabel = (month: string) => `${month.slice(5)}/${month.slice(0, 4)}`;

const toneClasses = {
  sky: { icon: 'bg-sky-50 text-sky-600', hover: 'hover:border-sky-300' },
  amber: { icon: 'bg-amber-50 text-amber-600', hover: 'hover:border-amber-300' },
  rose: { icon: 'bg-rose-50 text-rose-600', hover: 'hover:border-rose-300' },
  emerald: { icon: 'bg-emerald-50 text-emerald-600', hover: 'hover:border-emerald-300' },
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
      <div className="text-[10px] text-slate-500 mt-0.5">{note}</div>
    </Link>
  );
}

/** Hàng 4 thẻ: lịch tuần tới, bản ghi cần đối chiếu, chưa xác nhận, bảng công tháng trước. */
export function HrStaffStats({ data }: { data: OverviewData | null }) {
  const week = data?.nextWeek;
  const counts = data?.records?.counts;
  const summary = data?.previousSummary;
  const summaryLocked = summary ? ['locked', 'confirmed', 'paid'].includes(summary.status) : false;
  return (
    <section className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
      <StatCard to="/schedules" label="Lịch tuần tới" tone={week?.closed ? 'emerald' : 'amber'} icon="calendar"
        value={week ? (week.closed ? 'Đã công bố' : 'Chưa công bố') : null}
        note={week ? `Tuần từ ${shortDate(week.monday, true)} · ${week.assignmentCount} ca đã xếp${week.closed ? '' : ` · Hạn công bố ${instant(week.publishDeadline)}`}` : 'Không tải được trạng thái lịch'} />
      <StatCard to="/attendance/records" label="Cần đối chiếu" tone="rose" icon="clock" unit="bản ghi"
        value={counts?.flagged ?? null} note={data ? `Chấm công tháng ${monthLabel(data.month)}` : 'Đang tải…'} />
      <StatCard to="/attendance/records" label="Chưa xác nhận" tone="amber" icon="check" unit="bản ghi"
        value={counts?.unconfirmed ?? null} note={counts ? `${counts.confirmed} bản ghi đã xác nhận` : 'Đang tải…'} />
      <StatCard to="/attendance/monthly" label={data ? `Bảng công tháng ${monthLabel(data.previousMonth)}` : 'Bảng công tháng trước'}
        tone={summaryLocked ? 'emerald' : 'sky'} icon="lock"
        value={summary ? attendanceLabel(summary.status) : null}
        note={summary ? (summary.lockedByName ? `Chốt bởi ${summary.lockedByName}` : `Hạn chốt ${shortDate(summary.standardLockDate.slice(0, 10), true)}`) : 'Không tải được bảng công'} />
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

/** Cột trái: tiến độ chấm công tháng này và các đợt nhập chấm công gần đây. */
export function HrStaffPanels({ data }: { data: OverviewData | null }) {
  const counts = data?.records?.counts;
  const total = data?.records?.total ?? 0;
  const pending = counts?.pending ?? 0;
  const reconciled = counts?.reconciled ?? 0;
  const segments = counts ? [
    { key: 'pending', label: 'Chờ xác nhận', value: pending, color: 'bg-slate-300', dot: 'bg-slate-400' },
    { key: 'flagged', label: 'Cần đối chiếu', value: counts.flagged, color: 'bg-rose-400', dot: 'bg-rose-500' },
    { key: 'reconciled', label: 'Đã đối chiếu', value: reconciled, color: 'bg-sky-400', dot: 'bg-sky-500' },
    { key: 'confirmed', label: 'Đã xác nhận', value: counts.confirmed, color: 'bg-emerald-500', dot: 'bg-emerald-500' },
  ] : [];
  const facilityName = (id: string) => data?.facilities.find(f => f.id === id)?.name || '—';
  return (
    <>
      <Panel title={data ? `Tiến độ chấm công tháng ${monthLabel(data.month)}` : 'Tiến độ chấm công'} icon="clock"
        action={<Link to="/attendance/records" className="text-[11px] font-semibold text-sky-700 hover:underline whitespace-nowrap">Bảng chấm công →</Link>}>
        {!data ? emptyText('Đang tải…')
          : !counts ? emptyText('Không tải được dữ liệu chấm công.')
          : total === 0 ? emptyText('Chưa có bản ghi chấm công trong tháng này.')
          : (
            <>
              <div className="flex h-2.5 rounded-full overflow-hidden bg-slate-100">
                {segments.filter(s => s.value > 0).map(s => (
                  <div key={s.key} className={s.color} style={{ width: `${(s.value / total) * 100}%` }} title={`${s.label}: ${s.value}`} />
                ))}
              </div>
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 mt-3">
                {segments.map(s => (
                  <div key={s.key} className="text-[11px] text-slate-600">
                    <span className={`inline-block w-2 h-2 rounded-full mr-1.5 ${s.dot}`} />{s.label}
                    <div className="text-sm font-bold text-slate-900 tabular-nums ml-3.5">{s.value}</div>
                  </div>
                ))}
              </div>
              <p className="text-[10px] text-slate-500 m-0 mt-2">Tổng {total} bản ghi trong tháng.</p>
            </>
          )}
      </Panel>

      <Panel title="Đợt nhập chấm công gần đây" icon="file"
        action={<Link to="/attendance/imports" className="text-[11px] font-semibold text-sky-700 hover:underline whitespace-nowrap">Tất cả đợt nhập →</Link>}>
        {!data ? emptyText('Đang tải…')
          : !data.imports ? emptyText('Không tải được danh sách đợt nhập.')
          : data.imports.length === 0 ? emptyText('Chưa có đợt nhập chấm công nào.')
          : (
            <ul className="divide-y divide-slate-100 m-0 p-0 list-none">
              {data.imports.map(batch => (
                <li key={batch.id}>
                  <Link to={`/attendance/imports/${batch.id}/preview`} className="py-1.5 flex items-center justify-between gap-3 text-[11px] hover:bg-slate-50 rounded">
                    <div className="min-w-0">
                      <strong className="text-slate-800 truncate">{batch.fileName}</strong>
                      <div className="text-[10px] text-slate-500 truncate">
                        {facilityName(batch.facilityId)} · Tháng {monthLabel(batch.payMonth)} · {instant(batch.importDate)}
                      </div>
                    </div>
                    <div className="shrink-0 text-right">
                      <div className="text-[11px] text-slate-700">{attendanceLabel(batch.status)}</div>
                      <div className={`text-[10px] tabular-nums ${batch.errorRows > 0 ? 'text-rose-600 font-semibold' : 'text-slate-500'}`}>
                        {batch.successRows ?? 0}/{batch.totalRows ?? 0} dòng · {batch.errorRows ?? 0} lỗi
                      </div>
                    </div>
                  </Link>
                </li>
              ))}
            </ul>
          )}
      </Panel>
    </>
  );
}
