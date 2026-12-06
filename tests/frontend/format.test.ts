// Pure formatting and threshold tests. No DOM, no IPC, no build step:
// `node --test "tests/frontend/*.test.ts"` runs the files directly (Node 22.18+
// strips the TypeScript types); `tests/frontend/run.ts` is the portable entry
// point and the one CI uses. The cases are the behaviours that actually broke
// or that the panel's contract pins, not a coverage sweep.

import test from 'node:test';
import assert from 'node:assert/strict';
import {
  LOW_BALANCE_YUAN,
  LOW_CACHE_HIT,
  SHADOW_ROOM,
  clampPercent,
  fmtCount,
  fmtHitRate,
  fmtMoney,
  fmtPct,
  fmtTokens,
  fmtUpdated,
  fmtYuan,
  formatReset,
  isLowBalance,
  isLowCacheHit,
} from '../../src/format.ts';

test('fmtTokens switches to M at the rounded boundary (REVIEW-REPORT L7)', () => {
  // 999,950 is where the one-decimal K value rounds to 1000.0 -> "1000K" would
  // be a thousand thousand. The unit has to follow the rounded value.
  assert.equal(fmtTokens(999_949), '999.9K');
  assert.equal(fmtTokens(999_950), '1M');
  assert.equal(fmtTokens(1_000_000), '1M');
});

test('fmtTokens keeps at most two decimals and drops trailing zeros', () => {
  assert.equal(fmtTokens(1_330_000), '1.33M');
  assert.equal(fmtTokens(1_500), '1.5K');
  assert.equal(fmtTokens(284_000), '284K');
  assert.equal(fmtTokens(1_000), '1K');
  assert.equal(fmtTokens(96), '96');
  assert.equal(fmtTokens(0), '0');
});

test('fmtMoney is yuan, two decimals always, with the USD symbol', () => {
  assert.equal(fmtMoney(3), '¥3.00');
  assert.equal(fmtMoney(0), '¥0.00');
  assert.equal(fmtMoney(3.5), '¥3.50');
  assert.equal(fmtMoney(49.52), '¥49.52');
  assert.equal(fmtMoney(3, 'USD'), '$3.00');
});

test('fmtYuan is cents, two decimals always, and keeps the sign outside the symbol', () => {
  assert.equal(fmtYuan(0), '¥0.00');
  assert.equal(fmtYuan(300), '¥3.00');
  assert.equal(fmtYuan(1234), '¥12.34');
  assert.equal(fmtYuan(-150), '-¥1.50');
});

test('fmtHitRate drops a trailing .0 but keeps real decimals', () => {
  assert.equal(fmtHitRate(null), 'cache --');
  assert.equal(fmtHitRate(undefined), 'cache --');
  assert.equal(fmtHitRate(80), 'cache 80%');
  assert.equal(fmtHitRate(80.5), 'cache 80.5%');
  assert.equal(fmtHitRate(60), 'cache 60%');
});

test('thresholds match the PLAN §5.2 contract, and the boundary is inclusive', () => {
  assert.equal(LOW_BALANCE_YUAN, 10);
  assert.equal(LOW_CACHE_HIT, 60);

  assert.equal(isLowBalance(100, true), false);
  assert.equal(isLowBalance(10, true), false);
  assert.equal(isLowBalance(9.99, true), true);
  // An unavailable account is red whatever the number says.
  assert.equal(isLowBalance(100, false), true);

  assert.equal(isLowCacheHit(60), false);
  assert.equal(isLowCacheHit(59.9), true);
  assert.equal(isLowCacheHit(null), false);
  assert.equal(isLowCacheHit(undefined), false);
});

test('fmtPct is one decimal with no trailing zero, null when unknown', () => {
  assert.equal(fmtPct(99.4), '99.4');
  assert.equal(fmtPct(100), '100');
  assert.equal(fmtPct(0), '0');
  assert.equal(fmtPct(null), null);
  assert.equal(fmtPct(undefined), null);
});

test('fmtCount uses an en-US thousands separator', () => {
  assert.equal(fmtCount(3097), '3,097');
  assert.equal(fmtCount(0), '0');
});

