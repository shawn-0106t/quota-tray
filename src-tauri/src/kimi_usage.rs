// Kimi prompt-cache and decode-speed statistics from the local CLI session logs
// (PLAN §5.1).
//
// The quota API (`api.kimi.com/coding/v1/usages`) reports window percentages and
// the Extra Usage wallet only — it has no token numbers. The CLI's own session
// records do: every `usage.record` carries `inputCacheRead` / `inputCacheCreation`
// / `inputOther` / `output`, and every timed `event` carries the per-call
// `llmServerDecodeMs` / `llmServerFirstTokenMs` that turn output tokens into a
// speed. This module reads only those counters — never message content — and
// aggregates them into a 7-day window and today.
//
// The scan is incremental: each file keeps its byte offset, so a poll only reads
// what was appended since last time. A file that shrank was rewritten, and its
// contribution is dropped before rescanning it. The index lives in
// `config_dir()/kimi-usage.json` — this app's own scan memory, not an account
// fact: the two Quota Tray builds version that file differently, and a shared
// one made each build discard or mis-resume the other's cursor (REVIEW-REPORT
// M5). Both apps derive the same numbers from the same session logs, so the
// panes still agree.

use crate::state::AppState;
use chrono::{DateTime, Local, TimeZone};
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
use std::fs::{self, File};
use std::io::{BufRead, BufReader, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter, Manager};

const INDEX_FILE: &str = "kimi-usage.json";
/// Schema version of `kimi-usage.json`. One constant for both the reader and the
/// writer: bumping only the writer discards the index on every load, which turns
/// the incremental scan into a full re-read every other minute and reports an
/// all-zero window in between (HANDOFF archive, C1). v4: the per-file tail is a digest,
/// never a fragment of the session log.
const INDEX_V: u32 = 4;
/// Days kept per file. Long enough for the 7-day window plus a diagnosis, short
/// enough that the index cannot grow without bound.
const KEEP_DAYS: i32 = 30;
const WEEK_DAYS: i32 = 7;

/// One day's accumulation for one file. `serde(default)` so adding a counter
/// later degrades to a re-scan instead of failing the whole document and
/// throwing the incremental path away.
#[derive(Clone, Copy, Default, Serialize, Deserialize)]
// Same convention as `FileState` above: one file, one naming style. `default`
// keeps a future field addition a re-scan rather than a failed document.
#[serde(rename_all = "camelCase", default)]
struct Bucket {
    /// `inputCacheRead` — prompt tokens served from cache
    hit: u64,
    /// `inputCacheCreation` — tokens written into the cache (always 0 for Kimi
    /// today, kept so the formula survives a provider that starts reporting it)
    creation: u64,
    /// `inputOther` — uncached prompt tokens
    other: u64,
    /// `output` tokens
    out: u64,
    /// counted `usage.record` rows
    requests: u64,
    /// output tokens over timed calls (rate numerator)
    rate_out: u64,
    /// summed `llmServerDecodeMs` (rate denominator, milliseconds)
    decode_ms: f64,
    /// summed `llmServerFirstTokenMs`
    first_ms: f64,
    /// timed calls behind `decode_ms`
    calls: u64,
    /// timed calls that also reported a first-token time
    first_n: u64,
}

impl Bucket {
    fn add(&mut self, other: &Bucket) {
        self.hit = self.hit.saturating_add(other.hit);
        self.creation = self.creation.saturating_add(other.creation);
        self.other = self.other.saturating_add(other.other);
        self.out = self.out.saturating_add(other.out);
        self.requests = self.requests.saturating_add(other.requests);
        self.rate_out = self.rate_out.saturating_add(other.rate_out);
        self.decode_ms += other.decode_ms;
        self.first_ms += other.first_ms;
        self.calls = self.calls.saturating_add(other.calls);
        self.first_n = self.first_n.saturating_add(other.first_n);
    }
}

#[derive(Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
struct FileState {
    /// Bytes consumed so far; the next scan resumes here
    len: u64,
    /// FNV-1a digest (hex) of the last `TAIL_BYTES` bytes before `len`. A file
    /// that grew is usually an append, but an in-place rewrite that got *longer*
    /// would be read from inside the new content: the old tail counted twice,
    /// the new prefix never, and the corruption persisted in the index. A digest
    /// answers that question without keeping a fragment of the log line.
    tail: String,
    /// Modification time in ms, for cheap "did anything change" checks
    mtime_ms: i64,
    /// day key (`NaiveDate::num_days_from_ce`) -> bucket
    days: BTreeMap<i32, Bucket>,
}

