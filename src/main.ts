import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { getCurrentWindow } from '@tauri-apps/api/window';
import './theme.css';
import './main.css';
import {
  AppStateDto,
  AppUpdateStatus,
  DeepseekModelUsage,
  DeepseekResult,
  DeepseekUsage,
  ExtraInfo,
  KimiCacheWindow,
  KimiUsage,
  ProviderTab,
  QuotaCard,
  QuotaResult,
  QuotaWindow,
  QuotaWindowKind,
  SHADOW_ROOM,
  UpdateStatus,
  clampPercent,
  cliBadgeVisible,
  cliVersionText,
  fmtCount,
  fmtHitRate,
  fmtMoney,
  fmtPct,
  fmtTokens,
  fmtUpdated,
  fmtYuan,
  formatReset,
  initTheme,
  isLowBalance,
  isLowCacheHit,
  panelUpdateBadge,
  quotaLayout,
} from './common';

function el<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T;
}

// ---- Module state: both providers stay rendered, the tab decides what shows ----

let tab: ProviderTab = 'kimi';
let quota: QuotaResult | null = null;
let deepseek: DeepseekResult | null = null;
/** Last currency the balance block reported. `UsageInfo` has no currency of its
    own, so a USD account must not fall back to `¥` when the balance half happens
    to be missing on this refresh (a key was just cleared, a balance fetch failed). */
let lastCurrency = 'CNY';
let kimiUsage: KimiUsage | null = null;

// ---- Rendering: Kimi (quota windows, Extra Usage, cache) ----

interface QuotaCardNodes {
  pct: HTMLElement;
  fill: HTMLElement;
  reset: HTMLElement;
}

/** One readout card. Labels are the fixed strings from `quotaLayout()`; every
    value is written with textContent (PLAN §5.1). */
function buildQuotaCard(card: QuotaCard, secondary: boolean): { root: HTMLElement; nodes: QuotaCardNodes } {
  const root = document.createElement('div');
  root.className = secondary ? 'field secondary' : 'field';
  root.dataset.kind = card.kind;
  const label = document.createElement('div');
  label.className = 'label';
  label.textContent = card.label;
  const num = document.createElement('div');
  num.className = 'num';
  const pct = document.createElement('b');
  const unit = document.createElement('span');
  unit.className = 'unit';
  unit.textContent = '%';
  num.append(pct, unit);
  const bar = document.createElement('div');
  bar.className = 'bar';
  const fill = document.createElement('i');
  bar.append(fill);
  const reset = document.createElement('div');
  reset.className = 'note';
  root.append(label, num, bar, reset);
  return { root, nodes: { pct, fill, reset } };
}

function fillQuotaCard(nodes: QuotaCardNodes, seg: QuotaWindow): void {
  // The unit lives in the markup next to the number (D layout), so only the
  // rounded value is written here.
  nodes.pct.textContent = String(Math.round(seg.percent));
  nodes.fill.style.width = `${clampPercent(seg.percent)}%`;
  nodes.reset.textContent = seg.resetAt ? formatReset(seg.resetAt) : '';
}

// The same window list updates the existing card nodes so the 200ms bar
// transition still runs on every poll. `quotaCardOrder` changes only when the
// set/order of cards changes (including entering or leaving the placeholder).
const quotaCards = new Map<QuotaWindowKind, QuotaCardNodes>();
let quotaCardOrder = '';

/** Draw exactly the cards `quotaLayout()` names for the windows this response
    actually carried. The host is the one `.quota` grid in index.html; a
    secondary row is a compact, full-width Weekly card below the top pair. */
function renderQuotaWindows(windows: QuotaWindow[] | null | undefined): void {
  const host = el('quota-windows');
  const layout = quotaLayout(windows);
  host.classList.toggle('has-secondary', layout.rows.length > 1);
  if (layout.placeholder) {
    quotaCards.clear();
    quotaCardOrder = '';
    if (host.children.length === 1 && host.firstElementChild?.classList.contains('placeholder')) {
      return;
    }
    const field = document.createElement('div');
    field.className = 'field placeholder';
    const num = document.createElement('div');
    num.className = 'num';
    const dash = document.createElement('b');
    dash.textContent = '--';
    num.append(dash);
    field.append(num);
    host.replaceChildren(field);
    return;
  }
  const byKind = new Map<QuotaWindowKind, QuotaWindow>();
  for (const seg of windows ?? []) {
    if (!byKind.has(seg.kind)) byKind.set(seg.kind, seg);
  }
  const order = layout.rows.map((row) => row.map((card) => card.kind).join(',')).join('|');
  if (order === quotaCardOrder) {
    for (const row of layout.rows) {
      for (const card of row) {
        const nodes = quotaCards.get(card.kind);
        const seg = byKind.get(card.kind);
        if (nodes && seg) fillQuotaCard(nodes, seg);
      }
    }
    return;
  }
  quotaCards.clear();
  const fragment = document.createDocumentFragment();
  layout.rows.forEach((row, rowIndex) => {
    for (const card of row) {
      const seg = byKind.get(card.kind);
      if (!seg) continue;
      const { root, nodes } = buildQuotaCard(card, rowIndex > 0);
      fillQuotaCard(nodes, seg);
      quotaCards.set(card.kind, nodes);
      fragment.append(root);
    }
  });
  host.replaceChildren(fragment);
  quotaCardOrder = order;
}

