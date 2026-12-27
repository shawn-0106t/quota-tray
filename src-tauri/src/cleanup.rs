// Local data cleanup: the one-click helper (PLAN §5.5 / §7).
//
// "Clear local data…" in Settings → App spawns this same exe with
// `--cleanup-helper --wait-pid <main pid> --theme light|dark`. The main process
// closes its windows and exits; the helper waits until the process is gone
// (and the `QuotaTray.SingleInstance` mutex is free), then takes that same
// mutex for as long as it runs. Holding it is what makes the helper the only
// writer: a second main instance started meanwhile sees the mutex and exits
// silently, and the next deletion step can never race a running app.
//
// The helper is a Tauri window, so its WebView2 profile must NOT be the app's
// profile: it gets its own throwaway data directory under %TEMP% (see
// `run_helper`). Otherwise WebView2 would recreate
// `%LOCALAPPDATA%\com.shawnqi.quotatray` after the helper had just deleted it.
//
// What is removed is fixed by mode (HANDOFF 2026-12-27):
//   - normal: %APPDATA%\QuotaTray (shared\ included), the WebView2 profile
//     `%LOCALAPPDATA%\com.shawnqi.quotatray`, and the HKCU Run value
//     `QuotaTray`;
//   - portable: only the fixed whitelist of app files beside the exe plus
//     their `*.tmp-<pid>` atomic-write leftovers (never a whole directory),
//     the same WebView2 profile (shared across this Windows account), and the
//     Run value only when it demonstrably points at this exe.
// `QuotaTray.exe`, `portable.dat`, other files next to the exe, the normal
// `%APPDATA%\QuotaTray` directory in portable mode and `~/.kimi-code` are
// never touched. Every target reports what actually happened: `removed`,
// `absent`, `skipped` (with a reason) or `failed` (with a reason), and a
// failure in one step never stops the remaining steps. The helper never calls
// `recovery::log` (it would recreate webview.log in the directory it is
// cleaning); its own panic log lives in the temp profile directory.

use crate::settings;
use serde::Serialize;
use std::fs;
use std::io;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Mutex;
use std::time::{Duration, Instant};
use tauri::{AppHandle, Manager, WebviewUrl, WebviewWindowBuilder};

/// Command-line flag that turns this exe into the cleanup helper.
pub const HELPER_FLAG: &str = "--cleanup-helper";
/// Window label of the helper window (also the capability's window pattern).
pub const HELPER_LABEL: &str = "cleanup";
/// The identifier doubles as the WebView2 user-data directory name.
const WEBVIEW_DIR_NAME: &str = "com.shawnqi.quotatray";
/// Bound on waiting for the main instance to exit + release the mutex.
const WAIT_TIMEOUT: Duration = Duration::from_secs(15);
/// Poll interval while waiting for the main instance.
const WAIT_POLL: Duration = Duration::from_millis(80);
/// How long the main process waits for the helper's page to report readiness
/// (it calls `cleanup_run`, which writes the ready flag) before refusing with
/// `helper-start-failed`. The settings page's own fallback is longer than this
/// plus the exit grace.
const HELPER_READY_TIMEOUT: Duration = Duration::from_secs(8);
const HELPER_READY_POLL: Duration = Duration::from_millis(40);
/// The profile can stay locked for a moment after WebView2 child processes
/// wind down; retry inside one helper run before reporting a failure.
const PROFILE_REMOVE_ATTEMPTS: u32 = 20;
/// The app-data folder is mostly free once the main process is gone; a couple
/// of quick retries cover a lingering handle on webview.log / cache files.
const APP_DATA_REMOVE_ATTEMPTS: u32 = 3;
const REMOVE_RETRY_DELAY: Duration = Duration::from_millis(150);
/// Helper window width: the same 404px card + 28px shadow room as settings.
const HELPER_WIDTH: f64 = 404.0;
/// Temp directory prefix of the helper's own WebView2 profile. Never the app's
/// real profile: the helper deletes that one.
const HELPER_TEMP_PREFIX: &str = "quota-tray-cleanup-";
/// Temp flag the helper page writes once (`cleanup_run`) so the main process
/// knows the helper window exists before it hides its windows and exits.
const HELPER_READY_PREFIX: &str = "quota-tray-cleanup-ready-";
const HELPER_READY_SUFFIX: &str = ".flag";
/// How long the helper keeps trying to remove its temp profile after its
/// window closed; WebView2 child processes can hold files for a few seconds.
const HELPER_TEMP_REMOVE_ATTEMPTS: u32 = 40;
const HELPER_TEMP_REMOVE_DELAY: Duration = Duration::from_millis(150);
/// A leftover temp root older than this is safe to sweep at the next helper
/// start (the current helper's own root is brand new and never swept).
const STALE_HELPER_TEMP_AGE: Duration = Duration::from_secs(10 * 60);

/// Files portable mode may delete from the exe directory. Lowercase on purpose:
/// Windows names are compared case-insensitively (`contains` uses ASCII lower).
pub const PORTABLE_WHITELIST: [&str; 7] = [
    "settings.json",
    "deepseek-credentials.json",
    "deepseek-endpoints.json",
    "deepseek-models.json",
    "kimi-usage.json",
    "deepseek-cache.json",
    "webview.log",
];

const STEP_WAIT: &str = "wait";
const STEP_APP_FILES: &str = "app-files";
const STEP_PROFILE: &str = "profile";
const STEP_STARTUP: &str = "startup";

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum CleanupMode {
    Normal,
    Portable,
}

impl CleanupMode {
    pub fn as_str(self) -> &'static str {
        match self {
            CleanupMode::Normal => "normal",
            CleanupMode::Portable => "portable",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RegistryPolicy {
    /// Normal mode: remove HKCU Run `QuotaTray` whenever present.
    NormalDelete,
    /// Portable mode: remove it only when it points at this exe.
    PortableConditional,
    /// Diagnostic / `--test-cleanup`: never touch the real registry.
    Disabled,
}

/// Everything a cleanup plan needs, resolved once. Kept path-parameterised so
/// the pure execution steps can be tested against temp directories without a
/// Tauri app or the real user profile.
#[derive(Clone, Debug)]
pub struct CleanupContext {
    pub mode: CleanupMode,
    pub exe_path: PathBuf,
    pub exe_dir: PathBuf,
    pub config_dir: PathBuf,
    pub profile_dir: PathBuf,
    pub registry: RegistryPolicy,
}

/// One line in the helper's result list. `kind` selects the label in
/// `src/cleanup-view.ts`; `name` is data (a whitelisted file name). `outcome`
/// and `reason` are stable codes — the UI owns the wording, as with every
/// other wire code in this app.
#[derive(Clone, Debug, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct CleanupItemResult {
    pub kind: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub name: Option<String>,
    pub outcome: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub reason: Option<String>,
}

impl CleanupItemResult {
    fn new(kind: &str, name: Option<String>, outcome: &str, reason: Option<&str>) -> Self {
        CleanupItemResult {
            kind: kind.to_string(),
            name,
            outcome: outcome.to_string(),
            reason: reason.map(str::to_string),
        }
    }

    pub fn is_failure(&self) -> bool {
        self.outcome == "failed"
    }
}

#[derive(Clone, Debug, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct CleanupStepState {
    pub id: String,
    pub state: String,
}

#[derive(Clone, Debug, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct CleanupSnapshot {
    pub mode: String,
    /// idle | running | done
    pub state: String,
    pub ok: bool,
    pub steps: Vec<CleanupStepState>,
    pub items: Vec<CleanupItemResult>,
}

impl CleanupSnapshot {
    fn initial(mode: CleanupMode) -> Self {
        let steps = [STEP_WAIT, STEP_APP_FILES, STEP_PROFILE, STEP_STARTUP]
            .into_iter()
            .map(|id| CleanupStepState {
                id: id.to_string(),
                state: "pending".to_string(),
            })
            .collect();
        CleanupSnapshot {
            mode: mode.as_str().to_string(),
            state: "idle".to_string(),
            ok: false,
            steps,
            items: Vec::new(),
        }
    }
}

// ---- Pure helpers: paths, names, Run-value judgement ----

/// Portable cleanup deletes a file in the exe directory only if its name is one
/// of the seven app files, or an atomic-write leftover of one:
/// `<whitelisted name>.tmp-<pid>` where `<pid>` is all ASCII digits. Anything
/// else (including an unrelated `notes.tmp-1`) is not ours.
pub fn is_portable_cleanup_name(name: &str) -> bool {
    let lower = name.to_ascii_lowercase();
    if PORTABLE_WHITELIST.contains(&lower.as_str()) {
        return true;
    }
    PORTABLE_WHITELIST.iter().any(|base| {
        lower
            .strip_prefix(base)
            .and_then(|rest| rest.strip_prefix(".tmp-"))
            .is_some_and(|pid| !pid.is_empty() && pid.bytes().all(|b| b.is_ascii_digit()))
    })
}

/// A directory target is refused when it is relative, has no real path
/// component, carries `.`/`..` components, or contains the running exe (an
/// ancestor of the exe or the exe directory itself). Comparison is
/// case-insensitive and, when the directories exist, also done on canonical
/// paths so a differently-cased or dot-spelled spelling of the exe folder is
/// still refused. This keeps the fallback `config_dir()` -> exe directory
/// (APPDATA unset) or a mis-set diagnostic root from turning "delete local
/// data" into "delete the program".
fn is_safe_directory_target(path: &Path, exe: &Path) -> bool {
    use std::path::Component;
    if !path.is_absolute() {
        return false;
    }
    if path
        .components()
        .any(|component| matches!(component, Component::CurDir | Component::ParentDir))
    {
        return false;
    }
    if path
        .components()
        .filter(|component| matches!(component, Component::Normal(_)))
        .count()
        == 0
    {
        return false;
    }
    if exe.as_os_str().is_empty() {
        return true;
    }
    // Lexical, case-insensitive containment first ...
    if path_starts_with_ignore_case(exe, path) {
        return false;
    }
    // ... then the on-disk canonical paths, which catch differently-cased or
    // dot-spelled spellings of the same directory, junctions and 8.3 names.
    match (fs::canonicalize(path), fs::canonicalize(exe)) {
        (Ok(target), Ok(running)) => !path_starts_with_ignore_case(&running, &target),
        _ => true,
    }
}

