# 凭证、登录与 Clear traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T24、T25、T27、T28、T29、T30、T31、T32；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

<a id="t24"></a>
## T24 — DeepSeek sign-in window is the one temporary window

- **DeepSeek sign-in window is the one temporary window**: built on demand (`login::open`), destroyed on close, and deliberately **not** in the recovery set or in `tauri.conf.json`. `on_window_event` lets its `CloseRequested` through instead of preventing it; everything else reuses hidden windows. It runs in WebView2 **InPrivate** mode (`.incognito(true)`), so closing it or `Clear` discards the console session and the next sign-in starts clean; the app's verified usage token lives in the credential file, not in browser storage. Releases before InPrivate shared the default persistent profile, so `login::clear_legacy_profile_once` clears that legacy profile once after upgrade (marker in the local app-data dir) — do not remove it without a replacement. It is `always_on_top`, like every other window here: without that flag it opens *under* the settings sheet (the one the user just clicked "Sign in…" in), which reads as "the window is not in front". Opening it also hides the sheet and closing it restores the sheet, so there is never more than one app window to deal with (a `--test-*` run skips both, it shows all windows on purpose).

<a id="t25"></a>
## T25 — Never build a window on the command's own thread

- **Never build a window on the command's own thread** (`open_login` / `close_login` spawn): Tauri runs a sync `#[tauri::command]` on the **main thread**, and `WebviewWindowBuilder::build()` dispatches the webview creation to the main thread and waits for it. From the main thread that wait is never satisfied — the window is created, the command never returns, nothing after it runs (no log line, no sheet hide) and the half-built window is blank (never navigates) and unclosable (never registered with the app). This was the real cause of the "Sign in… gives a blank, dead window" report; reproduced by clicking the real button, fixed by spawning the open, and confirmed by the log order `login: sign-in window opened` → `settings: hide`. The sheet hide also stays after the build so a failed build cannot cost the user the sheet.

<a id="t27"></a>
## T27 — The capture channel is a cancelled navigation, not IPC

- **The capture channel is a cancelled navigation, not IPC**: the injected hook (`initialization_script`) assigns `location.href = 'quotatray://capture?…'`; `on_navigation` parses it and returns `false`. Only `Authorization: Bearer …` headers on fetches/XHRs to the console's own origin (`https://platform.deepseek.com`) are candidate tokens — resolve each request URL and compare the full origin; cross-origin headers belong to other services and must never be forwarded for verification (`tests/frontend/login-hook.test.ts` pins fetch, Request, XHR and localStorage cases). Do not "simplify" this into `invoke()` — remote-origin IPC needs a `remote` capability plus ACL entries and hands the third-party page a command surface. Top-level navigation is chosen over a hidden frame because a frame is subject to the console's own `frame-src`. `--test-login` proves the channel with a probe fired through the same function.

<a id="t28"></a>
## T28 — Verify before save

- **Verify before save**: a captured or pasted token replaces the stored one only after a real `amount` request answers 2xx **and its body carries no non-zero `code`** — the platform answers **HTTP 200** with the failure in the body (`{"code":40003,"msg":"Authorization Failed (invalid token)","data":null}`), so status-only verification accepts every candidate. That was v1.0.1's defect and v1.0.2's fix; do not 'simplify' the envelope check away (PLAN §5.2). A token the platform refuses makes the walk try the next candidate base (a remembered base can be dead); a transport failure does not. A rejected candidate keeps the window open, the reason in the window title, and the stored credential untouched. A **transient** failure (`network-error` / `rate-limited` / `server-error` — every 5xx maps to `server-error`, so a raw `http-5…` never reaches the predicate) re-tries the SAME candidate once: the page dedupes by its own `lastToken`, so it never resends a token it already reported, and a blip on the finished one used to cost a whole sign-in. A newer candidate that arrives during that pause wins over the retry, and a transport failure on a later base still gets that retry even after an earlier base refused the candidate (`is_transient` is the one list). Window boundaries bump `LoginState::epoch` (`new_session`): a verification that outlived its window must not save, retitle or close the replacement — `reset()` has exactly one caller, `new_session()` (build, close, Clear); reopening an existing sign-in window deliberately touches neither counter, because that is still the same sign-in. While one verification is in flight, a newer candidate replaces the queued one and is re-tried when that verification fails. The `--test-login` probe marks its URL (`quotatray=probe`), and the host refuses to learn an endpoint from it — a diagnostic must not overwrite what the console taught the app. The **usage fetch** runs the same envelope check on every 2xx: a dead token's `200 + code` otherwise parsed as an all-zero month, overwrote the last-good cache and pinned the failing base. `credentials::save` returns whether the write landed; callers must use it.

<a id="t29"></a>
## T29 — Credential statusing never carries a value

- **Credential statusing never carries a value**: `credential_status` returns booleans plus a source string (`env | file | undecryptable | none`, and `oauth | api-key | none` for Kimi). The settings sections mask nothing because there is nothing to mask — keep it that way.

<a id="t30"></a>
## T30 — One base's refusal is not proof the token is dead

- **One base's refusal is not proof the token is dead**: the usage fetch walks the candidate bases the way `verify_user_token` does, and reports `token-expired` only when no base accepted the token. A remembered endpoint goes stale and can answer 2xx with the platform's own envelope; returning on the first one pins that base and fails every poll until the next sign-in. The same rule governs the status walk (404/410 continue) — do not "simplify" either loop into a single `return`.

<a id="t31"></a>
## T31 — Two builds, one account