function renderExtra(extra: ExtraInfo | null | undefined): void {
  const balance = el('extra-balance');
  const monthlyPanel = el('extra-monthly');
  if (!extra) {
    balance.textContent = '--';
    monthlyPanel.hidden = true;
    return;
  }
  if (extra.state === 'Ready') {
    balance.textContent = extra.balanceCents != null ? fmtYuan(extra.balanceCents) : '--';
  } else if (extra.state === 'NoData') {
    balance.textContent = 'No data';
  } else {
    balance.textContent = 'Not activated';
  }
  if (extra.monthlyEnabled && extra.monthlyLimitCents != null && extra.monthlyLimitCents > 0 && extra.monthlyUsedCents != null) {
    const p = clampPercent((extra.monthlyUsedCents / extra.monthlyLimitCents) * 100);
    el('extra-fill').style.width = `${p}%`;
    el('extra-monthly-text').textContent =
      `Used ${fmtYuan(extra.monthlyUsedCents)} this month / ${fmtYuan(extra.monthlyLimitCents)} limit`;
    monthlyPanel.hidden = false;
  } else {
    monthlyPanel.hidden = true;
  }
}

function renderQuota(r: QuotaResult | null): void {
  quota = r;
  renderQuotaWindows(r?.windows);
  renderExtra(r?.extra);
  renderStamp();
  reportHeight();
}

// ---- Rendering: Kimi cache / decode figures (PLAN §5.1) ----
//
// These come from the CLI's own session logs, so the label says `local`: they
// cover this machine, not the account. Hidden entirely when no session has
// produced prompt tokens yet (a fresh install, or the first scan still running).

function renderCacheCell(
  prefix: 'week' | 'today',
  rate: number | null | undefined,
  window: KimiCacheWindow | undefined,
  suffix = '',
): void {
  const pct = el(`cache-${prefix}`);
  const fill = el(`cache-${prefix}-fill`);
  const note = el(`cache-${prefix}-note`);
  const num = el(`cache-${prefix}-num`);
  const requests = window?.requests ?? 0;
  note.textContent =
    (requests > 0 ? `${fmtCount(requests)} requests` : 'No requests') + suffix;
  if (rate == null) {
    pct.textContent = '--';
    fill.style.width = '0%';
    num.classList.remove('is-danger');
    return;
  }
  pct.textContent = fmtPct(rate) ?? '--';
  fill.style.width = `${clampPercent(rate)}%`;
  // Same threshold as the DeepSeek pane: a low hit rate is a failure, not a
  // gradient (PLAN §5.2).
  num.classList.toggle('is-danger', isLowCacheHit(rate));
}

function renderKimiUsage(u: KimiUsage | null): void {
  kimiUsage = u;
  const block = el('kimi-cache');
  const speed = el('kimi-speed');
  const week = u?.week?.hitRate ?? null;
  const today = u?.today?.hitRate ?? null;
  if (!u || (week == null && today == null)) {
    block.hidden = true;
    speed.hidden = true;
    reportHeight();
    return;
  }
  block.hidden = false;
  // This block is the only one on the panel that can go stale without saying so:
  // the quota header dates itself and the DeepSeek cache dates itself, but a
  // scan that stops (or panics) would leave yesterday's numbers looking fresh.
  const scanned = u.scannedAt ? ` · scanned ${fmtScanTime(u.scannedAt)}` : '';
  renderCacheCell('week', week, u.week, scanned);
  renderCacheCell('today', today, u.today);

  const tps = u.week?.decodeTps ?? null;
  if (tps == null) {
    speed.hidden = true;
  } else {
    speed.hidden = false;
    el('speed-value').textContent = `${tps.toFixed(1)} tok/s`;
    const first = u.week?.firstTokenMs;
    const calls = fmtCount(u.week?.calls ?? 0);
    el('speed-note').textContent =
      first != null
        ? `First token ${(first / 1000).toFixed(2)} s · ${calls} calls`
        : `${calls} calls`;
  }
  reportHeight();
}

function renderVersion(u: UpdateStatus): void {
  el('cli-version').textContent = cliVersionText(u);
  el('badge').hidden = !cliBadgeVisible(u);
  reportHeight();
}

/** Quota Tray's own update (PLAN §5.4): a header badge next to the wordmark,
    the passive hint the tray tooltip also carries. Clicking it opens the
    latest release page — still a download the user performs. */
