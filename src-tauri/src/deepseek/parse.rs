// DeepSeek payload parsing, 1:1 port of DeepseekService.ParseBalance/ParseUsage.
// Traps honoured here (PLAN §5.2):
//  - data.biz_data is an object for /usage/amount and an array for /usage/cost
//  - every amount arrives as a string ("1000000.0"); numeric fallback tolerated
//  - REQUEST counts requests, never tokens or money
//  - money keeps its fraction, token counts are rounded (C# Math.Round ties to even)
//  - a model with a missing or empty usage[] still gets an all-zero entry
//  - unknown token types fall through to the token total
//  - a missing model id is reported as "unknown"
//  - "today" never comes from the month payload's `days[]`: those rows are UTC
//    dates, so a local day is split across two of them (see `parse_today`)

use crate::deepseek::{BalanceInfo, ModelUsage, UsageInfo};
use serde_json::Value;
use std::collections::HashMap;

/// {"is_available":true,"balance_infos":[{"currency":"CNY","total_balance":"100.00"}]}
pub fn parse_balance(json: &str) -> Result<BalanceInfo, serde_json::Error> {
    use serde::de::Error as _;
    let root: Value = serde_json::from_str(json)?;
    // A 200 is not a balance. An error envelope (`{"code":40003,…}`), a gateway
    // page or a renamed field would otherwise parse as "¥0.00, unavailable" —
    // which overwrites the last-good cache, prints a red `Insufficient balance`
    // under a fresh timestamp, and (because `save_credential` verifies the API
    // key with this same call) accepts a key the platform refused.
    if root.get("is_available").is_none() && root.get("balance_infos").is_none() {
        return Err(serde_json::Error::custom("not a balance payload"));
    }
    let mut info = BalanceInfo::default();
    if root.get("is_available").and_then(Value::as_bool) == Some(true) {
        info.is_available = true;
    }
    // Only the first currency block matters: the panel shows one balance.
    if let Some(b) = root
        .get("balance_infos")
        .and_then(Value::as_array)
        .and_then(|a| a.first())
        .filter(|v| v.is_object())
    {
        if let Some(currency) = b.get("currency").and_then(Value::as_str) {
            info.currency = currency.to_string();
        }
        info.total = num(b.get("total_balance"));
        info.granted = num(b.get("granted_balance"));
        info.topped_up = num(b.get("topped_up_balance"));
    }
    Ok(info)
}

/// Month totals from the console's `/usage/{amount,cost}?month=&year=` pair.
/// `amount` and `cost` are two independent console responses that must be
/// merged: tokens carry no money and money carries no tokens.
///
/// Today's figures are deliberately absent here — the month payload's `days[]`
/// rows are UTC dates (PLAN §5.2), so a local day straddles two of them and
/// neither is "today". `parse_today` answers that question from the range
/// endpoint, and `apply_today` folds the answer in.
pub fn parse_usage(amount_json: &str, cost_json: &str) -> Result<UsageInfo, serde_json::Error> {
    use serde::de::Error as _;
    let amount_root: Value = serde_json::from_str(amount_json)?;
    let cost_root: Value = serde_json::from_str(cost_json)?;
    // A 200 is not usage data. `{"data":{"biz_data":{}}}` with a renamed field
    // parses to an all-zero month, and that zero overwrites the last-good cache
    // and — because the fetch remembers a base before parsing — pins the endpoint
    // that produced it (PLAN §6.4). An empty `biz_data` (`{}` or `[]`) is the
    // legitimate "no usage this month", so presence and shape are what is
    // checked, not emptiness.
    if !has_month_usage_shape(&amount_root) || !has_month_usage_shape(&cost_root) {
        return Err(serde_json::Error::custom("not a usage payload"));
    }
    let amount_biz = biz(&amount_root);
    let cost_biz = biz(&cost_root);

    let mut models = Models::default();

    // Month tokens: total[] aggregated per model. hit/miss feed the hit rate.
    let mut hit_all: i64 = 0;
    let mut miss_all: i64 = 0;
    for (model, entries) in model_entries(amount_biz, "total") {
        let mut hit: i64 = 0;
        let mut miss: i64 = 0;
        for (token_type, amount) in entries {
            let n = tokens(amount);
            let m = models.entry(&model);
            match token_type.as_str() {
                "REQUEST" => m.month_requests = m.month_requests.saturating_add(n),
                "PROMPT_CACHE_HIT_TOKEN" => {
                    m.month_tokens = m.month_tokens.saturating_add(n);
                    hit = hit.saturating_add(n);
                }
                "PROMPT_CACHE_MISS_TOKEN" => {
                    m.month_tokens = m.month_tokens.saturating_add(n);
                    miss = miss.saturating_add(n);
                }
                // RESPONSE_TOKEN / PROMPT_TOKEN / anything new: count as tokens
                _ => m.month_tokens = m.month_tokens.saturating_add(n),
            }
        }
        // A model with an empty usage[] is still reported, with no hit rate.
        let m = models.entry(&model);
        let calls = hit.saturating_add(miss);
        m.cache_hit_rate = if calls > 0 {
            Some(hit as f64 * 100.0 / calls as f64)
        } else {
            None
        };
        hit_all = hit_all.saturating_add(hit);
        miss_all = miss_all.saturating_add(miss);
    }

    // Money (yuan, fraction preserved). cost responses carry REQUEST too, and
    // including it would inflate the month total by the request count.
    for (model, entries) in model_entries(cost_biz, "total") {
        for (token_type, amount) in entries {
            if token_type == "REQUEST" {
                continue;
            }
            models.entry(&model).month_cost += amount.max(0.0);
        }
    }

    let mut month_tokens = 0i64;
    let mut month_requests = 0i64;
    let mut month_cost_units = 0i64;
    // The console reports money to 1e-8 yuan. Summing in f64 drifts in the
    // last bits (24.279870719999998 instead of 24.27987072), so each aggregate
    // is snapped to that quantum: the pane has to show the number the console
    // and the WPF version show. Models are snapped before the total, so the
    // total equals the sum of every model the console reported — the pane draws
    // only the top four (`visible_models`), so its summary can legitimately be
    // larger than the cards below it.
    for m in &mut models.list {
        m.month_cost = snap_money(m.month_cost);
    }
    for m in &models.list {
        month_tokens = month_tokens.saturating_add(m.month_tokens);
        month_requests = month_requests.saturating_add(m.month_requests);
        month_cost_units = month_cost_units.saturating_add(money_units(m.month_cost));
    }

    // `as f64` divides a pair of saturated counters, so the sum itself must
    // saturate too: `i64::MAX + i64::MAX` wraps negative in release and the
    // rate would read as "no data" on exactly the hostile input the saturation
    // above exists for.
    let calls_all = hit_all.saturating_add(miss_all);
    Ok(UsageInfo {
        month_tokens,
        month_requests,
        month_cost: month_cost_units as f64 / 1e8,
        cache_hit_rate: if calls_all > 0 {
            Some(hit_all as f64 * 100.0 / calls_all as f64)
        } else {
            None
        },
        // Filled in by `apply_today` from the range endpoint; the month payload
        // cannot answer this (see the doc comment).
        today_tokens: 0,
        today_cost: 0.0,
        usage_suspect: false,
        by_model: models.list,
    })
}

