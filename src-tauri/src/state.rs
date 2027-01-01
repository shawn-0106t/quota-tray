use crate::deepseek::DeepseekResult;
use crate::kimi_usage::KimiUsage;
use crate::quota::QuotaResult;
use crate::recovery::RecoveryState;
use crate::selfupdate::AppUpdateStatus;
use crate::settings::SettingsData;
use crate::skills::SkillInfo;
use crate::update::UpdateStatus;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Mutex, RwLock};
use std::time::{Duration, Instant};
use tokio::sync::Notify;

/// Which provider a poller or a schedule belongs to.
#[derive(Clone, Copy)]
pub enum Provider {
    Kimi,
    Deepseek,
}

impl Provider {
    /// Short tag for diagnostics (`webview.log`), never user-facing text.
    pub fn label(self) -> &'static str {
        match self {
            Provider::Kimi => "kimi",
            Provider::Deepseek => "deepseek",
        }
    }
}

/// One provider's refresh schedule. Kimi and DeepSeek each own one:
/// `Notify::notify_one` wakes a single waiter, so a shared pair of Notifies
/// would starve whichever loop lost the race, and the two providers must retry
/// on independent timers (PLAN §5.3).
pub struct Schedule {
    /// Fired when the polling schedule must restart (settings saved)
    pub reschedule: Arc<Notify>,
    /// Fired by every safe_refresh (manual, hover, or scheduled) to move the
    /// next scheduled tick to now+delay — mirrors QuotaService's per-call
    /// _timer.Change(error ? 30s : period, period) (SPEC 16.5 step 3)
    pub retime: Arc<Notify>,
    pub retime_delay: Mutex<Option<Duration>>,
    /// Bumped by every `restart()`. A refresh that began before the bump must
    /// not retime the new cycle: its delay belongs to the schedule the settings
    /// save replaced (SPEC 16.5: skip the in-flight refresh's retime after a
    /// Reschedule, or its period overwrites the new cycle's 2s first tick).
    generation: AtomicU64,
}

impl Schedule {
    fn new() -> Self {
        Schedule {
            reschedule: Arc::new(Notify::new()),
            retime: Arc::new(Notify::new()),
            retime_delay: Mutex::new(None),
            generation: AtomicU64::new(0),
        }
    }

    /// Restart the cycle with the 2s first-refresh delay. The generation bump
    /// and the stale-hint drop share the delay mutex with `retime_if`, so a
    /// retime that read the old generation cannot land after the new cycle has
    /// started.
    pub fn restart(&self) {
        {
            let mut slot = self.retime_delay.lock().unwrap();
            *slot = None;
            self.generation.fetch_add(1, Ordering::SeqCst);
        }
        self.reschedule.notify_one();
    }

    /// Read before a fetch; `retime_if` with this value is ignored once a
    /// restart has superseded it.
    pub fn generation(&self) -> u64 {
        self.generation.load(Ordering::SeqCst)
    }

    /// Move the next tick to now+delay, but only while `generation` is still
    /// current. A settings save during the fetch must keep the 2s first tick
    /// (SPEC 16.5).
    pub fn retime_if(&self, generation: u64, delay: Duration) {
        let mut slot = self.retime_delay.lock().unwrap();
        if self.generation.load(Ordering::SeqCst) != generation {
            return;
        }
        *slot = Some(delay);
        drop(slot);
        self.retime.notify_one();
    }

    pub fn take_delay(&self) -> Option<Duration> {
        self.retime_delay.lock().unwrap().take()
    }

    /// A reschedule drops any stale retime hint: the notify permit survives
    /// `continue`, and a leftover delay would overwrite the 2s first tick.
    pub fn clear_delay(&self) {
        let _ = self.retime_delay.lock().unwrap().take();
    }
}

/// DeepSeek sign-in state (PLAN §5.2). The window is temporary, so nothing here
/// outlives it: `reset` runs on every open and on close.
#[derive(Default)]
pub struct LoginState {
    /// A candidate token is being verified right now (single flight)
    pub verifying: AtomicBool,
    /// A candidate passed verification and was saved
    pub accepted: AtomicBool,
    /// `--test-login` saw the injected hook's probe arrive (channel proof)
    pub probe: AtomicBool,
    /// `--test-login` saw the hook lift a token off a real `fetch` call
    pub candidate: AtomicBool,
    /// Newest candidate that arrived while another one was being verified. The
    /// console emits a burst of tokens during sign-in; dropping the last one
    /// costs the user a whole sign-in, so it is retried once the current
    /// verification finishes (login.rs).
    pub pending: Mutex<Option<String>>,
    /// Bumped by Clear and by every real window boundary (a new session, or a
    /// close). A verification that started before the bump must not save its
    /// token, retitle, or close the window that now exists.
    pub epoch: std::sync::atomic::AtomicU64,
    /// Bumped by Clear alone. Opening or closing the sign-in window is not a
    /// clear, so a manual paste that the user is waiting on must survive it —
    /// which is why the paste path cannot use `epoch`: that one also moves when
    /// the console window is rebuilt around the same verification.
    pub clears: std::sync::atomic::AtomicU64,
}

