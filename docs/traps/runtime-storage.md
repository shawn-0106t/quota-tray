# 运行时、存储与恢复 traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T04、T05、T06、T07、T09、T14、T15、T26、T43；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

<a id="t04"></a>
## T04 — Failure semantics

- **Failure semantics**: keep last-good values, show "Fetch failed", retry after 30 s, return to the configured interval on success.

<a id="t05"></a>
## T05 — Single instance

- **Single instance**: named mutex `QuotaTray.SingleInstance` — do not rename.

<a id="t06"></a>
## T06 — DPI

- **DPI**: size windows with `LogicalSize`, position them with `PhysicalPosition`.

<a id="t07"></a>
## T07 — Portable mode

- **Portable mode**: empty `portable.dat` next to the exe pins `config_dir()` — and therefore `shared_dir()` — to the exe directory, so `settings.json`, `deepseek-credentials.json`, `deepseek-endpoints.json`, `deepseek-models.json`, `kimi-usage.json`, `deepseek-cache.json` and `webview.log` all move there. It deliberately does **not** move the WebView2 user-data folder (`%LOCALAPPDATA%\com.shawnqi.quotatray`): the app reads no state back from it (theme, interval, tab, credentials and caches are all in the files above), it holds only the browser's own store, and pointing it at a removable or read-only volume is what turns a portable copy into a blank window — do not "improve" this by routing `app_local_data_dir` at the exe dir.

<a id="t09"></a>
## T09 — WebView2 recovery

- **WebView2 recovery**: rebuild windows in place on `ProcessFailed`, never restart the process; `prevent_exit` on implicit exit; single-flight rebuilds with 1/2/5 s backoff, cap 3 in 30 s; log to `webview.log`, never tokens.

<a id="t14"></a>
## T14 — Two provider pollers

- **Two provider pollers** share the interval and failure semantics but must not overwrite each other's last-good state. Each owns its own `Schedule` (reschedule/retime Notifies): `notify_one` wakes a single waiter, so a shared pair would starve one loop.

<a id="t15"></a>
## T15 — A credential change is the one refresh that waits

