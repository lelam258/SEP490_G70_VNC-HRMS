import { useMemo, useState } from 'react';
import type { PayslipDeductionItem } from '../../types/payrollPeriod';

type PenaltyDayRow = {
  date: string;
  minutesText: string;
  ruleText: string;
  amountText: string;
};

function parsePenaltyNotes(notes?: string | null): PenaltyDayRow[] {
  if (!notes || !notes.trim()) return [];
  return notes
    .split(';')
    .map((part) => part.trim())
    .filter(Boolean)
    .map((entry) => {
      // Structured format: "04/12/2026|Muộn 8p|Bác sĩ (6–10 phút: 50,000đ)|50,000đ"
      if (entry.includes('|')) {
        const [date = '—', minutesText = '', ruleText = '', amountText = ''] = entry.split('|').map((s) => s.trim());
        return { date, minutesText, ruleText, amountText };
      }
      // Legacy compact format: "04/12: 8p (50,000đ)"
      const match = entry.match(/^([^:]+):\s*(.+?)\s*\(([^)]+)\)$/);
      if (match) {
        return {
          date: match[1].trim(),
          minutesText: `Vi phạm ${match[2].trim()}`,
          ruleText: 'Đi muộn / về sớm không phép',
          amountText: match[3].trim(),
        };
      }
      return {
        date: '—',
        minutesText: entry,
        ruleText: '',
        amountText: '',
      };
    });
}

type Props = {
  deduction: PayslipDeductionItem;
  formattedAmount: string;
  variant?: 'accountant' | 'employee';
};

export default function AttendancePenaltyDropdownRow({
  deduction,
  formattedAmount,
  variant = 'accountant',
}: Props) {
  const [expanded, setExpanded] = useState(false);
  const rows = useMemo(() => parsePenaltyNotes(deduction.notes), [deduction.notes]);
  const hasDetails = rows.length > 0;

  return (
    <div
      className={
        variant === 'accountant'
          ? 'py-1 border-b border-dashed border-slate-200'
          : 'space-y-1.5'
      }
    >
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-1.5 min-w-0 flex-wrap">
          <span className={variant === 'accountant' ? 'text-slate-700 font-medium' : 'text-slate-700'}>
            {deduction.deductionName}
            {variant === 'accountant' ? ':' : ''}
          </span>
          {hasDetails && (
            <button
              type="button"
              onClick={() => setExpanded((prev) => !prev)}
              aria-expanded={expanded}
              style={{ minHeight: 'unset', padding: '2px 7px', margin: 0, width: 'auto' }}
              className="inline-flex items-center gap-1 rounded-full border border-rose-200 bg-rose-50 hover:bg-rose-100 text-[11px] font-semibold text-rose-700 transition-colors cursor-pointer"
            >
              <span>{expanded ? 'Thu gọn' : 'Chi tiết'}</span>
              <span aria-hidden="true" className="text-[10px] leading-none">
                {expanded ? '▲' : '▼'}
              </span>
            </button>
          )}
        </div>
        <strong
          className={
            variant === 'accountant'
              ? 'text-rose-700 tabular-nums shrink-0'
              : 'font-medium text-rose-700 tabular-nums shrink-0'
          }
        >
          {variant === 'employee' ? `-${formattedAmount}` : formattedAmount}
        </strong>
      </div>

      {expanded && hasDetails && (
        <div className="mt-1.5 rounded-lg border border-rose-200/80 bg-white overflow-hidden">
          <div className="px-2.5 py-1.5 bg-rose-50/70 border-b border-rose-100 text-[10.5px] font-semibold text-rose-800 flex items-center justify-between">
            <span>Chi tiết các ngày vi phạm không phép</span>
            <span>{rows.length} ngày</span>
          </div>
          <div className="divide-y divide-slate-100">
            {rows.map((item, idx) => (
              <div
                key={`${item.date}-${idx}`}
                className="px-2.5 py-1.5 flex items-start justify-between gap-2 text-[11px]"
              >
                <div className="min-w-0">
                  <div className="flex items-center gap-1.5 flex-wrap">
                    <span className="font-semibold text-slate-800 tabular-nums">{item.date}</span>
                    {item.minutesText && (
                      <span className="inline-flex items-center px-1.5 py-0.5 rounded bg-amber-50 border border-amber-200 text-amber-800 font-medium text-[10px]">
                        {item.minutesText}
                      </span>
                    )}
                  </div>
                  {item.ruleText && (
                    <div className="text-[10.5px] text-slate-500 mt-0.5 leading-snug">
                      {item.ruleText}
                    </div>
                  )}
                </div>
                {item.amountText && (
                  <span className="font-semibold text-rose-700 tabular-nums whitespace-nowrap shrink-0">
                    -{item.amountText}
                  </span>
                )}
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
