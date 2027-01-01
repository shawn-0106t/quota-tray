// CLI version check (SPEC section 17):
// local `kimi --version` (60s budget, KillOnJobClose process tree) -> docs
// changelog (Range 0-4095) -> GitHub Releases API fallback. Local and network
// results publish independently; all failures degrade silently (issue #84).

use regex::Regex;
use reqwest::Client;
use serde::Serialize;
use std::future::Future;
use std::process::Stdio;
use std::sync::{Mutex, OnceLock, RwLock};
use std::time::{Duration, Instant};
use tokio::io::AsyncReadExt;
use windows::Win32::Foundation::{CloseHandle, HANDLE};
use windows::Win32::System::JobObjects::{
    AssignProcessToJobObject, CreateJobObjectW, JobObjectExtendedLimitInformation,
    SetInformationJobObject, TerminateJobObject, JOBOBJECT_EXTENDED_LIMIT_INFORMATION,
    JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE,
};

const CHANGELOG_URL: &str = "https://moonshotai.github.io/kimi-code/en/release-notes/changelog.md";
const GITHUB_LATEST_URL: &str = "https://api.github.com/repos/MoonshotAI/kimi-code/releases/latest";

#[derive(Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateStatus {
    pub local_version: Option<String>,
    pub latest_version: Option<String>,
    pub update_available: bool,
    pub check_failed: bool,
    /// A local probe announced by Startup/Manual is in flight. Network work
    /// never holds this true: the row must return to a version as soon as the
    /// local answer lands, even while a slow changelog/GitHub request runs on.
    pub checking: bool,
}

/// What started a check. Startup and Manual show the row's `Checking…` state;
/// Passive rechecks (panel/settings show, tab switch) stay silent and keep the
/// last-known version on screen until the probe settles.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum CheckTrigger {
    Startup,
    Manual,
    Passive,
}

impl CheckTrigger {
    fn announces_checking(self) -> bool {
        !matches!(self, CheckTrigger::Passive)
    }
}

/// Passive rechecks (panel/settings show, tab switch) are throttled so those
/// UI actions cannot turn into an unbounded stream of local CLI probes.
const PASSIVE_RECHECK_GAP: Duration = Duration::from_secs(30);

/// Whether a passive trigger is allowed at `now`. A probe that started (or a
/// recheck that was scheduled) less than 30 s ago suppresses the new one.
pub(crate) fn recheck_due(last: Option<Instant>, now: Instant) -> bool {
    last.map_or(true, |at| {
        now.saturating_duration_since(at) >= PASSIVE_RECHECK_GAP
    })
}

/// Shared with `selfupdate`, so the app owns one HTTP client for its version
/// checks instead of two pools that each hold idle connections.
pub(crate) fn http_client() -> Option<&'static Client> {
    static CLIENT: OnceLock<Option<Client>> = OnceLock::new();
    CLIENT
        .get_or_init(|| {
            Client::builder()
                .timeout(Duration::from_secs(10))
                .build()
                .ok()
        })
        .as_ref()
}

pub async fn check() -> UpdateStatus {
    let (local, latest) = tokio::join!(detect_local_version(), fetch_latest());
    verdict(local, latest)
}

/// The verdict, kept pure so the cached network answer and a freshly probed
/// local CLI can be combined without either half pretending to be the other.
/// Named apart from `selfupdate::resolve` on purpose: the two checks share a
/// vocabulary, not a mechanism (AGENTS.md).
fn verdict(local: Option<String>, latest: Option<String>) -> UpdateStatus {
    let check_failed = latest.is_none();
    let update_available = update_available(&local, &latest);
    UpdateStatus {
        local_version: local,
        latest_version: latest,
        update_available,
        check_failed,
        checking: false,
    }
}

fn update_available(local: &Option<String>, latest: &Option<String>) -> bool {
    match (latest, local) {
        (Some(l), Some(c)) => match (parse_semver(l), parse_semver(c)) {
            (Some(lv), Some(cv)) => lv > cv,
            _ => false,
        },
        _ => false,
    }
}

/// A Startup/Manual check is about to probe the CLI. Keep the last-known
/// version in the payload so a snapshot taken mid-check still has a badge
/// verdict; the row shows `Checking…` meanwhile because of `checking`.
fn begin_checking(prev: &UpdateStatus) -> UpdateStatus {
    UpdateStatus {
        checking: true,
        ..prev.clone()
    }
}

/// Merge one local probe result into the current snapshot. A failed probe
/// (None) must not erase a known version: keep last-good and recompute the
/// badge against the latest network answer. The old version is only allowed
/// to be replaced by a new non-null probe; a first-ever failure stays None
/// (`Not detected`). `check_failed` belongs to the network lane and is kept.
fn apply_local(prev: &UpdateStatus, probed: Option<String>) -> UpdateStatus {
    let local = probed.or_else(|| prev.local_version.clone());
    let update_available = update_available(&local, &prev.latest_version);
    UpdateStatus {
        local_version: local,
        update_available,
        checking: false,
        ..prev.clone()
    }
}

