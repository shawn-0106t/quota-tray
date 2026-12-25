// Tray icon, 1:1 port of TrayManager (SPEC section 14):
// static icon, left-click toggles the panel, right-click opens the menu window
// at the cursor, hover (Enter/Move) prefetch-throttled at 10s, tooltip text only.

use crate::deepseek::DeepseekResult;
use crate::panel;
use crate::polling;
use crate::quota::{QuotaResult, QuotaWindow, QuotaWindowKind};
use crate::selfupdate::AppUpdateStatus;
use crate::state::AppState;
use std::time::{Duration, Instant};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::{AppHandle, Manager};

const ICON_PNG: &[u8] = include_bytes!("../icons/tray.png");

/// Programmatic 48x48 copy of the tray mark, used only if the PNG above fails to
/// decode: the same two accent bars on the same 24-unit grid as
/// `demo/make_icon.py`, supersampled 4x so the corners stay clean.
fn fallback_icon() -> tauri::image::Image<'static> {
    const S: usize = 48;
    const SS: usize = 4;
    const GRID: f64 = 24.0;
    const RADIUS: f64 = 1.6;
    const ACCENT: [u8; 3] = [0x8c, 0x74, 0xb1];
    const BARS: [(f64, f64, f64, f64); 2] = [(3.5, 4.5, 10.5, 19.5), (12.5, 10.0, 19.5, 19.5)];

    /// Rounded-rectangle coverage: clamp into the inset rect, then measure.
    fn inside(x: f64, y: f64, bar: (f64, f64, f64, f64)) -> bool {
        let (x0, y0, x1, y1) = bar;
        let cx = x.clamp(x0 + RADIUS, x1 - RADIUS);
        let cy = y.clamp(y0 + RADIUS, y1 - RADIUS);
        let dx = x - cx;
        let dy = y - cy;
        dx * dx + dy * dy <= RADIUS * RADIUS
    }

    let mut px = vec![0u8; S * S * 4];
    for sy in 0..S {
        for sx in 0..S {
            let mut hits = 0u32;
            for oy in 0..SS {
                for ox in 0..SS {
                    let gx = (sx as f64 + (ox as f64 + 0.5) / SS as f64) * GRID / S as f64;
                    let gy = (sy as f64 + (oy as f64 + 0.5) / SS as f64) * GRID / S as f64;
                    if BARS.iter().any(|bar| inside(gx, gy, *bar)) {
                        hits += 1;
                    }
                }
            }
            if hits > 0 {
                let i = (sy * S + sx) * 4;
                px[i] = ACCENT[0];
                px[i + 1] = ACCENT[1];
                px[i + 2] = ACCENT[2];
                px[i + 3] = (hits as f64 / (SS * SS) as f64 * 255.0).round() as u8;
            }
        }
    }
    tauri::image::Image::new_owned(px, S as u32, S as u32)
}

pub fn build(app: &AppHandle) -> tauri::Result<()> {
    let icon = tauri::image::Image::from_bytes(ICON_PNG).unwrap_or_else(|_| fallback_icon());
    TrayIconBuilder::with_id("tray")
        .icon(icon)
        .tooltip(tooltip_text(app))
        .on_tray_icon_event(|tray, event| {
            let app = tray.app_handle();
            match event {
                // MouseUp semantics (not click): more reliable for tray icons
                TrayIconEvent::Click {
                    button,
                    button_state: MouseButtonState::Up,
                    position,
                    ..
                } => match button {
                    MouseButton::Left => panel::toggle_panel(app, true),
                    MouseButton::Right => panel::show_menu(app, position.x, position.y),
                    _ => {}
                },
                // Hover-to-refresh, throttled at 10s (SPEC 14)
                TrayIconEvent::Enter { .. } | TrayIconEvent::Move { .. } => on_hover(app),
                _ => {}
            }
        })
        .build(app)?;
    Ok(())
}

fn on_hover(app: &AppHandle) {
    let st = app.state::<AppState>();
    {
        let mut last = st.last_hover.lock().unwrap();
        if let Some(t) = *last {
            if t.elapsed() < Duration::from_secs(10) {
                return;
            }
        }
        *last = Some(Instant::now());
    }
    let app2 = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh(&app2).await;
    });
    // Hover prefetch covers both providers under the same 10s throttle
    // (PLAN §5.3), so the pane is warm by the time the user opens it.
    let app3 = app.clone();
    tauri::async_runtime::spawn(async move {
        let _ = polling::safe_refresh_deepseek(&app3).await;
    });
}

