// Settings persistence + autostart, 1:1 port of SettingsService (SPEC section 18).

use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
#[serde(default)] // tolerate a partial settings.json: missing fields take defaults
pub struct SettingsData {
    pub theme: String,        // system | light | dark
    pub refresh_minutes: i64, // 1 | 5 | 10 | 30
    pub auto_start: bool,
    /// Provider tab the panel shows: `kimi` | `deepseek` (PLAN §4 / §7).
    pub active_tab: String,
}

impl Default for SettingsData {
    fn default() -> Self {
        SettingsData {
            theme: "system".to_string(),
            refresh_minutes: 5,
            auto_start: false,
            active_tab: "kimi".to_string(),
        }
    }
}

/// Portable mode: a `portable.dat` next to the exe pins the config dir to the
/// exe directory; otherwise %APPDATA%\QuotaTray (SPEC 18.1).
/// `QUOTA_TRAY_APP_DATA_DIR` (diagnostic/test override, SPEC 22.5) wins over both so
/// an isolated instance never touches the user's settings.
pub fn config_dir() -> PathBuf {
    if let Some(dir) = crate::app_data_dir_override() {
        return dir;
    }
    let exe_dir = std::env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(|d| d.to_path_buf()));
    if let Some(dir) = &exe_dir {
        if portable_mode() {
            return dir.clone();
        }
    }
    if let Ok(appdata) = std::env::var("APPDATA") {
        if !appdata.is_empty() {
            return PathBuf::from(appdata).join("QuotaTray");
        }
    }
    exe_dir.unwrap_or_else(|| PathBuf::from("."))
}

/// Portable mode: an empty `portable.dat` next to the exe (SPEC 18.1).
fn portable_mode() -> bool {
    if crate::app_data_dir_override().is_some() {
        return false;
    }
    std::env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(portable_marker))
        .unwrap_or(false)
}

/// Whether `dir` holds the portable-mode marker. Shared with the cleanup
/// helper so both sides agree on which directory is the app's config dir.
pub(crate) fn portable_marker(dir: &Path) -> bool {
    dir.join("portable.dat").exists()
}

/// Account-side state shared with the other Quota Tray build (the Slint spike in
/// `quota-tray-slint`): the DeepSeek credentials and the network-derived caches.
///
/// This is a FIXED location, deliberately not derived from `config_dir()`: the
/// other app has its own config dir, and both must write the same file or the
/// user configures the account twice. The rule, implemented identically by both
/// apps:
///   - portable mode: `config_dir()` itself — a portable build keeps its state
///     next to the exe and never shares. (WebView2's own profile still lives in
///     `%LOCALAPPDATA%`; that is the runtime's cache, not app state.)
///   - otherwise `%APPDATA%\QuotaTray\shared`.
///
/// Everything that is *this app's memory* stays in `config_dir()`:
/// `settings.json` (theme, interval, `ActiveTab` — different UI per app),
/// `webview.log`, and `deepseek-cache.json` (its timestamp means "when THIS app
/// last succeeded", so sharing it would let one app's failure stamp the other's
/// last-good numbers).
pub fn shared_dir() -> PathBuf {
    if portable_mode() {
        return config_dir();
    }
    if let Some(dir) = crate::app_data_dir_override() {
        return dir.join("shared");
    }
    if let Ok(appdata) = std::env::var("APPDATA") {
        if !appdata.is_empty() {
            return PathBuf::from(appdata).join("QuotaTray").join("shared");
        }
    }
    // APPDATA is always set for an interactive user, but a stripped environment
    // must still resolve to the SAME absolute place in both apps. Falling back
    // to an exe-relative directory would silently un-share the account, so try
    // the profile first; only a process with no environment at all (which could
    // not have loaded credentials in the first place) lands on `config_dir()`.
    if let Ok(profile) = std::env::var("USERPROFILE") {
        if !profile.is_empty() {
            return PathBuf::from(profile)
                .join("AppData")
                .join("Roaming")
                .join("QuotaTray")
                .join("shared");
        }
    }
    config_dir().join("shared")
}

