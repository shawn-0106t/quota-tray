// Quota Tray's own version check — CHECK ONLY (PLAN §5.4).
//
// Asks the GitHub API for the latest published release of this project and
// compares it with the version this build was compiled from. It never
// downloads, writes, or runs anything: the app ships as one portable exe, so
// an update is a download the user performs, and the settings sheet's job is
// to say whether one exists and to open the release page.
//
// Why not `tauri-plugin-updater`: on Windows its install path only executes an
// MSI or NSIS bundle (`plugins-workspace/plugins/updater/src/updater.rs`,
// `install_inner`) and this project deliberately builds none
// (`bundle.targets = []`, PLAN §8 P5). There is no installer for it to run, and
// a RAW exe handed to it would simply be launched from a temp directory — a
// second, unchanged instance — so the plugin cannot update this app.
//
// Two unrelated version checks live side by side and must not be merged:
// `update.rs` asks whether the Kimi Code CLI is current, this module asks
// whether Quota Tray itself is (AGENTS.md).

use crate::update::{http_client, parse_semver};
use serde::Serialize;

/// Latest *published* release. Drafts are invisible to this endpoint by
/// definition, which is exactly the release flow's gate: a tag produces a
/// draft, and nothing is offered here until a human publishes it.
const LATEST_RELEASE_API: &str =
    "https://api.github.com/repos/shawn-0106t/quota-tray/releases/latest";

/// The project's own Releases page — not `RELEASES_URL` in `lib.rs`, which is
/// the Kimi Code CLI's.
pub const RELEASES_URL: &str = "https://github.com/shawn-0106t/quota-tray/releases";

/// What the settings sheet draws. `current` comes from the build itself, so the
/// row still reads correctly when the check fails.
#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AppUpdateStatus {
    pub current: String,
    pub latest: Option<String>,
    pub update_available: bool,
    /// The check itself failed (no answer, or a tag we cannot read). Not a
    /// fault of the app: nothing needs the user's attention beyond a retry.
    pub check_failed: bool,
    /// Whether an answer exists at all. `latest: None` alone cannot carry this:
    /// it is also what an unanswered check looks like, and the sheet must not
    /// print "Up to date" for a question nobody asked.
    pub checked: bool,
}

/// The running build's version. Compile-time, so no `AppHandle` is needed and
/// the comparison is testable without an app; `tauri.conf.json` is kept in step
/// by `scripts/release/check_versions.py`.
pub fn current_version() -> &'static str {
    env!("CARGO_PKG_VERSION")
}

impl AppUpdateStatus {
    /// "Not checked yet": the sheet shows the version with no verdict.
    pub fn unchecked() -> Self {
        AppUpdateStatus {
            current: current_version().to_string(),
            latest: None,
            update_available: false,
            check_failed: false,
            checked: false,
        }
    }
}

impl Default for AppUpdateStatus {
    fn default() -> Self {
        Self::unchecked()
    }
}

pub async fn check() -> AppUpdateStatus {
    resolve(current_version(), fetch_latest_tag().await.as_deref())
}

/// The verdict, kept pure so the network path stays a wrapper around it.
fn resolve(current: &str, tag: Option<&str>) -> AppUpdateStatus {
    let latest = tag.and_then(parse_tag);
    let update_available = match (&latest, parse_semver(current)) {
        (Some(latest), Some(local)) => parse_semver(latest).is_some_and(|v| v > local),
        _ => false,
    };
    AppUpdateStatus {
        current: current.to_string(),
        // Both "no answer" and "an unreadable tag" land here, and both mean the
        // same thing to the user: no version to offer, retry later.
        check_failed: latest.is_none(),
        latest,
        update_available,
        checked: true,
    }
}

/// `v1.0.4` -> `1.0.4`. The release process only ever cuts plain `vX.Y.Z` tags,
/// so anything else (a pre-release, a branch name) is reported as a failed
/// check instead of being guessed at — offering a beta as a stable release would
/// be worse than offering nothing.
fn parse_tag(tag: &str) -> Option<String> {
    let trimmed = tag.trim();
    let bare = trimmed
        .strip_prefix('v')
        .or_else(|| trimmed.strip_prefix('V'))
        .unwrap_or(trimmed);
    parse_semver(bare).map(|_| bare.to_string())
}

