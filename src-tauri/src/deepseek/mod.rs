// DeepSeek backend (PLAN §5.2 / §6): official balance, console usage, official
// display names and an atomic last-good cache. This stops at the IPC boundary —
// the panel pane renders it; the thresholds live in the frontend (PLAN §5.2).

pub mod client;
pub mod credentials;
pub mod parse;

use crate::settings;
use chrono::{DateTime, Local};
use serde::{Deserialize, Serialize};
use std::path::Path;

const CACHE_FILE: &str = "deepseek-cache.json";

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct BalanceInfo {
    pub is_available: bool,
    pub currency: String,
    pub total: f64,
    pub granted: f64,
    pub topped_up: f64,
}

impl Default for BalanceInfo {
    fn default() -> Self {
        BalanceInfo {
            is_available: false,
            currency: "CNY".to_string(),
            total: 0.0,
            granted: 0.0,
            topped_up: 0.0,
        }
    }
}

#[derive(Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
pub struct ModelUsage {
    pub model: String,
    pub display_name: String,
    pub month_tokens: i64,
    pub month_requests: i64,
    pub month_cost: f64,
    /// 0-100; null when the model has no prompt tokens at all.
    pub cache_hit_rate: Option<f64>,
    pub today_tokens: i64,
    pub today_cost: f64,
}

#[derive(Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
pub struct UsageInfo {
    pub month_tokens: i64,
    pub month_requests: i64,
    pub month_cost: f64,
    pub cache_hit_rate: Option<f64>,
    pub today_tokens: i64,
    pub today_cost: f64,
    /// PLAN §6.4 layer 4: every aggregate is zero while the raw month body still
    /// carries model values, so the response shape may have moved under the
    /// parser. The pane says so instead of drawing a quiet month; the numbers
    /// themselves are never changed by this flag.
    pub usage_suspect: bool,
    /// Models worth rendering, already filtered and capped by `visible_models`
    /// at the end of `fetch_diag` — the pane draws this list as-is.
    pub by_model: Vec<ModelUsage>,
}

impl UsageInfo {
    /// Cards worth rendering (PLAN §5.2): the console sends all-zero placeholder
    /// rows, and the pane shows at most four models by month cost. Stable order,
    /// so equal-cost rows keep the response order. `fetch_diag` applies this to
    /// the payload it returns, so callers render `by_model` without re-filtering.
    pub fn visible_models(&self) -> Vec<&ModelUsage> {
        let mut list: Vec<&ModelUsage> = self
            .by_model
            .iter()
            .filter(|m| {
                m.month_tokens > 0
                    || m.month_requests > 0
                    || m.month_cost > 0.0
                    || m.today_tokens > 0
                    || m.today_cost > 0.0
            })
            .collect();
        list.sort_by(|a, b| {
            b.month_cost
                .partial_cmp(&a.month_cost)
                .unwrap_or(std::cmp::Ordering::Equal)
        });
        list.truncate(4);
        list
    }
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct DeepseekResult {
    pub balance: Option<BalanceInfo>,
    pub usage: Option<UsageInfo>,
    /// Balance and usage fail independently: one dead endpoint must not blank
    /// the other half of the pane (PLAN §5.2).
    pub balance_error: Option<String>,
    pub usage_error: Option<String>,
    pub fetched_at: DateTime<Local>,
}

impl Default for DeepseekResult {
    fn default() -> Self {
        DeepseekResult {
            balance: None,
            usage: None,
            balance_error: None,
            usage_error: None,
            fetched_at: Local::now(),
        }
    }
}

/// Which halves were actually carried over from the last-good payload.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Refilled {
    pub balance: bool,
    pub usage: bool,
}

/// Wire codes the frontend matches on (`src/main.ts`). Pinned by a test here
/// and cross-checked against the frontend copy by `scripts/check_docs.py`, so a
/// rename cannot silently reclassify a configuration state as a failure.
pub(crate) const NO_API_KEY: &str = "no-api-key";
pub(crate) const NO_USER_TOKEN: &str = "no-user-token";

impl DeepseekResult {
    pub fn has_error(&self) -> bool {
        self.balance_error.is_some() || self.usage_error.is_some()
    }

