// Behavioural tests for the injected DeepSeek sign-in hook. The hook is a
// JavaScript string in `login.rs`, so these run its actual source in a small
// VM and drive fake fetch/XHR/localStorage objects. That keeps the security
// boundary pinned: only Bearer values sent to the console's own origin may
// become candidate tokens.

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createContext, runInContext } from 'node:vm';

const loginRs = readFileSync(new URL('../../src-tauri/src/login.rs', import.meta.url), 'utf8');
const hookMatch = /const HOOK_JS: &str = r#"\n([\s\S]*?)\n"#;/.exec(loginRs);

const CONSOLE_ORIGIN = 'https://platform.deepseek.com';
const SAME_ORIGIN_TOKEN = 'same-origin-token-0000000001';
const FOREIGN_TOKEN = 'foreign-origin-token-0000000002';
const XHR_FOREIGN_TOKEN = 'foreign-xhr-token-0000000003';
const STORED_TOKEN = 'stored-console-token-0000000004';
const PAIR_HEADER_TOKEN = 'pair-headers-token-0000000005';
const MIXED_CASE_TOKEN = 'mixed-case-token-0000000006';

interface HeadersLike {
  get(name: string): string | null;
}

type FetchInput = string | URL | { url: string; headers?: HeadersLike };
type FetchInit = { headers?: HeadersLike | Record<string, string> | Array<[string, string]> };

interface HookWindow {
  fetch(input: FetchInput, init?: FetchInit): unknown;
  location: { origin: string; href: string };
  __quotaTrayCapture?: (payload: Record<string, string>) => void;
}

class FakeXMLHttpRequest {
  headers: Record<string, string> = {};

  open(_method: string, _url: string): void {}

  setRequestHeader(name: string, value: string): void {
    this.headers[name] = value;
  }
}

interface HookHarness {
  window: HookWindow;
  navigations: string[];
  fetchCalls: string[];
  createXhr(): FakeXMLHttpRequest;
}

function loadHook(options: { storedToken?: string } = {}): HookHarness {
  if (!hookMatch) {
    throw new Error('HOOK_JS raw string not found in src-tauri/src/login.rs');
  }
  const source = hookMatch[1];
  const navigations: string[] = [];
  const fetchCalls: string[] = [];
  const storage = new Map<string, string>();
  if (options.storedToken) {
    storage.set('userToken', JSON.stringify({ value: options.storedToken }));
  }

  // The host cancels the quotatray:// navigation, so the document URL never
  // changes. Record each assignment without mutating href.
  const location = {
    origin: CONSOLE_ORIGIN,
    href: `${CONSOLE_ORIGIN}/`,
  };
  Object.defineProperty(location, 'href', {
    get: () => `${CONSOLE_ORIGIN}/`,
    set: (value: string) => {
      navigations.push(value);
    },
  });

  const originalFetch = (input: FetchInput, _init?: FetchInit): Promise<unknown> => {
    fetchCalls.push(
      typeof input === 'string' ? input : input instanceof URL ? input.href : input.url,
    );
    return Promise.resolve({ ok: true });
  };
  const windowObj: HookWindow = {
    fetch: originalFetch,
    location,
  };

  const context: Record<string, unknown> = {
    window: windowObj,
    location,
    localStorage: {
      getItem: (key: string): string | null => storage.get(key) ?? null,
    },
    fetch: originalFetch,
    XMLHttpRequest: FakeXMLHttpRequest,
    URL,
    WeakMap,
    setTimeout: (_callback: () => void, _ms: number): number => 1,
    encodeURIComponent,
    Object,
    JSON,
    String,
  };
  const vmContext = createContext(context);
  runInContext(source, vmContext, { filename: 'login-hook.js' });

  return {
    window: windowObj,
    navigations,
    fetchCalls,
    createXhr: () => new FakeXMLHttpRequest(),
  };
}

function captured(href: string): Record<string, string> {
  const query = href.slice(href.indexOf('?') + 1);
  const params = new URLSearchParams(query);
  return Object.fromEntries(params.entries());
}

test('a same-origin fetch Bearer is captured and the request still runs', () => {
  const harness = loadHook();
  harness.window.fetch('/api/v0/users/current', {
    headers: {
      get: (name) => (name.toLowerCase() === 'authorization' ? `Bearer ${SAME_ORIGIN_TOKEN}` : null),
    },
  });

  assert.equal(harness.fetchCalls.length, 1, 'the wrapped fetch is called through');
  assert.equal(harness.navigations.length, 1);
  const payload = captured(harness.navigations[0]);
  assert.equal(payload.kind, 'token');
  assert.equal(payload.token, SAME_ORIGIN_TOKEN);
  assert.equal(payload.nonce, '__QUOTATRAY_NONCE__');
});

