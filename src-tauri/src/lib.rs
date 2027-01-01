// Quota Tray — Tauri 2 shell hosting the Kimi quota and DeepSeek balance/usage
// panes behind a segmented provider tab. Imported from kimi-planbar-tray (rust
// edition); startup order, window model and WebView2 recovery are unchanged
// (docs/SPEC.md section 20). Self-check command line args are handled in
// main.rs BEFORE the single-instance check.

pub mod cleanup;
pub mod credentials;
pub mod deepseek;
pub mod kimi_usage;
pub mod login;
pub mod panel;
pub mod polling;
pub mod quota;
pub mod recovery;
pub mod selfupdate;
pub mod settings;
pub mod skills;
pub mod state;
pub mod theme_watch;
pub mod tray;
pub mod update;

use deepseek::DeepseekResult;
use quota::QuotaResult;
use selfupdate::AppUpdateStatus;
use serde::{Deserialize, Serialize};
use settings::SettingsData;
use state::AppState;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter, Manager, WebviewWindow};
use update::{CheckTrigger, UpdateStatus};

// on_window_event delivers tauri::Window; commands receive WebviewWindow.

const RELEASES_URL: &str = "https://github.com/MoonshotAI/kimi-code/releases";
const CONSOLE_URL: &str = "https://www.kimi.com/code/console?from=kfc_overview_topbar";

/// Opt every window out of Windows 11 DWM auto corner rounding. The CSS draws
/// its own 14px/12px radius on a transparent window; DWM would otherwise clip
/// the window corners at ~8px and fight the painted radius.
pub(crate) fn apply_no_round(window: &WebviewWindow) {
    use windows::Win32::Foundation::HWND;
    use windows::Win32::Graphics::Dwm::{
        DwmSetWindowAttribute, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_DONOTROUND,
    };
    if let Ok(hwnd) = window.hwnd() {
        let pref = DWMWCP_DONOTROUND;
        unsafe {
            let _ = DwmSetWindowAttribute(
                HWND(hwnd.0 as _),
                DWMWA_WINDOW_CORNER_PREFERENCE,
                &pref as *const _ as *const std::ffi::c_void,
                std::mem::size_of_val(&pref) as u32,
            );
        }
    }
}

fn disable_dwm_corner_rounding(app: &tauri::App) {
    for window in app.webview_windows().values() {
        apply_no_round(window);
    }
}

/// Native quit-only tray menu installed after auto-recovery is disabled: the
/// webview menu may be a dead shell, and the app must keep a way to exit
/// (SPEC 22.4). `show_menu` stands down once this is active.
pub(crate) fn install_fallback_tray_menu(app: &AppHandle) {
    use tauri::menu::{Menu, MenuItem};
    // Idempotent claim: the coordinator (cap branch) and the show gate can
    // race here within a few milliseconds.
    if app
        .state::<AppState>()
        .recovery
        .fallback_menu
        .swap(true, Ordering::SeqCst)
    {
        return;
    }
    let installed = (|| -> bool {
        let Ok(quit) = MenuItem::with_id(
            app,
            "quotatray-fallback-quit",
            "Quit Quota Tray",
            true,
            None::<&str>,
        ) else {
            return false;
        };
        let Ok(menu) = Menu::with_items(app, &[&quit]) else {
            return false;
        };
        let Some(tray) = app.tray_by_id("tray") else {
            return false;
        };
        if tray.set_menu(Some(menu)).is_err() {
            return false;
        }
        // A native menu must not hijack left-click (which toggles the panel).
        if tray.set_show_menu_on_left_click(false).is_err() {
            recovery::log("fallback menu: failed to disable show-on-left-click");
        }
        true
    })();
    if !installed {
        app.state::<AppState>()
            .recovery
            .fallback_menu
            .store(false, Ordering::SeqCst);
        return;
    }
    recovery::log("fallback tray menu installed (quit only)");
}

// ---- IPC DTOs ----

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SettingsDto {
    pub theme: String,
    pub refresh_minutes: i64,
    pub auto_start: bool,
    pub active_tab: String,
}

