# 2026-12-19 Tauri v1.0.9 全量审查与 Medium 修复

本目录是这一轮审查的唯一入口。**主报告记录修复前的审查快照；M1、M2、M3 已在 PR #61 中修复并合并（merge commit `cb7538f`），状态以本页为准。**

## 一眼看状态

- 基线：`581016e`（`v1.0.9-2-g581016e`，即 v1.0.9 加两个依赖 lockfile 更新）；版本五载体仍为 `1.0.9`，尚未打新 tag。
- 主审（修复前）：**Request Changes**，0 Critical / 0 High / **3 Medium / 4 Low**。
- 独立审查员（单路只读后端与安全边界）：修复前 **Approve**，3 条 Low。
- 2026-12-19 后续修复：**M1、M2、M3 已全部完成**，随 PR #61 合并（merge commit `cb7538f`）；改动、验证与残余见下。
- 独立审查员对修复改动复核：**最终 Approve**。首轮 3 条 Low 中，L1 已修，L3 已补文档，L2 接受为低风险残余。

## 发现与处置总表

| ID | 级别 | 来源 | 问题 | 当前状态 |
| --- | --- | --- | --- | --- |
| M1 | Medium（隐私/契约） | 主审 | 关闭登录窗或 Clear 不清 WebView2 console session；重开可再次读到旧 token；docs 声称关闭即结束会话 | **已修（PR #61 已合并）**：登录窗改为 InPrivate；旧默认 profile 一次性清理并写 marker；Clear 提示与 AGENTS/PLAN/README/SECURITY/CHANGELOG 已同步；README/PLAN 注明 WebView2 Runtime ≥ 101.0.1210.39 |
| M2 | Medium（安全边界） | 主审 | 登录 hook 对 console 文档内任意 `fetch`/XHR 的 Bearer 都上报，不检查目标 origin | **已修（PR #61 已合并）**：仅捕获 `https://platform.deepseek.com` 同源请求；补齐 Request/URL/HeadersInit/XHR 形状；`tests/frontend/login-hook.test.ts` 7 条行为测试；安全/隐私文档已同步 |
| M3 | Medium（工程风险） | 主审 | CI 不校验 Tauri JS/Rust 兼容；Dependabot 可单边升 `tauri` crate 而 JS 被 hold 在 2.12.x | **已修（PR #61 已合并）**：`scripts/release/check_versions.py` 新增三方 major.minor 一致性门禁（已被 gates/CI/release 调用）；Dependabot hold cargo `tauri` minor/major；正反例已验证 |
| L1 | Low | 独立审查员 | CLI 版本检查并发时旧 local 结果晚到可覆盖新结果 | **未修**（保留为后续 Low）；见主报告 L1 |
| L2 | Low | 独立审查员 | 启动 autostart 自愈按旧快照可把刚关闭的自启写回 | **未修**（保留为后续 Low）；见主报告 L2 |
| L3 | Low | 独立审查员 | 设置/自启持久化失败完全无声，UI 却显示已保存 | **未修**（保留为后续 Low）；见主报告 L3 |
| L4 | Low | 主审 | 初始 tab 恢复后未重算 header stamp，极端竞态下 DeepSeek pane 残留 Kimi stamp | **未修**（保留为后续 Low）；见主报告 L4 |

## 修复明细（2026-12-19，PR #61）

### M2 — hook 捕获范围收紧

- 改 `src-tauri/src/login.rs` 的 `HOOK_JS`：新增 `isConsoleUrl(target)`（WHATWG `URL`、完整 origin 比较）与 `captureBearerHeaders(headers, target)`；仅对同源 fetch/XHR 的 `Authorization: Bearer …` 调用 `fromHeader`。
- fetch 输入覆盖字符串、`URL` 对象、`Request` 对象；`Headers.get`、sequence-of-pairs 数组、大小写不敏感普通对象三种 `HeadersInit` 形状均可读；XHR 在 `open` 时用 `WeakMap` 记录 URL；`localStorage.userToken` 兜底保留。
- 新增 `tests/frontend/login-hook.test.ts`（在 `tests/frontend/run.ts` 注册）：同源 fetch、跨源与仿冒域名、Request、URL 对象、HeadersInit 变体、XHR、localStorage 共 7 条，直接执行 `login.rs` 中的真实注入源码；前端测试 **30/30**。
- 同步 `SECURITY.md`、README 隐私段、AGENTS 登录捕获陷阱、PLAN §4、`CHANGELOG.md` `[Unreleased]`。