test('a cross-origin fetch Bearer is ignored before it can be verified', () => {
  const harness = loadHook();
  harness.window.fetch('https://api.deepseek.com/user/balance', {
    headers: { Authorization: `Bearer ${FOREIGN_TOKEN}` },
  });
  // A prefix lookalike is a different origin and must not pass the filter.
  harness.window.fetch('https://platform.deepseek.com.evil.example/api/v0/usage/amount', {
    headers: { Authorization: `Bearer ${FOREIGN_TOKEN}` },
  });

  assert.equal(harness.fetchCalls.length, 2, 'the page requests are not broken by the filter');
  assert.deepEqual(harness.navigations, []);
});

test('Request objects are filtered by their URL, not by their headers type', () => {
  const harness = loadHook();
  harness.window.fetch({
    url: 'https://third-party.example/token',
    headers: {
      get: (name) => (name.toLowerCase() === 'authorization' ? `Bearer ${FOREIGN_TOKEN}` : null),
    },
  });
  assert.deepEqual(harness.navigations, []);

  harness.window.fetch({
    url: `${CONSOLE_ORIGIN}/api/v0/users/current`,
    headers: {
      get: (name) => (name.toLowerCase() === 'authorization' ? `Bearer ${SAME_ORIGIN_TOKEN}` : null),
    },
  });
  const payload = captured(harness.navigations[0]);
  assert.equal(payload.kind, 'token');
  assert.equal(payload.token, SAME_ORIGIN_TOKEN);
});

test('URL-object fetch inputs are resolved like the browser resolves them', () => {
  const harness = loadHook();
  harness.window.fetch(new URL(`${CONSOLE_ORIGIN}/api/v0/users/current`), {
    headers: { Authorization: `Bearer ${SAME_ORIGIN_TOKEN}` },
  });
  assert.equal(harness.fetchCalls.length, 1);
  assert.equal(harness.navigations.length, 1);
  const payload = captured(harness.navigations[0]);
  assert.equal(payload.kind, 'token');
  assert.equal(payload.token, SAME_ORIGIN_TOKEN);
});

test('sequence-of-pairs and mixed-case plain HeadersInit shapes are captured', () => {
  const harness = loadHook();
  harness.window.fetch('/api/v0/users/current', {
    headers: [['Authorization', `Bearer ${PAIR_HEADER_TOKEN}`]],
  });
  harness.window.fetch('/api/v0/users/current', {
    headers: { AUTHORIZATION: `Bearer ${MIXED_CASE_TOKEN}` },
  });
  assert.equal(harness.fetchCalls.length, 2);
  assert.deepEqual(
    harness.navigations.map((href) => captured(href).token),
    [PAIR_HEADER_TOKEN, MIXED_CASE_TOKEN],
  );
});

test('XHR only captures Bearer headers for same-origin requests', () => {
  const harness = loadHook();

  const sameOrigin = harness.createXhr();
  sameOrigin.open('GET', '/api/v0/users/current');
  sameOrigin.setRequestHeader('Authorization', `Bearer ${SAME_ORIGIN_TOKEN}`);
  assert.equal(sameOrigin.headers.Authorization, `Bearer ${SAME_ORIGIN_TOKEN}`);
  assert.equal(harness.navigations.length, 1);

  const foreign = harness.createXhr();
  foreign.open('GET', 'https://api.deepseek.com/user/balance');
  foreign.setRequestHeader('Authorization', `Bearer ${XHR_FOREIGN_TOKEN}`);
  assert.equal(foreign.headers.Authorization, `Bearer ${XHR_FOREIGN_TOKEN}`);
  assert.equal(harness.navigations.length, 1, 'the foreign XHR must add no capture');
  assert.equal(captured(harness.navigations[0]).token, SAME_ORIGIN_TOKEN);
});

test('a token already stored by the console document is still captured on load', () => {
  const harness = loadHook({ storedToken: STORED_TOKEN });
  assert.equal(harness.navigations.length, 1);
  const payload = captured(harness.navigations[0]);
  assert.equal(payload.kind, 'token');
  assert.equal(payload.token, STORED_TOKEN);
});