- **Two builds, one account**: the Slint spike in the sibling worktree
  (`../quota-tray-slint`, branch `spike/slint-demo`) is a second app of the
  same product, not a second copy of this one. `shared_dir()`
  (`%APPDATA%\QuotaTray\shared`) holds what belongs to the ACCOUNT —
  `deepseek-credentials.json`, `deepseek-endpoints.json`, `deepseek-models.json`
  — and both apps implement the same absolute rule (portable
  mode: never shared). Everything else stays in `config_dir()`, because it is
  this app's own memory: `settings.json` (theme, interval, `ActiveTab` — the
  two UIs differ), `webview.log`, `deepseek-cache.json` (its timestamp
  means "when THIS app last succeeded", so a shared cache would stamp one
  app's last-good numbers with the other's clock) and `kimi-usage.json` (the
  incremental scan cursor: the spike writes `v: 1` with no `tail` and never
  checks the version it reads, so a shared index makes each build discard or
  mis-resume the other's offsets — REVIEW-REPORT M5; both apps rebuild the same
  numbers from the same session logs). Each app keeps its own
  single-instance mutex, autostart value name and WebView2 user-data folder:
  sharing any of those makes one app refuse to start, silently take over the
  other's autostart, or corrupt the other's browser profile. A pre-split
  `config_dir()/deepseek-credentials.json` is copied into the shared dir on
  the first `load()` that actually needs the files and left in place; when both
  `DEEPSEEK_API_KEY` and `DEEPSEEK_USER_TOKEN` are set, `load()`/`status()`
  return the env pair before any migration or file read, so env-first really is
  "no file read, no file written"; `Clear` blanks every copy it can see,
  so a build that has not been mirrored onto `shared_dir()` yet cannot answer
  with the values the user just removed. There is **no cross-process lock**: the
  shared files are written as a per-process temp plus a rename, so a reader
  never sees a half-written file and the last writer wins. A field-level merge
  between the two apps is not implemented — each write is a read-modify-write
  of the whole file, so two saves landing in the same second can drop one
  field. Keep saves user-triggered and rare; do not add background writers.

<a id="t32"></a>
## T32 — Clearing writes an empty credential file instead of deleting it

- **Clearing writes an empty credential file instead of deleting it**: both the shared file and the pre-split `config_dir()` copy are overwritten with empty values; a surviving value in either copy would let a build that still reads the old path answer for the account just removed. `clear_landed` reports success only when at least one raw-JSON-valid empty credential file (`v: 1` with `apiKey` and `userToken` present as empty strings) is on disk and every existing copy is that same valid empty record; a corrupt, truncated, `{}`, wrong-version or wrong-key file blocks success until overwritten, so a failed write cannot claim the wipe succeeded. The legacy DeepSeek Planbar import is gone: `~/.deepseek-planbar/credentials.json` is never read, imported or written back; existing Quota Tray files that still carry `importedFrom` keep parsing (unknown field ignored), and migrating a pre-split file re-serialises through the current shape so it drops that retired field while keeping the sealed blobs. `env`-sourced values survive a Clear by design, and the settings window says so on its own line. Clear also closes an open sign-in window and bumps `LoginState.epoch`, so a capture or an in-flight verification cannot resurrect the token it just removed — the console's own session would otherwise hand the hook a valid token seconds later, and the user reads that as "Clear does nothing". With the InPrivate sign-in window, re-opening "Sign in…" starts a clean console session and stores a token again only after the user signs in; that is that window's job, not a bug. The **manual paste** field is a second, independent write path and cannot use `epoch`: that counter also moves when the sign-in window is opened or closed, and doing so must not throw away a paste the user is waiting on. It is guarded by `LoginState::clears`, which only Clear bumps; the comparison sits **between verify and save** and is re-read after the write, wiping the just-saved value if a Clear landed in the gap (`lib.rs::save_credential`) — checking first and rejecting afterwards without that wipe would leave the value on disk. The frontend maps the `cleared` error code to "cleared while verifying — not saved"; `credentials::save` returns whether the write landed, and a failed write is reported as `save-failed` ("could not write the credential — not saved") rather than a false success. A residual window remains and is deliberate: `submit_token` stamps a candidate with the epoch read at capture time, so one that arrives after Clear's bump (but before `login::close` makes its own boundary) adopts the new epoch and can still save. Closing it needs the candidate stamped with the epoch of the *window*, which is a state-machine change scheduled for the two-shell convergence; the Slint shell avoids it entirely by killing the child and waiting before the wipe. The **cache** guards the same outcome from its own side: `clear_cache` runs outside the single-flight gate, so a fetch that started before Clear still holds the removed credential and would write the old numbers back on its way out — `save_cache` therefore asks whether a credential exists **now** (`cache_is_owned`), not whether the fetch that produced the numbers had one. Half-configured (either half) still counts as owned; `env` values surviving a Clear must keep caching. `load_cache` asks the same question when reading, so a file whose delete failed — an AV scanner holding it open — is not repainted at every launch, and `clear_cache` sweeps the per-process temps its file's writes may have left. A write is also suppressed when the usage half was carried over from last-good (`!refilled.usage`): its `today` would be stamped as fresh; a carried balance may still cache. The gate proves an account exists, not that it is the **same** one: switching accounts (paste or sign-in) leaves the in-flight payload in the cache, and the refresh those paths wait for normally overwrites it within seconds — but if that refresh fails, `fill_missing_from` keeps the last-good payload by design (PLAN §5.3) and the previous account's numbers stay on disk until one succeeds. A crash in the gap surfaces them on the next launch. An undecryptable credential counts as no account, so a portable copy opened under another Windows account starts empty instead of painting the previous owner's numbers. `credentials::load()` is safe to call from either side: it takes the credential file lock but nothing that path already holds.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
