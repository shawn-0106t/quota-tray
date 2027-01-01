// Panel + menu window positioning and focus behavior (SPEC sections 10, 14, 15).
// The slide/fade animation itself runs in frontend CSS (SPEC 15); the backend
// only emits panel-show / panel-hide and hides the window when told to.

use crate::state::AppState;
use std::sync::atomic::Ordering;
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter, LogicalSize, Manager, PhysicalPosition};

// Window sizes include the transparent shadow fade room around the card:
// main/settings grew by 2*28px (margin 28), menu by 2*19px (margin 5 -> 24).
const PANEL_W: f64 = 424.0;
/// Transparent margin around the card in #root (shadow fade room).
const PANEL_MARGIN: f64 = 28.0;
/// Card edge to work-area corner.
const PANEL_GAP: f64 = 12.0;
const MENU_W: f64 = 188.0;

/// Primary-monitor work area in physical px (SPI_GETWORKAREA returns
/// physical pixels of the primary monitor for a per-monitor-aware process).
///
/// A failed call leaves the `RECT` zeroed, and every caller treats that as a
/// real work area: the panel would be sized to 80 px and parked at a negative
/// position, the settings sheet half off-screen, the menu at x = -158. The app
/// would then run with a tray icon and no window anywhere. Fall back to the
/// screen metrics rather than hand that tuple out.
fn query_work_area() -> Option<(f64, f64, f64, f64)> {
    use windows::Win32::Foundation::RECT;
    use windows::Win32::UI::WindowsAndMessaging::{
        SystemParametersInfoW, SPI_GETWORKAREA, SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS,
    };
    let mut rect = RECT::default();
    let ok = unsafe {
        SystemParametersInfoW(
            SPI_GETWORKAREA,
            0,
            Some(&mut rect as *mut _ as *mut core::ffi::c_void),
            SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS(0),
        )
    }
    .is_ok()
        && rect.right > rect.left
        && rect.bottom > rect.top;
    ok.then_some((
        rect.left as f64,
        rect.top as f64,
        rect.right as f64,
        rect.bottom as f64,
    ))
}

/// Primary-monitor work area in physical px for the normal app windows. A
/// failed call is logged through recovery (which creates
/// `config_dir/webview.log`).
pub(crate) fn work_area_phys() -> (f64, f64, f64, f64) {
    if let Some(area) = query_work_area() {
        return area;
    }
    use windows::Win32::UI::WindowsAndMessaging::{GetSystemMetrics, SM_CXSCREEN, SM_CYSCREEN};
    let (w, h) = unsafe { (GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)) };
    crate::recovery::log(&format!(
        "work area unavailable, falling back to the full screen {w}x{h}"
    ));
    (0.0, 0.0, w as f64, h as f64)
}

/// The same work area without the recovery log. The cleanup helper calls this
/// after deletion; `recovery::log` would recreate the app-data directory (and
/// `webview.log`) the helper just removed.
pub(crate) fn work_area_phys_silent() -> (f64, f64, f64, f64) {
    if let Some(area) = query_work_area() {
        return area;
    }
    use windows::Win32::UI::WindowsAndMessaging::{GetSystemMetrics, SM_CXSCREEN, SM_CYSCREEN};
    let (w, h) = unsafe { (GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)) };
    (0.0, 0.0, w as f64, h as f64)
}

/// Primary monitor scale factor (1.0 fallback).
pub(crate) fn primary_scale(app: &AppHandle) -> f64 {
    let scale = app
        .primary_monitor()
        .ok()
        .flatten()
        .map(|m| m.scale_factor())
        .unwrap_or(1.0);
    if scale > 0.0 {
        scale
    } else {
        1.0
    }
}

/// Primary-monitor work area in DIP (matches WPF SystemParameters.WorkArea).
fn work_area_dip(app: &AppHandle) -> (f64, f64, f64, f64) {
    let s = primary_scale(app);
    let (l, t, r, b) = work_area_phys();
    (l / s, t / s, r / s, b / s)
}

