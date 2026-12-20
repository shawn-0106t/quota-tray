# Quota Tray Tauri 版本全量 Code Review

- 审查日期：2026-12-19（Asia/Shanghai）
- 审查对象：当前 `main`，提交 `581016e`（`v1.0.9-2-g581016e`，`v1.0.9` 之后仅 `package-lock.json` / `src-tauri/Cargo.lock` 两个依赖 bump）
- 审查方式：只读静态审查 + 本地门禁/测试/build 复验 + 1 名独立只读 subagent
- 结论：**Request Changes（主审）**；无 Critical / High，当前构建与门禁全绿，发现 **3 条 Medium、4 条 Low**。Medium 集中在登录窗隐私/凭据边界与 Tauri 发版兼容门禁，不阻塞当前版本的基本使用。
- 独立审查员结论：**Approve**（仅后端与安全边界；3 条 Low；原文见 `REVIEW-TAURI-2026-12-19-independent-raw.md`，正文未改，仅本机路径脱敏为相对链接）

> **归档状态（2026-12-19）**：本文件是修复前的审查快照（基线 `581016e`）。M1/M2/M3 随后已在 PR #61 中修复并合并（merge commit `cb7538f`），L1–L4 未修；最新状态、修复明细、验证与残余以同目录 [README.md](README.md) 为准。以下为审查当时正文。

---

## 1. 结论一览

| 数量 | Critical | High | Medium | Low |
| --- | --- | --- | --- | --- |
| 本次主审汇总 | 0 | 0 | 3 | 4 |

| ID | 级别 | 来源 | 位置 | 问题 |
| --- | --- | --- | --- | --- |
| M1 | Medium（隐私/契约） | 主审 | `src-tauri/src/login.rs:87-136, 521-531`；`src-tauri/src/lib.rs:377-427, 830-851` | 关闭登录窗或 Clear 都不清 WebView2 console session；console 的 cookies/localStorage token 留在持久 profile，重开登录窗可直接再次捕获；与 AGENTS「关闭即结束 session」及 README/SECURITY 的边界描述不符 |
| M2 | Medium（安全边界，条件触发） | 主审 | `src-tauri/src/login.rs:485-539` | 登录 hook 对 console 文档内 **所有** `fetch`/XHR 的 `Authorization: Bearer ...` 都上报，不检查请求目标；跨源 Bearer 也会被送到 DeepSeek 验证端点，极少数情况下可能被保存 |
| M3 | Medium（工程风险） | 主审 | `.github/workflows/ci.yml`、`.github/workflows/release.yml`、`.github/dependabot.yml:11-15, 40-43` | CI 不校验 Tauri JS API/CLI 与 Rust crate 的 minor 兼容；Dependabot 可单独把 `tauri` crate bump 到新 minor，而 JS 被 ignore 锁在 2.12.x，重现 v1.0.8 的「CI 全绿、tag 发版构建才失败」 |
| L1 | Low | 独立审查员 | `src-tauri/src/lib.rs:674-678, 1005-1006, 243-245`；`src-tauri/src/update.rs:97-123` | 两条并发 CLI 版本检查可乱序覆盖 `state.update`；较旧的 local 结果晚到会回退已修好的 H2 症状 |
| L2 | Low | 独立审查员 | `src-tauri/src/lib.rs:1025-1029`；`src-tauri/src/settings.rs:214-237, 357-393` | 启动 autostart 自愈用旧 settings 快照，可把用户刚保存的 `AutoStart:false` 在注册表重新写回 |
| L3 | Low | 独立审查员 | `src-tauri/src/settings.rs:128-134`；`src-tauri/src/lib.rs:272-281, 560-567` | 设置/自启持久化失败完全无声；内存与 UI 显示已保存，重启后静默回退 |
| L4 | Low | 主审 | `src/main.ts:43, 754-810, 382-435` | 初始 tab 恢复后没有重算 header stamp；冷启动/恢复重载时若两个 provider 事件先于 `get_state` 落地，DeepSeek pane 上可能留着 Kimi 的旧 `Updated` / `Fetch failed` stamp，直到下一次更新或切 tab |

---

## 2. 确认发现详情