test('clampPercent keeps bars inside the track', () => {
  assert.equal(clampPercent(-5), 0);
  assert.equal(clampPercent(105), 100);
  assert.equal(clampPercent(42), 42);
});

test('formatReset counts down in days, hours and minutes', () => {
  const now = Date.parse('2026-12-06T12:00:00Z');
  const at = (ms: number): string => new Date(now + ms).toISOString();

  assert.equal(formatReset(at((2 * 86400 + 18 * 3600) * 1000), now), 'Resets in 2d 18h');
  assert.equal(formatReset(at((3 * 3600 + 33 * 60) * 1000), now), 'Resets in 3h 33m');
  assert.equal(formatReset(at(5 * 60 * 1000), now), 'Resets in 5m');
  // Under a minute still reads as one minute, never "Resets in 0m".
  assert.equal(formatReset(at(30 * 1000), now), 'Resets in 1m');
  assert.equal(formatReset(at(-1000), now), 'Resets soon');
  assert.equal(formatReset('not-a-date', now), '');
});

const SHANGHAI_OFFSET = -480; // UTC+8, in getTimezoneOffset() minutes

test('the suite runs in Asia/Shanghai so UTC-field regressions are visible', () => {
  // `gates.sh` and both workflows export TZ=Asia/Shanghai. In a UTC process
  // `getHours` and `getUTCHours` return the same value, so every local-time
  // assertion below becomes a tautology — exactly how this coverage silently
  // disappeared once.
  assert.equal(
    new Date().getTimezoneOffset(),
    SHANGHAI_OFFSET,
    'run with TZ=Asia/Shanghai (gates.sh and the workflows do)',
  );
});

test('fmtUpdated adds the date only when the fetch was on an earlier day', () => {
  const now = new Date(2026, 11, 6, 18, 30);
  const sameDay = new Date(2026, 11, 6, 18, 14).toISOString();
  const previousDay = new Date(2026, 11, 5, 9, 5).toISOString();

  assert.equal(fmtUpdated(sameDay, now), 'Updated 18:14');
  assert.equal(fmtUpdated(previousDay, now), 'Updated 12/5 09:05');
  assert.equal(fmtUpdated('not-a-date', now), '');
});

test('fmtUpdated reads local calendar fields, not UTC ones', () => {
  // Local Dec 6 00:30 is still Dec 5 in UTC at UTC+8; an implementation that
  // read `getUTCDate()` would print 12/5 here.
  const now = new Date(2026, 11, 7, 12, 0);
  const early = new Date(2026, 11, 6, 0, 30).toISOString();
  assert.equal(fmtUpdated(early, now), 'Updated 12/6 00:30');
});

test('fmtUpdated keeps a fetch 30 minutes before local midnight on the previous day', () => {
  // 00:20 local Dec 7 vs 23:50 local Dec 6 are the same UTC day at UTC+8; a
  // `sameDay` that read UTC fields would print "Updated 23:50" with no date.
  const now = new Date(2026, 11, 7, 0, 20);
  const fetch = new Date(2026, 11, 6, 23, 50).toISOString();
  assert.equal(fmtUpdated(fetch, now), 'Updated 12/6 23:50');
});

test('fmtUpdated keeps the local month across New Year at UTC+8', () => {
  // Jan 1 00:30 local is still Dec 31 in UTC; a getUTCMonth/getUTCDate
  // implementation would print 12/31 here.
  const now = new Date(2027, 1, 1, 12, 0);
  const fetch = new Date(2027, 0, 1, 0, 30).toISOString();
  assert.equal(fmtUpdated(fetch, now), 'Updated 1/1 00:30');
});

test('the shadow room matches the backend constant', () => {
  // This pins the TypeScript side only. `scripts/check_docs.py` cross-checks it
  // against `PANEL_MARGIN` in `src-tauri/src/panel.rs`, which is the half a test
  // in this file cannot see; a one-sided change fails that gate.
  assert.equal(SHADOW_ROOM, 56);
});
