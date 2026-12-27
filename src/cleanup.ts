import { invoke } from '@tauri-apps/api/core';
import './theme.css';
import './cleanup.css';
import { SHADOW_ROOM } from './format';
import {
  CleanupSnapshot,
  CleanupStep,
  itemIsFailure,
  itemIsNeutral,
  itemLabel,
  itemStatus,
  progressPercent,
  stepLabel,
  stepStateLabel,
  waitFailed,
} from './cleanup-view';

declare global {
  interface Window {
    __QUOTA_TRAY_CLEANUP_THEME__?: string;
  }
}

// The helper process injects the theme before any page script runs: the app's
// own settings.json is one of the files this window is about to delete.
const bootTheme = window.__QUOTA_TRAY_CLEANUP_THEME__;
if (bootTheme === 'dark' || bootTheme === 'light') {
  document.documentElement.dataset.theme = bootTheme;
}

const POLL_MS = 100;
let pollTimer: number | undefined;
let lastRendered = '';
let lastView = '';

function el<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T;
}

function h<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  className?: string,
  text?: string,
): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

/** Content-measured height, measured the same way as the settings sheet
    (PLAN §4): header + the body's natural content height + card borders, plus
    the shadow room and one spare pixel. The backend sizes/re-centres the
    window and shows it on the first report. */
function reportHeight(): void {
  const root = document.getElementById('root');
  const hdr = root?.querySelector<HTMLElement>('.hdr');
  const body = root?.querySelector<HTMLElement>('.helper-body');
  if (!root || !hdr || !body) return;
  const content =
    hdr.offsetHeight + body.scrollHeight + (root.offsetHeight - root.clientHeight);
  invoke('cleanup_height', { height: content + SHADOW_ROOM + 1 }).catch(() => undefined);
}

function announce(text: string): void {
  el('announcer').textContent = text;
}

function stepClass(state: CleanupStep['state']): string {
  switch (state) {
    case 'active':
      return 'is-active';
    case 'done':
      return 'is-done';
    case 'failed':
      return 'is-failed';
    default:
      return '';
  }
}

function focusBody(): void {
  el<HTMLElement>('helper-body').focus({ preventScroll: true });
}

function renderProgress(snapshot: CleanupSnapshot): void {
  const body = el<HTMLElement>('helper-body');
  body.replaceChildren();
  body.append(
    h('div', 'label', 'Local data · Helper'),
    h('h3', undefined, 'Clearing local data…'),
    h(
      'p',
      'helper-lead',
      'Quota Tray is closing. This helper removes its local data once the app has exited.',
    ),
  );

  const bar = h('div', 'bar pbar');
  bar.setAttribute('role', 'progressbar');
  bar.setAttribute('aria-label', 'Cleanup progress');
  bar.setAttribute('aria-valuemin', '0');
  // `progressPercent` returns 0-100, so the ARIA range is 0-100 as well (a
  // 0-4 max announced "45 of 4").
  bar.setAttribute('aria-valuemax', '100');
  const percent = progressPercent(snapshot.steps);
  bar.setAttribute('aria-valuenow', String(Math.round(percent)));
  if (snapshot.steps.some((step) => step.state === 'failed')) bar.classList.add('is-failed');
  const fill = h('i');
  fill.style.width = `${percent}%`;
  bar.append(fill);
  body.append(bar);

  const list = h('ul', 'plist');
  list.id = 'progress-list';
  for (const step of snapshot.steps) {
    const row = h('li', stepClass(step.state));
    const mark = h('span', 'p-mark');
    mark.setAttribute('aria-hidden', 'true');
    row.append(
      mark,
      h('span', 'p-text', stepLabel(snapshot.mode, step.id)),
      h('span', 'p-state', stepStateLabel(step.id, step.state)),
    );
    list.append(row);
  }
  body.append(list);
  body.append(
    h(
      'p',
      'dnote',
      'The helper waits until the app has exited, then deletes files that were locked while it was running.',
    ),
  );
  body.setAttribute('role', 'region');
  body.setAttribute('aria-label', 'Cleaning up local data');

  const active = snapshot.steps.find((step) => step.state === 'active');
  if (active) announce(`Clearing local data: ${stepLabel(snapshot.mode, active.id)}`);
}

async function retryCleanup(): Promise<void> {
  stopPolling();
  // Disable the old result view's buttons synchronously: the backend guards
  // against a concurrent run/close, but the stale Close button must not even
  // look clickable while the retry is starting.
  setResultButtonsDisabled(true);
  try {
    await invoke('cleanup_run');
  } catch {
    /* the state poll below shows whatever the backend actually reports */
  }
  const snapshot = await fetchState();
  if (!snapshot) {
    setResultButtonsDisabled(false);
    return;
  }
  render(snapshot);
  if (snapshot.state === 'done') {
    // Either the retry finished instantly (render just drew the new result)
    // or it never started and render() skipped the unchanged snapshot: make
    // sure the visible result view's buttons are usable again.
    setResultButtonsDisabled(false);
    return;
  }
  startPolling();
}

/** The result view's Close and primary buttons (query scoped to the helper body). */
function setResultButtonsDisabled(disabled: boolean): void {
  el<HTMLElement>('helper-body')
    .querySelectorAll<HTMLButtonElement>('.helper-actions button')
    .forEach((button) => {
      button.disabled = disabled;
    });
}