function renderAppUpdate(u: AppUpdateStatus): void {
  const badge = el<HTMLButtonElement>('app-badge');
  // One predicate for both surfaces (view.ts): the tray tooltip line also
  // demands a known version, because an "available" verdict without one names
  // nothing.
  const { visible, title } = panelUpdateBadge(u);
  badge.hidden = !visible;
  badge.title = title;
  reportHeight();
}

// ---- Rendering: DeepSeek (PLAN §3.1 / §5.2) ----

/** Without an API key nothing can work, so that one reads as configuration
    rather than as a failed fetch; every other code is a failure. */
const NO_API_KEY = 'no-api-key';
/** The DeepSeek usage token's counterpart, and the Kimi credential's: an
    unconfigured provider must not read as broken (PLAN §5.3). */
const NO_USER_TOKEN = 'no-user-token';
const NO_TOKEN = 'no-token';

/** A balance code the user has to fix. "Not configured" is configuration, not
    a failure (PLAN §5.3), so red stays off it in both balance branches. */
function balanceErrorIsFailure(code: string | null | undefined): boolean {
  return code != null && code !== NO_API_KEY && code !== NO_USER_TOKEN && code !== NO_TOKEN;
}

function balanceStatusText(code: string | null | undefined): string {
  switch (code) {
    case null:
    case undefined:
      return '';
    case NO_API_KEY:
      return 'Not configured';
    case 'key-invalid':
      return 'Key invalid';
    case 'rate-limited':
      return 'Rate limited';
    default:
      return 'Fetch failed';
  }
}

function usageHintText(code: string): string {
  switch (code) {
    case NO_USER_TOKEN:
      // No "balance only" suffix: the balance block above already says whether
      // it worked, and with both credentials missing it contradicts itself.
      return 'Usage token not configured';
    case 'token-expired':
      return 'Usage token expired — sign in again to sync';
    case 'rate-limited':
      return 'Usage was rate limited — retrying in 30s';
    default:
      return 'Usage fetch failed — retrying in 30s';
  }
}

/** One model row: name + month cost, token-share bar, tokens/cache + today. */
function modelRow(m: DeepseekModelUsage, maxTokens: number, currency: string): HTMLElement {
  const row = document.createElement('div');
  row.className = 'mrow';

  const main = document.createElement('div');
  main.className = 'mrow-main';
  const name = document.createElement('span');
  name.className = 'mname';
  // Model names are external data: textContent only, never innerHTML.
  const label = m.displayName || m.model;
  name.textContent = label;
  name.title = label; // the row ellipses a long official name
  const cost = document.createElement('span');
  cost.className = 'mcost';
  cost.textContent = fmtMoney(m.monthCost, currency);
  main.append(name, cost);

  const bar = document.createElement('div');
  bar.className = 'bar share';
  const fill = document.createElement('i');
  // Share by tokens, not money: the bar compares models with each other
  // (mirrors the WPF parent's MaxTokens basis).
  fill.style.width = `${clampPercent((m.monthTokens / maxTokens) * 100)}%`;
  bar.append(fill);

  const meta = document.createElement('div');
  meta.className = 'meta';
  const used = document.createElement('span');
  used.textContent = `${fmtTokens(m.monthTokens)} tok · `;
  const hit = document.createElement('span');
  hit.className = isLowCacheHit(m.cacheHitRate) ? 'hit is-bad' : 'hit';
  hit.textContent = fmtHitRate(m.cacheHitRate);
  used.append(hit);
  const today = document.createElement('span');
  today.textContent = `today ${fmtMoney(m.todayCost, currency)}`;
  meta.append(used, today);

  row.append(main, bar, meta);
  return row;
}

function renderModels(usage: DeepseekUsage, currency: string): void {
  const models = el('ds-models');
  const summary = el('ds-summary');
  const drift = el('ds-drift');
  const rows = usage.byModel;
  // PLAN §6.4 layer 4: an all-zero month that the raw body contradicts is a
  // shape drift, not a quiet month. The hint is its own line so live `today`
  // rows stay on screen; only the empty list is replaced.
  drift.hidden = !usage.usageSuspect;
  drift.textContent = usage.usageSuspect
    ? 'Usage may be incomplete — the response format may have changed. Check for updates in Settings.'
    : '';
  if (rows.length === 0) {
    models.className = 'hint';
    models.textContent = 'No usage data this month';
    // The drift line says the same thing more precisely; do not stack both.
    models.hidden = usage.usageSuspect === true;
    summary.hidden = true;
    return;
  }
  const maxTokens = Math.max(1, ...rows.map((m) => m.monthTokens));
  models.className = 'mrows';
  models.replaceChildren(...rows.map((m) => modelRow(m, maxTokens, currency)));
  models.hidden = false;
  el('ds-sum').textContent =
    `This month ${fmtMoney(usage.monthCost, currency)} · ${fmtTokens(usage.monthTokens)} tok`;
  el('ds-sum-today').textContent = `today ${fmtMoney(usage.todayCost, currency)}`;
  summary.hidden = false;
}

