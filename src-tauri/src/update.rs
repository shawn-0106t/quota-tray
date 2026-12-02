// CLI version check, 1:1 port of UpdateService (SPEC section 17):
// local `kimi --version` (5s timeout, kill) -> docs changelog (Range 0-4095)
// -> GitHub Releases API fallback. All failures degrade silently.

use regex::Regex;
use reqwest::Client;
use serde::Serialize;
use std::future::Future;
use std::process::Stdio;
use std::sync::{Mutex, OnceLock};
use std::time::{Duration, Instant};

const CHANGELOG_URL: &str = "https://moonshotai.github.io/kimi-code/en/release-notes/changelog.md";
const GITHUB_LATEST_URL: &str = "https://api.github.com/repos/MoonshotAI/kimi-code/releases/latest";

#[derive(Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateStatus {
    pub local_version: Option<String>,
    pub latest_version: Option<String>,
    pub update_available: bool,
    pub check_failed: bool,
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
    let update_available = match (&latest, &local) {
        (Some(l), Some(c)) => match (parse_semver(l), parse_semver(c)) {
            (Some(lv), Some(cv)) => lv > cv,
            _ => false,
        },
        _ => false,
    };
    UpdateStatus {
        local_version: local,
        check_failed: latest.is_none(),
        latest_version: latest,
        update_available,
    }
}

/// Changelog first, GitHub Releases API as the fallback.
async fn fetch_latest() -> Option<String> {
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

/// The check behind the `Update` badge: a fresh local probe joined with the
/// six-hour cached network answer.
///
/// The panel used to cache the whole status — including `local_version` — so a
/// CLI upgraded between two Refreshes kept reading its old version, and kept its
/// `Update` badge, for up to six hours. Only the published latest version is
/// cached now; `kimi --version` costs one process with a 5 s timeout and runs
/// beside the network round trip rather than after it. A cache hit is therefore
/// not free: it still waits for the probe.
pub async fn check_cached() -> UpdateStatus {
    check_cached_with(latest_cache(), detect_local_version, fetch_latest).await
}

/// The process-wide cache behind `check_cached`. A named accessor, not a
/// `static` inline in the call, so a test can pin that every call shares one
/// instance: handing `check_cached_with` a fresh `LatestCache` would silently
/// disable the cache.
fn latest_cache() -> &'static LatestCache {
    static CACHE: LatestCache = LatestCache::new();
    &CACHE
}

/// The one composition point, split from `check_cached` so a test can drive both
/// halves and prove the cache holds the network answer alone.
async fn check_cached_with<Detect, DetectFut, Fetch, FetchFut>(
    cache: &LatestCache,
    detect_local: Detect,
    fetch: Fetch,
) -> UpdateStatus
where
    Detect: Fn() -> DetectFut,
    DetectFut: Future<Output = Option<String>>,
    Fetch: Fn() -> FetchFut,
    FetchFut: Future<Output = Option<String>>,
{
    let (local, latest) = tokio::join!(detect_local(), cache.get_or_fetch(fetch));
    verdict(local, latest)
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

/// `kimi --version`, 5000ms timeout then kill; first \d+\.\d+\.\d+ in stdout+stderr.
async fn detect_local_version() -> Option<String> {
    const CREATE_NO_WINDOW: u32 = 0x08000000;
    let child = tokio::process::Command::new("kimi")
        .arg("--version")
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .creation_flags(CREATE_NO_WINDOW)
        .kill_on_drop(true)
        .spawn()
        .ok()?;
    let out = tokio::time::timeout(Duration::from_millis(5000), child.wait_with_output())
        .await
        .ok()?
        .ok()?;
    let mut text = String::from_utf8_lossy(&out.stdout).into_owned();
    text.push_str(&String::from_utf8_lossy(&out.stderr));
    let re = Regex::new(r"\d+\.\d+\.\d+").ok()?;
    re.find(&text).map(|m| m.as_str().to_string())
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
    /// process. Passing a fresh `LatestCache` from `check_cached` would disable
    /// the cache without failing any other test.
    #[test]
    fn the_process_shares_one_latest_cache() {
        assert!(std::ptr::eq(latest_cache(), latest_cache()));
    }

    /// The regression REVIEW-REPORT H2 named: the local version must come from
    /// the probe on every call, so a CLI upgraded between two Refreshes shows up
    /// immediately, while the network answer keeps its six-hour cache.
    #[tokio::test]
    async fn a_cached_latest_answer_never_hides_a_newer_local_cli() {
        let cache = LatestCache::new();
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

        let before = check_cached_with(&cache, &detect, &fetch).await;
        let after = check_cached_with(&cache, &detect, &fetch).await;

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
}