    /// An error the user cannot fix by editing settings: a real fetch failure.
    /// `no-api-key` / `no-user-token` mean "not configured", which must not
    /// paint "(fetch failed)" forever or retry every 30 s (PLAN §5.3).
    pub fn is_failure(&self) -> bool {
        let failed = |e: &Option<String>| e.as_deref().is_some_and(|s| s != NO_API_KEY);
        let failed_token = |e: &Option<String>| e.as_deref().is_some_and(|s| s != NO_USER_TOKEN);
        failed(&self.balance_error) || failed_token(&self.usage_error)
    }

    /// Keep the last-known-good half on failure (PLAN §5.3): the status line
    /// reports the failure, the numbers stay put. Returns which halves were
    /// actually carried (a half absent on both sides is not a refill) so the
    /// caller can keep a carried usage half out of the cache: its `today`
    /// under a fresh stamp would paint yesterday's numbers on the next cold
    /// start.
    ///
    /// A half whose own error is "not configured" (`no-api-key` /
    /// `no-user-token`) is never refilled: drawing last-good numbers under
    /// "Not configured" is exactly the state PLAN §5.3 says must stay `--`.
    pub fn fill_missing_from(&mut self, last: &DeepseekResult) -> Refilled {
        // Read before the refill: a half absent on both sides says nothing
        // about the fetch, so "nothing fresh" still means this payload
        // describes the last-good fetch.
        let fresh = self.balance.is_some() || self.usage.is_some();
        let balance_blocked = self.balance_error.as_deref() == Some(NO_API_KEY);
        let usage_blocked = self.usage_error.as_deref() == Some(NO_USER_TOKEN);
        let mut refilled = Refilled::default();
        if self.balance.is_none() && !balance_blocked && last.balance.is_some() {
            self.balance = last.balance.clone();
            refilled.balance = true;
        }
        if self.usage.is_none() && !usage_blocked && last.usage.is_some() {
            self.usage = last.usage.clone();
            refilled.usage = true;
        }
        // Nothing fresh arrived, so this result still describes the last good
        // fetch and must not claim a new timestamp; the caller skips the cache
        // when the usage half was carried over (`!refilled.usage`), while a
        // balance-only result may still cache (PLAN §3.1's cross-session rule
        // depends on this staying put).
        if !fresh {
            self.fetched_at = last.fetched_at;
        }
        refilled
    }
}

/// Diagnostics for `--test-deepseek --verbose` (PLAN §6.1). A no-op unless the
/// flag is set, and it never receives a token or an API key.
#[derive(Default)]
pub struct Diag {
    pub enabled: bool,
    pub lines: Vec<String>,
}

impl Diag {
    pub fn log(&mut self, line: impl Into<String>) {
        if self.enabled {
            self.lines.push(line.into());
        }
    }
}

/// Fetch once. `--test-deepseek` prints the JSON form of this.
pub async fn fetch() -> DeepseekResult {
    fetch_diag(false).await.0
}

/// Same fetch, plus the verbose trail when `verbose` is set.
pub async fn fetch_diag(verbose: bool) -> (DeepseekResult, Vec<String>) {
    let mut diag = Diag {
        enabled: verbose,
        lines: Vec::new(),
    };
    let creds = credentials::load();
    diag.log(format!("credential source: {}", creds.source.as_str()));

    let mut result = DeepseekResult::default();

    match creds.api_key.as_deref() {
        None => result.balance_error = Some(NO_API_KEY.to_string()),
        Some(api_key) => match client::fetch_balance(api_key).await {
            Ok(balance) => result.balance = Some(balance),
            Err(error) => result.balance_error = Some(error),
        },
    }

    match creds.user_token.as_deref() {
        None => result.usage_error = Some(NO_USER_TOKEN.to_string()),
        Some(token) => match client::fetch_usage(token, &mut diag).await {
            Ok(usage) => result.usage = Some(usage),
            Err(error) => result.usage_error = Some(error),
        },
    }

    if let Some(usage) = result.usage.as_mut() {
        client::apply_display_names(usage, creds.api_key.as_deref(), &mut diag).await;
        // The pane renders `visible_models` only, so filter once here: the IPC
        // payload, the `deepseek-updated` event and the cache then carry
        // exactly what is drawn, and no second filter can drift from this one
        // (PLAN §5.2). The verbose trail above already logged every row.
        let visible: Vec<ModelUsage> = usage.visible_models().into_iter().cloned().collect();
        usage.by_model = visible;
    }

    (result, diag.lines)
}