#[derive(Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase", default)]
struct Index {
    v: u32,
    files: BTreeMap<String, FileState>,
}

/// One window's worth of numbers, shaped for the pane (PLAN §5.1).
#[derive(Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct CacheWindow {
    pub requests: u64,
    /// Percent, 0-100; `None` when no prompt tokens were seen
    pub hit_rate: Option<f64>,
    /// Output tokens per second of server decode time
    pub decode_tps: Option<f64>,
    /// Mean time to first token, milliseconds
    pub first_token_ms: Option<u64>,
    /// Calls behind the two speed figures
    pub calls: u64,
}

#[derive(Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct KimiUsage {
    pub week: CacheWindow,
    pub today: CacheWindow,
    pub scanned_at: DateTime<Local>,
    /// Diagnostics: session files seen and how long the last scan took
    pub files: usize,
    pub scan_ms: u64,
}

impl KimiUsage {
    /// Cheap change detector for the emit gate: the pane only needs an event
    /// when a number moved.
    pub fn signature(&self) -> (u64, u64, u64, u64) {
        (
            self.week.requests,
            self.today.requests,
            self.week.calls,
            self.today.calls,
        )
    }
}

/// One parsed line, reduced to the fields this module is allowed to see.
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Line {
    #[serde(default)]
    time: Option<i64>,
    #[serde(rename = "type", default)]
    kind: Option<String>,
    #[serde(default)]
    usage_scope: Option<String>,
    #[serde(default)]
    usage: Option<Counters>,
    #[serde(default)]
    event: Option<TimedEvent>,
}

