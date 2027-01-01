# Quota Tray 2027-01-01 全量独立审查报告

> 归档说明：独立只读审查员 `full-reviewer`（provider `dsh-opencode-go`，model `deepseek-v4.1-flash-fast`，reasoning effort `max`，加载 `code-review` skill）在 `main` HEAD `f01887d` + 未提交的 issue #84 修复工作树（15 个修改文件，+972 / −73）上给出的完整报告原文。文末按归档约定追加 dsh badge；正文其余文字未改。

# Full-Repo Review Report — `main` f01887d + uncommitted issue #84 fix (15 files)

## 结论（Verdict）：**Approve**（不阻断；1 个 Low 行为缺陷 + 2 个文档 Nit，建议顺手修）

The #84 fix is substantively correct: it resolves all four findings in the issue (independent local/network publication, non-queueing single-flight gates, last-good retention, 60 s + Job Object probe, 30 s passive throttle, row-local `Checking…`). I confirmed one real defect in the new `checking` state machine (narrow race, Low), plus two documentation drifts. No Critical/High/Medium found. I did not re-report accepted items (2026-12-19 L1–L4, 2026-12-20 4 Lows, 4 cargo-audit advisories). Working tree unchanged: 15 modified files, +972/−73, no untracked files; temp probe removed.

---

## Findings

### FR-01 — Low — `checking` 可能永久卡在 `true`：`begin_checking` 在拿 gate 之前写状态，清标志却只在持 gate 的 lane 里做

- **File:line**: `src-tauri/src/update.rs:315-340`（announce `316-324` → `try_lock` `328-330` → `apply_local`+`emit` `333-339`，guard 在 emit 之后才随 async block 结束释放）；`src-tauri/src/state.rs:179-182`（注释假设「in-flight probe publishes and clears checking itself」）；`src-tauri/src/lib.rs:767-787`（调度入口）。
- **Why wrong**: `check_with` 的 local lane 先 `begin_checking`（写 `checking=true` 并 emit），之后才 `local_gate.try_lock()`；失败即 `return`，**不会**清 `checking`。设计依赖「持 gate 的 in-flight lane 会清标志」，但持 gate 的 lane 在 `apply_local` 写完 `checking=false`（释放 `status` 锁）之后、释放 `local_gate` 之前还要执行 `emit(&snapshot)`（生产环境即 `AppHandle::emit`）。若第二个 Startup/Manual 调用恰好在这个窗口执行 `begin_checking` 并 `try_lock` 失败，它的 `checking=true` 就是最后写入者，没人再清。由此 `AppState.update.checking` 停在 `true`：此时面板若因 WebView2 恢复而重新加载、`get_state` 返回 `checking=true`，CLI 行会一直显示 `Checking…`（徽标被 `cliBadgeVisible` 隐藏），直到下一次 30 s 节流被动重查/手动 Refresh 产生新事件。违反 SPEC §17.3「`checking` 只表示启动/手动宣布的本地探测在途」。
- **Reproduction（已确认，隔离探针）**：在 `%TEMP%\qt-probe` 的 crate 副本里新增测试 `review_probe_checking_is_left_stuck`，直接调用真实 `check_with`/`begin_checking`/`apply_local`：在第一个 lane 的 local snapshot `emit` 回调里断言 `local_gate.try_lock().is_err()`（证明此时 gate 仍被持有），写入 `begin_checking(&status)` 模拟第二个 Manual 调用者的第一步，再次断言其 `try_lock` 失败；`check_with` 返回后断言 `snapshot.checking == true`。结果：
  `emits=2 final.checking=true final.local=Some("2.9.0")` → `test update::tests::review_probe_checking_is_left_stuck ... ok`。
  探针目录已删除；仓库文件未改（`git status` 与初始 15 项一致）。