impl From<&SettingsData> for SettingsDto {
    fn from(d: &SettingsData) -> Self {
        SettingsDto {
            theme: d.theme.clone(),
            refresh_minutes: d.refresh_minutes,
            auto_start: d.auto_start,
            active_tab: d.active_tab.clone(),
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AppStateDto {
    pub quota: Option<QuotaResult>,
    pub update: UpdateStatus,
    /// Quota Tray's own version check (PLAN §5.4): the panel badge and the
    /// tray tooltip read it, so a late `get_state` must not lose the verdict.
    pub app_update: AppUpdateStatus,
    pub settings: SettingsDto,
    pub theme: String, // effective theme: light | dark
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SaveSettingsArgs {
    pub theme: String,
    pub refresh_minutes: i64,
    pub auto_start: bool,
}

/// Read-only Kimi credential state for the settings window (PLAN §4). Never
/// carries the token; `source` is `oauth` / `api-key` / `none`.
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct KimiCredentialDto {
    pub source: String,
    /// Unix seconds, OAuth only
    pub expires_at: Option<i64>,
    /// An OAuth entry exists but is unusable and nothing took over
    pub expired: bool,
}

/// DeepSeek credential state: presence and origin, never a value (PLAN §5.2).
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DeepseekCredentialDto {
    pub api_key: bool,
    pub user_token: bool,
    /// env | file | undecryptable | none
    pub source: String,
    /// A value came from the environment even if `source` says `file` (a half
    /// env completed by the file). Drives the "Clear does not remove them" line.
    pub env: bool,
    /// The field is stored but DPAPI refused it: the sheet says "re-enter" for
    /// that field instead of "Not configured".
    pub api_key_unreadable: bool,
    pub user_token_unreadable: bool,
    /// The pre-split private copy still holds values the other build reads even
    /// though the shared copy is empty; the sheet keeps a failed Clear's note.
    pub private_copy_holds_values: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct CredentialStatusDto {
    pub kimi: KimiCredentialDto,
    pub deepseek: DeepseekCredentialDto,
    /// `kimi --version` from the update check (PLAN §5.1)
    pub cli_version: Option<String>,
    pub latest_version: Option<String>,
    pub update_available: bool,
}

/// Which cleanup scope the settings sheet's confirmation dialog should
/// describe: `normal` / `portable` (PLAN §5.5). Read-only; the helper decides
/// the real scope again from its own exe, never from a frontend string.
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LocalDataInfoDto {
    pub mode: String,
}

// ---- Commands ----

#[tauri::command]
fn get_state(app: AppHandle) -> AppStateDto {
    let st = app.state::<AppState>();
    let quota = st.last_quota.read().unwrap().clone();
    let update = st.update.read().unwrap().clone();
    let app_update = st.app_update.read().unwrap().clone();
    let settings = SettingsDto::from(&*st.settings.read().unwrap());
    let theme = st.effective_theme.read().unwrap().clone();
    AppStateDto {
        quota,
        update,
        app_update,
        settings,
        theme,
    }
}

/// Panel "Refresh" button / tray-menu "Refresh": SafeRefresh + CheckAsync (SPEC 12.7 / 14).
/// Debounced: invocations within 2s of the previous one are ignored.
#[tauri::command]
fn refresh_now(app: AppHandle) {
    {
        let st = app.state::<AppState>();
        let mut last = st.last_manual_refresh.lock().unwrap();
        let now = std::time::Instant::now();
        if last.is_some_and(|t| now.duration_since(t) < std::time::Duration::from_secs(2)) {
            return;
        }
        *last = Some(now);
    }
    let a1 = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh(&a1).await;
    });
    // One Refresh command refreshes both providers (PLAN §5.3); they fail
    // independently, so a Kimi error never blocks the DeepSeek fetch.
    let a2 = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh_deepseek(&a2).await;
    });
    tauri::async_runtime::spawn(async move {
        check_and_emit(&app, CheckTrigger::Manual).await;
    });
}

/// Kimi prompt-cache / decode-speed statistics for the Kimi pane (PLAN §5.1).
/// Kept out of `get_state` for the same reason as `get_deepseek`: only the panel
/// renders it, and the settings / skills windows call `get_state` too.
#[tauri::command]
fn get_kimi_usage(app: AppHandle) -> Option<kimi_usage::KimiUsage> {
    app.state::<AppState>().kimi_usage.read().unwrap().clone()
}

/// DeepSeek half of the state: the initial payload for the DeepSeek pane.
/// Kept out of `get_state` on purpose — the settings and skills windows also
/// call `get_state` and have no use for the per-model usage list.
#[tauri::command]
fn get_deepseek(app: AppHandle) -> Option<DeepseekResult> {
    app.state::<AppState>()
        .last_deepseek
        .read()
        .unwrap()
        .clone()
}

/// Provider tab selected in the panel (PLAN §4). Persisted so the next launch
/// opens on the same tab; the pollers keep running for both providers either
/// way, so switching only changes what is rendered.
#[tauri::command]
fn set_active_tab(app: AppHandle, tab: String) {
    let tab = settings::normalize_tab(&tab);
    let st = app.state::<AppState>();
    let mut cur = st.settings.write().unwrap();
    if cur.active_tab == tab {
        return;
    }
    cur.active_tab = tab.to_string();
    settings::save(&cur);
    drop(cur);
    schedule_cli_recheck(&app);
}

#[tauri::command]
fn open_settings(app: AppHandle) {
    show_settings_window(&app);
}

/// Read-only credential status for the settings sections (PLAN §4). Statuses
/// only — a value never leaves the backend.
#[tauri::command]
fn credential_status(app: AppHandle) -> CredentialStatusDto {
    let kimi = credentials::describe();
    let ds = deepseek::credentials::status();
    let update = app.state::<AppState>().update.read().unwrap().clone();
    CredentialStatusDto {
        kimi: KimiCredentialDto {
            source: kimi.source.to_string(),
            expires_at: kimi.expires_at,
            expired: kimi.expired,
        },
        deepseek: DeepseekCredentialDto {
            api_key: ds.api_key,
            user_token: ds.user_token,
            source: ds.source.as_str().to_string(),
            env: ds.env,
            api_key_unreadable: ds.api_key_unreadable,
            user_token_unreadable: ds.user_token_unreadable,
            private_copy_holds_values: ds.private_copy_holds_values,
        },
        cli_version: update.local_version,
        latest_version: update.latest_version,
        update_available: update.update_available,
    }
}

/// Manual fallback for a user who cannot use the sign-in window (PLAN §4).
/// Verify first, save only on success: a broken key must not replace a working
/// one. Errors are PLAN §5.2 codes, which the frontend turns into text.
#[tauri::command]
async fn save_credential(app: AppHandle, field: String, value: String) -> Result<(), String> {
    let value = value.trim().to_string();
    if value.is_empty() {
        return Err("empty".to_string());
    }
    // A verification can take half a minute (three candidate bases, plus the one
    // retry). Clear during that window must win: the file is blanked, and this
    // future must not write the value back afterwards. The clear generation is
    // the right guard — `LoginState::epoch` is not, because it also moves when
    // the sign-in window is opened or closed around the same verification, and
    // that must not throw the user's paste away.
    let clears = app.state::<AppState>().login.clears();
    let is_api_key = match field.as_str() {
        "apiKey" => true,
        "userToken" => false,
        _ => return Err("unknown-field".to_string()),
    };
    if is_api_key {
        deepseek::client::fetch_balance(&value).await?;
    } else {
        deepseek::client::verify_user_token(&value).await?;
    }
    // The pre-check fails fast before a write. It is not atomic with the write,
    // so the generation is re-read after it: a Clear that bumped and wiped in
    // the gap must not leave the just-written value on disk.
    if app.state::<AppState>().login.clears() != clears {
        // Verified, but no longer wanted: say so instead of writing back a
        // credential the user just removed.
        return Err("cleared".to_string());
    }
    let saved = if is_api_key {
        deepseek::credentials::save(Some(&value), None)
    } else {
        deepseek::credentials::save(None, Some(&value))
    };
    if !saved {
        return Err("save-failed".to_string());
    }
    if app.state::<AppState>().login.clears() != clears {
        // The Clear landed while the write was in flight: wipe what this call
        // just wrote and report the clear as the winner. A Clear after this
        // point takes the file lock itself and wipes the same values.
        if !deepseek::credentials::clear() {
            recovery::log("credentials: the clear won but the wipe could not be written");
        }
        return Err("cleared".to_string());
    }
    let _ = app.emit("deepseek-credentials-changed", "saved");
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh_deepseek_after_credentials(&handle).await;
    });
    Ok(())
}

