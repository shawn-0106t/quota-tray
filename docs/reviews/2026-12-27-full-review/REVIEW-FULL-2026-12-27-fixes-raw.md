# Quota Tray 2026-12-27 全量 review 修复复审报告

> 归档说明：独立只读审查员 `full-reviewer` 对修复提交 `b898136`（`b9d0565..b898136`）的复审原文。仅把本机仓库绝对路径链接重写为仓库相对链接（`../../../…`），文末按归档约定追加 dsh badge；正文其余文字未改。复审时为“待补记”的归档占位符与 4 个新 Low 的处置见 [README.md](README.md)。

## 复审结论

**Approve** — IR-01..IR-08 已全部关闭，未发现新的 Critical/High/Medium；有 4 个新 Low（ready flag 重试残留、清扫 liveness 的权限边界、生成的 demo 未更新、归档占位符与索引不一致），均不阻断合并，建议顺手处理。

## IR-01..IR-08 逐条状态

| ID | 状态 | 主审复核证据（本次实际读到/运行到） |
| --- | --- | --- |
| IR-01 | **Closed** | [lib.rs:634-667](../../../src-tauri/src/lib.rs#L634-L667) 已将 `clear_local_data` 改为 `async`，通过 `spawn_blocking` 调用 `spawn_helper` 并只接受 `Ok(Ok(()))`；失败时复位 `cleanup_started` 并返回 `helper-start-failed`，不会 hide/exit。[cleanup.rs:1061-1086](../../../src-tauri/src/cleanup.rs#L1061-L1086) 在首次 `cleanup_run` 写 ready flag；[cleanup.rs:1225-1300](../../../src-tauri/src/cleanup.rs#L1225-L1300) 有 8 s 超时、`try_wait` 提前退出检测、超时/提前退出时 `kill()+wait()`、成功后清理 flag。`helper_readiness_wait_is_bounded_and_detects_both_outcomes` 通过；`settings.ts` 兜底改为 12 s。原静默退出路径已关闭（新残留见 NF-01）。 |
| IR-02 | **Closed** | [make_review_pack.py:26-152](../../../scripts/make_review_pack.py#L26-L152) 已加入 cleanup.*、`capabilities/cleanup.json`、managed fixture、前端测试、脚本、tsconfig 等；`uncovered_tracked_files()` 已接入 `main()`。实跑生成 1288 KB / 27436 行，`cleanup.rs`、`cleanup.ts`、`cleanup-view.ts`、`cleanup.html`、`cleanup.css`、`capabilities/cleanup.json`、`runtime_smoke.py`、`check_docs.py`、`format.ts`、`view.ts`、前端 cleanup 测试、`docs/traps/runtime-storage.md` 的 `###` 内容节均为 `True`；`uncovered=[]`。 |
| IR-03 | **Closed** | [credentials.rs:77-125](../../../src-tauri/src/deepseek/credentials.rs#L77-L125) 新增 `env_credentials`/`resolve_with`；两半 env 齐全时在 `migrate_with_lock` 与任何 `read_raw_at`/`file_holds_values` 之前直接返回 `Source::Env` 和 `private_copy=false`；`load()` 与 `status()` 共用该路径。半 env 仍迁移/读取。`complete_env_skips_files_and_migration` 通过（153 项输出中确认）。 |
| IR-04 | **Closed** | [cleanup.rs:1306-1368](../../../src-tauri/src/cleanup.rs#L1306-L1368) 新增 `helper_dir_pid`（仅 `quota-tray-cleanup-<digits>`）、`helper_dir_is_stale`（pid 存活则跳过 + mtime > 10 分钟），sweep 仅处理 `file_type().is_dir()`；`the_sweep_skips_live_helpers_and_foreign_names` 通过。原“同权限存活 helper 被 sweep”的缺陷已关闭；跨权限边界见 NF-02。 |
| IR-05 | **Closed** | [settings.html:155](../../../settings.html#L155) 已改为 `class="note"`；`src/settings.css` 删除 `.local-data .local-bad` 死样式；无其他 `bad` 注入路径。 |
| IR-06 | **Closed** | [PLAN.md:143](../../../PLAN.md#L143)、[PLAN.md:151](../../../PLAN.md#L151) 与 [docs/traps/window-ui.md:18](../../../docs/traps/window-ui.md#L18) 已改为 2026-12-27 实测 card 863 / window 919，展开态不再写死旧 921。注：`demo/heights.py` 的演示页默认保持 `<details>` 收起，不能直接量展开态；PLAN 表格中“展开后以 demo/heights.py 实测为准”的措辞仍略不精确，但原过期数字问题已关闭。 |
| IR-07 | **Closed** | [CONTRIBUTING.md:56-57](../../../CONTRIBUTING.md#L56-L57) 与中文第 192 行已将 `--test-cleanup` 列为离线；[README.md:169](../../../README.md#L169) 与 [AGENTS.md:142](../../../AGENTS.md#L142) 已改为 the four app windows / four app windows。 |
| IR-08 | **Closed** | [runtime_smoke.py:251-284](../../../scripts/runtime_smoke.py#L251-L284) 新增 4b：`QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向存在但无关的目录，断言 exit≠0、`ok:false`、`error:"isolation-required"`、受害文件与无关目录 `keep.txt` 均保留。实跑 smoke **8 项全 PASS**，包含该新用例。 |

## 新发现

### NF-01 — Low：retry 会重新创建已删除的 ready flag，遗留 `%TEMP%` 文件；flag 检查也不是严格一次性

**位置**：[src-tauri/src/cleanup.rs:1078-1083](../../../src-tauri/src/cleanup.rs#L1078-L1083)、[src-tauri/src/cleanup.rs:1255](../../../src-tauri/src/cleanup.rs#L1255)、[src-tauri/src/cleanup.rs:1287-1288](../../../src-tauri/src/cleanup.rs#L1287-L1288)、[src-tauri/src/cleanup.rs:1349-1355](../../../src-tauri/src/cleanup.rs#L1349-L1355)

**证据**

```rust
// cleanup_run：每次调用都写 ready flag
if let Some(path) = &runtime.ready_file {
    let _ = fs::write(path, b"ready");
}
```
```rust
// spawn_helper：看到 ready 后删除 flag
if ready {
    let _ = fs::remove_file(ready_file);
    return Ok(());
}
```

**为何错**：`CleanupRuntime.ready_file` 在 helper 整个生命周期保留；用户在失败结果页点击 `Try again` 会再次调用 `cleanup_run`，在 main 已退出后重新创建 `%TEMP%\quota-tray-cleanup-ready-<旧 main pid>.flag`，之后无人删除。新的 sweep 只处理目录（[cleanup.rs:1350](../../../src-tauri/src/cleanup.rs#L1350) `kind.is_dir()`），也不会清掉这个文件。另：`spawn_helper` 忽略启动前 `remove_file` 的结果，而 `wait_for_helper_ready` 只检查 `ready.exists()`；若同名残留是目录/只读等不可删对象，会被误判为已就绪（新 handshake 在此异常前置状态下仍可能提前退出）。

**影响**：常规重试后 `%TEMP%` 永久残留小 flag 文件；极端同名不可删对象下可绕过就绪等待，重新暴露主进程提前退出的窗口。属于新握手实现的残留问题，Low。

**建议修复**：将 ready flag 设计为一次性信号（`CleanupRuntime` 内用 `AtomicBool` 或 `Mutex<Option<PathBuf>>::take()`，只在首次运行写一次）；`spawn_helper` 对 `remove_file` 的非 `NotFound` 错误直接失败返回 `helper-start-failed`，`wait_for_helper_ready` 至少要求 `is_file()`；清扫改为同时处理/删除本前缀的遗留 flag 文件。

**验证状态**：代码路径证明；未做真实 GUI 重试动态复现。

---

### NF-02 — Low：IR-04 的清扫存活判定把 `OpenProcess` 失败一律当作已退出，跨完整性级别仍可能误删活跃 profile

**位置**：[src-tauri/src/cleanup.rs:878-891](../../../src-tauri/src/cleanup.rs#L878-L891)、[src-tauri/src/cleanup.rs:1362](../../../src-tauri/src/cleanup.rs#L1362)

**证据**

```rust
fn process_exited(pid: u32) -> bool {
    unsafe {
        match OpenProcess(PROCESS_SYNCHRONIZE, false, pid) {
            Ok(handle) => { ... }
            Err(_) => true,
        }
    }
}
// sweep_stale_helper_dirs:
if helper_dir_is_stale(&name, modified, now, |pid| !process_exited(pid)) { ... }
```

**为何错**：`process_exited` 对 `OpenProcess` 的任何错误都返回 `true`（已退出）。这对“等待主进程退出”是安全的（继续等互斥锁），但作为清扫的存活谓词时，若旧 helper 以更高权限运行（例如管理员启动/测试构建），普通权限的新 helper 打开其 PID 会得到 `ERROR_ACCESS_DENIED`，于是把仍存活的高权限 helper 判为已退出；目录 mtime 超过 10 分钟就会被 `remove_dir_all` 清扫。

**影响**：仅在混合完整性级别且旧 helper 结果窗打开超过 10 分钟时触发；活跃 WebView2 临时 profile 的未锁定文件可能被删除，破坏旧 helper 页面/缓存。原普通同权限场景已修复，这是漏掉的权限边界，Low。

**建议修复**：为 sweep 使用三态 liveness：`OpenProcess` 成功且 `WaitForSingleObject(..., 0)` 返回 `WAIT_OBJECT_0` 才算退出；`ERROR_ACCESS_DENIED` 等未知结果按“仍存活/不确定”跳过；只对明确 `ERROR_INVALID_PARAMETER`（或无该进程）判死。不要直接复用 `process_exited`。

**验证状态**：代码路径证明；未在混合权限真实进程上动态复现。

---

### NF-03 — Low：修改 `settings.html` / `settings.css` 后未重新生成 `demo/ui-demo.html`

**位置**：[demo/ui-demo.html:884](../../../demo/ui-demo.html#L884)、[demo/ui-demo.html:1861](../../../demo/ui-demo.html#L1861)；源文件 [settings.html:155](../../../settings.html#L155)、[src/settings.css](../../../src/settings.css)

**证据**：本次 `b9d0565..b898136` 改了 `settings.html` 与 `src/settings.css`，但未改 `demo/ui-demo.html`。在内存中调用 `demo/build_ui_demo.py::build()` 与仓库文件比较：

```text
ui_demo_sync= False built_len= 106134 actual_len= 106197
diff:
- .win-settings .local-data .local-bad { margin-top: 7px; }   // 源 CSS 已删，demo 仍保留
- <div class="note bad" id="local-data-error" ...>            // 源 HTML 已改为 class="note"
+ <div class="note" id="local-data-error" ...>
```

**为何错**：仓库契约要求 `demo/ui-demo.html` 由 `demo/build_ui_demo.py` 从真实 HTML/CSS 生成、改 UI 后重跑，不能与源码脱节（AGENTS.md 的生成物约定与 PLAN 顶部）。当前 demo 仍内嵌旧 HTML/CSS。

**影响**：运行时不受影响（该元素 hidden、`local-bad` 本来就是死样式，截图视觉不变），但生成物不再可复现，后续重新生成会产生未提交 diff。Low。

**建议修复**：运行 `PYTHONUTF8=1 python demo/build_ui_demo.py` 并提交更新后的 `demo/ui-demo.html`；因像素预计不变，截图可按生成器检查决定是否重生。可考虑在门禁里做同样的内存比对，防止再次漂移。

**验证状态**：已验证（内存生成物比对，未写仓库文件）。

---

### NF-04 — Low：归档索引声称“已独立复审”，但归档 README 与 HANDOFF 仍是待填占位符

**位置**：[docs/reviews/README.md:11](../../../docs/reviews/README.md#L11)、[docs/reviews/2026-12-27-full-review/README.md:51](README.md#L51)、[HANDOFF.md:24](../../../HANDOFF.md#L24)（另见 [HANDOFF.md:3](../../../HANDOFF.md#L3)）

**证据**

- 索引第 11 行：“IR-01..IR-08 已全部修复并独立复审（结果见该目录 README）”。
- 归档 README 第 51 行：“**复审**：待独立审查员完成后补记（原文将存为本目录的 `REVIEW-FULL-2026-12-27-fixes-raw.md`）”；本目录文件表也没有该 raw。
- HANDOFF 第 24 行：“修复提交待填（`fix: address the full-review findings`）… CI 与独立复审结果待填”，但实际提交 `b898136` 已存在。

**为何错**：状态文档之间自相矛盾，索引提前宣告复审完成，而作为唯一入口的归档 README 仍说 pending；`check_docs.py` 不检查这类占位符或复审状态。

**影响**：交接与审查档案的可信度/可追溯性下降，不影响运行时。预计在本次复审报告归档时一并回填，属 Low。

**建议修复**：归档本次复审原文、更新归档 README 的“修复与复审”及文件表、HANDOFF 填入提交哈希/CI 结果/复审结论，并将索引状态改为与实际结论一致。

**验证状态**：文档直接核对。

## 本轮实跑检查

| 命令 | 结果 |
| --- | --- |
| `git status --porcelain`（复审前） | 空 |
| `git diff --stat b9d0565..HEAD` | 23 files changed, 908 insertions(+), 73 deletions(-)；HEAD `b898136` |
| `cargo test --locked --lib --offline`（`src-tauri`） | **153 passed, 0 failed**（含新增 `complete_env_skips_files_and_migration`、`the_sweep_skips_live_helpers_and_foreign_names`、`helper_readiness_wait_is_bounded_and_detects_both_outcomes`） |
| `cargo build --locked --offline` | 成功（debug exe 无需重链，mtime 仍为 19:32:50，晚于最新源码 19:32:18） |
| `TZ=Asia/Shanghai npm run test:frontend` | **41 passed**，exit 0 |
| `npx tsc --noEmit`；`npx tsc -p tsconfig.test.json` | exit 0 |
| `cargo fmt --check`；`git diff --check` | exit 0 |
| `python scripts/check_docs.py` | `OK: docs are consistent`，exit 0 |
| `python scripts/check_command_acl.py` | OK，无未授权/多余 grant，exit 0 |
| `python demo/check_contrast.py` | **20/20 pairs pass**，exit 0 |
| `python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe` | **8 项 PASS**：原 7 项 + 新增 `PASS --test-cleanup: refused an existing non-covering fixture root, deleted nothing` |
| `python scripts/make_review_pack.py --out <TEMP>` | exit 0；1288 KB / 27436 行；12 个抽查新文件内容节均存在；`uncovered_tracked_files()` 返回 `[]`；临时输出已删除 |
| 内存调用 `build_ui_demo.build()` 与 `demo/ui-demo.html` 比对（未写文件） | **不一致**：built 106134 字符 vs actual 106197；9 行 unified diff（NF-03） |

未重复运行 `bash scripts/gates.sh`、clippy、release 构建、`cargo audit`、`npm audit`（本轮无依赖变更，Lead 已跑门禁）；`cargo test` 已独立确认 153 项。

## 覆盖边界

- 本轮未启动真实 GUI/helper 进程，未执行真实 `Clear local data`，未写/删真实 HKCU、`%APPDATA%`、`%LOCALAPPDATA%` 或 WebView2 profile；IR-01 的完整主进程→helper 握手、超时杀进程、`cleanup_started` 复位、retry 流程只做代码路径证明与既有单测，未做桌面故障注入动态复现。
- NF-01 的 retry 遗留 flag、NF-02 的跨权限 OpenProcess 拒绝均为源码路径证明，未动态复现。
- runtime smoke 使用工作区既有 debug exe（重新执行 `cargo build` 成功且源码已是最新）；其覆盖的是 `--test-*` 无窗口路径，不覆盖真实 helper 窗口握手。
- IR-06 的 863 / 919 来自已有 HANDOFF/实施记录的实测，本轮未重跑浏览器高度测量；已确认 `demo/heights.py` 只量可见的收起态，不自动打开 `<details>` 量展开态（仅记录为文档措辞精度，不另立 finding）。
- IR-02 的 `uncovered_tracked_files()` 只覆盖脚本声明的评审根目录（源码、测试、脚本、配置、traps、workflows），不覆盖 docs/reviews 历史归档、设计 demo、图标等非代码生成物；当前返回空列表，符合其“源码/测试/脚本/配置”范围。
- 未读取任何真实凭据目录；所有临时产物均在 `%TEMP%` 并且已删除。
- 结束时 `git status --porcelain`：**空**；未修改、创建或删除任何仓库内文件。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
