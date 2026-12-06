// DeepSeek sign-in window (PLAN §4 / §5.2 / §6.3).
//
// The window IS the DeepSeek console: the user signs in normally and an
// injected hook reports the browser token the console already puts on its own
// requests (`Authorization: Bearer …`), with `localStorage.userToken` as the
// fallback the parent app also used. Nothing reads a password field or a
// cookie.
//
// The report channel is a navigation attempt to a private scheme that the host
// cancels: the remote page never gets a Tauri IPC command surface, so no
// `remote` capability and no ACL entry are involved (PLAN §9). The hook also
// forwards the URL shape of the console's own usage request so the endpoint can
// heal itself (PLAN §6.3) — never the Authorization header.
//
// A candidate is verified with one real `amount` request before it replaces the
// stored token (PLAN §5.2); the console hands out several intermediate tokens
// while signing in and only one of them is finished. Status is carried by the
// window title and the settings section, never by a dialog (PLAN §7).

use crate::deepseek::{client, credentials};
use crate::polling;
use crate::recovery;
use crate::state::AppState;
use std::sync::atomic::Ordering;
use std::time::Duration;
use tauri::{AppHandle, Emitter, Manager, WebviewUrl, WebviewWindowBuilder};

/// Temporary window label. Not part of the recovery set: it is created on
/// demand and destroyed when it closes (PLAN §4).
pub const LABEL: &str = "login";
const CONSOLE_URL: &str = "https://platform.deepseek.com/";
/// Capture scheme the hook navigates to; the host cancels every one of these.
const CAPTURE_SCHEME: &str = "quotatray";
const TITLE: &str = "DeepSeek sign-in";
const STATUS_VERIFYING: &str = "DeepSeek sign-in — verifying…";
const STATUS_SAVED: &str = "DeepSeek sign-in — verified, saved";
const STATUS_NOT_SAVED: &str = "DeepSeek sign-in — verified, not saved";

/// Hide the settings sheet a beat after the sign-in window opens. Off the
/// calling thread on purpose: the sheet's hide path schedules a settle timer that
/// hops onto the main thread ~150 ms later, which is exactly when the new window
/// is being created — nesting the two dispatches is how a "sign in" click could
/// hang the app with a blank, unclosable window. A `--test-*` run is left alone:
/// it shows every window on purpose.
fn hide_settings_soon(app: &AppHandle) {
    if crate::is_headless_test() {
        return;
    }
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(Duration::from_millis(80)).await;
        crate::close_settings(handle);
    });
}

/// What the settings window calls (PLAN §4).
pub fn open(app: &AppHandle) {
    if let Some(w) = app.get_webview_window(LABEL) {
        // Reopening: keep it where it is, but bring it forward again — a stale
        // hidden window would otherwise stay behind the topmost overlays. Only
        // that: this is not a new session, and clearing `verifying` here would
        // let a second verification spawn next to the one already running
        // (PLAN §5.2: one at a time) while orphaning whatever was queued.
        let _ = w.show();
        let _ = w.set_focus();
        recovery::log("login: sign-in window refocused");
        // PLAN §4's "never more than one app window" rule applies to this path
        // too: a sheet opened from the tray menu would otherwise sit next to the
        // sign-in window the user just asked for.
        hide_settings_soon(app);
        return;
    }
    {
        let st = app.state::<AppState>();
        st.login.new_session();
    }
    let Ok(url) = CONSOLE_URL.parse::<tauri::Url>() else {
        recovery::log("login: console URL is not parseable");
        return;
    };
    let handler_app = app.clone();
    // Per window, so a capture can only come from the sign-in the user actually
    // opened (a page that outlived its window cannot replay one into the next).
    let nonce = new_nonce();
    let hook = HOOK_JS.replace(NONCE_PLACEHOLDER, &nonce);
    let nav_nonce = nonce.clone();
    let builder = WebviewWindowBuilder::new(app, LABEL, WebviewUrl::External(url))
        .title(TITLE)
        .inner_size(900.0, 680.0)
        .min_inner_size(640.0, 480.0)
        .center()
        // Every other window in this app is always-on-top (the panel and the
        // settings sheet are tray overlays). Without the same flag the console
        // opens *underneath* the sheet the user just clicked "Sign in…" in,
        // which reads as "the window is not in front" — and the sheet, being
        // topmost, keeps covering the page. Created last, so it sits on top of
        // the rest of the topmost band.
        .always_on_top(true)
        .focused(true)
        // Runs before every document in this webview, including the console's
        // own navigations, so a reload never loses the capture.
        .initialization_script(&hook)
        .on_navigation(move |url| on_navigation(&handler_app, url, &nav_nonce));
    match builder.build() {
        Ok(_) => {
            // No explicit `set_focus()` here: `.focused(true)` above already
            // asked for it, and a post-build focus call is one more blocking
            // hop onto the main thread right after the webview was created —
            // the hop that used to wedge the window blank and unclosable.
            recovery::log("login: sign-in window opened");
        }
        Err(e) => {
            // Nothing was opened, so the sheet must stay: hiding it here would
            // leave the user with no window at all and no way back to Settings
            // without the tray.
            recovery::log(&format!("login: window build failed: {e}"));
            return;
        }
    }
    // The console is a real browser window; the settings sheet is a topmost
    // overlay. Leaving it up either covers the page or hides under it, so it
    // is hidden here and restored when the sign-in window closes (lib.rs).
    //
    // Deliberately *after* `build()` and off the calling thread (see
    // `hide_settings_soon`). If the build itself goes wrong, the user keeps the
    // sheet instead of losing it.
    hide_settings_soon(app);
}

