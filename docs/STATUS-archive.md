# STATUS archive — Quota Tray

> 已归档的进度快照：v1.0.x 的发版、审查与调参记录。**只作历史，不是现状**——
> 现状在 `STATUS.md`，契约在 `PLAN.md`。之所以搬走：快照越积越厚，11 月 15 日的
> 调参会被当成今天的规则来读。

## 2026-11-29 v1.0.5：两轮审查、设置窗 App 分区与固定底栏（已发布）

> 这一节是发版前（17:35）的交接快照原文，发版完成后归档；用户可见条目见 `CHANGELOG.md` 的 `[1.0.5]`。

- **发版链路**：`main` `842aeb0` → `b55da5d`（tag `v1.0.5`，2026-11-29 发布为 Latest）。工作分支 `fix/six-domain-review`（`b35cddd`，比 main 多 1 个提交：六域审查的全部修复 + 两个安全项 + 文档精简，46 文件 / +1646 −1153）squash 为 `7c370e1`；`b55da5d` 是发版提交；`7a5b3a3` 只改 release notes 的双语换行。版本载体在发版时从 1.0.4 升到 1.0.5。
- **第一轮（六域审查，`b35cddd`）**：

| 域 | 内容 |
|---|---|
| 自更新 | 未检查态不再渲染 `Up to date.`（载荷加 `checked`）；**失败**的检查清时间戳；`force` 加 30 s 地板 |
| DeepSeek 数据 | usage 缺 `data.biz_data` 信封判 `parse-error`；两条 base 走查改成「任何失败都继续」，transient 优先于 refusal |
| DeepSeek 凭证 | 迁移与 Clear 互斥且拒绝写回空文件；`seal` 不再降级明文；undecryptable 改逐字段；金额越界按缺失；`verifying` 先取 pending 再放锁；endpoints/models 缓存改 temp+rename |
| recovery | `dead` 只在 `reload()` 成功后清，失败即升级重建；不可读 kind 归类为渲染失败；轮次中到达的 show 请求不再被吞 |
| 运行时 | 间隔归一到 1/5/10/30（读+写）；`work_area_phys` 失败回退整屏；托盘菜单按光标所在显示器夹取；`--test-login` 用一次性单线程 runtime |
| Kimi 数据 | 会话日志「增长式重写」用续读点指纹识别（索引 `v→3`）；10 位时间戳按秒；CLI 版本检查加 6 h 缓存；5 小时卡按 `window` 描述符选；缓存块显示扫描时间；`Bucket` 统一 camelCase |
| 前端 | CLI 行改真 `<button>`；`Not configured` 改中性；Check 按钮只在点击检查期间禁用且旧回答不覆盖新回答；settings 两个 `listen` 并行；skills 失败清空列表且防并发 |
| 安全 | 捕获通道：发送函数自校验 origin + per-window nonce（页面伪造不出）；命令按窗口拆（`quit_app` 只有面板能调），新增 `scripts/check_command_acl.py` 并在 CI 里跑 |
| 发布链路 | notes 门禁要求章节有实体条目且 `[Unreleased]` 为空；打包先全部 `.part`，exe→zip→sums 顺序落位 |
| 文档 | STATUS 历史搬进 `docs/STATUS-archive.md`（250→58 行）；删 `docs/SPEC_EN.md`（保留中文原版 `docs/SPEC.md`）；门禁清单收敛到 `scripts/gates.sh`；README 目录表指向 AGENTS；`demo/ui-demo.html` 支持 `?focus=<id>` |

- **第二轮（审这批修复本身）**：5 个分区独立复审，1 Critical / 4 High / 7 Medium / 24 Low，修掉 1C + 4H + 7M + 16 条机械性 Low；随后 5 分区复审又报 3 High / 8 Medium / 15 Low，**3 个 High 全部是本轮修法自身引入的**（recovery 的 `show_healed` 没消费 `pending_show`、CLI tag 正则误杀 `@scope/name@x.y.z`、last-good 回填让「未配置 / token 过期」文案不可达），同轮修掉；只剩 login 的 `pending`/`verifying` 微时序 1 条 Low。

| 级别 | 内容 |
|---|---|
| Critical | `kimi_usage` 索引读写版本不一致（写 `v:3`、读 `v:1`）→ 每两分钟全量重扫、另一分钟报全零；改成共用 `INDEX_V` + round-trip 测试 |
| High | recovery `Class::Missing` 先复查存活（不再重建刚被 reload 救活的窗）；自更新 force 语义（地板只约束后台、force 等闸门、`app-update-status` 事件、前端世代号）；`release.yml` 补 contrast/ACL；半个 env 的 `source`/`env` 修正 |
| Medium | usage base 先验形状再记；`/models` 回到每进程一次；钱包 snake_case fail-closed；设置窗 `allSettled`；用量金额跟随 `currency`；托盘创建失败重试；ACL 脚本补 login/remote/别名三项 |
| Low（已修） | Theme 归一化、`parse_semver` 四段拒绝、CLI 预发布 tag、skills 失败不缓存空表、快照不覆盖新事件、扫描中 Refresh 补跑、空输入中性、最后一行 10px、CSP connect-src、日志清洗、zip 顺序文档、`gates.sh --locked` |

- **验证**：`bash scripts/gates.sh` 全绿（两轮修复后重跑）：71 tests、`clippy -D warnings`、`tsc --noEmit`、`npm run build`、contrast 20/20、command-ACL、版本载体一致。运行时自检（debug exe，17:49-17:50）：`--test-usage` scan1/scan2 均为 `2834/1634`（C1 的实证，scan2 约 40ms）；`--test-app-update` = `current=1.0.4 latest=1.0.4`；`--test-deepseek` = balance + usage 正常；`--test-login` = 四窗 + `LoginWindow OK` + `capture channel OK` + `fetch capture OK`；`--test-ui` 四窗 OK。视觉产物（`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png`）已重生成。
- **明确不修**：recovery generation 先 bump 后 destroy（前提未证实）、协调器 panic（release profile 是 `panic = "abort"`，guard 不执行）。其余遗留清单随快照转入当时的 STATUS，由 2026-12-03 的快照继续跟踪。

