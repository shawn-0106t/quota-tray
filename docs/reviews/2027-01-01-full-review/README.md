# 2027-01-01 全量 review — main + issue #84 修复工作树

本目录是这一轮全量 review 的唯一入口。审查轮只读，未改源码或 lockfile；归档文档由主审在审查结束后写入。4 条发现均**未修**，处置待用户决定。被审查的 #84 修复工作树与本归档已由 [PR #85](https://github.com/shawn-0106t/quota-tray/pull/85) squash 合入 `main`（`31da254`，2027-01-01），issue #84 已关闭；未发版。

## 一眼看状态

- **基线 / 审查对象**：`main` HEAD `f01887d` + 未提交的 issue #84 修复工作树（15 个修改文件，+972 / −73；除这 15 个文件外无其他 tracked 改动、无未跟踪文件）。
- **范围**：整个仓库（156 个 tracked 文件 + `src-tauri/` 源码），重点为 #84 的 `update.rs` 双通道状态机 / Job Object 探测及联动的 `lib.rs`、`state.rs`、`panel.rs`、`view.ts`、`main.ts`、`settings.ts`；同时覆盖 2026-12-27 全量 review（`b9d0565`）以来的 `5d5b9c2`（cleanup helper 合入）、`727aac8`（v1.0.12 发布）、`0090ba8`/`f01887d`（文档）与本轮 #84 修复。
- **方式**：主审先跑 `bash scripts/gates.sh`（全绿：版本载体、tsc ×3、Vite build、前端 42、对比度 20/20、ACL、fmt/clippy/build、Rust 164、check_docs、runtime smoke 8 项）；独立只读审查员 `full-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash-fast`，reasoning effort `max`，加载 `code-review` skill）独立审查全仓并复跑关键检查；主审逐条复算并补充验证（含假 `kimi.exe` 端到端探测）。
- **结论**：独立审查员 **Approve**——**0 Critical / 0 High / 0 Medium；2 Low（FR-01、FR-02，同一根因）+ 2 Nit（FR-03、FR-04）**。主审复核：FR-01、FR-02、FR-03 成立；FR-04 **部分成立**（解析规则漂移成立；User-Agent 一项不成立——`docs/SPEC.md` 顶部的父版命名对照已把 `KimiPlanbarTray` 映射为 `QuotaTray`）。4 条均**未修**。
- **Issue #84 对照**：issue 的四点（5 s 探测破坏 Kimi 原生换装、本地结果被网络 join 拖住、并发无保护且失败丢 last-good、刷新反馈与触发频率）均有对应实现与测试；本轮未发现回归。

## 发现与处置

| ID | 级别 | 问题 | 主审复核 | 状态 |
|---|---|---|---|---|
| FR-01 | Low | `checking` 可能永久卡在 `true`：`begin_checking` 先于 `try_lock` 写状态，清标志只在持 gate 的 lane 里做；持 gate 的 lane 在 `apply_local` 写 `checking=false` 后、释放 gate 前还要 `emit`，第二个 Startup/Manual 调用可在此窗口写回 `checking=true` 且 `try_lock` 失败后直接返回 | 确认。`update.rs:316-339` 的 announce 在 gate 之前、状态写锁在 emit 之前释放；审查员的隔离探针（真实 `check_with`/`begin_checking`）复现 `final.checking=true` | **未修**（待用户决定） |
| FR-02 | Low | 事件在释放 `update` 写锁之后才发送，跨任务可乱序投递旧快照（与 FR-01 同根因） | 确认。`update.rs:316-323` / `333-339` / `347-353` 均为「解锁 → emit」；`main.ts:858-861` 无条件采用最后到达的事件。UI 端到端未动态复现，按代码路径确认 | **未修**（待用户决定） |
| FR-03 | Nit | `HANDOFF.md:26` 仍写「前端 41」，实际/同文件 `:9`/`:10` 均为「前端 42」 | 确认。`tests/frontend/view.test.ts` 新增 1 条后总数为 42，`npm run test:frontend` 实测 42 passed；L48 的「前端 41」是 2026-12-27 历史记录，不算 | **未修**（待用户决定） |
| FR-04 | Nit | `docs/SPEC.md` §17.2 与代码漂移：写 tag 解析为「正则提取 `\d+\.\d+\.\d+`」，实际 `version_from_tag` 要求版本在 tag 末尾并拒绝 `-rc`/四段式；changelog 标题同理（尾部锚定） | **部分成立**：解析规则部分确认（`update.rs:534-546` 与 `docs/SPEC.md:557/561`）。User-Agent 部分**不成立**：SPEC 顶部说明已把父版 `KimiPlanbarTray` 映射为 `QuotaTray`。属既有漂移，非 #84 引入 | **未修**（待用户决定） |

