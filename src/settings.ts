import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import './theme.css';
import './settings.css';
import {
  AppStateDto,
  AppUpdateStatus,
  CredentialStatus,
  SHADOW_ROOM,
  UPDATE_CHECK_FAILED,
  appReleaseButtonVisible,
  appUpdateNote,
  appVersionText,
  initTheme,
} from './common';
import type { LocalDataInfo } from './cleanup-view';

function el<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T;
}

/** Report the card's content height so the backend can size and re-centre the
    window (PLAN §4). The card is content-sized, so this needs no constant.

    Measured, not read off the box: the card is capped at the live viewport
    (`max-height: calc(100vh - 56px)`), so `offsetHeight` would shrink to the
    cap and the window would follow it down. The pane's `scrollHeight` is its
    natural content height whether or not it is scrolling, so the parts add up to
    the height the card wants: the fixed title bar, the pane's content, the
    footer's own height (it is outside the scroll box and never clips) and the
    card's 1px top+bottom borders (the box minus its client area — `#root` keeps
    `overflow: hidden`, so that is always 2). */
function reportHeight(): void {
  const root = document.getElementById('root');
  const hdr = root?.querySelector<HTMLElement>('.hdr');
  const pane = root?.querySelector<HTMLElement>('.pane');
  const footer = root?.querySelector<HTMLElement>('.footer');
  if (!root || !hdr || !pane) return;
  const content =
    hdr.offsetHeight +
    pane.scrollHeight +
    (footer?.offsetHeight ?? 0) +
    (root.offsetHeight - root.clientHeight);
  // +1 on top of the shadow room: the window height is rounded to physical
  // pixels, so at e.g. 125% the viewport can come out a fraction shorter than
  // the content and park a scrollbar in a sheet that fits. The settings window
  // is centred, so the spare pixel costs nothing (unlike the panel, which is
  // bottom-anchored and therefore decides its cap in JS).
  invoke('settings_height', { height: content + SHADOW_ROOM + 1 }).catch(() => undefined);
}

/** Backfill the current settings into the controls (SPEC 13.2: every open). */
async function backfill(): Promise<void> {
  try {
    const state = await invoke<AppStateDto>('get_state');
    const s = state.settings;
    // Iterate instead of interpolating into a CSS selector: a malformed
    // persisted theme value must not throw and leave every control blank.
    let themeMatched = false;
    document.querySelectorAll<HTMLInputElement>('input[name="theme"]').forEach((i) => {
      i.checked = i.value === s.theme;
      themeMatched ||= i.checked;
    });
    if (!themeMatched) {
      const fallback = document.querySelector<HTMLInputElement>(
        'input[name="theme"][value="system"]',
      );
      if (fallback) fallback.checked = true;
    }
    // Same guard as the theme above: a value written by an older build (the
    // backend only clamps to 1..30) would leave no radio checked, and Save would
    // read the `?? '5'` fallback and silently change the user's interval.
    const wanted = String(s.refreshMinutes);
    let intervalMatched = false;
    document.querySelectorAll<HTMLInputElement>('input[name="interval"]').forEach((i) => {
      i.checked = i.value === wanted;
      intervalMatched ||= i.checked;
    });
    if (!intervalMatched) {
      const fallback = document.querySelector<HTMLInputElement>(
        'input[name="interval"][value="5"]',
      );
      if (fallback) fallback.checked = true;
    }
    el<HTMLInputElement>('autostart').checked = s.autoStart;
  } catch {
    /* backend unavailable: keep current control state */
  }
}

// ---- Read-only credential sections (PLAN §4) ----
//
// Statuses only: the backend never sends a token or an API key here, so there
// is nothing to mask. Red marks something broken (expired, unreadable), not
// something merely missing — the panel header already reports a failing fetch.

/** HH:MM for the OAuth expiry; these tokens live for hours, so the date never
    matters and a time-only stamp reads better. */
function fmtClock(unixSeconds: number): string {
  const d = new Date(unixSeconds * 1000);
  if (Number.isNaN(d.getTime())) return '';
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}