### M1 — 登录窗关闭/Clear 不清 console session，浏览器 profile 中仍留有可被重新读取的 token

**证据**

- `src-tauri/src/login.rs:87-103` 用 `WebviewWindowBuilder::new(...).initialization_script(&hook)...build()` 创建登录窗，没有设置 `incognito`，也没有独立的临时 `data_directory`；因此使用 Tauri/Wry 默认的持久 WebView2 profile（项目文档写明位于 `%LOCALAPPDATA%\com.shawnqi.quotatray`）。
- `src-tauri/src/login.rs:132-136` 的 `close()` 只调用 `w.close()`；`src-tauri/src/lib.rs:830-851` 放行 `CloseRequested`，只做 `new_session()`、打日志并延迟恢复设置窗；全仓没有 `clear_browsing_data` / 清 cookie / 清 localStorage 的调用。
- `src-tauri/src/login.rs:521-531` 的 hook 兜底直接读取 console 自己持久化的 `localStorage.getItem('userToken')`，说明 App 确实会从该 browser profile 读回登录态。
- `src-tauri/src/lib.rs:377-427` 的 `clear_credentials` 只清 app 自己的凭据文件、cache、并关登录窗，不触碰 WebView2 profile。
- 与仓库契约冲突：`AGENTS.md:195` 写「Closing it ends the console session too, so the next sign-in starts clean」；`README.md:67-71, 108-111` 写该 profile 里没有 App 读回的东西、离开登录页的只有候选 token；`SECURITY.md:32-39` 把登录窗描述为只有候选 token 通过被取消的导航离开。

**触发与影响**

1. 用户在 `Sign in…` 登录 DeepSeek console 后关闭登录窗（或退出 App，或点 `Clear`）。窗口确实被销毁，但 console 的 cookies 与 `localStorage.userToken` 仍留在持久 WebView2 profile。
2. 下次打开 `Sign in…`，console 通常仍是已登录状态，不需要用户重新认证；hook 的 `fromStorage()`（800/2500/6000ms 定时器）会直接读到旧 token 并交给宿主验证、保存。README 的 Clear 文案（「Signing in again stores the usage token the console already has」）与 AGENTS「重开会再次保存是正常」说明这一「重开即再次捕获」现象部分被预期；但「关闭就结束 console session」以及「程序不从 WebView2 profile 读回任何状态」的表述是不成立的。
3. 对共用 Windows 账号、便携 exe 清理、或用户以为 `Clear` 已移除所有登录痕迹的场景，console 登录态仍在该 profile 中，且它不在 `deepseek-credentials.json` 的 DPAPI 封装范围内。README 已声明便携模式不是「宿主机零残留」，所以这是**边界声明不一致 + 隐私残留**，不是远程 token 泄露；本次列为 Medium。

**证据等级**：代码路径 + Tauri 2.12.7 / Wry 0.57 默认 WebView2 profile 行为可确认；未实际登录真实账号验证 cookie 持久化。

**建议（二选一，先做产品决策）**

- 若「关闭登录窗 = 结束 console 会话」是目标：给登录窗使用 `incognito(true)` 或独立临时 `data_directory`，并在关闭与 `Clear` 时清 browsing data / cookies / storage（`clear_browsing_data` 或等价机制）；验证重开不会自动读取旧 token。
- 若保留会话是刻意取舍：修正 `AGENTS.md`、`PLAN.md` §7、`README.md` 隐私段与 `SECURITY.md`，明确「关闭只销毁窗口，不清 DeepSeek console 的 cookies/localStorage；再次 Sign in 可能立即重新保存已有 token」，并在设置窗的 Clear 文案里直说 console 登录态仍保留在 WebView2 profile。不要继续声称「closing it ends the console session」。

---

### M2 — 登录 hook 捕获 console 文档内任意请求的 Bearer，未限制目标 origin

**证据**（`src-tauri/src/login.rs:485-539`）