/// ShowNearTray: bottom-right of the work area, card edge 12px off the corner
/// (SPEC 10.1 / PLAN §4). The size comes from the frontend-reported content
/// height, and the position re-pins the card's bottom-right corner so resizing
/// never moves the visible edge.
pub fn show_panel(app: &AppHandle) {
    // Supplementary health gate (SPEC 22.3): never show a missing shell; the
    // request is replayed once the rebuild finishes.
    if !crate::recovery::gate_show(app, "main") {
        return;
    }
    let Some(w) = app.get_webview_window("main") else {
        return;
    };
    // Size + position FIRST, so the window never becomes visible at a stale
    // height (PLAN §4: show_panel 先按当前内容定尺寸再显示).
    apply_panel_size(app);
    app.state::<AppState>()
        .panel_hiding
        .store(false, Ordering::SeqCst);
    let _ = w.show();
    let _ = w.set_focus();
    let _ = app.emit("panel-show", ());
    crate::recovery::note_ui_event(app, "main", "show");
    crate::recovery::set_last_visible(app, "main", true);
    crate::schedule_cli_recheck(app);
}

/// Content height reported by the frontend (card + both shadow fade margins).
fn panel_height(app: &AppHandle) -> f64 {
    *app.state::<AppState>().panel_height.lock().unwrap()
}

/// Settings-window width; its height is content-measured like the panel's.
const SETTINGS_W: f64 = 404.0;

/// Content height reported for the settings window (card + margins).
fn settings_height(app: &AppHandle) -> f64 {
    *app.state::<AppState>().settings_height.lock().unwrap()
}

/// Size the settings window to its reported content height, and centre it the
/// first time (or whenever the height changes).
///
/// Re-centring on every open would throw away a position the user dragged the
/// sheet to — the title bar is draggable — so a repeated same-height apply only
/// re-pins the size (the DPI guard) and leaves the position alone.
pub(crate) fn apply_settings_size(app: &AppHandle) {
    let Some(w) = app.get_webview_window("settings") else {
        return;
    };
    let s = primary_scale(app);
    let (left, top, right, bottom) = work_area_phys();
    // PLAN §4: never exceed 90% of the work area height.
    let max_h = ((bottom - top) / s) * 0.9;
    let h = settings_height(app).clamp(120.0, max_h.max(120.0));
    let _ = w.set_size(LogicalSize::new(SETTINGS_W, h));
    let st = app.state::<AppState>();
    let mut applied = st.settings_applied_height.lock().unwrap();
    if (*applied - h).abs() < 0.5 {
        return;
    }
    *applied = h;
    drop(applied);
    let _ = w.set_position(PhysicalPosition::new(
        left + ((right - left) - SETTINGS_W * s) / 2.0,
        top + ((bottom - top) - h * s) / 2.0,
    ));
}

/// Resize the panel to the reported content height and re-pin the card's
/// bottom-right corner at (work-area corner - PANEL_GAP).
///
/// Size stays LOGICAL (tao re-scales the physical size from the logical size
/// on WM_DPICHANGED), position must be PHYSICAL: the window may currently sit
/// on a different monitor than the primary (Windows places new windows on the
/// launcher window's monitor), and LogicalPosition would convert using that
/// monitor's scale instead of the primary's.
pub(crate) fn apply_panel_size(app: &AppHandle) {
    let Some(w) = app.get_webview_window("main") else {
        return;
    };
    let s = primary_scale(app);
    let (wa_top, wa_bottom) = {
        let (_, top, _, bottom) = work_area_phys();
        (top, bottom)
    };
    // Clamp to the work area so a long content list can never push the card's
    // top edge above the screen (PLAN §4).
    let max_h = ((wa_bottom - wa_top) / s) - 2.0 * PANEL_GAP;
    let h = panel_height(app).clamp(80.0, max_h.max(80.0));
    let _ = w.set_size(LogicalSize::new(PANEL_W, h));
    let (_, _, wa_right, wa_bottom) = work_area_phys();
    // Window edges = card edges + the transparent margin; the card's visible
    // right/bottom edges sit PANEL_GAP inside the work area.
    //
    // Consequence (accepted, PLAN §4): the window itself ends
    // PANEL_MARGIN - PANEL_GAP = 16px past the work-area corner. That strip is
    // transparent but still hit-tested, so while the panel is open a click on
    // the taskbar's bottom-right corner lands on us (and only blurs the panel).
    // Clamping the window instead would move the card's visible edge inward.
    let _ = w.set_position(PhysicalPosition::new(
        wa_right - (PANEL_W + PANEL_GAP - PANEL_MARGIN) * s,
        wa_bottom - (h + PANEL_GAP - PANEL_MARGIN) * s,
    ));
}