/// Tooltip: two provider lines under the product name (PLAN §5.3). Each line
/// carries its own failure suffix, so a dead Kimi fetch never hides a healthy
/// DeepSeek balance. One extra line appears while a newer release is known
/// (PLAN §5.4) — the passive counterpart to the panel's `Update` badge.
pub fn update_tooltip(app: &AppHandle) {
    if let Some(tray) = app.tray_by_id("tray") {
        let _ = tray.set_tooltip(Some(tooltip_text(app)));
    }
}

fn tooltip_text(app: &AppHandle) -> String {
    let st = app.state::<AppState>();
    let kimi = st.last_quota.read().unwrap().clone();
    let deepseek = st.last_deepseek.read().unwrap().clone();
    let update = st.app_update.read().unwrap().clone();
    compose_tooltip(
        &kimi_line(kimi.as_ref()),
        &deepseek_line(deepseek.as_ref()),
        update_line(&update).as_deref(),
    )
}

fn compose_tooltip(kimi: &str, deepseek: &str, update: Option<&str>) -> String {
    let mut text = format!("Quota Tray\n{kimi}\n{deepseek}");
    if let Some(line) = update {
        text.push('\n');
        text.push_str(line);
    }
    text
}

/// The update line, if a newer release is known. A failed check is not a fault
/// and never adds a line (PLAN §3.5 / §5.4).
fn update_line(status: &AppUpdateStatus) -> Option<String> {
    if !status.update_available {
        return None;
    }
    status
        .latest
        .as_ref()
        .map(|v| format!("Update {v} available"))
}

fn kimi_line(last: Option<&QuotaResult>) -> String {
    match last {
        None => "Kimi --".to_string(),
        Some(l) => {
            // Only windows the provider actually returned are named, in the
            // fixed order five-hour → week → month (PLAN §5.1). A managed
            // response has no Weekly, so the old hardcoded pair would have
            // printed a made-up week percentage.
            let mut parts = Vec::new();
            for kind in [
                QuotaWindowKind::FiveHour,
                QuotaWindowKind::Weekly,
                QuotaWindowKind::Monthly,
            ] {
                if let Some(window) = l.windows.iter().find(|window| window.kind == kind) {
                    parts.push(format!("{} {}", window_label(kind), pct(window)));
                }
            }
            let mut text = if parts.is_empty() {
                "Kimi --".to_string()
            } else {
                format!("Kimi {}", parts.join(" · "))
            };
            if l.is_failure() {
                text.push_str(" (fetch failed)");
            }
            text
        }
    }
}

fn deepseek_line(last: Option<&DeepseekResult>) -> String {
    match last {
        None => "DeepSeek --".to_string(),
        Some(r) => {
            let mut text = match &r.balance {
                Some(b) => format!("DeepSeek {}", money(b.total, &b.currency)),
                None => "DeepSeek --".to_string(),
            };
            if r.is_failure() {
                text.push_str(" (fetch failed)");
            }
            text
        }
    }
}

/// Same rule as `fmtMoney` in common.ts: DeepSeek money is yuan and always
/// two decimals (PLAN §5.2).
fn money(amount: f64, currency: &str) -> String {
    let symbol = if currency == "USD" { "$" } else { "¥" };
    // Round at the cent BEFORE formatting: Rust's `{:.2}` breaks an exact tie to
    // even while JS `toFixed` picks the larger candidate, so ¥0.125 printed
    // "¥0.12" here and "¥0.13" in the pane (AGENTS: keep them identical).
    let cents = (amount * 100.0).round() / 100.0;
    format!("{symbol}{cents:.2}")
}

fn window_label(kind: QuotaWindowKind) -> &'static str {
    match kind {
        QuotaWindowKind::FiveHour => "5h",
        QuotaWindowKind::Weekly => "week",
        QuotaWindowKind::Monthly => "month",
    }
}