- `deliver(value)` 只检查 `location.origin === 'https://platform.deepseek.com'`，然后调用 `send({kind:'token', token})`。
- `fetch` wrapper 在每次调用时取 `init.headers || input.headers`，无条件调用 `fromHeader(headers.get('Authorization'))` 或 `fromHeader(headers.Authorization || headers.authorization)`；`fromHeader` 只做 `Bearer\s+(\S+)` 正则，没有检查 `target` URL。
- XHR wrapper 对任何 `setRequestHeader('Authorization', ...)` 调用同样无条件 `fromHeader(value)`。
- 同一文件 `learnUsage(target, headers)`（541-560 行）明确检查了 `absolute.indexOf('https://platform.deepseek.com/') !== 0` 才上报端点形状——token 捕获路径缺少对应的目标过滤。
- 宿主 `on_navigation` 收到 `kind=token` 后调用 `submit_token`；`verify_and_save` 会把该值作为 `Authorization: Bearer <token>` 发往 `platform.deepseek.com` 的候选 usage URL；通过校验就 DPAPI 保存。

**触发与影响**

- 只要 console 文档自身向其他 origin（例如 `api.deepseek.com`、同期服务的子域、第三方 API）发出带 `Authorization: Bearer ...` 的 `fetch`/XHR，hook 就会把该第三方 Bearer 当作候选 usage token 上报。`location.origin` 检查防的是「SSO/帮助页文档」，防不了「console 文档发起的跨源请求」。
- 最直接的后果是该 Bearer 被发往 `https://platform.deepseek.com/api/*/usage/*` 验证（即使被拒绝，也已经离开本机到另一个服务）；如果该 token 恰好也通过 usage 校验，则会被当成用户 token 覆盖保存。这不是任意窃取，但超出了「只捕获 console 自己的 usage userToken」的最小数据面。
- 本次未观察到真实 console 当前是否发出跨源 Bearer 请求，因此标为条件触发的安全边界 Medium，而非已证实可利用漏洞。

**建议**

- 在 `fetch` wrapper 中计算 `new URL(target, location.href)`，仅当请求 URL 属于明确允许的 console API origin/路径（至少先收紧到 `https://platform.deepseek.com`，必要时观察后白名单具体 auth 端点）才调用 `fromHeader`；XHR wrapper 需从 `open(method,url)` 记录请求 URL 后同样判断。`learnUsage` 已有 URL 过滤可复用同一判定。
- 加一条回归测试/最小注入脚本测试：跨源 `fetch` 的 Bearer 不上报；console 同源 usage 请求的 token 正常上报。

---

### M3 — Tauri JS/Rust 兼容性不在 CI 门禁内，下一次 `tauri` crate minor bump 可能再次在发版时才炸

**证据**

- 当前版本经本地 build 实际验证为兼容：`@tauri-apps/api 2.12.5`、`@tauri-apps/cli 2.12.6`、Rust `tauri 2.12.7`；`npx tauri build --no-bundle` 通过（日志首行即 Tauri CLI 的 `Looking up installed tauri packages to check mismatched versions...`）。
- `.github/workflows/ci.yml:97-139` 只跑 `tsc`、Vite build、前端测试、Rust fmt/clippy/build/test、文档与 runtime smoke；**没有 `npx tauri build`，也没有读取 crate 与 JS 包 major.minor 的版本一致性 gate**。`release.yml:146-152` 才在 tag 上真正跑 `npx tauri build --no-bundle`。
- `.github/dependabot.yml:25-43` 对 npm 的 `@tauri-apps/api`、`@tauri-apps/cli` 设了 `>=2.13.0` ignore（锁在 2.12.x），但 `:7-15` 的 cargo `minor`/`patch` 分组没有任何 `tauri` crate 的 ignore；`src-tauri/Cargo.toml:16` 是 `tauri = "2"`，允许自动升到 2.13+。
- `HANDOFF.md` 记录 v1.0.8 首次 tag 正是因 `@tauri-apps/api 2.13.0` 与 Rust `tauri 2.12.7` 失配而失败，当时修法是 hold JS 包。该修法只防住了 JS 先跑，没有防住货架另一侧：crate 单独先跑。

**触发与影响**

下一次 Tauri 2.13 发布后，Dependabot 的 cargo-minor-and-patch PR 可把 `src-tauri/Cargo.lock` 里的 `tauri` 升到 2.13.x，同时 npm 仍被 ignore 留在 2.12.x。PR 的 `npm run build`、`cargo clippy/build/test`、前端测试全绿并可合并；直到打 `v*` tag、`release.yml` 跑 `npx tauri build` 才报版本失配，发布被阻塞。不是当前功能缺陷，但属于可预见的发版工程缺口。