/// Merge one network lane result. The local version and a Manual/Startup
/// `checking` flag belong to the other lane and are preserved; only the
/// published latest answer and its failure flag change here.
fn apply_latest(prev: &UpdateStatus, latest: Option<String>, check_failed: bool) -> UpdateStatus {
    let update_available = update_available(&prev.local_version, &latest);
    UpdateStatus {
        latest_version: latest,
        check_failed,
        update_available,
        ..prev.clone()
    }
}

/// Changelog first, GitHub Releases API as the fallback.
pub(crate) async fn fetch_latest() -> Option<String> {
    match fetch_latest_from_changelog().await {
        Some(v) => Some(v),
        None => fetch_latest_from_github().await,
    }
}

/// Six hours: the published latest version only changes when a release is cut,
/// and the changelog page plus the GitHub fallback share the same anonymous
/// 60-per-hour budget the app's own check is careful about.
const LATEST_FRESH_FOR: Duration = Duration::from_secs(6 * 60 * 60);

/// Whether an answer taken at `at` is still inside the window. `now` is a
/// parameter so the boundary is testable without waiting six hours.
fn is_fresh(at: Instant, now: Instant) -> bool {
    now.saturating_duration_since(at) < LATEST_FRESH_FOR
}

/// Holds the **network** answer only. The local CLI version is deliberately not
/// part of it: an upgraded CLI must show its new version, and lose the `Update`
/// badge, on the very next Refresh instead of after a restart (REVIEW-REPORT H2).
struct LatestCache {
    answer: Mutex<Option<(Instant, String)>>,
}

impl LatestCache {
    const fn new() -> Self {
        LatestCache {
            answer: Mutex::new(None),
        }
    }

    async fn get_or_fetch<Fetch, Fut>(&self, fetch: Fetch) -> Option<String>
    where
        Fetch: Fn() -> Fut,
        Fut: Future<Output = Option<String>>,
    {
        // The guard is dropped before the network call. This is not
        // single-flight: a cold cache with N callers still sends N requests,
        // exactly as the implementation this replaced did.
        let cached = {
            let guard = self.answer.lock().unwrap_or_else(|e| e.into_inner());
            guard
                .as_ref()
                .filter(|(at, _)| is_fresh(*at, Instant::now()))
                .map(|(_, latest)| latest.clone())
        };
        if let Some(latest) = cached {
            return Some(latest);
        }
        let fetched = fetch().await;
        // A failure is not cached, so the next refresh retries instead of
        // parking `check failed` for six hours.
        if let Some(latest) = &fetched {
            *self.answer.lock().unwrap_or_else(|e| e.into_inner()) =
                Some((Instant::now(), latest.clone()));
        }
        fetched
    }
}

/// The process-wide cache behind `check_and_publish`. A named accessor, not a
/// `static` inline in the call, so a test can pin that every call shares one
/// instance: handing `check_with` a fresh `LatestCache` would silently
/// disable the cache.
fn latest_cache() -> &'static LatestCache {
    static CACHE: LatestCache = LatestCache::new();
    &CACHE
}

/// Shared references for one CLI check: the two gates, the status snapshot and
/// the last-probe timestamp live in `AppState`; the latest-version cache is
/// process-wide (or injected by a test).
pub struct UpdateContext<'a> {
    cache: &'a LatestCache,
    local_gate: &'a tokio::sync::Mutex<()>,
    network_gate: &'a tokio::sync::Mutex<()>,
    status: &'a RwLock<UpdateStatus>,
    last_probe: &'a Mutex<Option<Instant>>,
}

impl<'a> UpdateContext<'a> {
    /// Production context: the local/network gates and status live in
    /// `AppState`; the latest-version cache is the process-wide one.
    pub fn new(
        local_gate: &'a tokio::sync::Mutex<()>,
        network_gate: &'a tokio::sync::Mutex<()>,
        status: &'a RwLock<UpdateStatus>,
        last_probe: &'a Mutex<Option<Instant>>,
    ) -> Self {
        UpdateContext {
            cache: latest_cache(),
            local_gate,
            network_gate,
            status,
            last_probe,
        }
    }

    #[cfg(test)]
    fn for_test(
        cache: &'a LatestCache,
        local_gate: &'a tokio::sync::Mutex<()>,
        network_gate: &'a tokio::sync::Mutex<()>,
        status: &'a RwLock<UpdateStatus>,
        last_probe: &'a Mutex<Option<Instant>>,
    ) -> Self {
        UpdateContext {
            cache,
            local_gate,
            network_gate,
            status,
            last_probe,
        }
    }
}

/// The check behind the panel's CLI row and the `Update` badge: two lanes that
/// publish independently instead of one `tokio::join!` holding the local result
/// hostage to a slow/failing changelog or GitHub request (issue #84).
///
/// Each lane has its own single-flight gate (mirroring `quota_gate`: no queue
/// for overlapping callers) and both merge through the pure transitions above
/// under the status write lock, so an older result can never overwrite a newer
/// one. A blocked network fetch never blocks a fresh local probe, and a local
/// probe failure preserves the last-good version.
///
/// `check_and_publish` uses the process-wide latest cache; `check_with` lets a
/// test pass a fresh cache and collect every emitted snapshot.
pub async fn check_and_publish<Detect, DetectFut, Fetch, FetchFut, Emit>(
    context: UpdateContext<'_>,
    trigger: CheckTrigger,
    detect_local: Detect,
    fetch: Fetch,
    emit: Emit,
) where
    Detect: FnOnce() -> DetectFut,
    DetectFut: Future<Output = Option<String>>,
    Fetch: Fn() -> FetchFut,
    FetchFut: Future<Output = Option<String>>,
    Emit: Fn(&UpdateStatus),
{
    check_with(context, trigger, detect_local, fetch, emit).await
}

