import assert from 'node:assert/strict';
import { createServer } from 'vite';

const server = await createServer({
  server: { middlewareMode: true },
  appType: 'custom',
  // This test loads a single SSR module and closes before a browser dependency scan would finish.
  optimizeDeps: { noDiscovery: true, include: [] },
});
try {
  const { calculateWorkingDays, validateLeaveDates, getTodayInVietnam, formatVietnamDateTime } = await server.ssrLoadModule('/src/utils/leaveRules.ts');

  // Test 1: without a published schedule a lone Sunday still counts (the clinic works Mon–Sun)
  // 2026-11-01 is a Sunday
  assert.equal(calculateWorkingDays('2026-11-01', '2026-11-01', '2026-10-01'), 1);

  // Test 2: At 01:00 AM VN time, yesterday is rejected
  // Suppose UTC is 2026-10-27 18:00:00 (which is 2026-10-28 01:00:00 in Vietnam UTC+7)
  const utcDateAt1AmVn = new Date('2026-10-27T18:00:00Z');
  const todayInVn = getTodayInVietnam(utcDateAt1AmVn);
  assert.equal(todayInVn, '2026-10-28');

  // Yesterday relative to 2026-10-28 is 2026-10-27
  assert.throws(() => {
    calculateWorkingDays('2026-10-27', '2026-10-27', todayInVn);
  }, (err) => {
    assert.match(err.message, /Ngày bắt đầu nghỉ không được ở trong quá khứ/);
    return true;
  });

  // Test 3: an unpublished week counts every day: 2026-11-02 (Mon) to 2026-11-08 (Sun) = 7 days
  const days = calculateWorkingDays('2026-11-02', '2026-11-08', '2026-10-01');
  assert.equal(days, 7);

  // Test 3b: date validation used by the form before asking the backend for the schedule-based count
  assert.throws(() => validateLeaveDates('2026-11-05', '2026-11-04', '2026-10-01'), /Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu/);
  assert.throws(() => validateLeaveDates('2026-10-27', '2026-10-27', '2026-10-28'), /Ngày bắt đầu nghỉ không được ở trong quá khứ/);
  validateLeaveDates('2026-11-01', '2026-11-01', '2026-10-01'); // A lone Sunday is allowed here: the backend decides by schedule

  // Test 4: formatVietnamDateTime formats UTC to UTC+7
  const formatted = formatVietnamDateTime('2026-10-27T18:00:00Z');
  assert.equal(formatted, '28/10/2026 01:00');

  console.log('PASS: LeaveRules fallback day count (Mon–Sun), date validation and VN timezone 01:00 yesterday rejection.');
} finally {
  await server.close();
}