/// Why a deletion failed, in stable wire codes the UI turns into words.
fn classify_io_error(error: &io::Error) -> &'static str {
    match error.raw_os_error() {
        // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
        Some(32) | Some(33) => "in-use",
        // ERROR_ACCESS_DENIED
        Some(5) => "access-denied",
        _ => "io-error",
    }
}

fn is_not_found(error: &io::Error) -> bool {
    error.kind() == io::ErrorKind::NotFound
}

/// The Run value shapes `apply_auto_start` writes: a quoted exe path (possibly
/// with trailing arguments) or a bare/unquoted path. `None` means the value
/// cannot be parsed into a path at all (empty, unterminated quote, or a `%VAR%`
/// entry whose expansion is unknown here). Otherwise returns every plausible
/// exe token: unquoted values are tried verbatim (a path with spaces) and as
/// their first whitespace token (a path with arguments).
fn run_value_candidates(value: &str) -> Option<Vec<&str>> {
    let trimmed = value.trim();
    if trimmed.is_empty() {
        return None;
    }
    let candidates = if let Some(rest) = trimmed.strip_prefix('"') {
        let end = rest.find('"')?;
        if end == 0 {
            return None;
        }
        vec![&rest[..end]]
    } else {
        let mut list = vec![trimmed];
        if let Some(first) = trimmed.split_whitespace().next() {
            if first != trimmed {
                list.push(first);
            }
        }
        list
    };
    if candidates.iter().any(|candidate| candidate.contains('%')) {
        return None;
    }
    Some(candidates)
}

