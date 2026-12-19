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
use std::sync::{Arc, Mutex as StdMutex};
use std::time::Duration;
use tauri::{AppHandle, Emitter, Manager, WebviewUrl, WebviewWindowBuilder};
use webview2_com::ClearBrowsingDataCompletedHandler;
use webview2_com::Microsoft::Web::WebView2::Win32::{ICoreWebView2Profile2, ICoreWebView2_13};
use windows::core::Interface;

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
        // The sign-in window is the one place this app touches the console's
        // browser session. InPrivate keeps its cookies/localStorage out of the
        // persistent profile, so closing the window or Clear discards the
        // session instead of leaving a console login behind for the next open.
        .incognito(true)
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

/// Close the sign-in window for real: it is recreated on the next open, and its
/// InPrivate session is discarded with it, so a stale console session cannot
/// outlive a sign-in (PLAN §4). The app's own verified usage token is stored
/// separately and is unaffected.
pub fn close(app: &AppHandle) {
    if let Some(w) = app.get_webview_window(LABEL) {
        let _ = w.close();
    }
}

/// Releases before the InPrivate switch ran the sign-in window in the default
/// persistent WebView2 profile, so a console session could survive closing the
/// window or `Clear`. The new window never reads that profile, but the old
/// cookies/localStorage should not stay on disk: on the first launch after this
/// upgrade, clear the default profile once (all four local windows share it;
/// the app keeps its own state in files, not in browser storage) and drop a
/// marker beside it so later launches do not clear the cache again.
const LEGACY_PROFILE_MARKER: &str = "login-profile-cleanup.v1";

pub fn clear_legacy_profile_once(app: &AppHandle) {
    let Ok(dir) = app.path().app_local_data_dir() else {
        recovery::log("login: legacy WebView2 profile cleanup skipped (no local data dir)");
        return;
    };
    let marker = dir.join(LEGACY_PROFILE_MARKER);
    if marker.exists() {
        return;
    }
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        // Let the startup pollers and first window paint settle before asking
        // WebView2 to clear the profile shared by the local windows.
        tokio::time::sleep(Duration::from_secs(3)).await;
        if marker.exists() {
            return;
        }
        let Some(window) = ["main", "settings", "skills", "menu"]
            .iter()
            .find_map(|label| handle.get_webview_window(label))
        else {
            recovery::log("login: legacy WebView2 profile cleanup deferred (no window)");
            return;
        };
        let (done_tx, done_rx) = tokio::sync::oneshot::channel::<Result<(), String>>();
        let done_tx = Arc::new(StdMutex::new(Some(done_tx)));
        let callback_tx = Arc::clone(&done_tx);
        let started = window.with_webview(move |platform| {
            let controller = platform.controller();
            let Ok(core) = (unsafe { controller.CoreWebView2() }) else {
                if let Some(tx) = done_tx.lock().unwrap_or_else(|e| e.into_inner()).take() {
                    let _ = tx.send(Err("CoreWebView2 unavailable".to_string()));
                }
                return;
            };
            // Tauri's clear_all_browsing_data() discards the WebView2 completion
            // callback, so use the same Profile2::ClearBrowsingDataAll directly
            // and wait for its callback before pinning the one-shot marker.
            let profile = (|| -> windows::core::Result<ICoreWebView2Profile2> {
                let profile = unsafe {
                    core.cast::<ICoreWebView2_13>()?
                        .Profile()?
                        .cast::<ICoreWebView2Profile2>()?
                };
                Ok(profile)
            })();
            let profile = match profile {
                Ok(profile) => profile,
                Err(error) => {
                    if let Some(tx) = done_tx.lock().unwrap_or_else(|e| e.into_inner()).take() {
                        let _ = tx.send(Err(format!(
                            "WebView2 profile/interface unavailable: {error}"
                        )));
                    }
                    return;
                }
            };
            let handler = ClearBrowsingDataCompletedHandler::create(Box::new(move |result| {
                if let Some(tx) = callback_tx.lock().unwrap_or_else(|e| e.into_inner()).take() {
                    let _ = tx.send(result.map_err(|error| format!("{error}")));
                }
                Ok(())
            }));
            if let Err(error) = unsafe { profile.ClearBrowsingDataAll(&handler) } {
                if let Some(tx) = done_tx.lock().unwrap_or_else(|e| e.into_inner()).take() {
                    let _ = tx.send(Err(format!("{error}")));
                }
            }
        });
        if let Err(error) = started {
            recovery::log(&format!(
                "login: legacy WebView2 profile cleanup could not dispatch: {error}"
            ));
            return;
        }
        match tokio::time::timeout(Duration::from_secs(15), done_rx).await {
            Ok(Ok(Ok(()))) => {
                if crate::settings::write_atomic(&marker, "cleared\n") {
                    recovery::log("login: cleared the legacy WebView2 profile once");
                } else {
                    recovery::log(
                        "login: legacy WebView2 profile cleanup marker could not be written",
                    );
                }
            }
            Ok(Ok(Err(error))) => {
                recovery::log(&format!(
                    "login: legacy WebView2 profile cleanup failed: {error}"
                ));
            }
            Ok(Err(_)) => {
                recovery::log("login: legacy WebView2 profile cleanup callback was dropped");
            }
            Err(_) => {
                recovery::log("login: legacy WebView2 profile cleanup timed out");
            }
        }
    });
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
      // Only the console's own document may hand us a token. The script runs in
      // EVERY document this window loads, and an SSO / help / ad page carries
      // its own `Authorization: Bearer …`: sending that to DeepSeek would leak
      // a third party's credential and, if it verified, replace the user's.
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
    // [name, value] pairs, or a plain object. Handle all of them so a same-origin
    // login request is not missed, and compare header names case-insensitively.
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