- **Impact**: 低概率竞态（窗口是 `apply_local` 释放 status 锁到 emit 结束之间的微秒级区间；第二个调用者必须是 Startup/Manual，因为 Passive 不 announce）。后果是状态/UI 不一致，且需下一次事件自愈；不丢数据、不影响网络 lane。
- **Suggested fix**（任一即可）：
  1. 把 `begin_checking` 移到 `try_lock` **成功之后**（拿不到 gate 就不 announce、不写 `checking`）；或
  2. `try_lock` 失败且 trigger 宣布了 checking 时，只 emit 当前快照/或不写状态；更简单的是在 `check_with` 末尾若 `try_lock` 失败且 `trigger.announces_checking()`，重新读状态确认是否仍为「无 probe 在途」再清；或
  3. 把状态写入与 emit 放进同一把 `update` 写锁内（见 FR-02），并记录「当前持有的 gate 属于哪个 check token」，避免别人清/写错。
  加一个单测覆盖「gate busy + Manual announce」的终态 `checking == false`。

### FR-02 — Low — 事件在释放 `update` 写锁之后才发送，跨任务的并发检查可以乱序投递旧快照

- **File:line**: `src-tauri/src/update.rs:316-323`（begin snapshot → 解锁 → emit）、`333-339`（apply_local → 解锁 → emit）、`347-353`（apply_latest → 解锁 → emit）。
- **Why wrong**: 状态合并是原子的，但「算快照」和「发事件」不在同一临界区。不同 task 的 lane 可以交错：A（持 gate）算好 `checking=false` 快照并解锁 → B（Manual）写 `checking=true` 并解锁 → A emit(false) → B 的 emit(true) 在 A 之后到达 → 前端最后渲染的是 `Checking…`，而状态已是 `false`，且 B 的 `try_lock` 失败不再发事件。反过来也可能让旧版本/旧徽标快照最后到达。`main.ts:858-861` 的 `renderVersion(e.payload)` 无条件采用最后到达的事件，所以 UI 会停在旧值直到下一事件。它与 FR-01 同根因（发布不持锁、announce 先于 gate），是同一缺陷的可见 UI 变体。
- **Verification**: 代码路径确认（解锁与 emit 之间无 await，但跨 task 可被抢占；探针已证 `emit` 执行时 gate 仍被持有，说明该窗口内并发调用者能进入 `begin_checking`）。未做 UI 端到端复现（需桌面 + 真实时序），按「代码路径确认、未动态复现」对待。
- **Impact**: 低（自愈于下一事件：网络 lane 完成、下一次被动重查或手动 Refresh）；只影响显示一致性。
- **Suggested fix**: 在持有 `status.write()` 期间完成 `guard = next` 与 `emit(&next)`（`emit` 只需序列化并投递，不阻塞等网络）；或给 `UpdateStatus` 加单调 `seq`，前端丢弃 `seq` 更小的事件。若采用持锁 emit，同时自然消掉 FR-01 的窗口。

### FR-03 — Nit — `HANDOFF.md:26` 仍写「前端 41」，实际 42，与本文件 `:9`/`:10` 的「前端 42」及本地 `npm run test:frontend` 结果不一致

- **File:line**: `HANDOFF.md:26`（对比 `HANDOFF.md:9`、`:10`；`tests/frontend/view.test.ts:37-58` 新增 1 条 → 42）。
- **Why wrong**: 同一文件对测试数量的记录互相矛盾，属于本次修复顺手更新该行时遗留的旧数字。
- **Suggested fix**: `前端 41` → `前端 42`。

### FR-04 — Nit — `docs/SPEC.md` §17.2 与代码漂移（既有，非本次引入；该节是 #84 修改过的 §17 一部分）

