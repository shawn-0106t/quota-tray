// The cleanup helper window's wording (PLAN §5.5). Pure module, no DOM / IPC:
// these cases pin the honest outcome vocabulary the backend sends
// (`removed` / `absent` / `skipped` / `failed` + reason codes) and the labels
// that differ between normal and portable mode. Wording that drifted here
// would show a skipped startup entry or an absent directory as a failure.

import test from 'node:test';
import assert from 'node:assert/strict';
import {
  itemIsFailure,
  itemIsNeutral,
  itemLabel,
  itemStatus,
  progressPercent,
  stepActiveLabel,
  stepLabel,
  stepStateLabel,
  waitFailed,
  type CleanupItem,
  type CleanupSnapshot,
  type CleanupStep,
} from '../../src/cleanup-view.ts';

function item(overrides: Partial<CleanupItem>): CleanupItem {
  return { kind: 'app-file', outcome: 'removed', ...overrides };
}

function snapshot(overrides: Partial<CleanupSnapshot>): CleanupSnapshot {
  return {
    mode: 'normal',
    state: 'done',
    ok: true,
    steps: [],
    items: [],
    ...overrides,
  };
}

test('step labels distinguish the normal and portable app-data scope', () => {
  assert.equal(stepLabel('normal', 'app-files'), 'Remove settings, credentials and caches');
  assert.equal(
    stepLabel('portable', 'app-files'),
    'Remove app files beside QuotaTray.exe',
  );
  // The three steps that are the same in both modes stay identical.
  for (const mode of ['normal', 'portable'] as const) {
    assert.equal(stepLabel(mode, 'wait'), 'Wait for Quota Tray to exit');
    assert.equal(stepLabel(mode, 'profile'), 'Delete the WebView2 profile');
    assert.equal(stepLabel(mode, 'startup'), 'Remove the startup entry');
  }
});

test('step states read Waiting, an active verb, Done or Failed', () => {
  assert.equal(stepStateLabel('wait', 'pending'), 'Waiting');
  assert.equal(stepStateLabel('wait', 'active'), 'Waiting…');
  assert.equal(stepStateLabel('app-files', 'active'), 'Removing…');
  assert.equal(stepStateLabel('profile', 'active'), 'Deleting…');
  assert.equal(stepStateLabel('startup', 'active'), 'Removing…');
  assert.equal(stepStateLabel('profile', 'done'), 'Done');
  assert.equal(stepStateLabel('startup', 'failed'), 'Failed');
  // Active text is also the helper used by stepStateLabel; keep them identical.
  assert.equal(stepStateLabel('app-files', 'active'), stepActiveLabel('app-files'));
});

test('item labels: app-file rows show the whitelisted file name, not markup', () => {
  assert.equal(itemLabel('portable', item({ kind: 'app-file', name: 'settings.json' })), 'settings.json');
  assert.equal(
    itemLabel('portable', item({ kind: 'app-file', name: 'settings.json.tmp-123' })),
    'settings.json.tmp-123',
  );
  // Defensive fallback when a future backend item omits the name.
  assert.equal(itemLabel('portable', item({ kind: 'app-file' })), 'App file');
  assert.equal(
    itemLabel('normal', item({ kind: 'app-files' })),
    'Settings, credentials and caches',
  );
  assert.equal(
    itemLabel('portable', item({ kind: 'app-files' })),
    'App files beside QuotaTray.exe',
  );
  assert.equal(itemLabel('normal', item({ kind: 'webview-profile' })), 'WebView2 profile');
  assert.equal(itemLabel('normal', item({ kind: 'startup-entry' })), 'Startup entry');
  assert.equal(itemLabel('normal', item({ kind: 'wait' })), 'Wait for Quota Tray to exit');
});

test('outcomes are worded honestly: absent and skipped are not failures', () => {
  const cases: Array<[Partial<CleanupItem>, string]> = [
    [{ outcome: 'removed' }, 'Removed'],
    [{ outcome: 'absent' }, 'Not present'],
    [{ outcome: 'skipped', reason: 'other-copy' }, 'Skipped — another copy'],
    [{ outcome: 'skipped', reason: 'unparseable' }, 'Skipped — not this copy'],
    [{ outcome: 'skipped', reason: 'isolation' }, 'Skipped (test mode)'],
    [{ outcome: 'skipped' }, 'Skipped'],
    [{ outcome: 'failed', reason: 'in-use' }, 'Failed — in use'],
    [{ outcome: 'failed', reason: 'access-denied' }, 'Failed — access denied'],
    [{ outcome: 'failed', reason: 'unsafe-path' }, 'Failed — refused for safety'],
    [{ outcome: 'failed', reason: 'still-running' }, 'Failed — did not exit in time'],
    [{ outcome: 'failed', reason: 'io-error' }, 'Failed — I/O error'],
    [{ outcome: 'failed' }, 'Failed'],
  ];
  for (const [overrides, expected] of cases) {
    const value = item(overrides);
    assert.equal(itemStatus(value), expected);
    // Only a failed outcome may be painted with the failure colour.
    assert.equal(itemIsFailure(value), value.outcome === 'failed');
    assert.equal(itemIsNeutral(value), value.outcome === 'absent' || value.outcome === 'skipped');
  }
});

test('a wait failure is recognised only on a finished run', () => {
  const running = snapshot({
    state: 'running',
    ok: false,
    items: [item({ kind: 'wait', outcome: 'failed', reason: 'still-running' })],
  });
  assert.equal(waitFailed(running), false);

  const timedOut = snapshot({
    ok: false,
    items: [item({ kind: 'wait', outcome: 'failed', reason: 'still-running' })],
  });
  assert.equal(waitFailed(timedOut), true);

  // A failed file with Quota Tray already gone is a normal incomplete cleanup.
  const partial = snapshot({
    ok: false,
    items: [
      item({ kind: 'app-file', name: 'settings.json' }),
      item({ kind: 'app-file', name: 'deepseek-cache.json', outcome: 'failed', reason: 'in-use' }),
    ],
  });
  assert.equal(waitFailed(partial), false);
});

test('progress stays inside 0-100 and gives the active step partial credit', () => {
  const steps = (...states: CleanupStep['state'][]): CleanupStep[] =>
    states.map((state, index) => ({ id: (['wait', 'app-files', 'profile', 'startup'] as const)[index], state }));
  assert.equal(progressPercent(steps('pending', 'pending', 'pending', 'pending')), 0);
  assert.equal(progressPercent(steps('active', 'pending', 'pending', 'pending')), (0.45 / 4) * 100);
  assert.equal(progressPercent(steps('done', 'done', 'active', 'pending')), ((2 + 0.45) / 4) * 100);
  assert.equal(progressPercent(steps('done', 'done', 'done', 'done')), 100);
  assert.equal(progressPercent(steps('done', 'failed', 'done', 'done')), 75);
  assert.equal(progressPercent([]), 0);
});
