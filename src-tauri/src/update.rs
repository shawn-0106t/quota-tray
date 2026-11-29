// CLI version check, 1:1 port of UpdateService (SPEC section 17):
// local `kimi --version` (5s timeout, kill) -> docs changelog (Range 0-4095)
// -> GitHub Releases API fallback. All failures degrade silently.

use regex::Regex;
use reqwest::Client;
use serde::Serialize;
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
    let local = detect_local_version().await;
    let latest = fetch_latest_from_changelog().await;
    let latest = match latest {
        Some(v) => Some(v),
        None => fetch_latest_from_github().await,
    };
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

/// The check behind the `Update` badge, cached for six hours.
///
/// `check()` itself runs the CLI, fetches a third-party changelog page and, on
/// failure, falls back to the GitHub API. The panel used to do all of that on
/// every manual Refresh and at every launch, against the same anonymous 60/hour
/// budget the app's own check is careful about. The badge only changes when a
/// release is cut, so an answer is reused; a failure is not cached, so the next
/// refresh retries.
pub async fn check_cached() -> UpdateStatus {
    static CACHE: Mutex<Option<(Instant, UpdateStatus)>> = Mutex::new(None);
    const FRESH_FOR: Duration = Duration::from_secs(6 * 60 * 60);
    let cached = {
        let guard = CACHE.lock().unwrap_or_else(|e| e.into_inner());
        guard
            .as_ref()
            .filter(|(at, _)| at.elapsed() < FRESH_FOR)
            .map(|(_, status)| status.clone())
    };
    if let Some(status) = cached {
        return status;
    }
    let status = check().await;
    if !status.check_failed {
        *CACHE.lock().unwrap_or_else(|e| e.into_inner()) = Some((Instant::now(), status.clone()));
    }
    status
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
