## Code Review: one-click local-data cleanup (`feat/clear-local-data`, base `f973676`)

### Verdict: **Request Changes**

The main design (helper process, mutex hand-off, temp WebView2 profile, fixed deletion scope, confirmation dialog, ACL split) is sound and I found no path where the *shipped confirm flow* deletes outside the approved targets. However, the `--test-cleanup` self-check is **not actually isolated**: run plainly it deletes the real app data/profile. I also found one other scope-rule violation and several lower-severity gaps.

Checks run and green: `cargo test --locked --lib` (149 passed), `cargo fmt --check`, `cargo clippy --locked --all-targets -- -D warnings`, `npx tsc --noEmit` ×3, `npm run test:frontend` (41 passed), `scripts/check_command_acl.py`, `scripts/check_docs.py`, `demo/check_contrast.py` (20/20), `git diff --check`; `demo/ui-demo.html` byte-matches generator output; screenshots are 1200×845.

---

### Findings (by severity)

#### 1. HIGH — `--test-cleanup` deletes real user data unless the caller happens to isolate it
- **Where:** `src-tauri/src/cleanup.rs:611-628` (`test_context`), `:643-659` (`run_test`); `src-tauri/src/main.rs:139-145` (dispatched before the single-instance check).
- **Evidence / trigger:** `run_test()` calls `test_context()`, which resolves `config_dir: settings::config_dir()` and `profile_dir: fallback_local_data_dir(&exe_dir)` with **no isolation check**. With no `QUOTA_TRAY_APP_DATA_DIR` and no `portable.dat` beside the exe, `mode = Normal`, `config_dir = %APPDATA%\QuotaTray`, `profile_dir = %LOCALAPPDATA%\com.shawnqi.quotatray`; `run_deletion_steps` recursively deletes both and prints `"ok": true`. From a real portable copy (`portable.dat` beside the exe) it deletes the seven real app files, the real shared profile, and reports success. Only the registry step is disabled (`RegistryPolicy::Disabled`). Because the flag is dispatched before `acquire_single_instance_mutex`, it also runs **against a live instance**, partially deleting files a running app has open.
- **Why it violates the contract:** Requirement and every doc say `--test-cleanup` runs against an isolated fixture: `AGENTS.md:143`, `AGENTS.md:154`, `README.md:170,368-372`, `CONTRIBUTING.md:47-51,184-187`, `SECURITY.md:70-71,139`, `PLAN.md:260-262`, `docs/traps/runtime-storage.md:51`, `docs/adr/0001-local-data-cleanup.md:50-51`, `CHANGELOG.md:28,60`. The smoke normally sets the env/fake `LOCALAPPDATA`, which is why CI is green; running the documented command directly (as `CONTRIBUTING.md` lists it) destroys the user's real Quota Tray state (settings, saved DeepSeek credentials, caches, profile) or real portable files.
- **Suggested fix:** Enforce isolation in `run_test` itself, not in its caller. E.g. fail with an error JSON unless an explicit fixture sentinel is present (`QUOTA_TRAY_APP_DATA_DIR` for normal mode; for portable mode an explicit fixture-root env/arg that confines `exe_dir` and `profile_dir`), and reject any target not under that fixture root. Update the docs to state the required env, not just "isolated fixture". Add a negative test (plain invocation removes nothing).

#### 2. MEDIUM — Portable Run value is deleted even when it does not provably point at this exe (relative path resolved against helper CWD)
- **Where:** `src-tauri/src/cleanup.rs:293-310` (`same_exe_path` / `run_value_matches_exe`), used by `startup_disposition` `:323-343`; helper CWD set to exe directory by `spawn_helper` `:1040-1049` → `spawn_detached` `:1024-1026`.
- **Evidence / trigger:** For an unquoted value like `QuotaTray.exe` or `.\QuotaTray.exe`, `run_value_candidates` returns it; string normalisation fails, then `fs::canonicalize(candidate)` resolves the **relative** path against the helper's CWD (the exe directory), yielding `\\?\C:\Tools\QuotaTray.exe` == canonicalised exe → `Some(true)` → `StartupDisposition::Delete`. Such a Run value is not a path to this exe at logon (relative Run entries resolve through the logon process/system search path, not the exe's folder), so deleting it violates "only when the value provably points at this exe"; it also depends on where the helper happens to be started from. The unit tests (`:1592-1674`) cover quoted/absolute shapes but not relative ones.
- **Suggested fix:** In `same_exe_path`, accept only candidates that are absolute (`Path::new(candidate).is_absolute()`, optionally after quote handling) before string/canonical comparison; treat relative candidates as unparseable (`None`, `skipped`). Add a test for `QuotaTray.exe` / `.\QuotaTray.exe`.