#[derive(Deserialize, Default, Clone, Copy)]
#[serde(rename_all = "camelCase")]
struct Counters {
    #[serde(default)]
    input_cache_read: u64,
    #[serde(default)]
    input_cache_creation: u64,
    #[serde(default)]
    input_other: u64,
    #[serde(default)]
    output: u64,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct TimedEvent {
    #[serde(default)]
    usage: Option<Counters>,
    #[serde(default)]
    llm_server_decode_ms: Option<f64>,
    #[serde(default)]
    llm_server_first_token_ms: Option<f64>,
}

/// Fold one JSON line into the bucket for its own local day. One parse per line,
/// and the counting rules stay testable without touching the filesystem.
fn absorb(days: &mut BTreeMap<i32, Bucket>, bytes: &[u8]) -> bool {
    // Cheap gate before the JSON parser: most lines are conversation content.
    if !contains(bytes, b"\"usage\"") {
        return false;
    }
    let Ok(line) = serde_json::from_slice::<Line>(bytes) else {
        return false;
    };
    let Some(day) = line.time.and_then(day_key) else {
        return false;
    };
    let mut touched = false;
    let bucket = days.entry(day).or_default();
    // Per-request counters. `usageScope == "session"` rows are session totals and
    // would double count, and `message.meta.usage` copies the same numbers, so
    // only `usage.record` / `turn` is counted.
    if line.kind.as_deref() == Some("usage.record") && line.usage_scope.as_deref() == Some("turn") {
        if let Some(c) = line.usage {
            bucket.hit = bucket.hit.saturating_add(c.input_cache_read);
            bucket.creation = bucket.creation.saturating_add(c.input_cache_creation);
            bucket.other = bucket.other.saturating_add(c.input_other);
            bucket.out = bucket.out.saturating_add(c.output);
            bucket.requests = bucket.requests.saturating_add(1);
            touched = true;
        }
    }
    // Speed figures: the call timed its own decode step.
    if let Some(event) = line.event {
        if let (Some(c), Some(decode)) = (event.usage, event.llm_server_decode_ms) {
            // `serde_json` parses `1e999` as `+inf`; one such row would be
            // written into the index and pin TTFT at u64::MAX for 30 days.
            if decode.is_finite() && decode > 0.0 {
                bucket.rate_out = bucket.rate_out.saturating_add(c.output);
                bucket.decode_ms += decode;
                bucket.calls = bucket.calls.saturating_add(1);
                if let Some(first) = event.llm_server_first_token_ms {
                    if first.is_finite() && first > 0.0 {
                        bucket.first_ms += first;
                        bucket.first_n = bucket.first_n.saturating_add(1);
                    }
                }
                touched = true;
            }
        }
    }
    touched
}

fn contains(haystack: &[u8], needle: &[u8]) -> bool {
    haystack
        .windows(needle.len())
        .any(|window| window == needle)
}

fn now_ms() -> i64 {
    Local::now().timestamp_millis()
}

/// Local calendar day index, so "today" follows the user's clock, not UTC.
fn day_key(ms: i64) -> Option<i32> {
    // A 10-digit stamp is epoch *seconds*. Reading one as milliseconds lands in
    // 1970, where the index prune drops the bucket for good — the pane then shows
    // nothing, with no hint that the data was there (HANDOFF archive, #6).
    let ms = if (0..100_000_000_000).contains(&ms) {
        ms * 1000
    } else {
        ms
    };
    let dt = Local.timestamp_millis_opt(ms).single()?;
    Some(chrono::Datelike::num_days_from_ce(&dt.date_naive()))
}

fn index_path() -> PathBuf {
    // Not `shared_dir()`: the Slint shell writes its own `v: 1` index there, with
    // no `tail` field and no version check on load, so a shared file means every
    // switch between the builds throws the other one's cursor away — or resumes
    // from it without the rewritten-file guard (REVIEW-REPORT M5). A stale index
    // is rebuilt from the session logs, so the cost of the split is one rescan.
    crate::settings::config_dir().join(INDEX_FILE)
}

fn sessions_root() -> Option<PathBuf> {
    let home = crate::credentials::home_dir()?;
    Some(crate::credentials::kimi_home(&home).join("sessions"))
}

fn load_index() -> Index {
    fs::read_to_string(index_path())
        .ok()
        .map(|text| parse_index(&text))
        .unwrap_or_default()
}

/// The version field exists to be read: an unknown schema is discarded instead
/// of being interpreted with the wrong counter meanings. Split out of
/// `load_index` so a test can prove the writer's own output is accepted.
fn parse_index(text: &str) -> Index {
    match serde_json::from_str::<Index>(text) {
        Ok(index) if index.v == INDEX_V => index,
        _ => Index::default(),
    }
}

fn save_index(index: &Index, today: i32) {
    save_index_to(&index_path(), index, today);
}

/// The write itself, with its target as a parameter so a test can exercise the
/// whole path against a temp directory instead of the user's real index.
fn save_index_to(target: &Path, index: &Index, today: i32) {
    let mut pruned = Index {
        v: INDEX_V,
        files: BTreeMap::new(),
    };
    for (path, state) in &index.files {
        let days: BTreeMap<i32, Bucket> = state
            .days
            .iter()
            .filter(|(day, _)| **day >= today - KEEP_DAYS)
            .map(|(day, bucket)| (*day, *bucket))
            .collect();
        // Keep zero-length entries: dropping them made a live empty
        // `wire.jsonl` start from a fresh default every other tick, so the
        // index was rewritten on every walk. `scan_inner` prunes files that no
        // longer exist on the full pass.
        pruned.files.insert(
            path.clone(),
            FileState {
                len: state.len,
                tail: state.tail.clone(),
                mtime_ms: state.mtime_ms,
                days,
            },
        );
    }
    let Ok(json) = serde_json::to_string(&pruned) else {
        return;
    };
    // `write_atomic` derives its temp from this same path, so the rename can
    // never become a cross-directory operation (review major 1). The write is
    // best-effort, and losing it is visible: `scan_inner` reloads the index on
    // every pass, so without a landed file the odd `scan_known` tick starts from
    // an empty (or stale) index and the pane blinks to zero — which is exactly
    // what the split into two directories used to produce by accident.
    let _ = crate::settings::write_atomic(target, &json);
}

/// Bytes kept to prove the resume point still is where it was.
const TAIL_BYTES: u64 = 32;

/// Stable FNV-1a digest, hex-encoded. The index must never retain a fragment of
/// the session log: the tail is only an append/rewrite fingerprint, and a digest
/// answers the same question without the message bytes (SECURITY.md).
fn digest(bytes: &[u8]) -> String {
    let mut hash: u64 = 0xcbf2_9ce4_8422_2325;
    for byte in bytes {
        hash ^= u64::from(*byte);
        hash = hash.wrapping_mul(0x0000_0100_0000_01b3);
    }
    format!("{hash:016x}")
}

/// Digest of the `TAIL_BYTES` bytes ending at `end` (fewer at the start of a file).
fn tail_at(path: &Path, end: u64) -> String {
    use std::io::Read as _;
    let start = end.saturating_sub(TAIL_BYTES);
    let Ok(mut file) = File::open(path) else {
        return String::new();
    };
    if file.seek(SeekFrom::Start(start)).is_err() {
        return String::new();
    }
    let mut buf = Vec::new();
    if file.take(end - start).read_to_end(&mut buf).is_err() {
        return String::new();
    }
    digest(&buf)
}

/// Read whatever was appended to `path` since `state.len`, folding complete
/// lines only (a line still being written is left for the next pass).
fn scan_file(path: &Path, state: &mut FileState) -> bool {
    let Ok(meta) = fs::metadata(path) else {
        return false;
    };
    let len = meta.len();
    let mtime = meta
        .modified()
        .ok()
        .and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok())
        .map(|d| d.as_millis() as i64)
        .unwrap_or(0);
    if len == state.len && mtime == state.mtime_ms {
        return false;
    }
    let mut reset = false;
    if len <= state.len {
        // Truncated, or rewritten in place with the same length: the old
        // contribution no longer describes the file.
        state.days.clear();
        state.len = 0;
        reset = true;
    } else if !state.tail.is_empty() && tail_at(path, state.len) != state.tail {
        // Grew, but not by appending: the bytes already consumed are not where
        // they were, so resuming at `state.len` would land mid-record and count
        // the old tail twice.
        state.days.clear();
        state.len = 0;
        reset = true;
    }
    let Ok(mut file) = File::open(path) else {
        return reset;
    };
    if file.seek(SeekFrom::Start(state.len)).is_err() {
        return reset;
    }
    let mut reader = BufReader::new(file);
    let mut line = Vec::new();
    let mut pos = state.len;
    loop {
        line.clear();
        match reader.read_until(b'\n', &mut line) {
            Ok(0) => break,
            Ok(n) => {
                if line.last() != Some(&b'\n') {
                    // Partial trailing line: leave it for the next scan.
                    break;
                }
                absorb(&mut state.days, &line);
                pos += n as u64;
            }
            Err(_) => break,
        }
    }
    let changed = pos != state.len || reset;
    state.len = pos;
    state.tail = tail_at(path, pos);
    state.mtime_ms = mtime;
    changed
}