fn normalise_path_text(path: &Path) -> String {
    let text = path.to_string_lossy();
    let text = text.strip_prefix(r"\\?\").unwrap_or(&text);
    text.trim_end_matches(['\\', '/'])
        .replace('/', "\\")
        .to_ascii_lowercase()
}

fn path_eq_ignore_case(a: &Path, b: &Path) -> bool {
    normalise_path_text(a) == normalise_path_text(b)
}

/// Case-insensitive component-prefix test after normalising separators and the
/// verbatim `\\?\` prefix. `child == parent` counts as contained.
fn path_starts_with_ignore_case(child: &Path, parent: &Path) -> bool {
    let child = normalise_path_text(child);
    let parent = normalise_path_text(parent);
    if child == parent {
        return true;
    }
    let prefix = if parent.ends_with('\\') {
        parent
    } else {
        format!("{parent}\\")
    };
    child.starts_with(&prefix)
}

/// Whether one candidate path names the same file as `exe`: compare the
/// normalised strings first, then canonicalised paths when both exist (covers
/// short 8.3 names and junctions). A failed canonicalisation is not proof.
fn same_exe_path(candidate: &str, exe: &Path) -> bool {
    let candidate = Path::new(candidate);
    if path_eq_ignore_case(candidate, exe) {
        return true;
    }
    match (fs::canonicalize(candidate), fs::canonicalize(exe)) {
        (Ok(a), Ok(b)) => path_eq_ignore_case(&a, &b),
        _ => false,
    }
}

/// `Some(true)`: the value names this exe; `Some(false)`: it names something
/// else; `None`: it cannot be parsed, its path contains `%`, or every candidate
/// is relative (fail closed — a relative Run value is resolved by the logon
/// process / system search path, not by the helper's working directory, so it
/// can never be *proven* to name this exe; portable cleanup must never delete
/// another copy's startup entry on a guess).
pub fn run_value_matches_exe(value: &str, exe: &Path) -> Option<bool> {
    let candidates = run_value_candidates(value)?;
    let mut judgeable = false;
    for candidate in candidates {
        let path = Path::new(candidate);
        if !path.is_absolute() {
            continue;
        }
        judgeable = true;
        if same_exe_path(candidate, exe) {
            return Some(true);
        }
    }
    if judgeable {
        Some(false)
    } else {
        None
    }
}

#[derive(Debug, PartialEq, Eq)]
pub enum StartupDisposition {
    Absent,
    Delete,
    SkipOtherCopy,
    SkipUnparseable,
}

/// The conditional startup-entry rule, kept pure so both modes can be pinned
/// without touching HKCU. Normal mode deletes any `QuotaTray` value; portable
/// mode deletes it only when it provably points at this exe.
pub fn startup_disposition(
    policy: RegistryPolicy,
    registered: Option<&str>,
    exe: &Path,
) -> StartupDisposition {
    match policy {
        RegistryPolicy::Disabled => StartupDisposition::SkipUnparseable,
        RegistryPolicy::NormalDelete => match registered {
            None => StartupDisposition::Absent,
            Some(_) => StartupDisposition::Delete,
        },
        RegistryPolicy::PortableConditional => match registered {
            None => StartupDisposition::Absent,
            Some(value) => match run_value_matches_exe(value, exe) {
                Some(true) => StartupDisposition::Delete,
                Some(false) => StartupDisposition::SkipOtherCopy,
                None => StartupDisposition::SkipUnparseable,
            },
        },
    }
}

fn profile_covered_by_app_data(context: &CleanupContext) -> bool {
    context.mode == CleanupMode::Normal && context.config_dir == context.profile_dir
}

// ---- Execution steps (path-injected, no Tauri needed) ----

fn remove_directory_target(
    kind: &str,
    path: &Path,
    exe: &Path,
    attempts: u32,
) -> CleanupItemResult {
    remove_directory_target_with(kind, path, exe, attempts, &mut |target, meta| {
        if meta.is_dir() && !meta.is_symlink() {
            fs::remove_dir_all(target)
        } else {
            fs::remove_file(target)
        }
    })
}

fn remove_directory_target_with(
    kind: &str,
    path: &Path,
    exe: &Path,
    attempts: u32,
    remove_once: &mut dyn FnMut(&Path, &fs::Metadata) -> io::Result<()>,
) -> CleanupItemResult {
    if !is_safe_directory_target(path, exe) {
        return CleanupItemResult::new(kind, None, "failed", Some("unsafe-path"));
    }
    match fs::symlink_metadata(path) {
        Ok(meta) => {
            if !meta.is_dir() || meta.is_symlink() {
                // Not a directory (or a link): treat it as a single file target.
                return match remove_once(path, &meta) {
                    Ok(()) => CleanupItemResult::new(kind, None, "removed", None),
                    Err(error) if is_not_found(&error) => {
                        CleanupItemResult::new(kind, None, "removed", None)
                    }
                    Err(error) => CleanupItemResult::new(
                        kind,
                        None,
                        "failed",
                        Some(classify_io_error(&error)),
                    ),
                };
            }
        }
        Err(error) if is_not_found(&error) => {
            return CleanupItemResult::new(kind, None, "absent", None);
        }
        Err(error) => {
            return CleanupItemResult::new(kind, None, "failed", Some(classify_io_error(&error)));
        }
    }

    let mut last_error: Option<io::Error> = None;
    for attempt in 0..attempts.max(1) {
        if attempt > 0 {
            std::thread::sleep(REMOVE_RETRY_DELAY);
        }
        match fs::symlink_metadata(path) {
            Err(error) if is_not_found(&error) => {
                // Gone: either a previous attempt removed the last piece or a
                // concurrent process did. Either way nothing is left behind.
                return CleanupItemResult::new(kind, None, "removed", None);
            }
            Err(error) => {
                last_error = Some(error);
                continue;
            }
            Ok(meta) => match remove_once(path, &meta) {
                Ok(()) => return CleanupItemResult::new(kind, None, "removed", None),
                Err(error) if is_not_found(&error) => {
                    return CleanupItemResult::new(kind, None, "removed", None);
                }
                Err(error) => last_error = Some(error),
            },
        }
    }
    // One last look: a recursive delete can report an error after removing the
    // tree it was walking. Only a genuinely surviving path is a failure.
    match fs::symlink_metadata(path) {
        Err(error) if is_not_found(&error) => CleanupItemResult::new(kind, None, "removed", None),
        _ => {
            let reason = last_error
                .as_ref()
                .map(classify_io_error)
                .unwrap_or("io-error");
            CleanupItemResult::new(kind, None, "failed", Some(reason))
        }
    }
}

fn remove_portable_files(context: &CleanupContext) -> Vec<CleanupItemResult> {
    remove_portable_files_with(context, &mut |path| fs::remove_file(path))
}

fn remove_portable_files_with(
    context: &CleanupContext,
    remove: &mut dyn FnMut(&Path) -> io::Result<()>,
) -> Vec<CleanupItemResult> {
    let entries = match fs::read_dir(&context.exe_dir) {
        Ok(entries) => entries,
        Err(error) if is_not_found(&error) => {
            return vec![CleanupItemResult::new("app-files", None, "absent", None)];
        }
        Err(error) => {
            return vec![CleanupItemResult::new(
                "app-files",
                None,
                "failed",
                Some(classify_io_error(&error)),
            )];
        }
    };
    let mut names: Vec<String> = Vec::new();
    for entry in entries.flatten() {
        let name = entry.file_name().to_string_lossy().into_owned();
        if !is_portable_cleanup_name(&name) {
            continue;
        }
        // A directory that happens to share a whitelisted name is not one of
        // our files: never recurse into it, just leave it alone.
        match entry.file_type() {
            Ok(kind) if kind.is_dir() => continue,
            Ok(_) => names.push(name),
            Err(_) => names.push(name),
        }
    }
    if names.is_empty() {
        return vec![CleanupItemResult::new("app-files", None, "absent", None)];
    }
    names.sort();
    let mut items = Vec::with_capacity(names.len());
    for name in names {
        let path = context.exe_dir.join(&name);
        let item = match remove(&path) {
            Ok(()) => CleanupItemResult::new("app-file", Some(name.clone()), "removed", None),
            Err(error) if is_not_found(&error) => {
                CleanupItemResult::new("app-file", Some(name.clone()), "absent", None)
            }
            Err(error) => CleanupItemResult::new(
                "app-file",
                Some(name.clone()),
                "failed",
                Some(classify_io_error(&error)),
            ),
        };
        items.push(item);
    }
    items
}

fn run_app_files_step(context: &CleanupContext) -> Vec<CleanupItemResult> {
    match context.mode {
        CleanupMode::Portable => remove_portable_files(context),
        CleanupMode::Normal => vec![remove_directory_target(
            "app-files",
            &context.config_dir,
            &context.exe_path,
            APP_DATA_REMOVE_ATTEMPTS,
        )],
    }
}

fn run_profile_step(context: &CleanupContext) -> CleanupItemResult {
    remove_directory_target(
        "webview-profile",
        &context.profile_dir,
        &context.exe_path,
        PROFILE_REMOVE_ATTEMPTS,
    )
}

fn run_startup_step(context: &CleanupContext) -> CleanupItemResult {
    if context.registry == RegistryPolicy::Disabled {
        return CleanupItemResult::new("startup-entry", None, "skipped", Some("isolation"));
    }
    let registered = match settings::read_run_value_result() {
        Ok(value) => value,
        Err(error) => {
            return CleanupItemResult::new(
                "startup-entry",
                None,
                "failed",
                Some(classify_io_error(&error)),
            );
        }
    };
    match startup_disposition(context.registry, registered.as_deref(), &context.exe_path) {
        StartupDisposition::Absent => CleanupItemResult::new("startup-entry", None, "absent", None),
        StartupDisposition::Delete => match settings::delete_run_value() {
            Ok(true) => CleanupItemResult::new("startup-entry", None, "removed", None),
            Ok(false) => CleanupItemResult::new("startup-entry", None, "absent", None),
            Err(error) => CleanupItemResult::new(
                "startup-entry",
                None,
                "failed",
                Some(classify_io_error(&error)),
            ),
        },
        StartupDisposition::SkipOtherCopy => {
            CleanupItemResult::new("startup-entry", None, "skipped", Some("other-copy"))
        }
        StartupDisposition::SkipUnparseable => {
            CleanupItemResult::new("startup-entry", None, "skipped", Some("unparseable"))
        }
    }
}

/// The three deletion steps without the wait step, used by `--test-cleanup`
/// and the unit tests. A profile directory identical to the app-data directory
/// (diagnostic override root) is reported once by the app-files step.
fn run_deletion_steps(context: &CleanupContext) -> Vec<CleanupItemResult> {
    let mut items = run_app_files_step(context);
    if !profile_covered_by_app_data(context) {
        items.push(run_profile_step(context));
    }
    items.push(run_startup_step(context));
    items
}

// ---- Environment resolution ----

/// `portable.dat` beside the exe (the settings module uses the same marker).
fn mode_for_exe_dir(exe_dir: &Path, isolated: bool) -> CleanupMode {
    if !isolated && settings::portable_marker(exe_dir) {
        CleanupMode::Portable
    } else {
        CleanupMode::Normal
    }
}

/// The mode the settings window should describe right now (for the
/// confirmation dialog's copy). Uses the same rule the helper will apply.
pub fn current_mode() -> CleanupMode {
    let exe_dir = std::env::current_exe()
        .ok()
        .and_then(|path| path.parent().map(Path::to_path_buf))
        .unwrap_or_default();
    mode_for_exe_dir(&exe_dir, crate::app_data_dir_override().is_some())
}

fn fallback_local_data_dir(exe_dir: &Path) -> PathBuf {
    if let Ok(local) = std::env::var("LOCALAPPDATA") {
        if !local.is_empty() {
            return PathBuf::from(local).join(WEBVIEW_DIR_NAME);
        }
    }
    if let Ok(profile) = std::env::var("USERPROFILE") {
        if !profile.is_empty() {
            return PathBuf::from(profile)
                .join("AppData")
                .join("Local")
                .join(WEBVIEW_DIR_NAME);
        }
    }
    exe_dir.join(WEBVIEW_DIR_NAME)
}

/// Headless `--test-cleanup`: resolve the same paths without a Tauri app. Under
/// `QUOTA_TRAY_APP_DATA_DIR` both app-owned directories collapse to the override
/// root; otherwise the WebView2 profile comes from the LOCALAPPDATA / profile
/// environment (the real helper asks Tauri for the known folder).
fn test_context() -> CleanupContext {
    let exe_path = std::env::current_exe().unwrap_or_default();
    let exe_dir = exe_path.parent().map(Path::to_path_buf).unwrap_or_default();
    let override_dir = crate::app_data_dir_override();
    let mode = mode_for_exe_dir(&exe_dir, override_dir.is_some());
    let profile_dir = match &override_dir {
        Some(root) => root.clone(),
        None => fallback_local_data_dir(&exe_dir),
    };
    CleanupContext {
        mode,
        config_dir: settings::config_dir(),
        exe_path,
        exe_dir,
        profile_dir,
        registry: RegistryPolicy::Disabled,
    }
}

/// Env var that authorises `--test-cleanup` to delete anything. It must name an
/// existing absolute directory, and every deletion target the self-check
/// computes must canonicalise inside it. Without it the self-check refuses and
/// removes nothing: the flag is dispatched before the single-instance mutex, so
/// a plain `quota-tray.exe --test-cleanup` must never touch the real
/// `%APPDATA%\QuotaTray`, WebView2 profile or a real portable folder.
const TEST_ROOT_ENV: &str = "QUOTA_TRAY_CLEANUP_TEST_ROOT";

/// Canonicalise `path`, tolerating a missing tail: the nearest existing
/// ancestor is canonicalised and the remaining normal components are appended.
/// A path with `.`/`..`/root-only tails that cannot be resolved returns `None`
/// (fail closed for the fixture guard).
fn canonicalize_lenient(path: &Path) -> Option<PathBuf> {
    if let Ok(resolved) = fs::canonicalize(path) {
        return Some(resolved);
    }
    let mut suffix: Vec<std::ffi::OsString> = Vec::new();
    let mut current = path.to_path_buf();
    loop {
        if let Ok(base) = fs::canonicalize(&current) {
            let mut resolved = base;
            for part in suffix.iter().rev() {
                resolved.push(part);
            }
            return Some(resolved);
        }
        let name = current.file_name()?.to_os_string();
        if !current.pop() {
            return None;
        }
        suffix.push(name);
    }
}

/// Whether `target` canonicalises inside `root` (or equals it). Used only by
/// the `--test-cleanup` fixture guard.
fn path_is_within(root: &Path, target: &Path) -> bool {
    if !root.is_absolute() || !target.is_absolute() {
        return false;
    }
    let (Some(root), Some(target)) = (canonicalize_lenient(root), canonicalize_lenient(target))
    else {
        return false;
    };
    path_starts_with_ignore_case(&target, &root)
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct TestCleanupReport {
    ok: bool,
    mode: &'static str,
    items: Vec<CleanupItemResult>,
    #[serde(skip_serializing_if = "Option::is_none")]
    error: Option<&'static str>,
}

/// Whether `--test-cleanup` may delete the paths `test_context()` computed.
/// Normal mode: the app-data target and the profile target must both live
/// inside the declared fixture root (under the override they are the same
/// directory). Portable mode: the exe directory (whose whitelisted files are
/// removed) and the profile target must live inside it. The fixture root itself
/// has to exist and be a directory.
fn test_fixture_is_isolated(context: &CleanupContext, fixture: Option<&Path>) -> bool {
    let Some(fixture) = fixture else {
        return false;
    };
    if !fixture.is_absolute() || !fixture.is_dir() {
        return false;
    }
    match context.mode {
        CleanupMode::Normal => {
            path_is_within(fixture, &context.config_dir)
                && (profile_covered_by_app_data(context)
                    || path_is_within(fixture, &context.profile_dir))
        }
        CleanupMode::Portable => {
            path_is_within(fixture, &context.exe_dir)
                && path_is_within(fixture, &context.profile_dir)
        }
    }
}

/// `--test-cleanup`: run the deletion steps against an explicitly declared
/// fixture root and print JSON. It never touches the real registry
/// (`RegistryPolicy::Disabled`) and never waits on the single-instance mutex.
/// It refuses — removing nothing — unless `QUOTA_TRAY_CLEANUP_TEST_ROOT` names
/// an existing directory and every deletion target is inside it. The runtime
/// smoke sets that root, `QUOTA_TRAY_APP_DATA_DIR` (normal) or copies the exe
/// beside a `portable.dat` plus a fixture-local `LOCALAPPDATA`/`APPDATA`
/// (portable).
pub fn run_test() {
    let context = test_context();
    let fixture = std::env::var_os(TEST_ROOT_ENV)
        .filter(|value| !value.is_empty())
        .map(PathBuf::from);
    if !test_fixture_is_isolated(&context, fixture.as_deref()) {
        let report = TestCleanupReport {
            ok: false,
            mode: context.mode.as_str(),
            items: Vec::new(),
            error: Some("isolation-required"),
        };
        if let Ok(json) = serde_json::to_string_pretty(&report) {
            println!("{json}");
        }
        std::process::exit(1);
    }
    let items = run_deletion_steps(&context);
    let ok = !items.iter().any(CleanupItemResult::is_failure);
    let report = TestCleanupReport {
        ok,
        mode: context.mode.as_str(),
        items,
        error: None,
    };
    match serde_json::to_string_pretty(&report) {
        Ok(json) => println!("{json}"),
        Err(error) => eprintln!("serialize error: {error}"),
    }
    if !ok {
        std::process::exit(1);
    }
}

// ---- Helper process: single-instance hand-off ----

struct InstanceGuard(windows::Win32::Foundation::HANDLE);

// HANDLE is a raw pointer wrapper; the helper keeps it behind a Mutex and may
// move it between threads while acquiring / releasing it.
unsafe impl Send for InstanceGuard {}
unsafe impl Sync for InstanceGuard {}

impl InstanceGuard {
    fn release(&mut self) {
        if !self.0 .0.is_null() {
            unsafe {
                let _ = windows::Win32::Foundation::CloseHandle(self.0);
            }
            self.0 = windows::Win32::Foundation::HANDLE(std::ptr::null_mut());
        }
    }
}

impl Drop for InstanceGuard {
    fn drop(&mut self) {
        self.release();
    }
}

/// Try to become the single instance's owner. `None` means the mutex already
/// exists (a main instance or another helper owns it). Failure to create the
/// mutex is also `None`: never delete on an uncertain lock.
/// The name is the app's single-instance mutex (T05 — never rename); it must
/// stay byte-for-byte what `main.rs::acquire_single_instance_mutex` uses.
fn acquire_instance_mutex() -> Option<InstanceGuard> {
    use windows::core::w;
    use windows::Win32::Foundation::{
        CloseHandle, GetLastError, SetLastError, ERROR_ALREADY_EXISTS, ERROR_SUCCESS,
    };
    use windows::Win32::System::Threading::CreateMutexW;
    unsafe {
        // GetLastError is only meaningful after clearing it: a stale 183 from
        // an earlier Win32 call would make a brand-new mutex look taken (the
        // helper then waits out its whole timeout without touching anything).
        SetLastError(ERROR_SUCCESS);
        match CreateMutexW(None, true, w!("QuotaTray.SingleInstance")) {
            Ok(handle) => {
                if GetLastError() == ERROR_ALREADY_EXISTS {
                    let _ = CloseHandle(handle);
                    None
                } else {
                    Some(InstanceGuard(handle))
                }
            }
            Err(_) => None,
        }
    }
}

/// Whether `pid` has exited. An unopenable pid counts as gone (ERROR_INVALID_
/// PARAMETER is what Windows answers after the process vanished; a SYNCHRONIZE
/// open of our own user's process does not fail with access denied). This is
/// only for the mutex wait: the temp sweep uses `process_is_gone`, where
/// "could not tell" must mean alive.
fn process_exited(pid: u32) -> bool {
    use windows::Win32::Foundation::{CloseHandle, WAIT_OBJECT_0};
    use windows::Win32::System::Threading::{
        OpenProcess, WaitForSingleObject, PROCESS_SYNCHRONIZE,
    };
    unsafe {
        match OpenProcess(PROCESS_SYNCHRONIZE, false, pid) {
            Ok(handle) => {
                let exited = WaitForSingleObject(handle, 0) == WAIT_OBJECT_0;
                let _ = CloseHandle(handle);
                exited
            }
            Err(_) => true,
        }
    }
}

/// Three-state liveness for the temp sweep: `Some(true)` = definitely exited,
/// `Some(false)` = definitely still running, `None` = could not tell (access
/// denied and other failures). Only `Some(true)` permits a sweep: a
/// lower-integrity helper cannot open an elevated helper's process, and must
/// never take that refusal as proof the owner is gone.
fn process_is_gone(pid: u32) -> Option<bool> {
    use windows::Win32::Foundation::{CloseHandle, WAIT_OBJECT_0, WAIT_TIMEOUT};
    use windows::Win32::System::Threading::{
        OpenProcess, WaitForSingleObject, PROCESS_SYNCHRONIZE,
    };
    unsafe {
        match OpenProcess(PROCESS_SYNCHRONIZE, false, pid) {
            Ok(handle) => {
                let status = WaitForSingleObject(handle, 0);
                let gone = if status == WAIT_OBJECT_0 {
                    Some(true)
                } else if status == WAIT_TIMEOUT {
                    Some(false)
                } else {
                    None
                };
                let _ = CloseHandle(handle);
                gone
            }
            Err(error) => {
                // Win32 ERROR_INVALID_PARAMETER (87) means there is no such
                // process. Access denied and every other error are unknown.
                ((error.code().0 as u32) & 0xFFFF == 87).then_some(true)
            }
        }
    }
}

/// Wait (bounded) until the main process has exited and the single-instance
/// mutex is free, then hold that mutex. `None` = timed out / could not acquire.
fn wait_for_instance(wait_pid: Option<u32>, timeout: Duration) -> Option<InstanceGuard> {
    let deadline = Instant::now() + timeout;
    loop {
        if wait_pid.map_or(true, process_exited) {
            if let Some(guard) = acquire_instance_mutex() {
                return Some(guard);
            }
        }
        if Instant::now() >= deadline {
            return None;
        }
        std::thread::sleep(WAIT_POLL);
    }
}

// ---- Helper runtime ----

struct CleanupRuntime {
    context: CleanupContext,
    wait_pid: Option<u32>,
    /// Temp flag the page writes when `cleanup_run` really arrives; the main
    /// process waits for it before hiding its windows and exiting (PLAN §5.5).
    /// Taken on the first run so a retry cannot recreate a flag the main
    /// process already consumed and removed.
    ready_file: Mutex<Option<PathBuf>>,
    snapshot: Mutex<CleanupSnapshot>,
    running: AtomicBool,
    guard: Mutex<Option<InstanceGuard>>,
    applied_height: Mutex<f64>,
    shown: AtomicBool,
}

impl CleanupRuntime {
    fn new(context: CleanupContext, wait_pid: Option<u32>, ready_file: Option<PathBuf>) -> Self {
        let snapshot = CleanupSnapshot::initial(context.mode);
        CleanupRuntime {
            context,
            wait_pid,
            ready_file: Mutex::new(ready_file),
            snapshot: Mutex::new(snapshot),
            running: AtomicBool::new(false),
            guard: Mutex::new(None),
            applied_height: Mutex::new(0.0),
            shown: AtomicBool::new(false),
        }
    }
}

fn set_step(runtime: &CleanupRuntime, id: &str, state: &str) {
    let mut snapshot = runtime
        .snapshot
        .lock()
        .unwrap_or_else(|error| error.into_inner());
    if let Some(step) = snapshot.steps.iter_mut().find(|step| step.id == id) {
        step.state = state.to_string();
    }
}

fn push_items(runtime: &CleanupRuntime, items: Vec<CleanupItemResult>) {
    let mut snapshot = runtime
        .snapshot
        .lock()
        .unwrap_or_else(|error| error.into_inner());
    snapshot.items.extend(items);
}

/// Execute one full cleanup run against `app`'s runtime. Runs on a blocking
/// thread; the snapshot is the only communication channel back to the page
/// (polled), so no progress event can be lost between page load and listener.
fn run_cleanup(app: &AppHandle) {
    let runtime = app.state::<CleanupRuntime>();
    let context = runtime.context.clone();
    let already_owned = runtime
        .guard
        .lock()
        .unwrap_or_else(|error| error.into_inner())
        .is_some();
    let wait_ok = if already_owned {
        set_step(&runtime, STEP_WAIT, "done");
        true
    } else {
        set_step(&runtime, STEP_WAIT, "active");
        match wait_for_instance(runtime.wait_pid, WAIT_TIMEOUT) {
            Some(guard) => {
                *runtime
                    .guard
                    .lock()
                    .unwrap_or_else(|error| error.into_inner()) = Some(guard);
                set_step(&runtime, STEP_WAIT, "done");
                true
            }
            None => {
                set_step(&runtime, STEP_WAIT, "failed");
                push_items(
                    &runtime,
                    vec![CleanupItemResult::new(
                        "wait",
                        None,
                        "failed",
                        Some("still-running"),
                    )],
                );
                false
            }
        }
    };

    if wait_ok {
        set_step(&runtime, STEP_APP_FILES, "active");
        let app_items = run_app_files_step(&context);
        let app_failed = app_items.iter().any(CleanupItemResult::is_failure);
        push_items(&runtime, app_items);
        set_step(
            &runtime,
            STEP_APP_FILES,
            if app_failed { "failed" } else { "done" },
        );

        if profile_covered_by_app_data(&context) {
            set_step(&runtime, STEP_PROFILE, "done");
        } else {
            set_step(&runtime, STEP_PROFILE, "active");
            let item = run_profile_step(&context);
            let failed = item.is_failure();
            push_items(&runtime, vec![item]);
            set_step(
                &runtime,
                STEP_PROFILE,
                if failed { "failed" } else { "done" },
            );
        }

        set_step(&runtime, STEP_STARTUP, "active");
        let item = run_startup_step(&context);
        let failed = item.is_failure();
        push_items(&runtime, vec![item]);
        set_step(
            &runtime,
            STEP_STARTUP,
            if failed { "failed" } else { "done" },
        );
    }

    {
        let mut snapshot = runtime
            .snapshot
            .lock()
            .unwrap_or_else(|error| error.into_inner());
        snapshot.state = "done".to_string();
        snapshot.ok = !snapshot.items.iter().any(CleanupItemResult::is_failure);
    }
    runtime.running.store(false, Ordering::SeqCst);
}

#[tauri::command]
fn cleanup_state(app: AppHandle) -> CleanupSnapshot {
    app.state::<CleanupRuntime>()
        .snapshot
        .lock()
        .unwrap_or_else(|error| error.into_inner())
        .clone()
}

/// Start (or retry) the cleanup. Single-flight: a call while a run is already
/// active is a no-op. The page polls `cleanup_state` for progress/result.
#[tauri::command]
fn cleanup_run(app: AppHandle) {
    let runtime = app.state::<CleanupRuntime>();
    if runtime.running.swap(true, Ordering::SeqCst) {
        return;
    }
    {
        let mut snapshot = runtime
            .snapshot
            .lock()
            .unwrap_or_else(|error| error.into_inner());
        snapshot.state = "running".to_string();
        snapshot.ok = false;
        snapshot.items.clear();
        for step in &mut snapshot.steps {
            step.state = "pending".to_string();
        }
    }
    if let Some(path) = runtime
        .ready_file
        .lock()
        .unwrap_or_else(|error| error.into_inner())
        .take()
    {
        // The page really loaded and asked to run: tell the waiting main
        // process that the helper window exists so it may hide its windows
        // and exit (otherwise it times out and leaves the app running). The
        // flag is one-shot: a later `Try again` does not recreate it.
        let _ = fs::write(path, b"ready");
    }
    let handle = app.clone();
    tauri::async_runtime::spawn_blocking(move || run_cleanup(&handle));
}

fn size_cleanup_window(app: &AppHandle, height: f64) {
    let Some(window) = app.get_webview_window(HELPER_LABEL) else {
        return;
    };
    let scale = crate::panel::primary_scale(app);
    // The log-free variant: the helper must not call recovery::log, which
    // would recreate config_dir()/webview.log after cleanup. This runs after
    // deletion on every result height report.
    let (left, top, right, bottom) = crate::panel::work_area_phys_silent();
    // PLAN §4: never exceed 90% of the work area height.
    let max_height = ((bottom - top) / scale) * 0.9;
    let h = height.clamp(120.0, max_height.max(120.0));
    let _ = window.set_size(tauri::LogicalSize::new(HELPER_WIDTH, h));
    let _ = window.set_position(tauri::PhysicalPosition::new(
        left + ((right - left) - HELPER_WIDTH * scale) / 2.0,
        top + ((bottom - top) - h * scale) / 2.0,
    ));
}

/// Content-measured height of the helper card (the page measures it the same
/// way the settings sheet reports `settings_height`). The first report also
/// shows the hidden window, so the card appears at its real size.
#[tauri::command]
fn cleanup_height(app: AppHandle, height: f64) {
    if !(80.0..2000.0).contains(&height) {
        return;
    }
    let runtime = app.state::<CleanupRuntime>();
    let mut applied = runtime
        .applied_height
        .lock()
        .unwrap_or_else(|error| error.into_inner());
    let changed = (*applied - height).abs() >= 0.5;
    if changed {
        *applied = height;
        drop(applied);
        size_cleanup_window(&app, height);
    }
    if !runtime.shown.swap(true, Ordering::SeqCst) {
        if let Some(window) = app.get_webview_window(HELPER_LABEL) {
            let _ = window.show();
            let _ = window.set_focus();
        }
    }
}

#[tauri::command]
fn cleanup_close(app: AppHandle) -> Result<(), String> {
    // Alt+F4 is already refused while a run is active; the command path needs
    // the same guard so a lingering result view's Close button (e.g. while a
    // retry is starting) cannot exit the only writer mid-deletion.
    if app.state::<CleanupRuntime>().running.load(Ordering::SeqCst) {
        return Err("busy".to_string());
    }
    app.exit(0);
    Ok(())
}

/// Spawn the normal app again and leave the helper. The instance guard is
/// released first, or the new main instance would see the mutex and exit.
#[tauri::command]
fn cleanup_open_app(app: AppHandle) -> Result<(), String> {
    let runtime = app.state::<CleanupRuntime>();
    if runtime.running.load(Ordering::SeqCst) {
        return Err("busy".to_string());
    }
    {
        let mut slot = runtime
            .guard
            .lock()
            .unwrap_or_else(|error| error.into_inner());
        if let Some(mut guard) = slot.take() {
            guard.release();
        }
    }
    match spawn_detached(
        &runtime.context.exe_path,
        &[],
        runtime.context.exe_path.parent(),
    ) {
        Ok(_) => {
            let handle = app.clone();
            tauri::async_runtime::spawn(async move {
                tokio::time::sleep(Duration::from_millis(80)).await;
                handle.exit(0);
            });
            Ok(())
        }
        Err(_) => {
            // The launch failed: take the guard back so a later attempt still
            // runs as the only writer.
            if let Some(guard) = acquire_instance_mutex() {
                *runtime
                    .guard
                    .lock()
                    .unwrap_or_else(|error| error.into_inner()) = Some(guard);
            }
            Err("launch-failed".to_string())
        }
    }
}

fn spawn_detached(
    exe: &Path,
    args: &[&str],
    cwd: Option<&Path>,
) -> io::Result<std::process::Child> {
    use std::process::{Command, Stdio};
    let mut command = Command::new(exe);
    command
        .args(args)
        .stdin(Stdio::null())
        .stdout(Stdio::null())
        .stderr(Stdio::null());
    if let Some(dir) = cwd {
        command.current_dir(dir);
    }
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        // CREATE_NEW_PROCESS_GROUP: the helper survives the main process's exit
        // and cannot be reached by a Ctrl+Break aimed at the parent's group.
        const CREATE_NEW_PROCESS_GROUP: u32 = 0x0000_0200;
        command.creation_flags(CREATE_NEW_PROCESS_GROUP);
    }
    command.spawn()
}

/// Temp flag the helper writes when its cleanup page has loaded and called
/// `cleanup_run`. Named after the waiting main process.
pub fn helper_ready_path(main_pid: u32) -> PathBuf {
    std::env::temp_dir().join(format!(
        "{HELPER_READY_PREFIX}{main_pid}{HELPER_READY_SUFFIX}"
    ))
}

/// Wait until the helper's ready flag appears, the child exits, or `timeout`
/// elapses. Kept path/predicate-parameterised so the unit tests can drive all
/// three outcomes without a desktop process.
fn wait_for_helper_ready(
    ready: &Path,
    timeout: Duration,
    mut exited: impl FnMut() -> bool,
) -> bool {
    let deadline = Instant::now() + timeout;
    loop {
        if ready.is_file() {
            return true;
        }
        if exited() {
            return false;
        }
        if Instant::now() >= deadline {
            return false;
        }
        std::thread::sleep(HELPER_READY_POLL);
    }
}

/// Spawn the helper for a confirmed cleanup and wait (bounded) until its page
/// has loaded and called `cleanup_run`, signalled by the ready flag the helper
/// writes. A helper that exits early or never becomes ready is killed and
/// reported as an error, so the caller leaves the app running with
/// `helper-start-failed` instead of hiding its windows and exiting into
/// nothing (full review 2026-12-27, IR-01). Returns once the helper is ready;
/// the child continues to run independently of the caller.
pub fn spawn_helper(exe: &Path, main_pid: u32, theme: &str, ready_file: &Path) -> io::Result<()> {
    use std::process::{Command, Stdio};
    let theme = if theme == "dark" { "dark" } else { "light" };
    match fs::remove_file(ready_file) {
        Ok(()) => {}
        Err(error) if error.kind() == io::ErrorKind::NotFound => {}
        // A directory (or an undeletable object) in the flag's place would
        // masquerade as "ready" — refuse to start on any other failure.
        Err(error) => return Err(error),
    }
    let mut command = Command::new(exe);
    command
        .arg(HELPER_FLAG)
        .arg("--wait-pid")
        .arg(main_pid.to_string())
        .arg("--theme")
        .arg(theme)
        .arg("--ready-file")
        .arg(ready_file)
        .stdin(Stdio::null())
        .stdout(Stdio::null())
        .stderr(Stdio::null());
    if let Some(dir) = exe.parent() {
        command.current_dir(dir);
    }
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        // CREATE_NEW_PROCESS_GROUP: the helper survives the main process's exit
        // and cannot be reached by a Ctrl+Break aimed at the parent's group.
        const CREATE_NEW_PROCESS_GROUP: u32 = 0x0000_0200;
        command.creation_flags(CREATE_NEW_PROCESS_GROUP);
    }
    let mut child = command.spawn()?;
    let ready = wait_for_helper_ready(ready_file, HELPER_READY_TIMEOUT, || {
        match child.try_wait() {
            Ok(Some(_)) => true,
            Ok(None) => false,
            Err(_) => true,
        }
    });
    if ready {
        let _ = fs::remove_file(ready_file);
        return Ok(());
    }
    // Never became ready: kill it so it cannot later find the mutex free and
    // delete data without a visible result window.
    let _ = child.kill();
    let _ = child.wait();
    let _ = fs::remove_file(ready_file);
    Err(io::Error::new(
        io::ErrorKind::TimedOut,
        "cleanup helper did not become ready",
    ))
}