function setValue(node: HTMLElement, text: string, bad = false): void {
  node.textContent = text;
  node.classList.toggle('bad', bad);
}

function renderKimi(
  kimi: CredentialStatus['kimi'],
  cliVersion: string | null | undefined,
  latestVersion: string | null | undefined,
  updateAvailable: boolean,
): void {
  const local = cliVersion ?? 'Not found';
  setValue(
    el('kimi-version'),
    updateAvailable && latestVersion ? `${local} → ${latestVersion}` : local,
  );
  if (kimi.source === 'oauth') {
    const expires = kimi.expiresAt ? ` · expires ${fmtClock(kimi.expiresAt)}` : '';
    setValue(el('kimi-credential'), `OAuth token${expires}`);
  } else if (kimi.source === 'api-key') {
    setValue(el('kimi-credential'), 'API key (config.toml)');
  } else if (kimi.expired) {
    setValue(el('kimi-credential'), 'Expired — sign in with the Kimi CLI', true);
  } else {
    // Not configured, not broken: PLAN §4 keeps red for expired/unreadable, and
    // the DeepSeek block below paints the same state in the muted ink.
    setValue(el('kimi-credential'), 'Not found — sign in with the Kimi CLI', false);
  }
}

function renderDeepseek(ds: CredentialStatus['deepseek']): void {
  // Per field, not per file: one dead blob used to read as "Not configured" for
  // both because the status carried a single source for the whole file.
  const describe = (configured: boolean, unreadable: boolean): [string, boolean] => {
    if (configured) return ['Configured', false];
    // A blob that will not decrypt is a broken state (copied portable profile,
    // another Windows account): re-entry is the fix, so say so.
    if (unreadable) return ['Unreadable — re-enter', true];
    return ['Not configured', false];
  };
  const [keyText, keyBad] = describe(ds.apiKey, ds.apiKeyUnreadable);
  setValue(el('ds-api-key'), keyText, keyBad);
  const [tokenText, tokenBad] = describe(ds.userToken, ds.userTokenUnreadable);
  setValue(el('ds-user-token'), tokenText, tokenBad);

  // The note has three owners. The env warning is derived state and is
  // rewritten on every refresh; the Clear explanation is a one-off the backend
  // event would otherwise wipe ~1 ms after it is shown (the event is emitted
  // before the command returns, so `refreshStatus` lands last). The
  // `clear-failed` explanation is kept while anything is still stored, readable
  // or not, and is dropped by a successful credential-change event.
  const note = el('ds-note');
  const configured = ds.apiKey || ds.userToken;
  const hasStored =
    configured || ds.apiKeyUnreadable || ds.userTokenUnreadable || ds.privateCopyHoldsValues;
  if (ds.source === 'env' || ds.env) {
    note.textContent =
      'Values come from DEEPSEEK_API_KEY / DEEPSEEK_USER_TOKEN — Clear does not remove them.';
    note.dataset.owner = 'env';
    note.hidden = false;
  } else if (note.dataset.owner === 'clear-failed' && hasStored) {
    // The write failed, so something is still stored: this note must survive
    // the `deepseek-credentials-changed` refresh that lands after the command
    // returns (the event is emitted before the rejection). It stays while the
    // stored values are unreadable too — the clear still did not land. A
    // successful mutation drops it (see the listener); if another build has
    // removed both values meanwhile, "not cleared" is no longer true.
    note.hidden = false;
  } else if (note.dataset.owner === 'clear' && !configured) {
    note.hidden = false;
  } else {
    note.textContent = '';
    note.hidden = true;
    delete note.dataset.owner;
  }
}

async function refreshStatus(): Promise<void> {
  try {
    const status = await invoke<CredentialStatus>('credential_status');
    renderKimi(status.kimi, status.cliVersion, status.latestVersion, status.updateAvailable);
    renderDeepseek(status.deepseek);
  } catch {
    /* backend unavailable: keep the placeholders */
  }
  // Cached for six hours on the backend, so this costs a round trip only when
  // the answer is stale; the button is the one path that forces a fresh check
  // (PLAN §5.4). Not awaited: a slow GitHub answer must not hold back the
  // statuses or this window's height report — it reports its own height.
  checkAppUpdate(false).catch(() => undefined);
  // Rows and the env note change the content height.
  reportHeight();
}

