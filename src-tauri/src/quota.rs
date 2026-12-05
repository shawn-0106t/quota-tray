// Quota fetch + defensive parsing, 1:1 port of QuotaService (SPEC section 16).
// Traps honored here:
//  - server JSON numbers are modeled as strings, numeric fallback tolerated
//  - Extra Usage amountLeft unit is 1e-8 yuan -> cents = (raw + 500000) / 1000000
//  - isEnabled == false must be reported as NotActivated (KimiCodeBar v1.1.1 bug)

use chrono::{DateTime, Local};
use reqwest::Client;
use serde::Serialize;
use serde_json::Value;
use std::sync::OnceLock;
use std::time::Duration;

use crate::credentials;

const USAGES_URL: &str = "https://api.kimi.com/coding/v1/usages";

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct QuotaSegment {
    pub percent: f64,
    pub reset_at: Option<DateTime<Local>>,
}

#[derive(Clone, Copy, Serialize, PartialEq, Eq)]
pub enum ExtraState {
    NotActivated,
    NoData,
    Ready,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ExtraInfo {
    pub state: ExtraState,
    pub balance_cents: Option<i64>,
    pub monthly_enabled: bool,
    pub monthly_used_cents: Option<i64>,
    pub monthly_limit_cents: Option<i64>,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct QuotaResult {
    pub five_hour: Option<QuotaSegment>,
    pub week: Option<QuotaSegment>,
    pub extra: Option<ExtraInfo>,
    pub fetched_at: DateTime<Local>,
    pub error: Option<String>,
}

impl QuotaResult {
    fn failed(kind: &str) -> Self {
        QuotaResult {
            five_hour: None,
            week: None,
            extra: None,
            fetched_at: Local::now(),
            error: Some(kind.to_string()),
        }
    }

    /// Is this a *failure* (retry in 30 s, red status) rather than a state the
    /// user has to fix (`no-token`)? Conflating the two paints "(fetch failed)"
    /// on a provider that was simply never configured, and re-polls it every
    /// 30 seconds forever (PLAN §5.3).
    pub fn is_failure(&self) -> bool {
        self.error.as_deref().is_some_and(|e| e != "no-token")
    }

    /// On failure keep last-known-good data: fill null fields from `last`
    /// (SPEC 16.5 step 2; the UI only shows the failure hint in the status line).
    pub fn fill_missing_from(&mut self, last: &QuotaResult) {
        let mut refilled = 0;
        if self.five_hour.is_none() {
            self.five_hour = last.five_hour.clone();
            refilled += 1;
        }
        if self.week.is_none() {
            self.week = last.week.clone();
            refilled += 1;
        }
        if self.extra.is_none() {
            self.extra = last.extra.clone();
            refilled += 1;
        }
        // Nothing was fetched: keep the last good timestamp with the data, so a
        // failure cannot make yesterday's numbers look freshly fetched (PLAN
        // §3.1 / §5.2).
        if refilled == 3 {
            self.fetched_at = last.fetched_at;
        }
    }
}

fn http_client() -> Option<&'static Client> {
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

pub async fn fetch() -> QuotaResult {
    let Some(token) = credentials::load_token() else {
        // Two different states land here: nothing configured, and a CLI token
        // that lapsed. `describe()` knows which, and an expired token must read
        // as a failure — otherwise the tray keeps printing the last good
        // percentages with no marker and the poll drops to the slow interval.
        return QuotaResult::failed(no_token_error(credentials::describe().expired));
    };
    let Some(client) = http_client() else {
        return QuotaResult::failed("HttpRequestException");
    };
    let resp = match client
        .get(USAGES_URL)
        .header("Authorization", format!("Bearer {token}"))
        .header("Accept", "application/json")
        .send()
        .await
    {
        Ok(r) => r,
        Err(e) => {
            // Keep .NET exception-type names so --test-fetch output matches the WPF reference
            return QuotaResult::failed(if e.is_timeout() {
                "TaskCanceledException"
            } else {
                "HttpRequestException"
            });
        }
    };
    if !resp.status().is_success() {
        return QuotaResult::failed("HttpRequestException");
    }
    let root: Value = match resp.json().await {
        Ok(v) => v,
        Err(_) => return QuotaResult::failed("JsonException"),
    };

    quota_from_root(&root)
}

/// Wire code for "the fetch had no credential". Kept as one function so the
/// `no-token` / `token-expired` split is testable without HTTP, and pinned by a
/// test because `src/main.ts` matches these strings.
fn no_token_error(expired: bool) -> &'static str {
    if expired {
        "token-expired"
    } else {
        "no-token"
    }
}

/// Does one `limits` entry carry anything a card can use? `detail` (every
/// observed payload) or a `window` descriptor (the redefined shape). The
/// numbers must be readable: a present-but-empty `detail` (`null`, `{}` or
/// words) is not content, and would otherwise read as a 0 % card.
fn limits_entry_is_usable(entry: &Value) -> bool {
    let usable_detail = entry.get("detail").is_some_and(has_percentage_inputs);
    let usable_window = entry
        .get("window")
        .is_some_and(|window| window.get("duration").and_then(get_i64).is_some());
    usable_detail || usable_window
}

/// JSON number-or-string -> finite f64. The content guard must not accept
/// `"NaN"` / `"inf"`: they parse, but they are not a readable number.
fn readable_number(v: &Value) -> Option<f64> {
    number(v).filter(|x| x.is_finite())
}

/// At least one readable finite number, and no present field that parses to a
/// non-finite value. `null` and non-numeric fields are ignored, matching
/// `parse_segment`'s fallthroughs; `"NaN"` is garbage, not a number.
fn has_readable_numbers(obj: &Value) -> bool {
    let Some(map) = obj.as_object() else {
        return false;
    };
    let mut any = false;
    for key in ["used", "limit", "remaining"] {
        let Some(value) = map.get(key) else {
            continue;
        };
        match number(value) {
            Some(x) if x.is_finite() => any = true,
            Some(_) => return false,
            None => {}
        }
    }
    any
}

/// Can this object produce a percentage? It needs a readable `limit` plus a
/// readable `used` or `remaining`, and no present field may be non-finite. A
/// `detail` object with nothing readable (`{}`) is not content, and neither is
/// a lone `remaining` that no percentage can be computed from.
fn has_percentage_inputs(obj: &Value) -> bool {
    let Some(map) = obj.as_object() else {
        return false;
    };
    let mut limit = false;
    let mut part = false;
    for key in ["used", "limit", "remaining"] {
        let Some(value) = map.get(key) else {
            continue;
        };
        match number(value) {
            Some(x) if x.is_finite() => {
                if key == "limit" {
                    limit = true;
                } else {
                    part = true;
                }
            }
            Some(_) => return false,
            None => {}
        }
    }
    limit && part
}

/// An empty `limits` array is a legitimate new account; an array of values no
/// card can read is not an answer.
fn has_limits_content(limits: &Value) -> bool {
    limits
        .as_array()
        .is_some_and(|entries| entries.is_empty() || entries.iter().any(limits_entry_is_usable))
}

/// The older week shape: `usage.used` / `usage.limit` / `usage.remaining`, with
/// at least one readable finite number and no non-finite garbage.
fn has_usage_content(usage: &Value) -> bool {
    has_readable_numbers(usage)
}

/// The wallet object must carry a gate or a readable balance; `{}` is not
/// content (the same rule as `{"usage":{}}`).
fn wallet_is_usable(wallet: &Value) -> bool {
    wallet.is_object()
        && (wallet.get("isEnabled").is_some()
            || wallet.get("status").is_some()
            || wallet
                .get("balance")
                .and_then(|b| b.get("amountLeft"))
                .and_then(get_i64)
                .is_some())
}

/// The payload -> card model. A 200 whose keys nothing recognised is a *failed
/// fetch*, not an empty account: returning an empty success here would print
/// `--` on both cards and "Not activated" on Extra while the header says
/// `Updated HH:MM`, and `safe_refresh` would overwrite the last-good numbers
/// with it (PLAN §5.3).
fn quota_from_root(root: &Value) -> QuotaResult {
    let five_hour = parse_five_hour(root);
    let week = parse_week(root);
    // A body whose keys nothing recognised is a *failed fetch*, not an empty
    // account: returning an empty success here would print `--` on both cards
    // and "Not activated" on Extra while the header says `Updated HH:MM`, and
    // `safe_refresh` would overwrite the last-good numbers with it (PLAN §5.3).
    //
    // Presence *with usable content*, not parse success: a brand-new account
    // can legitimately answer with an empty `limits` array, and that is still a
    // real answer. A wrong-typed key (`"limits": "oops"`) or an array/object
    // that carries nothing a card can read is not: a proxy or error page would
    // otherwise read as an empty success and overwrite the last-good numbers
    // (PLAN §5.3).
    let recognised = root.get("limits").is_some_and(has_limits_content)
        || root.get("usage").is_some_and(has_usage_content)
        || root.get("usages").is_some_and(|usages| {
            usages
                .get("limit_7d")
                .and_then(|window| window.get("used_ratio"))
                .and_then(readable_number)
                .is_some()
        })
        || root.get("booster_wallet").is_some_and(wallet_is_usable)
        || root.get("boosterWallet").is_some_and(wallet_is_usable);
    if !recognised {
        return QuotaResult::failed("parse-error");
    }
    QuotaResult {
        five_hour,
        week,
        extra: Some(parse_extra_from_root(root)),
        fetched_at: Local::now(),
        error: None,
    }
}

/// 5-hour window (PLAN §5.1).
///
/// The payloads seen so far carry no window identifier, so `limits[0]` is the
/// 5-hour card. When a `window` descriptor *is* present, pick by it instead: an
/// array reorder would otherwise silently swap the 5-hour and weekly cards,
/// which is the failure this fallback exists for. The descriptor form is
/// `{"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}}` per the public
/// proto. Descriptors that name other windows only (none of them 5-hour) are a
/// redefinition, not an unreadable payload: they yield no 5-hour card rather than
/// a guess at `limits[0]` (REVIEW-REPORT L4).
fn parse_five_hour(root: &Value) -> Option<QuotaSegment> {
    let limits = root.get("limits")?.as_array()?;
    let detail = |entry: &Value| {
        entry
            .get("detail")
            .filter(|d| has_percentage_inputs(d))
            .map(parse_segment)
    };
    // A descriptor hit without a usable `detail` returns no card: falling back
    // to `limits.first()` would draw the weekly window under the five-hour
    // heading, the same mistake the no-descriptor branch refuses (REVIEW-REPORT
    // L4). The payload is still a success, so the empty card is what the fresh
    // timestamp describes.
    if let Some(entry) = limits.iter().find(|entry| is_five_hour_window(entry)) {
        return detail(entry);
    }
    // No 5-hour descriptor. That is fallback territory only when *no* entry
    // carries a descriptor at all — the shape every payload seen so far has, and
    // why `limits[0]` is the 5-hour card (PLAN §5.1). If descriptors exist and
    // none of them is the 5-hour one, the array has been redefined, and guessing
    // `limits[0]` can draw the weekly window under the 5-hour heading
    // (REVIEW-REPORT L4). An empty card is the honest answer.
    if limits.iter().any(has_window_descriptor) {
        return None;
    }
    limits.first().and_then(detail)
}

/// Does the entry name its window? A `window: null` is not a descriptor, and
/// neither is `window: {}`: the same readable-duration rule the content guard
/// uses keeps an empty object from hiding the `limits[0]` fallback.
fn has_window_descriptor(entry: &Value) -> bool {
    entry
        .get("window")
        .is_some_and(|window| window.get("duration").and_then(get_i64).is_some())
}

/// `duration` 300 in minutes (the proto also allows seconds, so accept 18000).
/// Read through `get_i64`: PLAN §5.1 models payload numbers as strings with a
/// numeric fallback, so a `"300"` must not drop the five-hour card.
fn is_five_hour_window(entry: &Value) -> bool {
    let Some(window) = entry.get("window") else {
        return false;
    };
    let duration = window.get("duration").and_then(get_i64);
    let unit = window.get("timeUnit").and_then(|u| u.as_str());
    matches!(
        (duration, unit),
        (Some(300), None | Some("UNIT_MINUTE")) | (Some(18_000), Some("UNIT_SECOND"))
    )
}

/// Weekly window. The percentage has three possible sources, in order of
/// authority (PLAN §5.1; payload shape verified 2026-11-19):
///  1. `usages.limit_7d.used_ratio` — a fraction (0.0013 = 0.13 %), the
///     console's own number;
///  2. `usage.used` / `usage.limit` — the older shape;
///  3. `usage.limit - usage.remaining` — the live shape, integers, so it cannot
///     show sub-1 % detail.
///
/// `usage` also carries `resetTime`; a payload with only the ratio still yields
/// a segment (without a reset time) rather than dropping the card.
fn parse_week(root: &Value) -> Option<QuotaSegment> {
    let ratio = root
        .get("usages")
        .and_then(|v| v.get("limit_7d"))
        .and_then(|v| v.get("used_ratio"))
        .and_then(number)
        .filter(|r| r.is_finite())
        // `r` finite is not enough: `r * 100.0` can still overflow to infinity,
        // which serialises as `null` (a 0-width bar) and saturates to
        // i64::MAX in the tray tooltip. Filter the product, not the input.
        .map(|r| r * 100.0)
        .filter(|percent| percent.is_finite());
    match (root.get("usage").filter(|u| u.is_object()), ratio) {
        // The console's own ratio is authoritative; a numberless `usage` only
        // contributes resetTime.
        (Some(usage), Some(percent)) => {
            let mut seg = parse_segment(usage);
            seg.percent = percent;
            Some(seg)
        }
        // Without the ratio, the block must be able to produce a percentage:
        // a readable `limit` plus `used` or `remaining`. An empty object used to
        // draw a confident 0 % beside a fresh five-hour card.
        (Some(usage), None) if has_percentage_inputs(usage) => Some(parse_segment(usage)),
        (Some(_), None) => None,
        (None, Some(percent)) => Some(QuotaSegment {
            percent,
            reset_at: None,
        }),
        (None, None) => None,
    }
}

/// Extra Usage. The live payload keys the wallet `booster_wallet` (proto
/// snake_case at the top level); `boosterWallet` is the shape every document
/// used before 2026-11-19 and is kept so an older payload still parses.
fn parse_extra_from_root(root: &Value) -> ExtraInfo {
    let live = root.get("booster_wallet");
    let wallet = live.or_else(|| root.get("boosterWallet"));
    // Only the live snake_case key is fail-closed: `boosterWallet` (the shape the
    // documents describe) carries no `status` by design, so "no gate field" is
    // normal there.
    parse_extra(wallet, live.is_some())
}

/// JSON number-or-string -> f64, `None` when the value is absent or unusable.
fn number(v: &Value) -> Option<f64> {
    match v {
        Value::Number(n) => n.as_f64(),
        Value::String(s) => s.trim().parse::<f64>().ok(),
        _ => None,
    }
}

/// JSON number-or-string -> i64. PLAN §5.1 says the payload numbers are strings
/// with a numeric fallback, so a float or a decimal-string must not silently
/// blank the money card: it is rounded to the nearest integer unit.
fn get_i64(v: &Value) -> Option<i64> {
    match v {
        Value::Number(n) => n.as_i64().or_else(|| n.as_f64().and_then(round_to_i64)),
        Value::String(s) => {
            let text = s.trim();
            text.parse::<i64>()
                .ok()
                .or_else(|| text.parse::<f64>().ok().and_then(round_to_i64))
        }
        _ => None,
    }
}

fn round_to_i64(value: f64) -> Option<i64> {
    // `as i64` saturates, so a hostile `amountLeft` of 1e300 would arrive as
    // i64::MAX and the wallet would render as a ¥92bn balance instead of
    // "Not configured". Out of range means "no number", the same answer a
    // missing field gets; no real payload comes near the bound.
    const LIMIT: f64 = i64::MAX as f64;
    (value.is_finite() && value.abs() <= LIMIT).then(|| value.round() as i64)
}

/// resetTime: RFC3339 first, then the looser shapes DateTimeOffset.TryParse
/// accepts (space separator, with/without offset; no offset = local time).
fn parse_reset_time(s: &str) -> Option<DateTime<Local>> {
    if let Ok(d) = DateTime::parse_from_rfc3339(s) {
        return Some(d.with_timezone(&Local));
    }
    for fmt in [
        "%Y-%m-%d %H:%M:%S %:z",
        "%Y-%m-%d %H:%M:%S %z",
        "%Y-%m-%dT%H:%M:%S %:z",
        "%Y-%m-%d %H:%M:%S%.f %:z",
    ] {
        if let Ok(d) = DateTime::parse_from_str(s, fmt) {
            return Some(d.with_timezone(&Local));
        }
    }
    for fmt in ["%Y-%m-%d %H:%M:%S", "%Y-%m-%dT%H:%M:%S"] {
        if let Ok(n) = chrono::NaiveDateTime::parse_from_str(s, fmt) {
            if let Some(d) = n.and_local_timezone(Local).single() {
                return Some(d);
            }
        }
    }
    None
}

fn parse_segment(v: &Value) -> QuotaSegment {
    // `used` when the payload has it; otherwise the live shape's integer pair.
    // Without this the weekly bar reads 0 forever — see `parse_week`.
    // `used` when the payload actually carries a number; otherwise the live
    // shape's integer pair. An explicit `used: null` must fall through, not
    // pin the percentage to 0.
    let mut limit = v.get("limit").and_then(number).unwrap_or(0.0);
    let used = v
        .get("used")
        .and_then(number)
        .unwrap_or_else(|| (limit - v.get("remaining").and_then(number).unwrap_or(0.0)).max(0.0))
        // A negative `used` is not this panel's data; without this the percent
        // goes out negative and the pane prints "-3%".
        .max(0.0);
    if limit <= 0.0 {
        limit = 1.0; // guard against division by zero
    }
    let reset_at = v
        .get("resetTime")
        .and_then(|x| x.as_str())
        .and_then(parse_reset_time);
    // `number` can yield inf/NaN from hostile strings ("1e999", "NaN"); keep
    // percent finite so serialization never emits a non-finite double
    let percent = used / limit * 100.0;
    QuotaSegment {
        percent: if percent.is_finite() { percent } else { 0.0 },
        reset_at,
    }
}

fn parse_cents(money: Option<&Value>) -> Option<i64> {
    money
        .filter(|m| m.is_object())
        .and_then(|m| m.get("priceInCents"))
        .and_then(get_i64)
}

fn parse_extra(wallet: Option<&Value>, live_shape: bool) -> ExtraInfo {
    let mut info = ExtraInfo {
        state: ExtraState::NotActivated,
        balance_cents: None,
        monthly_enabled: false,
        monthly_used_cents: None,
        monthly_limit_cents: None,
    };
    let Some(w) = wallet.filter(|w| w.is_object()) else {
        return info; // not an object -> NotActivated
    };

    // Not-activated defence, read by value. The documented shape is
    // `isEnabled: false`, where amountLeft is an estimate (monthly limit minus
    // used) and NOT the real balance. The live wallet (2026-11-19) has no
    // `isEnabled` and carries `status` instead, so anything but STATUS_ACTIVE is
    // not activated either. Both are fail-closed: a key that exists with a null,
    // string or unparseable value is not proof of activation, and the live
    // snake_case key with neither gate (a third rename) is an estimate too. The
    // camelCase shape carries no status by design, so "no gate at all" stays
    // activated there.
    match w.get("isEnabled") {
        Some(enabled) => {
            if enabled.as_bool() != Some(true) {
                return info;
            }
        }
        None => match w.get("status") {
            Some(status) => {
                if !status
                    .as_str()
                    .is_some_and(|s| s.eq_ignore_ascii_case("STATUS_ACTIVE"))
                {
                    return info;
                }
            }
            None if live_shape => return info,
            None => {}
        },
    }

    if let Some(raw) = w
        .get("balance")
        .filter(|b| b.is_object())
        .and_then(|b| b.get("amountLeft"))
        .and_then(get_i64)
    {
        info.state = ExtraState::Ready;
        // saturating_add: a pathological amountLeft near i64::MAX must not overflow
        info.balance_cents = Some(raw.saturating_add(500_000) / 1_000_000); // 1e-8 yuan -> cents, rounded
    } else {
        info.state = ExtraState::NoData;
    }

    if w.get("monthlyChargeLimitEnabled").and_then(|v| v.as_bool()) == Some(true) {
        info.monthly_enabled = true;
        info.monthly_used_cents = parse_cents(w.get("monthlyUsed"));
        info.monthly_limit_cents = parse_cents(w.get("monthlyChargeLimit"));
    }
    info
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    // Shape of the live payload (2026-11-19) with placeholder numbers: the
    // top-level key is snake_case while the wallet's own fields are camelCase.
    #[test]
    fn extra_reads_the_live_snake_case_wallet() {
        let root = json!({
            "booster_wallet": {
                "status": "STATUS_ACTIVE",
                "balance": { "amountLeft": "14821300" },
                "monthlyChargeLimitEnabled": true,
                "monthlyUsed": { "priceInCents": "0" },
                "monthlyChargeLimit": { "priceInCents": "10000" }
            }
        });
        let extra = parse_extra_from_root(&root);
        assert!(matches!(extra.state, ExtraState::Ready));
        // 1e-8 yuan -> cents, rounded: (14_821_300 + 500_000) / 1_000_000 = 15
        assert_eq!(extra.balance_cents, Some(15));
        assert!(extra.monthly_enabled);
        assert_eq!(extra.monthly_used_cents, Some(0));
        assert_eq!(extra.monthly_limit_cents, Some(10000));
    }

    #[test]
    fn extra_still_accepts_the_camel_case_wallet() {
        let root = json!({
            "boosterWallet": { "balance": { "amountLeft": "100000000" } }
        });
        let extra = parse_extra_from_root(&root);
        assert!(matches!(extra.state, ExtraState::Ready));
        assert_eq!(extra.balance_cents, Some(100));
    }

    #[test]
    fn extra_is_not_activated_unless_the_wallet_is_active() {
        // The live shape: no isEnabled, a status that is not ACTIVE.
        let paused = json!({
            "booster_wallet": { "status": "STATUS_PAUSED", "balance": { "amountLeft": "1" } }
        });
        assert!(matches!(
            parse_extra_from_root(&paused).state,
            ExtraState::NotActivated
        ));
        // The documented shape: isEnabled=false means amountLeft is an estimate.
        let disabled = json!({
            "boosterWallet": { "isEnabled": false, "balance": { "amountLeft": "1" } }
        });
        assert!(matches!(
            parse_extra_from_root(&disabled).state,
            ExtraState::NotActivated
        ));
    }

    #[test]
    fn extra_without_a_wallet_is_not_activated() {
        assert!(matches!(
            parse_extra_from_root(&json!({})).state,
            ExtraState::NotActivated
        ));
    }

    /// A third rename of the live wallet must not turn its estimate into money:
    /// the snake_case key is fail-closed when neither gate field is present.
    #[test]
    fn a_gateless_live_wallet_is_not_activated() {
        let gateless = json!({
            "booster_wallet": { "balance": { "amountLeft": "100000000" } }
        });
        assert!(matches!(
            parse_extra_from_root(&gateless).state,
            ExtraState::NotActivated
        ));
    }

    #[test]
    fn week_percent_prefers_the_used_ratio() {
        let root = json!({
            "usage": { "limit": "100", "remaining": "100", "resetTime": "2026-11-26T20:11:15+08:00" },
            "usages": { "limit_7d": { "used_ratio": "0.0013" } }
        });
        let week = parse_week(&root).expect("the week card must survive");
        assert!((week.percent - 0.13).abs() < 1e-9, "got {}", week.percent);
        assert!(
            week.reset_at.is_some(),
            "resetTime still comes from `usage`"
        );
    }

    #[test]
    fn week_falls_back_to_limit_minus_remaining() {
        let root = json!({ "usage": { "limit": "40", "remaining": "30" } });
        let week = parse_week(&root).expect("week");
        assert!((week.percent - 25.0).abs() < 1e-9, "got {}", week.percent);
    }

    #[test]
    fn an_explicit_null_used_falls_through_to_the_remaining_pair() {
        // `used: null` means "no number here", not "zero used": the live
        // shape's limit/remaining pair must still drive the percentage.
        let root = json!({ "usage": { "used": null, "limit": "100", "remaining": "40" } });
        let week = parse_week(&root).expect("week");
        assert!((week.percent - 60.0).abs() < 1e-9, "got {}", week.percent);
    }

    #[test]
    fn integers_accept_float_and_decimal_string_shapes() {
        // PLAN §5.1: numbers are modelled as strings with a numeric fallback.
        assert_eq!(get_i64(&json!(12)), Some(12));
        assert_eq!(get_i64(&json!(12.0)), Some(12));
        assert_eq!(get_i64(&json!(12.4)), Some(12));
        assert_eq!(get_i64(&json!("12.0")), Some(12));
        assert_eq!(get_i64(&json!("12.6")), Some(13));
        assert_eq!(get_i64(&json!("NaN")), None);
        assert_eq!(get_i64(&json!(null)), None);
    }

    #[test]
    fn out_of_range_numbers_read_as_missing_not_saturated() {
        // `as i64` saturates: without the range guard a hostile 1e300 arrives
        // as i64::MAX and the wallet renders a ¥92bn balance instead of
        // "Not configured". No real payload comes near the bound.
        assert_eq!(get_i64(&json!(1e300)), None);
        assert_eq!(get_i64(&json!("-1e300")), None);
        assert_eq!(get_i64(&json!(1e18)), Some(1_000_000_000_000_000_000));
    }

    #[test]
    fn week_keeps_reading_used_when_the_payload_has_it() {
        let root = json!({ "usage": { "used": "12", "limit": "48" } });
        let week = parse_week(&root).expect("week");
        assert!((week.percent - 25.0).abs() < 1e-9);
    }

    #[test]
    fn week_survives_a_missing_usage_object() {
        let root = json!({ "usages": { "limit_7d": { "used_ratio": 0.4 } } });
        let week = parse_week(&root).expect("the ratio alone still yields a card");
        assert!((week.percent - 40.0).abs() < 1e-9);
        assert!(week.reset_at.is_none());
    }

    // Without a window descriptor `limits[0]` is the 5-hour window (PLAN §5.1).
    // This pins that, and proves a second entry is ignored rather than averaged.
    #[test]
    fn the_five_hour_window_is_the_first_limit_entry() {
        let root = json!({
            "limits": [
                { "detail": { "used": "1", "limit": "100" } },
                { "detail": { "used": "60", "limit": "100" } }
            ]
        });
        let seg = parse_five_hour(&root).expect("first entry");
        assert!((seg.percent - 1.0).abs() < 1e-9, "got {}", seg.percent);
    }

    /// A payload that *does* name its windows must not depend on array order: a
    /// reorder would swap the 5-hour and weekly cards.
    #[test]
    fn a_named_window_wins_over_the_first_entry() {
        let root = json!({
            "limits": [
                {
                    "window": { "duration": 10080, "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "60", "limit": "100" }
                },
                {
                    "window": { "duration": 300, "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "1", "limit": "100" }
                }
            ]
        });
        let seg = parse_five_hour(&root).expect("the 300-minute entry");
        assert!((seg.percent - 1.0).abs() < 1e-9, "got {}", seg.percent);
    }

    /// The L4 rule again: a named five-hour entry whose `detail` cannot be read
    /// must yield an empty card, never `limits[0]` (the weekly window).
    ///
    /// (Covered above by `a_named_window_without_detail_draws_no_card`, which
    /// uses an unnamed first entry; this one pins the all-named shape.)
    #[test]
    fn a_five_hour_descriptor_with_unusable_detail_borrows_nothing() {
        let root = json!({
            "limits": [
                {
                    "window": { "duration": 10080, "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "60", "limit": "100" }
                },
                {
                    "window": { "duration": 300, "timeUnit": "UNIT_MINUTE" },
                    "detail": "oops"
                }
            ]
        });
        assert!(
            parse_five_hour(&root).is_none(),
            "the weekly window must not be drawn under the five-hour heading"
        );
    }

    /// PLAN §5.1 / SPEC §16.3: payload numbers are strings with a numeric
    /// fallback, so the window descriptor's `duration` must read `"300"` too —
    /// `as_i64` alone dropped the five-hour card on such a payload.
    #[test]
    fn a_string_shaped_window_duration_is_still_the_five_hour_window() {
        let root = json!({
            "limits": [
                {
                    "window": { "duration": "10080", "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "60", "limit": "100" }
                },
                {
                    "window": { "duration": "300", "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "1", "limit": "100" }
                }
            ]
        });
        let seg = parse_five_hour(&root).expect("the string-shaped 300-minute entry");
        assert!((seg.percent - 1.0).abs() < 1e-9, "got {}", seg.percent);
    }

    /// Descriptors that name only other windows are a redefinition, not an
    /// unreadable payload: falling back to `limits[0]` here would draw the weekly
    /// window under the 5-hour heading (REVIEW-REPORT L4).
    #[test]
    fn a_redefined_window_set_yields_no_five_hour_card() {
        let root = json!({
            "limits": [
                {
                    "window": { "duration": 10080, "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "60", "limit": "100" }
                },
                {
                    "window": { "duration": 400, "timeUnit": "UNIT_MINUTE" },
                    "detail": { "used": "1", "limit": "100" }
                }
            ]
        });
        assert!(parse_five_hour(&root).is_none());
    }

    /// A 300-minute entry without a readable `detail` yields no card: the first
    /// entry's numbers describe a different window, and borrowing them would
    /// draw the weekly figure under the five-hour heading. The payload is still
    /// a success, so the card is empty rather than last-good.
    #[test]
    fn a_named_window_without_detail_draws_no_card() {
        let root = json!({
            "limits": [
                { "detail": { "used": "5", "limit": "100" } },
                {
                    "window": { "duration": 300, "timeUnit": "UNIT_MINUTE" },
                    "detail": "unreadable"
                }
            ]
        });
        assert!(parse_five_hour(&root).is_none());
    }

    /// An empty `detail` object is no more readable than a non-object one: it
    /// must yield no card, not a confident 0 %.
    #[test]
    fn an_empty_detail_object_draws_no_card() {
        let root = json!({
            "limits": [{
                "window": { "duration": 300, "timeUnit": "UNIT_MINUTE" },
                "detail": {}
            }]
        });
        assert!(parse_five_hour(&root).is_none());
        let result = quota_from_root(&root);
        assert!(
            result.error.is_none(),
            "the readable window descriptor still recognises the payload"
        );
        assert!(result.five_hour.is_none());
    }

    #[test]
    fn hostile_numbers_never_emit_a_non_finite_percent() {
        let root = json!({ "usage": { "used": "1e999", "limit": "1" } });
        assert!(
            parse_week(&root).is_none(),
            "a non-finite input yields no card, never a non-finite percent"
        );
    }

    #[test]
    fn an_overflowing_used_ratio_is_dropped_not_infinite() {
        // 1e307 is finite, so the input filter passes it; the product is not.
        // An infinite percent serialises as null (a 0-width bar) and the tray
        // saturates it to i64::MAX, so the ratio has to be dropped and the
        // integer pair left in charge.
        let root = json!({
            "usages": { "limit_7d": { "used_ratio": 1e307 } },
            "usage": { "used": "10", "limit": "20" }
        });
        let week = parse_week(&root).expect("week");
        assert!(week.percent.is_finite(), "got {}", week.percent);
        assert!((week.percent - 50.0).abs() < 1e-9, "got {}", week.percent);
    }

    #[test]
    fn a_payload_that_parses_to_nothing_is_a_failed_fetch() {
        // A renamed key must not look like an empty account: that printed `--`
        // on both cards and "Not activated" on Extra while claiming a fresh
        // timestamp, and it overwrote the last-good numbers.
        let result = quota_from_root(&json!({ "unexpected": true }));
        assert_eq!(result.error.as_deref(), Some("parse-error"));
        assert!(result.is_failure());
        assert!(result.five_hour.is_none() && result.week.is_none());
        // An empty but recognised payload is still an answer: a new account
        // can carry `limits: []`, and that must not read as a broken fetch.
        let empty = quota_from_root(&json!({ "limits": [] }));
        assert!(empty.error.is_none());
        assert!(empty.five_hour.is_none());
        // A recognised key with the wrong type is not an answer either: a
        // proxy/error page answering `{"limits":"oops"}` must keep last-good.
        let wrong_type = quota_from_root(&json!({ "limits": "oops" }));
        assert_eq!(wrong_type.error.as_deref(), Some("parse-error"));
        assert!(wrong_type.is_failure());
        // Shape, not just the container: an array of non-objects, an empty
        // usage object, or a detail whose numbers cannot be read carries
        // nothing a card can draw and must not overwrite last-good.
        for body in [
            json!({ "limits": [1] }),
            json!({ "usage": {} }),
            json!({ "limits": [{ "detail": null }] }),
            json!({ "limits": [{ "detail": "oops" }] }),
            json!({ "limits": [{ "detail": {} }] }),
            json!({ "limits": [{ "detail": { "remaining": "5" } }] }),
            json!({ "limits": [{ "window": {} }] }),
            json!({ "usage": { "used": null } }),
            json!({ "usages": { "limit_7d": {} } }),
            json!({ "usage": { "used": "NaN" } }),
            json!({ "limits": [{ "detail": { "used": "NaN", "limit": "1" } }] }),
            json!({ "booster_wallet": {} }),
        ] {
            let result = quota_from_root(&body);
            assert_eq!(
                result.error.as_deref(),
                Some("parse-error"),
                "unusable content: {body}"
            );
        }
        // A wallet with a gate or a readable balance is content.
        let wallet = quota_from_root(&json!({
            "booster_wallet": {
                "status": "STATUS_ACTIVE",
                "balance": { "amountLeft": "100000000" }
            }
        }));
        assert!(wallet.error.is_none());
        assert!(wallet.extra.is_some());
        // The older week shape is still a real answer.
        let older = quota_from_root(&json!({ "usage": { "used": "50", "limit": "100" } }));
        assert!(older.error.is_none());
        assert!(older.week.is_some());
    }

    /// The card guard is per card, not per payload: a readable five-hour card
    /// must not turn a numberless `usage` into a confident 0 % week.
    #[test]
    fn a_numberless_usage_draws_no_week_card() {
        let root = json!({
            "limits": [{ "detail": { "used": "5", "limit": "100" } }],
            "usage": {}
        });
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert!(result.five_hour.is_some());
        assert!(result.week.is_none(), "no 0 % week from an empty usage");

        let nan = json!({
            "limits": [{ "detail": { "used": "5", "limit": "100" } }],
            "usage": { "used": "NaN" }
        });
        assert!(quota_from_root(&nan).week.is_none());

        // The console's own ratio still wins, even when `usage` is numberless.
        let ratio = json!({
            "limits": [{ "detail": { "used": "5", "limit": "100" } }],
            "usages": { "limit_7d": { "used_ratio": 0.5 } },
            "usage": {}
        });
        let week = quota_from_root(&ratio).week.expect("the ratio is a card");
        assert!((week.percent - 50.0).abs() < 1e-9, "got {}", week.percent);
    }

    /// `window: {}` is not a descriptor: it must not suppress the limits[0]
    /// fallback and hide a readable five-hour card.
    #[test]
    fn an_empty_window_object_is_not_a_descriptor() {
        let root = json!({
            "limits": [
                { "detail": { "used": "5", "limit": "100" } },
                { "detail": { "used": "60", "limit": "100" }, "window": {} }
            ]
        });
        let seg = parse_five_hour(&root).expect("limits[0] is still the five-hour card");
        assert!((seg.percent - 5.0).abs() < 1e-9, "got {}", seg.percent);
    }

    #[test]
    fn unconfigured_is_not_a_failure() {
        // `no-token` is a state the user fixes by signing in, not a fetch
        // failure: it must not paint "(fetch failed)" or retry every 30 s.
        assert!(!QuotaResult::failed("no-token").is_failure());
        assert!(QuotaResult::failed("HttpRequestException").is_failure());
        assert!(QuotaResult::failed("parse-error").is_failure());
    }

    #[test]
    fn an_expired_cli_token_is_a_failure_not_an_unconfigured_provider() {
        // Both reach `fetch` as "no token in hand". The tray and the retry
        // schedule must tell them apart: an expired token leaves stale numbers
        // on screen, so it has to carry the failure marker.
        assert_eq!(no_token_error(false), "no-token");
        assert_eq!(no_token_error(true), "token-expired");
        assert!(!QuotaResult::failed(no_token_error(false)).is_failure());
        assert!(QuotaResult::failed(no_token_error(true)).is_failure());
    }

    #[test]
    fn the_wire_codes_the_frontend_matches_on_are_pinned() {
        // `src/main.ts` switches on these exact strings (`NO_TOKEN`,
        // `NO_USER_TOKEN`, `NO_API_KEY`); a rename here would silently turn a
        // "not configured" branch into "Fetch failed" with no test failing.
        assert_eq!(no_token_error(false), "no-token");
        assert_eq!(no_token_error(true), "token-expired");
        let failed = QuotaResult::failed("no-token");
        assert_eq!(failed.error.as_deref(), Some("no-token"));
    }
}