**建议**

- CI 增加一个廉价的版本对齐 gate（例如解析 `package-lock.json` / `Cargo.lock` 中 `@tauri-apps/api`、`@tauri-apps/cli`、`tauri` 的 major.minor，与升级策略一致；至少应与 `check_versions.py` 同级的显式检查）。
- 或在 `.github/dependabot.yml` 同时 ignore cargo `tauri` 的 semver-minor，直到与 JS 包一起人工升级；并保留 release 构建作为最终验证。
- 若愿意付构建成本，CI windows job 可跑 `npx tauri build --no-bundle`（或等价的 `tauri build --debug` 兼容性入口）做预检，而不是只到 tag 才验证。

---

### L1 — 并发 CLI 版本检查乱序写，可回退已修好的 H2 症状（独立审查员）

- `check_and_emit`（`src-tauri/src/lib.rs:674-678`）在 `update::check_cached().await` 返回后**无条件**覆盖 `state.update` 并 emit，没有 generation。
- 启动检查（`:1005-1006`）与 `refresh_now` 再次 spawn 的检查（`:243-245`）可并发。`update.rs::LatestCache.get_or_fetch`（`:97-123`）还在释放锁后才 await 网络，返回后无条件写 `(Instant::now(), latest)`，允许晚返回的旧抓取覆盖新结果。
- 场景：冷启动 A 检查在 `tokio::join!` 里已探到旧 `kimi --version`（2.8.0），网络段慢；用户升级 CLI 到 2.9.0 并手动 Refresh，B 先返回并写入「2.9.0，无更新」；A 的慢响应后到，用旧 local 结果重算并覆盖为「2.8.0，有更新」，并 emit `update-status`。面板/设置窗 CLI 行和 `Update` badge 回退，直到下一次手动 Refresh。
- 测试盲区：`update.rs:335-369` 只串行调 `check_cached_with`，没有并发/乱序用例；`check_and_emit` 无测试。
- 建议：给 `state.update` 写入加单调 generation（仅最新调用可写/emit）；`LatestCache` 记录 fetch 起始时间，完成时若已有更新的 `at` 不覆盖，或直接对 CLI 检查做单飞/串行化。

### L2 — 启动 autostart 自愈可用旧快照把用户刚关闭的自启写回（独立审查员）

- `src-tauri/src/lib.rs:1025-1029` 启动时在 `spawn_blocking` 里克隆一份 settings 后调用 `repair_auto_start(&data)`；`repair_auto_start`（`settings.rs:214-237`）只按这份旧 `data.auto_start` 判断，探测完成后无条件 `write_run_value`。
- `save_settings`（`lib.rs:557-567`）→ `apply_auto_start`（`settings.rs:357-393`）则在用户关闭 `AutoStart` 时删除 Run 值。
- 场景：启动时 `AutoStart:true`；自愈任务已读到旧快照并进入 `read_run_value`/`entry_is_stale` 的注册表与文件探测（离线 SMB/杀软下可拉长）；用户打开设置关闭开机自启并保存，Run 值被删除；自愈随后按旧快照（仍为 true、Run 缺失或确定失效）把当前 exe 写回。结果：`settings.json` 为 `AutoStart:false`、界面显示关闭，但下次登录仍自启；之后每次启动的 `repair_auto_start` 因 `auto_start==false` 不再处理，除非用户再次显式保存。
- 建议：自愈在真正写回前重新读取当前 `AppState.settings.auto_start`（false 则放弃），或让自愈与 `apply_auto_start` 共用锁并在锁内重判；补一条「启动自愈与显式关闭并发」的测试（可将探测函数参数化）。

### L3 — 设置/自启持久化失败完全无声，内存与界面却显示成功（独立审查员）