fn file_path() -> PathBuf {
    config_dir().join("settings.json")
}

pub fn load() -> SettingsData {
    let Ok(text) = fs::read_to_string(file_path()) else {
        return SettingsData::default();
    };
    let mut data: SettingsData = serde_json::from_str(&text).unwrap_or_default();
    // Normalise once here so every reader — panel, commands — sees a valid tab
    // and an interval the sheet can actually display, even after a hand edit
    // (PLAN §7).
    data.active_tab = normalize_tab(&data.active_tab).to_string();
    data.refresh_minutes = normalize_interval(data.refresh_minutes);
    data.theme = normalize_theme(&data.theme).to_string();
    data
}

pub fn save(data: &SettingsData) {
    if let Ok(json) = serde_json::to_string_pretty(data) {
        // A crash mid-write must not leave a truncated file, which `load` would
        // silently turn into every setting's default.
        write_atomic(&file_path(), &json);
    }
}

/// The one atomic text write in the app: settings, the credential file, the
/// endpoint/model caches, the DeepSeek cache and the Kimi usage index all go
/// through here, so the properties below hold for every one of them.
///
/// The temp file is a **sibling of the target** (never a fixed directory such
/// as `shared_dir()`): `rename` is only guaranteed to work inside one directory,
/// and a cross-volume rename fails outright — with the caller's error swallowed,
/// that leaves the target untouched forever (review major 1). The per-process
/// name keeps two **processes** writing the same file from installing each
/// other's half-written body; two writers inside one process still share it
/// (`deepseek-endpoints.json` has such a pair), so this is a crash guard, not
/// mutual exclusion. Both failure paths delete the temp: nothing else knows its
/// name. The price is that a hard kill can leave one orphaned temp that nothing
/// sweeps (the fixed temp names this replaced were overwritten by the next
/// write); `deepseek::clear_cache` sweeps its own file's siblings, nothing
/// sweeps the rest.
pub(crate) fn write_atomic(path: &Path, text: &str) -> bool {
    let Some(dir) = path.parent() else {
        return false;
    };
    let _ = fs::create_dir_all(dir);
    let name = path.file_name().unwrap_or_default().to_string_lossy();
    let tmp = dir.join(format!("{name}.tmp-{}", std::process::id()));
    if fs::write(&tmp, text).is_err() || fs::rename(&tmp, path).is_err() {
        let _ = fs::remove_file(&tmp);
        return false;
    }
    true
}

/// Provider tab names as persisted in `ActiveTab` (PLAN §7). Anything that is
/// not `deepseek` reads as `kimi`, so a hand-edited or stale value can never
/// leave the panel with no pane selected.
pub fn normalize_tab(tab: &str) -> &'static str {
    if tab == "deepseek" {
        "deepseek"
    } else {
        "kimi"
    }
}

/// The refresh interval is one of four offered values, and the backend is the
/// one that has to enforce it: a stale file or a page that calls the command
/// with `2` would otherwise poll at a cadence the settings sheet cannot display
/// (the radio backfill would show 5 while the app used 2). Rounds *up* to the
/// next offered value, so an unrecognised setting never makes the app poll more
/// often than it says; past 30 it stays at 30.
pub fn normalize_interval(minutes: i64) -> i64 {
    const ALLOWED: [i64; 4] = [1, 5, 10, 30];
    ALLOWED
        .iter()
        .copied()
        .find(|allowed| *allowed >= minutes)
        .unwrap_or(30)
}

/// Theme names as persisted in `Theme` (PLAN §7). Anything else reads as
/// `system` — the same rule the tab and the interval follow: a hand-edited value
/// must not survive as a third state no control can show (and that
/// `theme_watch::effective` would silently treat as "follow the system").
pub fn normalize_theme(theme: &str) -> &'static str {
    match theme {
        "light" => "light",
        "dark" => "dark",
        _ => "system",
    }
}