/// Ask the frontend to play the slide-out animation (re-entry guarded).
pub fn start_hide(app: &AppHandle) {
    let st = app.state::<AppState>();
    if st.panel_hiding.swap(true, Ordering::SeqCst) {
        return;
    }
    // Every hide gets its own generation: the watchdog below must only ever
    // finish the hide that scheduled it.
    let generation = st.panel_hide_gen.fetch_add(1, Ordering::SeqCst) + 1;
    if app.emit("panel-hide", ()).is_err() {
        // No listener (the webview is between documents): reset instead of
        // latching, or every later hide would be a no-op for the rest of the
        // session — the panel would ignore both blur and the tray click.
        st.panel_hiding.store(false, Ordering::SeqCst);
        return;
    }
    // Watchdog: `finish_hide` is a frontend callback, and a webview rebuild
    // between the emit and the end of the animation loses it. Without this the
    // guard stays set and the panel can never be hidden again. It *completes*
    // the hide rather than only clearing the flag — releasing the latch alone
    // would leave the window on screen while the log claimed a hide.
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(Duration::from_millis(1500)).await;
        let st = handle.state::<AppState>();
        // A later hide bumped the generation: its latch and its `last_hide` are
        // not ours to touch.
        if st.panel_hide_gen.load(Ordering::SeqCst) != generation {
            return;
        }
        if st.panel_hiding.load(Ordering::SeqCst) {
            crate::recovery::log("panel: hide never finished, completing it");
            finish_hide(&handle);
        }
    });
}

/// Called by the frontend after the fade-out finished: actually hide + stamp
/// last_hide for the 300ms tray-click guard (SPEC 14 / 15.2).
/// Hard guard: if a panel-show happened after the hide started, the pending
/// finish_hide is stale and must not hide the freshly shown window.
pub fn finish_hide(app: &AppHandle) {
    let st = app.state::<AppState>();
    if !st.panel_hiding.swap(false, Ordering::SeqCst) {
        return;
    }
    crate::recovery::set_last_visible(app, "main", false);
    if let Some(w) = app.get_webview_window("main") {
        let _ = w.hide();
    }
    *st.last_hide.lock().unwrap() = Some(Instant::now());
    crate::recovery::note_ui_event(app, "main", "hide");
}

/// TogglePopup: visible -> hide, hidden -> show. Tray left-clicks within 300ms
/// of an auto-hide are ignored (same click caused the focus-loss hide first).
pub fn toggle_panel(app: &AppHandle, from_tray: bool) {
    if from_tray {
        let last_hide = {
            let st = app.state::<AppState>();
            let v = *st.last_hide.lock().unwrap();
            v
        };
        if let Some(t) = last_hide {
            if t.elapsed() < Duration::from_millis(300) {
                return;
            }
        }
    }
    let visible = app
        .get_webview_window("main")
        .map(|w| w.is_visible().unwrap_or(false))
        .unwrap_or(false);
    if visible {
        start_hide(app);
    } else {
        show_panel(app);
    }
}

/// Deactivated auto-hide, suppressed while the settings or skills window is
/// open (SPEC 20 / 21).
pub fn on_main_blur(app: &AppHandle) {
    let st = app.state::<AppState>();
    if st.settings_open.load(Ordering::SeqCst) || st.skills_open.load(Ordering::SeqCst) {
        return;
    }
    let visible = app
        .get_webview_window("main")
        .map(|w| w.is_visible().unwrap_or(false))
        .unwrap_or(false);
    if visible {
        start_hide(app);
    }
}

/// Closing the settings window is a focus change the panel never observes:
/// its blur was suppressed while settings was open, and hiding settings does
/// not produce a new `Focused(false)` for the panel. Close the loop here.
///
/// The check waits a beat because Windows usually hands focus back to the
/// panel after the child window disappears; hiding on the instant check would
/// fight that.
pub fn collapse_after_settings_close(app: &AppHandle) {
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(Duration::from_millis(150)).await;
        let st = app.state::<AppState>();
        if st.settings_open.load(Ordering::SeqCst) || st.skills_open.load(Ordering::SeqCst) {
            return; // reopened while the settle timer ran
        }
        let Some(panel) = app.get_webview_window("main") else {
            return;
        };
        if !panel.is_visible().unwrap_or(false) || panel.is_focused().unwrap_or(false) {
            return;
        }
        start_hide(&app);
    });
}