### 主审复算要点

- **FR-01**：`check_with` 的 local lane 顺序是 announce（写 `checking=true`，释放锁，emit）→ `local_gate.try_lock()`（失败直接 `return`）→ 探测 → `apply_local`（写 `checking=false`，释放锁）→ `emit`，`_gate` 到 async block 结束才释放。若第二个 Startup/Manual 调用在「`apply_local` 释放 status 锁」与「持 gate 的 lane 释放 gate」之间执行 announce，它会成为 `checking=true` 的最后写入者，而它随后 `try_lock` 失败不再清标志；持 gate 的 lane 的 `emit` 携带的是旧快照。终态 `AppState.update.checking == true`，直到下一次事件（网络 lane 完成、下一次被动重查或手动 Refresh）才自愈。窗口为微秒级、触发者仅限 Startup/Manual，故定级 Low；不影响数据与网络 lane。
- **FR-02**：三条发布路径都是「持写锁算快照并写状态 → 解锁 → `emit`」。不同 task 的 lane 可交错，使旧快照的 `emit` 晚于新快照到达前端；`main.ts` 无条件 `renderVersion(e.payload)`，UI 停在旧值直到下一事件。与 FR-01 共享「发布不在临界区内」的根因；修复方向是在持有 `status.write()` 时完成合并与 emit（或给状态加单调 `seq` 让前端丢弃过期事件）。
- **FR-03**：`HANDOFF.md` L26 的「前端 41」是当前验证陈述，与 L9/L10 的 42 冲突；L48 的 41 属历史记录，保留正确。
- **FR-04**：`docs/SPEC.md` §17.2 的 tag/changelog 正则描述落后于实现（尾部锚定 + 拒绝预发布/四段式是既有测试钉住的行为）；User-Agent 一行被 SPEC 顶部命名对照覆盖，不作为漂移。

## 验证记录

- **主审 `bash scripts/gates.sh`（exit 0）**：五处版本载体一致（1.0.12）、Tauri JS/Rust 2.12 对齐；`tsc --noEmit` / `tsconfig.test.json` / `tsconfig.node.json`；Vite build；前端 **42 passed**；对比度 **20/20**；command ACL OK；`cargo fmt --check`；`cargo clippy --all-targets --locked -- -D warnings`；`cargo build --locked`；`cargo test --locked` **164 passed**；`check_docs.py` OK；runtime smoke **8 项 PASS**。
- **主审附加**：`git diff --check` 干净；`make_review_pack.py --out .shots/REVIEW-PACK-2027-01-01.md --diff-from b9d0565` 生成成功（1554 KB、30812 行，自检通过；生成物已删除、不归档）。
- **假 `kimi.exe` 端到端探测**（把伪造的 `kimi.exe` 放到 PATH 最前，运行 debug `quota-tray.exe --test-update`；不触碰真实 Kimi 安装）：
  - 延迟 700 ms 输出 `9.8.7` → `local=9.8.7`（1511 ms），stdout 捕获正常；
  - 异步 re-exec 形态（父进程立即退出、子进程约 1 s 后打印 `9.8.6`）→ `local=` 为空（1713 ms）：正常退出路径会立即 `TerminateJobObject`，异步延迟输出会被截断。真实 Kimi 2.12.0 的 `reexec()` 会等待子进程退出（审查员读二进制确认），故不属真实流程缺陷，记为设计边界；
  - 挂起 200 s 的假 kimi → `local=` 为空，耗时 **60072 ms**，60 s 预算成立；
  - 顺带确认：Rust `Command::new("kimi")` 只解析 `.exe`，PATH 前置的 `kimi.cmd` 不会被选中（与旧行为一致）；该次实际调用到本机 2.12.0 `kimi.exe`（无 staged 更新，返回 2.12.0，未触发换装）。