/// Remove both stored DeepSeek credentials. The files stay (empty) so neither
/// the shared copy nor a pre-split copy keeps the removed account (PLAN §5.2).
#[tauri::command]
fn clear_credentials(app: AppHandle) -> Result<(), String> {
    // Bump the generations BEFORE the file is wiped: a verification that
    // finishes between the wipe and the bump would pass its epoch/clear check
    // and write the token straight back.
    {
        let st = app.state::<AppState>();
        // A real boundary: bump the epoch AND clear the flags, so a candidate
        // captured just before the clear cannot be stamped with the new epoch
        // and saved afterwards, and `verifying` never outlives its future.
        st.login.new_session();
        // Separate counter: a manual paste being verified right now must drop
        // its value too, and that path must not be cancelled by a window
        // boundary (see `save_credential`).
        st.login.note_clear();
    }
    let landed = deepseek::credentials::clear();
    if landed {
        // The cached payload is the removed account's numbers. Leaving it there
        // let a restart paint them for the ~2 s before the first fetch landed
        // (REVIEW-REPORT L3).
        deepseek::clear_cache();
    }
    // A sign-in window that is still open holds the console's own session: its
    // hook would capture the token again on the next request and the Clear
    // would look like it did nothing. Close it after the wipe.
    let handle = app.clone();
    tauri::async_runtime::spawn(async move { login::close(&handle) });
    if landed {
        recovery::log("credentials: cleared (apiKey=false userToken=false)");
    } else {
        // The file could not be written (read-only volume, a lock): the stored
        // values are still there, and the sheet must not claim otherwise.
        recovery::log("credentials: clear could not be written");
    }
    // The payload tells the sheet whether its own status refresh should drop a
    // stale "clear failed" note: a failure keeps it, every success clears it.
    let _ = app.emit(
        "deepseek-credentials-changed",
        if landed { "cleared" } else { "clear-failed" },
    );
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh_deepseek_after_credentials(&handle).await;
    });
    if landed {
        Ok(())
    } else {
        Err("save-failed".to_string())
    }
}

/// DeepSeek sign-in window (PLAN §4): a temporary window, never reused after
/// it closes.
///
/// Both commands hand the work to the async runtime instead of doing it on the
/// caller's thread. Tauri runs a sync command on the main thread, and
/// `WebviewWindowBuilder::build()` dispatches the webview creation to the main
/// thread and *waits* for it — from the main thread that wait can never be
/// satisfied: the window is created, the command never returns, nothing after
/// it runs (no log, no sheet hide) and the half-built window is blank and
/// unclosable. Reproduced by clicking the real button; the same call from a
/// spawned task works every time.
#[tauri::command]
fn open_login(app: AppHandle) {
    let handle = app.clone();
    tauri::async_runtime::spawn(async move { login::open(&handle) });
}

#[tauri::command]
fn close_login(app: AppHandle) {
    let handle = app.clone();
    tauri::async_runtime::spawn(async move { login::close(&handle) });
}

/// Shared by the open_settings command and the recovery rebuild restore path.
pub(crate) fn show_settings_window(app: &AppHandle) {
    if !recovery::gate_show(app, "settings") {
        return;
    }
    app.state::<AppState>()
        .settings_open
        .store(true, Ordering::SeqCst);
    if let Some(w) = app.get_webview_window("settings") {
        // Content-sized sheet (PLAN §4): pin the size from the last report
        // before showing, so the window never flashes at a stale height.
        panel::apply_settings_size(app);
        let _ = w.show();
        let _ = w.set_focus();
    }
    // The settings window is reused (hidden, never destroyed): tell the
    // frontend to backfill the current settings every time it opens (SPEC 13.2)
    recovery::note_ui_event(app, "settings", "show");
    recovery::set_last_visible(app, "settings", true);
    let _ = app.emit("settings-show", ());
    schedule_cli_recheck(app);
}

#[tauri::command]
fn close_settings(app: AppHandle) {
    app.state::<AppState>()
        .settings_open
        .store(false, Ordering::SeqCst);
    recovery::set_last_visible(&app, "settings", false);
    if let Some(w) = app.get_webview_window("settings") {
        let hid = w.hide();
        recovery::log(&format!(
            "settings: hide -> {:?} visible={:?}",
            hid,
            w.is_visible().unwrap_or(false)
        ));
    } else {
        recovery::log("settings: hide -> window not found");
    }
    recovery::note_ui_event(&app, "settings", "hide");
    // The suppressed blur never arrives: closing settings has to close the
    // panel's focus loop itself, or the panel sits there until the next blur.
    panel::collapse_after_settings_close(&app);
}

/// Skills window: same reuse pattern as settings (SPEC 21). The scan itself
/// is lazy — it only runs when the frontend calls get_skills.
#[tauri::command]
fn open_skills(app: AppHandle) {
    show_skills_window(&app);
}

/// Shared by the open_skills command and the recovery rebuild restore path.
pub(crate) fn show_skills_window(app: &AppHandle) {
    if !recovery::gate_show(app, "skills") {
        return;
    }
    app.state::<AppState>()
        .skills_open
        .store(true, Ordering::SeqCst);
    if let Some(w) = app.get_webview_window("skills") {
        // Same DPI-inflation guard as show_panel: pin the size on every open.
        let _ = w.set_size(tauri::LogicalSize::new(404.0, 520.0));
        let _ = w.show();
        let _ = w.set_focus();
    }
    recovery::note_ui_event(app, "skills", "show");
    recovery::set_last_visible(app, "skills", true);
    let _ = app.emit("skills-show", ());
}

#[tauri::command]
fn close_skills(app: AppHandle) {
    app.state::<AppState>()
        .skills_open
        .store(false, Ordering::SeqCst);
    recovery::set_last_visible(&app, "skills", false);
    if let Some(w) = app.get_webview_window("skills") {
        let _ = w.hide();
    }
    recovery::note_ui_event(&app, "skills", "hide");
}

/// Cached skill list; `refresh` forces a rescan. Read-only (SPEC 21.2).
/// Async so the file scan never blocks the main thread / webviews.
#[tauri::command]
async fn get_skills(app: AppHandle, refresh: bool) -> Result<Vec<skills::SkillInfo>, ()> {
    let st = app.state::<AppState>();
    if !refresh {
        if let Some(cached) = st.skills_cache.read().unwrap().clone() {
            return Ok(cached);
        }
    }
    let list = match tauri::async_runtime::spawn_blocking(skills::scan).await {
        Ok(list) => list,
        // The blocking task panicked or was cancelled. Reporting a failure is the
        // only honest answer: an empty list would be cached as "no skills" and
        // the pane could not tell the difference.
        Err(_) => return Err(()),
    };
    *st.skills_cache.write().unwrap() = Some(list.clone());
    Ok(list)
}