async fn check_with<Detect, DetectFut, Fetch, FetchFut, Emit>(
    context: UpdateContext<'_>,
    trigger: CheckTrigger,
    detect_local: Detect,
    fetch: Fetch,
    emit: Emit,
) where
    Detect: FnOnce() -> DetectFut,
    DetectFut: Future<Output = Option<String>>,
    Fetch: Fn() -> FetchFut,
    FetchFut: Future<Output = Option<String>>,
    Emit: Fn(&UpdateStatus),
{
    let UpdateContext {
        cache,
        local_gate,
        network_gate,
        status,
        last_probe,
    } = context;
    let local_lane = async {
        if trigger.announces_checking() {
            let snapshot = {
                let mut guard = status.write().unwrap_or_else(|e| e.into_inner());
                let next = begin_checking(&guard);
                *guard = next;
                guard.clone()
            };
            emit(&snapshot);
        }
        // A second caller never queues: the in-flight probe will publish and
        // clear `checking` itself. A Manual click that arrives while a passive
        // probe is in flight still announces Checking above.
        let Ok(_gate) = local_gate.try_lock() else {
            return;
        };
        *last_probe.lock().unwrap_or_else(|e| e.into_inner()) = Some(Instant::now());
        let probed = detect_local().await;
        let snapshot = {
            let mut guard = status.write().unwrap_or_else(|e| e.into_inner());
            let next = apply_local(&guard, probed);
            *guard = next;
            guard.clone()
        };
        emit(&snapshot);
    };
    let network_lane = async {
        let Ok(_gate) = network_gate.try_lock() else {
            return;
        };
        let fetched = cache.get_or_fetch(fetch).await;
        let failed = fetched.is_none();
        let snapshot = {
            let mut guard = status.write().unwrap_or_else(|e| e.into_inner());
            let next = apply_latest(&guard, fetched, failed);
            *guard = next;
            guard.clone()
        };
        emit(&snapshot);
    };
    tokio::join!(local_lane, network_lane);
}

/// x.y.z -> comparable tuple (semantic version compare, SPEC 17.3). Shared with
/// `selfupdate`, which compares the same kind of tag against the build version.
pub(crate) fn parse_semver(v: &str) -> Option<(u64, u64, u64)> {
    let mut parts = v.split('.');
    let a = parts.next()?.parse().ok()?;
    let b = parts.next()?.parse().ok()?;
    let c = parts.next()?.parse().ok()?;
    // Extra segments mean this is not a plain release version: reading them as
    // a prefix made `1.0.5.1` compare as `1.0.5` while the label showed the full
    // string (two different values deciding and displaying the answer).
    if parts.next().is_some() {
        return None;
    }
    Some((a, b, c))
}

/// Maximum time we wait for `kimi --version`. Kimi's native Windows build runs
/// its staged-update swap before argument parsing; its own smoke-check budget
/// is 30 s and the hash/rename/re-exec path needs a few more seconds. The old
/// 5 s kill could interrupt the swap after `staged.json` was claimed, leaving
/// `staged.json.swap-<pid>` behind and serving the old version for the claim's
/// 5-minute stale window (issue #84). Give the CLI room to finish its own
/// transition; a timeout is still bounded and kills the whole process tree.
const LOCAL_PROBE_TIMEOUT: Duration = Duration::from_secs(60);

/// A Windows Job Object with `KILL_ON_JOB_CLOSE`. The `kimi --version` probe
/// may re-exec itself and/or spawn a smoke-check child that inherits our
/// stdout/stderr pipes; killing only the direct child leaves those descendants
/// alive (and an inherited pipe keeps readers hanging). Assign the child to
/// this job immediately and close/terminate it on every exit path.
struct ProbeJob(HANDLE);

// A kernel job handle is not tied to the thread that created it; the probe
// future must stay Send for Tauri's async runtime spawn.
unsafe impl Send for ProbeJob {}

impl ProbeJob {
    fn new() -> Option<Self> {
        unsafe {
            let handle = CreateJobObjectW(None, windows::core::PCWSTR::null()).ok()?;
            let mut info: JOBOBJECT_EXTENDED_LIMIT_INFORMATION = std::mem::zeroed();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            let configured = SetInformationJobObject(
                handle,
                JobObjectExtendedLimitInformation,
                &info as *const _ as *const core::ffi::c_void,
                std::mem::size_of::<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>() as u32,
            );
            if configured.is_err() {
                let _ = CloseHandle(handle);
                return None;
            }
            Some(Self(handle))
        }
    }

    fn assign(&self, child: &tokio::process::Child) -> bool {
        let Some(raw) = child.raw_handle() else {
            return false;
        };
        unsafe { AssignProcessToJobObject(self.0, HANDLE(raw)).is_ok() }
    }

    fn terminate(&self) {
        if !self.0.is_invalid() {
            unsafe {
                let _ = TerminateJobObject(self.0, 1);
            }
        }
    }
}