/// Close the sign-in window for real: it is recreated on the next open, so a
/// stale console session cannot outlive a sign-in (PLAN §4).
pub fn close(app: &AppHandle) {
    if let Some(w) = app.get_webview_window(LABEL) {
        let _ = w.close();
    }
}

/// Placeholder the per-window nonce is substituted for in `HOOK_JS`.
const NONCE_PLACEHOLDER: &str = "__QUOTATRAY_NONCE__";

/// A per-window value the page cannot read: it exists so a frame that navigates
/// to the capture scheme on its own is not mistaken for the injected hook. It is
/// not a secret in the cryptographic sense — the hook's source is injected by the
/// host and never lands in the DOM, so the closure is the only holder.
fn new_nonce() -> String {
    use std::sync::atomic::{AtomicU64, Ordering};
    static COUNTER: AtomicU64 = AtomicU64::new(0);
    let seq = COUNTER.fetch_add(1, Ordering::SeqCst);
    let ms = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_millis() as u64)
        .unwrap_or(0);
    format!("{:x}{:x}{:x}", std::process::id(), ms, seq)
}

/// Returns true when the navigation may proceed. Our scheme is always
/// cancelled: it exists only to carry one report out of the page.
fn on_navigation(app: &AppHandle, url: &tauri::Url, expected_nonce: &str) -> bool {
    if url.scheme() != CAPTURE_SCHEME {
        return true;
    }
    let mut nonce = String::new();
    let mut kind = String::new();
    let mut token = String::new();
    let mut request_url = String::new();
    let mut app_version = String::new();
    for (key, value) in url.query_pairs() {
        match key.as_ref() {
            "nonce" => nonce = value.into_owned(),
            "kind" => kind = value.into_owned(),
            "token" => token = value.into_owned(),
            "url" => request_url = value.into_owned(),
            "appVersion" => app_version = value.into_owned(),
            _ => {}
        }
    }
    if nonce != expected_nonce {
        // Anything on this scheme that does not carry this window's nonce was
        // navigated by a frame, not by the injected hook. The navigation is
        // cancelled either way; this one is not acted on.
        recovery::log("login: capture without the session nonce, dropped");
        return false;
    }
    match kind.as_str() {
        "token" => submit_token(app, &token),
        "request" => {
            // The probe's own fetch carries a marker: a diagnostic run must not
            // teach the app an endpoint the console never used (PLAN §6.3).
            if !request_url.contains("quotatray=probe") {
                if let Some(learned) = client::learn_request(&request_url, &app_version) {
                    // The base comes back from a page-supplied URL, so it lands in
                    // webview.log: `query_pairs()` percent-decodes `%0A`, and an
                    // unsanitised value could forge a log line.
                    let safe: String = learned
                        .chars()
                        .filter(char::is_ascii_graphic)
                        .take(120)
                        .collect();
                    recovery::log(&format!("login: learned {safe}"));
                }
            }
        }
        // `--test-login` fires this through the injected hook itself, proving
        // the page -> host channel without needing a real sign-in.
        "probe" => app
            .state::<AppState>()
            .login
            .probe
            .store(true, Ordering::SeqCst),
        other => {
            // `kind` comes from a remote page and lands in webview.log;
            // query_pairs() percent-decodes, so %0A would forge a log line.
            let safe: String = other
                .chars()
                .filter(char::is_ascii_graphic)
                .take(32)
                .collect();
            recovery::log(&format!("login: unknown capture kind {safe}"))
        }
    }
    false
}