/// Does an account own these numbers? The cache is account state, and a fetch
/// that started before `Clear` still holds the credential that was removed, so
/// it would write the old numbers back on its way out — under a fresh
/// timestamp, and the next launch paints them for the ~2 s before the first
/// fetch lands, which is what L3 deletes the file to prevent (review major 2).
/// A half-configured account still owns its numbers.
fn cache_is_owned(creds: &credentials::Credentials) -> bool {
    creds.api_key.is_some() || creds.user_token.is_some()
}

/// Last successful payload, so the pane has numbers before the first poll
/// lands. Historical error strings are dropped: a stale failure must not show
/// up as "update failed" on a cold start.
pub fn load_cache() -> Option<DeepseekResult> {
    load_cache_if(&settings::config_dir(), &credentials::load())
}

/// The writer's rule, from the reading side: a payload on disk belongs to an
/// account, and `Clear`'s delete can fail (an AV scanner holding the file open)
/// — without this check that file would be repainted at every launch and
/// nothing would ever overwrite it (review minor 3). `dir` and `creds` are
/// parameters so a test can prove both branches against a temp directory.
fn load_cache_if(dir: &Path, creds: &credentials::Credentials) -> Option<DeepseekResult> {
    if !cache_is_owned(creds) {
        return None;
    }
    let text = std::fs::read_to_string(dir.join(CACHE_FILE)).ok()?;
    let mut result: DeepseekResult = serde_json::from_str(&text).ok()?;
    result.balance_error = None;
    result.usage_error = None;
    Some(result)
}

/// Atomic write (temp + rename); a failure keeps the previous file (PLAN §5.2),
/// and `cache_is_owned` decides whether there is an account to write for.
pub fn save_cache(result: &DeepseekResult) {
    save_cache_if(result, &credentials::load(), &settings::config_dir());
}

/// The credential and the directory are parameters so a test can prove the gate
/// without writing to the user's real cache.
fn save_cache_if(result: &DeepseekResult, creds: &credentials::Credentials, dir: &Path) {
    if !cache_is_owned(creds) {
        return;
    }
    let Ok(json) = serde_json::to_string(result) else {
        return;
    };
    let _ = settings::write_atomic(&dir.join(CACHE_FILE), &json);
}