fn helper_temp_dir(pid: u32) -> PathBuf {
    std::env::temp_dir().join(format!("{HELPER_TEMP_PREFIX}{pid}"))
}

/// The pid encoded in a helper profile directory name. Only
/// `quota-tray-cleanup-<digits>` is ours; anything else is left alone.
fn helper_dir_pid(name: &str) -> Option<u32> {
    let suffix = name.strip_prefix(HELPER_TEMP_PREFIX)?;
    if suffix.is_empty() || !suffix.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }
    suffix.parse::<u32>().ok()
}

/// The pid encoded in a ready-flag file name. Only
/// `quota-tray-cleanup-ready-<digits>.flag` is ours.
fn helper_ready_flag_pid(name: &str) -> Option<u32> {
    let middle = name
        .strip_prefix(HELPER_READY_PREFIX)?
        .strip_suffix(HELPER_READY_SUFFIX)?;
    if middle.is_empty() || !middle.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }
    middle.parse::<u32>().ok()
}

/// The shared rule for both temp leftovers: the owner must be gone (as judged
/// by the caller; unknown counts as alive) and the entry older than ten minutes.
fn owned_temp_is_stale(
    pid: u32,
    modified: std::time::SystemTime,
    now: std::time::SystemTime,
    alive: impl Fn(u32) -> bool,
) -> bool {
    if alive(pid) {
        return false;
    }
    now.duration_since(modified)
        .map(|age| age > STALE_HELPER_TEMP_AGE)
        .unwrap_or(false)
}