// ---- App / self-update check (PLAN §5.4) ----

function showAppNote(text: string): void {
  const note = el('app-update-note');
  note.textContent = text;
  note.hidden = false;
  reportHeight();
}

function renderAppUpdate(status: AppUpdateStatus): void {
  // `1.0.4 → 1.0.5`, the same shape the Kimi CLI row uses for its own update.
  el('app-version').textContent = appVersionText(status);
  el<HTMLButtonElement>('btn-open-release').hidden = !appReleaseButtonVisible(status);
  const note = appUpdateNote(status);
  if (note == null) {
    // No answer yet (the startup tick holds the gate, or it just has not run):
    // saying "Up to date." here would answer a question nobody asked.
    el('app-update-note').hidden = true;
    reportHeight();
    return;
  }
  showAppNote(note);
}

/** The button's label, as a constant rather than a captured one: `refreshStatus`
    can fire a second check while a forced one is still running, and restoring a
    snapshot would leave the button reading "Checking…" for good. */
const UPDATE_CHECK_LABEL = 'Check for updates';

/** Which call's answer is the current one. The background refresh and a click
    both land here; only the newest may write the note, and a cached background
    answer must never be able to look like the answer to the click. */
let appUpdateCall = 0;
/** Click-started checks in flight. The button is disabled for those only — a
    background refresh used to disable it too, so the sheet could invite a click
    ("Check failed — click … to retry") on a control it had just disabled. */
let appUpdateForced = 0;

async function checkAppUpdate(force: boolean): Promise<void> {
  const button = el<HTMLButtonElement>('btn-check-update');
  // A background refresh (window open, credential change) must not spend a
  // request while a click is being served, and its answer must never replace
  // the click's: a newer background call used to bump the generation and the
  // forced answer was dropped as stale.
  if (!force && appUpdateForced > 0) return;
  const call = ++appUpdateCall;
  if (force) {
    appUpdateForced += 1;
    button.disabled = true;
    button.textContent = 'Checking…';
  }
  try {
    const status = await invoke<AppUpdateStatus>('check_app_update', { force });
    if (call === appUpdateCall && (force || appUpdateForced === 0)) renderAppUpdate(status);
  } catch {
    // A rejection here means IPC itself is gone, not that GitHub was slow: the
    // backend reports its own failures as `checkFailed`.
    if (call === appUpdateCall && (force || appUpdateForced === 0)) {
      showAppNote(UPDATE_CHECK_FAILED);
    }
  } finally {
    if (force) {
      appUpdateForced -= 1;
      if (appUpdateForced === 0) {
        button.disabled = false;
        button.textContent = UPDATE_CHECK_LABEL;
      }
    }
  }
}

/** PLAN §5.2 error codes -> text the manual fallback can show. */
function credError(code: string): string {
  switch (code) {
    case 'key-invalid':
      return 'invalid key — not saved';
    case 'token-expired':
      return 'invalid or expired — not saved';
    case 'rate-limited':
      return 'rate limited — try again later';
    case 'network-error':
      return 'network error — not saved';
    case 'server-error':
      return 'DeepSeek server error — not saved';
    case 'empty':
      return 'empty value';
    case 'cleared':
      return 'cleared while verifying — not saved';
    case 'save-failed':
      return 'could not write the credential — not saved';
    default:
      return `verification failed (${code}) — not saved`;
  }
}

function showCredNote(text: string, bad: boolean): void {
  const note = el('cred-note');
  note.textContent = text;
  note.classList.toggle('bad', bad);
  note.hidden = false;
  reportHeight();
}

// ---- Local data cleanup (PLAN §5.5) ----
//
// The button opens a confirmation dialog whose scope list depends on the
// backend-reported mode (normal vs portable). Nothing is written until
// "Clear data and exit": the backend then spawns the helper, closes every
// window and exits; the helper window reports the actual result. Cancel, Esc
// and a scrim click leave through the same door with no side effects.