- **独立审查员复跑**：`cargo test --lib --locked` **164 passed**；`npm run test:frontend` **42 passed**；`tsc --noEmit`、`tsc -p tsconfig.test.json` clean；`check_docs.py` OK；`%TEMP%\qt-probe` 隔离探针（真实 `check_with`/`begin_checking`，复现 FR-01，已删除）；静态提取 Kimi 2.12.0 的 `maybeRelaunchWithStagedNativeUpdate`/`reexec`/`smokeCheck`/`claimStagedUpdate` 逻辑，`kimi --version` 实测 332 ms。审查前后 `git status` 一致（15 个修改文件、无未跟踪文件）。
- **未重做**：真实账号 UI/GUI 流程、真实 Kimi staged 换装（HANDOFF 记录的隔离副本 7 s 慢 staged → 15.37 s 返回 `local=2.13.0` 属上一轮验证，本轮未复跑）、真实 HKCU/用户数据/WebView2 profile。

## 与上轮的关系 / 既有未决项

- 2026-12-20 全量 review 的 IR-01..IR-04 与 2026-12-19 的 L1–L4 已接受为已知遗留，不重复报告；`cargo audit` 的 4 个 advisory 沿用已接受口径（本轮未重跑审计）。
- 2026-12-27 全量 review 的 IR-01..IR-08、NF-01..NF-04、FV-01 已修复并复审 **Approve**，随 PR #80 / v1.0.12 合入；本轮未重报，也未发现回归。
- FR-01/FR-02 是 #84 新增 `checking` 状态机自身的窄竞态，不是旧 L1（版本结果乱序覆盖）的回归。

## 残余风险与覆盖边界

- 假 kimi 的「异步 re-exec」实验确认了正常退出路径会立刻终止遗留子孙；真实 Kimi 2.12.0 的 re-exec 等待子进程，因此按真实流程判断为安全。若未来 Kimi 改为父先退、子后打印，探测会返回 `None`（保留 last-good），需要同步改探测逻辑。
- `AssignProcessToJobObject` 在 spawn 之后调用（未用 `CREATE_SUSPENDED`）存在理论 TOCTOU 窗口；未复现、未验证。
- 若 Quota Tray 自身运行在会阻止分配的 Job 中，`AssignProcessToJobObject` 可能失败，本地探测将恒为 `None`（保留 last-good / 首次 `Not detected`）；Windows 8+ 支持 nested job，本机与既有测试通过，CI runner 的 job-wrap 未实测。
- FR-02 的 UI 端到端表现未动态复现（仅代码路径 + 状态层探针）。
- 网络 6 h 缓存到期后一次失败会清掉 `latest_version` 与徽标：与旧行为一致，非本轮回归。
- 既有环境问题（`demo/heights.py` 的 Edge `--dump-dom` 返回空）不影响本轮。

## 本目录文件

| 文件 | 内容 | 是否原样 |
| --- | --- | --- |
| [README.md](README.md) | 本页：状态入口、主审复核、验证、残余与边界 | — |
| [REVIEW-FULL-2027-01-01-independent-raw.md](REVIEW-FULL-2027-01-01-independent-raw.md) | 独立审查员 `full-reviewer` 的完整报告原文（Approve + FR-01..FR-04 + 复核/验证） | 正文原样；文末按归档约定追加 dsh badge |

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
