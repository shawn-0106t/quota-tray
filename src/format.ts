// Pure formatting and thresholds (PLAN §5.2: money is always two decimals).
//
// Kept out of `common.ts` so `node --test` can import it: this module has no
// IPC, DOM or Tauri import, and `tests/frontend/format.test.ts` runs it without
// a browser. `common.ts` re-exports everything here, so existing imports from
// `./common` keep working.

/** Transparent shadow-fade room around a window card: 28px on each side (a
    margin in the settings/skills/menu windows, the `inset` of the panel's
    bottom-anchored card). Must match PANEL_MARGIN in src-tauri/src/panel.rs. */
export const SHADOW_ROOM = 56;

/** FormatReset: span = at - now, English countdown text. `now` is a parameter
    so the test can pin the clock; every caller keeps the default. */
export function formatReset(atIso: string, now: number = Date.now()): string {
  const spanMs = new Date(atIso).getTime() - now;
  if (Number.isNaN(spanMs)) return '';
  if (spanMs < 0) return 'Resets soon';
  const totalSec = Math.floor(spanMs / 1000);
  const days = Math.floor(totalSec / 86400);
  if (days >= 1) {
    const hours = Math.floor(totalSec / 3600) % 24;
    return `Resets in ${days}d ${hours}h`;
  }
  const totalHours = Math.floor(totalSec / 3600);
  if (totalHours >= 1) {
    const minutes = Math.floor(totalSec / 60) % 60;
    return `Resets in ${totalHours}h ${minutes}m`;
  }
  const minutes = Math.floor(totalSec / 60);
  return `Resets in ${Math.max(1, minutes)}m`;
}

/** FmtYuan: cents -> ¥, always two decimals — the panel never shows `¥10` or
    `¥8.2` next to `¥49.52` (user decision 2026-11-14). */
export function fmtYuan(cents: number): string {
  if (cents < 0) return '-' + fmtYuan(-cents);
  const yuan = Math.floor(cents / 100);
  const frac = cents % 100;
  return `¥${yuan}.${String(frac).padStart(2, '0')}`;
}

export function clampPercent(percent: number): number {
  return Math.min(100, Math.max(0, percent));
}

// ---- DeepSeek formatting and thresholds (PLAN §3.1 / §5.2) ----
//
// The DeepSeek payload carries money in YUAN (snapped to a 1e-8 yuan quantum),
// unlike Kimi's cents -> use fmtMoney, not fmtYuan.

/** Balance under this many yuan is a failure, not a number (PLAN §5.2). */
export const LOW_BALANCE_YUAN = 10;
/** Cache hit rate under this percentage is a failure (PLAN §5.2). */
export const LOW_CACHE_HIT = 60;

/** FmtMoney: DeepSeek money is yuan (not cents) — always two decimals, same
    rule as fmtYuan (user decision 2026-11-14). */
export function fmtMoney(yuan: number, currency = 'CNY'): string {
  const symbol = currency === 'USD' ? '$' : '¥';
  return symbol + yuan.toFixed(2);
}

/** FmtTokens: 1.33M / 284K / 96, two decimals at most and no trailing zeros. */
export function fmtTokens(tokens: number): string {
  const trim = (s: string): string => s.replace(/\.?0+$/, '');
  // The unit follows the *rounded* number, not the raw one: from 999,950 the
  // one-decimal K value rounds to 1000.0, and "1000K" is a thousand thousand —
  // it has to read 1M (REVIEW-REPORT L7).
  if (tokens >= 999_950) return `${trim((tokens / 1_000_000).toFixed(2))}M`;
  if (tokens >= 1_000) return `${trim((tokens / 1_000).toFixed(1))}K`;
  return String(tokens);
}

/** `cache 80%` (one decimal, no trailing zero); `cache --` when unknown. */
export function fmtHitRate(rate: number | null | undefined): string {
  if (rate == null) return 'cache --';
  return `cache ${rate.toFixed(1).replace(/\.0$/, '')}%`;
}

/** PLAN §5.2: an unavailable or nearly empty balance is red. */
export function isLowBalance(total: number, isAvailable: boolean): boolean {
  return !isAvailable || total < LOW_BALANCE_YUAN;
}

/** PLAN §5.2: a cache hit rate under 60% is red — low means wasted cache. */
export function isLowCacheHit(rate: number | null | undefined): boolean {
  return rate != null && rate < LOW_CACHE_HIT;
}

/** One decimal, trailing `.0` dropped: `99.4`, `100`. */
export function fmtPct(value: number | null | undefined): string | null {
  if (value == null) return null;
  return value.toFixed(1).replace(/\.0$/, '');
}

/** Thousands separator for request / call counts: `3,097`. */
export function fmtCount(value: number): string {
  return value.toLocaleString('en-US');
}

/** Panel stamp text for a fetch time: `Updated HH:MM` in local time, prefixed
 *  `M/D ` when the fetch happened on an earlier local day — a cache reused
 *  across a restart must not read as if it were fetched today (PLAN §5.2).
 *  `now` is a parameter so the test can pin the clock; callers keep the default. */
export function fmtUpdated(atIso: string, now: Date = new Date()): string {
  const d = new Date(atIso);
  if (Number.isNaN(d.getTime())) return '';
  const hh = String(d.getHours()).padStart(2, '0');
  const mm = String(d.getMinutes()).padStart(2, '0');
  const sameDay =
    d.getFullYear() === now.getFullYear() &&
    d.getMonth() === now.getMonth() &&
    d.getDate() === now.getDate();
  const day = sameDay ? '' : `${d.getMonth() + 1}/${d.getDate()} `;
  return `Updated ${day}${hh}:${mm}`;
}