const RUN_KEY: &str = r"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
const RUN_VALUE: &str = "QuotaTray";

/// Startup self-heal for the Run entry (PLAN §7). A portable exe moves and gets
/// replaced, while the stored value keeps whatever path was current at the last
/// save; at boot a value naming a vanished file launches nothing, silently.
/// When `AutoStart` is on and the entry is stale, it is rewritten to the
/// running exe. A healthy entry is left alone on purpose: running a copy from
/// somewhere else must not repoint autostart. `AutoStart: false` never deletes
/// here — only an explicit save owns that transition.
pub fn repair_auto_start(data: &SettingsData) {
    if !data.auto_start {
        return;
    }
    // A diagnostic/test instance must not rewrite the real autostart entry.
    if crate::app_data_dir_override().is_some() {
        return;
    }
    let registered = read_run_value();
    if !entry_is_stale(registered.as_deref()) {
        return;
    }
    let Ok(exe) = std::env::current_exe() else {
        return;
    };
    let value = format!("\"{}\"", exe.to_string_lossy());
    match write_run_value(&value) {
        Ok(()) => crate::recovery::log(&format!(
            "autostart: repaired the Run entry (was: {})",
            registered.as_deref().unwrap_or("<missing>")
        )),
        Err(()) => crate::recovery::log("autostart: Run entry stale but the rewrite failed"),
    }
}

/// Whether the stored entry needs repair. No entry (or one that names no path)
/// is stale. A value still carrying `%` is a REG_EXPAND_SZ-style entry read
/// unexpanded — it cannot be judged, so it is left alone. A missing volume
/// (an unplugged removable drive, an offline network share) is unknown, never
/// gone: Windows reports everything under a missing drive as
/// `ERROR_PATH_NOT_FOUND`, so the volume root is probed before the file is
/// blamed — rewriting then would steal autostart from a healthy copy that
/// merely sits on an unavailable volume. An unquoted value may be a whole
/// command line, so its first token is judged too before the entry is dead.
fn entry_is_stale(value: Option<&str>) -> bool {
    let Some(raw) = value else {
        return true;
    };
    let trimmed = raw.trim();
    if trimmed.is_empty() {
        return true;
    }
    let Some(path) = run_value_path(raw) else {
        return true;
    };
    if path.contains('%') {
        return false;
    }
    if !file_demonstrably_missing(path) {
        return false;
    }
    if trimmed.starts_with('"') {
        return true;
    }
    match command_line_path(path) {
        Some(first) if !first.contains('%') => file_demonstrably_missing(first),
        _ => true,
    }
}

/// Whether the file is *demonstrably* gone. A present volume with a missing
/// file is a real absence; a missing volume root is not proof — `try_exists`
/// answers `Ok(false)` for every path under an unplugged drive, which is
/// indistinguishable from a moved exe without this probe. Unknown answers are
/// never "gone".
fn file_demonstrably_missing(path: &str) -> bool {
    match Path::new(path).try_exists() {
        Ok(true) => false,
        Ok(false) => match volume_root(Path::new(path)) {
            Some(root) if root.as_path() != Path::new(path) => {
                matches!(root.try_exists(), Ok(true))
            }
            _ => true,
        },
        Err(_) => false,
    }
}

/// The volume a path lives on (`C:\`, or the share root of a UNC path), if it
/// has one; a relative path has no volume to probe.
fn volume_root(path: &Path) -> Option<PathBuf> {
    use std::path::Component;
    let mut parts = path.components();
    match parts.next()? {
        Component::Prefix(prefix) => match parts.next() {
            Some(Component::RootDir) => {
                let mut root = PathBuf::from(prefix.as_os_str());
                root.push(Component::RootDir.as_os_str());
                Some(root)
            }
            _ => Some(PathBuf::from(prefix.as_os_str())),
        },
        Component::RootDir => Some(PathBuf::from(Component::RootDir.as_os_str())),
        _ => None,
    }
}

