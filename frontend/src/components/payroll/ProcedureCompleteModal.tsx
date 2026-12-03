import { useEffect, useState } from 'react';
import Modal from '../ui/Modal';
import Alert from '../ui/Alert';
import { procedureSlipApi } from '../../services/procedureSlipApi';
import type { ProcedureSlipDetail, ProcedureSlipListItem } from '../../types/procedureSlip';
import { formatDateOnly, todayVn } from '../../utils/format';
import {
  formatMinutesVn,
  formatTimeRangeVn,
  parseTimePointToMinutes,
} from '../../utils/procedureHelpers';

interface ProcedureCompleteModalProps {
  open: boolean;
  slip: ProcedureSlipListItem | ProcedureSlipDetail | null;
  onClose: () => void;
  onSuccess: (updated: ProcedureSlipDetail, message: string) => void;
}

function getNowVnMinutes(): number {
  const vnNow = new Date(Date.now() + 7 * 60 * 60 * 1000);
  return vnNow.getUTCHours() * 60 + vnNow.getUTCMinutes();
}

function formatDurationReadable(totalMins: number): string {
  const hours = Math.floor(totalMins / 60);
  const mins = totalMins % 60;
  if (hours === 0) return `${mins} phút`;
  if (mins === 0) return `${hours} giờ`;
  return `${hours} giờ ${mins} phút`;
}