fn submit_token(app: &AppHandle, token: &str) {
    if token.len() < 20 {
        return;
    }
    let st = app.state::<AppState>();
    st.login.candidate.store(true, Ordering::SeqCst);
    if st.login.accepted.load(Ordering::SeqCst) {
        return;
    }
    // One verification at a time: the console emits a burst of candidates and
    // only the last one is finished. The newcomer replaces any queued token and
    // is retried when the current verification ends — dropping it would cost a
    // whole sign-in, and the page never resends a token it already reported.
    if st.login.verifying.swap(true, Ordering::SeqCst) {
        if let Ok(mut pending) = st.login.pending.lock() {
            *pending = Some(token.to_string());
        }
        return;
    }
    let owned = token.to_string();
    let epoch = st.login.epoch.load(Ordering::SeqCst);
    // Sampled here, with the epoch and before the verification await — the same
    // point the paste path samples at. Sampling after the await would read a
    // Clear that bumped `clears` and wiped in between as "already current" and
    // let this future write the token back over the wipe.
    let clears = st.login.clears();
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        verify_and_save(&app, owned, epoch, clears).await;
    });
}

/// A failure that says nothing about the token itself: the same candidate is
/// worth one more try, where `token-expired` is not.
fn transient(error: &str) -> bool {
    client::is_transient(error)
}

/// The clear-generation comparison shared by both checks in `verify_and_save`:
/// a Clear bumps `clears` before it wipes, and `new_session()` (which Clear runs
/// first) already reset the session flags. The snapshot is taken in
/// `submit_token` before the verify await, so both the pre-write rejection and
/// the post-write wipe compare against the same original generation.
fn clear_won(before: u64, after: u64) -> bool {
    after != before
}