function renderDeepseek(r: DeepseekResult | null): void {
  deepseek = r;

  const totalNum = el('ds-total-num');
  const total = el('ds-total');
  const status = el('ds-status');
  const detail = el('ds-detail');
  const models = el('ds-models');
  const summary = el('ds-summary');

  // Balance and usage fail independently (PLAN §5.2): the balance block keeps
  // its own status, the model list keeps its own hint.
  const b = r?.balance ?? null;
  if (b) {
    lastCurrency = b.currency;
    total.textContent = fmtMoney(b.total, b.currency);
    totalNum.classList.toggle('is-danger', isLowBalance(b.total, b.isAvailable));
    // The number can be last-good while this refresh failed (PLAN §5.3); the
    // status line must then name the error instead of reading "Available" off
    // the stale `isAvailable` flag. Numbers stay, the status explains.
    const err = r?.balanceError ?? null;
    status.textContent =
      err != null ? balanceStatusText(err) : b.isAvailable ? 'Available' : 'Insufficient balance';
    status.classList.toggle('bad', err != null ? balanceErrorIsFailure(err) : !b.isAvailable);
    detail.textContent = `Granted ${fmtMoney(b.granted, b.currency)} · Topped up ${fmtMoney(b.toppedUp, b.currency)}`;
    detail.hidden = false;
  } else {
    const code = r?.balanceError ?? null;
    total.textContent = '--';
    totalNum.classList.remove('is-danger');
    status.textContent = balanceStatusText(code);
    // "Not configured" is configuration, not a failure: red is reserved for the
    // states the user has to fix (PLAN §5.3), and the header already paints this
    // one neutrally — the body must agree with it.
    status.classList.toggle('bad', balanceErrorIsFailure(code));
    detail.textContent = code === NO_API_KEY ? 'API key not set' : '';
    detail.hidden = detail.textContent === '';
  }

  // Error first: PLAN §5.2 replaces the whole usage block with one line for
  // every usage error. A refilled last-good month used to win this branch, so
  // "Usage token expired — sign in again to sync" was unreachable and the user
  // saw last month's numbers instead.
  if (r?.usageError) {
    models.className = 'hint bad';
    models.textContent = usageHintText(r.usageError);
    models.hidden = false;
    el('ds-drift').hidden = true;
    summary.hidden = true;
  } else if (r?.usage) {
    // Usage costs are yuan on the wire, but a USD account has to see `$` here
    // too: the balance block below already uses `currency`, and one pane must
    // not mix symbols. `UsageInfo` carries no currency of its own, so the
    // balance's is the account's (remembered when it was last seen).
    renderModels(r.usage, r.balance?.currency ?? lastCurrency);
  } else {
    // Nothing fetched yet: no rows, no hint, no hairline.
    models.replaceChildren();
    models.hidden = true;
    el('ds-drift').hidden = true;
    summary.hidden = true;
  }

  renderStamp();
  reportHeight();
}

// ---- Header stamp: it belongs to whichever provider tab is on screen ----

function renderStamp(force = false): void {
  // A data event can land mid-switch: `tab` already points at the incoming
  // provider while the outgoing pane is still on screen, so rendering here
  // would put the new provider's stamp over the old body — the mismatch this
  // used to have. `playTabSwitch` forces the flip at the cross-fade, and
  // `settleTab` catches up on anything that arrived during it.
  if (tabSwitching && !force) return;
  const stamp = el('last-updated');
  let text = '';
  let bad = false;
  if (tab === 'kimi') {
    if (quota) {
      if (quota.error === NO_TOKEN) {
        // Configuration, not a fault: `Not configured` is not red, because red
        // means "the fetch broke" (the plan's colour rule).
        text = 'Not configured';
      } else if (quota.error) {
        // "Fetch failed", not "Update failed": this is the quota fetch. The CLI
        // version check is a separate path (PLAN §5.3).
        text = 'Fetch failed';
        bad = true;
      } else {
        text = fmtUpdated(quota.fetchedAt);
      }
    }
  } else if (deepseek) {
    // Configuration states are `no-api-key` and `no-user-token`; anything else is
    // a real failure, and a real failure outranks "Not configured". With no API
    // key *and* an expired usage token the old order painted the neutral text
    // while the tray said `(fetch failed)` for the same payload (REVIEW-REPORT
    // L1) — and the expired token is the thing the user can fix.
    const configured = (error: string | null | undefined): boolean =>
      error == null || error === NO_API_KEY || error === NO_USER_TOKEN;
    if (!configured(deepseek.balanceError) || !configured(deepseek.usageError)) {
      text = 'Fetch failed';
      bad = true;
    } else if (
      deepseek.balanceError === NO_API_KEY &&
      deepseek.usageError === NO_USER_TOKEN
    ) {
      // Both halves are configuration states: nothing can be live, so the
      // neutral stamp is honest. A usage-only account is not this case — the
      // sign-in flow stores just the token, and its usage half is live.
      text = 'Not configured';
    } else {
      // At least one half is live: `no-api-key` beside live usage (sign-in
      // stores only the token), or `no-user-token` beside a live balance. The
      // stamp dates the provider; each block carries its own configuration hint.
      text = fmtUpdated(deepseek.fetchedAt);
    }
  }
  stamp.textContent = text;
  stamp.classList.toggle('bad', bad);
}

