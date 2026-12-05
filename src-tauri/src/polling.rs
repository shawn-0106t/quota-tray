// Refresh scheduling, 1:1 port of QuotaService.SafeRefresh/Reschedule (SPEC 16.5):
// first refresh 2s after start, period = max(1, RefreshMinutes), failure keeps
// last-known-good data and retries fast after 30s. Both providers share that
// contract but run their own loop, schedule and last-good slot (PLAN §5.3).

use crate::deepseek::{self, DeepseekResult, Refilled};
use crate::quota::{self, QuotaResult};
use crate::state::{AppState, Provider};
use crate::tray;
use std::time::Duration;
use tauri::{AppHandle, Emitter, Manager};
use tokio::sync::{Mutex, MutexGuard};

/// Why a DeepSeek refresh was asked for. It decides one thing: whether the
/// caller waits for a fetch already in flight or reports `None` (see
/// `acquire_gate`).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum RefreshReason {
    /// The poll loop, the manual Refresh and the tray's hover prefetch.
    Poll,
    /// A credential was just saved (manual paste or the sign-in window) or
    /// cleared.
    CredentialsChanged,
}

impl RefreshReason {
    fn waits(self) -> bool {
        matches!(self, RefreshReason::CredentialsChanged)
    }
}

/// The single-flight gate, with the one exception PLAN §5.3 allows.
///
/// The periodic callers must never queue: the hover prefetch fires every 10 s
/// while one DeepSeek fetch can take ~90 s, so a queue would starve the poll
/// loop (SPEC 16.5). A credential change is the opposite case — it must not be
/// dropped. The fetch already in flight is using the credential the user just
/// replaced or removed, and its result would stand for a whole period: after a
/// sign-in the pane keeps `Usage token not configured` (`no-user-token` is not a
/// failure, so there is no 30 s retry) for up to 30 min, and after a Clear the
/// removed account's numbers come back under a fresh timestamp (REVIEW-REPORT
/// M1). Waiting is bounded: it is one user action, and every request of the
/// fetch it waits for has a 15 s timeout.
async fn acquire_gate(gate: &Mutex<()>, reason: RefreshReason) -> Option<MutexGuard<'_, ()>> {
    if reason.waits() {
        Some(gate.lock().await)
    } else {
        gate.try_lock().ok()
    }
}

/// The configured interval, clamped to at least one minute.
fn period(app: &AppHandle) -> Duration {
    let mins = app
        .state::<AppState>()
        .settings
        .read()
        .unwrap()
        .refresh_minutes
        .max(1) as u64;
    Duration::from_secs(mins.saturating_mul(60))
}

/// `None` means a fetch was already in flight (the single-flight gate was
/// busy), so nothing was fetched. The poll loop must not treat that as a
/// completed refresh: it keeps its short tick, or the in-flight fetch's own
/// failure would lose its 30 s retry (AGENTS "Failure semantics").
pub async fn safe_refresh(app: &AppHandle) -> Option<QuotaResult> {
    // Single flight, never a queue (PLAN §5.3). The callers are the poll loop,
    // the tray's hover prefetch and the manual Refresh (the credential paths use
    // the DeepSeek variant); two of them used to run at once, and the slower
    // one won the write, so the pane could settle on an older sample than the one
    // already drawn and an earlier success could mask a newer failure.
    //
    // A caller that arrives while a fetch is in flight returns `None` instead of
    // stacking behind it: the in-flight fetch lands with a newer sample anyway,
    // and a queue would starve the poll loop — the hover prefetch fires every
    // 10 s while one DeepSeek fetch can take ~90 s.
    let st = app.state::<AppState>();
    let Ok(_gate) = st.quota_gate.try_lock() else {
        return None;
    };
    // Read the schedule generation before the fetch: a settings save during it
    // bumps the generation, and this call must then leave the new cycle's 2s
    // first tick alone (SPEC 16.5). The gate stays held through the state write,
    // like the DeepSeek counterpart: releasing it before the write lets a newer
    // fetch land first and this older sample overwrite it (PLAN §5.3).
    let generation = st.schedule(Provider::Kimi).generation();
    let mut r = quota::fetch().await;
    // Same rule as the DeepSeek counterpart: only a real failure keeps the
    // last-good numbers. `no-token` means "not configured", and refilling it
    // left the previous percentages on screen under a "Not configured" header.
    if r.is_failure() {
        let last = st.last_quota.read().unwrap().clone();
        if let Some(l) = &last {
            r.fill_missing_from(l);
        }
    }
    *st.last_quota.write().unwrap() = Some(r.clone());
    let _ = app.emit("quota-updated", &r);
    tray::update_tooltip(app);
    // Every refresh (scheduled, manual, or hover) moves the next scheduled
    // tick: 30s after a failure, one period after a success (SPEC 16.5 step 3,
    // mirrors _timer.Change in QuotaService.SafeRefresh). A settings save during
    // the fetch bumps the schedule generation, and the retime is then dropped:
    // the restarted cycle's 2s first tick must survive (SPEC 16.5).
    let delay = if r.is_failure() {
        Duration::from_secs(30)
    } else {
        period(app)
    };
    st.schedule(Provider::Kimi).retime_if(generation, delay);
    Some(r)
}