/// ShowAtCursor (SPEC 10.3): physical cursor px -> DIP, clamp horizontally,
/// flip up near the bottom edge, then steal the foreground so the menu
/// actually receives focus (otherwise Deactivated closes it at once).
pub fn show_menu(app: &AppHandle, px: f64, py: f64) {
    use windows::Win32::Foundation::{HWND, POINT};
    use windows::Win32::Graphics::Gdi::{MonitorFromPoint, MONITOR_DEFAULTTONEAREST};
    use windows::Win32::UI::HiDpi::{GetDpiForMonitor, MDT_EFFECTIVE_DPI};
    use windows::Win32::UI::WindowsAndMessaging::SetForegroundWindow;

    if !crate::recovery::gate_show(app, "menu") {
        return;
    }
    if crate::recovery::fallback_menu_active(app) {
        // The native quit-only menu is shown by the tray itself.
        return;
    }
    let Some(w) = app.get_webview_window("menu") else {
        return;
    };
    let hwnd: Option<HWND> = w.hwnd().ok().map(|h| HWND(h.0));
    // Mixed-DPI multi-monitor: the px->DIP conversion must use the scale of
    // the monitor UNDER THE CURSOR, not the menu window's (hidden windows sit
    // on the primary monitor, so GetDpiForWindow would use the wrong scale).
    let mut scale = 1.0f64;
    // Work area of the monitor UNDER THE CURSOR. `work_area_phys` is
    // SPI_GETWORKAREA, which only ever answers for the primary monitor: with the
    // cursor on a second screen the clamp dragged the menu back to the primary's
    // right edge, hundreds of pixels from the click (SPEC §20 asks for "the
    // cursor's screen").
    let mut cursor_area: Option<(f64, f64)> = None;
    unsafe {
        use windows::Win32::Foundation::RECT as WinRect;
        use windows::Win32::Graphics::Gdi::{GetMonitorInfoW, MONITORINFO};
        let mon = MonitorFromPoint(
            POINT {
                x: px as i32,
                y: py as i32,
            },
            MONITOR_DEFAULTTONEAREST,
        );
        let (mut dx, mut dy) = (0u32, 0u32);
        if GetDpiForMonitor(mon, MDT_EFFECTIVE_DPI, &mut dx, &mut dy).is_ok() {
            let s = dx as f64 / 96.0;
            if s > 0.0 {
                scale = s;
            }
        }
        let mut info = MONITORINFO {
            cbSize: std::mem::size_of::<MONITORINFO>() as u32,
            rcMonitor: WinRect::default(),
            rcWork: WinRect::default(),
            dwFlags: 0,
        };
        // `GetMonitorInfoW` answers with a BOOL, not a Result.
        if GetMonitorInfoW(mon, &mut info).as_bool() {
            cursor_area = Some((
                info.rcWork.right as f64 / scale,
                info.rcWork.bottom as f64 / scale,
            ));
        }
    }
    let cx = px / scale;
    let cy = py / scale;
    let (wa_right, wa_bottom) = match cursor_area {
        Some(area) => area,
        None => {
            let (_, _, right, bottom) = work_area_dip(app);
            (right, bottom)
        }
    };
    let h = {
        let st = app.state::<AppState>();
        let v = *st.menu_height.lock().unwrap();
        v
    };
    // The menu window gained 19px of transparent margin per side (5 -> 24,
    // shadow fade room) and the frontend now reports height + 2*24 instead of
    // + 2*5. Compute the position exactly as the old 150px/5px-margin layout
    // did (legacy_w / legacy_h), then shift the window origin -19px on both
    // axes so the visible card lands on the same screen spot as before,
    // including the bottom-edge flip-up branch.
    let legacy_w = MENU_W - 38.0; // 150: window grew 2*19px
    let legacy_h = h - 38.0; // reported height grew by 2*19px as well
    let left = cx.min(wa_right - legacy_w - 8.0) - 19.0;
    let top = if cy + legacy_h + 24.0 > wa_bottom {
        cy - legacy_h - 8.0
    } else {
        cy + 8.0
    } - 19.0;
    // SizeToContent equivalent: the frontend-reported height (content + 2*24px
    // shadow fade room) is the real window height; the conf height is only the
    // initial guess. Apply it so the card never overflows the window edge.
    // Size stays LOGICAL (tao re-scales physical size from it on
    // WM_DPICHANGED); position must be PHYSICAL — same launcher-monitor trap
    // as show_panel: the hidden menu window may sit on a monitor whose scale
    // differs from the cursor's, and LogicalPosition would convert with the
    // wrong scale.
    let _ = w.set_size(LogicalSize::new(MENU_W, h));
    let _ = w.set_position(PhysicalPosition::new(left * scale, top * scale));
    let _ = w.show();
    let _ = w.set_focus();
    if let Some(h) = hwnd {
        unsafe {
            let _ = SetForegroundWindow(h);
        }
    }
    crate::recovery::note_ui_event(app, "menu", "show");
    crate::recovery::set_last_visible(app, "menu", true);
}