impl LoginState {
    /// Clear the per-session flags without touching the epoch. Its only caller is
    /// `new_session()` — a window that is merely brought forward (the sign-in
    /// window re-opened) must NOT reset: that is still the same sign-in, and an
    /// in-flight verification of a good candidate has to survive it.
    pub fn reset(&self) {
        self.verifying.store(false, Ordering::SeqCst);
        self.accepted.store(false, Ordering::SeqCst);
        self.probe.store(false, Ordering::SeqCst);
        self.candidate.store(false, Ordering::SeqCst);
        if let Ok(mut pending) = self.pending.lock() {
            *pending = None;
        }
    }

    /// A real window boundary: the console window was built or destroyed, so
    /// anything still in flight belongs to a session nobody is looking at.
    pub fn new_session(&self) {
        self.reset();
        self.epoch.fetch_add(1, Ordering::SeqCst);
    }

    /// The credentials were cleared. A manual paste that was being verified
    /// when this happened must not write its value back (PLAN §5.2).
    pub fn note_clear(&self) {
        self.clears.fetch_add(1, Ordering::SeqCst);
    }

    /// Read the clear generation to compare against after an await.
    pub fn clears(&self) -> u64 {
        self.clears.load(Ordering::SeqCst)
    }
}

/// Shared application state (managed by Tauri).
pub struct AppState {
    pub settings: RwLock<SettingsData>,
    /// DeepSeek sign-in window state (temporary window, PLAN §4)
    pub login: LoginState,
    pub last_quota: RwLock<Option<QuotaResult>>,
    /// Last-known-good DeepSeek payload; kept apart from `last_quota` so a
    /// failure on one provider never blanks the other (PLAN §5.3)
    pub last_deepseek: RwLock<Option<DeepseekResult>>,
    /// Kimi prompt-cache / decode-speed statistics read from the local session
    /// logs (PLAN §5.1). Independent of the quota fetch: one has nothing to do
    /// with the other.
    pub kimi_usage: RwLock<Option<KimiUsage>>,
    pub update: RwLock<UpdateStatus>,
    /// One local `kimi --version` probe at a time (PLAN §5.1). Overlapping
    /// callers drop instead of queueing a stale refresh; the in-flight probe
    /// publishes and clears `UpdateStatus.checking` itself.
    pub update_local_gate: tokio::sync::Mutex<()>,
    /// One network latest-version fetch at a time, independent of the local
    /// gate: a hanging changelog/GitHub request must not stop a fresh probe.
    pub update_network_gate: tokio::sync::Mutex<()>,
    /// When the last local CLI probe was started (or a passive recheck was
    /// scheduled). The panel/settings/tab recheck is throttled to one per 30 s.
    pub last_update_probe: Mutex<Option<Instant>>,
    /// Quota Tray's own version check (PLAN §5.4). Separate from `update`,
    /// which is the Kimi Code CLI's version: two unrelated questions that must
    /// not be answered from one field.
    pub app_update: RwLock<AppUpdateStatus>,
    /// When `app_update` last answered *successfully*. A failed check clears it
    /// on purpose — keeping a previous success's stamp would park "Check failed"
    /// for the whole six-hour window, and a launch that began offline must retry
    /// on the next open.
    pub app_update_at: Mutex<Option<Instant>>,
    /// When a check was last *attempted*, successful or not. The floor it feeds
    /// constrains background callers only: a forced (button) check is how the
    /// user retries a failed one, and the in-flight wait plus the answer reuse
    /// is what keeps a forced call from spending more than one request.
    pub app_update_tried: Mutex<Option<Instant>>,
    /// One self-update check at a time: the startup tick and a sheet opening in
    /// the same second would otherwise fire two identical requests.
    pub app_update_gate: tokio::sync::Mutex<()>,
    /// Effective theme after resolving "system": "light" | "dark"
    pub effective_theme: RwLock<String>,
    /// Timestamp of the last auto-hide, for the 300ms tray-click re-entry guard
    pub last_hide: Mutex<Option<Instant>>,
    /// Timestamp of the last hover-triggered refresh (10s throttle)
    pub last_hover: Mutex<Option<Instant>>,
    /// Timestamp of the last manual "Refresh" command (2s debounce)
    pub last_manual_refresh: Mutex<Option<Instant>>,
    pub panel_hiding: AtomicBool,
    /// Bumped by every `start_hide`. The watchdog that rescues a lost
    /// `finish_hide` compares it, so a stale watchdog cannot clear the latch of
    /// a hide that started after it (that would leave the panel on screen).
    pub panel_hide_gen: AtomicU64,
    /// One fetch per provider at a time. The poll loop, the tray's hover
    /// prefetch, the manual Refresh, the clear/paste credential paths and the
    /// post-sign-in refresh all land here; without the gate a slower fetch that
    /// started earlier can finish after a newer one and overwrite it, and its
    /// success can mask the newer failure so nothing reaches the status line
    /// (PLAN §5.3). Poll, hover and manual callers take the gate or report
    /// `None`; only a credential change waits for it (`acquire_gate`).
    pub quota_gate: tokio::sync::Mutex<()>,
    pub deepseek_gate: tokio::sync::Mutex<()>,
    /// While the settings window is open, panel focus-loss hide is suppressed
    pub settings_open: AtomicBool,
    /// While the skills window is open, panel focus-loss hide is suppressed
    pub skills_open: AtomicBool,
    /// The settings window's "Clear data and exit" has already spawned the
    /// cleanup helper. One-way: the process is about to exit, and a second
    /// click must not spawn a second helper.
    pub cleanup_started: AtomicBool,
    /// Lazy one-shot cache for the skills window (no background scanning)
    pub skills_cache: RwLock<Option<Vec<SkillInfo>>>,
    /// Content-measured menu height in DIP (WPF SizeToContent equivalent)
    pub menu_height: Mutex<f64>,
    /// Content-measured main-panel height in DIP (card + shadow fade room).
    /// The panel is bottom-anchored, so this drives both the window height and
    /// the re-pinned position (PLAN §4).
    pub panel_height: Mutex<f64>,
    /// Content-measured settings-window height in DIP (card + shadow fade
    /// room). The window is centred, so this only drives the size (PLAN §4).
    pub settings_height: Mutex<f64>,
    /// Height last applied to the settings window; a repeat does not re-centre
    /// it, so a position the user dragged to survives a close/reopen.
    pub settings_applied_height: Mutex<f64>,
    schedule_kimi: Schedule,
    schedule_deepseek: Schedule,
    /// WebView2 failure detection, diagnostics and window rebuild state
    /// (SPEC 22)
    pub recovery: RecoveryState,
}