/** When the local scan ran: `14:52`, prefixed `M/D ` when it was an earlier day.
    Reuses the store-stamp rule so the whole panel dates itself the same way. */
function fmtScanTime(atIso: string): string {
  const d = new Date(atIso);
  if (Number.isNaN(d.getTime())) return '--';
  const hh = String(d.getHours()).padStart(2, '0');
  const mm = String(d.getMinutes()).padStart(2, '0');
  const now = new Date();
  const sameDay =
    d.getFullYear() === now.getFullYear() &&
    d.getMonth() === now.getMonth() &&
    d.getDate() === now.getDate();
  const day = sameDay ? '' : `${d.getMonth() + 1}/${d.getDate()} `;
  return `${day}${hh}:${mm}`;
}

// ---- Provider tab (PLAN §3.4 / §3.6) ----

function syncRadios(): void {
  document.querySelectorAll<HTMLInputElement>('input[name="provider"]').forEach((input) => {
    input.checked = input.value === tab;
  });
}

function applyPanes(): void {
  el('pane-kimi').hidden = tab !== 'kimi';
  el('pane-deepseek').hidden = tab !== 'deepseek';
}

function applyTab(): void {
  syncRadios();
  applyPanes();
}

// Tab-switch motion (PLAN §3.6). The numbers are WinUI's page-refresh set: the
// cell grows on the entrance curve (fast out, slow in) and shrinks on the exit
// curve (slow out, fast in); both panes cross-fade over the same 167ms on those
// two curves. The fade deliberately runs for the whole move instead of WinUI's
// 83ms `ControlFasterAnimationDuration`: the outgoing pane paints above the
// incoming one, so fading it early would expose a bare `--paper` band while the
// cell is still collapsing (DS → Kimi leaves ~190px of it for ~40ms). Windows
// never animates a top-level window's size frame by frame, so the window jumps
// once to the taller tab (invisible, see the CSS) and everything the eye follows
// happens inside the WebView.
const MOTION = {
  grow: 200, // Fluent durationNormal: 167ms is too tight for ~280px of travel
  shrink: 167, // ControlFastAnimationDuration
  fadeIn: 167,
  fadeOut: 167, // matches the shrink: the old content must cover the closing cell
  enter: 'cubic-bezier(0, 0, 0, 1)', // WinUI: fast out, slow in
  exit: 'cubic-bezier(1, 0, 1, 1)', // WinUI: slow out, fast in
};

// A switch owns the panes for ~200ms. `tabRun` is the same generation guard
// `hideGen` uses: timers and promises left over from a superseded switch must
// never settle the one on screen.
let tabRun = 0;
let tabSwitching = false;
let tabStarted = false;
let tabAnims: Animation[] = [];

const reducedMotion = (): boolean =>
  window.matchMedia('(prefers-reduced-motion: reduce)').matches;

function nextFrame(): Promise<void> {
  return new Promise((resolve) => requestAnimationFrame(() => resolve()));
}

/** Drop every trace of an in-flight switch without deciding what shows. */
function resetTabMotion(): void {
  tabSwitching = false;
  tabStarted = false;
  // Supersede a coroutine still parked on a frame: the fallback timer can settle
  // a switch while the panel is hidden (rAF pauses), and without this the
  // coroutine would wake up later and replay a stale pair of heights into the
  // freshly shown window.
  tabRun += 1;
  for (const anim of tabAnims) anim.cancel();
  tabAnims = [];
  const panes = document.querySelector<HTMLElement>('.panes');
  if (panes) panes.style.height = '';
  for (const id of ['pane-kimi', 'pane-deepseek']) {
    const pane = el(id);
    pane.style.opacity = '';
    pane.classList.remove('pane-leaving');
  }
}

/** Snap to the current `tab`. This is the end of a switch and the escape hatch
    for a second click that lands while the first one is still running. It fixes
    the panes only: the radio is owned by `switchTab`, which has already moved on
    to the new tab by then — re-syncing it here would snap the segmented control
    back to the tab the user just left. */