- `settings.rs:128-134` 的 `save()` 返回 `()`，`write_atomic` 的 bool 被丢弃；`lib.rs:560-567` 的 `save_settings` 先改内存、保存、应用自启再关窗，没有失败返回值；`lib.rs:272-281` 的 `set_active_tab` 同型。
- 场景：只读便携目录、磁盘满、杀软占住 `settings.json` 使 rename 失败、或 HKCU Run 写失败。用户改 theme/interval/AutoStart 点 Save：字体/调度/窗口行为立刻按新值生效，窗口照常关闭，没有错误文字；注册表失败只写 `webview.log`，UI 仍显示已开。重启后设置静默回退。
- 这与 PLAN §7「所有 IO/注册表失败只通过界面文字或状态字段暴露、不弹对话框」的基线不符；设置保存路径目前既无 UI 文案，也无状态字段，部分路径连日志都没有。
- 建议：`settings::save` 返回 `bool`；失败时不改内存或回滚，并让 `save_settings` 返回 Result、前端显示一行失败提示且不关闭设置窗；至少增加持久化失败状态并入 `get_state`。`set_active_tab` 失败同样回滚并记日志。补失效目录/被占文件测试。

### L4 — 初始 tab 恢复后未重算 header stamp，极端竞态下 DeepSeek pane 显示 Kimi stamp（主审）

**证据**：`src/main.ts:43` 模块初始 `tab = 'kimi'`。DOMContentLoaded 先注册 `quota-updated` / `deepseek-updated` 等监听（`:754-782`），事件回调 `renderQuota` / `renderDeepseek` 会立即调用 `renderStamp()`，而 `renderStamp`（`:382-435`）按当时的 `tab` 选 Kimi 或 DeepSeek 数据。之后才 `await initTheme()` 拿 `get_state`（`:788-790`），在 `:797-802` 把 `tab` 恢复为持久化的 `activeTab` 并 `applyTab()`。**`applyTab()` 只同步 radio 与 pane 的 hidden，不调用 `renderStamp()`**；随后的 `:804-810` 只有在 `!quotaLive` 时调 `renderQuota(state.quota)`，且 DeepSeek 快照在 `get_deepseek().then(...)` 中只有 `!deepseekLive` 才调 `renderDeepseek(r)`。两者皆已 live 时，没有任何一次后续 `renderStamp`。

**触发**：持久化 `ActiveTab = deepseek`，且在 `get_state` 返回/`tab` 恢复前，`quota-updated` 与 `deepseek-updated` 两条事件都已到达（例如恢复重建/重载页面时后台轮询或手动刷新恰好在途，或冷启动初始化很慢且用户触发刷新）。最后一次事件按 `tab='kimi'` 算出并写入 Kimi 的 stamp（可能是 `Updated HH:MM` / `Not configured` / `Fetch failed`，也取决于当时数据）；`tab` 恢复为 DeepSeek 后不会重算，于是 `Updated` 归属与 pane 内容不一致，直到下一次 provider 事件或用户切 tab。窗口高度由 `setTimeout(reportHeight,120)` 兜底，不会被永久留错；**只有 stamp 没有兜底**。

**建议**：在 `applyTab()` 之后（`:803` 附近）显式调用一次 `renderStamp()`；或把「恢复 tab」放在任何 data render 之前。可加一个不依赖真实 DOM 的初始化顺序测试（把 tab 恢复与 stamp 选择提成纯函数，或给启动流程加最小的可注入状态测例）。

---

## 3. 本地验证记录

### 3.1 基线与范围