/// The executable token of an unquoted Run value that carries arguments; `None`
/// when the value is the bare path itself.
fn command_line_path(path: &str) -> Option<&str> {
    path.split_whitespace()
        .next()
        .filter(|first| *first != path)
}

/// The Run value the app writes is the quoted exe path. Tolerate an unquoted
/// value (taken verbatim — an unquoted command line cannot be split safely)
/// and a quoted path with trailing arguments; empty input names no path.
fn run_value_path(value: &str) -> Option<&str> {
    let trimmed = value.trim();
    if trimmed.is_empty() {
        return None;
    }
    if let Some(rest) = trimmed.strip_prefix('"') {
        let end = rest.find('"')?;
        let path = &rest[..end];
        return if path.is_empty() { None } else { Some(path) };
    }
    Some(trimmed)
}

fn read_run_value() -> Option<String> {
    use winreg::enums::{HKEY_CURRENT_USER, KEY_READ};
    use winreg::RegKey;
    RegKey::predef(HKEY_CURRENT_USER)
        .open_subkey_with_flags(RUN_KEY, KEY_READ)
        .ok()?
        .get_value(RUN_VALUE)
        .ok()
}

/// Read the Run value while keeping the difference between "not there" and
/// "could not be read": local-data cleanup reports a failure honestly and, in
/// portable mode, must not delete an entry it cannot judge. A missing Run key
/// or value is `Ok(None)`.
pub(crate) fn read_run_value_result() -> std::io::Result<Option<String>> {
    use winreg::enums::{HKEY_CURRENT_USER, KEY_QUERY_VALUE};
    use winreg::RegKey;
    let key =
        match RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(RUN_KEY, KEY_QUERY_VALUE) {
            Ok(key) => key,
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => return Ok(None),
            Err(error) => return Err(error),
        };
    match key.get_value::<String, _>(RUN_VALUE) {
        Ok(value) => Ok(Some(value)),
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => Ok(None),
        Err(error) => Err(error),
    }
}

/// Remove the Run value. `Ok(true)` means it existed and is gone; `Ok(false)`
/// means there was nothing to remove; `Err` is a real failure to report.
pub(crate) fn delete_run_value() -> std::io::Result<bool> {
    use winreg::enums::{HKEY_CURRENT_USER, KEY_SET_VALUE};
    use winreg::RegKey;
    let key = match RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(RUN_KEY, KEY_SET_VALUE)
    {
        Ok(key) => key,
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => return Ok(false),
        Err(error) => return Err(error),
    };
    match key.delete_value(RUN_VALUE) {
        Ok(()) => Ok(true),
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => Ok(false),
        Err(error) => Err(error),
    }
}

fn write_run_value(value: &str) -> Result<(), ()> {
    use winreg::enums::{HKEY_CURRENT_USER, KEY_SET_VALUE};
    use winreg::RegKey;
    let owned = value.to_string();
    RegKey::predef(HKEY_CURRENT_USER)
        .open_subkey_with_flags(RUN_KEY, KEY_SET_VALUE)
        .map_err(|_| ())?
        .set_value(RUN_VALUE, &owned)
        .map_err(|_| ())
}