/// Save -> persist -> ApplyAutoStart -> apply theme -> Reschedule -> close (SPEC 13.2).
#[tauri::command]
fn save_settings(app: AppHandle, settings: SaveSettingsArgs) {
    {
        let st = app.state::<AppState>();
        let mut cur = st.settings.write().unwrap();
        cur.theme = settings::normalize_theme(&settings.theme).to_string();
        // Clamp at the IPC boundary: polling multiplies this by 60 seconds
        cur.refresh_minutes = settings::normalize_interval(settings.refresh_minutes);
        cur.auto_start = settings.auto_start;
        settings::save(&cur);
        settings::apply_auto_start(&cur);
    }
    theme_watch::apply_now(&app);
    // Both loops restart on the new interval; their own last-good slots and
    // in-flight fetches are untouched (PLAN §5.3).
    {
        let st = app.state::<AppState>();
        st.schedule(state::Provider::Kimi).restart();
        st.schedule(state::Provider::Deepseek).restart();
    }
    close_settings(app);
}

#[tauri::command]
fn open_releases(app: AppHandle) {
    use tauri_plugin_opener::OpenerExt;
    let _ = app.opener().open_url(RELEASES_URL, None::<&str>);
}

#[tauri::command]
fn open_console(app: AppHandle) {
    use tauri_plugin_opener::OpenerExt;
    let _ = app.opener().open_url(CONSOLE_URL, None::<&str>);
}

/// Self-update check, cached for six hours (PLAN §5.4). The settings sheet asks
/// on every open — an anonymous GitHub API call is limited to 60 per hour, and
/// the answer only changes when a release is published — so `force: false`
/// serves the cache and only the button asks for a fresh round trip.
#[tauri::command]
async fn check_app_update(app: AppHandle, force: bool) -> AppUpdateStatus {
    run_app_update_check(&app, force).await
}

/// The release page of this project. The URL is a constant on this side, never
/// a parameter: the renderer — and anything that ever reaches one of these local
/// pages as markup — must not be able to name an address the app opens.
#[tauri::command]
fn open_latest_release(app: AppHandle) {
    use tauri_plugin_opener::OpenerExt;
    let _ = app
        .opener()
        .open_url(format!("{}/latest", selfupdate::RELEASES_URL), None::<&str>);
}

/// The confirmation copy for "Clear local data…" depends on portable vs
/// normal mode; the backend owns the decision (HANDOFF 2026-12-27).
#[tauri::command]
fn local_data_info() -> LocalDataInfoDto {
    LocalDataInfoDto {
        mode: cleanup::current_mode().as_str().to_string(),
    }
}

/// Confirmed "Clear data and exit": spawn the cleanup helper and wait until its
/// page reports ready (it called `cleanup_run`), then hide every window and
/// leave. The helper waits for this process to exit and takes over the
/// single-instance mutex before deleting anything (PLAN §5.5 / §7). A helper
/// that exits early or never becomes ready is killed and reported as
/// `helper-start-failed`; the app keeps running and nothing was removed.
#[tauri::command]
async fn clear_local_data(app: AppHandle) -> Result<(), String> {
    let st = app.state::<AppState>();
    if st.cleanup_started.swap(true, Ordering::SeqCst) {
        return Err("already-started".to_string());
    }
    let Ok(exe) = std::env::current_exe() else {
        st.cleanup_started.store(false, Ordering::SeqCst);
        return Err("helper-start-failed".to_string());
    };
    let theme = st.effective_theme.read().unwrap().clone();
    let main_pid = std::process::id();
    let ready_file = cleanup::helper_ready_path(main_pid);
    let launched = tauri::async_runtime::spawn_blocking(move || {
        cleanup::spawn_helper(&exe, main_pid, &theme, &ready_file)
    })
    .await;
    if !matches!(launched, Ok(Ok(()))) {
        st.cleanup_started.store(false, Ordering::SeqCst);
        return Err("helper-start-failed".to_string());
    }
    recovery::log("cleanup: helper ready; closing windows and exiting");
    for window in app.webview_windows().values() {
        let _ = window.hide();
    }
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        // Give the command's Ok a moment to reach the page (it disables the
        // dialog buttons while the helper takes over), then leave. Window
        // teardown and process exit release the single-instance mutex.
        tokio::time::sleep(Duration::from_millis(120)).await;
        handle.exit(0);
    });
    Ok(())
}

#[tauri::command]
fn finish_hide_panel(app: AppHandle) {
    panel::finish_hide(&app);
}

#[tauri::command]
fn quit_app(app: AppHandle) {
    app.exit(0);
}

/// Tray menu items (SPEC 14): Open/Refresh/Settings/Skills/Exit; menu window closes first.
#[tauri::command]
fn menu_action(app: AppHandle, action: String) {
    recovery::set_last_visible(&app, "menu", false);
    if let Some(w) = app.get_webview_window("menu") {
        let _ = w.hide();
    }
    recovery::note_ui_event(&app, "menu", "hide");
    match action.as_str() {
        "open" => panel::toggle_panel(&app, false),
        "refresh" => refresh_now(app),
        "settings" => open_settings(app),
        "skills" => open_skills(app),
        "quit" => app.exit(0),
        _ => {}
    }
}

/// Frontend-reported content height of the menu (WPF SizeToContent equivalent).
#[tauri::command]
fn menu_height(app: AppHandle, height: f64) {
    if (20.0..600.0).contains(&height) {
        *app.state::<AppState>().menu_height.lock().unwrap() = height;
    }
}

/// Frontend-reported content height of the main panel (PLAN §4). Applied at
/// once so a height change while the panel is visible keeps the card's
/// bottom-right corner pinned instead of jumping on the next show.
#[tauri::command]
fn panel_height(app: AppHandle, height: f64) {
    if (80.0..2000.0).contains(&height) {
        *app.state::<AppState>().panel_height.lock().unwrap() = height;
        panel::apply_panel_size(&app);
    }
}

/// Frontend-reported content height of the settings window (PLAN §4).
#[tauri::command]
fn settings_height(app: AppHandle, height: f64) {
    if (80.0..2000.0).contains(&height) {
        *app.state::<AppState>().settings_height.lock().unwrap() = height;
        panel::apply_settings_size(&app);
    }
}