let clearBusy = false;

function setClearBaseInert(inert: boolean): void {
  const root = document.getElementById('root');
  if (!root) return;
  root
    .querySelectorAll<HTMLElement>(':scope > .hdr, :scope > .pane, :scope > .footer')
    .forEach((node) => {
      node.inert = inert;
    });
}

function clearDialogElements(): {
  overlay: HTMLElement;
  dialog: HTMLElement;
  cancel: HTMLButtonElement;
  confirm: HTMLButtonElement;
  error: HTMLElement;
} {
  const overlay = el('clear-local-overlay');
  return {
    overlay,
    dialog: overlay.querySelector<HTMLElement>('.dialog') as HTMLElement,
    cancel: el<HTMLButtonElement>('btn-clear-cancel'),
    confirm: el<HTMLButtonElement>('btn-clear-confirm'),
    error: el('clear-dialog-error'),
  };
}

function resetClearDialogButtons(): void {
  const { dialog, cancel, confirm } = clearDialogElements();
  clearBusy = false;
  cancel.disabled = false;
  confirm.disabled = false;
  confirm.textContent = 'Clear data and exit';
  dialog.removeAttribute('aria-busy');
}

function openClearDialog(mode: 'normal' | 'portable'): void {
  const { overlay, cancel, error } = clearDialogElements();
  overlay.querySelectorAll<HTMLElement>('[data-clear-mode]').forEach((panel) => {
    panel.hidden = panel.dataset.clearMode !== mode;
  });
  error.hidden = true;
  error.textContent = '';
  resetClearDialogButtons();
  overlay.hidden = false;
  setClearBaseInert(true);
  // Initial focus is Cancel: Enter or Space on open cannot confirm a delete.
  cancel.focus({ preventScroll: true });
}

function closeClearDialog(returnFocus: boolean): void {
  const { overlay, error } = clearDialogElements();
  if (overlay.hidden) return;
  overlay.hidden = true;
  setClearBaseInert(false);
  resetClearDialogButtons();
  error.hidden = true;
  error.textContent = '';
  if (returnFocus) el<HTMLButtonElement>('btn-clear-local').focus({ preventScroll: true });
}

async function promptClearLocalData(): Promise<void> {
  const note = el('local-data-error');
  note.hidden = true;
  note.textContent = '';
  const trigger = el<HTMLButtonElement>('btn-clear-local');
  trigger.disabled = true;
  try {
    const info = await invoke<LocalDataInfo>('local_data_info');
    openClearDialog(info.mode === 'portable' ? 'portable' : 'normal');
  } catch {
    // Backend unavailable (or IPC gone): stay on the sheet, do not open a
    // dialog that cannot describe the scope honestly.
    note.textContent = 'Could not read the local data details. Try again.';
    note.hidden = false;
    reportHeight();
  } finally {
    trigger.disabled = false;
  }
}

function showClearConfirmError(message: string): void {
  const { error } = clearDialogElements();
  resetClearDialogButtons();
  error.textContent = message;
  error.hidden = false;
}

async function confirmClearLocalData(): Promise<void> {
  if (clearBusy) return;
  const { dialog, cancel, confirm, error } = clearDialogElements();
  clearBusy = true;
  error.hidden = true;
  error.textContent = '';
  cancel.disabled = true;
  confirm.disabled = true;
  confirm.textContent = 'Closing…';
  dialog.setAttribute('aria-busy', 'true');
  try {
    await invoke('clear_local_data');
    // The backend only answers after the helper proved its window exists, then
    // hides every window and exits ~120 ms later. The fallback is longer than
    // the backend's 8 s helper-ready wait, so it only fires when a ready helper
    // failed to make the app exit; restore the buttons instead of leaving the
    // dialog stuck.
    window.setTimeout(() => {
      if (clearBusy) {
        showClearConfirmError(
          'Quota Tray did not close. Start it again if needed, then retry the cleanup.',
        );
      }
    }, 12000);
  } catch (errorCode) {
    const code = String(errorCode);
    showClearConfirmError(
      code === 'helper-start-failed'
        ? 'Could not start the cleanup helper. Nothing was removed.'
        : code === 'already-started'
          ? 'Cleanup is already starting. Nothing else was changed.'
          : 'Cleanup could not start. Nothing was removed.',
    );
  }
}