fn pct(window: &QuotaWindow) -> String {
    format!("{}%", window.percent.round() as i64)
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::Local;

    fn window(kind: QuotaWindowKind, percent: f64) -> QuotaWindow {
        QuotaWindow {
            kind,
            percent,
            reset_at: None,
        }
    }

    fn quota(windows: Vec<QuotaWindow>, error: Option<&str>) -> QuotaResult {
        QuotaResult {
            windows,
            extra: None,
            fetched_at: Local::now(),
            error: error.map(str::to_string),
        }
    }

    fn status(update_available: bool, latest: Option<&str>, check_failed: bool) -> AppUpdateStatus {
        AppUpdateStatus {
            current: "1.0.7".to_string(),
            latest: latest.map(str::to_string),
            update_available,
            check_failed,
            checked: true,
        }
    }

    /// The tooltip is three lines by default and gains a fourth only for a
    /// known newer release: a failed check is not a fault (PLAN §3.5), and an
    /// "available" verdict without a version has nothing to name.
    #[test]
    fn an_available_update_is_a_fourth_tooltip_line() {
        assert_eq!(
            update_line(&status(true, Some("1.0.8"), false)),
            Some("Update 1.0.8 available".to_string())
        );
        assert_eq!(update_line(&status(false, Some("1.0.7"), false)), None);
        assert_eq!(update_line(&status(false, None, true)), None);
        assert_eq!(update_line(&status(true, None, false)), None);

        assert_eq!(
            compose_tooltip(
                "Kimi 5h 5% · month 2%",
                "DeepSeek ¥3.00",
                Some("Update 1.0.8 available")
            ),
            "Quota Tray\nKimi 5h 5% · month 2%\nDeepSeek ¥3.00\nUpdate 1.0.8 available"
        );
        assert_eq!(
            compose_tooltip("Kimi --", "DeepSeek --", None),
            "Quota Tray\nKimi --\nDeepSeek --"
        );
    }

    #[test]
    fn managed_tooltip_names_only_the_windows_that_exist() {
        let current = quota(
            vec![
                window(QuotaWindowKind::FiveHour, 5.0),
                window(QuotaWindowKind::Monthly, 2.0),
            ],
            None,
        );
        assert_eq!(kimi_line(Some(&current)), "Kimi 5h 5% · month 2%");

        let monthly_only = quota(vec![window(QuotaWindowKind::Monthly, 2.0)], None);
        assert_eq!(kimi_line(Some(&monthly_only)), "Kimi month 2%");

        let five_only = quota(vec![window(QuotaWindowKind::FiveHour, 31.0)], None);
        assert_eq!(kimi_line(Some(&five_only)), "Kimi 5h 31%");
    }

    #[test]
    fn an_old_plan_can_show_three_windows_in_fixed_order() {
        // Deliberately out of order: the tray still prints 5h → week → month.
        let old = quota(
            vec![
                window(QuotaWindowKind::Monthly, 3.0),
                window(QuotaWindowKind::Weekly, 20.0),
                window(QuotaWindowKind::FiveHour, 10.0),
            ],
            None,
        );
        assert_eq!(kimi_line(Some(&old)), "Kimi 5h 10% · week 20% · month 3%");

        let legacy = quota(
            vec![
                window(QuotaWindowKind::Weekly, 20.0),
                window(QuotaWindowKind::FiveHour, 10.0),
            ],
            None,
        );
        assert_eq!(kimi_line(Some(&legacy)), "Kimi 5h 10% · week 20%");
    }

    #[test]
    fn empty_or_failed_kimi_lines_keep_the_placeholder_and_suffix() {
        assert_eq!(kimi_line(None), "Kimi --");
        assert_eq!(kimi_line(Some(&quota(Vec::new(), None))), "Kimi --");
        assert_eq!(
            kimi_line(Some(&quota(Vec::new(), Some("parse-error")))),
            "Kimi -- (fetch failed)"
        );
        assert_eq!(
            kimi_line(Some(&quota(Vec::new(), Some("no-token")))),
            "Kimi --"
        );
        let stale = quota(
            vec![
                window(QuotaWindowKind::FiveHour, 5.0),
                window(QuotaWindowKind::Monthly, 2.0),
            ],
            Some("HttpRequestException"),
        );
        assert_eq!(
            kimi_line(Some(&stale)),
            "Kimi 5h 5% · month 2% (fetch failed)"
        );
    }
}