impl AppState {
    pub fn new(settings: SettingsData, effective_theme: String) -> Self {
        AppState {
            settings: RwLock::new(settings),
            login: LoginState::default(),
            last_quota: RwLock::new(None),
            last_deepseek: RwLock::new(None),
            kimi_usage: RwLock::new(None),
            update: RwLock::new(UpdateStatus::default()),
            update_local_gate: tokio::sync::Mutex::new(()),
            update_network_gate: tokio::sync::Mutex::new(()),
            last_update_probe: Mutex::new(None),
            app_update: RwLock::new(AppUpdateStatus::unchecked()),
            app_update_at: Mutex::new(None),
            app_update_tried: Mutex::new(None),
            app_update_gate: tokio::sync::Mutex::new(()),
            effective_theme: RwLock::new(effective_theme),
            last_hide: Mutex::new(None),
            last_hover: Mutex::new(None),
            last_manual_refresh: Mutex::new(None),
            panel_hiding: AtomicBool::new(false),
            panel_hide_gen: AtomicU64::new(0),
            quota_gate: tokio::sync::Mutex::new(()),
            deepseek_gate: tokio::sync::Mutex::new(()),
            settings_open: AtomicBool::new(false),
            skills_open: AtomicBool::new(false),
            cleanup_started: AtomicBool::new(false),
            skills_cache: RwLock::new(None),
            menu_height: Mutex::new(160.0),
            panel_height: Mutex::new(520.0),
            settings_height: Mutex::new(360.0),
            settings_applied_height: Mutex::new(0.0),
            schedule_kimi: Schedule::new(),
            schedule_deepseek: Schedule::new(),
            recovery: RecoveryState::new(),
        }
    }

    pub fn schedule(&self, provider: Provider) -> &Schedule {
        match provider {
            Provider::Kimi => &self.schedule_kimi,
            Provider::Deepseek => &self.schedule_deepseek,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The two counters answer different questions: a window boundary replaces
    /// the session (a verification outliving it must drop its result), a clear
    /// invalidates the credentials (a paste outliving it must drop its value).
    /// Conflating them would cancel a paste every time the sign-in window opens.
    #[test]
    fn a_clear_and_a_window_boundary_move_different_counters() {
        let st = LoginState::default();
        st.new_session();
        assert_eq!(st.epoch.load(Ordering::SeqCst), 1);
        assert_eq!(st.clears(), 0, "opening the window is not a clear");

        st.note_clear();
        assert_eq!(st.clears(), 1);
        assert_eq!(
            st.epoch.load(Ordering::SeqCst),
            1,
            "a clear does not replace the window"
        );
    }

    /// SPEC 16.5: a settings save during a refresh keeps the new cycle's 2s
    /// first tick — the in-flight refresh's retime belongs to the schedule the
    /// save replaced, and a stale hint that was already queued is drained.
    #[test]
    fn a_restart_invalidates_a_retime_from_before_it() {
        let schedule = Schedule::new();
        let before = schedule.generation();
        schedule.restart();
        schedule.retime_if(before, Duration::from_secs(1800));
        assert_eq!(
            schedule.take_delay(),
            None,
            "a retime from before the restart must be dropped"
        );

        // A hint queued before the restart is drained by it as well.
        schedule.retime_if(schedule.generation(), Duration::from_secs(1800));
        schedule.restart();
        assert_eq!(schedule.take_delay(), None);

        // A refresh that began after the restart still moves the tick.
        schedule.retime_if(schedule.generation(), Duration::from_secs(30));
        assert_eq!(schedule.take_delay(), Some(Duration::from_secs(30)));
    }
}
