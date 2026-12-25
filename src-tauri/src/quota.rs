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

#[derive(Clone, Copy, Debug, Serialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum QuotaWindowKind {
    FiveHour,
    Weekly,
    Monthly,
}

#[derive(Clone, Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct QuotaWindow {
    pub kind: QuotaWindowKind,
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
    pub windows: Vec<QuotaWindow>,
    pub extra: Option<ExtraInfo>,
    pub fetched_at: DateTime<Local>,
    pub error: Option<String>,
}

impl QuotaResult {
    fn failed(kind: &str) -> Self {
        QuotaResult {
            windows: Vec::new(),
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

    /// On a real failure keep the last-known-good snapshot as a whole: windows,
    /// extra and the timestamp come from `last`, while this result's error code
    /// stays. A successful response is never merged with the previous one, so a
    /// window the new plan no longer reports (for example Weekly) disappears on
    /// the first success instead of lingering beside the new list.
    pub fn fill_missing_from(&mut self, last: &QuotaResult) {
        if !self.is_failure() {
            return;
        }
        self.windows = last.windows.clone();
        self.extra = last.extra.clone();
        self.fetched_at = last.fetched_at;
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

/// The managed `usages` shape names its windows instead of relying on one
/// weekly `usage` block. `limit_5h` and `limit_month_total` are the two keys
/// that switch the parser to this mode. `limit_7d` may still ride along on a
/// plan that has a weekly window, but the always-present legacy top-level
/// `usage`/`limits` fields must never bring a weekly card back by themselves.
fn managed_usages(root: &Value) -> Option<&serde_json::Map<String, Value>> {
    let usages = root.get("usages")?.as_object()?;
    (usages.contains_key("limit_5h") || usages.contains_key("limit_month_total")).then_some(usages)
}

/// A window that is present must be complete: a finite fraction in 0..=1.
/// Missing optional windows are simply absent, but a present one whose ratio is
/// out of range, non-finite, non-numeric or unreadable fails the whole parse so
/// a card can never disappear silently. This validates the managed windows and
/// a present legacy `usages.limit_7d`. A missing or unparseable `reset_time`
/// only drops the countdown.
fn ratio_window(raw: &Value, kind: QuotaWindowKind) -> Result<QuotaWindow, ()> {
    let map = raw.as_object().ok_or(())?;
    let ratio = readable_number(map.get("used_ratio").ok_or(())?).ok_or(())?;
    if !(0.0..=1.0).contains(&ratio) {
        return Err(());
    }
    let percent = ratio * 100.0;
    if !percent.is_finite() {
        return Err(());
    }
    let reset_at = map
        .get("reset_time")
        .and_then(Value::as_str)
        .and_then(parse_reset_time);
    Ok(QuotaWindow {
        kind,
        percent,
        reset_at,
    })
}

/// Windows from the managed shape, in canonical five-hour → weekly → monthly
/// order. Weekly and Monthly come only from their `usages` keys; Weekly is
/// absent unless `usages.limit_7d` is really there. `limit_month_code` is a
/// sub-item of the monthly total and is deliberately never read as a window.
///
/// Only a missing `limit_5h` may borrow the legacy descriptor: an explicit
/// 300-minute (18,000-second) entry in the top-level `limits[]`. The old
/// positional `limits[0]` guess is reserved for legacy mode, and legacy fields
/// never override a managed value.
fn managed_windows(
    usages: &serde_json::Map<String, Value>,
    root: &Value,
) -> Result<Vec<QuotaWindow>, ()> {
    let mut windows = Vec::new();
    match usages.get("limit_5h") {
        Some(raw) => windows.push(ratio_window(raw, QuotaWindowKind::FiveHour)?),
        None => {
            if let Some(five) = parse_described_five_hour(root) {
                windows.push(five);
            }
        }
    }
    if let Some(raw) = usages.get("limit_7d") {
        windows.push(ratio_window(raw, QuotaWindowKind::Weekly)?);
    }
    if let Some(raw) = usages.get("limit_month_total") {
        windows.push(ratio_window(raw, QuotaWindowKind::Monthly)?);
    }
    Ok(windows)
}

/// Recognition guard for the legacy shape (no managed `limit_5h` /
/// `limit_month_total` keys). Presence *with usable content*, not parse
/// success: a brand-new account can legitimately answer with an empty `limits`
/// array. A wrong-typed key or content nothing can read is a failed fetch, not
/// an empty success that would overwrite last-good (PLAN §5.3).
fn legacy_payload_is_recognised(root: &Value) -> bool {
    root.get("limits").is_some_and(has_limits_content)
        || root.get("usage").is_some_and(has_usage_content)
        || root.get("usages").is_some_and(|usages| {
            usages
                .get("limit_7d")
                .and_then(|window| window.get("used_ratio"))
                .and_then(readable_number)
                .is_some()
        })
        || root.get("booster_wallet").is_some_and(wallet_is_usable)
        || root.get("boosterWallet").is_some_and(wallet_is_usable)
}

/// The payload -> window list. A 200 whose keys nothing recognised is a *failed
/// fetch*, not an empty account: returning an empty success here would replace
/// the last-good numbers with `--` while the header says `Updated HH:MM`
/// (PLAN §5.3).
fn quota_from_root(root: &Value) -> QuotaResult {
    let windows = if let Some(usages) = managed_usages(root) {
        match managed_windows(usages, root) {
            Ok(windows) => windows,
            Err(()) => return QuotaResult::failed("parse-error"),
        }
    } else {
        if !legacy_payload_is_recognised(root) {
            return QuotaResult::failed("parse-error");
        }
        // A `usages.limit_7d` that is present is still a supported window in
        // legacy mode: a malformed ratio fails the whole parse rather than
        // falling back to the integer `usage` counts (PLAN §5.1, bad values).
        if let Some(raw) = root.get("usages").and_then(|usages| usages.get("limit_7d")) {
            if ratio_window(raw, QuotaWindowKind::Weekly).is_err() {
                return QuotaResult::failed("parse-error");
            }
        }
        let mut windows = Vec::new();
        if let Some(five) = parse_five_hour(root) {
            windows.push(five);
        }
        if let Some(week) = parse_week(root) {
            windows.push(week);
        }
        windows
    };
    QuotaResult {
        windows,
        extra: Some(parse_extra_from_root(root)),
        fetched_at: Local::now(),
        error: None,
    }
}

/// The old `limits[]` detail -> 5-hour window, only when its numbers are usable.
fn five_hour_detail(entry: &Value) -> Option<QuotaWindow> {
    entry
        .get("detail")
        .filter(|d| has_percentage_inputs(d))
        .map(|d| parse_segment(d, QuotaWindowKind::FiveHour))
}

/// Legacy-mode 5-hour window (PLAN §5.1).
///
/// The payloads seen so far carry no window identifier, so `limits[0]` is the
/// 5-hour card. When a `window` descriptor *is* present, pick by it instead: an
/// array reorder would otherwise silently swap the 5-hour and weekly cards,
/// which is the failure this fallback exists for. Descriptors that name other
/// windows only (none of them 5-hour) are a redefinition, not an unreadable
/// payload: they yield no 5-hour card rather than a guess at `limits[0]`
/// (REVIEW-REPORT L4).
fn parse_five_hour(root: &Value) -> Option<QuotaWindow> {
    let limits = root.get("limits")?.as_array()?;
    // A descriptor hit without a usable `detail` returns no card: falling back
    // to `limits.first()` would draw the weekly window under the five-hour
    // heading, the same mistake the no-descriptor branch refuses (REVIEW-REPORT
    // L4). The payload is still a success, so the empty card is what the fresh
    // timestamp describes.
    if let Some(entry) = limits.iter().find(|entry| is_five_hour_window(entry)) {
        return five_hour_detail(entry);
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
    limits.first().and_then(five_hour_detail)
}

/// Managed-mode fallback only: a missing `usages.limit_5h` may borrow only an
/// explicitly described 5-hour entry from the legacy `limits[]`. The
/// positional `limits[0]` guess is never used here: a descriptor is mandatory.
fn parse_described_five_hour(root: &Value) -> Option<QuotaWindow> {
    root.get("limits")?
        .as_array()?
        .iter()
        .filter(|entry| is_five_hour_window(entry))
        .find_map(five_hour_detail)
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
///
/// The upstream enum has appeared under both spellings (`UNIT_*` and the older
/// `TIME_UNIT_*`). Both minute spellings and both second spellings are accepted;
/// any other unit is not guessed from the bare duration. A missing `timeUnit`
/// keeps the historical "duration is minutes" reading.
fn is_five_hour_window(entry: &Value) -> bool {
    let Some(window) = entry.get("window") else {
        return false;
    };
    let duration = window.get("duration").and_then(get_i64);
    match (duration, window.get("timeUnit")) {
        (Some(300), None) => true,
        (Some(300), Some(Value::String(unit))) => {
            matches!(unit.as_str(), "UNIT_MINUTE" | "TIME_UNIT_MINUTE")
        }
        (Some(18_000), Some(Value::String(unit))) => {
            matches!(unit.as_str(), "UNIT_SECOND" | "TIME_UNIT_SECOND")
        }
        _ => false,
    }
}

/// Legacy Weekly window. Used only when the managed keys are absent. The
/// percentage has three possible sources, in order of authority (PLAN §5.1):
///  1. `usages.limit_7d.used_ratio` — a fraction (0.0013 = 0.13 %), the
///     console's own number;
///  2. `usage.used` / `usage.limit` — the older shape;
///  3. `usage.limit - usage.remaining` — the live shape, integers, so it cannot
///     show sub-1 % detail.
///
/// `usage` also carries `resetTime`; a payload with only the ratio still yields
/// a segment (without a reset time) rather than dropping the card.
fn parse_week(root: &Value) -> Option<QuotaWindow> {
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
            let mut seg = parse_segment(usage, QuotaWindowKind::Weekly);
            seg.percent = percent;
            Some(seg)
        }
        // Without the ratio, the block must be able to produce a percentage:
        // a readable `limit` plus `used` or `remaining`. An empty object used to
        // draw a confident 0 % beside a fresh five-hour card.
        (Some(usage), None) if has_percentage_inputs(usage) => {
            Some(parse_segment(usage, QuotaWindowKind::Weekly))
        }
        (Some(_), None) => None,
        (None, Some(percent)) => Some(QuotaWindow {
            kind: QuotaWindowKind::Weekly,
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

fn parse_segment(v: &Value, kind: QuotaWindowKind) -> QuotaWindow {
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
    QuotaWindow {
        kind,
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
    use QuotaWindowKind::{FiveHour, Monthly, Weekly};

    fn window(result: &QuotaResult, kind: QuotaWindowKind) -> Option<&QuotaWindow> {
        result.windows.iter().find(|window| window.kind == kind)
    }

    fn kinds(result: &QuotaResult) -> Vec<QuotaWindowKind> {
        result.windows.iter().map(|window| window.kind).collect()
    }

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
        assert!(window(&result, QuotaWindowKind::FiveHour).is_none());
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
    fn a_bad_legacy_used_ratio_fails_the_whole_parse() {
        // A `usages.limit_7d` that is present is a supported window even in
        // legacy mode. A bad ratio must not fall back to the integer `usage`
        // counts or leak a 110 % / infinite card: the whole parse fails and the
        // caller keeps the last-good snapshot.
        let bad_values = [
            json!(1e307),
            json!(1.01),
            json!(-0.01),
            json!("NaN"),
            json!("inf"),
            json!("oops"),
            json!(true),
            json!(null),
            json!({}),
            json!([]),
        ];
        for bad in &bad_values {
            let root = json!({
                "usages": { "limit_7d": { "used_ratio": bad } },
                "usage": { "used": "10", "limit": "20" }
            });
            let result = quota_from_root(&root);
            assert_eq!(
                result.error.as_deref(),
                Some("parse-error"),
                "legacy ratio {bad}"
            );
            assert!(result.windows.is_empty(), "legacy ratio {bad}");
        }
        // A null/missing entry is also a present-but-unreadable window, not an
        // invitation to fall back to `usage`.
        for entry in [json!(null), json!({}), json!("oops")] {
            let root = json!({
                "usages": { "limit_7d": entry },
                "usage": { "used": "10", "limit": "20" }
            });
            assert_eq!(quota_from_root(&root).error.as_deref(), Some("parse-error"));
        }
        // The valid legacy ratio still wins and stays finite.
        let good = json!({
            "usages": { "limit_7d": { "used_ratio": 0.25 } },
            "usage": { "used": "10", "limit": "20" }
        });
        let week = parse_week(&good).expect("valid legacy week");
        assert_eq!(week.percent, 25.0);
        let result = quota_from_root(&good);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![Weekly]);
    }

    #[test]
    fn a_payload_that_parses_to_nothing_is_a_failed_fetch() {
        // A renamed key must not look like an empty account: that printed `--`
        // on both cards and "Not activated" on Extra while claiming a fresh
        // timestamp, and it overwrote the last-good numbers.
        let result = quota_from_root(&json!({ "unexpected": true }));
        assert_eq!(result.error.as_deref(), Some("parse-error"));
        assert!(result.is_failure());
        assert!(result.windows.is_empty());
        // An empty but recognised payload is still an answer: a new account
        // can carry `limits: []`, and that must not read as a broken fetch.
        let empty = quota_from_root(&json!({ "limits": [] }));
        assert!(empty.error.is_none());
        assert!(empty.windows.is_empty());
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
        assert!(window(&older, QuotaWindowKind::Weekly).is_some());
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
        assert!(window(&result, QuotaWindowKind::FiveHour).is_some());
        assert!(
            window(&result, QuotaWindowKind::Weekly).is_none(),
            "no 0 % week from an empty usage"
        );

        let nan = json!({
            "limits": [{ "detail": { "used": "5", "limit": "100" } }],
            "usage": { "used": "NaN" }
        });
        assert!(window(&quota_from_root(&nan), QuotaWindowKind::Weekly).is_none());

        // The console's own ratio still wins, even when `usage` is numberless.
        let ratio = json!({
            "limits": [{ "detail": { "used": "5", "limit": "100" } }],
            "usages": { "limit_7d": { "used_ratio": 0.5 } },
            "usage": {}
        });
        let ratio_result = quota_from_root(&ratio);
        let week = window(&ratio_result, QuotaWindowKind::Weekly).expect("the ratio is a card");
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

    const MIXED_FIXTURE: &str = include_str!("../tests/fixtures/kimi_usages_managed_mixed.json");

    /// The current live shape keeps top-level `usage` and `limits` beside the
    /// managed `usages` block. It has only 5-hour and Monthly windows (plus the
    /// `limit_month_code` sub-item); the legacy fields must not resurrect Weekly.
    #[test]
    fn the_mixed_live_shape_is_managed_and_has_no_weekly() {
        let root: Value = serde_json::from_str(MIXED_FIXTURE).expect("fixture JSON");
        let result = quota_from_root(&root);
        assert!(
            result.error.is_none(),
            "fixture must parse: {:?}",
            result.error
        );
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        let five = window(&result, FiveHour).expect("five-hour window");
        assert!((five.percent - 31.0).abs() < 1e-9, "got {}", five.percent);
        assert!(five.reset_at.is_some());
        let month = window(&result, Monthly).expect("monthly window");
        assert!((month.percent - 12.0).abs() < 1e-9, "got {}", month.percent);
        assert!(month.reset_at.is_some());
        // limit_month_code (93 %) is a monthly sub-item, never the monthly card.
        assert!(window(&result, Weekly).is_none());
        let extra = result.extra.as_ref().expect("wallet");
        assert!(matches!(extra.state, ExtraState::Ready));
        assert_eq!(extra.balance_cents, Some(1000));
        assert_eq!(extra.monthly_used_cents, Some(1200));
        assert_eq!(extra.monthly_limit_cents, Some(10000));
    }

    /// The IPC / --test-fetch shape: a `windows` list of kind-labelled cards,
    /// never the old fiveHour/week fields.
    #[test]
    fn the_wire_shape_uses_kinds_and_has_no_legacy_window_fields() {
        let root: Value = serde_json::from_str(MIXED_FIXTURE).unwrap();
        let wire = serde_json::to_value(quota_from_root(&root)).unwrap();
        assert!(wire.get("fiveHour").is_none());
        assert!(wire.get("week").is_none());
        assert_eq!(wire["windows"][0]["kind"], "five_hour");
        assert_eq!(wire["windows"][1]["kind"], "monthly");
        assert!(wire["windows"][0].get("resetAt").is_some());
        let failed = serde_json::to_value(QuotaResult::failed("no-token")).unwrap();
        assert_eq!(failed["windows"], json!([]));
        assert!(failed.get("fiveHour").is_none());
        assert!(failed.get("week").is_none());
    }

    #[test]
    fn pure_managed_ratios_become_cards_in_canonical_order() {
        let root = json!({"usages": {
            "limit_5h": {"used_ratio": "0.05"},
            "limit_month_total": {"used_ratio": 0.02}
        }});
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        assert!((window(&result, FiveHour).unwrap().percent - 5.0).abs() < 1e-9);
        assert!((window(&result, Monthly).unwrap().percent - 2.0).abs() < 1e-9);
        assert!(result.windows.iter().all(|w| w.reset_at.is_none()));
    }

    #[test]
    fn a_managed_response_may_carry_all_three_windows() {
        let root = json!({"usages": {
            "limit_month_total": {"used_ratio": 0.3},
            "limit_7d": {"used_ratio": 0.2, "reset_time": "2026-12-31T00:00:00Z"},
            "limit_5h": {"used_ratio": 0.1}
        }});
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Weekly, Monthly]);
        assert!((window(&result, FiveHour).unwrap().percent - 10.0).abs() < 1e-9);
        assert!((window(&result, Weekly).unwrap().percent - 20.0).abs() < 1e-9);
        assert!(window(&result, Weekly).unwrap().reset_at.is_some());
        assert!((window(&result, Monthly).unwrap().percent - 30.0).abs() < 1e-9);
    }

    #[test]
    fn limit_month_code_never_stands_in_for_the_monthly_total() {
        let without_total = json!({"usages": {
            "limit_5h": {"used_ratio": 0.4},
            "limit_month_code": {"used_ratio": 0.9, "reset_time": "2026-12-31T00:00:00Z"}
        }});
        let result = quota_from_root(&without_total);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour]);

        // The code slice is ignored even when its own shape is junk, and when a
        // real monthly total is present the total's ratio wins.
        let with_total = json!({"usages": {
            "limit_month_total": {"used_ratio": 0.2},
            "limit_month_code": {"used_ratio": 7}
        }});
        let result = quota_from_root(&with_total);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![Monthly]);
        assert!((window(&result, Monthly).unwrap().percent - 20.0).abs() < 1e-9);
    }

    #[test]
    fn a_bad_managed_ratio_fails_the_whole_parse() {
        let bad_values = [
            json!(-0.01),
            json!(1.01),
            json!("NaN"),
            json!("inf"),
            json!("oops"),
            json!(true),
            json!(null),
            json!({}),
            json!([0.5]),
            json!(1e307),
        ];
        for key in ["limit_5h", "limit_7d", "limit_month_total"] {
            for bad in &bad_values {
                let mut usages = json!({
                    "limit_5h": {"used_ratio": 0.1},
                    "limit_month_total": {"used_ratio": 0.2}
                });
                usages[key] = json!({"used_ratio": bad});
                let result = quota_from_root(&json!({"usages": usages}));
                assert_eq!(
                    result.error.as_deref(),
                    Some("parse-error"),
                    "key {key}, ratio {bad}"
                );
                assert!(result.windows.is_empty(), "key {key}, ratio {bad}");
                assert!(result.extra.is_none());
            }
        }
        for bad_entry in [
            json!(null),
            json!("oops"),
            json!([]),
            json!({}),
            json!({"used_ratio": null}),
        ] {
            let mut usages = json!({
                "limit_5h": {"used_ratio": 0.1},
                "limit_month_total": {"used_ratio": 0.2}
            });
            usages["limit_month_total"] = bad_entry.clone();
            let result = quota_from_root(&json!({"usages": usages}));
            assert_eq!(
                result.error.as_deref(),
                Some("parse-error"),
                "entry {bad_entry}"
            );
            assert!(result.windows.is_empty());
        }
    }

    #[test]
    fn ratio_boundaries_zero_and_one_are_valid() {
        let root = json!({"usages": {
            "limit_5h": {"used_ratio": 0},
            "limit_month_total": {"used_ratio": 1}
        }});
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        assert_eq!(window(&result, FiveHour).unwrap().percent, 0.0);
        assert_eq!(window(&result, Monthly).unwrap().percent, 100.0);
    }

    #[test]
    fn a_missing_or_bad_reset_time_only_drops_the_countdown() {
        for reset in [None, Some(json!("not a date")), Some(json!(12))] {
            let mut entry = serde_json::Map::new();
            entry.insert("used_ratio".to_string(), json!(0.4));
            if let Some(reset) = reset.clone() {
                entry.insert("reset_time".to_string(), reset);
            }
            let root = json!({"usages": {"limit_5h": Value::Object(entry)}});
            let result = quota_from_root(&root);
            assert!(result.error.is_none(), "reset {reset:?}");
            let five = window(&result, FiveHour).expect("five-hour card survives");
            assert!((five.percent - 40.0).abs() < 1e-9);
            assert!(five.reset_at.is_none());
        }
        let root = json!({"usages": {
            "limit_5h": {"used_ratio": 0.4, "reset_time": "2026-12-25T10:11:14Z"}
        }});
        assert!(window(&quota_from_root(&root), FiveHour)
            .unwrap()
            .reset_at
            .is_some());
    }

    #[test]
    fn managed_values_ignore_legacy_overrides_and_legacy_reset_time() {
        let root = json!({
            "usage": {
                "limit": "100", "remaining": "1", "resetTime": "2026-12-31T20:11:15Z"
            },
            "limits": [{
                "window": {"duration": 300, "timeUnit": "UNIT_MINUTE"},
                "detail": {"used": "99", "limit": "100", "resetTime": "2026-12-25T18:00:00Z"}
            }],
            "usages": {
                "limit_5h": {"used_ratio": 0.25},
                "limit_month_total": {"used_ratio": 0.3}
            }
        });
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        let five = window(&result, FiveHour).unwrap();
        assert!((five.percent - 25.0).abs() < 1e-9);
        assert!(
            five.reset_at.is_none(),
            "legacy limits resetTime must not fill a managed card"
        );
        let month = window(&result, Monthly).unwrap();
        assert!((month.percent - 30.0).abs() < 1e-9);
        assert!(
            month.reset_at.is_none(),
            "usage.resetTime must not fill a managed card"
        );
        assert!(window(&result, Weekly).is_none());
    }

    #[test]
    fn managed_five_hour_falls_back_only_to_a_described_legacy_window() {
        // No descriptor: limits[0] is a legacy guess and must not be borrowed.
        let unnamed = json!({
            "limits": [{"detail": {"used": "90", "limit": "100"}}],
            "usages": {"limit_month_total": {"used_ratio": 0.2}}
        });
        let result = quota_from_root(&unnamed);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![Monthly]);

        let described = json!({
            "limits": [
                {
                    "window": {"duration": 90, "timeUnit": "TIME_UNIT_MINUTE"},
                    "detail": {"used": "70", "limit": "100"}
                },
                {
                    "window": {"duration": 300, "timeUnit": "TIME_UNIT_MINUTE"},
                    "detail": {"used": "42", "limit": "100"}
                }
            ],
            "usages": {"limit_month_total": {"used_ratio": 0.2}}
        });
        let result = quota_from_root(&described);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        assert!((window(&result, FiveHour).unwrap().percent - 42.0).abs() < 1e-9);
        assert!((window(&result, Monthly).unwrap().percent - 20.0).abs() < 1e-9);
    }

    #[test]
    fn five_hour_descriptors_accept_both_unit_spellings_and_reject_guesses() {
        let valid = [
            json!({"duration": 300, "timeUnit": "UNIT_MINUTE"}),
            json!({"duration": 300, "timeUnit": "TIME_UNIT_MINUTE"}),
            json!({"duration": 18000, "timeUnit": "UNIT_SECOND"}),
            json!({"duration": 18000, "timeUnit": "TIME_UNIT_SECOND"}),
            json!({"duration": 300}),
        ];
        for window in &valid {
            let entry = json!({"window": window, "detail": {"used": "1", "limit": "100"}});
            assert!(is_five_hour_window(&entry), "descriptor {window}");
            let legacy = quota_from_root(&json!({"limits": [entry.clone()]}));
            assert_eq!(kinds(&legacy), vec![FiveHour], "legacy {window}");
            assert!((window_of(&legacy, FiveHour).percent - 1.0).abs() < 1e-9);
            let managed = quota_from_root(&json!({
                "limits": [entry],
                "usages": {"limit_month_total": {"used_ratio": 0.2}}
            }));
            assert_eq!(kinds(&managed), vec![FiveHour, Monthly], "managed {window}");
        }
        let unknown = [
            json!({"duration": 300, "timeUnit": "UNIT_HOUR"}),
            json!({"duration": 300, "timeUnit": "TIME_UNIT_HOUR"}),
            json!({"duration": 18000, "timeUnit": "UNIT_MINUTE"}),
            json!({"duration": 300, "timeUnit": "UNIT_SECOND"}),
            json!({"duration": 18000, "timeUnit": "TIME_UNIT_MINUTE"}),
            json!({"duration": 300, "timeUnit": 5}),
            json!({"duration": 300, "timeUnit": null}),
        ];
        for window in &unknown {
            let entry = json!({"window": window, "detail": {"used": "1", "limit": "100"}});
            assert!(!is_five_hour_window(&entry), "descriptor {window}");
            // A descriptor naming another/unknown unit still suppresses limits[0].
            let legacy = quota_from_root(&json!({"limits": [entry.clone()]}));
            assert!(legacy.error.is_none());
            assert!(legacy.windows.is_empty(), "legacy {window}");
            let managed = quota_from_root(&json!({
                "limits": [entry],
                "usages": {"limit_month_total": {"used_ratio": 0.2}}
            }));
            assert_eq!(kinds(&managed), vec![Monthly], "managed {window}");
        }
    }

    #[test]
    fn a_legacy_response_still_yields_five_hour_and_weekly() {
        let root = json!({
            "limits": [{
                "detail": {"used": "5", "limit": "100", "resetTime": "2026-12-25T18:00:00Z"}
            }],
            "usage": {
                "limit": "40", "remaining": "30", "resetTime": "2026-12-31T20:11:15Z"
            }
        });
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Weekly]);
        assert!((window(&result, FiveHour).unwrap().percent - 5.0).abs() < 1e-9);
        assert!(window(&result, FiveHour).unwrap().reset_at.is_some());
        assert!((window(&result, Weekly).unwrap().percent - 25.0).abs() < 1e-9);
        assert!(window(&result, Weekly).unwrap().reset_at.is_some());
    }

    #[test]
    fn a_failure_copies_the_whole_last_snapshot_and_a_success_replaces_it() {
        let old_root = json!({"usages": {
            "limit_5h": {"used_ratio": 0.1, "reset_time": "2026-12-25T18:00:00Z"},
            "limit_7d": {"used_ratio": 0.2, "reset_time": "2026-12-31T00:00:00Z"},
            "limit_month_total": {"used_ratio": 0.3}
        }});
        let old = quota_from_root(&old_root);
        assert_eq!(kinds(&old), vec![FiveHour, Weekly, Monthly]);
        let old_windows = serde_json::to_value(&old.windows).unwrap();
        let old_extra = serde_json::to_value(&old.extra).unwrap();
        let old_fetched = old.fetched_at;

        let mut failed = QuotaResult::failed("HttpRequestException");
        assert!(failed.windows.is_empty());
        failed.fill_missing_from(&old);
        assert_eq!(serde_json::to_value(&failed.windows).unwrap(), old_windows);
        assert_eq!(serde_json::to_value(&failed.extra).unwrap(), old_extra);
        assert_eq!(failed.fetched_at, old_fetched);
        assert_eq!(failed.error.as_deref(), Some("HttpRequestException"));
        assert!(failed.is_failure());

        // A successful response replaces the list: the absent Weekly is gone.
        let next_root = json!({"usages": {
            "limit_5h": {"used_ratio": 0.4},
            "limit_month_total": {"used_ratio": 0.5}
        }});
        let next = quota_from_root(&next_root);
        assert_eq!(kinds(&next), vec![FiveHour, Monthly]);
        let mut merged = next.clone();
        let next_fetched = merged.fetched_at;
        merged.fill_missing_from(&old);
        assert_eq!(
            kinds(&merged),
            vec![FiveHour, Monthly],
            "a success never borrows the old list"
        );
        assert_eq!(merged.fetched_at, next_fetched);
        assert!((window(&merged, FiveHour).unwrap().percent - 40.0).abs() < 1e-9);

        // A later failure resurrects only the last good list (no stale Weekly).
        let mut later_failed = QuotaResult::failed("TaskCanceledException");
        later_failed.fill_missing_from(&merged);
        assert_eq!(kinds(&later_failed), vec![FiveHour, Monthly]);
        assert!(later_failed.is_failure());
        assert_eq!(later_failed.fetched_at, next_fetched);
        assert_eq!(
            serde_json::to_value(&later_failed.windows).unwrap(),
            serde_json::to_value(&merged.windows).unwrap()
        );
    }

    #[test]
    fn managed_five_hour_fallback_skips_an_unusable_duplicate_descriptor() {
        // A first 5h-described entry with an empty detail must not hide a later
        // described entry whose detail is readable.
        let root = json!({
            "limits": [
                {
                    "window": {"duration": 300, "timeUnit": "UNIT_MINUTE"},
                    "detail": {}
                },
                {
                    "window": {"duration": 300, "timeUnit": "UNIT_MINUTE"},
                    "detail": {"used": "10", "limit": "100"}
                }
            ],
            "usages": {"limit_month_total": {"used_ratio": 0.2}}
        });
        let result = quota_from_root(&root);
        assert!(result.error.is_none());
        assert_eq!(kinds(&result), vec![FiveHour, Monthly]);
        assert!((window(&result, FiveHour).unwrap().percent - 10.0).abs() < 1e-9);
    }

    fn window_of(result: &QuotaResult, kind: QuotaWindowKind) -> &QuotaWindow {
        window(result, kind).unwrap_or_else(|| panic!("missing {kind:?} window"))
    }
}