/// DeepSeek counterpart of `safe_refresh`, for callers that know why they are
/// asking. Same failure semantics, separate last-good slot: the two providers
/// never overwrite each other (PLAN §5.3).
pub async fn safe_refresh_deepseek(app: &AppHandle) -> Option<DeepseekResult> {
    safe_refresh_deepseek_for(app, RefreshReason::Poll).await
}

/// A credential was just saved (manual paste or the sign-in window) or cleared:
/// the one caller that waits for an in-flight fetch instead of returning early
/// (`acquire_gate`, REVIEW-REPORT M1).
pub async fn safe_refresh_deepseek_after_credentials(app: &AppHandle) -> Option<DeepseekResult> {
    safe_refresh_deepseek_for(app, RefreshReason::CredentialsChanged).await
}

/// Same refresh, with the gate policy chosen by `reason`. `None` means a poll
/// caller found the gate busy; a credential change waits, so it always fetches.
async fn safe_refresh_deepseek_for(
    app: &AppHandle,
    reason: RefreshReason,
) -> Option<DeepseekResult> {
    let st = app.state::<AppState>();
    let _gate = acquire_gate(&st.deepseek_gate, reason).await?;
    // Read at fetch start (SPEC 16.5). A settings save during the gate wait
    // restarts the cycle *before* this fetch begins, so this retime belongs to
    // the new cycle and must land; reading the generation before the wait
    // would drop a CredentialsChanged refresh's failure retry.
    let generation = st.schedule(Provider::Deepseek).generation();
    let mut r = deepseek::fetch().await;
    // Keep the last-known-good halves only on a real fetch failure. An
    // unconfigured provider (`no-api-key` / `no-user-token`) is not a failure:
    // refilling there kept stale numbers on screen after Clear and made the
    // PLAN §5.2 "Not configured" text unreachable.
    let mut refilled = Refilled::default();
    if r.is_failure() {
        if let Some(l) = st.last_deepseek.read().unwrap().clone() {
            refilled = r.fill_missing_from(&l);
        }
    }
    *st.last_deepseek.write().unwrap() = Some(r.clone());
    let _ = app.emit("deepseek-updated", &r);
    // A carried usage half would cache yesterday's `today` under this fetch's
    // stamp, and a cold start clears the error fields before painting it
    // (PLAN §5.2: today may be missing, never invented). A carried balance
    // carries no per-day claim, so it may still be cached beside fresh usage.
    if !refilled.usage && (r.balance.is_some() || r.usage.is_some()) {
        deepseek::save_cache(&r);
    }
    // The tooltip carries both providers (PLAN §5.3), so either refresh renews
    // it; the last-good slot just written is what it reads.
    tray::update_tooltip(app);
    let delay = if r.is_failure() {
        Duration::from_secs(30)
    } else {
        period(app)
    };
    st.schedule(Provider::Deepseek).retime_if(generation, delay);
    Some(r)
}

