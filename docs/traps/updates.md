# 更新检查 traps

> 从 [AGENTS.md](../../AGENTS.md) 的 Critical behavioural traps 拆出（2026-12-20）。包含 T37、T38、T39、T40；编号与 AGENTS 一一对应。先读 AGENTS 的一句话底线，这里保留完整正文。修改相关行为前先读 [PLAN.md](../../PLAN.md) 的对应 §。返回 [traps 索引](README.md)。

<a id="t37"></a>
## T37 — Two unrelated version checks share a vocabulary, not a mechanism

- **Two unrelated version checks share a vocabulary, not a mechanism**: `update.rs` asks whether the Kimi Code CLI is current (the panel's `Kimi Code CLI` row + `Update` badge, SPEC §17); `selfupdate.rs` asks whether Quota Tray itself is (the settings sheet's `App` section, PLAN §5.4). They share `http_client` and `parse_semver` and nothing else — do not merge them, and never answer one from the other's field. The CLI check caches the **network** answer only, for six hours; the local `kimi --version` probe runs on every check, because an upgrade has to reach the badge on the next Refresh. Caching the whole `UpdateStatus` — `local_version` included — is exactly the defect the external review named (H2), so keep the cache keyed on the published latest version alone.

<a id="t38"></a>
## T38 — The self-update check only checks

- **The self-update check only checks**: `tauri-plugin-updater` is deliberately absent. On Windows its install path only executes an MSI/NSIS bundle, and this app builds none (`bundle.targets = []`), so handing it a bare exe makes it launch that exe from a temp directory — a second, unchanged instance — and `exit(0)`. Adopting the plugin means adopting an installer first: that is a product decision (PLAN §2), not a dependency bump. Nothing here may download and run a replacement exe on the user's behalf until that decision is taken. The verdict surfaces passively (PLAN §5.4): a fourth tray-tooltip line and a header `Update` badge in the panel while a newer release is known — a failed check adds neither, both clear when the app is current, and the badge only opens the release page (`open_latest_release`, granted to the panel; the address stays a backend constant).

<a id="t39"></a>
## T39 — `open_latest_release` takes no URL

- **`open_latest_release` takes no URL**: the address is `selfupdate::RELEASES_URL` + `/latest` on the Rust side. A local page must never be able to name an address the app opens — the same boundary that keeps the sign-in window free of IPC.

<a id="t40"></a>
## T40 — A failed version check is not a fault

- **A failed version check is not a fault**: GitHub being unreachable leaves the app fully working, so the sheet says `Check failed — click Check for updates to retry` in `--ink-2`, never `--danger` (PLAN §3.5). The 6 h cache stamps successes only, so an offline launch retries on the next settings open instead of parking that line for six hours.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