async fn verify_and_save(app: &AppHandle, mut token: String, epoch: u64, clears: u64) {
    // One re-try per candidate, and only for a transient failure. The page never
    // resends a token it already reported (its hook dedupes by `lastToken`), so
    // a blip on the finished token used to cost the whole sign-in.
    let mut retried = false;
    loop {
        // Re-checked at the top of every pass: a re-try re-enters the loop long
        // after the request that started it, and `set_title` resolves by label —
        // it would write into the window that replaced this one.
        if app.state::<AppState>().login.epoch.load(Ordering::SeqCst) != epoch {
            recovery::log("login: session replaced, result dropped");
            return;
        }
        set_title(app, STATUS_VERIFYING);
        let result = client::verify_user_token(&token).await;
        let st = app.state::<AppState>();
        // Checked before anything else is touched: after a close or a Clear the
        // flags, the queue and the title belong to the live session, not to this
        // future.
        if st.login.epoch.load(Ordering::SeqCst) != epoch {
            recovery::log("login: window replaced while verifying, result dropped");
            return;
        }
        match result {
            Ok(()) => {
                // A Clear that completed while this verification was in flight
                // bumped both counters (`clear_credentials` bumps the epoch
                // first, then `clears`, then wipes). This future belongs to the
                // old session: do not save, retitle, or touch flags the
                // replacement window now owns — `new_session()` already reset
                // them.
                if clear_won(clears, st.login.clears()) {
                    recovery::log("login: cleared while verifying, result dropped");
                    return;
                }
                // The write reports its own success; inferring it from
                // `status()` would read an older token and claim a save that
                // never happened. On failure keep the window open so the user
                // can try again.
                if !credentials::save(None, Some(&token), None) {
                    if st.login.epoch.load(Ordering::SeqCst) == epoch {
                        st.login.verifying.store(false, Ordering::SeqCst);
                        set_title(app, STATUS_NOT_SAVED);
                    }
                    recovery::log("login: verified but the credential file could not be written");
                    return;
                }
                // A Clear that lands while `save` holds the file lock bumps
                // `clears` before it wipes, so the wipe can finish first and
                // this write can still land after it. The clear wins: wipe what
                // this call wrote rather than report a save.
                if clear_won(clears, st.login.clears()) {
                    if !credentials::clear() {
                        recovery::log("login: the clear won but the wipe could not be written");
                    }
                    recovery::log("login: cleared while saving, candidate not kept");
                    return;
                }
                // The window may have been closed and reopened during the save;
                // the flags and title then belong to the replacement session.
                if st.login.epoch.load(Ordering::SeqCst) != epoch {
                    recovery::log("login: window replaced during save, result dropped");
                    return;
                }
                st.login.accepted.store(true, Ordering::SeqCst);
                set_title(app, STATUS_SAVED);
                recovery::log("login: candidate verified and saved");
                // The settings section re-reads its status; the panel asks for
                // new numbers so the user sees the effect of signing in.
                let _ = app.emit("deepseek-credentials-changed", "saved");
                st.login.verifying.store(false, Ordering::SeqCst);
                let _ = polling::safe_refresh_deepseek_after_credentials(app).await;
                tokio::time::sleep(Duration::from_millis(900)).await;
                // The window may have been closed and reopened during the pause;
                // closing its replacement would be this future overreaching.
                if st.login.epoch.load(Ordering::SeqCst) == epoch {
                    close(app);
                }
                return;
            }
            Err(error) => {
                recovery::log(&format!("login: candidate rejected ({error})"));
                // A newer candidate may have landed while this one was in
                // flight (the console finishes its own sequence after the first
                // few). Try that one before declaring failure.
                let next = st.login.pending.lock().ok().and_then(|mut p| p.take());
                if let Some(next) = next {
                    token = next;
                    retried = false;
                    continue;
                }
                if !retried && transient(&error) {
                    retried = true;
                    recovery::log("login: transient failure, re-trying the same candidate");
                    tokio::time::sleep(Duration::from_millis(800)).await;
                    // The window may have been closed and reopened during the
                    // pause; its queue is not ours to consume.
                    if app.state::<AppState>().login.epoch.load(Ordering::SeqCst) != epoch {
                        recovery::log("login: session replaced during the pause, result dropped");
                        return;
                    }
                    // A newer candidate that arrived during the pause is the
                    // better one to try: it is the console's later, more
                    // finished token, and the page never resends anything.
                    if let Some(next) = st.login.pending.lock().ok().and_then(|mut p| p.take()) {
                        token = next;
                        retried = false;
                    }
                    continue;
                }
                // Closing and reopening the window bumps the epoch: a future
                // that outlived its window must not write a title into the new
                // one, nor clear its `verifying`.
                if st.login.epoch.load(Ordering::SeqCst) != epoch {
                    recovery::log("login: window replaced while verifying, result dropped");
                    return;
                }
                // Take the queued candidate BEFORE touching the flag. Clearing it
                // first left a window in which a capture saw `verifying == false`
                // and started a second verification, after which the two futures
                // fought over the same flag (HANDOFF archive, #4). Taking first also means
                // this future never releases the guard while another is running.
                let next = st.login.pending.lock().ok().and_then(|mut p| p.take());
                if let Some(next) = next {
                    // `verifying` stays true across the handover: this future
                    // continues with the newer candidate, so a capture arriving
                    // now must queue rather than start a parallel verification.
                    token = next;
                    retried = false;
                    continue;
                }
                st.login.verifying.store(false, Ordering::SeqCst);
                set_title(
                    app,
                    &format!("DeepSeek sign-in — {} — keep signing in", explain(&error)),
                );
                return;
            }
        }
    }
}

fn set_title(app: &AppHandle, text: &str) {
    if let Some(w) = app.get_webview_window(LABEL) {
        let _ = w.set_title(text);
    }
}

/// Error code -> short window-title text (PLAN §5.2 codes).
fn explain(error: &str) -> &'static str {
    match error {
        "rate-limited" => "rate limited, try again in a moment",
        "network-error" => "network error",
        "server-error" => "DeepSeek server error, try again in a moment",
        "token-expired" => "token not accepted",
        // Every candidate answering 404/410 is a moved endpoint (PLAN §6.2), not
        // a bad token — telling the user to sign in again would be a dead end.
        _ => "verification failed",
    }
}

// ---- --test-login ----

