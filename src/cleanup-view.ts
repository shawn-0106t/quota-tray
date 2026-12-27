// Pure view helpers for the local-data cleanup helper window (PLAN §5.5).
//
// No DOM, no IPC: the mappings from the backend's stable codes to the English
// labels live here so `tests/frontend/cleanup-view.test.ts` can pin them. The
// helper page (cleanup.ts) renders them with textContent only; item names
// (whitelisted file names) are data, never markup.

export type CleanupMode = 'normal' | 'portable';
export type CleanupRunState = 'idle' | 'running' | 'done';
export type CleanupStepId = 'wait' | 'app-files' | 'profile' | 'startup';
export type CleanupStepStateValue = 'pending' | 'active' | 'done' | 'failed';
export type CleanupOutcome = 'removed' | 'absent' | 'skipped' | 'failed';
export type CleanupItemKind =
  | 'wait'
  | 'app-files'
  | 'app-file'
  | 'webview-profile'
  | 'startup-entry';

export interface CleanupStep {
  id: CleanupStepId;
  state: CleanupStepStateValue;
}

/** Mirrors `cleanup::CleanupItemResult` (camelCase, optional `name`/`reason`). */
export interface CleanupItem {
  kind: CleanupItemKind;
  name?: string;
  outcome: CleanupOutcome;
  reason?: string;
}

/** Mirrors `cleanup::CleanupSnapshot`. */
export interface CleanupSnapshot {
  mode: CleanupMode;
  state: CleanupRunState;
  ok: boolean;
  steps: CleanupStep[];
  items: CleanupItem[];
}

/** Mirrors `LocalDataInfoDto`: what the settings confirmation dialog describes. */
export interface LocalDataInfo {
  mode: string;
}

/** The four progress rows, in execution order. */
export function stepLabel(mode: CleanupMode, id: CleanupStepId): string {
  switch (id) {
    case 'wait':
      return 'Wait for Quota Tray to exit';
    case 'app-files':
      return mode === 'portable'
        ? 'Remove app files beside QuotaTray.exe'
        : 'Remove settings, credentials and caches';
    case 'profile':
      return 'Delete the WebView2 profile';
    case 'startup':
      return 'Remove the startup entry';
  }
}

/** Text shown on the right of the active progress row. */
export function stepActiveLabel(id: CleanupStepId): string {
  switch (id) {
    case 'wait':
      return 'Waiting…';
    case 'app-files':
      return 'Removing…';
    case 'profile':
      return 'Deleting…';
    case 'startup':
      return 'Removing…';
  }
}

export function stepStateLabel(id: CleanupStepId, state: CleanupStepStateValue): string {
  switch (state) {
    case 'pending':
      return 'Waiting';
    case 'active':
      return stepActiveLabel(id);
    case 'done':
      return 'Done';
    case 'failed':
      return 'Failed';
  }
}

/**
 * One line of the result list. `app-file` rows carry the whitelisted file name
 * from the backend (data); every other label is UI wording selected by kind
 * (and, for `app-files`, the mode that decides the removed list).
 */
export function itemLabel(mode: CleanupMode, item: CleanupItem): string {
  switch (item.kind) {
    case 'wait':
      return 'Wait for Quota Tray to exit';
    case 'app-files':
      return mode === 'portable'
        ? 'App files beside QuotaTray.exe'
        : 'Settings, credentials and caches';
    case 'app-file':
      return item.name ?? 'App file';
    case 'webview-profile':
      return 'WebView2 profile';
    case 'startup-entry':
      return 'Startup entry';
  }
}

/**
 * Honest wording for each outcome. Failures name the concrete reason; a
 * skipped portable startup entry says why it was left alone; "not present" is
 * neutral, never a failure.
 */
export function itemStatus(item: CleanupItem): string {
  switch (item.outcome) {
    case 'removed':
      return 'Removed';
    case 'absent':
      return 'Not present';
    case 'skipped':
      switch (item.reason) {
        case 'other-copy':
          return 'Skipped — another copy';
        case 'unparseable':
          return 'Skipped — not this copy';
        case 'isolation':
          return 'Skipped (test mode)';
        default:
          return 'Skipped';
      }
    case 'failed':
      switch (item.reason) {
        case 'in-use':
          return 'Failed — in use';
        case 'access-denied':
          return 'Failed — access denied';
        case 'unsafe-path':
          return 'Failed — refused for safety';
        case 'still-running':
          return 'Failed — did not exit in time';
        case 'io-error':
          return 'Failed — I/O error';
        default:
          return 'Failed';
      }
  }
}

/** Failed items are the only ones painted with the failure colour. */
export function itemIsFailure(item: CleanupItem): boolean {
  return item.outcome === 'failed';
}

/** Skipped and already-absent rows stay neutral: nothing went wrong. */
export function itemIsNeutral(item: CleanupItem): boolean {
  return item.outcome === 'absent' || item.outcome === 'skipped';
}

/**
 * Whether a finished run failed only because Quota Tray did not exit within
 * the helper's bound: the result view tells the user nothing was removed and to
 * close the app before trying again.
 */
export function waitFailed(snapshot: CleanupSnapshot): boolean {
  return (
    snapshot.state === 'done' &&
    snapshot.items.some((item) => item.kind === 'wait' && item.outcome === 'failed')
  );
}

/** Progress bar width (0-100), measured like the prototype's checklist. */
export function progressPercent(steps: CleanupStep[]): number {
  if (steps.length === 0) return 0;
  const done = steps.filter((step) => step.state === 'done').length;
  const hasActive = steps.some((step) => step.state === 'active');
  return Math.min(100, ((done + (hasActive ? 0.45 : 0)) / steps.length) * 100);
}