/// Walk the documented layout: `sessions/<workspace>/<session>/agents/<agent>/wire.jsonl`
/// (data-locations docs). Pruning to the three directories that can hold a log
/// keeps the walk off the thousands of `tasks/` / `logs/` entries, which is what
/// made a full pass cost a second on a large history.
fn collect_sessions(root: &Path, out: &mut Vec<PathBuf>) {
    let Ok(workspaces) = fs::read_dir(root) else {
        return;
    };
    for workspace in workspaces.flatten() {
        let Ok(sessions) = fs::read_dir(workspace.path()) else {
            continue;
        };
        for session in sessions.flatten() {
            let Ok(agents) = fs::read_dir(session.path().join("agents")) else {
                continue;
            };
            for agent in agents.flatten() {
                let wire = agent.path().join("wire.jsonl");
                if wire.is_file() {
                    out.push(wire);
                }
            }
        }
    }
    // Layout drift guard: if the documented shape ever stops matching, fall back
    // to a recursive search rather than reporting zero usage (PLAN §6 mindset).
    if out.is_empty() {
        collect_sessions_recursive(root, out);
    }
}

fn collect_sessions_recursive(root: &Path, out: &mut Vec<PathBuf>) {
    let Ok(entries) = fs::read_dir(root) else {
        return;
    };
    for entry in entries.flatten() {
        let path = entry.path();
        if path.is_dir() {
            collect_sessions_recursive(&path, out);
        } else if path.file_name().and_then(|n| n.to_str()) == Some("wire.jsonl") {
            out.push(path);
        }
    }
}