#[tauri::command]
fn start_drag(window: WebviewWindow) {
    let _ = window.start_dragging();
}

// ---- Update check with event emission ----

/// Run the CLI version check and emit every intermediate snapshot (issue #84):
/// `Startup`/`Manual` announce `checking` first, the local probe publishes as
/// soon as it settles (last-good retained on failure), and the network lane
/// updates latest/badge whenever its cached or fresh answer resolves. Each lane
/// has its own gate in `AppState`, so overlapping checks never queue or let an
/// older answer overwrite a newer one.
pub async fn check_and_emit(app: &AppHandle, trigger: CheckTrigger) {
    let st = app.state::<AppState>();
    let handle = app.clone();
    update::check_and_publish(
        update::UpdateContext::new(
            &st.update_local_gate,
            &st.update_network_gate,
            &st.update,
            &st.last_update_probe,
        ),
        trigger,
        update::detect_local_version,
        update::fetch_latest,
        move |status| {
            let _ = handle.emit("update-status", status);
        },
    )
    .await;
}

/// Passive CLI version recheck on panel/settings show or a tab switch, at most
/// once per 30 s. A manual Refresh or startup probe counts toward the same
/// window, so opening the panel right after one does not run a second probe.
pub(crate) fn schedule_cli_recheck(app: &AppHandle) {
    if is_headless_test() {
        return;
    }
    let st = app.state::<AppState>();
    let now = Instant::now();
    {
        let mut last = st
            .last_update_probe
            .lock()
            .unwrap_or_else(|e| e.into_inner());
        if !update::recheck_due(*last, now) {
            return;
        }
        *last = Some(now);
    }
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        check_and_emit(&app, CheckTrigger::Passive).await;
    });
}

/// Shared by the `check_app_update` command and the silent startup tick (PLAN
/// §5.4). Background callers get the cache; a forced call waits for an in-flight
/// check and reuses an answer that landed while it waited, so one click costs at
/// most one request.
async fn run_app_update_check(app: &AppHandle, force: bool) -> AppUpdateStatus {
    /// Six hours: long enough that the sheet never spends the anonymous
    /// 60-per-hour budget, short enough that a long-resident tray icon cannot
    /// sit on a verdict from a week ago.
    const FRESH_FOR: Duration = Duration::from_secs(6 * 60 * 60);
    /// The floor a *background* check obeys — it exists so a page that asks on
    /// every render cannot be used as a request amplifier. A forced check (the
    /// button) is allowed past it: "click Check for updates to retry" must
    /// actually retry.
    const MIN_GAP: Duration = Duration::from_secs(30);

    let started = Instant::now();
    let st = app.state::<AppState>();
    if !force {
        let fresh = st
            .app_update_at
            .lock()
            .unwrap()
            .is_some_and(|at| at.elapsed() < FRESH_FOR);
        if fresh {
            return st.app_update.read().unwrap().clone();
        }
    }
    let tried_recently = st
        .app_update_tried
        .lock()
        .unwrap()
        .is_some_and(|at| at.elapsed() < MIN_GAP);
    // The floor is for background callers only. A failed check tells the user to
    // "click Check for updates to retry"; a forced click that silently returned
    // the same failure for 30 s made that instruction a lie.
    if !force && tried_recently {
        return st.app_update.read().unwrap().clone();
    }
    // A forced check must really ask: wait for an in-flight check instead of
    // answering with whatever the state holds (possibly `checked: false`), while
    // a background caller keeps the cache rather than stacking a request.
    let _gate = if force {
        let gate = st.app_update_gate.lock().await;
        // A check that finished while this one waited has just answered the
        // question: reuse it instead of spending a second request on the same
        // release. Only a failure (which clears the stamp) falls through to a
        // real retry — that is what the retry text promises.
        let answered = st
            .app_update_at
            .lock()
            .unwrap()
            .is_some_and(|at| at >= started);
        if answered {
            return st.app_update.read().unwrap().clone();
        }
        gate
    } else {
        match st.app_update_gate.try_lock() {
            Ok(gate) => gate,
            Err(_) => return st.app_update.read().unwrap().clone(),
        }
    };
    let status = selfupdate::check().await;
    *st.app_update_tried.lock().unwrap() = Some(Instant::now());
    // The stamp is the freshness of a real answer, so a failure clears it: leaving
    // a previous success's stamp in place would serve the failure from cache for
    // six hours without retrying (PLAN §5.4).
    *st.app_update_at.lock().unwrap() = if status.check_failed {
        None
    } else {
        Some(Instant::now())
    };
    *st.app_update.write().unwrap() = status.clone();
    // The tray tooltip carries the update line (PLAN §5.4) and is rebuilt from
    // the state this check just refreshed, whichever caller ran it.
    crate::tray::update_tooltip(app);
    // An open sheet has no other way to learn the answer of a check it did not
    // start (the startup tick, or the request it was waiting on): without this
    // event it sits on the placeholder until the window is reopened.
    let _ = app.emit("app-update-status", &status);
    status
}

// ---- App wiring ----

/// Set by a `--test-*` run before it builds its headless windows. Distinct from
/// the app-data override on purpose: that variable also isolates a *normal*
/// instance (a second copy, a sandbox), which must keep the one-window-at-a-time
/// behaviour and the sheet restore.
static HEADLESS_TEST: AtomicBool = AtomicBool::new(false);

pub(crate) fn is_headless_test() -> bool {
    HEADLESS_TEST.load(Ordering::SeqCst)
}

/// Diagnostic/test override: redirect all app directories (including the
/// WebView2 user-data folder and `webview.log`) under one root. Used to run a
/// second instance or a sandboxed test without touching the user profile
/// (SPEC 22.5). Empty/unset means the normal per-user locations.
pub(crate) fn app_data_dir_override() -> Option<std::path::PathBuf> {
    let dir = std::env::var("QUOTA_TRAY_APP_DATA_DIR").ok()?;
    if dir.is_empty() {
        return None;
    }
    let path = std::path::PathBuf::from(&dir);
    // Tauri resolves a relative Root against the exe directory, while a bare
    // PathBuf resolves against the CWD — reject relatives so settings/log/
    // WebView2 data cannot split across two places.
    if path.is_absolute() {
        return Some(path);
    }
    static WARNED: std::sync::OnceLock<()> = std::sync::OnceLock::new();
    if WARNED.set(()).is_ok() {
        eprintln!("QUOTA_TRAY_APP_DATA_DIR ignored (not an absolute path): {dir}");
    }
    None
}