/// PLAN §6.4 layer 4: an all-zero **month** is suspicious when the month bodies
/// still carry model rows with positive numbers. The fetch has already parsed
/// the same bodies; this walks them for evidence the parser could not map (a
/// renamed `total` / `usage` / `amount`), so a shape change is not painted as a
/// quiet month. It never changes the numbers.
///
/// Today is deliberately not part of the test: it comes from a different
/// endpoint, and a working today half must not silence a broken month. The
/// 1st-of-month boundary (month zero, today positive) needs no exception — its
/// month body carries no positive `total` rows, so it cannot fire.
pub(crate) fn usage_looks_unparsed(amount_json: &str, cost_json: &str, usage: &UsageInfo) -> bool {
    if usage.month_tokens != 0 || usage.month_cost != 0.0 {
        return false;
    }
    let carries_values = |text: &str| {
        serde_json::from_str::<Value>(text)
            .ok()
            .and_then(|root| root.get("data")?.get("biz_data").cloned())
            .is_some_and(|biz| model_row_has_value(&biz))
    };
    carries_values(amount_json) || carries_values(cost_json)
}

/// Walk `biz_data` for a model row with a positive non-REQUEST number. The
/// row's own keys are not trusted: a renamed `usage` / `amount` must still be
/// visible to this check, or the drift it detects would hide itself. `days[]`
/// is skipped: the month parser deliberately never aggregates it (PLAN §5.2),
/// so a positive row there is not evidence of a broken month.
fn model_row_has_value(v: &Value) -> bool {
    match v {
        Value::Array(list) => list.iter().any(model_row_has_value),
        Value::Object(map) => {
            if map.contains_key("model")
                && map
                    .iter()
                    .any(|(key, val)| key != "model" && positive_non_request(val))
            {
                return true;
            }
            map.iter()
                .filter(|(key, _)| key.as_str() != "days")
                .any(|(_, val)| model_row_has_value(val))
        }
        _ => false,
    }
}

fn positive_non_request(v: &Value) -> bool {
    match v {
        Value::Number(n) => n.as_f64().is_some_and(|x| x > 0.0),
        Value::String(s) => s.trim().parse::<f64>().is_ok_and(|x| x > 0.0),
        Value::Array(list) => list.iter().any(positive_non_request),
        Value::Object(map) => {
            if map.get("type").and_then(Value::as_str) == Some("REQUEST") {
                return false;
            }
            map.values().any(positive_non_request)
        }
        _ => false,
    }
}

/// Money quantum of the console payload: 8 decimal places of a yuan, matching
/// Kimi's `amountLeft` unit (PLAN §5.1). Snapping an f64 aggregate to it
/// reproduces C#'s decimal sum for payloads at that precision.
fn snap_money(amount: f64) -> f64 {
    if !amount.is_finite() {
        return 0.0;
    }
    money_units(amount) as f64 / 1e8
}

fn money_units(amount: f64) -> i64 {
    // `as i64` saturates, so a finite-but-absurd value (`{"amount":"1e300"}`,
    // which `num` accepts) used to print ¥92bn. The threshold is the saturation
    // point of `amount * 1e8` (i64::MAX / 1e8 ≈ ¥92.2bn), not a rounder number:
    // anything above it still saturates before the cast.
    if !amount.is_finite() || amount.abs() >= i64::MAX as f64 / 1e8 {
        return 0;
    }
    (amount * 1e8).round() as i64
}

/// Per-model accumulator that keeps first-seen order, so `by_model` reads the
/// same way as the C# Dictionary enumeration the parent UI was written against.
#[derive(Default)]
struct Models {
    list: Vec<ModelUsage>,
    index: HashMap<String, usize>,
}

impl Models {
    fn entry(&mut self, model: &str) -> &mut ModelUsage {
        let at = match self.index.get(model) {
            Some(at) => *at,
            None => {
                let at = self.list.len();
                self.list.push(ModelUsage {
                    model: model.to_string(),
                    display_name: base_display_name(model),
                    ..Default::default()
                });
                self.index.insert(model.to_string(), at);
                at
            }
        };
        &mut self.list[at]
    }
}

/// data.biz_data: an object for amount, a one-element array for cost. Both
/// shapes are tolerated on either endpoint (PLAN §5.2).
fn biz(root: &Value) -> Option<&Value> {
    let data = root.get("data").filter(|d| d.is_object())?;
    match data.get("biz_data") {
        Some(Value::Array(list)) => list.first(),
        Some(v @ Value::Object(_)) => Some(v),
        _ => None,
    }
}

/// The envelope `biz()` walks: `data.biz_data` present as an object or an array.
/// Separate from `biz()` because an *empty* array is a valid "no usage" answer
/// (and `biz()` returns `None` for it), while a missing or renamed field is not.
///
/// `pub(crate)` so the usage fetch can reject a wrong-shaped 2xx *before* it
/// remembers that base: a remembered bad base fails every poll and can only be
/// cleared by deleting the endpoints file.
pub(crate) fn has_usage_shape(root: &Value) -> bool {
    root.get("data")
        .filter(|d| d.is_object())
        .and_then(|d| d.get("biz_data"))
        .is_some_and(|b| b.is_object() || b.is_array())
}