/// One pass. `walk` decides whether the session tree is rediscovered: walking
/// costs a second on a large history (thousands of directories), while statting
/// the files we already know costs milliseconds, so the loop walks every other
/// tick and stats in between.
fn scan_inner(walk: bool) -> KimiUsage {
    let started = std::time::Instant::now();
    let mut index = load_index();
    let today = day_key(now_ms()).unwrap_or(0);
    let mut dirty = false;

    if walk {
        if let Some(root) = sessions_root() {
            if root.is_dir() {
                let mut files = Vec::new();
                collect_sessions(&root, &mut files);
                for path in &files {
                    let key = path.to_string_lossy().to_string();
                    let state = index.files.entry(key).or_default();
                    if scan_file(path, state) {
                        dirty = true;
                    }
                }
                // A deleted session must stop counting: keep live files only.
                // Guarded by the directory check above, so an unreadable root
                // never empties the index.
                let live: std::collections::BTreeSet<String> = files
                    .iter()
                    .map(|path| path.to_string_lossy().to_string())
                    .collect();
                let before = index.files.len();
                index.files.retain(|path, _| live.contains(path));
                dirty |= index.files.len() != before;
            }
        }
    } else {
        let paths: Vec<String> = index.files.keys().cloned().collect();
        for key in paths {
            let path = PathBuf::from(&key);
            if let Some(state) = index.files.get_mut(&key) {
                if scan_file(&path, state) {
                    dirty = true;
                }
            }
        }
    }
    // Only persist movement: the walk used to force a rewrite every other tick
    // (~100 KB of JSON, on a roaming profile in some environments) even when no
    // session file had been appended to (REVIEW-REPORT L5). Anything that
    // really changed sets `dirty` — new bytes, a file that shrank, a session
    // that disappeared. Pruning old days rides on the next real write, which is
    // harmless: the 7-day window never reads them.
    if dirty {
        save_index(&index, today);
    }

    let mut week = Bucket::default();
    let mut day = Bucket::default();
    for state in index.files.values() {
        for (key, bucket) in &state.days {
            if *key >= today - (WEEK_DAYS - 1) && *key <= today {
                week.add(bucket);
            }
            if *key == today {
                day.add(bucket);
            }
        }
    }

    KimiUsage {
        week: window_of(&week),
        today: window_of(&day),
        scanned_at: Local::now(),
        files: index.files.len(),
        scan_ms: started.elapsed().as_millis() as u64,
    }
}

/// Full pass: rediscover the session tree. Used at startup, by `--test-usage`,
/// and every other tick of the background loop.
pub fn scan() -> KimiUsage {
    scan_inner(true)
}

/// Cheap pass: re-stat the files already known, read only what was appended.
pub fn scan_known() -> KimiUsage {
    scan_inner(false)
}

fn window_of(bucket: &Bucket) -> CacheWindow {
    // Both counters are saturated on the way in; the sum has to match, or a
    // hostile pair wraps negative and the whole window reads as "no data".
    let prompt = bucket
        .hit
        .saturating_add(bucket.creation)
        .saturating_add(bucket.other);
    let hit_rate = if prompt > 0 {
        Some(bucket.hit as f64 / prompt as f64 * 100.0)
    } else {
        None
    };
    let decode_tps = if bucket.decode_ms.is_finite() && bucket.decode_ms > 0.0 {
        Some(bucket.rate_out as f64 / (bucket.decode_ms / 1000.0))
    } else {
        None
    };
    let first_token_ms = if bucket.first_n > 0 && bucket.first_ms.is_finite() {
        Some((bucket.first_ms / bucket.first_n as f64).round() as u64)
    } else {
        None
    };
    CacheWindow {
        requests: bucket.requests,
        hit_rate,
        decode_tps,
        first_token_ms,
        calls: bucket.calls,
    }
}

/// Scan at startup, then keep up with the CLI: a tick only reads the bytes
/// appended since the last one, so this can run often without touching the disk
/// volume again. Emits `kimi-usage-updated` when a counter moved, and every
/// `EMIT_EVERY` regardless so the pane's "scanned HH:MM" stamp cannot freeze on
/// a healthy but idle scan.
pub async fn run(app: AppHandle) {
    let mut previous: Option<(u64, u64, u64, u64)> = None;
    let mut tick: u64 = 0;
    let mut failing = false;
    let mut last_emit: Option<Instant> = None;
    loop {
        let scanned = if tick % 2 == 0 {
            tauri::async_runtime::spawn_blocking(scan).await
        } else {
            tauri::async_runtime::spawn_blocking(scan_known).await
        };
        tick += 1;
        // A cancelled scan (or a panic in a debug/unwind build; the release
        // profile aborts) must not read as "the account has no usage": keep the
        // previous numbers and report the failure instead of emitting
        // `KimiUsage::default()` (the pane would blank for a tick on every
        // failure; `get_skills` returns Err for the same reason).
        let Ok(scanned) = scanned else {
            if !failing {
                crate::recovery::log("kimi-usage: scan task failed; keeping the previous numbers");
                failing = true;
            }
            tokio::time::sleep(Duration::from_secs(60)).await;
            continue;
        };
        failing = false;
        let signature = scanned.signature();
        {
            let st = app.state::<AppState>();
            *st.kimi_usage.write().unwrap() = Some(scanned.clone());
        }
        let changed = previous != Some(signature);
        // The event also refreshes the pane's "scanned HH:MM" stamp: a quiet
        // account keeps scanning, and without a heartbeat the stamp would stop
        // while the scan is healthy — the one thing it exists to disprove.
        let heartbeat = last_emit.map_or(true, |t: Instant| t.elapsed() >= EMIT_EVERY);
        if changed || heartbeat {
            previous = Some(signature);
            last_emit = Some(Instant::now());
            let _ = app.emit("kimi-usage-updated", &scanned);
            if changed {
                // One line per change, not one per beat: sixty lines an hour
                // pushed the real WebView2 diagnostics out of the 256 KB
                // `webview.log` within about a day, which is exactly what that
                // file exists for (REVIEW-REPORT M2). A steady account now
                // writes nothing here; `--test-usage` prints both scan timings
                // on demand.
                crate::recovery::log(&format!(
                    "kimi-usage: files={} requests(7d)={} scan={}ms",
                    scanned.files, scanned.week.requests, scanned.scan_ms
                ));
            }
        }
        tokio::time::sleep(Duration::from_secs(60)).await;
    }
}