### M3 — Tauri 版本兼容门禁

- `scripts/release/check_versions.py` 在五载体检查之后、`--tag` 之前调用 `check_tauri_compat()`，要求 `src-tauri/Cargo.lock` 的 `tauri` 与 `package-lock.json` 的 `@tauri-apps/api`、`@tauri-apps/cli` major.minor 一致；不匹配输出明确修复提示并 exit 1。现有 `gates.sh`、CI、release 已自动继承该检查。
- `.github/dependabot.yml` 增加 cargo `tauri` 的 semver-minor/major ignore（patch 2.12.x 仍允许）；npm 原 `>=2.13.0` hold 保留；AGENTS 发版说明同步。
- 验证：当前锁文件通过（2.12.7 / 2.12.5 / 2.12.6，major.minor 2.12）；临时副本将 api 或 Rust `tauri` 改成 2.13 均非零退出；当前 tag v1.0.9 仍通过。

### M1 — 登录窗临时会话与旧 profile 清理

- `login.rs::open` 的 `WebviewWindowBuilder` 增加 `.incognito(true)`；关闭/Clear 销毁窗口后 InPrivate 会话随之丢弃；App 自己保存的 DPAPI usage token 不受影响。登录窗需要 WebView2 Runtime >= 101.0.1210.39（README/PLAN 已注明）。
- 新增 `login::clear_legacy_profile_once`，由普通 GUI `run()` setup 调用：若本地 app-data 目录没有 `login-profile-cleanup.v1`，启动 3s 后在现有本机窗口上通过 `ICoreWebView2_13::Profile()->ICoreWebView2Profile2::ClearBrowsingDataAll` 清理旧默认 profile；直接使用 WebView2 完成回调，只有回调成功才 `write_atomic(marker)`；失败/超时/回调丢失/派发失败都不写 marker，下次启动重试。`--test-ui`/`--test-login` 不走此路径。
- `src/settings.ts` 的 Clear 成功提示改为 `Cleared. Sign in again to authorize a new usage token.`；AGENTS、PLAN、README、SECURITY、CHANGELOG 同步为 InPrivate + 一次性清理 + 旧 Runtime 要求。
- 实机验收（2026-12-19 晚）：真实 DeepSeek 账号在 InPrivate 窗口的登录、关闭后重开为登录页、Clear 后重开为登录页、`ClearBrowsingDataAll` 运行时回调与 marker 落盘均已通过；见下面 [实机验收记录（2026-12-19 晚）](#实机验收记录2026-12-19-晚)。

### 人工验证清单（M1）

1. 首次启动本工作区构建的 exe，等待约 5 秒：`%LOCALAPPDATA%\com.shawnqi.quotatray\login-profile-cleanup.v1` 应出现，`%APPDATA%\QuotaTray\webview.log` 应有一行 `login: cleared the legacy WebView2 profile once`。
2. 登录 DeepSeek console 成功后关闭 `Sign in…` 再重新打开：应看到登录页而非已登录 console；点 `Clear` 后重开同理。
3. InPrivate 模式下验证码/跳转与 `--test-login` 的探针捕获仍正常（`LoginWindow OK`、`LoginWindow capture channel OK`）。
4. 若登录失败，看 `webview.log` 中的 `login: legacy WebView2 profile cleanup ...` 行；marker 只在清理完成后写入，失败会在下次启动重试。

## 验证记录（2026-12-19，最终工作区）

- 前端：`npx tsc --noEmit`、`npx tsc -p tsconfig.test.json`、`npx tsc -p tsconfig.node.json`、`npm run build`、`npm run test:frontend`（**30 passed**）。
- Python 门禁：`check_versions.py`（正例；临时副本 api/Rust 2.13 反例均 exit 1）、`check_contrast.py`（20/20）、`check_command_acl.py`、`check_docs.py`。
- Rust：`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings`、`cargo test --locked --lib`（**120 passed**）、`npx tauri build --no-bundle`（最终源码）。
- 运行时：最终 release exe 跑 `scripts/runtime_smoke.py` —— `--test-fetch` no-token/no cards、`--test-deepseek` no-api-key+no-user-token、`--test-usage` files=1 requests=2（walk == incremental）全过。
- 未执行（修复阶段记录）：真实账号登录、GUI 动态交互、真实 Dependabot 远端触发；前两项已在下面“实机验收记录（2026-12-19 晚）”中补齐。
- 首轮独立审查员因会话沙箱临时目录限制遇到 11 条 `cargo test` 环境性失败；主审把 TMP/TEMP 指到工作区 `src-tauri/target/review-tmp` 后 120/120 全过，与修复无关。

## 实机验收记录（2026-12-19 晚）

在真实 Windows 桌面 / 真实 DeepSeek 账号上按上方清单 1–4 走完；构建为当前工作区源码的 `npx tauri build --no-bundle` release exe（1.0.9，`src-tauri/target/release/quota-tray.exe`）。时间均为本地时间。

- **旧 profile 一次性清理（通过）**：把升级前原始 `%LOCALAPPDATA%\com.shawnqi.quotatray\EBWebView` 放回活动位置后首次启动；17:38:29.400 写出 `login-profile-cleanup.v1`（8 字节，内容 `cleared\n`），17:38:29.409 的 `%APPDATA%\QuotaTray\webview.log` 为 `login: cleared the legacy WebView2 profile once`。清理前该 profile 的 `Default/Network/Cookies` 有 2 条记录（host 均为 `platform.deepseek.com`，只统计 host 与条数，未读/记值）。marker 存在后再次启动不再清理。
- **InPrivate 登录与重开（通过）**：设置窗 `Sign in…` 打开登录窗并扫码登录成功，`18:03:37.645 login: candidate verified and saved`；约 1.5 s 后 `18:03:39.197 login: sign-in window closed`（窗口自动关闭回设置窗）。`18:03:54.956` 再点 `Sign in…` 重开，期间没有保存事件，实机看到的是 DeepSeek 登录页而非已登录 console。
- **Clear 与重开（通过）**：`18:04:09.554 credentials: cleared (apiKey=false userToken=false)`；Clear 按既有设计同时清掉已存的 API key 与 usage token。Clear 后重开同样看到 DeepSeek 登录页（首次加载要等一会儿，见下）。
- **清空后的 `--test-login`（通过，exit 0 / 8.2 s）**：`credentialSource=none (real config)`、`apiKeyConfigured=false`、`userTokenConfigured=false`、`verify=skipped(no-user-token)`；`MainWindow OK`、`SettingsWindow OK`、`SkillsWindow OK`、`TrayMenuWindow OK`、`LoginWindow OK`、`LoginWindow capture channel OK`、`LoginWindow fetch capture OK`。
- **恢复登录后的 `--test-login`（通过，exit 0 / 8.6 s）**：`credentialSource=file (real config)`、`apiKeyConfigured=false`、`userTokenConfigured=true`、`verify=ok`；四个 window OK、`LoginWindow OK`、`LoginWindow capture channel OK`、`LoginWindow fetch capture OK`。此前 `19:14:17.619 login: candidate verified and saved`，约 1.4 s 后窗口自动关闭。
- **正常刷新（通过）**：重新登录后 `deepseek-cache.json` 写回 `fetchedAt=2026-12-19T19:14:17.62+08:00`、`usageError` 为空、`monthTokens=1445089805`；`balanceError=no-api-key`（API key 被 Clear 清掉后尚未重新粘贴；重新登录只恢复 usage token）。恢复 token 后未再清空。
- **实机观察（当晚记录，不阻塞验收）**：InPrivate 登录窗首次加载 console 登录页较慢（空白/转圈约 20–30 s 才出现）；Clear 后连续快开快关的那段时间，有一次登录页出现但右侧微信扫码二维码为空，**重启 app 后同一登录页二维码正常显示并扫码成功**。另：本机工作区曾被沙箱打上 Low Mandatory Level，从工作区路径直接启动任何 exe（含旧 v1.0.9）时 WebView2 初始化失败（`0x800700AA`）；把根目录完整性标签改回 Windows 默认 `Medium` 后工作区 release exe 正常启动，此现象与仓库代码无关。后续隔离复现见下一条。
- **P1 观察跟进（隔离 root + 临时 WebView2 CDP，2026-12-19 晚）**：脚本化点击 `Sign in…` 后，登录页 target 在 0.3–0.5 s 出现；正常时微信二维码 iframe 在 1.1–1.4 s 出现，截屏可见完整二维码。隔离 root 里 `clear_credentials` 后第一次仍快；连续 4 次「打开约 2.6 s 就关」后，第 2–4 次 2.6 s 内看不到 iframe，紧接着再打开一次 iframe 要 **37.5 s** 才出现，稍后再开仍要 **28.6 s**；**重启 app 后回到 1.35 s**。故慢/空白的是**微信二维码 iframe 的加载**，主登录页不慢；它可由连续快开快关触发（Clear 后第一次仍正常，Clear 不是充分条件），是「还没加载出来」而非被清除，重启可恢复。未改代码，记录为已知观察项。
- **测试过程噪声**：`18:06:13` 的 `webview.log` 有一条 `failed printing to stdout ... (os error 232)` panic 行——是验收中一次用 shell 直接重定向 `--test-login` 输出、PowerShell 未等 GUI 子进程结束就关闭管道所致；改用等待进程退出并读文件的调用后，两次 `--test-login` 都 exit 0 且输出完整（见上），与产品无关。
- **旧残留旁注**：清理后（退出 app 复核）活动 profile 的 `Default/Network/Cookies` 为 0 条（清理前 2 条），即清理动作落在其上；`EBWebView` 内还有一个日期停在 2026-11-15 的嵌套旧目录 `EBWebView\EBWebView\Default\Network\Cookies`，其中仍有 2 条 `platform.deepseek.com` cookie（只统计 host）。它看起来是更早版本的旧 profile 残留，`ClearBrowsingDataAll` 未触及；是否需要后续清理待维护者定夺。

## 残余与后续

- **实机验收新增观察**：见上方“实机验收记录（2026-12-19 晚）”的实机观察与旧残留旁注。微信二维码空白已复现为连续快开快关后 iframe 加载延迟 28–37 s（重启后 1.35 s 恢复），是慢而非缺失；2026-11-15 嵌套旧 profile 残留仍待定夺。
- **接受的 Low 残余（修复审查 L2）**：先升级新构建（会写 marker）→ 回退到旧版（旧登录窗又把 console session 写回默认 profile）→ 再升级新构建时，marker 已存在会跳过清理；旧 cookies 仍留磁盘，但新登录窗 InPrivate 不会读取它们。若需彻底清除，可删除本地 app-data 下的 marker 后重启，或清 WebView2 profile。
- **已补文档的 Low（修复审查 L3）**：极旧 WebView2 Runtime（< 101.0.1210.39）下 `.incognito(true)` 不生效；README/PLAN 已明确最低版本。当前 Evergreen 安装均满足；未增加旧 Runtime 的运行时探测。
- **未证实**：`<base href>` 语义差异仅理论，无证据表明 console 使用跨源 base；不记为缺陷。
- **未修的后续 Low**：主报告 L1–L4（CLI 版本检查乱序、autostart 自愈旧快照、设置持久化失败无声、初始 tab header stamp 竞态）。
- **未修的已知 deferred/backlog**：见 `HANDOFF.md` 的剩余项与明确不修清单。

## 本目录文件

| 文件 | 内容 | 是否原样 |
| --- | --- | --- |
| [README.md](README.md) | 本页：唯一状态入口、修复、验证、残余、人工验证清单 | — |
| [REVIEW-TAURI-2026-12-19.md](REVIEW-TAURI-2026-12-19.md) | 修复前主审全量报告（基线 `581016e`）：M1–M3、L1–L4、验证、已知遗留；文首已加归档状态说明 | 正文为审查快照 |
| [REVIEW-TAURI-2026-12-19-independent-raw.md](REVIEW-TAURI-2026-12-19-independent-raw.md) | 修复前后端/安全独立审查员原始关闭消息（Approve、3 Low、测试盲区） | 正文原样；仅路径脱敏 |
| [REVIEW-TAURI-2026-12-19-FIXES-independent-raw.md](REVIEW-TAURI-2026-12-19-FIXES-independent-raw.md) | 修复审查员两轮关闭消息（首轮 3 Low；增量复核 Approve） | 正文原样；仅路径脱敏 |

> 两份原始审查消息的正文未改；其中的 Markdown 链接原为审查员按其生成时的工作区根目录写出的本机绝对路径，建档时只把路径前缀重写为仓库相对链接（路径脱敏），未改正文。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
