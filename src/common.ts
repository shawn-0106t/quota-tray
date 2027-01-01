import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import type { QuotaWindow } from './view';

// ---- Shared IPC types (mirrors src-tauri structs, camelCase) ----

export type ExtraState = 'NotActivated' | 'NoData' | 'Ready';

export interface ExtraInfo {
  state: ExtraState;
  balanceCents?: number | null;
  monthlyEnabled: boolean;
  monthlyUsedCents?: number | null;
  monthlyLimitCents?: number | null;
}

export interface QuotaResult {
  /** Only the windows the plan actually returned: at most one of each kind,
      ordered five_hour → weekly → monthly. */
  windows: QuotaWindow[];
  extra?: ExtraInfo | null;
  fetchedAt: string;
  error?: string | null;
}

export interface UpdateStatus {
  localVersion?: string | null;
  latestVersion?: string | null;
  updateAvailable: boolean;
  checkFailed: boolean;
  /** A Startup/Manual local CLI probe is in flight: show `Checking…`, not the
      previous version, and hide the badge until the answer lands. */
  checking: boolean;
}

/** DeepSeek payload (PLAN §5.2). Mirrors deepseek/mod.rs, camelCase. */
export interface DeepseekBalance {
  isAvailable: boolean;
  currency: string;
  total: number;
  granted: number;
  toppedUp: number;
}

export interface DeepseekModelUsage {
  model: string;
  /** Official vendor name when known; already resolved by the backend. */
  displayName: string;
  monthTokens: number;
  monthRequests: number;
  monthCost: number;
  /** 0-100; null when the model has no prompt tokens at all. */
  cacheHitRate?: number | null;
  todayTokens: number;
  todayCost: number;
}

export interface DeepseekUsage {
  monthTokens: number;
  monthRequests: number;
  monthCost: number;
  cacheHitRate?: number | null;
  todayTokens: number;
  todayCost: number;
  /** All aggregates are zero while the raw body still carries values: the
      response shape may have moved (PLAN §6.4 layer 4). The pane says so; the
      numbers are not changed. */
  usageSuspect?: boolean;
  /** Already filtered and capped at four by the backend: draw as-is. */
  byModel: DeepseekModelUsage[];
}

export interface DeepseekResult {
  balance?: DeepseekBalance | null;
  usage?: DeepseekUsage | null;
  /** Balance and usage fail independently (PLAN §5.2): one code each. */
  balanceError?: string | null;
  usageError?: string | null;
  fetchedAt: string;
}

// ---- Kimi local statistics (PLAN §5.1) ----
//
// Read from the CLI's own session logs, not from the quota API: `local` is part
// of the label in the pane, because these numbers cover this machine only.

export interface KimiCacheWindow {
  requests: number;
  /** Percent, 0-100; null when no prompt tokens were seen in the window */
  hitRate?: number | null;
  /** Output tokens per second of server decode time */
  decodeTps?: number | null;
  /** Mean time to first token, milliseconds */
  firstTokenMs?: number | null;
  /** Calls behind the two speed figures */
  calls: number;
}

export interface KimiUsage {
  week: KimiCacheWindow;
  today: KimiCacheWindow;
  scannedAt: string;
  files: number;
  scanMs: number;
}

export type ProviderTab = 'kimi' | 'deepseek';

export interface SettingsDto {
  theme: string; // system | light | dark
  refreshMinutes: number;
  autoStart: boolean;
  activeTab: string; // kimi | deepseek
}

export interface AppStateDto {
  quota: QuotaResult | null;
  update: UpdateStatus;
  /** Quota Tray's own version check (PLAN §5.4): drives the panel badge. */
  appUpdate: AppUpdateStatus;
  settings: SettingsDto;
  theme: string; // effective theme: light | dark
}

// ---- Settings window: read-only credential status (PLAN §4) ----
// Statuses only — a token or an API key never crosses this boundary.

export interface KimiCredentialStatus {
  /** oauth | api-key | none */
  source: string;
  /** Unix seconds, OAuth only */
  expiresAt?: number | null;
  /** An OAuth entry exists but is unusable and nothing took over */
  expired: boolean;
}

export interface DeepseekCredentialStatus {
  apiKey: boolean;
  userToken: boolean;
  /** env | file | undecryptable | none */
  source: string;
  /** A value came from the environment even when `source` is `file`. */
  env: boolean;
  /** Stored but DPAPI refused it: re-entry is the fix, per field. */
  apiKeyUnreadable: boolean;
  userTokenUnreadable: boolean;
  /** The pre-split private copy still holds values the other build reads, even
      when the shared copy is empty: a failed Clear left something behind. */
  privateCopyHoldsValues: boolean;
}

export interface CredentialStatus {
  kimi: KimiCredentialStatus;
  deepseek: DeepseekCredentialStatus;
  cliVersion?: string | null;
  latestVersion?: string | null;
  updateAvailable: boolean;
}

// ---- Settings window: Quota Tray's own version (PLAN §5.4) ----
// Check only. The app is a portable exe, so an update is a download the user
// performs; `current` comes from the build, so the row is right either way.

export interface AppUpdateStatus {
  current: string;
  latest?: string | null;
  updateAvailable: boolean;
  /** No answer, or a tag the backend could not read: retry, nothing is broken. */
  checkFailed: boolean;
  /** False until an answer exists at all — `latest: null` alone cannot say so. */
  checked: boolean;
}

// ---- Theme ----

export function applyTheme(theme: string): void {
  document.documentElement.dataset.theme = theme === 'dark' ? 'dark' : 'light';
}

/** Apply current effective theme and subscribe to live changes.
    Subscription first: `get_state` is an IPC round trip, and a theme change that
    lands during it would be lost (a WebView2 rebuild re-runs this path). */
export async function initTheme(): Promise<AppStateDto> {
  let live = false;
  const subscription = listen<string>('theme-changed', (e) => {
    live = true;
    applyTheme(e.payload);
  });
  const state = await invoke<AppStateDto>('get_state');
  // Apply the snapshot only if no live event has landed: `get_state` is a round
  // trip, and `theme_watch` emits on change only, so overwriting a newer event
  // with this stale value would park the window on the wrong theme until the OS
  // flipped again.
  if (!live) applyTheme(state.theme);
  // A failed subscription only costs the live theme updates; it must not throw
  // away the snapshot the caller needs for its tab and first render.
  await subscription.catch(() => undefined);
  return state;
}

// ---- Formatting and thresholds ----
//
// The pure helpers live in `format.ts` (no IPC or DOM imports, so `node --test`
// runs them without a browser). Re-exported here so every existing
// `from './common'` import keeps working and the windows still have one entry
// point. `view.ts` holds the equally pure label predicates the renderers use.
export * from './format';
export * from './view';