#### 3. LOW/MEDIUM — `cleanup_close` exits the helper even while a cleanup run is active
- **Where:** `src-tauri/src/cleanup.rs:963-966` (`cleanup_close` calls `app.exit(0)` with no `running` check) vs. the Alt+F4 guard at `:1118-1133`; `src/cleanup.ts:140-151` (`retryCleanup`) and `:240-259` (result buttons).
- **Evidence / trigger:** The `CloseRequested` guard only protects window close messages. After clicking `Try again`, the old result DOM (with its live `Close` button) stays interactive until `invoke('cleanup_run')` + `fetchState()` resolve, and `cleanup_close` has no single-flight/running check, so a click in that window (or any `invoke('cleanup_close')` while `running == true`, e.g. if the post-retry `fetchState()` fails and the old Close button remains indefinitely) exits the process mid-deletion, releasing the mutex and leaving partial state — contradicting `PLAN.md` §5.5 ("helper 运行中忽略……只有结果视图的 Close 能关它"). `cleanup_open_app` (`:971-975`) does check `running`, showing the intended pattern.
- **Suggested fix:** Make `cleanup_close` return `Err("busy")` (or no-op) when `runtime.running.load(...)` is true, and disable the Try again/Close buttons synchronously when retry starts. Add a unit/DOM test.

#### 4. LOW — Helper can recreate `config_dir()/webview.log` (and the deleted app-data directory) after cleanup via `recovery::log`
- **Where:** `src-tauri/src/cleanup.rs:920-934` (`size_cleanup_window` calls `crate::panel::work_area_phys()`), `src-tauri/src/panel.rs:27-57` (on `SystemParametersInfoW(SPI_GETWORKAREA)` failure calls `crate::recovery::log`), `src-tauri/src/recovery.rs:253-258` (`create_dir_all(config_dir)` + append `webview.log`).
- **Evidence / trigger:** `size_cleanup_window` runs on every result/height report, i.e. **after** deletion. If `SPI_GETWORKAREA` fails (non-interactive/sandboxed session, desktop transition), `recovery::log` recreates `%APPDATA%\QuotaTray\webview.log` in normal mode or `webview.log` beside the exe in portable mode (a whitelisted file that was just removed) while the result view says `Local data cleared`. This contradicts `cleanup.rs:28-30` and `PLAN.md` §5.5 ("helper 不调用 `recovery::log`").
- **Suggested fix:** Give the helper a log-free work-area helper (or make `work_area_phys` return a status and let the caller log), or route `recovery::log` to the helper's temp root when in helper mode. Keep a test that stubs the failure and asserts no app-data path appears.

#### 5. LOW — Directory-target safety guard is lexical and case-sensitive on Windows
- **Where:** `src-tauri/src/cleanup.rs:218-230` (`is_safe_directory_target`: `exe.starts_with(path)`), used at `:373`.
- **Evidence / trigger:** `Path::starts_with` compares components case-sensitively and does not normalise. If `config_dir`/`profile_dir` is the exe directory (or an ancestor) spelled with different case or with `.`/`..` components — reachable through `QUOTA_TRAY_APP_DATA_DIR` (e.g. an override pointing at the exe folder with different casing/non-normalised spelling), or an oddly-cased `APPDATA` — the guard returns `true` and `remove_dir_all` runs on the exe's directory. The running exe may fail to delete itself, but the rest of its folder is removed. (Normal, properly-cased `%APPDATA%\QuotaTray` / `%LOCALAPPDATA%\com.shawnqi.quotatray` installs are not affected.)
- **Suggested fix:** Compare canonicalised/normalised absolute paths case-insensitively (or use `GetFinalPathNameByHandleW` on the target and exe) before allowing the delete; reject when canonicalisation fails.

