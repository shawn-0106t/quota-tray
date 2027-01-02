namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// The scripts the WebView2 sign-in PoC host injects into the console page.
/// HOOK_JS is the src-tauri/src/login.rs hook ported verbatim apart from the
/// per-window nonce placeholder: same-origin Bearer capture from fetch/XHR and
/// localStorage, the usage-request shape (never the Authorization header), and
/// the cancelled-navigation report channel to quotatray://capture.
/// </summary>
public static class LoginHook
{
    /// <summary>
    /// Fires the hook's own sender with a probe, then one real same-origin
    /// fetch carrying a fake Bearer the wrapper must intercept. The probe
    /// marker keeps the host from learning an endpoint the console never used.
    /// </summary>
    public const string ProbeScript =
        "try { " +
        "window.__quotaTrayCapture && window.__quotaTrayCapture({ kind: 'probe' }); " +
        "window.fetch('https://platform.deepseek.com/api/v0/usage/amount?month=1&year=2000&quotatray=probe', { " +
        "headers: { Authorization: 'Bearer probe-token-that-is-long-enough-000' } " +
        "}).catch(function () {}); " +
        // A second same-origin usage request WITHOUT the probe marker exercises
        // the kind=request shape report (url + x-app-version), still with the
        // fake Bearer and without persisting anything.
        "window.fetch('https://platform.deepseek.com/api/v0/usage/amount?month=1&year=2000&shapeCheck=1', { " +
        "headers: { 'x-app-version': 'poc-probe-version', Authorization: 'Bearer probe-token-that-is-long-enough-000' } " +
        "}).catch(function () {}); " +
        "} catch (e) {}";

    /// <summary>
    /// A page script trying to forge the report channel with its own nonce:
    /// the host must cancel the navigation and act on nothing.
    /// </summary>
    public const string ForgedCaptureScript =
        "try { window.location.href = 'quotatray://capture?nonce=forged&kind=token&token=forged-token-that-is-long-enough-000'; } catch (e) {}";

    /// <summary>Reports what host bridges the page can see (no app IPC expected).</summary>
    public const string BridgeProbeScript =
        "(function () { try { var hasWebview = typeof window.chrome !== 'undefined' && !!window.chrome.webview; " +
        "var hostObjects = -1; if (hasWebview && window.chrome.webview.hostObjects) { hostObjects = Object.keys(window.chrome.webview.hostObjects).length; } " +
        "return JSON.stringify({ hasWebview: hasWebview, hostObjects: hostObjects, hook: typeof window.__quotaTrayCapture === 'function', origin: location.origin }); } " +
        "catch (e) { return JSON.stringify({ error: String(e) }); } })()";