/// HKCU Run key autostart (per-user, no UAC). All errors silently swallowed.
pub fn apply_auto_start(data: &SettingsData) {
    // A diagnostic/test instance must not rewrite the real autostart entry.
    if crate::app_data_dir_override().is_some() {
        return;
    }
    use winreg::enums::HKEY_CURRENT_USER;
    use winreg::RegKey;
    let hkcu = RegKey::predef(HKEY_CURRENT_USER);
    let Ok(key) = hkcu.open_subkey_with_flags(RUN_KEY, winreg::enums::KEY_SET_VALUE) else {
        // Silent here used to mean the sheet kept showing the file's "intent"
        // while nothing reached the Run key (PLAN §7: a failure is surfaced as
        // a state or a log line, never a dialog).
        crate::recovery::log("autostart: cannot open HKCU Run for writing");
        return;
    };
    if data.auto_start {
        match std::env::current_exe() {
            Ok(exe) => {
                let value = format!("\"{}\"", exe.to_string_lossy());
                if key.set_value(RUN_VALUE, &value).is_err() {
                    crate::recovery::log("autostart: the Run value could not be written");
                }
            }
            Err(_) => crate::recovery::log("autostart: current exe path is unavailable"),
        }
    } else {
        match key.delete_value(RUN_VALUE) {
            Ok(()) => {}
            // No value is the target state, not a failure: `save_settings`
            // calls this on every save and the default is `AutoStart: false`,
            // so treating NotFound as an error would log a false line on the
            // most common path and train readers to ignore the log.
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => {}
            Err(_) => crate::recovery::log("autostart: the Run value could not be removed"),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The sheet offers four values; anything else (a hand-edited file, a command
    /// call with `2`) must land on one of them, or the radio backfill and the
    /// poller disagree about what the app is doing. Rounding is upwards, so an
    /// unrecognised value can never make the app poll more often than it says.
    #[test]
    fn the_interval_snaps_to_one_of_the_four_offered_values() {
        for (input, expected) in [
            (-5, 1),
            (0, 1),
            (1, 1),
            (2, 5),
            (3, 5),
            (5, 5),
            (7, 10),
            (8, 10),
            (10, 10),
            (15, 30),
            (20, 30),
            (30, 30),
            (60, 30),
        ] {
            assert_eq!(normalize_interval(input), expected, "input {input}");
        }
    }

    // The persisted shape and the fallback are a contract (PLAN §7): a
    // settings.json written before `ActiveTab` existed must still load, and a
    // saved tab must survive the round trip.
    #[test]
    fn settings_without_active_tab_falls_back_to_kimi() {
        let d: SettingsData =
            serde_json::from_str(r#"{"Theme":"dark","RefreshMinutes":5,"AutoStart":true}"#)
                .expect("legacy settings.json parses");
        assert_eq!(d.active_tab, "kimi");
        assert_eq!(d.theme, "dark");
        assert!(d.auto_start);
    }

    #[test]
    fn settings_keeps_the_saved_active_tab() {
        let d: SettingsData = serde_json::from_str(
            r#"{"Theme":"light","RefreshMinutes":30,"AutoStart":false,"ActiveTab":"deepseek"}"#,
        )
        .expect("settings with ActiveTab parses");
        assert_eq!(d.active_tab, "deepseek");
    }

    #[test]
    fn unknown_tab_names_normalise_to_kimi() {
        assert_eq!(normalize_tab("deepseek"), "deepseek");
        assert_eq!(normalize_tab("kimi"), "kimi");
        assert_eq!(normalize_tab(""), "kimi");
        assert_eq!(normalize_tab("DeepSeek"), "kimi");
    }

    /// The single atomic writer (review major 1 / minor 4): it creates the
    /// target's directory, lands the text, and leaves nothing else behind in
    /// either the success or the failure path — asserted on the whole directory,
    /// not on one guessed temp name.
    #[test]
    fn the_atomic_write_lands_and_cleans_up_after_itself() {
        let dir = std::env::temp_dir().join(format!("quota-tray-write-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        let target = dir.join("payload.json");

        assert!(write_atomic(&target, "{\"a\":1}"));
        assert_eq!(
            fs::read_to_string(&target).expect("the write landed"),
            "{\"a\":1}"
        );
        assert_eq!(names(&dir), vec!["payload.json"], "a temp was left behind");

        // A rename that cannot land must not leave the temp behind either. A
        // directory sitting on the target's name makes it fail: a file cannot
        // replace one.
        let blocked = dir.join("blocked");
        fs::create_dir(&blocked).expect("the blocker directory is creatable");
        assert!(!write_atomic(&blocked, "{}"));
        assert_eq!(
            names(&dir),
            vec!["blocked", "payload.json"],
            "a temp was left behind"
        );

        let _ = fs::remove_dir_all(&dir);
    }

    /// Sorted file names in `dir`, so an assertion can say "and nothing else".
    fn names(dir: &Path) -> Vec<String> {
        let mut list: Vec<String> = fs::read_dir(dir)
            .expect("the directory exists")
            .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
            .collect();
        list.sort();
        list
    }

    /// The repair check reads whatever a previous install left in the Run key,
    /// so the reader must accept the shape `apply_auto_start` writes, an
    /// unquoted path (an old or hand-edited value), and a quoted path with
    /// trailing arguments. Empty or unterminated input names no file at all.
    #[test]
    fn run_value_path_reads_the_path_from_the_stored_shapes() {
        assert_eq!(
            run_value_path(r#""C:\Tools\QuotaTray.exe""#),
            Some(r"C:\Tools\QuotaTray.exe")
        );
        assert_eq!(
            run_value_path(r#""C:\Tools\QuotaTray.exe" --minimized"#),
            Some(r"C:\Tools\QuotaTray.exe")
        );
        assert_eq!(
            run_value_path(r"C:\Tools\QuotaTray.exe"),
            Some(r"C:\Tools\QuotaTray.exe")
        );
        assert_eq!(
            run_value_path(r"C:\Program Files\Quota Tray\QuotaTray.exe"),
            Some(r"C:\Program Files\Quota Tray\QuotaTray.exe")
        );
        assert_eq!(run_value_path(""), None);
        assert_eq!(run_value_path("   "), None);
        assert_eq!(run_value_path(r#""""#), None);
        assert_eq!(run_value_path("\""), None);
    }

    /// The repair verdict: only a missing entry or one naming a demonstrably
    /// absent file is stale. A value that cannot be judged (an unexpanded
    /// REG_EXPAND_SZ-style `%VAR%` path) is left alone, because rewriting it
    /// would be a guess, and a guess can steal autostart from a healthy copy.
    #[test]
    fn a_stale_entry_is_one_that_names_a_demonstrably_gone_file() {
        assert!(entry_is_stale(None));
        assert!(entry_is_stale(Some("")));
        assert!(entry_is_stale(Some(
            r#""C:\quota-tray-not-here-9f3a\QuotaTray.exe""#
        )));
        let self_exe = std::env::current_exe().expect("the test binary has a path");
        let quoted = format!("\"{}\"", self_exe.display());
        assert!(!entry_is_stale(Some(&quoted)));
        assert!(!entry_is_stale(Some(
            r#""%LOCALAPPDATA%\QuotaTray\QuotaTray.exe""#
        )));
        // A quoted path with trailing arguments is judged on the path alone.
        assert!(!entry_is_stale(Some(&format!(
            "\"{}\" --minimized",
            self_exe.display()
        ))));
    }

    /// An unquoted value may be a whole command line; the executable token is
    /// the first one, and a bare path is its own token. Pinned as a pure split
    /// so the check never depends on where the machine's temp/profile lives.
    #[test]
    fn a_command_line_is_judged_by_its_first_token() {
        assert_eq!(
            command_line_path(r"C:\Tools\QuotaTray.exe --minimized"),
            Some(r"C:\Tools\QuotaTray.exe")
        );
        assert_eq!(command_line_path(r"C:\Tools\QuotaTray.exe"), None);
    }

    /// An unplugged removable drive answers `Ok(false)` for every path under
    /// it (`ERROR_PATH_NOT_FOUND`), exactly like a deleted file on a present
    /// volume. The volume probe is what keeps the repair from stealing
    /// autostart in that case, so its roots are pinned here.
    #[test]
    fn a_paths_volume_root_is_derived_from_its_prefix() {
        assert_eq!(
            volume_root(Path::new(r"C:\Tools\QuotaTray.exe")),
            Some(PathBuf::from(r"C:\"))
        );
        assert_eq!(
            volume_root(Path::new(r"\\server\share\tools\QuotaTray.exe")),
            Some(PathBuf::from(r"\\server\share\"))
        );
        assert_eq!(
            volume_root(Path::new(r"relative\tools\QuotaTray.exe")),
            None
        );
    }
}