export default function ProcedureCompleteModal({
  open,
  slip,
  onClose,
  onSuccess,
}: ProcedureCompleteModalProps) {
  const [note, setNote] = useState('');
  const [actualMinutes, setActualMinutes] = useState<number>(30);
  const [nowVnMin, setNowVnMin] = useState<number>(() => getNowVnMinutes());
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const machineSession =
    slip && 'activeOrLatestSession' in slip ? slip.activeOrLatestSession ?? null : null;
  const isMachineLocked = machineSession?.sessionStatus === 'machine_completed';
  const isSimulatedMachine = Boolean(isMachineLocked && machineSession?.isSimulated);

  useEffect(() => {
    if (!open || !slip) return;
    const currentVnMin = getNowVnMinutes();
    setNowVnMin(currentVnMin);
    setNote('');
    setError('');

    if (machineSession?.sessionStatus === 'machine_completed' && machineSession.actualDurationMinutes) {
      setActualMinutes(Math.max(1, machineSession.actualDurationMinutes));
    } else {
      const plannedDuration = slip.durationHours ? Math.max(1, Math.round(slip.durationHours * 60)) : 30;
      const isToday = slip.procedureDate?.slice(0, 10) === todayVn();
      const plannedStartMin = parseTimePointToMinutes(slip.startTime);

      if (isToday && plannedStartMin !== null) {
        const elapsed = currentVnMin - plannedStartMin;
        if (elapsed > 0) {
          setActualMinutes(Math.min(plannedDuration, elapsed));
        } else {
          setActualMinutes(Math.min(plannedDuration, 30));
        }
      } else {
        setActualMinutes(plannedDuration);
      }
    }

    const timer = window.setInterval(() => {
      setNowVnMin(getNowVnMinutes());
    }, 30000);
    return () => window.clearInterval(timer);
  }, [
    open,
    slip?.slipId,
    slip?.durationHours,
    slip?.procedureDate,
    slip?.startTime,
    machineSession?.sessionStatus,
    machineSession?.actualDurationMinutes,
  ]);

  if (!open || !slip) return null;

  const todayStr = todayVn();
  const slipDateStr = slip.procedureDate ? slip.procedureDate.slice(0, 10) : '';
  const isFutureProcedure = Boolean(slipDateStr && slipDateStr > todayStr);
  const isToday = slipDateStr === todayStr;

  const plannedStartMin = parseTimePointToMinutes(slip.startTime);
  const plannedEndMin = parseTimePointToMinutes(slip.endTime);
  const plannedRangeLabel =
    plannedStartMin !== null && plannedEndMin !== null && plannedEndMin > plannedStartMin
      ? formatTimeRangeVn(slip.startTime, slip.endTime)
      : null;

  const computedActualEndMin =
    plannedStartMin !== null && actualMinutes > 0
      ? Math.min(23 * 60 + 59, plannedStartMin + actualMinutes)
      : null;
  const computedActualRangeLabel =
    plannedStartMin !== null &&
    computedActualEndMin !== null &&
    computedActualEndMin > plannedStartMin
      ? `${formatMinutesVn(plannedStartMin)} - ${formatMinutesVn(computedActualEndMin)}`
      : null;

  const notReachedPlannedStart =
    !isSimulatedMachine && isToday && plannedStartMin !== null && nowVnMin < plannedStartMin;
  const maxAllowedMinutesToday =
    !isSimulatedMachine && isToday && plannedStartMin !== null ? Math.max(0, nowVnMin - plannedStartMin) : null;
  const exceedsCurrentTime =
    !isSimulatedMachine &&
    isToday &&
    plannedStartMin !== null &&
    computedActualEndMin !== null &&
    !notReachedPlannedStart &&
    computedActualEndMin > nowVnMin;

  const hasTimeBlock = isFutureProcedure || notReachedPlannedStart || exceedsCurrentTime;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (isFutureProcedure) {
      setError('Chưa đến ngày thực hiện ca thủ thuật, không thể xác nhận hoàn thành sớm.');
      return;
    }
    if (notReachedPlannedStart && plannedStartMin !== null) {
      setError(
        `Hiện tại mới là ${formatMinutesVn(nowVnMin)}, chưa đến giờ lịch hẹn (${formatMinutesVn(plannedStartMin)}) nên chưa thể xác nhận hoàn thành ca.`
      );
      return;
    }
    if (exceedsCurrentTime && computedActualEndMin !== null && maxAllowedMinutesToday !== null) {
      setError(
        `Thời gian kết thúc thực tế (${formatMinutesVn(computedActualEndMin)}) vượt quá giờ hiện tại (${formatMinutesVn(nowVnMin)}). Thời lượng tối đa hợp lệ lúc này là ${Math.max(1, maxAllowedMinutesToday)} phút.`
      );
      return;
    }

    setError('');
    setSubmitting(true);
    try {
      const actualDurationHours =
        actualMinutes > 0 ? Math.round((actualMinutes / 60) * 100) / 100 : undefined;
      const updated = await procedureSlipApi.completeSlip(slip.slipId, {
        note: note.trim() || undefined,
        actualDurationHours,
        actualDurationMinutes: actualMinutes > 0 ? actualMinutes : undefined,
      });
      const message = `Bác sĩ đã xác nhận hoàn thành ca thủ thuật ${slip.slipNumber} thành công!`;
      setNote('');
      onSuccess(updated, message);
    } catch (err: unknown) {
      setError(
        err instanceof Error ? err.message : 'Không thể xác nhận hoàn thành ca thủ thuật.'
      );
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Modal
      title={`Xác nhận hoàn thành ca thủ thuật: ${slip.slipNumber}`}
      onClose={onClose}
      busy={submitting}
      maxWidth="640px"
    >
      <form onSubmit={handleSubmit} className="px-6 py-5 space-y-4 text-sm">
        {/* Thông tin ca thủ thuật */}
        <div className="rounded-xl border border-emerald-200 bg-gradient-to-br from-emerald-50/90 to-teal-50/50 p-4 shadow-sm">
          <div className="flex items-center justify-between gap-2 pb-2.5 border-b border-emerald-200/70">
            <div className="font-bold text-sm text-emerald-950">
              {slip.serviceName}
            </div>
            <span className="shrink-0 inline-flex items-center px-2.5 py-0.5 rounded-full text-[11px] font-semibold bg-indigo-100 text-indigo-800 border border-indigo-200">
              Đang thực hiện
            </span>
          </div>
          <div className="grid grid-cols-2 gap-x-4 gap-y-2 pt-2.5 text-xs text-slate-700">
            <div>
              <span className="text-slate-500">Mã bệnh nhân:</span>{' '}
              <strong className="font-mono text-slate-900">{slip.patientCode || '—'}</strong>
            </div>
            <div>
              <span className="text-slate-500">Khoa / Phòng:</span>{' '}
              <strong className="text-slate-900">{slip.departmentName || '—'}</strong>
            </div>
            <div>
              <span className="text-slate-500">Ngày thực hiện:</span>{' '}
              <strong className="text-slate-900">{formatDateOnly(slip.procedureDate)}</strong>
            </div>
            <div>
              <span className="text-slate-500">Khung giờ dự kiến:</span>{' '}
              <strong className="text-sky-800">{plannedRangeLabel || 'Chưa gắn giờ'}</strong>
            </div>
          </div>
        </div>

        {isFutureProcedure && (
          <Alert variant="error">
            Ca thủ thuật có ngày thực hiện trong tương lai ({formatDateOnly(slip.procedureDate)}). Chỉ có thể xác nhận hoàn thành từ ngày thực hiện trở đi.
          </Alert>
        )}

        {notReachedPlannedStart && plannedStartMin !== null && (
          <Alert variant="warning">
            Hiện tại mới là <strong>{formatMinutesVn(nowVnMin)}</strong>, chưa đến giờ bắt đầu theo lịch hẹn (
            <strong>{formatMinutesVn(plannedStartMin)}</strong>). Vui lòng quay lại xác nhận sau khi ca bắt đầu theo lịch.
          </Alert>
        )}

        {exceedsCurrentTime && computedActualEndMin !== null && maxAllowedMinutesToday !== null && (
          <Alert variant="error">
            Thời gian kết thúc thực tế (<strong>{formatMinutesVn(computedActualEndMin)}</strong>) không thể vượt quá giờ hiện tại (
            <strong>{formatMinutesVn(nowVnMin)}</strong>). Tính từ giờ lịch hẹn, thời lượng tối đa hợp lệ lúc này là{' '}
            <strong>{Math.max(1, maxAllowedMinutesToday)} phút</strong>.
          </Alert>
        )}

        {error && <Alert variant="error">{error}</Alert>}

        {/* Thời lượng thực tế */}
        {isMachineLocked && machineSession ? (
          <div className="rounded-xl border border-indigo-200 bg-indigo-50/70 p-4 space-y-2">
            <div className="flex items-center justify-between gap-2 flex-wrap">
              <span className="text-xs font-bold text-indigo-950">
                🔒 Thời lượng đã đồng bộ & khóa từ Máy thủ thuật
              </span>
              <span className="inline-flex items-center px-2 py-0.5 rounded-md text-[11px] font-mono font-semibold bg-white border border-indigo-200 text-indigo-800">
                {machineSession.machineCode} · {machineSession.machineName}
              </span>
            </div>
            <div className="grid grid-cols-2 gap-2 text-xs text-indigo-950 pt-1">
              <div>
                <span className="text-indigo-700">Thời lượng máy đo:</span>{' '}
                <strong className="font-bold">
                  {actualMinutes} phút ({formatDurationReadable(actualMinutes)})
                </strong>
              </div>
              <div>
                <span className="text-indigo-700">Khung giờ thực tế:</span>{' '}
                <strong className="font-mono font-bold">
                  {machineSession.actualStartTimeText && machineSession.actualEndTimeText
                    ? `${machineSession.actualStartTimeText} - ${machineSession.actualEndTimeText}`
                    : computedActualRangeLabel || '—'}
                </strong>
              </div>
            </div>
            <p className="text-[11px] text-indigo-700 m-0">
              Thời lượng được lấy trực tiếp từ phiên chạy máy để đảm bảo minh bạch tính hoa hồng. Bạn chỉ cần nhập ghi chú lâm sàng rồi bấm Xác nhận hoàn thành.
            </p>
          </div>
        ) : (
        <div className="rounded-xl border border-slate-200 bg-slate-50/70 p-4 space-y-3">
          <div className="flex items-center justify-between gap-2 flex-wrap">
            <label className="text-xs font-bold text-slate-800">
              Thời lượng thực tế ca thủ thuật (Phút) <span className="text-rose-500">*</span>
            </label>
            {isToday && (
              <span className="inline-flex items-center gap-1 text-[11px] font-medium px-2 py-0.5 rounded-md bg-white border border-slate-200 text-slate-600">
                Giờ hiện tại: <strong className="text-slate-900">{formatMinutesVn(nowVnMin)}</strong>
              </span>
            )}
          </div>

          <div className="flex items-center gap-3 flex-wrap">
            <div className="flex items-center gap-2">
              <input
                type="number"
                min={1}
                max={maxAllowedMinutesToday !== null && maxAllowedMinutesToday > 0 ? maxAllowedMinutesToday : 1440}
                required
                value={actualMinutes}
                onChange={(e) => setActualMinutes(Math.max(1, parseInt(e.target.value, 10) || 1))}
                className="w-28 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm font-bold text-slate-900 focus:border-emerald-500 focus:ring-1 focus:ring-emerald-500"
              />
              <span className="text-xs text-slate-600 font-medium">
                phút <span className="text-slate-400">({formatDurationReadable(actualMinutes)})</span>
              </span>
            </div>

            {isToday && maxAllowedMinutesToday !== null && maxAllowedMinutesToday > 0 && (
              <button
                type="button"
                onClick={() => setActualMinutes(maxAllowedMinutesToday)}
                className="ml-auto text-[11px] px-2.5 py-1 rounded-md border border-sky-300 bg-sky-50 text-sky-800 hover:bg-sky-100 font-semibold cursor-pointer transition-colors"
              >
                Tính đến hiện tại ({maxAllowedMinutesToday}p)
              </button>
            )}
          </div>

          <div className="flex items-center gap-1.5 flex-wrap">
            <span className="text-[11px] text-slate-500 mr-1">Chọn nhanh:</span>
            {[15, 30, 45, 60, 90, 120].map((mins) => {
              const disabledChip =
                maxAllowedMinutesToday !== null && mins > maxAllowedMinutesToday;
              return (
                <button
                  key={mins}
                  type="button"
                  disabled={disabledChip}
                  title={
                    disabledChip
                      ? `Vượt quá giờ hiện tại (${formatMinutesVn(nowVnMin)})`
                      : `Chọn ${mins} phút`
                  }
                  onClick={() => setActualMinutes(mins)}
                  className={`text-[11px] px-2.5 py-1 rounded-md border font-semibold transition-colors ${
                    disabledChip
                      ? 'border-slate-200 bg-slate-100 text-slate-400 cursor-not-allowed opacity-60'
                      : actualMinutes === mins
                      ? 'border-emerald-600 bg-emerald-600 text-white cursor-pointer shadow-xs'
                      : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-100 cursor-pointer'
                  }`}
                >
                  {mins}p
                </button>
              );
            })}
          </div>

          {computedActualRangeLabel && (
            <div
              className={`rounded-lg border px-3 py-2.5 text-xs flex items-center justify-between gap-2 flex-wrap ${
                exceedsCurrentTime
                  ? 'border-rose-200 bg-rose-50 text-rose-900'
                  : 'border-sky-200 bg-sky-50/90 text-sky-900'
              }`}
            >
              <div>
                <span>Khung giờ bận thực tế sẽ cập nhật: </span>
                <strong className="font-bold">{computedActualRangeLabel}</strong>
              </div>
              {plannedRangeLabel && plannedRangeLabel !== computedActualRangeLabel && (
                <span className="text-[11px] opacity-80">
                  Dự kiến ban đầu: <strong>{plannedRangeLabel}</strong>
                </span>
              )}
            </div>
          )}
        </div>
        )}

        {/* Ghi chú */}
        <div>
          <label className="block text-xs font-bold text-slate-800 mb-1.5">
            Ghi chú kết quả / Hoàn thành ca thủ thuật <span className="font-normal text-slate-400">(Tùy chọn)</span>
          </label>
          <textarea
            rows={3}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder="VD: Ca thủ thuật đã thực hiện thành công, bệnh nhân ổn định và ra về an toàn..."
            className="w-full rounded-lg border border-slate-300 p-2.5 text-sm focus:border-emerald-500 focus:ring-1 focus:ring-emerald-500"
          />
        </div>

        <div className="flex items-center justify-end gap-2.5 pt-3 border-t border-slate-200">
          <button
            type="button"
            className="button"
            disabled={submitting}
            onClick={onClose}
          >
            Hủy
          </button>
          <button
            type="submit"
            disabled={submitting || hasTimeBlock}
            className="button primary bg-emerald-600 hover:bg-emerald-700 text-white font-semibold disabled:opacity-50 disabled:cursor-not-allowed"
          >
            {submitting ? 'Đang xác nhận...' : 'Xác nhận hoàn thành ca'}
          </button>
        </div>
      </form>
    </Modal>
  );
}