/// Map `process_is_gone`'s tri-state to the sweep's "treat as alive" flag:
/// only `Some(true)` (provably exited) is not alive; a live or unknown owner
/// must be kept. This is the one place with that polarity — getting it
/// backwards sweeps live helpers and keeps dead ones (final re-review, FV-01).
fn sweep_owner_alive(gone: Option<bool>) -> bool {
    gone != Some(true)
}

/// A leftover helper profile may be swept only when its owning helper process
/// is gone and the directory has not been touched for ten minutes. The pid
/// check matters: a live helper keeps its temporary profile (and its result
/// window) open for as long as the user leaves it, so age alone is not proof
/// that the owner is dead.
fn helper_dir_is_stale(
    name: &str,
    modified: std::time::SystemTime,
    now: std::time::SystemTime,
    alive: impl Fn(u32) -> bool,
) -> bool {
    let Some(pid) = helper_dir_pid(name) else {
        return false;
    };
    owned_temp_is_stale(pid, modified, now, alive)
}

/// A ready flag left behind by a crashed main process is swept by the same
/// rule as the profile directories.
fn helper_ready_flag_is_stale(
    name: &str,
    modified: std::time::SystemTime,
    now: std::time::SystemTime,
    alive: impl Fn(u32) -> bool,
) -> bool {
    let Some(pid) = helper_ready_flag_pid(name) else {
        return false;
    };
    owned_temp_is_stale(pid, modified, now, alive)
}

/// Best-effort sweep of helper temp profiles and ready flags left behind by a
/// killed or crashed helper/main (only stale entries whose owner provably no
/// longer runs; an unknown owner is left alone).
fn sweep_stale_helper_dirs() {
    let Ok(entries) = fs::read_dir(std::env::temp_dir()) else {
        return;
    };
    let now = std::time::SystemTime::now();
    for entry in entries.flatten() {
        let name = entry.file_name();
        let name = name.to_string_lossy();
        let Ok(kind) = entry.file_type() else {
            continue;
        };
        let Ok(meta) = entry.metadata() else {
            continue;
        };
        let Ok(modified) = meta.modified() else {
            continue;
        };
        // A live or unprovable owner counts as alive (NF-02); never follow a
        // link put under a matching name (file_type is the lstat-like kind).
        let alive = |pid: u32| sweep_owner_alive(process_is_gone(pid));
        if kind.is_dir() {
            if helper_dir_is_stale(&name, modified, now, alive) {
                let _ = fs::remove_dir_all(entry.path());
            }
        } else if kind.is_file() && helper_ready_flag_is_stale(&name, modified, now, alive) {
            let _ = fs::remove_file(entry.path());
        }
    }
}