function settleTab(): void {
  if (!tabSwitching) return;
  resetTabMotion();
  applyPanes();
  // Data that landed during the switch was held back by the stamp guard; the
  // pane is now the incoming one, so this is the first moment it is true.
  renderStamp();
  reportHeight();
}

function switchTab(next: ProviderTab): void {
  if (next === tab) return;
  settleTab(); // a click inside the previous 200ms lands first, without motion
  const prev = tab;
  tab = next;
  // The segmented control follows the click immediately (that IS the feedback);
  // the header stamp belongs to the content, so it flips with the panes instead
  // (see playTabSwitch) — otherwise the stamp reads "DeepSeek" for the frames
  // the body is still Kimi.
  syncRadios();
  invoke('set_active_tab', { tab }).catch(() => undefined);

  const panes = document.querySelector<HTMLElement>('.panes');
  const root = document.getElementById('root');
  if (!panes || !root || reducedMotion()) {
    applyPanes();
    renderStamp();
    reportHeight();
    return;
  }
  // The generation is bumped here, synchronously, so the rejection handler below
  // can tell "my switch failed" from "a newer switch is running and I must not
  // touch it" — the one recovery path a bare `catch` would get wrong.
  const run = ++tabRun;
  playTabSwitch(run, prev, next, panes, root).catch(() => {
    if (tabSwitching && run === tabRun) settleTab();
  });
}

async function playTabSwitch(
  run: number,
  prev: ProviderTab,
  next: ProviderTab,
  panes: HTMLElement,
  root: HTMLElement,
): Promise<void> {
  const outgoing = el(prev === 'kimi' ? 'pane-kimi' : 'pane-deepseek');
  const incoming = el(next === 'kimi' ? 'pane-kimi' : 'pane-deepseek');

  // Both layouts are measured inside one task, so nothing paints in between:
  // the outgoing pane leaves the flow first, which lets the incoming one alone
  // decide the height (PLAN §3.6 — an in-flow pair measures the taller pane and
  // would size the window for the tab that is not on screen).
  const h0 = root.offsetHeight;
  const p0 = panes.offsetHeight;
  // Header + footer + the card's 2px border, measured off the CONTENT height:
  // `h0` is the capped box once `.clamped` is on, and `h0 - p0` would then
  // under-report the chrome and make every later height too small.
  const chrome = root.scrollHeight + 2 - p0;
  outgoing.classList.add('pane-leaving');
  incoming.hidden = false;
  incoming.style.opacity = '0';
  panes.style.height = `${p0}px`; // pin at the old height while the card animates
  tabSwitching = true;
  // With `.panes` pinned, the live height of the incoming tab has to be asked of
  // the pane itself. Read at use time, never once: a poll tick can add rows while
  // the window resize is in flight, and a stale end keyframe would clip the new
  // rows until the settle snaps them in.
  const cardHeight = (): number => chrome + incoming.offsetHeight;

  // Window first, content second: it has to be tall enough for the card to grow
  // into before the first animated frame, or the card's top edge — and the tab
  // the user just clicked — gets cut by the window edge. The extra room appears
  // above a card whose bottom edge is anchored, so this jump cannot be seen.
  // A switch cut short by a hide still has to settle: rAF pauses for a hidden
  // page, so the frame awaited below may not arrive until the panel is visible
  // again. Only a coroutine that never reached the animation is rescued here —
  // a slow IPC that eventually starts one must not be cut off mid-flight (the
  // animation has its own end timer). `settleTab()` is idempotent, and a newer
  // switch bumps `run` first.
  window.setTimeout(() => {
    if (run === tabRun && !tabStarted) settleTab();
  }, MOTION.grow + 260);
  let target = Math.max(h0, cardHeight()) + SHADOW_ROOM;
  await invoke('panel_height', { height: target }).catch(() => undefined);
  if (run !== tabRun) return;
  // The IPC reply means the size was applied, not that the WebView has resized
  // its viewport yet; a card that grows first gets clipped at the top. Wait for
  // the real viewport, capped so a stuck resize cannot stall the switch forever.
  for (let i = 0; i < 3 && window.innerHeight + 1 < target; i += 1) await nextFrame();
  if (run !== tabRun) return;
  // Content that arrived during the resize belongs to this animation, not to a
  // snap at the end: grow the window once more if the tab got taller meanwhile.
  const retarget = Math.max(h0, cardHeight()) + SHADOW_ROOM;
  if (retarget > target + 0.5) {
    target = retarget;
    await invoke('panel_height', { height: target }).catch(() => undefined);
    for (let i = 0; i < 3 && window.innerHeight + 1 < target; i += 1) await nextFrame();
    if (run !== tabRun) return;
  }
  // If the backend had to clamp the window (small work area), the card has to
  // cap itself BEFORE it grows past the window's top edge — the steady-state
  // toggle only runs at the settle, which would leave the header and the
  // provider tab clipped for the whole animation. The max matters: shrinking
  // FROM an overflowing tab stays capped until the animation has come down.
  root.classList.toggle(
    'clamped',
    Math.max(chrome + p0, cardHeight()) + SHADOW_ROOM > window.innerHeight + 1,
  );

  const end = incoming.offsetHeight;
  const grow = end > p0;
  // The header stamp belongs to the pane on screen, so it flips with it — not
  // with the radio, which moved the moment the user clicked. Forced: the guard
  // in `renderStamp` holds every other call until the switch settles.
  renderStamp(true);
  tabStarted = true;
  const card = panes.animate([{ height: `${p0}px` }, { height: `${end}px` }], {
    duration: grow ? MOTION.grow : MOTION.shrink,
    easing: grow ? MOTION.enter : MOTION.exit,
    fill: 'forwards',
  });
  const out = outgoing.animate([{ opacity: 1 }, { opacity: 0 }], {
    // Never longer than the cell's own move: `settleTab()` hides the pane when
    // the cell lands, so a fade still running then would pop. The invariant is
    // shrink <= fadeOut <= grow; the shrink matches, the grow has headroom.
    duration: Math.min(MOTION.fadeOut, grow ? MOTION.grow : MOTION.shrink),
    easing: MOTION.exit,
    fill: 'forwards',
  });
  const into = incoming.animate([{ opacity: 0 }, { opacity: 1 }], {
    duration: MOTION.fadeIn,
    easing: MOTION.enter,
    fill: 'forwards',
  });
  tabAnims = [card, out, into];

  const done = (): void => {
    if (run !== tabRun) return;
    settleTab();
  };
  card.finished.then(done).catch(() => undefined);
  // Timers keep firing when a hidden window throttles rAF, so hiding the panel
  // mid-switch can never leave the panes pinned at a stale height.
  window.setTimeout(done, (grow ? MOTION.grow : MOTION.shrink) + 60);
}