async function openApp(button: HTMLButtonElement, errorNote: HTMLElement): Promise<void> {
  setResultButtonsDisabled(true);
  errorNote.hidden = true;
  errorNote.textContent = '';
  try {
    await invoke('cleanup_open_app');
    // On success the helper exits ~80 ms after spawning the app and keeps the
    // button disabled. If this page is still alive after the grace period the
    // helper did not leave; re-enable instead of stranding the user.
    window.setTimeout(() => {
      if (button.isConnected && button.disabled) {
        setResultButtonsDisabled(false);
        errorNote.textContent =
          'Quota Tray did not open. Close the helper and start QuotaTray.exe yourself.';
        errorNote.hidden = false;
        reportHeight();
      }
    }, 3000);
  } catch {
    setResultButtonsDisabled(false);
    errorNote.textContent =
      'Could not reopen Quota Tray. Close the helper and start QuotaTray.exe yourself.';
    errorNote.hidden = false;
    reportHeight();
  }
}

function renderResult(snapshot: CleanupSnapshot): void {
  const body = el<HTMLElement>('helper-body');
  body.replaceChildren();
  const failed = !snapshot.ok;
  const stillRunning = waitFailed(snapshot);

  const label = failed ? 'Local data · Incomplete' : 'Local data · Done';
  const heading = failed ? 'Cleanup incomplete' : 'Local data cleared';
  const lead = stillRunning
    ? 'Quota Tray did not exit in time. Nothing was removed.'
    : failed
      ? 'Some local data could not be removed. Quota Tray is still installed.'
      : 'Quota Tray is still installed. It will start with defaults next time.';
  body.append(
    h('div', 'label', label),
    h('h3', undefined, heading),
    h('p', 'helper-lead', lead),
    h('div', 'field-label', failed ? 'Result' : 'Removed'),
  );

  const list = h('ul', 'rlist');
  for (const item of snapshot.items) {
    const className = itemIsFailure(item) ? 'bad' : itemIsNeutral(item) ? 'neutral' : '';
    const row = h('li', className);
    const mark = h('span', 'r-mark');
    mark.setAttribute('aria-hidden', 'true');
    row.append(
      mark,
      h('span', 'r-text', itemLabel(snapshot.mode, item)),
      h('span', 'r-state', itemStatus(item)),
    );
    list.append(row);
  }
  body.append(list);

  if (stillRunning) {
    body.append(
      h('p', 'dnote', 'Close Quota Tray if it is still running, then press Try again.'),
    );
  } else if (failed) {
    body.append(
      h(
        'p',
        'dnote',
        'Try again, or close the helper. Data that could not be removed stays on this PC.',
      ),
    );
  } else {
    const note = h('p', 'dnote');
    note.append('Kimi Code CLI data in ');
    note.append(h('code', undefined, '%USERPROFILE%\\.kimi-code'));
    note.append(' was not touched.');
    body.append(note);
  }

  const error = h('p', 'note bad helper-error');
  error.hidden = true;
  error.setAttribute('role', 'alert');
  body.append(error);

  const actions = h('div', 'helper-actions');
  const close = h('button', 'btn', 'Close');
  close.type = 'button';
  close.addEventListener('click', () => {
    invoke('cleanup_close').catch(() => undefined);
  });
  actions.append(close);
  const primary = h('button', 'btn primary');
  primary.type = 'button';
  if (failed) {
    primary.textContent = 'Try again';
    primary.addEventListener('click', () => {
      retryCleanup().catch(() => undefined);
    });
  } else {
    primary.textContent = 'Open Quota Tray';
    primary.addEventListener('click', () => {
      openApp(primary, error).catch(() => undefined);
    });
  }
  actions.append(primary);
  body.append(actions);

  body.setAttribute('role', 'region');
  body.setAttribute('aria-label', failed ? 'Cleanup incomplete' : 'Local data cleared');
  focusBody();
  announce(failed ? 'Cleanup incomplete' : 'Local data cleared');
}

async function fetchState(): Promise<CleanupSnapshot | null> {
  try {
    return await invoke<CleanupSnapshot>('cleanup_state');
  } catch {
    return null;
  }
}

function stopPolling(): void {
  if (pollTimer !== undefined) {
    window.clearInterval(pollTimer);
    pollTimer = undefined;
  }
}

async function pollOnce(): Promise<void> {
  const snapshot = await fetchState();
  if (!snapshot) return;
  if (snapshot.state === 'running') {
    render(snapshot);
    return;
  }
  if (snapshot.state === 'done') {
    stopPolling();
    render(snapshot);
  }
}

function startPolling(): void {
  stopPolling();
  pollTimer = window.setInterval(() => {
    pollOnce().catch(() => undefined);
  }, POLL_MS);
  pollOnce().catch(() => undefined);
}

/** One render path for both views, skipped when nothing changed (a 100 ms
    poll must not rebuild the DOM while the checklist is showing). */
function render(snapshot: CleanupSnapshot): void {
  const key = JSON.stringify(snapshot);
  if (key === lastRendered) return;
  lastRendered = key;
  const view = snapshot.state === 'done' ? 'result' : 'progress';
  if (view === 'result') {
    renderResult(snapshot);
  } else {
    renderProgress(snapshot);
    if (lastView !== 'progress') focusBody();
  }
  lastView = view;
  reportHeight();
}

window.addEventListener('DOMContentLoaded', async () => {
  const initial = await fetchState();
  if (!initial) return;
  render(initial);
  window.setTimeout(reportHeight, 120);
  if (initial.state === 'idle') {
    try {
      await invoke('cleanup_run');
    } catch {
      /* polling below reflects the real state */
    }
    const next = await fetchState();
    if (next) render(next);
    startPolling();
  } else if (initial.state === 'running') {
    startPolling();
  }
});