fn context_for_helper(app: &AppHandle, wait_pid: Option<u32>) -> CleanupContext {
    let exe_path = std::env::current_exe().unwrap_or_default();
    let exe_dir = exe_path.parent().map(Path::to_path_buf).unwrap_or_default();
    let override_dir = crate::app_data_dir_override();
    let isolated = override_dir.is_some();
    let mode = mode_for_exe_dir(&exe_dir, isolated);
    // Under the diagnostic override, Tauri's app-local directory *is* the
    // override root (all app directories collapse there). Otherwise ask Tauri,
    // which resolves the known folder the real WebView2 profile uses.
    let profile_dir = match &override_dir {
        Some(root) => root.clone(),
        None => app
            .path()
            .app_local_data_dir()
            .unwrap_or_else(|_| fallback_local_data_dir(&exe_dir)),
    };
    let registry = if isolated {
        RegistryPolicy::Disabled
    } else if mode == CleanupMode::Portable {
        RegistryPolicy::PortableConditional
    } else {
        RegistryPolicy::NormalDelete
    };
    let _ = wait_pid;
    CleanupContext {
        mode,
        config_dir: settings::config_dir(),
        exe_path,
        exe_dir,
        profile_dir,
        registry,
    }
}

fn on_helper_window_event(window: &tauri::Window, event: &tauri::WindowEvent) {
    if let tauri::WindowEvent::CloseRequested { api, .. } = event {
        if window.label() == HELPER_LABEL {
            // Alt+F4 while the helper is the only writer would abandon the
            // cleanup half-done. The result view has its own Close button.
            let running = window
                .app_handle()
                .state::<CleanupRuntime>()
                .running
                .load(Ordering::SeqCst);
            if running {
                api.prevent_close();
            }
        }
    }
}

fn cleanup_invoke_handlers() -> impl Fn(tauri::ipc::Invoke) -> bool + Send + Sync + 'static {
    tauri::generate_handler![
        cleanup_state,
        cleanup_run,
        cleanup_height,
        cleanup_close,
        cleanup_open_app
    ]
}