/// A month document: the usual envelope, but not a "today" range document. The
/// two share `data.biz_data`, so the envelope alone accepts a range body on the
/// month URL — it parses to an all-zero month, is cached, and the fetch
/// remembers that base (PLAN §5.2: the shape guard must be per document). A
/// legitimate empty month (`{"biz_data":{}}` / `[]`) carries neither range
/// shape, so it still passes.
///
/// Unlike the range pair (`has_amount_range_shape` / `has_cost_range_shape`),
/// this predicate cannot tell the amount and cost month documents apart: both
/// are `biz_data` + `total[]`, and the parser deliberately tolerates either
/// container (`usage_tolerates_cost_object_shape`). A wrong document answered on
/// the other URL would be misread as money/tokens; that risk is recorded in
/// PLAN §5.2 as a known residual instead of dropping the compatibility.
pub(crate) fn has_month_usage_shape(root: &Value) -> bool {
    has_usage_shape(root) && !has_amount_range_shape(root) && !has_cost_range_shape(root)
}

/// Walk biz.<section>[]: each item is {model, usage:[{type, amount}]}.
fn model_entries(biz: Option<&Value>, section: &str) -> Vec<(String, Vec<(String, f64)>)> {
    let mut out = Vec::new();
    let Some(list) = biz.and_then(|b| b.get(section)).and_then(Value::as_array) else {
        return out;
    };
    for item in list {
        out.push((model_of(item), entries_of(item.get("usage"))));
    }
    out
}

/// A 2xx from `/usage/by_api_key/amount` is only "today" when it is the *amount*
/// document: `series[]` (either at `biz_data.series` or `biz_data.data[0].series`)
/// whose buckets speak `usage`. The two endpoints share the envelope, so the
/// document has to be told apart by what a bucket carries — an amount document
/// answered on the cost URL would otherwise pass, be remembered as the base, and
/// print a confident `today ¥0.00` under a fresh timestamp, which is the defect
/// this whole split exists for (PLAN §5.2, §6.4).
pub(crate) fn has_amount_range_shape(root: &Value) -> bool {
    range_shape(root, |bucket| {
        bucket.get("usage").is_some_and(Value::is_object)
    })
}

/// The cost document's counterpart: buckets carry `cost`.
pub(crate) fn has_cost_range_shape(root: &Value) -> bool {
    range_shape(root, |bucket| bucket.get("cost").is_some())
}

/// `build` says what one bucket of the expected document must carry. A document
/// with an empty `series` array is legitimate — a zero-usage day — and cannot be
/// told apart from the other endpoint's answer; accepting it is harmless because
/// there is nothing to read out of it. Per-model rows may also be bucket-less
/// (the console enumerates models, it does not omit idle ones; the live cost
/// fixture's `deepseek-chat` row carries `buckets: []`), so an all-empty
/// document is accepted too — but only while the rows still carry the `buckets`
/// array itself. A renamed `<key>` in place of `buckets` is shape drift and must
/// fail, or a future shape change would read as a quiet day under a fresh
/// timestamp; so are buckets that exist and speak the other endpoint's key.
fn range_shape(root: &Value, build: impl Fn(&Value) -> bool) -> bool {
    let Some(series) = biz(root).and_then(range_series) else {
        return false;
    };
    if series.is_empty() {
        return true;
    }
    let mut any_buckets_key = false;
    let mut any_bucket = false;
    for s in series {
        if s.get("buckets").is_some_and(Value::is_array) {
            any_buckets_key = true;
        }
        for bucket in buckets_of(s) {
            any_bucket = true;
            if build(bucket) {
                return true;
            }
        }
    }
    any_buckets_key && !any_bucket
}

/// The range document's per-model series. `amount` puts it at `biz.series`,
/// `cost` nests it under `biz.data[0].series`; an empty `data` array is the
/// zero-usage answer, not a missing document.
fn range_series(biz: &Value) -> Option<&[Value]> {
    if let Some(list) = biz.get("series").and_then(Value::as_array) {
        return Some(list);
    }
    let items = biz.get("data")?.as_array()?;
    match items.first() {
        Some(item) => item
            .get("series")
            .and_then(Value::as_array)
            .map(Vec::as_slice),
        None => Some(&[]),
    }
}

/// Today's per-model totals from the console's range endpoint (PLAN §5.2).
#[derive(Default)]
pub struct TodayUsage {
    pub by_model: Vec<ModelToday>,
}

/// One model's local-day totals. Both fields are summed over the whole window,
/// so a day split into one bucket per hour (or one per API key) reads as one row.
#[derive(Default)]
pub struct ModelToday {
    pub model: String,
    pub tokens: i64,
    pub cost: f64,
}

/// Parse `/usage/by_api_key/{amount,cost}?start=&end=&tz=` for one local day.
///
/// The month payload cannot answer "today": its `days[]` rows are UTC dates, so
/// between 00:00 and 08:00 local (UTC+8) the local day's usage is still filed
/// under yesterday, and the row named today is the pre-created empty one
/// (measured 2026-12-03: the console said ¥2.84 / 295 calls / 68,711,520 tokens
/// for "今天", all of it in the UTC row for 12-02). The console's own "today"
/// tab asks this endpoint with the local midnight, +24 h and the offset in
/// seconds, and this reproduces its numbers exactly.
pub fn parse_today(amount_json: &str, cost_json: &str) -> Result<TodayUsage, serde_json::Error> {
    use serde::de::Error as _;
    let amount_root: Value = serde_json::from_str(amount_json)?;
    let cost_root: Value = serde_json::from_str(cost_json)?;
    if !has_amount_range_shape(&amount_root) || !has_cost_range_shape(&cost_root) {
        return Err(serde_json::Error::custom("not a today payload"));
    }
    let mut models = TodayModels::default();

    // amount: series[].buckets[].usage{"TYPE": number}. REQUEST is a call count,
    // not tokens, exactly as in the month payload. A series with no buckets is
    // still a model the console reported, so it keeps an all-zero row — the same
    // tolerance the month payload grants an empty `usage[]`.
    for series in biz(&amount_root).and_then(range_series).unwrap_or_default() {
        let model = model_of(series);
        models.entry(&model);
        for bucket in buckets_of(series) {
            let Some(usage) = bucket.get("usage").and_then(Value::as_object) else {
                continue;
            };
            for (token_type, amount) in usage {
                if token_type == "REQUEST" {
                    continue;
                }
                let row = models.entry(&model);
                row.tokens = row.tokens.saturating_add(tokens(num(Some(amount))));
            }
        }
    }
    // cost: series[].buckets[].cost, already yuan as a decimal string.
    for series in biz(&cost_root).and_then(range_series).unwrap_or_default() {
        let model = model_of(series);
        models.entry(&model);
        for bucket in buckets_of(series) {
            let cost = num(bucket.get("cost"));
            models.entry(&model).cost += cost.max(0.0);
        }
    }
    // Same quantum rule as the month aggregates: snap per model, so the total
    // equals the sum of the rows the pane draws.
    for row in &mut models.list {
        row.cost = snap_money(row.cost);
    }
    Ok(TodayUsage {
        by_model: models.list,
    })
}