function clearDialogKeydown(event: KeyboardEvent): void {
  const { overlay, dialog } = clearDialogElements();
  if (overlay.hidden) return;
  if (event.key === 'Escape') {
    event.preventDefault();
    if (!clearBusy) closeClearDialog(true);
    return;
  }
  if (event.key !== 'Tab') return;
  const items = Array.from(overlay.querySelectorAll<HTMLElement>('button:not([disabled])')).filter(
    (node) => !node.hidden && node.offsetParent !== null,
  );
  if (items.length === 0) {
    event.preventDefault();
    dialog.focus({ preventScroll: true });
    return;
  }
  const first = items[0];
  const last = items[items.length - 1];
  const active = document.activeElement;
  if (event.shiftKey) {
    if (active === first || active === dialog || !overlay.contains(active)) {
      event.preventDefault();
      last.focus();
    }
  } else if (active === last || !overlay.contains(active)) {
    event.preventDefault();
    first.focus();
  }
}

/** A successful credential change makes an earlier failed Clear's note stale. */
function dropClearFailedNote(): void {
  const note = el('ds-note');
  if (note.dataset.owner === 'clear-failed') {
    note.textContent = '';
    note.hidden = true;
    delete note.dataset.owner;
    reportHeight();
  }
}

/** Manual fallback: verify each non-empty field, save only what passes. */
async function saveCredentials(): Promise<void> {
  const fields = [
    { field: 'apiKey', input: 'in-api-key', label: 'API key' },
    { field: 'userToken', input: 'in-user-token', label: 'Usage token' },
  ] as const;
  const values = fields
    .map((f) => ({ ...f, value: el<HTMLInputElement>(f.input).value.trim() }))
    .filter((f) => f.value.length > 0);
  if (values.length === 0) {
    showCredNote('Paste an API key or a usage token first.', false);
    return;
  }
  const button = el<HTMLButtonElement>('btn-save-cred');
  button.disabled = true;
  button.textContent = 'Verifying…';
  const problems: string[] = [];
  try {
    for (const item of values) {
      try {
        await invoke('save_credential', { field: item.field, value: item.value });
        el<HTMLInputElement>(item.input).value = '';
      } catch (error) {
        problems.push(`${item.label}: ${credError(String(error))}`);
      }
    }
  } finally {
    button.disabled = false;
    button.textContent = 'Save credentials';
  }
  if (problems.length > 0) {
    showCredNote(problems.join(' · '), true);
  } else {
    showCredNote('Verified and saved.', false);
  }
  await refreshStatus();
}