- 审查开始时 `git status --short` 干净，`main` 指向 `581016e`。`git diff v1.0.9..HEAD` 只有 `package-lock.json` 与 `src-tauri/Cargo.lock` 两个依赖升级；没有源码变更。因此本报告对源码的结论同样适用于已发布的 `v1.0.9`。
- 通读 Rust：`src-tauri/src/` 20 个模块（`lib.rs`、`main.rs`、`credentials.rs`、`deepseek/{mod,client,credentials,parse}.rs`、`kimi_usage.rs`、`login.rs`、`panel.rs`、`polling.rs`、`quota.rs`、`recovery.rs`、`selfupdate.rs`、`settings.rs`、`skills.rs`、`state.rs`、`theme_watch.rs`、`tray.rs`、`update.rs`）、`tauri.conf.json`、`build.rs`、`Cargo.toml`、capabilities / permissions；生成 ACL 展开。
- 通读前端：`src/{main,settings,skills,menu,common,format,view}.ts`、`src/*.css`、四个 HTML、`tests/frontend`；静态核对 4 个页面所有 `el('id')` / `getElementById('id')` 引用均在对应 HTML 中存在（29/19/5/1 个，无缺失）；全前端没有 `innerHTML`/`outerHTML`/`eval` 等 sink。
- 通读工程：`.github/workflows/{ci,release}.yml`、`.github/dependabot.yml`、`scripts/{gates.sh,check_command_acl.py,check_docs.py,runtime_smoke.py}`、`scripts/release/{check_versions.py,make_release_zip.py}`、`package.json`、`vite.config.ts`、`.gitignore` 以及 `PLAN.md`/`AGENTS.md`/`HANDOFF.md`/`SECURITY.md`/`README.md` 的相关契约。
- 未深审：`demo/` 的冻结设计稿与截图脚本、`REVIEW-PACK.md`（gitignored 生成物）、历史 `docs/HANDOFF-archive.md`、`CHANGELOG.md` 历史细节；这些不作为本次功能发现依据。

### 3.2 实际运行结果

| 检查 | 结果 |
| --- | --- |
| `npx tsc --noEmit`、`npx tsc -p tsconfig.test.json`、`npx tsc -p tsconfig.node.json` | 通过 |
| `npm run build`（Vite 8.4.2，4 页） | 通过；24 modules，产物正常 |
| `npm run test:frontend` | **23 passed / 0 failed**（`TZ=Asia/Shanghai`） |
| `python demo/check_contrast.py` | 通过，**20/20 pairs** |
| `python scripts/check_command_acl.py` | 通过（所有 `invoke` 已授权、无未使用授权） |
| `python scripts/check_docs.py` | 通过 |
| `cargo fmt --check` | 通过 |
| `cargo clippy --all-targets --locked -- -D warnings` | 通过 |
| `cargo build --locked` | 通过 |
| `cargo test --locked --lib` | **120 passed / 0 failed**（在把 `TMP`/`TEMP` 指到工作区 `src-tauri/target/review-tmp` 后复跑） |
| `python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe --workdir src-tauri/target/smoke` | 通过：`--test-fetch` no-token/no cards；`--test-deepseek` no-api-key+no-user-token；`--test-usage` files=1 requests=2，walk==incremental |
| `npx tauri build --no-bundle` | 通过（约 2m53s，release LTO 构建，生成 `src-tauri/target/release/quota-tray.exe`） |
| 当前版本载体 | `package.json` / `package-lock.json` / `tauri.conf.json` / `Cargo.toml` / `Cargo.lock` 均 `1.0.9`；JS `@tauri-apps/api 2.12.5`、`@tauri-apps/cli 2.12.6`，Rust `tauri 2.12.7`，`reqwest 0.13.5`、`windows 0.62.2`、`webview2-com 0.39.1` |

**关于一次 `gates.sh` 首轮失败**：整条 `bash scripts/gates.sh` 首轮在 `cargo test` 阶段有 **11 个 temp-dir 用例**报 `Os code 5 PermissionDenied` 或路径不存在（`os error 3`）；失败点全在 `fs::create_dir_all(...).expect("temp dir")` / 测试写临时文件，没有业务断言失败。把 `TMP`/`TEMP` 指到工作区内新建临时目录后复跑 `cargo test --locked --lib`，**120/120 全通过**；独立审查员在同一会话的沙箱中运行 `cargo test` 也复现了同一批环境性 temp-dir 失败，所以它无法独立确认 120 全绿。这是本机会话/沙箱对系统 `%TEMP%` 写入的限制，不当作仓库缺陷。

**未执行/未动态证实**：

- 没有运行会读取真实凭据或触碰真实 console 的 `--test-fetch`（真实 token）、`--test-deepseek`（真实网络）、`--test-login`、`--test-ui`（会显示真实窗口）；未做真机 DPI、WebView2 崩溃重建、登录流程动态复现。
- M1/M2/L4 为代码 + 框架默认行为推演；L1/L2 为窄时序竞态推演；均未做运行时注入/压力复现，报告已按证据等级标注。

---

## 4. 做得好的部分