/// Fold `parse_today`'s answer into a month payload. A model the month `total[]`
/// never mentioned still gets a row: the range endpoint aggregates the same
/// console, and dropping a model that was used today would be worse than drawing
/// it with a zero month.
pub fn apply_today(usage: &mut UsageInfo, today: &TodayUsage) {
    for row in &today.by_model {
        match usage.by_model.iter_mut().find(|m| m.model == row.model) {
            Some(m) => {
                m.today_tokens = row.tokens;
                m.today_cost = row.cost;
            }
            None => usage.by_model.push(ModelUsage {
                model: row.model.clone(),
                display_name: base_display_name(&row.model),
                today_tokens: row.tokens,
                today_cost: row.cost,
                ..Default::default()
            }),
        }
    }
    // The totals are the sum of the snapped rows, in money units, so the summary
    // line cannot drift from the cards by a last-bit f64 error.
    let mut tokens = 0i64;
    let mut cost_units = 0i64;
    for m in &usage.by_model {
        tokens = tokens.saturating_add(m.today_tokens);
        cost_units = cost_units.saturating_add(money_units(m.today_cost));
    }
    usage.today_tokens = tokens;
    usage.today_cost = cost_units as f64 / 1e8;
}

/// `series[].buckets[]`; a missing or renamed list reads as no usage.
fn buckets_of(series: &Value) -> &[Value] {
    series
        .get("buckets")
        .and_then(Value::as_array)
        .map(Vec::as_slice)
        .unwrap_or(&[])
}

/// Per-model accumulator that keeps first-seen order, matching `Models`.
#[derive(Default)]
struct TodayModels {
    list: Vec<ModelToday>,
    index: HashMap<String, usize>,
}

impl TodayModels {
    fn entry(&mut self, model: &str) -> &mut ModelToday {
        let at = match self.index.get(model) {
            Some(at) => *at,
            None => {
                let at = self.list.len();
                self.list.push(ModelToday {
                    model: model.to_string(),
                    ..Default::default()
                });
                self.index.insert(model.to_string(), at);
                at
            }
        };
        &mut self.list[at]
    }
}

fn model_of(item: &Value) -> String {
    item.get("model")
        .and_then(Value::as_str)
        .unwrap_or("unknown")
        .to_string()
}

fn entries_of(usage: Option<&Value>) -> Vec<(String, f64)> {
    let mut out = Vec::new();
    let Some(list) = usage.and_then(Value::as_array) else {
        return out;
    };
    for entry in list {
        let token_type = entry
            .get("type")
            .and_then(Value::as_str)
            .unwrap_or("")
            .to_string();
        out.push((token_type, num(entry.get("amount"))));
    }
    out
}

/// Number-or-string -> finite f64, anything else -> 0. The server always sends
/// a dot decimal, and Rust's float parser is locale-independent.
/// Non-finite input ("NaN", "inf") is rejected the way C#'s TryParse rejects it:
/// a NaN must never reach the UI as a null serialized double.
fn num(v: Option<&Value>) -> f64 {
    let parsed = match v {
        Some(Value::String(s)) => s.trim().parse::<f64>().ok(),
        Some(Value::Number(n)) => n.as_f64(),
        _ => None,
    };
    parsed.filter(|x| x.is_finite()).unwrap_or(0.0)
}

/// Token counts. `round_ties_even` is exactly .NET's default Math.Round
/// (MidpointRounding.ToEven); token counts never land on .5, but the port keeps
/// C# semantics so no payload can drift from the WPF reference.
/// `as i64` saturates instead of overflowing on a hostile huge value, but a
/// negative amount would saturate to `i64::MIN` and print as a giant negative
/// in the pane; the Kimi parser clamps at 0 for the same reason.
fn tokens(amount: f64) -> i64 {
    amount.max(0.0).round_ties_even() as i64
}

/// Ids known when this build shipped. This is only an offline bootstrap: an
/// official name from `GET api.deepseek.com/models` always wins, so a vendor
/// rename reaches the panel without a new release (PLAN §6.1).
fn static_display_name(model: &str) -> Option<&'static str> {
    match model {
        "deepseek-v4-pro" => Some("V4 Pro"),
        "deepseek-v4-flash" => Some("V4 Flash"),
        "deepseek-chat" => Some("Chat"),
        "deepseek-reasoner" => Some("Reasoner"),
        _ => None,
    }
}

/// Static table -> rule-derived -> raw id. `client::apply_display_names` puts
/// the official name in front of this once `/models` has been read.
/// Derivation only touches `deepseek-*` ids: aggregate console rows
/// (`A & B`) and foreign ids are display strings already, and mangling them
/// would be worse than showing the raw id (PLAN §6.1).
pub fn base_display_name(model: &str) -> String {
    if let Some(name) = static_display_name(model) {
        return name.to_string();
    }
    // A console aggregate row ("A & B") is already a display string; real ids
    // never contain whitespace.
    if model.contains(char::is_whitespace) {
        return model.to_string();
    }
    let Some(rest) = model.strip_prefix("deepseek-") else {
        return model.to_string();
    };
    let derived = derive_display_name(rest);
    if derived.is_empty() {
        model.to_string()
    } else {
        derived
    }
}

/// `v4-pro` -> `V4 Pro`, `flash` -> `Flash`, `chat-20250324` -> `Chat`.
fn derive_display_name(rest: &str) -> String {
    strip_revision_suffix(rest)
        .split('-')
        .filter(|part| !part.is_empty())
        .map(capitalize)
        .collect::<Vec<_>>()
        .join(" ")
}