window.addEventListener('DOMContentLoaded', async () => {
  // Register before any await: the window is reused (hidden, not destroyed),
  // and a settings-show emitted during initTheme must not be missed (same
  // race as panel-show in main.ts).
  // Started together, not awaited one by one: an event that lands between the
  // two round trips would be dropped (the same rule panel-show follows).
  await Promise.allSettled([
    listen('settings-show', () => {
      // A sheet hidden and reopened starts clean: no stale confirmation layer.
      closeClearDialog(false);
      backfill().catch(() => undefined);
      refreshStatus().catch(() => undefined);
    }),
    // Signing in, clearing or saving changes the statuses while this window is
    // open. Drop a stale failed-Clear note only on a payload that names a real
    // success; an unknown value keeps it (fail closed).
    listen<string>('deepseek-credentials-changed', (e) => {
      if (e.payload === 'saved' || e.payload === 'cleared') dropClearFailedNote();
      refreshStatus().catch(() => undefined);
    }),
    // The startup CLI check finishes a few seconds after launch; a sheet opened
    // before it landed would otherwise read `Not found` until it is reopened.
    listen('update-status', () => {
      refreshStatus().catch(() => undefined);
    }),
    // The answer of a check this window did not start (the startup tick, or a
    // request it was waiting on). While a click is in flight its own result is
    // authoritative; the backend emits this before the invoke resolves.
    listen<AppUpdateStatus>('app-update-status', (e) => {
      if (appUpdateForced === 0) renderAppUpdate(e.payload);
    }),
  ]);

  try {
    await initTheme();
  } catch {
    /* backend unavailable: keep default theme */
  }
  await Promise.all([backfill(), refreshStatus()]);
  reportHeight();
  // Re-report once fonts have settled (the first measurement can precede the
  // final line heights).
  window.setTimeout(reportHeight, 120);

  el('btn-save').addEventListener('click', () => {
    const theme =
      document.querySelector<HTMLInputElement>('input[name="theme"]:checked')?.value ?? 'system';
    const refreshMinutes = Number(
      document.querySelector<HTMLInputElement>('input[name="interval"]:checked')?.value ?? '5',
    );
    const autoStart = el<HTMLInputElement>('autostart').checked;
    invoke('save_settings', { settings: { theme, refreshMinutes, autoStart } }).catch(
      () => undefined,
    );
  });

  el('btn-sign-in').addEventListener('click', () => {
    invoke('open_login').catch(() => undefined);
  });

  el('btn-clear').addEventListener('click', () => {
    // The statuses refresh through `deepseek-credentials-changed`; this note
    // tells the user what Clear does not do: the sign-in window is a fresh
    // InPrivate session, so a new usage token needs a new sign-in.
    invoke('clear_credentials')
      .then(() => {
        const note = el('ds-note');
        note.textContent = 'Cleared. Sign in again to authorize a new usage token.';
        note.dataset.owner = 'clear';
        note.hidden = false;
        reportHeight();
      })
      .catch((error) => {
        // The write failed (read-only volume, a lock): the stored values are
        // still there, so the "Cleared" note would be a lie. The owner is
        // distinct from `clear` because this note must survive the status
        // refresh the failure's own event triggers (see `renderDeepseek`).
        const note = el('ds-note');
        note.textContent =
          error === 'save-failed'
            ? 'Could not write the credential file — not cleared.'
            : 'Clear failed.';
        note.dataset.owner = 'clear-failed';
        note.hidden = false;
        reportHeight();
      });
  });

  el('btn-save-cred').addEventListener('click', () => {
    saveCredentials().catch(() => undefined);
  });

  el('btn-check-update').addEventListener('click', () => {
    checkAppUpdate(true).catch(() => undefined);
  });

  el('btn-open-release').addEventListener('click', () => {
    invoke('open_latest_release').catch(() => undefined);
  });

  el('btn-clear-local').addEventListener('click', () => {
    promptClearLocalData().catch(() => undefined);
  });

  el('btn-clear-cancel').addEventListener('click', () => {
    closeClearDialog(true);
  });

  el('btn-clear-confirm').addEventListener('click', () => {
    confirmClearLocalData().catch(() => undefined);
  });

  el('clear-local-overlay').addEventListener('click', (event) => {
    // Only a click on the scrim itself cancels; clicks inside the dialog bubble
    // here with the dialog as their target and must not dismiss it.
    if (event.target === el('clear-local-overlay') && !clearBusy) closeClearDialog(true);
  });

  document.addEventListener('keydown', clearDialogKeydown);

  // The manual block is a disclosure: opening it grows the window.
  el('manual').addEventListener('toggle', () => {
    reportHeight();
  });

  el('btn-close').addEventListener('click', () => {
    invoke('close_settings').catch(() => undefined);
  });

  // Custom title bar drag (SPEC 13.1: DragMove on left button down)
  el('titlebar').addEventListener('mousedown', (e) => {
    if (e.button !== 0) return;
    if ((e.target as HTMLElement).closest('.chrome-close')) return;
    invoke('start_drag').catch(() => undefined);
  });
});