- **权限/命令边界**：四个本地窗口各有独立 capability，应用命令按页面拆分到 `permissions/app.toml`，并有 `check_command_acl.py` 双向检查；无 `remote` capability；登录窗无任何 capability；`open_latest_release`/`open_releases`/`open_console` 不接受前端 URL；`menu_action` 白名单。生成的 `acl-manifests.json` 确认应用自定义 ACL 生效，登录窗远程内容与本地 IPC 均被拒。
- **登录捕获通道**：取消导航 + per-window closure nonce + 文档 origin 检查 + 端点学习白名单（`usage_base_from` 精确 host/无 userinfo/无端口/仅 `/usage` 段），没有把远程页面直接接进 Tauri IPC；`--test-login` probe 不会学习端点。
- **凭据保护**：DeepSeek DPAPI 逐字段加密，`seal` 失败不降级明文；`FILE_LOCK` 串行化迁移/save/clear；Clear 写空 marker 并验证 shared/private 两份副本；`clears` 代际防手工粘贴回流；`load_cache`/`save_cache` 均检查「现在是否有账号」；Kimi token 只读且不发往别处；日志与诊断不打印值。
- **解析与防漂移**：DeepSeek `parse_balance` 形状门、month/range 文档形状区分、负数夹 0、1e-8 量子归整、`usage_looks_unparsed` 只看 month 原始 `total` 行；Kimi 配额对非有限数、越界整数、无内容载荷、`limits[0]` 回退都有防御与测试；Kimi usage 增量扫描只读计数、不存日志原文。
- **调度与恢复**：双 provider 独立 schedule/gate；凭据变更等待 in-flight 旧 fetch；DeepSeek 自更新 gate 复用等待期间答案、失败不吃 6h 缓存；WebView2 recovery 单飞、1/2/5s 退避、30s 上限；前端跨 tab 的 stamp 与高度逻辑在正常路径设计细致。
- **工程门禁**：版本五载体、gitleaks、构建 job 只读 + publish job 单独写权限、release 重复跑 code gates、源码 zip 与 SHA256 暂存后按顺序 rename、文档漂移与 CLI 常量跨语言检查、无凭据 runtime smoke，整体完整度高于多数同类小工具。`npx tauri build` 在当前依赖 bump 后实际可通过。

---

## 5. 已知/遗留项复核（不计为新缺陷）

以下为 `HANDOFF.md`「剩余项 / 明确不修」或 PLAN 已记录内容，本次复读确认仍存在；列此供决策，不与上面的新发现混淆：

- **`range_shape` 混合文档边界**（HANDOFF deferred polish）：`src-tauri/src/deepseek/parse.rs:356-377` 的 `range_shape` 只要任一行带 `buckets` 数组且所有桶都不匹配，就返回 `any_buckets_key && !any_bucket`；或任一桶匹配即返回 true。混合「一行 `buckets:[]` + 一行改名 key 但有内容」会被判为合法零用量，`parse_today` 只读 `buckets` → 当日被画成 `¥0.00` 而不是失败。仍建议按 HANDOFF 补「任一行缺 `buckets` 数组即失败 / 不允许混合」。
- **skills 窗口加载依赖 `skills-show` 事件**：`src/skills.ts:87-96` 只在 `DOMContentLoaded` 后才 `listen('skills-show')` 且不 await；`src-tauri/src/lib.rs:504-520` 发出事件、`recovery.rs:1019-1025` 最多等页面 load 2s。早期 show 或慢恢复可能丢事件，窗口停在「Loading…」，需手动 Refresh 或重开。独立审查员确认这是旧 backlog「skills reload」而不是新缺陷。
- **`token-expired` 30 s 重试**（`polling.rs`/`client.rs`）：DISCUSS 明确不改；每轮最多 4 请求。
- **login `pending`/`verifying` 微时序**（`login.rs`）、recovery generation 先 bump 后 destroy、settings.json 解析失败重置 `auto_start`、换号/在途缓存门粒度为「有没有账号」、month amount/cost 共享形状、`usageBase` 单字段、tooltip 128 wchar 上限无断言、app-update 6 h `Instant` 缓存、`token-expired` 无退避等：均已在 PLAN/HANDOFF/AGENTS 记录为明确取舍或旧 backlog，本次未升级为新发现。
- **环境性观察**：`cargo test` temp-dir 用例在受限 `%TEMP%` 下对沙箱敏感；CI `windows-latest` 正常，但本地审查若遇到同类 `Os code 5/3` 应将 `TMP`/`TEMP` 指向工作区可写目录复跑，不要误判为断言回归。