## 2026-11-29 设置窗新增 App 分区（自更新检查，只查不换）

- 用户问「能否加 tauri updater」。查证：官方 `tauri-plugin-updater` 在 Windows 上只执行 MSI / NSIS 安装包（`install_inner`：NSIS 跑 `/S /UPDATE`、MSI 走 msiexec，然后 `exit(0)`），而本仓库 `bundle.targets = []`、PLAN §8 P5 已决定不出安装包；把裸 exe 交给它只会从临时目录再起一个未更新的实例。看完「便携自更新」（下载 → 校验 → 改名替换 → 重启）的机制后，用户决定：**只做检查 + 打开 Release 页面**，替换由用户自己下载覆盖。
- 落地：`src-tauri/src/selfupdate.rs`（端点、纯函数判定、`parse_tag` 只认裸 `vX.Y.Z`）、命令 `check_app_update` / `open_latest_release`、`--test-app-update`、`tests/fixtures/gh-release.json` 的 3 个解析/判定测试、设置窗第四个分区（`App`：版本行 + Check / Open release page + note）。`update.rs` 只把 `http_client` / `parse_semver` 提为 `pub(crate)`，语义未变。
- 语义要点：6 h 缓存**只给成功**盖时间戳（离线启动不会把 `Check failed` 钉一整天）；单飞；检查失败用次级墨色不用红（PLAN §3.5 已补一句区分「抓取失败」与「检查失败」）；`open_latest_release` 不收前端传的 URL。
- 契约与文档：PLAN §2 / §3.5 / §5.4（新）/ §8；AGENTS.md 五条 trap + 自检清单；SECURITY.md 那句「no auto-update check of its own」已改写；CHANGELOG `[Unreleased]`、README 双语。
- **设置窗保存按钮改结构（用户选 C）**：`App` 分区把抽屉推到 756 px，本机 752 px 工作区下窗口上限 677、卡片被夹到 621，`Save settings` 落到折叠线以下约 125 px；收起态只剩约 19 px 余量，压缩救不回来。四个版式（A 现状 / B 吸底 / C 固定底栏 / D 即时生效）画在 `demo/settings-save-demo.html`（404×677 真实窗口，pane 实测 client 573 / scroll 696，确实在滚），用户选 C：按钮移出 `.pane` 进 `.footer`，`reportHeight()` 加上 `footer.offsetHeight`。该 demo 已冻结为决策记录（生成器删掉，和 `panel-demo-a/b/c` 同类）。
- **recovery #3 修复 + #2 重新定性（2026-11-29）**：`ProcessFailedKind()` 读失败经 `KIND_UNREADABLE` 归类为「先重载、重复再重建」；同时修掉真正的白屏路径——`dead` 原来在**安排**重载时就清掉（不是重载成功时），且 `reload()` 的 `Err` 被丢弃，WebView2 又不会重报一次失败的重载，于是那个壳到会话结束都能被 show。现在只有重载成功才清 `dead`，失败（或窗口已不在）立即升级为重建。
  六域全量审查（同日）判定原「#2 · 重建批次期间 ProcessFailed 被丢」是**误诊**：`rebuild()` 只被唯一的协调器任务调用，而它 `await` 整轮，所以那个单飞闸门不可能被第二个调用撞上；并发的 `ProcessFailed` 本来就排在那条 mpsc 通道里、下一批合并处理。我先按原描述加的 `rebuild_queue`/`next_round` 是死代码，已整体回退（连同那条断言死代码的测试）。真正会丢的是**轮次进行中到达的 show 请求**（`pending_show` 在 do_rebuild 快照之后插入、又被 Ok 分支按 `labels` 清掉），已记为已知未修第 2 条，待单独决定。
- **全局 tauri CLI 卸掉**：PATH 上原来有个 `@tauri-apps/cli@2.12.1`（仓库用 2.12.6），`tauri build` 与 `npx tauri build` 会走不同版本；现在只剩 `npx tauri`（解析到本地 2.12.6）。
- 版本载体未动（仍 1.0.4），随下一次发版一起出；`main` 是 PR-only，改动走 PR。
- **同日清空远端 PR**：Dependabot #24（tauri 2.12.6→2.12.7，squash `9c850a0`）与 #23（@tauri-apps/cli 2.12.5→2.12.6，squash `db6b2dc`）都是 `mergeStateStatus=CLEAN`、所需检查（gitleaks + Build & test）全绿，已 squash 合并并 `git pull --ff-only`（只动两个 lock 文件）。拉取后按仓库规矩重跑门禁：`cargo fmt --check` / `clippy -D warnings` / `cargo test`（61 passed）/ `tsc --noEmit` / `vite build` / `check_versions.py` 六项全绿。

## 2026-11-21 PR #11（已合并）：usage 错误信封 + 数据层加固