// ---- Content height reporting (PLAN §4) ----

// Measured synchronously, never through requestAnimationFrame: the panel
// renders while its window is still hidden (startup, and every quota-updated
// tick while hidden), and Chromium pauses rAF for hidden pages — an rAF-based
// report would only land after the window became visible, so the first show
// would use a stale height. Reading scrollHeight forces the layout we need.
// Only the active pane is laid out, so this is always the height of the tab on
// screen — except during a tab switch, where the window is deliberately held at
// the taller of the two tabs and `settleTab()` reports the final height itself.
function reportHeight(): void {
  if (tabSwitching) return;
  const root = document.getElementById('root');
  if (!root) return;
  // Report the CONTENT height, not the box: once `.clamped` is on, offsetHeight
  // is the cap and the backend would follow it down to nothing.
  const natural = root.scrollHeight + 2 + SHADOW_ROOM;
  invoke('panel_height', { height: natural })
    .catch(() => undefined)
    .then(() => {
      // Compare against the viewport AFTER the resize has landed: comparing
      // before it makes every growing tick flash a scrollbar for a frame (and
      // reflow the two columns by its width). The backend clamps to the work
      // area, so a genuinely too-short window still shows up here.
      requestAnimationFrame(() => {
        // A switch that started after this report owns the height: the pinned
        // `.panes` cell would measure the taller tab and the flag would flicker
        // off mid-animation. `settleTab()` reports the live height itself.
        if (tabSwitching) return;
        // Re-measure at frame time: several reports can land in one tick
        // (quota + cache), and a `natural` captured before the IPC round trip
        // would flip the flag onto content that has already changed again.
        const live = root.scrollHeight + 2 + SHADOW_ROOM;
        root.classList.toggle('clamped', live > window.innerHeight + 1);
      });
    });
}

// ---- Show/hide animation (SPEC 15.1 / 15.2) ----

// Generation counter: a pending hide timer must not fire after a newer
// show/hide, or a rapid hide→show→hide sequence would cut the last hide
// animation short.
let hideGen = 0;

function playShow(): void {
  hideGen++; // supersede any pending hide timer
  document.body.classList.remove('leave');
  // Force reflow so the enter transition always restarts from the initial state
  void document.body.offsetWidth;
  document.body.classList.add('enter');
  reportHeight(); // keep the bottom-anchored size in step with content
}

function playHide(): void {
  const gen = ++hideGen;
  document.body.classList.remove('enter');
  document.body.classList.add('leave');
  // Fade-out takes 130ms; tell the backend to actually hide the window afterwards
  window.setTimeout(() => {
    if (gen !== hideGen) return; // superseded by a newer show/hide
    invoke('finish_hide_panel').catch(() => undefined);
    document.body.classList.remove('leave');
  }, 170);
}

// ---- Bootstrap ----