- **File:line**: `docs/SPEC.md:551-552` 写 `User-Agent: KimiPlanbarTray`，实际 `src-tauri/src/update.rs:553` 发送 `User-Agent: QuotaTray`；同节把 tag 解析描述为「正则提取 `\d+\.\d+\.\d+`」，实际 `update.rs:539-546` 的 `version_from_tag` 要求版本在 tag **末尾**并拒绝 `-rc`/四段式（测试 `github_tags_accept_bare_and_scoped_forms_but_not_pre_releases` 钉住）。changelog 标题同理（`update.rs:534-537` 的 `(?:\s|$)` 尾部）。
- **Why wrong**: PLAN.md 优先于 SPEC，但 SPEC 是上述行为的书面契约；本次改动已更新 §17.1/17.3/17.4，却留下 §17.2 与实现不一致，后续改解析器的人会被误导。
- **Suggested fix**: 顺手把 §17.2 的 User-Agent 改为 `QuotaTray`，并补一句 tag/changelog 必须精确匹配稳定三段版本（尾部锚定）的规则。

---

## 已核查但驳回 / 不计入 findings 的候选

1. **Job Object 在正常退出路径 `job.terminate()` 会杀掉 re-exec 的孙进程，导致拿不到版本** — 驳回。读取本机 Kimi 2.12.0 二进制（`~/.kimi-code/bin/kimi.exe` 及 `.bak`）内嵌 JS：`reexec()` 以 `stdio: "inherit"` 启动新 exe 并**等待其 exit** 后才退出（`child.once("exit", … exitImpl)`）；`smokeCheck()` 也 `await` 其子进程。所以 Rust 侧 `child.wait()` 解析时孙进程已退出，`job.terminate()` 只清理遗留者。另测 `kimi --version`（已是 2.12.0，无 staged）耗时 332 ms，60 s 预算充足。
2. **`AssignProcessToJobObject` 在 spawn 之后才调用（未 `CREATE_SUSPENDED`），窗口期内产生的孙进程逃出 job** — 理论上的 TOCTOU，窗口为 `CreateProcess` 返回到 `assign` 之间（微秒级，Kimi 175 MB 启动所需时间远大于此）；未复现，列为**未验证**（见下）。
3. **父进程本身在 Job 中导致 `AssignProcessToJobObject` 失败，探测恒为 `None`** — 未验证环境风险：Windows 8+ 支持 nested job，本机 `cargo test` 全部通过；GitHub `windows-latest` runner 是否 job-wrap 未实测。若失败，行为是「本地探测永远失败，last-good 保留/首次 `Not detected`」，不会遗留进程或 `.swap-` claim（代码按失败处理，符合 T44）。
4. **6 h 到期后网络失败会清掉 `latest_version` 与徽标** — 与旧 `check_cached_with` 行为一致（`get_or_fetch` 失败不返回 stale），T37/T44 只要求本地 last-good；非回归，不报。
5. **`--test-update` 仍是 `tokio::join!` 一次性检查** — SPEC §17.3 明确保留，非缺陷。
6. **设置窗 CLII 行不显示 `Checking…`、`CredentialStatus` 不带 `checking`** — SPEC §17.4 明确「设置窗保持 last-known，经 `update-status` 在本地探测结束后刷新」，与实现一致。
7. **Manual 调用在 gate busy 时仍 announce `Checking…`** — 代码注释明确设计意图（在途探测会结束），本身不报；只有它清不掉的问题记为 FR-01。
8. **前端启动窗口 `get_state` 快照 vs `update-status` 监听器的经典竞态** — 沿用既有 `updateLive` 保护；`listen` 先于 `get_state` 发起，未发现新问题。
9. **L1（CLI 版本结果乱序覆盖）** — 已被本次双 gate 设计解决（旧 probe 之间不会并发）；不重复计入；FR-01/02 是新 `checking` 状态自身的窄竞态，不是 L1 回归。

## 未验证（不计入 findings）