impl Drop for ProbeJob {
    fn drop(&mut self) {
        if !self.0.is_invalid() {
            unsafe {
                let _ = CloseHandle(self.0);
            }
            self.0 = HANDLE(std::ptr::null_mut());
        }
    }
}

async fn read_all<R: tokio::io::AsyncRead + Unpin>(mut reader: R) -> Vec<u8> {
    let mut buf = Vec::new();
    let _ = reader.read_to_end(&mut buf).await;
    buf
}

fn parse_probe_output(stdout: &[u8], stderr: &[u8]) -> Option<String> {
    let mut text = String::from_utf8_lossy(stdout).into_owned();
    text.push_str(&String::from_utf8_lossy(stderr));
    let re = Regex::new(r"\d+\.\d+\.\d+").ok()?;
    re.find(&text).map(|m| m.as_str().to_string())
}

/// Run one version probe with a bounded wait. The child tree is always put in
/// a kill-on-close job: on timeout/error it is terminated, and on a normal
/// exit any lingering descendant is terminated before its inherited pipes are
/// drained. Job setup failure returns None instead of falling back to a probe
/// that could leave a re-exec'd child behind.
async fn run_version_probe(program: &str, args: &[&str], timeout: Duration) -> Option<String> {
    const CREATE_NO_WINDOW: u32 = 0x08000000;
    let job = ProbeJob::new()?;
    let mut child = tokio::process::Command::new(program)
        .args(args)
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .creation_flags(CREATE_NO_WINDOW)
        .kill_on_drop(true)
        .spawn()
        .ok()?;
    if !job.assign(&child) {
        job.terminate();
        return None;
    }
    let stdout = child.stdout.take()?;
    let stderr = child.stderr.take()?;
    let out_task = tokio::spawn(read_all(stdout));
    let err_task = tokio::spawn(read_all(stderr));
    let status = tokio::time::timeout(timeout, child.wait()).await;
    match status {
        Ok(Ok(_)) => {
            // The CLI exited. Kill anything it left behind (a re-exec or smoke
            // child still holding our inherited pipes) before draining them.
            job.terminate();
            let out = tokio::time::timeout(Duration::from_secs(2), out_task)
                .await
                .ok()?
                .ok()?;
            let err = tokio::time::timeout(Duration::from_secs(2), err_task)
                .await
                .ok()?
                .ok()?;
            parse_probe_output(&out, &err)
        }
        _ => {
            job.terminate();
            let _ = tokio::time::timeout(Duration::from_secs(2), child.wait()).await;
            out_task.abort();
            err_task.abort();
            None
        }
    }
}

/// `kimi --version`; first \d+\.\d+\.\d+ in stdout+stderr. A timeout or setup
/// failure is a failed probe (None), never an unbounded wait.
pub(crate) async fn detect_local_version() -> Option<String> {
    run_version_probe("kimi", &["--version"], LOCAL_PROBE_TIMEOUT).await
}

/// Official docs changelog: Range bytes=0-4095, first `## x.y.z` heading wins.
/// (GitHub Pages may ignore Range and return 200 with the full body; both are fine.)
async fn fetch_latest_from_changelog() -> Option<String> {
    let client = http_client()?;
    let resp = client
        .get(CHANGELOG_URL)
        .header(reqwest::header::RANGE, "bytes=0-4095")
        .send()
        .await
        .ok()?;
    if !resp.status().is_success() {
        return None;
    }
    let text = resp.text().await.ok()?;
    latest_from_changelog_text(&text)
}

/// The page's first `## x.y.z` heading is the newest release (the live page
/// starts `## 2.8.1 (2026-11-26)`). A bracketed heading (`## [2.9.0]`) would not
/// match — that is the shape change this parser cannot follow, which is why it
/// has a test pinning the current one. The `(?:\s|$)` tail keeps a pre-release
/// (`## 2.9.0-rc1`) or a fourth segment out: truncating it to `2.9.0` would
/// market a beta as a stable release.
fn latest_from_changelog_text(text: &str) -> Option<String> {
    let re = Regex::new(r"(?m)^## (\d+\.\d+\.\d+)(?:\s|$)").ok()?;
    re.captures(text).map(|c| c[1].to_string())
}

/// Extract the release version from a tag. Two documented shapes: this app's
/// own bare `vX.Y.Z`, and the scoped `@moonshot-ai/kimi-code@0.31.1` the CLI
/// publishes (docs/SPEC.md §17). The version must END the tag — `v2.9.0-rc1`
/// and `2.9.0.1` are not stable releases and must not be sold as one.
fn version_from_tag(tag: &str) -> Option<String> {
    let re = Regex::new(r"(?:^|[^\d.])(\d+\.\d+\.\d+)$").ok()?;
    re.captures(tag.trim()).map(|c| c[1].to_string())
}