/// How often the pane's "scanned HH:MM" is refreshed even when nothing moved.
const EMIT_EVERY: Duration = Duration::from_secs(300);

#[cfg(test)]
mod tests {
    use super::*;

    fn line(json: &str) -> Vec<u8> {
        let mut bytes = json.as_bytes().to_vec();
        bytes.push(b'\n');
        bytes
    }

    fn usage_line(ms: i64, scope: &str, hit: u64, other: u64, out: u64) -> Vec<u8> {
        line(&format!(
            r#"{{"type":"usage.record","usageScope":"{scope}","time":{ms},"model":"k2","usage":{{"inputCacheRead":{hit},"inputCacheCreation":0,"inputOther":{other},"output":{out}}}}}"#
        ))
    }

    fn event_line(ms: i64, out: u64, decode: f64, first: f64) -> Vec<u8> {
        line(&format!(
            r#"{{"time":{ms},"event":{{"usage":{{"output":{out}}},"llmServerDecodeMs":{decode},"llmServerFirstTokenMs":{first}}}}}"#
        ))
    }

    fn fold(bytes: &[u8]) -> Bucket {
        let mut days: BTreeMap<i32, Bucket> = BTreeMap::new();
        absorb(&mut days, bytes);
        let mut total = Bucket::default();
        for bucket in days.values() {
            total.add(bucket);
        }
        total
    }

    // Only `usage.record` + `usageScope=turn` may count: session totals and
    // message copies repeat the same numbers (PLAN §5.1).
    #[test]
    fn only_turn_scoped_records_count() {
        let bucket = fold(&usage_line(1000, "turn", 90, 10, 7));
        assert_eq!(bucket.hit, 90);
        assert_eq!(bucket.other, 10);
        assert_eq!(bucket.out, 7);
        assert_eq!(bucket.requests, 1);

        assert_eq!(fold(&usage_line(1000, "session", 90, 10, 7)).requests, 0);
        assert_eq!(
            fold(&line(
                r#"{"time":1000,"type":"message","message":{"meta":{"usage":{"inputCacheRead":90}}}}"#
            ))
            .hit,
            0
        );
    }

    #[test]
    fn timed_events_feed_the_speed_figures() {
        let bucket = fold(&event_line(1000, 100, 500.0, 250.0));
        assert_eq!(bucket.rate_out, 100);
        assert_eq!(bucket.decode_ms, 500.0);
        assert_eq!(bucket.calls, 1);
        assert_eq!(bucket.first_n, 1);
        let window = window_of(&bucket);
        assert_eq!(window.decode_tps, Some(200.0));
        assert_eq!(window.first_token_ms, Some(250));
        assert_eq!(window.calls, 1);
        assert_eq!(window.requests, 0, "an event is not a request");
    }

    // The rate is the ratio of sums, not a mean of per-call ratios.
    #[test]
    fn speed_and_hit_rate_aggregate_as_ratios_of_sums() {
        let mut bucket = Bucket::default();
        bucket.add(&fold(&usage_line(1000, "turn", 990, 10, 5)));
        bucket.add(&fold(&event_line(1000, 50, 1000.0, 100.0)));
        bucket.add(&fold(&usage_line(2000, "turn", 900, 100, 5)));
        bucket.add(&fold(&event_line(2000, 150, 2000.0, 300.0)));

        let window = window_of(&bucket);
        assert_eq!(window.requests, 2);
        assert_eq!(window.calls, 2);
        // 1890 / (1890 + 110) = 94.5% — the ratio of sums, not a mean of ratios.
        assert_eq!(window.hit_rate.map(|v| v.round()), Some(95.0));
        // 200 output over 3 s of decode.
        assert_eq!(window.decode_tps.map(|v| v.round()), Some(67.0));
        assert_eq!(window.first_token_ms, Some(200));
    }