- Job assign-under-parent-job / CI runner 嵌套 Job 行为（上面第 2、3 条）；需在 `windows-latest` 真实 runner 或 job-wrapped shell 中跑新测试才能确认。
- HANDOFF 声称的「隔离 Kimi 副本 7 s 慢 staged 2.13.0 → 15.37 s 返回 local=2.13.0、无 `.swap-` 残留」未由我复跑（需改用户 Kimi 安装/造 staging，超出只读范围）；我仅静态核对了二进制内 swap/reexec 逻辑与 warm 探测耗时。
- FR-02 的 UI 端到端表现未动态复现（需桌面 WebView2 + 精确时序）；状态层窗口已由探针间接证明。

## 覆盖范围（Reviewed / Ran）

**Ran**（只读，除 `%TEMP%` 探针）:
- `cargo test --manifest-path src-tauri/Cargo.toml --lib --locked` → **164 passed**（含新增 9 个 update 测试；探针在副本中另跑 1 条通过）
- `TZ=Asia/Shanghai npm run test:frontend` → **42 passed**
- `npx tsc --noEmit`、`npx tsc -p tsconfig.test.json` → clean
- `python scripts/check_docs.py` → `OK: docs are consistent`
- 隔离探针（`%TEMP%\qt-probe`，用真实 `check_with`/`begin_checking`）→ 见 FR-01；已删除
- 静态提取 Kimi 2.12.0 `maybeRelaunchWithStagedNativeUpdate` / `reexec` / `smokeCheck` / `claimStagedUpdate` 逻辑；`kimi --version` 计 332 ms
- 主审已跑的 `gates.sh`（fmt/clippy/build/smoke/ACL/contrast）我未重复

**Read**:
- 全部 15 个 dirty 文件的 diff：`update.rs`（整文件 1154 行）、`lib.rs`（check/emit、schedule、run、headless）、`state.rs`、`panel.rs`、`common.ts`、`view.ts`、`tests/frontend/view.test.ts`、`Cargo.toml`、`AGENTS.md`/`PLAN.md`/`SPEC.md`/`HANDOFF.md`/`CHANGELOG.md`/`docs/traps/*`
- 合同/历史：AGENTS traps T37/T38/T39/T40/T44、PLAN §5.1/§5.3/§5.4、SPEC §17、`docs/traps/updates.md`、SECURITY.md 相关条目、2026-12-19/12-20/12-27 review README（已接受项）
- 后端：`polling.rs`、`selfupdate.rs`、`tray.rs`、`settings.rs`、`credentials.rs`、`theme_watch.rs`、`skills.rs`、`login.rs`、`deepseek/{mod,client,credentials}.rs`、`deepseek/parse.rs`（核心 parse）、`quota.rs`（fetch/managed/legacy/wallet）、`kimi_usage.rs`、`recovery.rs`（gate_show/install/batch 前段）、`cleanup.rs`（路径安全/白名单/删除步骤）
- 前端：`main.ts`、`settings.ts`、`common.ts`、`view.ts`、`format.ts`、`index.html`、`settings.html`（相关行）
- 配置/CI：`tauri.conf.json`、capabilities、`permissions/app.toml`、`scripts/gates.sh`、`.github/workflows/ci.yml`
- 验证结论：Rust↔TS 的 `UpdateStatus.checking` 字段一致；`view.ts` 的 `Checking…`/徽标规则与 SPEC §17.4 一致；`--test-*` headless 路径不触发被动重查；`schedule_cli_recheck` 只在 panel show / settings show / tab 实际切换时触发且节流为同一 `last_update_probe`。

## 最终结论

**Approve.** Issue #84 的四点修复与文档同步总体到位，新增测试真实覆盖了双通道发布、last-good、单飞 gate、超时杀进程树与 30 s 节流。唯一行为缺陷是 FR-01（Low，窄窗口，自愈型状态/UI 不一致）；建议合并后或本次顺手按 FR-01 的任一方案修掉并补「gate busy + Manual announce」单测，同时修 FR-03/FR-04 两个文档 Nit。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