#### 6. LOW — Progress bar exposes `aria-valuenow` 0–100 against `aria-valuemax=4`
- **Where:** `src/cleanup.ts:99-105` with `src/cleanup-view.ts:173-178`.
- **Evidence:** `progressPercent` returns 0–100 (used for the CSS width), is written to `aria-valuenow`, while `aria-valuemax` is set to `snapshot.steps.length` (4). Screen readers announce nonsensical values (e.g. "45 of 4"). Fix: set `aria-valuenow` to done/partial steps in the 0–4 range, or make `aria-valuemax` 100.

#### 7. LOW / nit — `io-error` failures have no reason in the result view; helper build-error log is deleted immediately
- `src/cleanup-view.ts:134-146` maps `in-use`, `access-denied`, `unsafe-path`, `still-running`, but not the documented `io-error` code (`PLAN.md:259-260` says every failure names its reason); `itemStatus` falls back to plain `Failed`.
- `src-tauri/src/cleanup.rs:1196-1216`: when `Builder::build` fails, `run_helper` writes the error to `temp_root/webview.log` and then the unconditional temp-cleanup loop immediately calls `fs::remove_dir_all(&temp_root)`, deleting the only diagnostic. Keep the log (or write to a stable temp log) on this path.
- Nit: `scripts/check_command_acl.py:51` comment says "see `uses_shared()` in main()" but there is no such function (local boolean). Not functional.

---

### Checked / no finding
- **Delete scope in normal/portable modes:** whitelist + strict ASCII `<name>.tmp-<digits>` matching, directory named like a whitelist file skipped, junctions/symlinks not traversed, `QuotaTray.exe` / `portable.dat` / unrelated files / `~/.kimi-code` / portable-mode `%APPDATA%\QuotaTray` not targeted; `is_safe_directory_target` refuses missing-`APPDATA`/exe-dir fallback in the ordinary case.
- **Lock hand-off:** `SetLastError(ERROR_SUCCESS)` before each `CreateMutexW` fixes the stale-183 issue; helper only deletes after `wait_for_instance` returns a held guard; wait failure removes nothing; `Open Quota Tray` releases the guard before spawning; `cleanup_run` is single-flight; `response/cleanup` state machine idempotent on retry.
- **WebView2 profile isolation:** helper passes `data_directory(temp_root/webview)` and clears `app.windows`; Tauri's webview manager creates only that data dir; panic log is redirected to temp; helper does not call `recovery::log` on normal paths (only finding 4 edge).
- **ACL:** `cleanup` capability grants only `core:default` + `app-cleanup` (5 argument-free commands); `app-settings` adds only `local_data_info`/`clear_local_data`; no `remote`; `check_command_acl.py` passes with the new page.
- **Frontend confirm dialog:** initial focus Cancel, Tab trap, Esc/scrim cancel, background inert, no writes before confirm, busy state/timeout recovery, textContent-only rendering; copy matches the approved prototype (`docs/plans/2026-12-27-cleanup-data-flow-demo.html`).
- **Docs/tests consistency (apart from finding 1):** test counts 149/41 match, generated demo matches generator, screenshots regenerated, traps/ADR/PLAN/CHANGELOG aligned.

### Not verified / residual risk
- I did not run the real desktop/GUI helper or confirmation dialog, the release build, `scripts/runtime_smoke.py`, or `scripts/gates.sh` end-to-end (read-only review; no real HKCU/profile touched).
- `--test-cleanup`'s portable `LOCALAPPDATA` resolution differs from the real helper's Tauri known-folder lookup (documented residual in `docs/plans/2026-12-27-cleanup-local-data.md:46`); only self-check behavior is affected.
- Stale-temp sweep only deletes dirs older than 10 min, so a live result window open >10 min exposed to a second helper could lose its temp profile (narrow: the first helper holds the mutex while open, so a second helper is not normally reachable).
- I did not visually diff the regenerated screenshots against the old ones; only dimensions/readback were checked.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