/// GitHub Releases API fallback (User-Agent header is mandatory).
async fn fetch_latest_from_github() -> Option<String> {
    let client = http_client()?;
    let resp = client
        .get(GITHUB_LATEST_URL)
        .header(reqwest::header::USER_AGENT, "QuotaTray")
        .send()
        .await
        .ok()?;
    if !resp.status().is_success() {
        return None;
    }
    let v: serde_json::Value = resp.json().await.ok()?;
    let tag = v.get("tag_name")?.as_str()?;
    version_from_tag(tag)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::{AtomicUsize, Ordering};
    use std::sync::Arc;
    use tokio::sync::{mpsc, Notify};

    /// One process-lifetime state bundle for the two-lane check, so each test
    /// can drive the same gates/status/cache across calls or concurrent tasks.
    struct Harness {
        cache: LatestCache,
        local_gate: tokio::sync::Mutex<()>,
        network_gate: tokio::sync::Mutex<()>,
        status: RwLock<UpdateStatus>,
        last_probe: Mutex<Option<Instant>>,
    }

    impl Harness {
        fn new() -> Arc<Self> {
            Arc::new(Harness {
                cache: LatestCache::new(),
                local_gate: tokio::sync::Mutex::new(()),
                network_gate: tokio::sync::Mutex::new(()),
                status: RwLock::new(UpdateStatus::default()),
                last_probe: Mutex::new(None),
            })
        }

        async fn check<D, DF, F, FF>(
            self: &Arc<Self>,
            trigger: CheckTrigger,
            detect_local: D,
            fetch: F,
            tx: mpsc::UnboundedSender<UpdateStatus>,
        ) where
            D: FnOnce() -> DF,
            DF: Future<Output = Option<String>>,
            F: Fn() -> FF,
            FF: Future<Output = Option<String>>,
        {
            check_with(
                UpdateContext::for_test(
                    &self.cache,
                    &self.local_gate,
                    &self.network_gate,
                    &self.status,
                    &self.last_probe,
                ),
                trigger,
                detect_local,
                fetch,
                move |status| {
                    let _ = tx.send(status.clone());
                },
            )
            .await;
        }

        fn snapshot(&self) -> UpdateStatus {
            self.status.read().unwrap().clone()
        }
    }

    fn drain(rx: &mut mpsc::UnboundedReceiver<UpdateStatus>) -> Vec<UpdateStatus> {
        let mut out = Vec::new();
        while let Ok(status) = rx.try_recv() {
            out.push(status);
        }
        out
    }

    #[test]
    fn semver_reads_only_plain_three_part_versions() {
        assert_eq!(parse_semver("2.8.1"), Some((2, 8, 1)));
        assert!(parse_semver("2.8.1").unwrap() > parse_semver("2.8.0").unwrap());
        // A pre-release or a two-part version is not comparable: the badge stays
        // hidden rather than claiming an update is available.
        assert_eq!(parse_semver("2.8.1-rc1"), None);
        assert_eq!(parse_semver("2.9"), None);
    }

    #[test]
    fn the_first_changelog_heading_is_the_latest_version() {
        let text = "# Changelog

## 2.8.1 (2026-11-26)
- fixed

## 2.8.0 (2026-11-19)
";
        assert_eq!(latest_from_changelog_text(text).as_deref(), Some("2.8.1"));
        assert_eq!(latest_from_changelog_text("no headings here"), None);
        // A bracketed heading is the shape that would silently degrade to the
        // GitHub fallback on every launch.
        assert_eq!(latest_from_changelog_text("## [2.9.0]"), None);
        // A pre-release heading must not be truncated into a stable 2.9.0.
        assert_eq!(
            latest_from_changelog_text("## 2.9.0-rc1 (2026-11-30)"),
            None
        );
    }

    #[test]
    fn a_local_version_at_or_ahead_of_latest_is_not_an_update() {
        let ahead = verdict(Some("3.0.0".to_string()), Some("2.9.0".to_string()));
        assert!(!ahead.update_available && !ahead.check_failed);
        // Equal versions are the "just upgraded" case: the badge must go away.
        let level = verdict(Some("2.9.0".to_string()), Some("2.9.0".to_string()));
        assert!(!level.update_available && !level.check_failed);
        let behind = verdict(Some("2.8.0".to_string()), Some("2.9.0".to_string()));
        assert!(behind.update_available && !behind.check_failed);
        // An unreadable answer on either side hides the badge rather than
        // claiming an update (SPEC §17.3). No latest answer is the one case
        // that also reads as a failed check.
        let failed = verdict(Some("2.8.0".to_string()), None);
        assert!(!failed.update_available && failed.check_failed);
        assert!(!verdict(None, Some("2.9.0".to_string())).update_available);
    }

    /// The latest answer expires after six hours; the boundary is pinned here so
    /// a wrong constant or a flipped comparison cannot hide behind a green suite.
    #[test]
    fn the_latest_answer_expires_after_six_hours() {
        let at = Instant::now();
        let just_inside = at + LATEST_FRESH_FOR - Duration::from_secs(1);
        assert!(is_fresh(at, at));
        assert!(is_fresh(at, just_inside));
        assert!(!is_fresh(at, at + LATEST_FRESH_FOR));
        // A clock that moved backwards must not expire the answer; `checked_sub`
        // keeps this from panicking on a machine that booted under a second ago.
        let earlier = at.checked_sub(Duration::from_secs(1)).unwrap_or(at);
        assert!(is_fresh(at, earlier));
    }

    /// Requirement 3 of REVIEW-REPORT H2: the network answer is cached once per
    /// process. Passing a fresh `LatestCache` from `check_and_publish` would
    /// disable the cache without failing any other test.
    #[test]
    fn the_process_shares_one_latest_cache() {
        assert!(std::ptr::eq(latest_cache(), latest_cache()));
    }

    /// The regression REVIEW-REPORT H2 named: the local version must come from
    /// the probe on every call, so a CLI upgraded between two Refreshes shows up
    /// immediately, while the network answer keeps its six-hour cache.
    #[tokio::test]
    async fn a_cached_latest_answer_never_hides_a_newer_local_cli() {
        let h = Harness::new();
        let fetches = AtomicUsize::new(0);
        let fetch = || async {
            fetches.fetch_add(1, Ordering::SeqCst);
            Some("2.9.0".to_string())
        };
        let probes = AtomicUsize::new(0);
        let detect = || async {
            // The user upgrades the CLI between the two refreshes.
            let probe = probes.fetch_add(1, Ordering::SeqCst);
            let version = if probe == 0 { "2.8.0" } else { "2.9.0" };
            Some(version.to_string())
        };

        let (tx, mut rx) = mpsc::unbounded_channel();
        h.check(CheckTrigger::Passive, &detect, &fetch, tx.clone())
            .await;
        let before = h.snapshot();
        let events_before = drain(&mut rx);
        h.check(CheckTrigger::Passive, &detect, &fetch, tx).await;
        let after = h.snapshot();
        let events_after = drain(&mut rx);

        assert_eq!(
            fetches.load(Ordering::SeqCst),
            1,
            "latest is fetched once per cache window"
        );
        assert_eq!(
            probes.load(Ordering::SeqCst),
            2,
            "the local CLI is probed on every call"
        );
        assert_eq!(before.local_version.as_deref(), Some("2.8.0"));
        assert!(before.update_available);
        assert_eq!(after.local_version.as_deref(), Some("2.9.0"));
        assert_eq!(after.latest_version.as_deref(), Some("2.9.0"));
        assert!(!after.update_available);
        assert!(events_before
            .iter()
            .all(|s| !s.checking && s.local_version.is_some()));
        assert!(events_after
            .iter()
            .all(|s| !s.checking && s.local_version.is_some()));
    }

    /// Issue #84 finding 2: the local answer must be emitted while the network
    /// lane is still blocked, and the network answer must arrive later as a
    /// second snapshot rather than being joined to the first.
    #[tokio::test]
    async fn local_result_publishes_before_a_slow_network_answer() {
        let h = Harness::new();
        let (tx, mut rx) = mpsc::unbounded_channel();
        let release = Arc::new(Notify::new());
        let release_net = release.clone();
        let h_task = h.clone();
        let task = tokio::spawn(async move {
            h_task
                .check(
                    CheckTrigger::Manual,
                    || async { Some("2.9.0".to_string()) },
                    move || {
                        let release = release_net.clone();
                        async move {
                            release.notified().await;
                            Some("2.10.0".to_string())
                        }
                    },
                    tx,
                )
                .await;
        });

        let started = rx.recv().await.expect("checking snapshot");
        assert!(started.checking);
        assert!(started.local_version.is_none());

        let local = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("local snapshot before network")
            .expect("event");
        assert!(!local.checking);
        assert_eq!(local.local_version.as_deref(), Some("2.9.0"));
        assert_eq!(local.latest_version, None);
        assert!(!local.update_available, "no latest answer yet");
        assert!(
            tokio::time::timeout(Duration::from_millis(50), rx.recv())
                .await
                .is_err(),
            "nothing else is emitted while the network lane is blocked"
        );

        release.notify_one();
        let network = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("network snapshot")
            .expect("event");
        assert_eq!(network.local_version.as_deref(), Some("2.9.0"));
        assert_eq!(network.latest_version.as_deref(), Some("2.10.0"));
        assert!(network.update_available);
        assert!(!network.checking);
        task.await.expect("check task");
    }

    /// Issue #84 finding 3: a transient local failure must not blank a known
    /// version or drop its badge; a first-ever failure still reads Not detected.
    #[tokio::test]
    async fn a_failed_local_probe_keeps_the_last_good_version() {
        let h = Harness::new();
        let (tx, mut rx) = mpsc::unbounded_channel();
        h.check(
            CheckTrigger::Passive,
            || async { Some("2.9.0".to_string()) },
            || async { Some("2.10.0".to_string()) },
            tx,
        )
        .await;
        let first = h.snapshot();
        assert_eq!(first.local_version.as_deref(), Some("2.9.0"));
        assert!(first.update_available);
        drop(drain(&mut rx));

        let (tx, mut rx) = mpsc::unbounded_channel();
        h.check(
            CheckTrigger::Manual,
            || async { None },
            || async { panic!("latest is cached; no fetch expected") },
            tx,
        )
        .await;
        let second = h.snapshot();
        assert_eq!(second.local_version.as_deref(), Some("2.9.0"));
        assert_eq!(second.latest_version.as_deref(), Some("2.10.0"));
        assert!(second.update_available);
        assert!(!second.checking);
        let events = drain(&mut rx);
        assert!(events.iter().any(|s| s.checking));
        assert!(events.iter().all(|s| s.local_version.is_some()));
        assert!(events
            .iter()
            .all(|s| !s.checking || s.local_version.is_some()));
        assert!(!events.last().unwrap().checking);

        let fresh = Harness::new();
        let (tx, _rx) = mpsc::unbounded_channel();
        fresh
            .check(
                CheckTrigger::Passive,
                || async { None },
                || async { Some("2.10.0".to_string()) },
                tx,
            )
            .await;
        let never_seen = fresh.snapshot();
        assert_eq!(
            never_seen.local_version, None,
            "first failure is Not detected"
        );
        assert!(!never_seen.update_available);
        assert!(!never_seen.checking);
    }

    #[tokio::test]
    async fn a_network_failure_hides_the_badge_but_keeps_the_local_version() {
        let h = Harness::new();
        let (tx, _rx) = mpsc::unbounded_channel();
        h.check(
            CheckTrigger::Passive,
            || async { Some("2.9.0".to_string()) },
            || async { None },
            tx,
        )
        .await;
        let status = h.snapshot();
        assert_eq!(status.local_version.as_deref(), Some("2.9.0"));
        assert_eq!(status.latest_version, None);
        assert!(status.check_failed);
        assert!(!status.update_available);
        assert!(!status.checking);
    }

    /// Issue #84 finding 3: overlapping callers never queue; a blocked network
    /// lane must not block a fresh local probe, and the late network answer
    /// must merge with the newer local version instead of overwriting it.
    #[tokio::test]
    async fn a_blocked_network_fetch_does_not_block_a_new_local_probe() {
        let h = Harness::new();
        let (tx, mut rx) = mpsc::unbounded_channel();
        let fetches = Arc::new(AtomicUsize::new(0));
        let release = Arc::new(Notify::new());
        let started = Arc::new(Notify::new());
        let started_fetch = started.clone();
        let release_net = release.clone();
        let fetches_net = fetches.clone();
        let h_first = h.clone();
        let tx_first = tx.clone();
        let first = tokio::spawn(async move {
            h_first
                .check(
                    CheckTrigger::Passive,
                    || async { Some("2.9.0".to_string()) },
                    move || {
                        let started = started_fetch.clone();
                        let release = release_net.clone();
                        let fetches = fetches_net.clone();
                        async move {
                            fetches.fetch_add(1, Ordering::SeqCst);
                            started.notify_one();
                            release.notified().await;
                            Some("2.10.0".to_string())
                        }
                    },
                    tx_first,
                )
                .await;
        });

        let local_first = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("first local snapshot")
            .expect("event");
        assert_eq!(local_first.local_version.as_deref(), Some("2.9.0"));
        started.notified().await;
        assert_eq!(fetches.load(Ordering::SeqCst), 1);

        let h_second = h.clone();
        let tx_second = tx.clone();
        let second = tokio::spawn(async move {
            h_second
                .check(
                    CheckTrigger::Manual,
                    || async { Some("2.9.1".to_string()) },
                    || async { panic!("network gate is busy; no second fetch expected") },
                    tx_second,
                )
                .await;
        });
        let checking = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("manual checking snapshot")
            .expect("event");
        assert!(checking.checking);
        let local_second = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("second local snapshot")
            .expect("event");
        assert_eq!(local_second.local_version.as_deref(), Some("2.9.1"));
        assert!(!local_second.checking);
        assert_eq!(
            fetches.load(Ordering::SeqCst),
            1,
            "the second check did not fetch while the first was in flight"
        );
        second.await.expect("second check task");

        release.notify_one();
        let merged = tokio::time::timeout(Duration::from_secs(1), rx.recv())
            .await
            .expect("late network snapshot")
            .expect("event");
        assert_eq!(merged.local_version.as_deref(), Some("2.9.1"));
        assert_eq!(merged.latest_version.as_deref(), Some("2.10.0"));
        assert!(merged.update_available);
        first.await.expect("first check task");
        assert_eq!(h.snapshot().local_version.as_deref(), Some("2.9.1"));
    }

    #[tokio::test]
    async fn overlapping_local_probes_are_single_flight() {
        let h = Harness::new();
        let (tx_first, _rx_first) = mpsc::unbounded_channel();
        let (tx_second, mut rx_second) = mpsc::unbounded_channel();
        let probes = Arc::new(AtomicUsize::new(0));
        let release = Arc::new(Notify::new());
        let release_probe = release.clone();
        let probes_first = probes.clone();
        let h_first = h.clone();
        let first = tokio::spawn(async move {
            h_first
                .check(
                    CheckTrigger::Passive,
                    move || {
                        let probes = probes_first.clone();
                        let release = release_probe.clone();
                        async move {
                            probes.fetch_add(1, Ordering::SeqCst);
                            release.notified().await;
                            Some("2.9.0".to_string())
                        }
                    },
                    || async { Some("2.9.0".to_string()) },
                    tx_first,
                )
                .await;
        });
        // Let the first passive probe take its gate.
        tokio::time::timeout(Duration::from_secs(1), async {
            while probes.load(Ordering::SeqCst) == 0 {
                tokio::task::yield_now().await;
            }
        })
        .await
        .expect("first probe started");

        let h_second = h.clone();
        let probes_second = probes.clone();
        let second = tokio::spawn(async move {
            h_second
                .check(
                    CheckTrigger::Manual,
                    move || {
                        let probes = probes_second.clone();
                        async move {
                            probes.fetch_add(1, Ordering::SeqCst);
                            Some("9.9.9".to_string())
                        }
                    },
                    || async { Some("2.9.0".to_string()) },
                    tx_second,
                )
                .await;
        });
        let checking = tokio::time::timeout(Duration::from_secs(1), rx_second.recv())
            .await
            .expect("manual checking snapshot")
            .expect("event");
        assert!(checking.checking);
        second.await.expect("second check task");
        assert_eq!(
            probes.load(Ordering::SeqCst),
            1,
            "the second caller must not start another probe"
        );
        assert_eq!(h.snapshot().local_version, None);

        release.notify_one();
        first.await.expect("first check task");
        let done = h.snapshot();
        assert_eq!(done.local_version.as_deref(), Some("2.9.0"));
        assert!(!done.checking);
    }

    #[tokio::test]
    async fn a_failed_latest_fetch_is_not_cached() {
        let cache = LatestCache::new();
        let attempts = AtomicUsize::new(0);
        let fetch = || async {
            if attempts.fetch_add(1, Ordering::SeqCst) == 0 {
                None
            } else {
                Some("2.9.0".to_string())
            }
        };
        assert_eq!(cache.get_or_fetch(&fetch).await, None);
        assert_eq!(cache.get_or_fetch(&fetch).await.as_deref(), Some("2.9.0"));
    }

    #[test]
    fn github_tags_accept_bare_and_scoped_forms_but_not_pre_releases() {
        assert_eq!(version_from_tag("v2.9.0").as_deref(), Some("2.9.0"));
        assert_eq!(
            version_from_tag("@moonshot-ai/kimi-code@0.31.1").as_deref(),
            Some("0.31.1")
        );
        assert_eq!(version_from_tag("2.9.0-rc1"), None);
        assert_eq!(version_from_tag("2.9.0.1"), None);
    }

    /// issue #84 finding 1: the old 5 s budget could interrupt Kimi's native
    /// swap (its own smoke check alone allows 30 s). Keep enough headroom for
    /// hash + smoke check + rename retries + re-exec.
    #[test]
    fn the_probe_budget_covers_kimis_native_smoke_check() {
        assert_eq!(LOCAL_PROBE_TIMEOUT, Duration::from_secs(60));
    }

    #[test]
    fn passive_rechecks_are_throttled_to_once_per_thirty_seconds() {
        let at = Instant::now();
        assert!(recheck_due(None, at));
        assert!(!recheck_due(Some(at), at + Duration::from_secs(29)));
        assert!(recheck_due(Some(at), at + Duration::from_secs(30)));
        assert!(recheck_due(Some(at), at + Duration::from_secs(31)));
        // A clock that moved backwards must not turn a recheck into a storm.
        let earlier = at.checked_sub(Duration::from_secs(1)).unwrap_or(at);
        assert!(!recheck_due(Some(at), earlier));
    }

    #[tokio::test]
    async fn the_version_probe_reads_stdout_and_stderr() {
        let out =
            run_version_probe("cmd.exe", &["/C", "echo 2.11.1"], Duration::from_secs(5)).await;
        assert_eq!(out.as_deref(), Some("2.11.1"));
        let err = run_version_probe(
            "cmd.exe",
            &["/C", "echo 2.12.0 1>&2"],
            Duration::from_secs(5),
        )
        .await;
        assert_eq!(err.as_deref(), Some("2.12.0"));
    }

    /// A re-exec'd child or smoke-check grandchild can inherit the probe's
    /// stdout/stderr pipes. Timeout must terminate the *tree*, return quickly
    /// instead of waiting on those pipes, and leave no grandchild behind.
    #[tokio::test]
    async fn a_timed_out_probe_kills_the_process_tree_and_its_inherited_pipes() {
        use std::fs;
        let stamp = format!(
            "{}-{}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_nanos()
        );
        let dir = std::env::temp_dir().join(format!("quota-tray-probe-{stamp}"));
        fs::create_dir_all(&dir).expect("temp dir");
        let marker = dir.join("grandchild.txt");
        let bat = dir.join("tree.cmd");
        let script = format!(
            "@echo off\r\npushd \"{}\"\r\nstart \"\" /b cmd /c \"ping -n 3 127.0.0.1 >nul & echo alive>grandchild.txt\"\r\nping -n 30 127.0.0.1 >nul\r\n",
            dir.display()
        );
        fs::write(&bat, script).expect("write test batch");
        let bat_arg = bat.to_str().expect("batch path is UTF-8");
        let started = Instant::now();
        let result =
            run_version_probe("cmd.exe", &["/C", bat_arg], Duration::from_millis(350)).await;
        let elapsed = started.elapsed();
        assert!(result.is_none());
        assert!(
            elapsed < Duration::from_secs(5),
            "probe waited on an inherited pipe: {elapsed:?}"
        );
        tokio::time::sleep(Duration::from_millis(2300)).await;
        assert!(
            !marker.exists(),
            "the grandchild survived the probe timeout and wrote its marker"
        );
        let _ = fs::remove_dir_all(&dir);
    }
}