fn apply_app_data_dir_override(context: &mut tauri::Context<tauri::Wry>) {
    if let Some(dir) = app_data_dir_override() {
        context.config_mut().app.app_directories_override =
            Some(tauri::utils::config::AppDirectoriesOverride::Root(dir));
    }
}

fn build_state() -> AppState {
    let data = settings::load();
    let theme = theme_watch::effective(&data.theme);
    let state = AppState::new(data, theme);
    // Seed from the last successful payload so the pane has numbers before the
    // first poll lands (mirrors DeepseekService.StartAutoRefresh -> LoadCache).
    *state.last_deepseek.write().unwrap() = deepseek::load_cache();
    state
}

fn on_window_event(window: &tauri::Window, event: &tauri::WindowEvent) {
    match event {
        // Focus-loss: panel auto-hides (suppressed while settings is open),
        // menu closes immediately (SPEC 10.1 / 10.3)
        tauri::WindowEvent::Focused(false) => match window.label() {
            "main" => panel::on_main_blur(window.app_handle()),
            "menu" => {
                recovery::set_last_visible(window.app_handle(), "menu", false);
                let _ = window.hide();
                recovery::note_ui_event(window.app_handle(), "menu", "hide");
            }
            _ => {}
        },
        // Windows are single-instance reused: never destroy, only hide.
        // destroy() (recovery rebuild) bypasses CloseRequested on purpose.
        tauri::WindowEvent::CloseRequested { api, .. } => {
            // The DeepSeek sign-in window is the one temporary window: closing
            // it destroys it, and the next sign-in builds a fresh one (PLAN §4).
            if window.label() == login::LABEL {
                // A destroyed window is a real boundary: anything still in
                // flight must not save, retitle or (re)close a later window.
                window.app_handle().state::<AppState>().login.new_session();
                recovery::log("login: sign-in window closed");
                // The sheet was hidden when the console opened; put it back so
                // the user lands where they started, with fresh statuses
                // (PLAN §4). Scheduled, never called inline: this runs inside
                // the close event on the main thread, and showing a window
                // from there is a nested main-thread dispatch — the kind that
                // turns "close" into "nothing happens".
                if !crate::is_headless_test() {
                    let handle = window.app_handle().clone();
                    tauri::async_runtime::spawn(async move {
                        tokio::time::sleep(Duration::from_millis(120)).await;
                        crate::show_settings_window(&handle);
                    });
                }
                return;
            }
            api.prevent_close();
            let st = window.app_handle().state::<AppState>();
            match window.label() {
                "settings" => st.settings_open.store(false, Ordering::SeqCst),
                "skills" => st.skills_open.store(false, Ordering::SeqCst),
                _ => {}
            }
            recovery::set_last_visible(window.app_handle(), window.label(), false);
            let _ = window.hide();
            recovery::note_ui_event(window.app_handle(), window.label(), "hide");
            // Alt+F4 / WM_CLOSE is a close like any other: the panel's blur was
            // suppressed while the sheet was up, so the collapse check has to
            // run here too, or an always-on-top panel stays parked on screen
            // (PLAN §7). Skills is deliberately different — Windows hands focus
            // back to the panel, which stays visible and focused.
            if window.label() == "settings" {
                panel::collapse_after_settings_close(window.app_handle());
            }
        }
        tauri::WindowEvent::ScaleFactorChanged { scale_factor, .. } => {
            recovery::note_ui_event(
                window.app_handle(),
                window.label(),
                &format!("scale={scale_factor:.2}"),
            );
        }
        _ => {}
    }
}

/// Record a panic in `webview.log`. A windowed app has no console, so without
/// this a panic inside a command or an event handler is completely silent — it
/// looks like "the window opened but does nothing". Deliberately does not use
/// `recovery::log`: the panic may have happened while that lock was held.
pub fn install_panic_log() {
    install_panic_log_to(None);
}

/// Panic hook with an explicit log file. The cleanup helper passes its temp
/// profile path: writing to `config_dir()/webview.log` there would recreate the
/// directory the helper is deleting (PLAN §5.5).
pub fn install_panic_log_to(log_file: Option<std::path::PathBuf>) {
    std::panic::set_hook(Box::new(move |info| {
        use std::io::Write;
        let path = log_file.clone().unwrap_or_else(|| {
            app_data_dir_override()
                .unwrap_or_else(settings::config_dir)
                .join("webview.log")
        });
        if let Some(dir) = path.parent() {
            let _ = std::fs::create_dir_all(dir);
        }
        if let Ok(mut file) = std::fs::OpenOptions::new()
            .create(true)
            .append(true)
            .open(&path)
        {
            let location = info
                .location()
                .map(|l| format!("{}:{}", l.file(), l.line()))
                .unwrap_or_default();
            let _ = writeln!(
                file,
                "{} panic: {info} ({location})",
                chrono::Local::now().format("%Y-%m-%d %H:%M:%S%.3f")
            );
        }
    }));
}

