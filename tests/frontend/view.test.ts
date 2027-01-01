// Version-row label predicates (PLAN §5.1 / §5.4). The renderers only assign
// these results to textContent/hidden, so this is the whole decision surface
// the deferred-polish note asked for: `renderAppUpdate` / `renderVersion` had
// no automated test.

import test from 'node:test';
import assert from 'node:assert/strict';
import {
  appReleaseButtonVisible,
  appUpdateNote,
  appVersionText,
  cliBadgeVisible,
  cliVersionText,
  panelUpdateBadge,
} from '../../src/view.ts';

const app = (over: Partial<Parameters<typeof appVersionText>[0]> = {}) => ({
  current: '1.0.8',
  latest: null,
  updateAvailable: false,
  checkFailed: false,
  checked: true,
  ...over,
});

test('cliVersionText falls back to Not detected, never to an empty cell', () => {
  assert.equal(cliVersionText({ localVersion: '0.39.1', updateAvailable: false }), '0.39.1');
  assert.equal(cliVersionText({ localVersion: null, updateAvailable: false }), 'Not detected');
  assert.equal(cliVersionText({ updateAvailable: false }), 'Not detected');
});

test('cliBadgeVisible is exactly the update verdict', () => {
  assert.equal(cliBadgeVisible({ localVersion: '0.39.1', updateAvailable: true }), true);
  assert.equal(cliBadgeVisible({ localVersion: '0.39.1', updateAvailable: false }), false);
});

test('an announced local probe shows Checking… and hides a stale badge', () => {
  // The previous version stays in the payload as last-good, but the row must
  // say a fresh probe is running (issue #84) and must not show an old Update
  // chip next to it.
  assert.equal(
    cliVersionText({ localVersion: '2.11.0', updateAvailable: true, checking: true }),
    'Checking…',
  );
  assert.equal(
    cliBadgeVisible({ localVersion: '2.11.0', updateAvailable: true, checking: true }),
    false,
  );
  // Once the probe settles, the retained version and its badge are back.
  assert.equal(
    cliVersionText({ localVersion: '2.11.0', updateAvailable: true, checking: false }),
    '2.11.0',
  );
  assert.equal(
    cliBadgeVisible({ localVersion: '2.11.0', updateAvailable: true, checking: false }),
    true,
  );
});

test('panelUpdateBadge needs a known version, not just an available verdict', () => {
  // An "available" verdict without a version names nothing, so the badge stays
  // hidden (the tray tooltip applies the same rule).
  assert.deepEqual(panelUpdateBadge(app({ updateAvailable: true, latest: null })), {
    visible: false,
    title: '',
  });
  assert.deepEqual(panelUpdateBadge(app({ updateAvailable: true, latest: '1.0.9' })), {
    visible: true,
    title: 'Quota Tray 1.0.9 is available — opens the release page',
  });
  assert.deepEqual(panelUpdateBadge(app()), { visible: false, title: '' });
});

test('appVersionText shows the arrow only when a newer version is known', () => {
  assert.equal(appVersionText(app({ updateAvailable: true, latest: '1.0.9' })), '1.0.8 → 1.0.9');
  // updated but no name: keep the plain current version rather than "1.0.8 → null".
  assert.equal(appVersionText(app({ updateAvailable: true, latest: null })), '1.0.8');
  assert.equal(appVersionText(app()), '1.0.8');
});

test('appUpdateNote hides before an answer, then reports the three states', () => {
  // No answer yet: "Up to date." would answer a question nobody asked.
  assert.equal(appUpdateNote(app({ checked: false, updateAvailable: true, latest: '1.0.9' })), null);
  assert.equal(
    appUpdateNote(app({ checked: true, checkFailed: true })),
    'Check failed — click Check for updates to retry',
  );
  assert.equal(
    appUpdateNote(app({ checked: true, updateAvailable: true, latest: '1.0.9' })),
    'A newer version is available. Download it over this exe.',
  );
  assert.equal(appUpdateNote(app({ checked: true })), 'Up to date.');
});

test('a failed check outranks a stale available verdict in the note', () => {
  // checkFailed and updateAvailable cannot both be true from the backend, but
  // the note must stay honest if a stale payload ever carries both.
  assert.equal(
    appUpdateNote(app({ checked: true, checkFailed: true, updateAvailable: true, latest: '1.0.9' })),
    'Check failed — click Check for updates to retry',
  );
});

test('the release button follows the available verdict', () => {
  assert.equal(appReleaseButtonVisible(app({ updateAvailable: true, latest: '1.0.9' })), true);
  assert.equal(appReleaseButtonVisible(app()), false);
});