/// Polling loop. `reschedule` notify restarts the cycle with the 2s first
/// delay (mirrors QuotaService.Reschedule's timer.Change(2s, period)); entries
/// on the Manual or Hover path re-time the next tick through `retime`.
pub async fn run(app: AppHandle) {
    run_loop(app, Provider::Kimi).await;
}

pub async fn run_deepseek(app: AppHandle) {
    run_loop(app, Provider::Deepseek).await;
}

async fn run_loop(app: AppHandle, provider: Provider) {
    let mut next = Duration::from_secs(2);
    loop {
        let (reschedule, retime) = {
            let st = app.state::<AppState>();
            let schedule = st.schedule(provider);
            (schedule.reschedule.clone(), schedule.retime.clone())
        };
        let wall_start = std::time::SystemTime::now();
        tokio::select! {
            _ = tokio::time::sleep(next) => {}
            _ = reschedule.notified() => {
                // Drain any stale retime hint queued before this reschedule:
                // the notify permit survives `continue`, and a leftover delay
                // would otherwise overwrite the 2s first-refresh tick.
                app.state::<AppState>().schedule(provider).clear_delay();
                next = Duration::from_secs(2);
                continue;
            }
            _ = retime.notified() => {
                let delay = app.state::<AppState>().schedule(provider).take_delay();
                if let Some(d) = delay {
                    next = d;
                }
                continue;
            }
        }
        // Diagnostic only (SPEC 22.1): a wall-clock jump far beyond the
        // scheduled sleep usually means the machine slept or was suspended.
        if let Ok(wall) = wall_start.elapsed() {
            if wall > next + Duration::from_secs(60) {
                crate::recovery::note_ui_event(
                    &app,
                    "app",
                    &format!("{}-wake-gap={}s", provider.label(), wall.as_secs()),
                );
            }
        }
        let errored = match provider {
            Provider::Kimi => match safe_refresh(&app).await {
                Some(r) => r.is_failure(),
                // A fetch already in flight owns the gate. Treating the skip as
                // a completed period would sleep through the in-flight fetch's
                // 30 s failure retry, which this call's generation guard now
                // drops. Keep the short tick and retry once the gate frees.
                None => {
                    next = Duration::from_secs(2);
                    continue;
                }
            },
            Provider::Deepseek => match safe_refresh_deepseek(&app).await {
                Some(r) => r.is_failure(),
                None => {
                    next = Duration::from_secs(2);
                    continue;
                }
            },
        };
        next = if errored {
            Duration::from_secs(30) // fast retry after failure
        } else {
            period(&app)
        };
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;

    /// The gate policy is the fix (REVIEW-REPORT M1): periodic callers keep the
    /// no-queue rule, a credential change must not be dropped.
    #[test]
    fn only_a_credential_change_waits() {
        assert!(RefreshReason::CredentialsChanged.waits());
        assert!(!RefreshReason::Poll.waits());
    }

    #[tokio::test]
    async fn a_poll_does_not_queue_behind_the_fetch_in_flight() {
        let gate = Mutex::new(());
        let held = gate.lock().await;
        assert!(
            acquire_gate(&gate, RefreshReason::Poll).await.is_none(),
            "a periodic caller must report the gate was busy"
        );
        drop(held);
    }

    #[tokio::test]
    async fn a_credential_change_waits_for_the_fetch_in_flight() {
        let gate = Arc::new(Mutex::new(()));
        let held = gate.lock().await;
        let waiter = {
            let gate = Arc::clone(&gate);
            tokio::spawn(async move {
                acquire_gate(&gate, RefreshReason::CredentialsChanged)
                    .await
                    .is_some()
            })
        };
        // A waiter cannot finish while the gate is held, so this asserts the
        // policy rather than the scheduler's speed.
        tokio::time::sleep(Duration::from_millis(25)).await;
        assert!(!waiter.is_finished(), "it must wait, not return last-good");
        drop(held);
        assert!(
            waiter.await.expect("the waiter task finishes"),
            "it takes the gate as soon as the in-flight fetch releases it"
        );
    }
}