/// Entry point for `quota-tray.exe --cleanup-helper ...`: a Tauri app with only
/// the cleanup window, its own throwaway WebView2 profile, no tray, no pollers,
/// no recovery, no app-data writes. Never acquires the normal startup path's
/// single-instance mutex up front — it waits for the main instance to release
/// that mutex and takes it over (see `wait_for_instance`).
pub fn run_helper(
    wait_pid: Option<u32>,
    requested_theme: Option<String>,
    ready_file: Option<PathBuf>,
) {
    sweep_stale_helper_dirs();
    let temp_root = helper_temp_dir(std::process::id());
    let _ = fs::create_dir_all(&temp_root);
    // Panics in a Windowed app are invisible; keep the log, but in the temp
    // profile so it can never recreate the app data being deleted.
    crate::install_panic_log_to(Some(temp_root.join("webview.log")));
    let theme = requested_theme
        .filter(|value| value == "light" || value == "dark")
        .unwrap_or_else(|| crate::theme_watch::effective("system"));
    let init_script = format!("window.__QUOTA_TRAY_CLEANUP_THEME__ = \"{theme}\";");
    let data_dir = temp_root.join("webview");

    let mut context = tauri::generate_context!();
    // The config's four app windows belong to the main process. The helper
    // creates exactly one window of its own.
    context.config_mut().app.windows.clear();
    let build = tauri::Builder::default()
        .invoke_handler(cleanup_invoke_handlers())
        .setup(move |app| {
            let handle = app.handle().clone();
            let runtime =
                CleanupRuntime::new(context_for_helper(&handle, wait_pid), wait_pid, ready_file);
            app.manage(runtime);
            let window = WebviewWindowBuilder::new(
                &handle,
                HELPER_LABEL,
                WebviewUrl::App(PathBuf::from("cleanup.html")),
            )
            .title("Quota Tray — Local data")
            .inner_size(HELPER_WIDTH, 340.0)
            .decorations(false)
            .transparent(true)
            .shadow(false)
            .resizable(false)
            .always_on_top(true)
            .skip_taskbar(true)
            .visible(false)
            .focused(true)
            .data_directory(data_dir.clone())
            .initialization_script(&init_script)
            .build()?;
            crate::apply_no_round(&window);
            Ok(())
        })
        .on_window_event(on_helper_window_event)
        .build(context);
    match build {
        Ok(app) => {
            app.run(|_app, _event| {});
        }
        Err(error) => {
            // No console in a Windowed app: leave the reason in the temp root.
            // Keep the directory (the stale sweep removes it after ten
            // minutes) — deleting it here would erase the only diagnostic.
            let _ = fs::write(
                temp_root.join("webview.log"),
                format!("cleanup helper: {error}\n"),
            );
            return;
        }
    }
    // WebView2 child processes can hold the temp profile for a moment after
    // the event loop returns; keep trying for a few seconds, then leave any
    // remainder for the next helper's stale sweep (it lives under %TEMP%).
    for _ in 0..HELPER_TEMP_REMOVE_ATTEMPTS {
        if fs::remove_dir_all(&temp_root).is_ok() || !temp_root.exists() {
            break;
        }
        std::thread::sleep(HELPER_TEMP_REMOVE_DELAY);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::AtomicU32;

    static NEXT: AtomicU32 = AtomicU32::new(0);

    struct TempRoot(PathBuf);

    impl TempRoot {
        fn new(tag: &str) -> Self {
            let n = NEXT.fetch_add(1, Ordering::SeqCst);
            let path = std::env::temp_dir().join(format!(
                "quota-tray-cleanup-test-{}-{}-{n}",
                std::process::id(),
                tag
            ));
            let _ = fs::remove_dir_all(&path);
            fs::create_dir_all(&path).expect("temp root is creatable");
            TempRoot(path)
        }

        fn path(&self) -> &Path {
            &self.0
        }
    }

    impl Drop for TempRoot {
        fn drop(&mut self) {
            let _ = fs::remove_dir_all(&self.0);
        }
    }

    fn write(path: &Path, text: &str) {
        if let Some(parent) = path.parent() {
            fs::create_dir_all(parent).expect("parent dir is creatable");
        }
        fs::write(path, text).expect("fixture file is writable");
    }

    fn names(dir: &Path) -> Vec<String> {
        let mut list: Vec<String> = fs::read_dir(dir)
            .expect("dir exists")
            .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
            .collect();
        list.sort();
        list
    }

    fn find<'a>(items: &'a [CleanupItemResult], kind: &str) -> Vec<&'a CleanupItemResult> {
        items.iter().filter(|item| item.kind == kind).collect()
    }

    fn portable_context(root: &Path) -> CleanupContext {
        let exe_dir = root.join("exe");
        fs::create_dir_all(&exe_dir).unwrap();
        let exe = exe_dir.join("QuotaTray.exe");
        write(&exe, "exe");
        CleanupContext {
            mode: CleanupMode::Portable,
            exe_path: exe,
            config_dir: exe_dir.clone(),
            exe_dir,
            profile_dir: root.join("local").join(WEBVIEW_DIR_NAME),
            registry: RegistryPolicy::Disabled,
        }
    }

    #[test]
    fn portable_cleanup_removes_only_the_whitelist_and_atomic_temps() {
        let root = TempRoot::new("portable-whitelist");
        let context = portable_context(root.path());
        let exe_dir = context.exe_dir.clone();

        let app_files = [
            "settings.json",
            "deepseek-credentials.json",
            "deepseek-endpoints.json",
            "deepseek-models.json",
            "kimi-usage.json",
            "deepseek-cache.json",
            "webview.log",
        ];
        for name in app_files {
            write(&exe_dir.join(name), "app data");
        }
        write(&exe_dir.join("settings.json.tmp-1234"), "half written");
        write(&exe_dir.join("deepseek-cache.json.tmp-77"), "half written");
        write(&exe_dir.join("notes.tmp-5"), "someone else");
        write(&exe_dir.join("unrelated.txt"), "someone else");
        write(&exe_dir.join("portable.dat"), "");
        write(&exe_dir.join("subdir").join("settings.json"), "nested");
        write(
            &context.profile_dir.join("EBWebView").join("Cookies"),
            "cache",
        );

        let items = run_deletion_steps(&context);
        assert!(
            !items.iter().any(CleanupItemResult::is_failure),
            "cleanup unexpectedly failed: {items:?}"
        );

        // Nine portable app files (7 + 2 temp leftovers) were reported removed.
        let app_items = find(&items, "app-file");
        assert_eq!(app_items.len(), 9, "items: {items:?}");
        assert!(app_items
            .iter()
            .all(|item| item.outcome == "removed" && item.reason.is_none()));

        // The exe, the portable marker, unrelated files and subdirectories stay.
        assert_eq!(
            names(&exe_dir),
            vec![
                "QuotaTray.exe",
                "notes.tmp-5",
                "portable.dat",
                "subdir",
                "unrelated.txt"
            ]
        );
        assert!(exe_dir.join("subdir").join("settings.json").is_file());
        // The shared WebView2 profile and the disabled startup check are handled.
        assert!(!context.profile_dir.exists());
        let startup = find(&items, "startup-entry");
        assert_eq!(startup.len(), 1);
        assert_eq!(startup[0].outcome, "skipped");
        assert_eq!(startup[0].reason.as_deref(), Some("isolation"));
    }

    #[test]
    fn portable_cleanup_reports_absent_when_no_app_files_exist() {
        let root = TempRoot::new("portable-empty");
        let context = portable_context(root.path());
        let items = run_deletion_steps(&context);
        assert!(
            !items.iter().any(CleanupItemResult::is_failure),
            "{items:?}"
        );
        assert_eq!(items.len(), 3, "items: {items:?}");
        assert_eq!(items[0].kind, "app-files");
        assert_eq!(items[0].outcome, "absent");
        assert_eq!(items[1].kind, "webview-profile");
        assert_eq!(items[1].outcome, "absent");
        assert_eq!(items[2].kind, "startup-entry");
        assert_eq!(items[2].outcome, "skipped");
    }

    #[test]
    fn portable_cleanup_names_are_strict() {
        for good in [
            "settings.json",
            "Settings.JSON",
            "deepseek-credentials.json",
            "deepseek-endpoints.json",
            "deepseek-models.json",
            "kimi-usage.json",
            "deepseek-cache.json",
            "webview.log",
            "settings.json.tmp-123",
            "deepseek-cache.json.tmp-0",
            "WEBVIEW.LOG.TMP-9",
        ] {
            assert!(is_portable_cleanup_name(good), "{good} should match");
        }
        for bad in [
            "settings.json.tmp-",
            "settings.json.tmp-abc",
            "settings.json.tmp-12-3",
            "settings.json.bak",
            "settings.json.tmp-1234.extra",
            "notes.tmp-1",
            "portable.dat",
            "QuotaTray.exe",
            "deepseek-credentials.json.old",
            "subdir",
        ] {
            assert!(!is_portable_cleanup_name(bad), "{bad} should not match");
        }
    }

    #[test]
    fn normal_cleanup_removes_app_data_and_profile_but_keeps_everything_else() {
        let root = TempRoot::new("normal");
        let appdata = root.path().join("appdata").join("QuotaTray");
        let profile = root.path().join("local").join(WEBVIEW_DIR_NAME);
        let exe = root.path().join("bin").join("QuotaTray.exe");
        write(&exe, "exe");
        write(&appdata.join("settings.json"), "{}");
        write(
            &appdata.join("shared").join("deepseek-credentials.json"),
            "{}",
        );
        write(&appdata.join("webview.log"), "log");
        write(&profile.join("EBWebView").join("Cookies"), "cache");
        write(
            &root
                .path()
                .join("kimi-code")
                .join("credentials")
                .join("kimi-code.json"),
            "kimi",
        );
        let context = CleanupContext {
            mode: CleanupMode::Normal,
            exe_path: exe.clone(),
            exe_dir: exe.parent().unwrap().to_path_buf(),
            config_dir: appdata.clone(),
            profile_dir: profile.clone(),
            registry: RegistryPolicy::Disabled,
        };
        let items = run_deletion_steps(&context);
        assert!(
            !items.iter().any(CleanupItemResult::is_failure),
            "{items:?}"
        );
        assert_eq!(find(&items, "app-files")[0].outcome, "removed");
        assert_eq!(find(&items, "webview-profile")[0].outcome, "removed");
        assert!(!appdata.exists());
        assert!(!profile.exists());
        assert!(exe.is_file());
        assert!(root
            .path()
            .join("kimi-code")
            .join("credentials")
            .join("kimi-code.json")
            .is_file());
    }

    #[test]
    fn a_collapsed_override_root_is_reported_and_removed_once() {
        let root = TempRoot::new("override");
        let shared_root = root.path().join("appdata");
        let exe = root.path().join("bin").join("QuotaTray.exe");
        write(&exe, "exe");
        write(&shared_root.join("settings.json"), "{}");
        write(&shared_root.join("webview.log"), "log");
        let context = CleanupContext {
            mode: CleanupMode::Normal,
            exe_path: exe.clone(),
            exe_dir: exe.parent().unwrap().to_path_buf(),
            config_dir: shared_root.clone(),
            profile_dir: shared_root.clone(),
            registry: RegistryPolicy::Disabled,
        };
        let items = run_deletion_steps(&context);
        assert!(
            !items.iter().any(CleanupItemResult::is_failure),
            "{items:?}"
        );
        assert_eq!(find(&items, "app-files").len(), 1);
        assert_eq!(find(&items, "app-files")[0].outcome, "removed");
        assert!(find(&items, "webview-profile").is_empty());
        assert!(!shared_root.exists());
    }

    #[test]
    fn a_directory_target_containing_the_running_exe_is_refused() {
        let root = TempRoot::new("unsafe");
        // config_dir resolves to the exe directory itself (the APPDATA-unset
        // fallback in settings::config_dir); removing it would delete the app.
        let exe_dir = root.path().join("app");
        let exe = exe_dir.join("QuotaTray.exe");
        write(&exe, "exe");
        write(&exe_dir.join("settings.json"), "{}");
        let profile = root.path().join("local").join(WEBVIEW_DIR_NAME);
        write(&profile.join("EBWebView").join("Cookies"), "cache");
        let context = CleanupContext {
            mode: CleanupMode::Normal,
            exe_path: exe.clone(),
            exe_dir: exe_dir.clone(),
            config_dir: exe_dir.clone(),
            profile_dir: profile.clone(),
            registry: RegistryPolicy::Disabled,
        };
        let items = run_deletion_steps(&context);
        let app = find(&items, "app-files");
        assert_eq!(app[0].outcome, "failed");
        assert_eq!(app[0].reason.as_deref(), Some("unsafe-path"));
        assert!(exe.is_file(), "the exe must survive");
        assert!(exe_dir.join("settings.json").is_file());
        // The same directory spelled with different casing must be refused
        // too (canonical paths, not only the lexical comparison).
        let upper = PathBuf::from(exe_dir.to_string_lossy().to_ascii_uppercase());
        assert_ne!(
            upper, exe_dir,
            "the fixture path must have letters to flip case"
        );
        assert!(
            !is_safe_directory_target(&upper, &exe),
            "a case-variant spelling of the exe directory must be refused"
        );
        assert!(!is_safe_directory_target(
            &exe_dir.join("sub").join(".."),
            &exe
        ));
        // The other steps still run.
        assert_eq!(find(&items, "webview-profile")[0].outcome, "removed");
        assert!(!profile.exists());
    }

    #[test]
    fn a_failed_file_is_reported_and_does_not_stop_the_rest() {
        let root = TempRoot::new("partial");
        let context = portable_context(root.path());
        let exe_dir = context.exe_dir.clone();
        write(&exe_dir.join("settings.json"), "{}");
        write(&exe_dir.join("deepseek-cache.json"), "{}");
        write(&exe_dir.join("kimi-usage.json"), "{}");

        // Simulate the one file being held by another process
        // (ERROR_SHARING_VIOLATION): the helper must say so and still delete
        // the others.
        let items = remove_portable_files_with(&context, &mut |path| {
            if path
                .file_name()
                .is_some_and(|name| name == "deepseek-cache.json")
            {
                Err(io::Error::from_raw_os_error(32))
            } else {
                fs::remove_file(path)
            }
        });
        let failed: Vec<_> = items.iter().filter(|item| item.is_failure()).collect();
        assert_eq!(failed.len(), 1, "items: {items:?}");
        assert_eq!(failed[0].name.as_deref(), Some("deepseek-cache.json"));
        assert_eq!(failed[0].outcome, "failed");
        assert_eq!(failed[0].reason.as_deref(), Some("in-use"));
        assert!(exe_dir.join("deepseek-cache.json").exists());
        assert!(!exe_dir.join("settings.json").exists());
        assert!(!exe_dir.join("kimi-usage.json").exists());
    }

    #[test]
    fn a_failed_profile_reports_in_use_and_the_startup_step_still_runs() {
        let root = TempRoot::new("profile-fail");
        let exe = root.path().join("bin").join("QuotaTray.exe");
        write(&exe, "exe");
        let profile = root.path().join("local").join(WEBVIEW_DIR_NAME);
        write(&profile.join("EBWebView").join("Cookies"), "cache");
        let appdata = root.path().join("appdata").join("QuotaTray");
        write(&appdata.join("settings.json"), "{}");
        let context = CleanupContext {
            mode: CleanupMode::Normal,
            exe_path: exe.clone(),
            exe_dir: exe.parent().unwrap().to_path_buf(),
            config_dir: appdata.clone(),
            profile_dir: profile.clone(),
            registry: RegistryPolicy::Disabled,
        };
        // Force the profile deletion to fail all of its retries with the
        // error a still-running WebView2 gives.
        let item = remove_directory_target_with(
            "webview-profile",
            &context.profile_dir,
            &context.exe_path,
            2,
            &mut |_path, _meta| Err(io::Error::from_raw_os_error(32)),
        );
        assert_eq!(item.outcome, "failed");
        assert_eq!(item.reason.as_deref(), Some("in-use"));
        assert!(profile.exists());
        // The app-data step is independent and still removes its directory.
        let app = run_app_files_step(&context);
        assert_eq!(app[0].outcome, "removed");
        assert!(!appdata.exists());
    }

    #[test]
    fn io_failures_map_to_stable_reasons() {
        assert_eq!(
            classify_io_error(&io::Error::from_raw_os_error(32)),
            "in-use"
        );
        assert_eq!(
            classify_io_error(&io::Error::from_raw_os_error(33)),
            "in-use"
        );
        assert_eq!(
            classify_io_error(&io::Error::from_raw_os_error(5)),
            "access-denied"
        );
        assert_eq!(
            classify_io_error(&io::Error::from_raw_os_error(1234)),
            "io-error"
        );
    }

    #[test]
    fn the_startup_entry_is_deleted_only_for_normal_or_a_portable_entry_naming_this_exe() {
        let exe = Path::new(r"C:\Tools\QuotaTray.exe");
        // Normal mode: any QuotaTray value goes.
        assert_eq!(
            startup_disposition(RegistryPolicy::NormalDelete, None, exe),
            StartupDisposition::Absent
        );
        assert_eq!(
            startup_disposition(
                RegistryPolicy::NormalDelete,
                Some(r#""C:\Other\QuotaTray.exe""#),
                exe
            ),
            StartupDisposition::Delete
        );
        // Portable mode: only a value that provably names this exe.
        assert_eq!(
            startup_disposition(RegistryPolicy::PortableConditional, None, exe),
            StartupDisposition::Absent
        );
        for value in [
            r#""C:\Tools\QuotaTray.exe""#,
            r#""c:\tools\quotatray.exe""#,
            r#""C:\Tools\QuotaTray.exe" --minimized"#,
            r"C:\Tools\QuotaTray.exe",
            r"C:\Tools\QuotaTray.exe --minimized",
        ] {
            assert_eq!(
                startup_disposition(RegistryPolicy::PortableConditional, Some(value), exe),
                StartupDisposition::Delete,
                "{value} names this exe"
            );
        }
        for value in [
            r#""C:\Other\QuotaTray.exe""#,
            r#"C:\Other\QuotaTray.exe"#,
            r#""C:\Tools\QuotaTray.exe.bak""#,
            r#""C:\Tools\Other.exe" -- C:\Tools\QuotaTray.exe"#,
        ] {
            assert_eq!(
                startup_disposition(RegistryPolicy::PortableConditional, Some(value), exe),
                StartupDisposition::SkipOtherCopy,
                "{value} names another copy"
            );
        }
        for value in [
            "",
            "   ",
            r#""""#,
            r#""C:\Tools\QuotaTray.exe"#,
            r#""%LOCALAPPDATA%\QuotaTray\QuotaTray.exe""#,
            r#"%APPDATA%\x\QuotaTray.exe"#,
            // Relative Run values resolve through the logon process / search
            // path, not the helper's working directory: never provable.
            "QuotaTray.exe",
            r#".\QuotaTray.exe"#,
            r#""QuotaTray.exe""#,
        ] {
            assert_eq!(
                startup_disposition(RegistryPolicy::PortableConditional, Some(value), exe),
                StartupDisposition::SkipUnparseable,
                "{value:?} cannot be proven to name this exe"
            );
        }
    }

    #[test]
    fn run_value_matching_handles_case_quotes_arguments_and_short_paths() {
        let root = TempRoot::new("match");
        let exe = root.path().join("Tools").join("QuotaTray.exe");
        write(&exe, "exe");
        let quoted = format!("\"{}\"", exe.display());
        assert_eq!(run_value_matches_exe(&quoted, &exe), Some(true));
        let with_args = format!("\"{}\" --minimized", exe.display());
        assert_eq!(run_value_matches_exe(&with_args, &exe), Some(true));
        let unquoted = exe.display().to_string();
        assert_eq!(run_value_matches_exe(&unquoted, &exe), Some(true));
        let other = root.path().join("Tools").join("QuotaTray2.exe");
        write(&other, "exe");
        let quoted_other = format!("\"{}\"", other.display());
        assert_eq!(run_value_matches_exe(&quoted_other, &exe), Some(false));
        // A relative value is never a match, even though the helper's CWD is
        // the exe directory and `fs::canonicalize` would resolve it there.
        assert_eq!(run_value_matches_exe("QuotaTray.exe", &exe), None);
        assert_eq!(
            run_value_matches_exe(r#".\Tools\QuotaTray.exe"#, &exe),
            None
        );
        // A value with `%` cannot be judged here: fail closed.
        assert_eq!(
            run_value_matches_exe(r#""%LOCALAPPDATA%\QuotaTray\QuotaTray.exe""#, &exe),
            None
        );
    }

    #[test]
    fn portable_mode_follows_the_marker_and_is_ignored_under_the_diagnostic_root() {
        let root = TempRoot::new("mode");
        assert_eq!(mode_for_exe_dir(root.path(), false), CleanupMode::Normal);
        write(&root.path().join("portable.dat"), "");
        assert_eq!(mode_for_exe_dir(root.path(), false), CleanupMode::Portable);
        // QUOTA_TRAY_APP_DATA_DIR overrides config_dir to one root, so the
        // helper must not treat the exe folder as portable state there.
        assert_eq!(mode_for_exe_dir(root.path(), true), CleanupMode::Normal);
    }

    #[test]
    fn a_test_fixture_target_must_live_inside_the_declared_root() {
        let root = TempRoot::new("fixture-guard");
        let inner = root.path().join("inner");
        write(&inner.join("file.txt"), "x");
        assert!(path_is_within(root.path(), &inner));
        assert!(path_is_within(
            root.path(),
            &inner.join("missing").join("file")
        ));
        assert!(path_is_within(root.path(), root.path()));
        assert!(!path_is_within(root.path(), &root.path().join("..")));
        assert!(!path_is_within(
            root.path(),
            &std::env::temp_dir().join("quota-tray-outside")
        ));
        assert!(!path_is_within(root.path(), Path::new(r"C:\Windows")));

        let outside =
            std::env::temp_dir().join(format!("quota-tray-outside-fixture-{}", std::process::id()));
        let exe = inner.join("QuotaTray.exe");
        let in_root = CleanupContext {
            mode: CleanupMode::Normal,
            exe_path: exe.clone(),
            exe_dir: inner.clone(),
            config_dir: inner.join("appdata"),
            profile_dir: inner.join("appdata"),
            registry: RegistryPolicy::Disabled,
        };
        assert!(test_fixture_is_isolated(&in_root, Some(root.path())));
        assert!(test_fixture_is_isolated(&in_root, Some(&inner)));
        assert!(!test_fixture_is_isolated(&in_root, None));
        let other = root.path().join("other");
        fs::create_dir_all(&other).unwrap();
        assert!(!test_fixture_is_isolated(&in_root, Some(&other)));
        let out_of_root = CleanupContext {
            config_dir: outside.clone(),
            profile_dir: outside.clone(),
            ..in_root
        };
        assert!(!test_fixture_is_isolated(&out_of_root, Some(root.path())));

        let portable = CleanupContext {
            mode: CleanupMode::Portable,
            exe_path: exe,
            exe_dir: inner.clone(),
            config_dir: inner.clone(),
            profile_dir: inner.join("profile"),
            registry: RegistryPolicy::Disabled,
        };
        assert!(test_fixture_is_isolated(&portable, Some(root.path())));
        let portable_elsewhere = CleanupContext {
            profile_dir: outside,
            ..portable
        };
        assert!(!test_fixture_is_isolated(
            &portable_elsewhere,
            Some(root.path())
        ));
    }

    #[test]
    fn the_sweep_skips_live_helpers_and_foreign_names() {
        use std::time::SystemTime;

        let now = SystemTime::now();
        let old = now - Duration::from_secs(11 * 60);
        let fresh = now - Duration::from_secs(60);
        assert_eq!(helper_dir_pid("quota-tray-cleanup-1234"), Some(1234));
        assert_eq!(helper_dir_pid("quota-tray-cleanup-"), None);
        // Old and the owner is gone: sweepable.
        assert!(helper_dir_is_stale(
            "quota-tray-cleanup-1234",
            old,
            now,
            |pid| pid == 9999
        ));
        // Old, but the owning helper is still alive (for example its result
        // window is still open): keep its profile.
        assert!(!helper_dir_is_stale(
            "quota-tray-cleanup-1234",
            old,
            now,
            |pid| pid == 1234
        ));
        // Owner gone, but not old enough yet.
        assert!(!helper_dir_is_stale(
            "quota-tray-cleanup-1234",
            fresh,
            now,
            |_| false
        ));
        // Foreign or malformed names are never swept.
        for name in [
            "quota-tray-cleanup-",
            "quota-tray-cleanup-12a",
            "quota-tray-cleanup-1234-extra",
            "quota-tray-testui-12",
            "other",
        ] {
            assert!(
                !helper_dir_is_stale(name, old, now, |_| false),
                "{name} must not be swept"
            );
        }
    }

    #[test]
    fn helper_readiness_wait_is_bounded_and_detects_both_outcomes() {
        let root = TempRoot::new("ready");
        let flag = root.path().join("ready.flag");
        // Neither the flag appears nor the child exits: bounded timeout.
        assert!(!wait_for_helper_ready(
            &flag,
            Duration::from_millis(25),
            || false
        ));
        // The flag lands shortly after the wait starts: ready.
        let writer = flag.clone();
        let handle = std::thread::spawn(move || {
            std::thread::sleep(Duration::from_millis(20));
            fs::write(&writer, b"ready").expect("write ready flag");
        });
        assert!(wait_for_helper_ready(
            &flag,
            Duration::from_millis(1500),
            || false
        ));
        handle.join().expect("writer thread");
        // An exited child is not ready even though there is time left.
        fs::remove_file(&flag).expect("remove flag");
        assert!(!wait_for_helper_ready(
            &flag,
            Duration::from_millis(1500),
            || true
        ));
        // A directory squatting on the flag path is not a ready signal either.
        fs::create_dir(&flag).expect("directory at flag path");
        assert!(!wait_for_helper_ready(
            &flag,
            Duration::from_millis(25),
            || false
        ));
        fs::remove_dir(&flag).expect("remove flag directory");
    }

    #[test]
    fn stale_ready_flags_are_cleared_only_for_dead_owners() {
        use std::time::SystemTime;

        let now = SystemTime::now();
        let old = now - Duration::from_secs(11 * 60);
        let fresh = now - Duration::from_secs(60);
        assert_eq!(
            helper_ready_flag_pid("quota-tray-cleanup-ready-4321.flag"),
            Some(4321)
        );
        for bad in [
            "quota-tray-cleanup-ready-.flag",
            "quota-tray-cleanup-ready-43x.flag",
            "quota-tray-cleanup-ready-4321.txt",
            "quota-tray-cleanup-4321",
            "quota-tray-cleanup-ready-4321.flag.tmp",
        ] {
            assert_eq!(helper_ready_flag_pid(bad), None, "{bad}");
        }
        assert!(helper_ready_flag_is_stale(
            "quota-tray-cleanup-ready-4321.flag",
            old,
            now,
            |pid| pid != 4321
        ));
        // The owner is alive (for example the helper is still showing its
        // result window): never sweep its flag.
        assert!(!helper_ready_flag_is_stale(
            "quota-tray-cleanup-ready-4321.flag",
            old,
            now,
            |pid| pid == 4321
        ));
        assert!(!helper_ready_flag_is_stale(
            "quota-tray-cleanup-ready-4321.flag",
            fresh,
            now,
            |_| false
        ));
        // The current process is definitely alive; the sweep's "could not
        // tell" state is not produced for our own pid.
        assert_eq!(process_is_gone(std::process::id()), Some(false));
    }

    #[test]
    fn the_sweep_treats_only_a_proven_exit_as_gone() {
        use std::time::SystemTime;

        // The sweep's own composition: a live or unknown owner is kept; only
        // a proven exit (Some(true)) becomes sweepable once it is old enough.
        assert!(sweep_owner_alive(Some(false)), "a live owner is alive");
        assert!(sweep_owner_alive(None), "an unknown owner counts as alive");
        assert!(!sweep_owner_alive(Some(true)), "a proven exit is not alive");
        let now = SystemTime::now();
        let old = now - Duration::from_secs(11 * 60);
        for (gone, sweepable) in [(Some(true), true), (Some(false), false), (None, false)] {
            let stale = helper_dir_is_stale("quota-tray-cleanup-777", old, now, |_| {
                sweep_owner_alive(gone)
            });
            assert_eq!(stale, sweepable, "gone={gone:?}");
        }
    }
}