/// Delete the cached payload. `Clear` calls this with the credential wipe: the
/// numbers on disk belong to the account that was just removed, and a restart
/// paints them for the ~2 s before the first fetch lands (REVIEW-REPORT L3). A
/// missing file is not an error.
pub fn clear_cache() {
    let dir = settings::config_dir();
    // Up to v1.0.5 the writer used this fixed name and left it behind on a
    // failed rename; no build will ever write it again, so `Clear` is its only
    // chance to disappear.
    let _ = std::fs::remove_file(dir.join(format!("{CACHE_FILE}.tmp")));
    let _ = std::fs::remove_file(dir.join(CACHE_FILE));
    // Since v1.0.6 the atomic writer names its temp per process, so an orphan
    // from a killed run has no fixed name to delete: sweep the siblings this
    // file's writes could have left behind. Clear is user-triggered and rare,
    // which is what makes deleting another process's in-flight temp acceptable.
    let prefix = format!("{CACHE_FILE}.tmp-");
    if let Ok(entries) = std::fs::read_dir(&dir) {
        for entry in entries.flatten() {
            if entry.file_name().to_string_lossy().starts_with(&prefix) {
                let _ = std::fs::remove_file(entry.path());
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    // The frontend matches these exact strings (`src/main.ts`). check_docs.py
    // cross-checks the frontend copy, so this pins the Rust side of the
    // contract: a rename here cannot silently turn "not configured" into
    // "fetch failed" and start the 30 s retry loop.
    #[test]
    fn the_unconfigured_wire_codes_are_pinned() {
        assert_eq!(NO_API_KEY, "no-api-key");
        assert_eq!(NO_USER_TOKEN, "no-user-token");
    }

    fn good(at: DateTime<Local>) -> DeepseekResult {
        DeepseekResult {
            balance: Some(BalanceInfo::default()),
            usage: Some(UsageInfo::default()),
            balance_error: None,
            usage_error: None,
            fetched_at: at,
        }
    }

    fn creds(api_key: Option<&str>, user_token: Option<&str>) -> credentials::Credentials {
        credentials::Credentials {
            api_key: api_key.map(str::to_string),
            user_token: user_token.map(str::to_string),
            source: credentials::Source::File,
            env: false,
            api_key_unreadable: false,
            user_token_unreadable: false,
        }
    }

    #[test]
    fn a_total_failure_keeps_the_last_good_timestamp() {
        let earlier = Local::now() - chrono::Duration::hours(6);
        let mut failed = DeepseekResult::default(); // stamps `now`
        let refilled = failed.fill_missing_from(&good(earlier));
        assert!(
            refilled.balance && refilled.usage,
            "both halves came from the last-good payload"
        );
        assert!(
            failed.balance.is_some(),
            "the last-good half is carried over"
        );
        assert_eq!(
            failed.fetched_at, earlier,
            "nothing was fetched, so the timestamp must not move"
        );
    }

    #[test]
    fn a_partial_success_keeps_its_own_timestamp() {
        let earlier = Local::now() - chrono::Duration::hours(6);
        let mut partial = DeepseekResult {
            // A fresh balance with a dead usage endpoint.
            balance: Some(BalanceInfo::default()),
            ..Default::default()
        };
        let refilled = partial.fill_missing_from(&good(earlier));
        assert!(
            refilled.usage && !refilled.balance,
            "the usage half was carried, so the mixed payload must not be cached"
        );
        assert_ne!(partial.fetched_at, earlier, "one half really is new");
    }

    /// The cache rule is per half: a fresh usage half with a carried balance
    /// carries no stale `today`, so the payload may still be cached.
    #[test]
    fn a_fresh_usage_half_carries_no_stale_today() {
        let earlier = Local::now() - chrono::Duration::hours(6);
        let mut partial = DeepseekResult {
            usage: Some(UsageInfo::default()),
            ..Default::default()
        };
        let refilled = partial.fill_missing_from(&good(earlier));
        assert!(
            refilled.balance && !refilled.usage,
            "only the balance was carried; the usage half is this fetch's own"
        );
        assert_ne!(partial.fetched_at, earlier);
    }

    /// A half that is merely unconfigured must stay empty when the other half
    /// fails: refilling it drew last-good numbers under "Not configured".
    #[test]
    fn an_unconfigured_half_is_not_refilled() {
        let earlier = Local::now() - chrono::Duration::hours(6);
        let mut r = DeepseekResult {
            balance_error: Some("no-api-key".to_string()),
            usage_error: Some("network-error".to_string()),
            ..Default::default()
        };
        let refilled = r.fill_missing_from(&good(earlier));
        assert!(
            r.balance.is_none(),
            "no-api-key must not show a stale balance"
        );
        assert!(refilled.usage && !refilled.balance);
        assert!(r.usage.is_some());
    }

    /// REVIEW major 2: `Clear` deletes the cache, but a fetch that started
    /// before it still holds the removed credential and used to rebuild the file
    /// on its way out — under a fresh timestamp, so the next launch painted the
    /// cleared account. The write asks whether a credential exists *now*.
    #[test]
    fn a_cleared_account_cannot_write_its_cache_back() {
        let dir = std::env::temp_dir().join(format!("quota-tray-cache-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let path = dir.join(CACHE_FILE);
        let result = good(Local::now());

        save_cache_if(&result, &creds(None, None), &dir);
        assert!(!path.exists(), "no credential, no cache");

        // Half-configured accounts still own their numbers: a missing API key
        // only blanks the balance, and the usage half is real.
        save_cache_if(&result, &creds(None, Some("token")), &dir);
        assert!(path.exists(), "a configured account caches");
        let back = load_cache_if(&dir, &creds(None, Some("token"))).expect("and reads it back");
        assert_eq!(back.fetched_at, result.fetched_at);
        assert!(cache_is_owned(&creds(Some("key"), None)));
        let _ = std::fs::remove_dir_all(&dir);
    }

    /// The read side of the same rule (review minor 3): a cache file whose
    /// `Clear` could not delete must not be painted for an account that is gone.
    #[test]
    fn a_cache_left_on_disk_is_not_read_without_an_account() {
        let dir = std::env::temp_dir().join(format!("quota-tray-read-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let result = good(Local::now());
        save_cache_if(&result, &creds(None, Some("token")), &dir);

        assert!(load_cache_if(&dir, &creds(None, None)).is_none());
        let back = load_cache_if(&dir, &creds(None, Some("token"))).expect("the owner reads it");
        assert_eq!(back.fetched_at, result.fetched_at);
        let _ = std::fs::remove_dir_all(&dir);
    }
}