- **A credential change is the one refresh that waits**: the single-flight gate (`deepseek_gate`) answers a periodic caller that arrives mid-fetch with `None` (busy), and the poll loop keeps its 2 s tick; that is right for the poll loop, the manual Refresh and the hover prefetch (a queue would starve the poll loop). The three credential paths — manual paste save, sign-in verified, `Clear` — call `safe_refresh_deepseek_after_credentials` instead and block on the gate, because the fetch already in flight is using the credential the user just replaced or removed: its result would stand for a whole period, and `no-user-token` is not a failure, so nothing retries for 30 s. Dropping them was REVIEW-REPORT M1 (pane said `Usage token not configured` after sign-in, and the cleared account's numbers came back under a fresh timestamp). Do not "simplify" the three callers back to `safe_refresh_deepseek`.

<a id="t26"></a>
## T26 — A windowed app has no console, so panics are invisible

- **A windowed app has no console, so panics are invisible**: `install_panic_log()` (main.rs) appends `panic: … (file:line)` to `webview.log`. Keep it — a silent panic looks exactly like a hung window.

<a id="t43"></a>
## T43 — The cleanup helper is the second writer only after the lock is handed over

- **The cleanup helper may delete app data only after the main process exits and it holds `QuotaTray.SingleInstance`** (PLAN §5.5). `clear_local_data` spawns `quota-tray.exe --cleanup-helper --wait-pid <main pid> --theme … --ready-file <flag>` and waits (8 s bound) for the helper page's first (one-shot) `cleanup_run` to write that flag; a helper that exits early or never becomes ready is killed and reported as `helper-start-failed` with the app still running. Only then does it hide every window and exit ~120 ms later; the helper waits (15 s bound) for that pid to be gone and the mutex to be free, then holds the same mutex for its whole run. A new main instance started meanwhile sees the mutex and exits silently; `Open Quota Tray` releases the guard *before* spawning the normal app, or the new instance would exit too. Do not have the helper acquire `QuotaTray.SingleInstance` at startup or rename it.
- **The helper's own WebView2 profile lives under `%TEMP%\quota-tray-cleanup-<pid>`** (`WebviewWindowBuilder::data_directory`), never `%LOCALAPPDATA%\com.shawnqi.quotatray`: if it used the app profile, WebView2 would recreate the directory right after the helper deleted it. For the same reason the helper never calls `recovery::log` (it would recreate `config_dir()/webview.log`) and installs its panic log into that temp root. The temp profile is removed best-effort after the event loop returns; the next helper start sweeps only leftovers (profiles and stray ready flags) whose embedded pid provably exited and whose mtime is older than 10 minutes — liveness is three-state and an unknown owner (e.g. an elevated helper the sweeper cannot open) counts as alive, and a live helper can keep its result window (and therefore its profile) open indefinitely. The helper clears the config's four windows (`context.config_mut().app.windows.clear()`) and builds only the `cleanup` window.
- **Scope is fixed per mode and failures are reported, never swallowed as success**: normal removes `config_dir()` (i.e. `%APPDATA%\QuotaTray`, `shared\` included), `app_local_data_dir()` (the WebView2 profile) and the HKCU Run value `QuotaTray`; portable removes only the seven whitelisted files beside the exe plus `<those names>.tmp-<digits>` (never a directory, never recursion, never unrelated `*.tmp-*`), the shared WebView2 profile, and the Run value only when its parsed **absolute** path provably names this exe (case/quotes/arguments/canonical path; a `%VAR%`, relative, empty or unparseable value is skipped — a relative Run value is resolved by the logon process's search path, not the helper's working directory, so `fs::canonicalize` must never be allowed to turn it into a match). `QuotaTray.exe`, `portable.dat`, other files beside the exe, `%APPDATA%\QuotaTray` in portable mode and `%USERPROFILE%\.kimi-code` are never targets. A directory target that is relative, empty of real path components, carries `.`/`..`, or contains the running exe (compared case-insensitively and, when the paths exist, on canonical paths) is refused (`Failed — refused for safety`) — `config_dir()` falls back to the exe directory when `APPDATA` is unset, and deleting that would delete the program. Every target ends as `removed` / `absent` / `skipped` (reason) / `failed` (reason `in-use`, `access-denied`, `unsafe-path`, `still-running`, `io-error`, each with an explicit English wording including `Failed — I/O error`); one failure does not stop the remaining steps, and `Try again` re-runs the whole idempotent plan. The profile delete retries 20×150 ms inside one run before it is reported failed. `cleanup_close` refuses (`busy`) while a run is active; the helper page also switches the old result view's buttons off synchronously when retrying.
- **Isolation stays isolated and the self-check has no teeth without a fixture root**: under `QUOTA_TRAY_APP_DATA_DIR` both app-owned directories collapse to that root, the plan deletes only that root and skips the registry (`isolation`). `--test-cleanup` is dispatched before the single-instance mutex, so it must not rely on the caller: it refuses (`ok:false`, `error:"isolation-required"`, exit 1) and deletes nothing unless `QUOTA_TRAY_CLEANUP_TEST_ROOT` names an existing absolute directory and every computed target (normal: config + profile dirs; portable: exe dir + profile dir) canonicalises inside it. Portable fixtures therefore put the copied exe, portable.dat, fake `LOCALAPPDATA` and fake `APPDATA` under one fixture root. `--test-cleanup` never touches HKCU; the runtime smoke asserts the refusal against a populated would-be victim before running the two isolated modes.
- **The helper has no logging path that recreates what it deleted**: besides `recovery::log`, `panel::work_area_phys` logs its fallback; the helper sizes its window through `work_area_phys_silent` (no recovery log) so a failed `SPI_GETWORKAREA` after cleanup cannot recreate `config_dir()/webview.log`. A helper window-build failure keeps its temp directory (including `webview.log`) for the stale sweep instead of deleting the only diagnostic immediately.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