fn invoke_handlers() -> impl Fn(tauri::ipc::Invoke) -> bool + Send + Sync + 'static {
    tauri::generate_handler![
        get_state,
        get_deepseek,
        get_kimi_usage,
        set_active_tab,
        refresh_now,
        open_settings,
        close_settings,
        credential_status,
        save_credential,
        clear_credentials,
        open_login,
        close_login,
        open_skills,
        close_skills,
        get_skills,
        save_settings,
        open_releases,
        open_console,
        check_app_update,
        open_latest_release,
        local_data_info,
        clear_local_data,
        finish_hide_panel,
        quit_app,
        menu_action,
        menu_height,
        panel_height,
        settings_height,
        start_drag,
    ]
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let mut context = tauri::generate_context!();
    apply_app_data_dir_override(&mut context);
    tauri::Builder::default()
        // Single instance first: a second launch exits immediately (SPEC 20)
        .plugin(tauri_plugin_single_instance::init(|_app, _args, _cwd| {}))
        .plugin(tauri_plugin_opener::init())
        .manage(build_state())
        .invoke_handler(invoke_handlers())
        .on_menu_event(|app, event| {
            let id: &str = event.id().as_ref();
            if id == "quotatray-fallback-quit" {
                app.exit(0);
            }
        })
        .setup(|app| {
            let handle = app.handle().clone();
            disable_dwm_corner_rounding(app);
            // WebView2 health: subscribe before any background task so a
            // failure during startup is still queued for the coordinator.
            recovery::install_all(&handle);
            recovery::start(&handle);
            // InPrivate replaced the sign-in window's old shared profile; wipe
            // that legacy profile once so a pre-upgrade console session cannot
            // stay on disk (see login::clear_legacy_profile_once).
            login::clear_legacy_profile_once(&handle);
            // A tray icon is this app's only entry point, but a shell that is
            // still starting (an Explorer restart, a session that has not
            // finished logging in) must not abort the process: swallow the
            // error per the baseline and keep trying until the icon lands.
            if let Err(error) = tray::build(app.handle()) {
                recovery::log(&format!("tray: build failed: {error}"));
                let handle = app.handle().clone();
                tauri::async_runtime::spawn(async move {
                    let mut retry_logged = false;
                    // Bounded: a permanently failing tray must not leave an
                    // invisible process alive, holding the single-instance
                    // mutex, with no window and no way to quit. After a minute
                    // the process exits so the next launch starts clean.
                    for _ in 0..12 {
                        tokio::time::sleep(Duration::from_secs(5)).await;
                        match tray::build(&handle) {
                            Ok(()) => {
                                recovery::log("tray: built after retry");
                                return;
                            }
                            Err(error) => {
                                if !retry_logged {
                                    recovery::log(&format!("tray: retry failed: {error}"));
                                    retry_logged = true;
                                }
                            }
                        }
                    }
                    recovery::log(
                        "tray: giving up after 60s; exiting to release the single-instance mutex",
                    );
                    handle.exit(1);
                });
            }
            let h = app.handle().clone();
            tauri::async_runtime::spawn(async move { polling::run(h).await });
            let h = app.handle().clone();
            tauri::async_runtime::spawn(async move { polling::run_deepseek(h).await });
            let h = app.handle().clone();
            tauri::async_runtime::spawn(async move { kimi_usage::run(h).await });
            let h = app.handle().clone();
            tauri::async_runtime::spawn(
                async move { check_and_emit(&h, CheckTrigger::Startup).await },
            );
            // Self-update check (PLAN §5.4): five seconds in, so it never
            // competes with the 2 s first quota fetch on a cold start. `force`
            // is false on purpose — a sheet opened during these five seconds has
            // already stamped the cache, and this tick must reuse that answer
            // instead of spending a second request on the same release. The
            // result is still emitted: a sheet that is already open renders it.
            let h = app.handle().clone();
            tauri::async_runtime::spawn(async move {
                tokio::time::sleep(Duration::from_secs(5)).await;
                run_app_update_check(&h, false).await;
            });
            let h = app.handle().clone();
            tauri::async_runtime::spawn(async move { theme_watch::watch(h).await });
            // Repair a stale autostart entry (PLAN §7): a portable exe that
            // moved leaves the Run value naming a vanished file, and Windows
            // then launches nothing at the next logon without a trace. Off the
            // main thread — the filesystem probe can block for an SMB timeout
            // on an offline network path, and startup must not wait on it.
            let h = app.handle().clone();
            tauri::async_runtime::spawn_blocking(move || {
                let data = h.state::<AppState>().settings.read().unwrap().clone();
                settings::repair_auto_start(&data);
            });
            Ok(())
        })
        .on_window_event(on_window_event)
        .build(context)
        .expect("error while building tauri application")
        // Tauri exits when the last window is destroyed. A BrowserProcessExited
        // recovery destroys all four windows at once, so that implicit exit
        // must be prevented until the rebuild completes; explicit quits
        // (app.exit(code), code = Some) still exit normally.
        .run(|_app, event| {
            if let tauri::RunEvent::ExitRequested { api, code, .. } = event {
                if code.is_none() {
                    api.prevent_exit();
                }
            }
        });
}

/// Remove stale `--test-ui` WebView2 data directories from earlier runs.
/// A clean exit also tries to delete its own directory, but WebView2 can keep
/// files locked for ~10 s after the process exits; leftovers are swept here
/// once they are no longer plausibly owned by a running test instance.
fn cleanup_stale_test_dirs() {
    let Ok(entries) = std::fs::read_dir(std::env::temp_dir()) else {
        return;
    };
    let now = std::time::SystemTime::now();
    for entry in entries.flatten() {
        let name = entry.file_name();
        if !name.to_string_lossy().starts_with("quota-tray-testui-") {
            continue;
        }
        let Ok(meta) = entry.metadata() else {
            continue;
        };
        let Ok(created) = meta.created() else {
            continue;
        };
        let stale = now
            .duration_since(created)
            .map(|age| age > std::time::Duration::from_secs(600))
            .unwrap_or(false);
        if stale {
            let _ = std::fs::remove_dir_all(entry.path());
        }
    }
}

fn remove_test_dir(path: &std::path::Path) {
    // WebView2 child processes may still hold files when the app returns from
    // the event loop; retry briefly before leaving the directory to the stale
    // sweep on the next run.
    for _ in 0..25 {
        if std::fs::remove_dir_all(path).is_ok() || !path.exists() {
            return;
        }
        std::thread::sleep(std::time::Duration::from_millis(200));
    }
}

/// --test-ui: apply the current theme and construct all four windows to
/// validate resource resolution, printing one OK line per window (SPEC 19).
/// Runs WITHOUT the single-instance plugin so it works alongside a live GUI,
/// and with its own app-data root so the WebView2 user-data folder never
/// collides with a running instance (SPEC 22.5).
pub fn run_ui_test() {
    run_headless_windows(false);
}

/// --test-login (PLAN §8): verify the DeepSeek sign-in chain end to end.
/// The verification half runs first against the real config (it may perform the
/// migration into the shared credential dir and remember a usage base); the
/// window half builds the real sign-in webview and proves the page -> host
/// capture channel by firing the hook's own sender with a probe.
fn block_on_local<F: std::future::Future>(fut: F) -> F::Output {
    let rt = tokio::runtime::Builder::new_current_thread()
        .enable_all()
        .build()
        .expect("failed to build a local tokio runtime");
    rt.block_on(fut)
}