- PR [#11](https://github.com/shawn-0106t/quota-tray/pull/11) squash 为 `183a686`（base `940e789`）。这是 Slint 分支全量审查里 **`main` 也有** 的那部分：usage 抓取的每个 2xx 先过 `token_accepted`（死 token 的 `200 + {"code":40003}` 不再变成全零月份、覆盖 last-good、记住坏 base）；`get_i64` 接受浮点/十进制字符串；`used:null` 回退到 `limit - remaining`；聚合计数器饱和；`settings.json` 临时文件 + rename；Clear 先 bump `new_session`/`note_clear` 再清文件；`credentials::save` 返回 bool，登录窗显示 `verified, not saved`、手工粘贴报 `save-failed`；新增 2 个测试（null used、numeric fallback）。
- CI：`Build & test (windows-latest)` 2m4s、gitleaks 10s、CodeQL rust 9m0s，全 pass；合并前 `mergeStateStatus=CLEAN`。
- Slint 线（`spike/slint-demo`，worktree `../quota-tray-slint`）：P5 完成；`PARITY.md` 66 行矩阵无 ❌；全量审查 1 Critical / 9 Major / 若干 Minor 全部修复（`7040338` + `d18137d`）；`ci-slint.yml` 首跑因 pinned toolchain 缺 `rustfmt` 失败，补 `components: rustfmt, clippy` 后 **5m10s 全绿**（run `44897311480`）；分支在 `32f4157` 并已推送。审查明细见 `spike/p5/REPORT.md` §9。
- **下一步（本段写于 PR #11 合并时，状态已由 2026-11-21 的发版段取代）**：① 拍板 Slint 与 Tauri 的发布线（`spike/HANDOFF.md` §9）；② 决定 `[Unreleased]` 是否打 `v1.0.3`；③ 真机缺口（100/150/200% DPI、多屏、登录成功 exit 0、网络失败文案）。①② 已于 2026-11-21 结案：v1.0.3 定版并合入，Slint 走测试版通道。

## 2026-11-21 v1.0.3：两个 Dependabot PR、发版、发版前审查

- **远端 PR 清空**：Dependabot [#9](https://github.com/shawn-0106t/quota-tray/pull/9)（`@tauri-apps/api` 2.12.4→2.12.5）与 [#10](https://github.com/shawn-0106t/quota-tray/pull/10)（`tauri` 2.12.5→2.12.6、`regex`、`tauri-build`）squash 为 `9a35c21` / `35d7112`；发版分支 rebase 到新 `main` 后用 `npm ci` + 全量 gates 重验。
- **发版 PR [#13](https://github.com/shawn-0106t/quota-tray/pull/13)**：五载体 1.0.3、`[Unreleased]` 定版为 `## [1.0.3] — 2026-11-21`，squash 为 `4150e19`；`main` 的 CI 2m 内 success；release exe 7,204,864 B、`FileVersion=1.0.3`、`--test-ui` 四窗 OK、`--test-deepseek` 打到真实余额。
- **发版前 delta 审查**（v1.0.2..main 只有 ~165/60 行、10 个文件；两个只读 `explore` + code-review skill）抓到 4 条真问题并已修（PR `fix/v1.0.3-review`）：usage 抓取在第一个「200 + 错误信封」的 base 上直接 return，被记住的失效端点会把自己钉死（现在按校验路径走完候选，只有没有任何 base 接受才报 `token-expired`）；`credentials::save` 在 shared 写失败、私有回退成功时仍报成功，而 `read_raw` 优先读 shared，等于「verified, saved」是假的（现在只有读路径真能看到才算成功）；`parse`/`kimi_usage` 各有两处求和没饱和；`amountLeft: 1e300` 经 `as i64` 饱和成 `i64::MAX`，钱包会显示 ¥922 亿（现在越界按缺失处理）。新增 2 个测试，且**都验证过「去掉修复就变红」**。
- **CHANGELOG 缺口**：PR #8（2026-11-20）的三条用户可见修复从来没进过 CHANGELOG——`--ink-3` 对比度、毫秒 `expires_at`、`limits[0]`（最后这条其实 v1.0.2 就是 `first()`，只是补了测试，所以不算用户可见）。前两条已补进 1.0.3，否则 Release notes 会漏报。
- **已知残余（不修，记录在案）**：Clear 与捕获之间有一个很窄的窗口——`submit_token` 在捕获时读 epoch，Clear bump 之后、`login::close` 再次 bump 之前落地的候选会采用新 epoch 并通过校验。实际要靠网络往返快过窗口销毁才可能命中，且 CloseRequested 的 `new_session()` 是第二道闸；Slint 壳用「kill + wait 再清」从根上避免。改状态机风险高于收益，留到两壳收敛时统一。

## 2026-11-21 全量审查（六域）

用户要求「保证质量，对 tauri 做一次全量 review」。做法：按域派六个只读 `explore`（加载 code-review skill）——Kimi 数据层、DeepSeek 数据层、运行时/命令、recovery+登录窗、前端、发布链路与文档契约——每条结论我自己回代码复核后才动手。

**已修（13 条，全部在 1.0.3 里）**：余额响应的形状校验（Critical：错误信封会被解析成 ¥0.00 并覆盖缓存，还让被拒的 API key 通过「验证后保存」）、捕获钩子的 origin 门（Critical：任何文档的 Bearer 头都会被送去 DeepSeek 校验）、非 JSON 的 2xx 不被记成 usage 端点、Kimi 空报文不再算成功、`used_ratio` 溢出、`/models` 的「每进程一次」守卫、未配置 ≠ 失败（托盘文案 + 30 秒重试）、Alt+F4 关设置窗的收起判定、`panel_hiding` 锁死、表头在 pane 之前翻、持久化 tab 的测量顺序、主题快照覆盖事件、skills 滚动条对比度。细节见 `CHANGELOG.md` 的 `[1.0.3]`。新增 4 个测试，其中 3 个验证过「去掉修复就变红」（53 tests）。

**两条判为不改**：① skills 窗关闭不跑收起判定——PLAN §7 要的就是「关 skills 后焦点回面板、面板保持可见且前台」，设置窗才需要补判定；② `fmtTokens` 在 999950–999999 会打印 `1000K`——只影响 50 个取值，仓库没有 JS 测试框架，改动收益低于回归风险。

**第二轮（审上面这批修复本身）**：又派了两个只读审查（Rust / 前端+CI），抓到 4 条真问题并已修——① 看门狗没有代次，`hide #1` 的看门狗会误清 `hide #2` 的闩，导致第二次 hide 的 `finish_hide` 变成过期回调、窗口不消失（现在 `panel_hide_gen` 对代，且超时直接**完成**这次 hide 而不是只清标志）；② Kimi CLI token **过期**被并进「未配置」，托盘会把旧百分比长期显示且不再 30 秒重试（现在 `describe().expired` → `token-expired`，真机 `--test-fetch` 已从 `no-token` 变成 `token-expired`）；③ 「未配置」被画成红字，违反「红只表示失败」（现在中性色，`PLAN.md` §5.2/§5.3 同步为实际规则）；④ 校验路径仍会把非 JSON 的 2xx 记成 usage base（现在跳过该 base）。另外 `/models` 的尝试改成原子领取（并发的两次 fetch 不会各发一次请求），并补了 pin 住 wire 错误码的测试（**55 tests**）。复审还指出 `no-user-token` 的表头行为与 PLAN 不符——按仓库规矩**改 PLAN**（新规则更诚实：余额仍是实时的，就写 `Updated`），不是把行为改回去。

**已知未修（按风险排序，需要单独决定）**：下面每条都标了归属——这些是**对 Tauri 构建做全量审查**时发现的（`【仅 Tauri】`），`【两壳】` 表示 Slint 壳通过同一份 `quota-core` 代码共享同一个缺口。

1. 【仅 Tauri】**两个 fetch 没有 single-flight**（**已于 v1.0.4 修复**：单飞 + 跳过不排队）：悬停预取与手动 Refresh 可并发，后到的旧样本会覆盖新的，且失败可能被成功样本吞掉（`polling.rs`）。要修得加每个 provider 的互斥或队列。
2. 【仅 Tauri】**仍未修（原描述有误，见下）**：rebuild 批次期间到达的 `ProcessFailed` 原来被丢弃，SPEC 22.4 要求排队合并（`recovery.rs:664`）。只有当两个窗口在同一秒内崩才触发。
3. 【仅 Tauri】**已于 2026-11-29 修复**：`ProcessFailedKind()` 读失败 → `LogOnly` 且不标 dead：真崩会被当成已知良性项，白屏窗口照常 show。
4. 【仅 Tauri】**`verifying` 有一条 µs 级保持 true 的路径**（`login.rs` 的 pending 分支在 epoch 检查之后又置 true）；命中后本次会话的候选只进队列不校验。
5. 【两壳】**`kimi_usage` 的增量索引只认「文件变小」**：被重写成**更大**的同一路径会从旧偏移续读并重复计数。
6. 【两壳】**`line.time` 没有量纲校验**：秒级时间戳会落进 1970 桶并被索引永久剪掉。
7. 【两壳】**`credentials.rs` 只有 1 个测试**：30 秒余量、TOML 正则、`describe()` 与 `resolve()` 的一致性全靠 `--test-fetch` 现场验证。
8. 【两壳】**`home_dir()?` 挡在 `KIMI_CODE_HOME` 之前**：服务/计划任务上下文里没有 `USERPROFILE` 时会误报未配置。
9. 【仅 Tauri】**`work_area_phys` 忽略 `SystemParametersInfoW` 的返回值**：失败时整个 `RECT` 为 0，窗口会算到屏幕外。
10. 【两壳】**自启只在 Settings 保存时对账**：settings 说开、注册表值丢了，只能靠用户再点一次 Save。
11. 【仅 Tauri】**capability 只覆盖 `core:default`**：应用自身命令不受 ACL 约束（四个本地窗口共享命令面），且 `core:default` 含 `tray:allow-remove-by-id` 等前端用不到的权限。已在 `SECURITY.md` 写清实际边界。
12. 【仓库】**打包脚本在两次 rename 之间被杀**会留下新 checksum 配旧 zip（`release.yml` 的 timeout 或 runner 取消）；`fmtTokens` 见上。

## v1.0.2 的四轮审查与处置（2026-11-15）

发版的是一条修复，但它被独立只读审查磨了四遍；每一轮都抓到真东西，记录在此以免重复劳动：

| 轮 | 范围 | 发现 | 处置 |
|---|---|---|---|
| 1 | P4 的登录链路（spike 线） | 1 Critical / 3 Major / 9 Minor（父进程存活检测、父进程侧 epoch 兜底会抹掉手工粘贴的凭证、`--test-signin` 会覆盖凭证文件……） | 全部处置，见 `spike/p4/REPORT.md` §4.3 |
| 2 | `5d95f1f` + `f92748f`（v1.0.2 定版） | 2 Major / 10 Minor（`Err` 从死代码变热路径却无重试；`AGENTS.md` 仍写「2xx 即通过」） | `c7f0594` + `96c8a3c` |
| 3 | `c7f0594` + `b016576` 的增量 | 1 Major / 6 Minor（拒绝优先级没覆盖所有出口；睡眠期间的新候选被吞；`reset()` 不 bump epoch） | `b016576` + `4ba92ee` |
| 4 | `4ba92ee` 的增量 | 2 Major / 7 Minor（拒绝优先级反过来吞掉了重试；`reset()` 把 bump 放到了「重新前置已有窗口」路径上） | `e6e30f7` |
| 5 | 整条验证路径通读（`a63b271` 之前的所有补丁） | 2 Major / 6 Minor（重试循环里 `set_title` 排在 epoch 闸门之前，被取代的 future 会写坏新窗口标题并偷走它的队列；`open()` 的前置分支 `reset()` 又破坏单飞） | `2d06418` |

第 3–5 轮抓的都是**上一轮修复自己引入的**问题（第 5 轮之前没人通读过拼起来的整条路径）。**已知缺口**（不打算在发版前修）：`verify_and_save` 的决策表没有测试，只测了 `transient()`——要钉住需要把决策抽成纯函数，那是一次结构改动，留给 P5；以及 `--test-login` 无法复现「验证在途时重新前置窗口」的时序，这条只能靠真人登录验一次。

## 一句话

**v1.0.2 已在 `https://github.com/shawn-0106t/quota-tray` 发布**（2026-11-19 16:07 UTC；当时标记 Latest，此后是 v1.0.3 / v1.0.4）：「验证后保存」读信封（1.0.1 对坏 token 照样通过）、设置窗标题固定、DeepSeek 凭证与网络缓存移入共享的 `%APPDATA%\QuotaTray\shared`、Kimi 报文解析修好（`booster_wallet` 与周窗口百分比）、Clear 在手工粘贴验证途中也留得住；另有一批审查 Minor 与发版门禁（`release.yml` 在构建前重跑 tsc/fmt/clippy/test）。上一版是 v1.0.1（2026-11-15）。

## 2026-11-15 tab 切换动效重做（按 Windows 原生 motion）

- **起因**：切 tab 时卡片顶边瞬移 73–215px（`demo/heights.py` 实测 Kimi 330 / DeepSeek 单模型 403 / 四模型 545），再叠 120ms linear 淡入、旧 pane 直接 `hidden`，读起来像闪一下。
- **做法**（契约见 `PLAN.md` §3.6，已重写）：窗口只在切换开始时**一次性**放大到两屏较高者（不可见——卡片在窗口内 bottom-anchored，多出来的空间在卡片上方且透明），`.panes` 的高度在 WebView 内按 WinUI 数值动：长高 200ms / 收缩 167ms、进场 `cubic-bezier(0,0,0,1)`；两个 pane 各 167ms 交叉淡入淡出（旧内容走退场曲线，盖到格子收完再消失——不用 WinUI 的 83ms，否则中段会露空白纸色）；结束时窗口缩回新高度、卡片不动。footer 与卡片底边一起钉住，移动的只有卡片顶边（header + tab 条）。
- **结构改动**：`index.html` 两个 pane 外包一层 `.panes`、`<body class="panel">`；`body.panel > #root` 改成窗口内 bottom-anchored；旧 pane 切换时提离文档流（`.pane-leaving`），所以测到的高度永远只由当前 tab 决定。`main.ts` 里的 `MOTION` 是唯一一处可调的时长/曲线，`prefers-reduced-motion` 走瞬时路径。
- **审查**（explore + code-review skill，只读）：1 Major / 6 Minor，全部处置——(1) `resetTabMotion()` 现在自增 `tabRun`，面板收起后停在 rAF 上的 coroutine 醒来只会看到过期世代号，不会再重放一次旧切换；(2) 动画起跑前重读实时高度，resize 期间的 poll tick 会触发一次 retarget，不再在收尾时「啪」一下补齐；(3) 底边锚定把裁切移到顶部，因此内容高于实时视口时给卡片加 `.clamped`（`max-height` + 内部滚动），避免工作区夹取时 header/tab 被裁掉；同时 `reportHeight()` 改报 `scrollHeight`（内容高）而不是被夹过的 `offsetHeight`；(4) 收缩改用退场曲线（原来两个方向都用进场曲线，首帧就走掉 45%）；(5) 「旧 pane 画在新 pane 之上」确认是刻意行为并写进契约；(6) demo 生成器显式剥掉 `body.panel > .root` 规则（demo 的 `<body>` 没有 `panel` 类，这些选择器本来就不命中，留着只是死规则）；(7) 三处文档与代码不一致的说法按实际行为改写。
- **二轮（delta）复查**：只审 7 处修复的 diff，又报 1 Major / 7 Minor，全部处置——**Major**：`.clamped` 在切换路径上完全没被维护，工作区夹取时整段长高动画会把 header + tab 顶出窗口上沿（修：`playTabSwitch` 起跑前按「实际视口 < 目标高度」再判一次）；**Minor**：`.clamped` 用 resize 前的视口判定，每次内容长高会闪一帧滚动条（修：挪到 resize 落地后的 rAF 里判）、460ms 救援定时器可能砍掉正在跑的动画（修：加 `tabStarted` 闸门，只救「动画没起来」的 coroutine）、滚动条 CSS 重复两遍、demo 剥规则的注释理由不成立且正则会跨注释匹配（修：`[^{}*/]*` + 改写理由）、AGENTS/CHANGELOG 的 "pre-sized ONCE" 与 retarget 矛盾、AGENTS 把设置窗的 `max(offsetHeight, scrollHeight)` 公式挂在面板上、STATUS 的验证指针指空。另确认 7 处修复中 `tabRun`、`cardHeight()` 算术、`scrollHeight + 2` 稳态等值、CSS 夹取几何、曲线/`fill: forwards` 清理都成立。
- **三轮（全量复核，逐条按前两轮对照）**：**0 Critical / 0 Major / 7 Minor**，结论「可以发 1.0.1」。已处置 7 条——表头时间戳比内容早 1–4 帧（`renderStamp()` 挪到 pane 翻转处，radio 仍即时反馈）、`switchTab` 的错误兜底缺世代号（`run` 提到调用方再比对）、`chrome` 与 `end` 量的是两个盒模型（`.panes > .pane { display: flow-root }`，今天零布局变化）、`reportHeight` 的 `.clamped` 判定拿旧 `natural`（rAF 里重测）、`package-lock.json` 仍写 1.0.0（已升）、收缩期空白带（`MOTION.fadeOut` 83 → 167，旧内容盖到格子收完）、CI 缺「载体版本一致」校验（新增 `scripts/release/check_versions.py`，CI 每次推送跑、release 带 `--tag` 跑）。
- **四轮（增量：`fadeOut` 167 + 版本门禁）**：2 Major / 8 Minor，全部处置——AGENTS 的发版步骤仍写「三处」而门禁要五处（改成五载体 + `npm install --package-lock-only`，第 4 步同步改口）、`Cargo.toml` 版本解析取「文件里第一个 `version =`」（改用 `tomllib` 读 `[package]`，`Cargo.lock` 也改成 tomllib 扫描，`version.workspace = true` 会如实报 missing）、`--tag ""` 被当成「不校验」（改成 `is not None` + `vX.Y.Z` 格式校验）、缺文件时抛 traceback（改成一行提示 + exit 1）、stdout 阻塞导致摘要印在表格之前（`flush=True`）、`fadeOut` 与格子时长之间的隐含不变量（`Math.min(fadeOut, 格子时长)` + 注释写明）、「v1.0.1 已发布且锁文件过期」措辞不实（1.0.1 其实未发）、AGENTS 仓库布局漏了新脚本、CHANGELOG 没提新门禁且 release 里门禁跑在 `npm ci` 之后（补 `### Added` / 中文「新增」，门禁提到 `npm ci` 之前）。
- **验证**：`npx tsc --noEmit` / `npm run build` / `cargo fmt --check` / `cargo test`（29 passed）/ `--test-ui`（四窗口 OK）全绿；用 CDP 逐帧采样真实打包产物：长高 200ms/进场曲线、收缩 167ms/退场曲线、内联固定值、结束时高度回调、连点打断后无残留，以及「resize 期间数据到达 → 窗口与终点一起 retarget」都对；README 截图重生成后与仓库**字节一致**（稳态几何未变）；真机 CU 截图 + 60fps 录屏：Kimi 1222 ↔ DeepSeek 585 切换后窗口高度精确等于卡片 + 56，录到的收缩过程逐帧无裁切（圆角与阴影完整）、footer 与底边不动。
- **发版（2026-11-15）**：提交 `311f076` push 后 CI 全绿（新门禁 `Version carriers agree` 作为第 3 步通过）；annotated tag `v1.0.1` push → `Release (draft)` 全绿（tag 门禁 → 构建 → 打包 → 取 CHANGELOG → 建草稿）；草稿三件资产 `QuotaTray.exe` 7,171,072 B、`QuotaTray-v1.0.1.zip` 3,981,792 B、`SHA256SUMS.txt` 167 B，下载后 `sha256sum -c` 两条 **OK**，**2026-11-15 07:30:32 UTC 已 publish 并标记 Latest**。

## 两次发版的记录（2026-11-14）

| 项 | v1.0.0 | v0.1.0 |
|---|---|---|
| tag | `v1.0.0`（annotated）→ `e984c61` | `v0.1.0`（annotated）→ `39f691d` |
| publish | 2026-11-14 13:02 UTC（Latest） | 2026-11-14 12:35 UTC |
| 资产 | `QuotaTray.exe` 7.17 MB、`QuotaTray-v1.0.0.zip` 3.97 MB（92 项 = 91 源文件 + 根目录 exe）、`SHA256SUMS.txt` | 同名同构，版本 0.1.0 |
| 资产校验 | 三件下载到本地 `sha256sum -c` → 两条 **OK** | 同 |
| 发布产物自检 | `--test-ui` 四个窗口 OK；`FileVersion` = 1.0.0；zip 内 `Cargo.toml` = 1.0.0 | `--test-ui` OK、`--test-fetch` `error: null` |
| notes | 取自 CHANGELOG 的 `## [1.0.0] — 2026-11-14` 段（英 + 中） | 取自 0.1.0 段 |
| 发版决策 | 依赖升级本身不单独发版（无用户可见变化），但用户要求以 1.0.0 声明稳定态，于是并入本次 | 首次发布 |

其余基础设施（两次发版共用）：仓库 public、`main` 受 `Build & test (windows-latest)` required check 保护且禁 force-push；secret scanning + push protection、CodeQL default setup（actions / python / js-ts / rust）、Dependabot + security updates、私密漏洞报告全部开启，且 PR 合并后自动删 head branch（`delete_branch_on_merge` 已开启，squash merge 后残留的 Dependabot 分支不再堆积）；社区文档八项齐、`community/profile` health = **100**。

| 事件 | 处置 |
|---|---|
| CodeQL `py/bad-tag-filter`（high，`demo/build_ui_demo.py`） | `aea5218` 加 `re.I`；第二轮换成尾标签 `[^>]*` 的写法（`4e123c2`），`<body>` 也加 `re.I`；`main` 扫描 0 结果，两条告警 **fixed**，生成物字节未变 |
| Dependabot 三个升级 | #1 vite 8.3.8、#2 tauri-plugin-opener 2.7.3、#3 base64 0.23.1（major）全部 squash 合并；合并后重跑 `tsc` / `vite build` / 29 tests（含 DPAPI 往返）全绿 |
| `glib` 依赖告警（GHSA-wrw7-89jp-8q8g） | Windows 目标下不进依赖图（`cargo tree -i glib --target x86_64-pc-windows-msvc` 无输出），当前 Tauri 线无 0.20 可解 → 按 `not_used` 关闭并附证据 |
| 本地验证的一个洞 | 合并后那次 `npm run build` 用的是 `node_modules` 里的旧 vite（lock 已更新但没重装）；已用 `npm ci` + 重建补齐，并跑真实路径验证 |

**没有待办的动作**：release 已发布、PR 已合并、告警已清。

## 发版前的三步（已完成，留档）

| 步 | 内容 | 结果 |
|---|---|---|
| 1 | 去掉 NSIS 安装包，只留便携 exe | `tauri.conf.json` 的 `bundle.targets = []`、`bundle.windows.nsis` 整块删除；`release.yml` 改 `--no-bundle`、资产列表三件、notes 与清单同步；`make_release_zip.py` 只认一个 exe；README / AGENTS / PLAN / CHANGELOG 一并改口 |
| 2 | 对整棵树做一次全量 code review | 只读 `explore` + `~/.agents/skills/code-review`，报 1 Major / 2 Minor / 8 处文档矛盾，**全部修掉**（明细见下节） |
| 3 | 全量测试 | 见「本轮验证结果」；含 CI 那条 `--no-bundle` 路径与便携模式实测 |

另新增 `docs/case-quota-tray-panel.md`：把现在这套 UI 写成 `rationalism-design` skill 的 case 草稿（窄面板高密度这一档，现有 8 个 case 都缺）。正文是英文、按现有 case 的骨架（When to Use / Colors / Type / Layout / Signature / Components / Anti-Examples / Why It Holds），末尾附「并入 skill 时还要做什么」。它是**草稿、不是产品文档**，用户会在新对话里并进 skill。

## 审查发现与处置

| 级 | 发现 | 处置 |
|---|---|---|
| Major | `demo/ui-demo.html` 的舞台 CSS 排在 `theme.css` 之前，被同特异性的 `html, body { background: transparent; overflow: hidden }` 覆盖：评审页不能滚动（半页窗口滚不到）、浅色底丢成纯白、`.win-skills .root { height: 464px }` 是死规则（同名规则被 scoped 注入版压掉），skills 卡被拉成视口高 | 舞台规则改为最后注入（`html, body` + `.win-skills .root`），重新生成 `demo/ui-demo.html` 与两张 README 截图：浅色底由纯白回到 `#e7e7e4`，与深色的 `#0f0f12` 成对；实测 skills 卡从视口高回到 **464px**、settings 606px |
| Minor（复验时补） | 舞台 30px 上内边距恢复后整页下移 60 设备像素，`make_readme_shots.py` 的固定裁切框因此切进第三张卡、顶部还留半行 demo 小标题；脚本只校验画布尺寸，静默通过 | 裁切框按 `getBoundingClientRect()` 实测重算为 `(30, 500, 2682, 1810)`，并加一条「裁切外圈必须是单一背景色」断言：以后布局再漂移会直接报错，不再悄悄切掉标题。新图 1200×593 |
| Minor | 评审页 skills 行写了 `skill-item`，产品是 `skill`（`src/skills.ts:36`），所以发丝线与 9px 内边距全丢 | 改类名并重新生成 |
| Minor | recovery 的 `ReloadThenRebuild` 首次失败只 `window.reload()`，之后不发 `panel-show`；而 `#root` 初始 `opacity: 0`，只有 `panel-show` 会加 `enter` → 面板可见时渲染进程崩一次，就留下一个能点、却什么都没有的窗口 | `main.ts` 在 bootstrap 末尾判断窗口是否已经可见，可见就先画首帧（`getCurrentWindow().isVisible()`，权限在 `core:default` 的 `window:default` 里）；启动时窗口隐藏，首帧淡入不受影响 |
| 文档 | `PLAN.md` 阴影行仍是 `0 12px 40px`（与同表 `--shadow` 行和 `theme.css` 相反）；`AGENTS.md` 写 settings 404x464（实际 404x360）；`docs/SPEC{,_EN}.md` 说 `--test-login` 未实现、发布线“待 P5 定义”；`demo/panel-demo-e.html` 与 `PLAN.md` / `AGENTS.md` 把 E 说成「冻结的 token 来源」（实际 `--shadow` 在 E 之后按实测收紧过）；`demo/make_icon.py` 页脚说托盘嵌 32px（代码是 48px）；`CHANGELOG.md` 写「one blue」（实际紫）与「404x347 today」；`README.md` 写「Nothing is logged」（实际写 `webview.log`，只是不含 token） | 全部按**已实现的 UI** 改掉，方向一律是「代码为准、反写文档」：产品 HTML/CSS/TS 一行没为了迁就 demo 或文档而改。E 的像素保持冻结，只在文件头注释里写明 `--shadow` 这一处刻意例外（PLAN §3.2 与 `theme.css` 为准，别照 E 复原）；`make_icon.py` 的页脚改动同时重新生成了 `demo/icon-demo.html`（三张图标本身字节未变） |

## 本轮验证结果

| 项 | 结果 |
|---|---|
| `cargo fmt --check` / `cargo clippy --all-targets --locked -- -D warnings` | 通过 |
| `cargo test --locked` | **29 passed** |
| `npx tsc --noEmit` / `npm run build` | 通过 |
| `npx tauri build`（本地路径） | exe 7.20 MB，`target/release/bundle/` **不再生成** |
| `npx tauri build --no-bundle`（CI 路径） | 同样只出 exe，无 bundle 目录 |
| `PYTHONUTF8=1 python scripts/release/make_release_zip.py` | `QuotaTray.exe` + `QuotaTray-v0.1.0.zip`（3.8 MB，82 个文件，根目录含便携 exe）+ `SHA256SUMS.txt` 三件 |
| `sha256sum -c SHA256SUMS.txt` | 两条全 OK；zip 内 `CHANGELOG.md` / `AGENTS.md` / `src/main.ts` / `demo/ui-demo.html` 与工作区逐字节一致 |
| `--test-fetch` | `error: null`（Kimi OAuth token 已恢复有效） |
| `--test-deepseek --verbose` | 余额与用量正常；`deepseek-flash` 官方名生效 |
| `--test-update` | `local=2.6.1 latest=2.6.2 updateAvailable=True` |
| `--test-usage` | 两遍扫描请求数一致（3815 / 1453）；`scan1` 218ms、`scan2` 72ms |
| `--test-ui` / `--test-login` | 四个窗口 OK；`verify=ok`、`LoginWindow capture channel OK`、`fetch capture OK` |
| 便携模式 | exe + 空 `portable.dat` 放临时目录跑 `--test-deepseek`，凭证 / 端点 / 模型缓存落在该目录，不写 `%APPDATA%` |
| 开机自启 | HKCU Run 下无 QuotaTray 值，与 `settings.json` 的 `AutoStart=false` 一致（只验了「关」这一侧） |
| 设计评审 | `build_ui_demo.py` / `make_readme_shots.py` / `make_icon.py` / `heights.py` / `check_contrast.py` 全部跑过；高度表未变，对比度 65/65 |
| 旧产物 | 仓库根的 `QuotaTray_0.1.0_x64-setup.exe` 已删除，不再属于任何一步 |

**没验到的**：recovery 的 reload 补救没有用真实的渲染进程崩溃跑过（强制崩溃要 DevTools 或注入故障）。已确认的是类型检查 / 构建通过、`allow-is-visible` 在 ACL 里、启动路径（窗口隐藏时 `isVisible()=false`）行为不变。

## 剩下（都不是发版动作）

1. **Kimi CLI 的 token 在 2026-11-14 20:50 过期了**（`expires_at` 正好落在那一刻），需要人在 CLI 里重新登录一次；在那之前面板的 Kimi 页显示 `Expired — sign in with the Kimi CLI`，`--test-fetch` 报 `no-token`。这是环境状态，不是缺陷。
2. 下次发版的流程：CHANGELOG 加 `## [Unreleased]` 段记录变更 → 定版写日期 → 打 `v<x.y.z>` tag → workflow 开草稿 → 核对资产与 `SHA256SUMS.txt` → publish。触发新版本的条件：用户可见的 bug 修复、安全修复、功能变更。
3. Dependabot 每周会开新 PR；合并走 required check，major 单独评估，合完本地按 `npm ci` + 重建的方式验一遍（别只看 `npm run build`）。

## 接手必须知道的

1. **工作区干净、已全部推送**：`main` = `39f691d`，tag `v0.1.0` 指向同一提交。`docs/case-quota-tray-panel.md`（设计 case 草稿，不是产品文档）也已入库。上一轮的三条交接（主线程建窗 / 窗口程序没有控制台 / Clear 的边界）仍然有效。
   **UI 的单一真源是产品本身**（`index.html` / `settings.html` / `skills.html` / `menu.html` + `src/*.css|ts` + Rust 行为）：`demo/ui-demo.html`、`demo/icon-demo.html`、`docs/screenshot-*.png` 都是从它生成的，文档是照着它反写的。冻结的 A–E 五版 demo 保留历史像素，其中 E 的 `--shadow` 仍写 40px —— 那是刻意例外，`PLAN.md` §3.2 / `src/theme.css` 才是准。
2. **同步命令跑在主线程**：任何 `#[tauri::command]` 里都**不要**直接 `WebviewWindowBuilder::build()`——它会跳主线程并等待，结果就是「窗口出现但一片空白、关不掉」。`open_login` / `close_login` 都已交给 `tauri::async_runtime::spawn`。
3. **reload 与 rebuild 是两条路**：`rebuild` 会等页面加载再调 `show_panel`（所以有 `panel-show`）；`reload` 不会，才需要在 `main.ts` 里按窗口可见性补首帧。以后再动是恢复逻辑，两条路都要想一遍。
4. **评审页的样式顺序是契约**：`demo/build_ui_demo.py` 把 `#root` 换成 `.root`（`body_of()` 去重复 id、`read().replace("#root", ".root")`），所以舞台覆盖必须写成 **`.win-skills .root`**，与 scoped 版同特异性、靠「排在最后」取胜；写成 `#root` 会一条也匹配不到（这个坑已经踩过一次）。产品 CSS 先注入、舞台规则最后注入，挪回前面评审页就又不能滚、浅色底又丢。
5. **设置窗高度是「上限 90% + pane 内滚动、标题固定」**：`#root` 是 flex 列（`max-height: calc(100vh - 56px)`），只有 `.pane` 滚动，滚动条 4px 内缩细线、从标题下方才开始；上报「标题栏 + `pane.scrollHeight` + 2px 边框 + 56 + 1」——报内容高，报被夹过的 `offsetHeight` 会让窗口跟着缩小，多出的 1px 是物理像素取整的余量（125% 下视口可能比内容短 0.4px）。
6. **阴影必须收在 28px 留白内**：`--shadow: 0 8px 18px`；更大的模糊会被窗口边缘裁成硬边。`PLAN.md` 里那张表已删掉旧的 40px 行。
7. **发版只发便携 exe**：`bundle.targets = []` + `--no-bundle`，资产三件；`make_release_zip.py` 的 `binaries()` 只有一个 exe。别再往回收安装包。
8. 原有几条仍然有效：图标是生成物、托盘嵌 48px、Kimi 数字是本机口径、扫描节奏、`ui-demo.html` 是生成物、登录窗没有 IPC 面。
9. **README 截图有护栏**：`make_readme_shots.py` 的 `CROP` 是按 DOM 实测的固定框，脚本会先断言「裁切外圈是单一背景色」再出图。改舞台 padding、改窗宽、改演示页排版后，它要么自己过、要么直接报错要求重测——不要手工裁图。
10. **两个应用共用账号、不共用记忆**（2026-11-19）：`shared_dir()` =
    `%APPDATA%\QuotaTray\shared` 放 DeepSeek 凭证、两个网络缓存（endpoints / models）与扫描索引，`config_dir()` 放
    `settings.json` / `webview.log` / `deepseek-cache.json`；spike 线
    （`../quota-tray-slint`）必须实现同一条绝对规则，并用自己的互斥名、自启值名和
    WebView2 数据目录。拆分前的 `config_dir()/deepseek-credentials.json` 在首次
    `load()` 时被原样复制到 shared 并保留；`Clear` 两处都写空。

## 环境现状（2026-11-20 00:10）

- **Kimi**：本机 CLI token 当前缺失/过期（2026-11-21 19:28 `--test-fetch` 报 `error: no-token`，面板显示 `Expired — sign in with the Kimi CLI`）；11-19 23:57 曾通过。这是环境状态，不是缺陷。
- **DeepSeek**：API key 与 usage token 都已配置（`--test-login` 报 `credentialSource=file`、`apiKeyConfigured=true`、`verify=ok`）；余额 ¥34.64。
- `%APPDATA%\QuotaTray`：credentials / endpoints / models / cache / kimi-usage / `settings.json`（`Theme=system`、`RefreshMinutes=5`、`AutoStart=false`、`ActiveTab=kimi`）/ `webview.log`。
- 仓库根留三件本地构建的产物（gitignored）：`QuotaTray.exe`（1.0.0）、`QuotaTray-v1.0.0.zip`、`SHA256SUMS.txt`；哈希与 Release 里 runner 构建的那份不同（正常，两台机器/两次构建）。
- 本机已无常驻托盘进程：为验证关掉了 `trae_projects\kimi\quota-tray.exe`（旧副本，会抢 `QuotaTray.SingleInstance`）。要用就双击 `src-tauri/target/release/quota-tray.exe`（1.0.3 本地构建）或下载 Release 里的 `QuotaTray.exe`；那个旧副本建议删掉，否则还会抢单实例。
- git：`main` 干净并与 `origin/main` 同步（1.0.4 的发布提交是 `5a51f09`，其后只有 docs 提交）；tag `v0.1.0` / `v1.0.0` / `v1.0.1` / `v1.0.2` / `v1.0.3` / `v1.0.4`；**v1.0.4 已发布并标记 Latest**（2026-11-21 15:19:10 UTC）。

## 新对话开场建议

> 接手 Quota Tray（`https://github.com/shawn-0106t/quota-tray`，本地目录同名仓库，工作区干净）。按顺序读 `STATUS.md` → `AGENTS.md` → `PLAN.md`；UI 看 `demo/ui-demo.html`（生成物，别手改），README 截图由 `demo/make_readme_shots.py` 生成。
>
> 状态：**v1.0.3 已定版并合进 `main`（`4150e19`），tag 未推**，所以 Latest 仍是 v1.0.2（2026-11-19 16:07 UTC）。远端 0 个 open PR；两个 Dependabot PR 已合。发版前对 `v1.0.2..main` 的 delta 做了独立只读审查，4 条真问题已修并补了「去掉修复就变红」的测试；CHANGELOG 漏报的两条用户可见修复（`--ink-3`、毫秒 `expires_at`）已补。Slint 线按用户决定走**测试版**通道，不接 v2.0.0 发布线（`spike/HANDOFF.md` §9.2）。`main` 现为 PR-only（管理员也不能直推）。
>
> 用户已拍板：只发便携 exe（无安装包）；托盘图标保持纯紫双条；设置窗维持「工作区 90% 上限 + 标题固定、只有 pane 内滚动」；`main` 只接受 PR；**Slint 只作为测试版**。