async fn fetch_latest_tag() -> Option<String> {
    let client = http_client()?;
    let resp = client
        .get(LATEST_RELEASE_API)
        // Mandatory for the GitHub API; identification only, nothing about the
        // user or this machine goes into it (SECURITY.md).
        .header(reqwest::header::USER_AGENT, "QuotaTray")
        .header(reqwest::header::ACCEPT, "application/vnd.github+json")
        .send()
        .await
        .ok()?;
    if !resp.status().is_success() {
        return None;
    }
    let payload: serde_json::Value = resp.json().await.ok()?;
    tag_from_payload(&payload)
}

fn tag_from_payload(payload: &serde_json::Value) -> Option<String> {
    Some(payload.get("tag_name")?.as_str()?.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A real (trimmed) `/releases/latest` answer, so the parser is asserted
    /// against the shape GitHub actually sends rather than a happy-path guess.
    const RELEASE: &str = include_str!("../tests/fixtures/gh-release.json");

    #[test]
    fn the_tag_comes_from_tag_name() {
        let payload: serde_json::Value = serde_json::from_str(RELEASE).unwrap();
        assert_eq!(tag_from_payload(&payload).as_deref(), Some("v1.0.5"));
    }

    #[test]
    fn a_payload_without_a_readable_tag_yields_nothing() {
        for body in ["{}", r#"{"tag_name": 5}"#, r#"{"tag_name": null}"#] {
            let payload: serde_json::Value = serde_json::from_str(body).unwrap();
            assert_eq!(tag_from_payload(&payload), None, "body: {body}");
        }
    }

    #[test]
    fn tags_are_read_only_as_a_plain_release_version() {
        assert_eq!(parse_tag("v1.0.4").as_deref(), Some("1.0.4"));
        assert_eq!(parse_tag("1.0.4").as_deref(), Some("1.0.4"));
        assert_eq!(parse_tag(" v1.2.3 ").as_deref(), Some("1.2.3"));
        // Pre-releases and non-versions are not offered as an update.
        assert_eq!(parse_tag("v1.1.0-beta.1"), None);
        assert_eq!(parse_tag("v1.0"), None);
        assert_eq!(parse_tag("nightly"), None);
    }

    #[test]
    fn only_a_strictly_newer_release_is_an_update() {
        let newer = resolve("1.0.4", Some("v1.0.5"));
        assert!(newer.update_available);
        assert!(!newer.check_failed);
        assert_eq!(newer.latest.as_deref(), Some("1.0.5"));

        // Re-published or older: nothing to do, and NOT a failure.
        let same = resolve("1.0.5", Some("v1.0.5"));
        assert!(!same.update_available && !same.check_failed);
        let older = resolve("1.0.5", Some("v1.0.4"));
        assert!(!older.update_available && !older.check_failed);
    }

    #[test]
    fn an_unanswered_or_unreadable_check_keeps_the_version_and_reports_failure() {
        for tag in [None, Some("garbage")] {
            let status = resolve("1.0.4", tag);
            assert!(status.check_failed, "tag: {tag:?}");
            assert_eq!(status.latest, None);
            assert!(!status.update_available);
            // The row still reads correctly: it comes from the build.
            assert_eq!(status.current, "1.0.4");
        }
    }

    #[test]
    fn the_untouched_state_shows_the_build_version_without_a_verdict() {
        let status = AppUpdateStatus::unchecked();
        assert_eq!(status.current, env!("CARGO_PKG_VERSION"));
        assert!(!status.update_available && !status.check_failed && status.latest.is_none());
        // `checked` is what stops the sheet from printing "Up to date." for a
        // question nobody asked: both an unanswered check and a failed one have
        // `latest: None`.
        assert!(!status.checked);
        assert!(resolve("1.0.4", None).checked);
        assert!(resolve("1.0.4", Some("v1.0.5")).checked);
    }
}