    public const string HookJs = @"
(function () {
  if (window.__quotaTrayCapture) return;

  // The only way out of this page: a navigation to a private scheme that the
  // host cancels (PLAN §5.2). Top-level on purpose — a frame would be subject
  // to the console's own frame-src policy.
  // It checks the document itself: the sender is a property of `window`, so any
  // frame the console loads could call it directly, and the origin gate inside
  // `deliver` would never run. It also stamps the per-window nonce the host
  // generated, which a frame cannot read (it lives in this closure, not on
  // `window`) and therefore cannot forge.
  var NONCE = '__QUOTATRAY_NONCE__';
  var CONSOLE_ORIGIN = 'https://platform.deepseek.com';
  // A console document can call other origins with their own Authorization
  // headers. Only values sent to the console's own origin are candidate user
  // tokens; a third-party Bearer must never be forwarded to DeepSeek for
  // verification. Resolve relative URLs against the current document and
  // compare the full origin, never a string prefix.
  var isConsoleUrl = function (target) {
    if (target == null || target === '') return false;
    try {
      return new URL(String(target), location.href).origin === CONSOLE_ORIGIN;
    } catch (e) {
      return false;
    }
  };
  window.__quotaTrayCapture = function (payload) {
    try {
      if (location.origin !== CONSOLE_ORIGIN) return;
      var query = Object.keys(payload).map(function (key) {
        return key + '=' + encodeURIComponent(payload[key]);
      }).join('&');
      window.location.href = 'quotatray://capture?nonce=' + NONCE + '&' + query;
    } catch (e) {}
  };
  var send = window.__quotaTrayCapture;

  var lastToken = '';
  var deliver = function (value) {
    try {
      // Only the console's own document may hand us a token. The script runs
      // in EVERY document this window loads, and an SSO / help / ad page
      // carries its own `Authorization: Bearer …`: sending that to DeepSeek
      // would leak a third party's credential and, if it verified, replace
      // the user's.
      if (location.origin !== CONSOLE_ORIGIN) return;
      var token = value == null ? '' : String(value);
      if (token.length < 20 || token === lastToken) return;
      lastToken = token;
      send({ kind: 'token', token: token });
    } catch (e) {}
  };
  var fromHeader = function (value, target) {
    if (!value || !isConsoleUrl(target)) return;
    var match = /Bearer\s+(\S+)/i.exec(String(value));
    if (match) deliver(match[1]);
  };
  var captureBearerHeaders = function (headers, target) {
    if (!headers || !isConsoleUrl(target)) return;
    // HeadersInit has three standard shapes: Headers (get), a sequence of
    // [name, value] pairs, or a plain object. Handle all of them so a
    // same-origin login request is not missed, and compare names
    // case-insensitively.
    if (typeof headers.get === 'function') {
      fromHeader(headers.get('Authorization'), target);
      return;
    }
    if (Array.isArray(headers)) {
      for (var i = 0; i < headers.length; i += 1) {
        var pair = headers[i];
        if (pair && String(pair[0]).toLowerCase() === 'authorization') {
          fromHeader(pair[1], target);
        }
      }
      return;
    }
    if (typeof headers === 'object') {
      for (var key in headers) {
        if (
          Object.prototype.hasOwnProperty.call(headers, key) &&
          String(key).toLowerCase() === 'authorization'
        ) {
          fromHeader(headers[key], target);
        }
      }
    }
  };

  // 1) The token rides on the console's own same-origin requests. Headers on
  //    cross-origin fetches/XHR belong to whatever other service the document
  //    is calling and are ignored.
  var fetchOriginal = window.fetch;
  if (typeof fetchOriginal === 'function') {
    window.fetch = function (input, init) {
      try {
        var headers = (init && init.headers) || (input && input.headers) || null;
        var target = '';
        if (typeof input === 'string') target = input;
        else if (input && typeof input.url === 'string') target = input.url;
        else if (input != null) target = String(input);
        if (headers) captureBearerHeaders(headers, target);
        learnUsage(target, headers);
      } catch (e) {}
      return fetchOriginal.apply(this, arguments);
    };
  }

  // 2) Fallback the parent app also used: the console persists the token here.
  var fromStorage = function () {
    try {
      var raw = localStorage.getItem('userToken');
      if (!raw) return;
      var parsed = JSON.parse(raw);
      if (parsed && parsed.value) deliver(parsed.value);
    } catch (e) {}
  };
  fromStorage();
  [800, 2500, 6000].forEach(function (ms) { setTimeout(fromStorage, ms); });

  var xhrTargets = new WeakMap();
  var openOriginal = XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open = function (method, url) {
    try {
      xhrTargets.set(this, url);
    } catch (e) {}
    return openOriginal.apply(this, arguments);
  };
  var setHeader = XMLHttpRequest.prototype.setRequestHeader;
  XMLHttpRequest.prototype.setRequestHeader = function (name, value) {
    try {
      if (String(name).toLowerCase() === 'authorization') {
        fromHeader(value, xhrTargets.get(this));
      }
    } catch (e) {}
    return setHeader.apply(this, arguments);
  };

  // 3) PLAN §6.3: report the shape of the console's usage request once per
  //    page, so a moved endpoint heals without a release. Never the token.
  var lastRequest = '';
  function learnUsage(target, headers) {
    try {
      var text = String(target || '');
      if (text.indexOf('/usage') < 0) return;
      var version = '';
      if (headers) {
        if (typeof headers.get === 'function') version = headers.get('x-app-version') || '';
        else version = headers['x-app-version'] || headers['X-App-Version'] || '';
      }
      var absolute = new URL(text, location.href).href;
      if (absolute.indexOf('https://platform.deepseek.com/') !== 0) return;
      var signature = absolute + '|' + version;
      if (signature === lastRequest) return;
      lastRequest = signature;
      send({ kind: 'request', url: absolute, appVersion: String(version) });
    } catch (e) {}
  }
})();
";
}