window.addEventListener('DOMContentLoaded', async () => {
  // Register listeners BEFORE any other await (including initTheme's) so an
  // early backend event — panel-show, quota-updated, deepseek-updated — can
  // never be missed.
  // Started together, not awaited one by one: each `listen` is its own IPC round
  // trip, and an event that lands between two of them would be dropped (skills.ts
  // registers the same way for the same reason). `panel-hide` is the expensive
  // one to lose — it never calls `finish_hide_panel`, so the backend's re-entry
  // guard would keep every later hide a no-op until the next show.
  let quotaLive = false;
  let updateLive = false;
  let appUpdateLive = false;
  let deepseekLive = false;
  let usageLive = false;
  const ready = Promise.all([
    listen<QuotaResult>('quota-updated', (e) => {
      quotaLive = true;
      renderQuota(e.payload);
    }),
    listen<DeepseekResult>('deepseek-updated', (e) => {
      deepseekLive = true;
      renderDeepseek(e.payload);
    }),
    listen<KimiUsage>('kimi-usage-updated', (e) => {
      usageLive = true;
      renderKimiUsage(e.payload);
    }),
    listen<UpdateStatus>('update-status', (e) => {
      updateLive = true;
      renderVersion(e.payload);
    }),
    listen<AppUpdateStatus>('app-update-status', (e) => {
      appUpdateLive = true;
      renderAppUpdate(e.payload);
    }),
    listen('panel-show', () => playShow()),
    listen('panel-hide', () => playHide()),
  ]);

  // A failed `get_state` means no theme and no initial data — it must NOT take
  // the controls down with it. Every button below is wired regardless; without
  // this the panel renders numbers from the `*-updated` listeners but the tab
  // and the footer are dead, with no recovery path (PLAN §7).
  let state: AppStateDto | null = null;
  try {
    state = await initTheme();
  } catch {
    state = null;
  }
  // allSettled semantics: a torn-down webview must not stop the controls below
  // from being wired just because one subscription rejected.
  await Promise.allSettled([ready]);
  if (state) {
    // The persisted tab decides which pane is on screen BEFORE the first
    // measurement, so the window is never sized for the other provider
    // (PLAN §4) — `renderQuota` reports a height as its last act.
    tab = state.settings.activeTab === 'deepseek' ? 'deepseek' : 'kimi';
  }
  applyTab();
  // Same rule as the theme in `initTheme`: `get_state` is a round trip, and an
  // event that landed while it was in flight is newer than the snapshot. A
  // rejected `get_state` (state === null) still paints the neutral `--`
  // placeholder instead of leaving the quota area blank until an event arrives.
  if (!quotaLive) renderQuota(state ? state.quota : null);
  if (state) {
    if (!updateLive) renderVersion(state.update);
    if (!appUpdateLive) renderAppUpdate(state.appUpdate);
  }
  // Re-report once fonts have settled: the first measurement can precede the
  // final line heights and leave the window a few pixels off.
  window.setTimeout(reportHeight, 120);

  // The DeepSeek half of the initial state; `get_state` stays Kimi-sized
  // because the settings and skills windows do not need the usage list.
  invoke<DeepseekResult | null>('get_deepseek')
    .then((r) => {
      // Same rule as `get_state` above: an event that landed while this round
      // trip was in flight is newer than the snapshot (REVIEW-REPORT L2).
      if (!deepseekLive) renderDeepseek(r);
    })
    .catch(() => undefined);
  // Same for the local cache figures: the first scan may still be running, in
  // which case the block simply stays hidden until `kimi-usage-updated`.
  invoke<KimiUsage | null>('get_kimi_usage')
    .then((u) => {
      if (!usageLive) renderKimiUsage(u);
    })
    .catch(() => undefined);

  document.querySelectorAll<HTMLInputElement>('input[name="provider"]').forEach((input) => {
    input.addEventListener('change', () => {
      if (input.checked) switchTab(input.value === 'deepseek' ? 'deepseek' : 'kimi');
    });
  });

  el('btn-console').addEventListener('click', () => {
    invoke('open_console').catch(() => undefined);
  });
  el('btn-refresh').addEventListener('click', () => {
    invoke('refresh_now').catch(() => undefined);
  });
  el('btn-settings').addEventListener('click', () => {
    invoke('open_settings').catch(() => undefined);
  });
  el('btn-exit').addEventListener('click', () => {
    invoke('quit_app').catch(() => undefined);
  });
  el('version-row').addEventListener('click', () => {
    invoke('open_releases').catch(() => undefined);
  });
  el('app-badge').addEventListener('click', () => {
    invoke('open_latest_release').catch(() => undefined);
  });

  // A recovery reload rebuilds this page while its window stays visible, and no
  // panel-show follows a reload: #root would sit at opacity 0 inside a window
  // the user can still see and click. Paint the first frame only in that case —
  // at startup the window is hidden, and the fade must still play on the first
  // real show (PLAN §3.6).
  if (await getCurrentWindow().isVisible().catch(() => false)) {
    playShow();
  }
});