    /// REVIEW-REPORT M5: the index is this app's own scan memory, not an account
    /// fact. The Slint shell writes its own `v: 1` shape (no `tail`, no version
    /// check) into the shared dir, so sharing the file made each build discard or
    /// mis-resume the other's cursor. v4 is the digest tail: the bump throws
    /// every user's incremental scan away once, which is the price of not
    /// retaining log content.
    #[test]
    fn the_usage_index_is_private_and_pinned_to_its_schema() {
        assert_eq!(index_path(), crate::settings::config_dir().join(INDEX_FILE));
        assert_eq!(INDEX_V, 4);
    }

    /// The index's `tail` is an append/rewrite fingerprint, never a fragment of
    /// the session log (SECURITY.md: the index records no message content).
    #[test]
    fn the_tail_fingerprint_is_a_digest_not_the_log_content() {
        let dir = std::env::temp_dir().join(format!("quota-tray-tail-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).expect("temp dir");
        let path = dir.join("wire.jsonl");
        fs::write(&path, b"secret-message").expect("write the fixture");
        let fingerprint = tail_at(&path, 14);
        assert_eq!(fingerprint.len(), 16, "a u64 digest in hex");
        assert!(fingerprint.chars().all(|c| c.is_ascii_hexdigit()));
        assert_ne!(
            fingerprint, "7365637265742d6d657373616765",
            "the digest must not be the raw bytes in hex"
        );
        assert_eq!(fingerprint, tail_at(&path, 14), "the digest is stable");
        let _ = fs::remove_dir_all(&dir);
    }

    /// The atomic write has to reach its target even when the directory does not
    /// exist yet, and leave no temp behind. The temp-beside-target property
    /// itself is structural: `save_index_to` has no directory of its own to pass
    /// to `settings::write_atomic`, which is the single writer the settings,
    /// credential and cache files already share.
    #[test]
    fn the_index_lands_beside_its_target_and_leaves_no_temp() {
        let dir = std::env::temp_dir().join(format!("quota-tray-index-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        let target = dir.join(INDEX_FILE);
        let mut index = Index {
            v: INDEX_V,
            files: BTreeMap::new(),
        };
        index.files.insert(
            "wire.jsonl".to_string(),
            FileState {
                len: 42,
                tail: "00ff".to_string(),
                mtime_ms: 1,
                days: BTreeMap::new(),
            },
        );
        let today = day_key(now_ms()).expect("today has a key");
        save_index_to(&target, &index, today);

        let text = fs::read_to_string(&target).expect("the index must land");
        assert_eq!(parse_index(&text).files.len(), 1);
        let left: Vec<String> = fs::read_dir(&dir)
            .expect("the directory was created")
            .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
            .collect();
        assert_eq!(left, vec![INDEX_FILE.to_string()], "a temp was left behind");
        let _ = fs::remove_dir_all(&dir);
    }

    // Two different days must land in two buckets, and the index must round-trip.
    #[test]
    fn days_are_bucketed_separately_and_the_index_round_trips() {
        let mut days: BTreeMap<i32, Bucket> = BTreeMap::new();
        absorb(&mut days, &usage_line(now_ms(), "turn", 100, 0, 1));
        absorb(
            &mut days,
            &usage_line(now_ms() - 86_400_000, "turn", 50, 0, 1),
        );
        assert_eq!(days.len(), 2);

        let state = FileState {
            len: 42,
            tail: "00ff".to_string(),
            mtime_ms: 1_700_000_000_000,
            days,
        };
        let json = serde_json::to_string(&state).expect("index serialises");
        let back: FileState = serde_json::from_str(&json).expect("index parses");
        assert_eq!(back.len, 42);
        assert_eq!(back.tail, "00ff");
        assert_eq!(back.days.len(), 2);
        let total: u64 = back.days.values().map(|b| b.hit).sum();
        assert_eq!(total, 150);
    }

    /// A live but empty session file must keep its state: dropping it made the
    /// next walk start from a fresh default (mtime 0), mark the file changed and
    /// rewrite the index every other tick.
    #[test]
    fn a_zero_length_session_keeps_its_index_state() {
        let dir = std::env::temp_dir().join(format!("quota-tray-empty-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        let target = dir.join(INDEX_FILE);
        let mut index = Index {
            v: INDEX_V,
            files: BTreeMap::new(),
        };
        index.files.insert(
            "empty.jsonl".to_string(),
            FileState {
                len: 0,
                tail: String::new(),
                mtime_ms: 123,
                days: BTreeMap::new(),
            },
        );
        let today = day_key(now_ms()).expect("today has a key");
        save_index_to(&target, &index, today);
        let text = fs::read_to_string(&target).expect("the index must land");
        let back = parse_index(&text);
        assert_eq!(
            back.files.get("empty.jsonl").map(|s| s.mtime_ms),
            Some(123),
            "the empty file's state must survive the prune"
        );
        let _ = fs::remove_dir_all(&dir);
    }

    /// The writer and the reader must agree on the schema version: a bump on one
    /// side alone discards the index on every load, so `scan_known` reports zeros
    /// and the "incremental" path re-reads everything (HANDOFF archive, C1).
    #[test]
    fn the_writer_output_is_accepted_by_the_reader() {
        let mut index = Index {
            v: INDEX_V,
            files: BTreeMap::new(),
        };
        index.files.insert(
            "wire.jsonl".to_string(),
            FileState {
                len: 42,
                tail: "00ff".to_string(),
                mtime_ms: 1,
                days: BTreeMap::new(),
            },
        );
        let json = serde_json::to_string(&index).expect("index serialises");
        let back = parse_index(&json);
        assert_eq!(back.v, INDEX_V);
        assert_eq!(back.files.len(), 1, "the writer's own output must load");

        let old = json.replace(
            &format!("\"v\":{INDEX_V}"),
            &format!("\"v\":{}", INDEX_V - 1),
        );
        assert!(
            old.contains("\"v\":3"),
            "the fixture must hold an old version"
        );
        assert!(
            parse_index(&old).files.is_empty(),
            "an unknown schema is discarded, not misread"
        );
    }

    /// A file rewritten in place to a *longer* size used to be read from inside
    /// the old offset: the old records were counted twice, the new prefix never,
    /// and the inflated numbers persisted in the index (HANDOFF archive, #5).
    #[test]
    fn a_growing_rewrite_is_rescanned_instead_of_double_counted() {
        let dir = std::env::temp_dir().join(format!("quota-tray-rewrite-{}", std::process::id()));
        let _ = std::fs::create_dir_all(&dir);
        let path = dir.join("wire.jsonl");
        let mut first = usage_line(1_000, "turn", 100, 0, 10);
        first.extend(usage_line(1_001, "turn", 100, 0, 10));
        std::fs::write(&path, &first).unwrap();
        let mut state = FileState::default();
        assert!(scan_file(&path, &mut state));
        let requests = |s: &FileState| s.days.values().map(|b| b.requests).sum::<u64>();
        assert_eq!(requests(&state), 2);

        let mut second = usage_line(2_000, "turn", 5, 0, 1);
        second.extend(usage_line(2_001, "turn", 5, 0, 1));
        second.extend(usage_line(2_002, "turn", 5, 0, 1));
        assert!(second.len() > first.len(), "the rewrite must grow");
        std::fs::write(&path, &second).unwrap();
        assert!(scan_file(&path, &mut state));
        assert_eq!(
            requests(&state),
            3,
            "only the rewritten file's records: the old ones must not survive"
        );
        assert_eq!(state.len, second.len() as u64);
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn a_line_without_usage_costs_no_parsing() {
        let mut days: BTreeMap<i32, Bucket> = BTreeMap::new();
        assert!(!absorb(&mut days, &line(r#"{"text":"hello"}"#)));
        assert!(!absorb(&mut days, &line(r#"{"usage":"not-an-object"}"#)));
        assert!(!absorb(&mut days, &line("not json at all")));
        assert!(days.is_empty());
    }

    /// A seconds-precision stamp must land on the same day as its millisecond
    /// form, or the prune empties the pane with no trace.
    #[test]
    fn a_seconds_stamp_is_read_as_seconds() {
        let ms = now_ms();
        let seconds = ms / 1000;
        assert_eq!(day_key(seconds), day_key(ms));
        // Already-millisecond values are untouched.
        assert_eq!(day_key(1_700_000_000_000), day_key(1_700_000_000_000));
    }

    #[test]
    fn day_keys_are_local_and_ordered() {
        let ms = now_ms();
        let today = day_key(ms).expect("today has a key");
        let yesterday = day_key(ms - 86_400_000).expect("yesterday has a key");
        assert!(yesterday < today);
    }
}