pub fn run_login_test(verbose: bool) {
    let status = deepseek::credentials::status();
    // Printed before the isolated app-data root is installed below, so it names
    // the real config; say so, or it reads as a contradiction with the empty
    // account the sign-in window is then built against.
    println!("credentialSource={} (real config)", status.source.as_str());
    println!("apiKeyConfigured={}", status.api_key);
    println!("userTokenConfigured={}", status.user_token);
    if verbose {
        match deepseek::client::load_usage_base() {
            Some(base) => println!("usageBase={base}"),
            None => println!("usageBase=(not learned yet)"),
        }
    }
    let creds = deepseek::credentials::load();
    match creds.user_token.as_deref() {
        Some(token) => {
            // A throwaway single-threaded runtime, not `tauri::async_runtime`: the
            // isolated app-data root is set later (before the webviews are built)
            // and `std::env::set_var` must not run while worker threads may be
            // reading the environment. The global runtime's workers outlive this
            // call; this one is dropped before that point.
            match block_on_local(deepseek::client::verify_user_token(token)) {
                Ok(()) => println!("verify=ok"),
                Err(error) => println!("verify={error}"),
            }
        }
        None => println!("verify=skipped(no-user-token)"),
    }
    run_headless_windows(true);
}

/// --test-usage (PLAN §5.1): run the local cache scan twice and print the result.
/// The first call walks the session tree (or resumes from the index); the second
/// only re-stats known files — that difference is the incremental proof.
pub fn run_usage_test() {
    let first = kimi_usage::scan();
    println!(
        "scan1: files={} requests(7d)={} requests(today)={} ms={}",
        first.files, first.week.requests, first.today.requests, first.scan_ms
    );
    let second = kimi_usage::scan_known();
    println!(
        "scan2: requests(7d)={} requests(today)={} ms={}",
        second.week.requests, second.today.requests, second.scan_ms
    );
    match serde_json::to_string_pretty(&second) {
        Ok(json) => println!("{json}"),
        Err(e) => println!("serialize error: {e}"),
    }
}

/// Shared scaffolding for the two headless window tests. `with_login` adds the
/// on-demand DeepSeek sign-in window and its channel probe.
fn run_headless_windows(with_login: bool) {
    cleanup_stale_test_dirs();
    // Mark the run before any window exists: the "one window at a time" paths
    // must not hide/restore the sheet for a self-check, and the app-data
    // override alone is not that signal (a sandboxed normal instance uses it too).
    HEADLESS_TEST.store(true, Ordering::SeqCst);
    let test_root = std::env::temp_dir().join(format!("quota-tray-testui-{}", std::process::id()));
    let mut context = tauri::generate_context!();
    // Keep the diagnostic log inside the same isolated root (SPEC 22.5), and
    // inherit the user's saved theme/interval so the self-check still renders
    // with the "current theme" (SPEC 19) without touching the real file.
    let real_settings = settings::config_dir().join("settings.json");
    let _ = std::fs::create_dir_all(&test_root);
    let _ = std::fs::copy(real_settings, test_root.join("settings.json"));
    std::env::set_var("QUOTA_TRAY_APP_DATA_DIR", &test_root);
    context.config_mut().app.app_directories_override = Some(
        tauri::utils::config::AppDirectoriesOverride::Root(test_root.clone()),
    );
    let result = tauri::Builder::default()
        .plugin(tauri_plugin_opener::init())
        .manage(build_state())
        .invoke_handler(invoke_handlers())
        .setup(move |app| {
            let handle = app.handle().clone();
            recovery::install_all(&handle);
            recovery::start(&handle);
            for (label, name) in [
                ("main", "MainWindow"),
                ("settings", "SettingsWindow"),
                ("skills", "SkillsWindow"),
                ("menu", "TrayMenuWindow"),
            ] {
                match app.get_webview_window(label) {
                    Some(w) => {
                        let _ = w.show();
                        if label == "main" {
                            let _ = app.emit("panel-show", ());
                        }
                        println!("{name} OK");
                    }
                    None => println!("UI-FAIL: {name}: window was not created"),
                }
            }
            // --test-ui also exercises the local cache scan: it is the only
            // headless path that renders the Kimi pane with real session data.
            let usage_handle = app.handle().clone();
            tauri::async_runtime::spawn(async move { kimi_usage::run(usage_handle).await });
            if with_login {
                login::open(app.handle());
                match app.get_webview_window(login::LABEL) {
                    Some(_) => println!("LoginWindow OK"),
                    None => println!("LOGIN-FAIL: LoginWindow: window was not created"),
                }
            }
            // Give the webviews a moment to actually load, then exit headless.
            // Also emit panel-show (after the page's listeners attach) and suppress
            // the focus-loss auto-hide so the panel stays visible for inspection.
            app.state::<AppState>()
                .settings_open
                .store(true, Ordering::SeqCst);
            let handle = app.handle().clone();
            std::thread::spawn(move || {
                std::thread::sleep(std::time::Duration::from_millis(2500));
                let _ = handle.emit("panel-show", ());
                // Lets the skills window render its list in --test-ui too.
                let _ = handle.emit("skills-show", ());
            });
            if with_login {
                let probe = app.handle().clone();
                std::thread::spawn(move || {
                    // The page needs to be up before its injected hook exists.
                    std::thread::sleep(std::time::Duration::from_millis(3500));
                    if let Some(w) = probe.get_webview_window(login::LABEL) {
                        let _ = w.eval(login::probe_script());
                    }
                    std::thread::sleep(std::time::Duration::from_millis(1200));
                    if login::probe_seen(&probe) {
                        println!("LoginWindow capture channel OK");
                    } else {
                        println!("LOGIN-FAIL: capture channel: the hook never reached the host");
                    }
                    if login::candidate_seen(&probe) {
                        println!("LoginWindow fetch capture OK");
                    } else {
                        println!(
                            "LOGIN-FAIL: fetch capture: the hook saw no token on a fetch call"
                        );
                    }
                });
            }
            let exit_handle = app.handle().clone();
            std::thread::spawn(move || {
                let hold = if with_login { 7000 } else { 6000 };
                std::thread::sleep(std::time::Duration::from_millis(hold));
                // Graceful exit so app.run returns and the test data dir can
                // be removed; std::process::exit would skip that cleanup.
                exit_handle.exit(0);
            });
            Ok(())
        })
        .build(context);
    match result {
        Ok(app) => app.run(|_app, event| {
            // Same last-window guard as the GUI path: a test-triggered rebuild
            // must not let Tauri exit before the windows are recreated.
            if let tauri::RunEvent::ExitRequested { api, code, .. } = event {
                if code.is_none() {
                    api.prevent_exit();
                }
            }
        }),
        Err(e) => println!("UI-FAIL: {e}"),
    }
    remove_test_dir(&test_root);
}