/// Fire the hook's own sender with a probe payload, then make one `fetch` call
/// the wrapper cannot miss. `--test-login` evals this in the live page and then
/// checks both flags: the channel and the fetch interception are the two halves
/// that a console rewrite would break silently.
pub fn probe_script() -> &'static str {
    "try { \
       window.__quotaTrayCapture && window.__quotaTrayCapture({ kind: 'probe' }); \
       window.fetch('https://platform.deepseek.com/api/v0/usage/amount?month=1&year=2000&quotatray=probe', { \
         headers: { Authorization: 'Bearer probe-token-that-is-long-enough-000' } \
       }).catch(function () {}); \
     } catch (e) {}"
}

pub fn probe_seen(app: &AppHandle) -> bool {
    app.state::<AppState>().login.probe.load(Ordering::SeqCst)
}

pub fn candidate_seen(app: &AppHandle) -> bool {
    app.state::<AppState>()
        .login
        .candidate
        .load(Ordering::SeqCst)
}

/// Injected into every document of the sign-in window. Everything is wrapped:
/// a console page change must never turn into a broken page because of us.
const HOOK_JS: &str = r#"
(function () {
  if (window.__quotaTrayCapture) return;

  // The only way out of this page: a navigation to a private scheme that the
  // host cancels (PLAN §5.2). Top-level on purpose — a frame would be subject
  // to the console's own frame-src policy.
  // The only exit from this page. It checks the document itself: the sender is a
  // property of `window`, so any frame the console loads could call it directly,
  // and the origin gate inside `deliver` would never run. It also stamps the
  // per-window nonce the host generated, which a frame cannot read (it lives in
  // this closure, not on `window`) and therefore cannot forge.
  var NONCE = '__QUOTATRAY_NONCE__';
  window.__quotaTrayCapture = function (payload) {
    try {
      if (location.origin !== 'https://platform.deepseek.com') return;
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
      // Only the console's own document may hand us a token. The script runs in
      // EVERY document this window loads, and an SSO / help / ad page carries
      // its own `Authorization: Bearer …`: sending that to DeepSeek would leak
      // a third party's credential and, if it verified, replace the user's.
      if (location.origin !== 'https://platform.deepseek.com') return;
      var token = value == null ? '' : String(value);
      if (token.length < 20 || token === lastToken) return;
      lastToken = token;
      send({ kind: 'token', token: token });
    } catch (e) {}
  };
  var fromHeader = function (value) {
    if (!value) return;
    var match = /Bearer\s+(\S+)/i.exec(String(value));
    if (match) deliver(match[1]);
  };

  // 1) The token rides on the console's own requests.
  var fetchOriginal = window.fetch;
  if (typeof fetchOriginal === 'function') {
    window.fetch = function (input, init) {
      try {
        var headers = (init && init.headers) || (input && input.headers) || null;
        var target = typeof input === 'string' ? input : (input && input.url) || '';
        if (headers) {
          if (typeof headers.get === 'function') fromHeader(headers.get('Authorization'));
          else fromHeader(headers.Authorization || headers.authorization);
        }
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

  var setHeader = XMLHttpRequest.prototype.setRequestHeader;
  XMLHttpRequest.prototype.setRequestHeader = function (name, value) {
    try {
      if (String(name).toLowerCase() === 'authorization') fromHeader(value);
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
"#;

#[cfg(test)]
mod tests {
    use super::{clear_won, transient};

    // The list is the whole retry budget: a real refusal must never be retried,
    // and a transport blip always is. Every 5xx arrives as `server-error`
    // (`usage_error` maps it), so a raw `http-500` is not a shape this sees.
    #[test]
    fn only_transport_failures_are_retried() {
        for retry in ["network-error", "rate-limited", "server-error"] {
            assert!(transient(retry), "{retry}");
        }
        for final_answer in [
            "token-expired",
            "http-404",
            "http-400",
            "http-410",
            "http-500",
        ] {
            assert!(!transient(final_answer), "{final_answer}");
        }
    }

    // Pins the comparison both guards share. The interleaving itself needs an
    // AppHandle and a real credential file, so the ordering (snapshot before
    // the verify await, re-read on both sides of the write) is carried by
    // `submit_token`/`verify_and_save`, not by this unit.
    #[test]
    fn a_clear_that_lands_during_the_save_wins() {
        assert!(!clear_won(3, 3));
        assert!(clear_won(3, 4));
    }
}
