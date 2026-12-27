import type { PayslipDetail } from '../../types/payrollPeriod';

const quantity = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 });

export default function PayslipAttendance({ slip }: { slip: PayslipDetail }) {
  const adjustment = Math.round((slip.workDays - slip.mainWorkDays - slip.paidLeaveDays) * 100) / 100;
  const totals = [
    ['Công chuẩn', slip.standardWorkingDays],
    ['Thực tế làm việc', slip.mainWorkDays],
    ['Nghỉ hưởng lương', slip.paidLeaveDays],
    ['Nghỉ không hưởng lương', slip.unpaidLeaveDays],
  ] as const;

  return (
    <section aria-label="Chi tiết ngày công và nghỉ phép" className="overflow-hidden rounded-xl border border-slate-200 bg-white text-xs text-slate-700">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-teal-100 bg-teal-50 px-3.5 py-2 text-teal-900">
        <h3 className="font-bold">Chi tiết ngày công và nghỉ phép</h3>
        <span>Tổng công hưởng lương <strong className="ml-1 text-sm tabular-nums">{quantity.format(slip.workDays)}</strong></span>
      </div>
      <dl className="grid grid-cols-2 gap-3 border-b border-slate-200 px-3.5 py-2.5 sm:grid-cols-4">
        {totals.map(([label, value]) => (
          <div key={label}>
            <dt className="text-slate-600">{label}</dt>
            <dd className="mt-0.5 font-semibold tabular-nums text-slate-900">{quantity.format(value)} ngày</dd>
          </div>
        ))}
      </dl>
      <dl className="grid grid-cols-1 gap-x-6 px-3.5 py-1 sm:grid-cols-2">
        {slip.leaveBreakdown.map(leave => (
          <div key={leave.code} className="flex items-center justify-between gap-2 py-1.5">
            <dt>{leave.name}</dt>
            <dd className={leave.days ? 'shrink-0 font-semibold tabular-nums text-slate-900' : 'shrink-0 text-slate-500'}>
              {leave.days === null ? 'Chưa có dữ liệu' : `${quantity.format(leave.days)} ngày`}
            </dd>
          </div>
        ))}
      </dl>
      {adjustment !== 0 && (
        <p className="border-t border-slate-200 bg-slate-50 px-3.5 py-2">
          Chênh lệch giữa phiếu lương và dữ liệu chấm công, nghỉ phép hiện tại: {adjustment > 0 ? '+' : ''}{quantity.format(adjustment)} công.
        </p>
      )}
    </section>
  );
}