---

## 6. 测试覆盖盲区（来自独立审查员，非缺陷）

- `src-tauri/src/deepseek/client.rs:814-972` 只覆盖纯函数（`usage_base_from`、`sanitize_version`、`token_accepted`、`today_window`）；`fetch_usage_body` 的候选 base 走查、200 非 JSON、错误信封、transient 优先于 refusal、只在接受后记住 base，以及 `verify_user_token`/`verify_and_save` 的重试路径全部零测试。这些正是历史上多次出 Critical/High 的地方。
- `login.rs:564-596` 只测 `transient` 与 `clear_won` 两个纯比较；`verify_and_save` 的 epoch/clears 交织、pending 交接、写后擦除均靠注释与推演保证。
- `polling.rs:252-298` 只测 gate 策略；`run_loop` 的 retime/reschedule/跳过 tick、`safe_refresh*` 的 fill/cache/emit 编排无测试。
- `recovery.rs:1067-1116` 只测 `classify`/`backoff_after`/`tail_from_line_boundary`；`gate_show`/`handle_batch`/`do_rebuild` 的 whole-window 状态机无测试。
- `lib.rs` 的 `save_credential`、`clear_credentials`、`save_settings`、`run_app_update_check`、`check_and_emit` 等命令与自更新状态机无测试；`update.rs::LatestCache` 的并发覆盖、`repair_auto_start` 的真实写回也只有纯函数级覆盖。
- 前端 `tests/frontend` 23 条只覆盖纯 `format`/`view` 函数；四个窗口的 DOM 绑定、IPC、事件顺序、尺寸/动画没有自动化测试（本次仅主审做了静态 DOM ID 核对，未运行 GUI）。

---

## 7. 建议优先级

1. **先决策并修 M2**（低改动、直接收紧凭据捕获范围）：在 hook 捕获 Authorization 前检查请求 URL origin；补跨源 Bearer 不上报的测试。
2. **决策 M1**：若 Clear/关闭应当登出 console，就给登录窗隔离临时 profile 并在关闭/Clear 清 browsing data；否则至少修正 AGENTS/PLAN/README/SECURITY 的错误声明，并让 Clear 文案明说 console 登录态不由 Clear 移除。
3. **补 M3 兼容性门禁 / Dependabot 策略**：CI 加 JS API/CLI 与 `tauri` crate major.minor 对齐检查，或先 ignore cargo `tauri` 的 semver-minor；避免下一次发版才失败。
4. **下一轮 cleanup 收 L1–L4**（均为 Low，但有明确修法）：CLI 更新 generation/单飞；autostart 自愈写前重读当前设置/加锁；设置持久化失败回传 UI 状态；`applyTab()` 后补一次 `renderStamp()`。
5. **按需补历史盲区测试**：优先给 `fetch_usage_body` 候选走查、`verify_and_save` 状态机、`run_loop` 调度、`do_rebuild` 写参数化单测；其次前端 DOM/IPC 测试。

---

## 附录 A — 独立审查员原始结论（原样转交，仅路径脱敏）

独立审查员 `tauri-reviewer`（provider `dsh-opencode-go`，model `deepseek-v4.1-flash`，reasoning effort `max`）的完整 closing message 保存在单独文件 `REVIEW-TAURI-2026-12-19-independent-raw.md`，**正文未修改**（仅把审查员按工作区生成的本机绝对路径 Markdown 链接改为仓库相对链接）。关键结论：**Verdict Approve；3 条 Low（L-A 并发 CLI 版本检查乱序写、L-B 启动 autostart 自愈旧快照、L-C 设置/自启持久化失败无声）；并确认了 Rust 侧若干关键测试盲区与已排除项**。主审复核了这三条 Low 的源码路径，均成立；主审另发现 M1、M2、M3、L4，原因见正文。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