/// Drop trailing `-0` revision markers and date stamps (`-20250324`,
/// `-2025-03-24`): they carry no display value (PLAN §6.1).
fn strip_revision_suffix(s: &str) -> &str {
    let mut end = s.len();
    loop {
        let cur = &s[..end];
        let Some((head, tail)) = cur.rsplit_once('-') else {
            return cur;
        };
        if tail == "0" || is_date_stamp(tail) {
            end = head.len();
            continue;
        }
        // The dash-separated date form needs all three groups removed together.
        if tail.len() == 2 && is_digits(tail) {
            if let Some((h2, month)) = head.rsplit_once('-') {
                if month.len() == 2 && is_digits(month) {
                    if let Some((h3, year)) = h2.rsplit_once('-') {
                        if year.len() == 4 && is_digits(year) {
                            end = h3.len();
                            continue;
                        }
                    }
                }
            }
        }
        return cur;
    }
}

fn is_date_stamp(s: &str) -> bool {
    s.len() == 8 && is_digits(s)
}

fn is_digits(s: &str) -> bool {
    !s.is_empty() && s.bytes().all(|b| b.is_ascii_digit())
}

fn capitalize(part: &str) -> String {
    let mut chars = part.chars();
    match chars.next() {
        None => String::new(),
        Some(first) => first.to_uppercase().chain(chars).collect(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::Local;

    // A negative token count is not something the console produces, but a
    // hostile or broken payload must not saturate to i64::MIN and print as a
    // giant negative (the Kimi parser clamps at 0 for the same reason).
    #[test]
    fn a_negative_token_count_is_clamped_to_zero() {
        assert_eq!(tokens(-1.0), 0);
        assert_eq!(tokens(-1e19), 0);
        assert_eq!(tokens(2.5), 2, "ties-to-even is unchanged");
        assert_eq!(tokens(3.5), 4, "ties-to-even is unchanged");
    }

    // The clamp is applied per entry on both the month and the today path; a
    // negative amount must not print as a huge negative or inflate a total.
    #[test]
    fn negative_month_amounts_are_clamped_to_zero() {
        let payload = r#"{"code":0,"data":{"biz_data":{"total":[{"model":"m","usage":[{"type":"PROMPT_TOKEN","amount":"-1.5"}]}]}}}"#;
        let usage = parse_usage(payload, payload).expect("a month shape");
        assert_eq!(usage.month_tokens, 0);
        assert_eq!(usage.month_cost, 0.0);
    }

    #[test]
    fn negative_today_amounts_are_clamped_to_zero() {
        let amount = r#"{"code":0,"data":{"biz_data":{"series":[{"model":"m","buckets":[{"usage":{"PROMPT_TOKEN":-5}}]}]}}}"#;
        let cost = r#"{"code":0,"data":{"biz_data":{"data":[{"series":[{"model":"m","buckets":[{"time":1,"cost":-2.5}]}]}]}}}"#;
        let today = parse_today(amount, cost).expect("a today shape");
        let row = today
            .by_model
            .iter()
            .find(|row| row.model == "m")
            .expect("the model row");
        assert_eq!(row.tokens, 0);
        assert_eq!(row.cost, 0.0);
    }

    // Ported from deepseek-planbar/tray-wpf/FixtureTests.cs. The fixtures are
    // inert JSON under src-tauri/tests/fixtures/ (cargo only compiles
    // tests/*.rs), so include_str! keeps them inside the test binary.
    const BALANCE_OK: &str = include_str!("../../tests/fixtures/balance_ok.json");
    const AMOUNT_OK: &str = include_str!("../../tests/fixtures/amount_ok.json");
    const AMOUNT_SPARSE: &str = include_str!("../../tests/fixtures/amount_sparse.json");
    const COST_OK: &str = include_str!("../../tests/fixtures/cost_ok.json");
    // The console's `/usage/by_api_key/{amount,cost}` shape, copied from the
    // live responses of 2026-12-03 (values changed; the shape did not).
    const AMOUNT_TODAY: &str = include_str!("../../tests/fixtures/amount_today.json");
    const COST_TODAY: &str = include_str!("../../tests/fixtures/cost_today.json");

    /// A 200 that is not the console's usage envelope must fail, not parse to an
    /// all-zero month: the zero would overwrite the last-good cache and the fetch
    /// remembers the base before parsing (PLAN §6.4).
    #[test]
    fn a_usage_payload_without_the_envelope_is_rejected() {
        let empty = r#"{"code":0,"data":{}}"#;
        assert!(parse_usage(empty, empty).is_err(), "missing biz_data");
        let renamed = r#"{"code":0,"data":{"rows":[]}}"#;
        assert!(parse_usage(renamed, renamed).is_err(), "renamed field");
        // `biz_data` present but empty is the legitimate "nothing this month".
        let none = r#"{"code":0,"data":{"biz_data":{}}}"#;
        assert!(parse_usage(none, none).is_ok(), "empty month is valid");
        // An empty array is the other shape the cost endpoint uses.
        let list = r#"{"code":0,"data":{"biz_data":[]}}"#;
        assert!(parse_usage(list, list).is_ok(), "empty array is valid");
    }

    /// The month URL must reject a "today" range document: both carry the same
    /// `data.biz_data` envelope, and accepting one parsed it as an all-zero
    /// month, cached the zero and remembered that base (PLAN §5.2).
    #[test]
    fn a_range_document_on_the_month_url_is_rejected() {
        let amount: Value = serde_json::from_str(AMOUNT_TODAY).expect("range fixture");
        let cost: Value = serde_json::from_str(COST_TODAY).expect("range fixture");
        assert!(has_usage_shape(&amount), "the envelope is shared by design");
        assert!(!has_month_usage_shape(&amount));
        assert!(!has_month_usage_shape(&cost));
        assert!(parse_usage(AMOUNT_TODAY, COST_TODAY).is_err());
    }

    /// PLAN §6.4 layer 4: all-zero aggregates are suspicious only when the raw
    /// month body still carries model values. A quiet month's all-zero
    /// placeholder rows, and a REQUEST-only body, are normal answers.
    #[test]
    fn an_all_zero_usage_is_flagged_only_when_the_body_carries_values() {
        let parsed = parse_usage(AMOUNT_OK, COST_OK).expect("fixtures parse");
        assert!(
            !usage_looks_unparsed(AMOUNT_OK, COST_OK, &parsed),
            "a parsed month must not be flagged"
        );
        let zero = UsageInfo::default();
        assert!(
            usage_looks_unparsed(AMOUNT_OK, COST_OK, &zero),
            "zero totals beside real values are the drift signal"
        );

        let placeholders = r#"{"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"PROMPT_CACHE_HIT_TOKEN","amount":"0"},
            {"type":"RESPONSE_TOKEN","amount":"0"}]}]}}}"#;
        assert!(
            !usage_looks_unparsed(placeholders, placeholders, &zero),
            "an all-zero placeholder month is a legitimate answer"
        );

        let requests_only = r#"{"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"REQUEST","amount":"12"}]}]}}}"#;
        assert!(
            !usage_looks_unparsed(requests_only, requests_only, &zero),
            "REQUEST counts requests, not usage"
        );

        // A renamed carrier still counts: the detector must not hide the drift
        // it exists for.
        let renamed = r#"{"data":{"biz_data":{"total":[{"model":"m","items":[
            {"type":"RESPONSE_TOKEN","amount":"1000"}]}]}}}"#;
        assert!(
            usage_looks_unparsed(renamed, renamed, &zero),
            "a renamed usage array must still expose the values"
        );

        // A working today half must not silence a broken month: the detector
        // reads the month bodies only. The 1st-of-month boundary (month zero,
        // today positive) needs no exception — its month body carries no
        // positive `total` rows, so it cannot fire.
        let today_only = UsageInfo {
            today_tokens: 1,
            ..Default::default()
        };
        assert!(usage_looks_unparsed(AMOUNT_OK, COST_OK, &today_only));

        // `days[]` is deliberately never aggregated, so a positive row there is
        // not evidence of a broken month.
        let zero_total_with_days = r#"{"data":{"biz_data":{"total":[
            {"model":"m","usage":[{"type":"RESPONSE_TOKEN","amount":"0"}]}],
            "days":[{"date":"2000-01-01","data":[{"model":"m","usage":[
            {"type":"RESPONSE_TOKEN","amount":"999"}]}]}]}}}"#;
        assert!(
            !usage_looks_unparsed(zero_total_with_days, zero_total_with_days, &zero),
            "days[] carries out-of-month rows by design"
        );
    }

    /// Fixtures mark "today" with @@TODAY@@ so the day-aggregation assertions
    /// do not depend on when the suite runs.
    fn fixture(raw: &str) -> String {
        raw.replace("@@TODAY@@", &Local::now().format("%Y-%m-%d").to_string())
    }

    fn close(a: f64, b: f64) -> bool {
        (a - b).abs() < 1e-6
    }

    fn model<'a>(u: &'a UsageInfo, id: &str) -> &'a ModelUsage {
        u.by_model
            .iter()
            .find(|m| m.model == id)
            .unwrap_or_else(|| panic!("model {id} missing from by_model"))
    }

    #[test]
    fn balance_fixture() {
        let b = parse_balance(&fixture(BALANCE_OK)).expect("balance parses");
        assert!(b.is_available);
        assert_eq!(b.currency, "CNY");
        assert_eq!(b.total, 100.00);
        assert_eq!(b.granted, 50.00);
        assert_eq!(b.topped_up, 50.00);
    }

    #[test]
    fn a_200_that_is_not_a_balance_is_a_parse_error() {
        // The platform answers 200 with its error envelope; a gateway can answer
        // 200 with anything. Both used to parse as "¥0.00, unavailable", which
        // overwrote the cache and let a refused API key pass verification.
        for body in [
            r#"{"code":40003,"msg":"Authorization Failed","data":null}"#,
            r#"{"error":{"message":"Authentication Fails"}}"#,
            "{}",
        ] {
            assert!(
                parse_balance(body).is_err(),
                "accepted a non-balance body: {body}"
            );
        }
        // An account with no balance block at all still parses: the platform
        // always sends `is_available`, and that is what decides the card.
        let empty = parse_balance(r#"{"is_available":false}"#).expect("shape is a balance");
        assert!(!empty.is_available);
        assert_eq!(empty.total, 0.0);
    }

    #[test]
    fn usage_fixture() {
        let u = parse_usage(&fixture(AMOUNT_OK), &fixture(COST_OK)).expect("usage parses");
        assert_eq!(
            u.by_model.len(),
            2,
            "two models, the placeholder row is not invented"
        );

        let pro = model(&u, "deepseek-v4-pro");
        assert_eq!(pro.month_tokens, 1_330_000);
        assert_eq!(pro.month_requests, 1_200);
        assert!(close(pro.cache_hit_rate.expect("pro hit rate"), 80.0));
        assert_eq!(pro.month_cost, 2.50, "REQUEST is not money");
        assert_eq!(pro.display_name, "V4 Pro");

        let flash = model(&u, "deepseek-v4-flash");
        assert_eq!(flash.month_tokens, 1_120_000);
        assert!(close(flash.cache_hit_rate.expect("flash hit rate"), 50.0));
        assert_eq!(flash.month_cost, 0.50);
        assert_eq!(flash.display_name, "V4 Flash");

        assert_eq!(u.month_tokens, 2_450_000);
        assert_eq!(u.month_requests, 4_200);
        assert_eq!(u.month_cost, 3.00);
        assert_eq!(u.today_tokens, 0);
        assert_eq!(u.today_cost, 0.0);
        assert!(close(
            u.cache_hit_rate.expect("total hit rate"),
            200.0 / 3.0
        ));
    }

    /// The month payload still carries `days[]`, and its "@@TODAY@@" row is the
    /// bait: those rows are UTC dates, so counting them is exactly the defect
    /// this split exists for (PLAN §5.2). Today only comes from the range
    /// endpoint, even when the month payload looks like it has the answer.
    #[test]
    fn the_month_payloads_days_rows_never_become_today() {
        let u = parse_usage(&fixture(AMOUNT_OK), &fixture(COST_OK)).expect("usage parses");
        assert_eq!(u.today_tokens, 0);
        assert_eq!(u.today_cost, 0.0);
        assert_eq!(model(&u, "deepseek-v4-pro").today_tokens, 0);
        assert_eq!(model(&u, "deepseek-v4-flash").today_cost, 0.0);
    }

    #[test]
    fn usage_sparse_fixture_keeps_defaults() {
        let u = parse_usage(&fixture(AMOUNT_SPARSE), &fixture(COST_OK)).expect("sparse parses");
        let pro = model(&u, "deepseek-v4-pro");
        assert_eq!(pro.cache_hit_rate, None, "no usage[] means no hit rate");
        assert_eq!(
            model(&u, "deepseek-v4-flash").month_tokens,
            42,
            "a typeless entry still counts"
        );
    }

    /// The range endpoint's answers are one row per API key *and* model, one
    /// bucket per hour: a model used from two keys and across two hours is one
    /// number per model, and REQUEST is not a token count.
    #[test]
    fn today_range_fixture_aggregates_per_model() {
        let today = parse_today(AMOUNT_TODAY, COST_TODAY).expect("today parses");
        let pro = today
            .by_model
            .iter()
            .find(|m| m.model == "deepseek-v4-pro")
            .expect("pro row");
        assert_eq!(pro.tokens, 17_500, "two keys and two hours, minus REQUEST");
        assert!(close(pro.cost, 0.35), "got {}", pro.cost);

        let flash = today
            .by_model
            .iter()
            .find(|m| m.model == "deepseek-v4-flash")
            .expect("flash row");
        assert_eq!(flash.tokens, 9_500);
        assert!(close(flash.cost, 0.08), "got {}", flash.cost);

        // A series with no buckets is a zero row, the same tolerance the month
        // payload grants an empty usage[]; `visible_models` drops it later.
        let chat = today
            .by_model
            .iter()
            .find(|m| m.model == "deepseek-chat")
            .expect("empty series still gets a row");
        assert_eq!(chat.tokens, 0);
        assert_eq!(chat.cost, 0.0);
    }

    #[test]
    fn today_is_folded_into_the_month_payload() {
        let mut usage = parse_usage(&fixture(AMOUNT_OK), &fixture(COST_OK)).expect("month parses");
        let today = parse_today(AMOUNT_TODAY, COST_TODAY).expect("today parses");
        apply_today(&mut usage, &today);

        let pro = model(&usage, "deepseek-v4-pro");
        assert_eq!(pro.today_tokens, 17_500);
        assert!(close(pro.today_cost, 0.35));
        assert_eq!(pro.month_tokens, 1_330_000, "the month half is untouched");
        assert_eq!(
            usage.today_tokens, 27_000,
            "the summary is the sum of the rows"
        );
        assert!(close(usage.today_cost, 0.43), "got {}", usage.today_cost);
        assert_eq!(
            usage.by_model.len(),
            3,
            "the range endpoint's zero row is carried, not drawn"
        );
        assert!(
            usage
                .visible_models()
                .iter()
                .all(|m| m.model != "deepseek-chat"),
            "an all-zero row never reaches the pane"
        );
    }

    /// A model the month `total[]` never mentioned (a fresh model, or a month
    /// rollover mid-poll) still gets a row: dropping it would hide today's usage.
    #[test]
    fn a_model_used_only_today_still_gets_a_row() {
        let empty_month = r#"{"code":0,"data":{"biz_data":{}}}"#;
        let mut usage = parse_usage(empty_month, empty_month).expect("empty month parses");
        let today = parse_today(AMOUNT_TODAY, COST_TODAY).expect("today parses");
        apply_today(&mut usage, &today);

        let pro = model(&usage, "deepseek-v4-pro");
        assert_eq!(pro.month_tokens, 0);
        assert_eq!(pro.today_tokens, 17_500);
        assert_eq!(pro.display_name, "V4 Pro", "the derived name is applied");
        assert_eq!(usage.today_tokens, 27_000);
        assert!(close(usage.today_cost, 0.43));
    }

    /// Both endpoints share the `data.biz_data` envelope, so a soft-200 month
    /// document at the range URL would otherwise read as "¥0.00 today" under a
    /// fresh timestamp — the exact readout this split exists to stop.
    #[test]
    fn a_month_document_is_not_a_today_document() {
        assert!(parse_today(&fixture(AMOUNT_OK), &fixture(COST_OK)).is_err());
        assert!(parse_today(AMOUNT_TODAY, &fixture(COST_OK)).is_err());
        let envelope = r#"{"code":40003,"msg":"Authorization Failed","data":null}"#;
        assert!(parse_today(envelope, envelope).is_err());

        let amount: Value = serde_json::from_str(AMOUNT_TODAY).expect("fixture is JSON");
        let month: Value = serde_json::from_str(AMOUNT_OK).expect("fixture is JSON");
        assert!(has_amount_range_shape(&amount));
        assert!(!has_cost_range_shape(&amount));
        assert!(!has_amount_range_shape(&month));
        assert!(!has_cost_range_shape(&month));
    }

    /// The two range endpoints answer with different documents on the same
    /// envelope, so each URL has to demand its own: an amount document accepted
    /// on the cost URL would be remembered as that base and print ¥0.00 today.
    #[test]
    fn one_range_document_is_not_the_other() {
        assert!(parse_today(AMOUNT_TODAY, AMOUNT_TODAY).is_err());
        assert!(parse_today(COST_TODAY, COST_TODAY).is_err());

        let amount: Value = serde_json::from_str(AMOUNT_TODAY).expect("fixture is JSON");
        let cost: Value = serde_json::from_str(COST_TODAY).expect("fixture is JSON");
        assert!(has_amount_range_shape(&amount));
        assert!(!has_cost_range_shape(&amount));
        assert!(has_cost_range_shape(&cost));
        assert!(!has_amount_range_shape(&cost));
    }

    /// The zero-usage answer is present-but-empty, not absent: today is empty,
    /// and that is a success.
    #[test]
    fn a_zero_day_is_an_empty_today_not_an_error() {
        let amount = r#"{"code":0,"data":{"biz_data":{"series":[]}}}"#;
        let cost = r#"{"code":0,"data":{"biz_data":{"data":[{"series":[]}]}}}"#;
        let today = parse_today(amount, cost).expect("zero day parses");
        assert!(today.by_model.is_empty());
        // An empty `data` array is the same answer, not a missing document.
        let empty_data = r#"{"code":0,"data":{"biz_data":{"data":[]}}}"#;
        assert!(parse_today(amount, empty_data).is_ok());
    }

    /// A zero-usage day does not have to answer `series: []`: the console may
    /// list models whose `buckets` array is present but empty (the cost
    /// fixture's `deepseek-chat` row is a live example). Both guards must
    /// accept that shape — otherwise the whole usage fetch fails with
    /// `parse-error` on exactly the quiet days the pane exists to report as
    /// zero — while a renamed/missing `buckets` key or buckets speaking the
    /// other endpoint's key are still drift.
    #[test]
    fn an_idle_day_may_list_empty_model_rows() {
        let amount_idle = serde_json::json!({"code":0,"data":{"biz_data":{"series":[
            {"model":"deepseek-v4-pro","buckets":[]},
            {"model":"deepseek-chat","buckets":[]}
        ]}}});
        let cost_idle = serde_json::json!({"code":0,"data":{"biz_data":{"data":[{"series":[
            {"model":"deepseek-v4-pro","buckets":[]}
        ]}]}}});
        assert!(has_amount_range_shape(&amount_idle));
        assert!(has_cost_range_shape(&cost_idle));
        // Nothing to read, so the idle shapes cross-accept; content of the
        // wrong key still fails the guard that exists for the ¥0.00 defect.
        assert!(has_cost_range_shape(&amount_idle));
        assert!(has_amount_range_shape(&cost_idle));

        let amount_with_content = serde_json::json!({"code":0,"data":{"biz_data":{"series":[
            {"model":"a","buckets":[{"usage":{"INPUT":1}}]}
        ]}}});
        let cost_with_content = serde_json::json!({"code":0,"data":{"biz_data":{"data":[{"series":[
            {"model":"a","buckets":[{"cost":"0.1"}]}
        ]}]}}});
        assert!(!has_cost_range_shape(&amount_with_content));
        assert!(!has_amount_range_shape(&cost_with_content));

        // Idle rows still carry the `buckets` array itself. A rename of that
        // key is shape drift, not a quiet day — it must fail or a future shape
        // change would surface as `today ¥0.00` under a fresh timestamp.
        let renamed = serde_json::json!({"code":0,"data":{"biz_data":{"series":[
            {"model":"a","bucket":[]}
        ]}}});
        let missing = serde_json::json!({"code":0,"data":{"biz_data":{"series":[
            {"model":"a"}
        ]}}});
        assert!(!has_amount_range_shape(&renamed));
        assert!(!has_cost_range_shape(&renamed));
        assert!(!has_amount_range_shape(&missing));
        assert!(!has_cost_range_shape(&missing));
    }

    #[test]
    fn usage_tolerates_cost_object_shape() {
        // cost's biz_data degrades to an object: still two models, no panic.
        let u = parse_usage(&fixture(AMOUNT_OK), &fixture(AMOUNT_OK)).expect("object shape parses");
        assert_eq!(u.by_model.len(), 2);
    }

    #[test]
    fn money_aggregates_are_snapped_to_the_console_quantum() {
        // Two 8-decimal money entries. Summed raw, f64 drifts in the last bits;
        // the pane has to print the same number the console does.
        let cost = r#"{
            "data": { "biz_data": { "total": [
                { "model": "deepseek-chat", "usage": [
                    { "type": "RESPONSE_TOKEN", "amount": "24.27987071" },
                    { "type": "RESPONSE_TOKEN", "amount": "0.00000001" }
                ] }
            ] } }
        }"#;
        let u = parse_usage(cost, cost).expect("parses");
        assert_eq!(u.by_model[0].month_cost, 24.27987072);
        assert_eq!(
            u.month_cost, u.by_model[0].month_cost,
            "the total must equal the sum of the cards"
        );
    }

    #[test]
    fn non_deepseek_id_passes_through() {
        assert_eq!(base_display_name("some-other-model"), "some-other-model");
        assert_eq!(
            base_display_name("deepseek-chat & deepseek-reasoner"),
            "deepseek-chat & deepseek-reasoner",
            "aggregate console rows are display strings already"
        );
    }

    #[test]
    fn derived_display_names() {
        assert_eq!(base_display_name("deepseek-v4-pro"), "V4 Pro");
        assert_eq!(base_display_name("deepseek-flash"), "Flash");
        assert_eq!(base_display_name("deepseek-chat-20250324"), "Chat");
        assert_eq!(base_display_name("deepseek-v3.2-2025-03-24"), "V3.2");
        assert_eq!(base_display_name("deepseek-v4-pro-0"), "V4 Pro");
        assert_eq!(
            base_display_name("deepseek-"),
            "deepseek-",
            "degenerate id stays raw"
        );
    }

    #[test]
    fn hostiles_cannot_produce_non_finite_numbers() {
        let payload = r#"{"data":{"biz_data":{"total":[
            {"model":"deepseek-chat","usage":[{"type":"RESPONSE_TOKEN","amount":"NaN"}]}
        ]}}}"#;
        let u = parse_usage(payload, payload).expect("hostile payload parses");
        assert_eq!(u.month_tokens, 0);
        assert!(u.month_cost.is_finite());
    }

    #[test]
    fn saturated_counters_cannot_wrap_the_hit_rate_into_no_data() {
        // `tokens()` saturates a finite but out-of-range amount ("1e19", past
        // i64::MAX) to i64::MAX, so two models add up to more than an i64 can
        // hold. An unsaturated sum wraps negative in release and the rate reads
        // as `None` — the pane would say "no data" on exactly the input the
        // saturation exists for.
        let payload = r#"{"data":{"biz_data":{"total":[
            {"model":"a","usage":[{"type":"PROMPT_CACHE_HIT_TOKEN","amount":"1e19"}]},
            {"model":"b","usage":[{"type":"PROMPT_CACHE_MISS_TOKEN","amount":"1e19"}]}
        ]}}}"#;
        let u = parse_usage(payload, payload).expect("hostile payload parses");
        let rate = u
            .cache_hit_rate
            .expect("both halves of the ratio are present");
        assert!(rate.is_finite(), "got {rate}");
        assert!((0.0..=100.0).contains(&rate), "got {rate}");
    }

    #[test]
    fn visible_models_filters_sorts_and_caps() {
        let mut u = UsageInfo::default();
        for (id, cost) in [
            ("m1", 1.0),
            ("m2", 0.0),
            ("m3", 4.0),
            ("m4", 2.0),
            ("m5", 3.0),
            ("m6", 5.0),
        ] {
            u.by_model.push(ModelUsage {
                model: id.to_string(),
                month_cost: cost,
                month_tokens: if cost > 0.0 { 1 } else { 0 },
                ..Default::default()
            });
        }
        let visible: Vec<&str> = u
            .visible_models()
            .iter()
            .map(|m| m.model.as_str())
            .collect();
        assert_eq!(
            visible,
            ["m6", "m3", "m5", "m4"],
            "zero row dropped, top 4 by cost"
        );
    }
}
