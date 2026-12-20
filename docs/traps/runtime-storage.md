# 运行时、存储与恢复 traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T04、T05、T06、T07、T09、T14、T15、T26；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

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

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
