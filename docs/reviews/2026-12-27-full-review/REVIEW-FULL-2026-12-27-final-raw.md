# Quota Tray 2026-12-27 最终确认报告（FV-01）

> 归档说明：独立只读审查员 `full-reviewer` 对 `3869ef4` 的最终确认原文（发现 FV-01）。仅把本机仓库绝对路径链接重写为仓库相对链接（`../../../…`），文末按归档约定追加 dsh badge；正文其余文字未改。FV-01 的修复与后续再次确认见 [README.md](README.md)。

## 确认结论

**Request Changes** — NF-01、NF-03、NF-04 已关闭，但 **NF-02 仍未关闭**：清扫的存活闭包写反了，真正存活的 helper 会被当成可清扫，反而已退出的 helper 永远不会被清扫；这是确定性逻辑错误，必须修正后才能确认。

## NF-01..NF-04 逐条状态

| ID | 状态 | 复核证据 |
|---|---|---|
| NF-01 | **Closed** | [cleanup.rs:960](../../../src-tauri/src/cleanup.rs#L960) `ready_file: Mutex<Option<PathBuf>>`；[cleanup.rs:1114-1126](../../../src-tauri/src/cleanup.rs#L1114-L1126) 首次 `cleanup_run` 用 `.take()` 取走 flag，重试不再写；[cleanup.rs:1303-1310](../../../src-tauri/src/cleanup.rs#L1303-L1310) 启动前 `remove_file` 的非 `NotFound` 错误直接返回失败；[cleanup.rs:1281](../../../src-tauri/src/cleanup.rs#L1281) 改用 `ready.is_file()`；[cleanup.rs:1373-1381](../../../src-tauri/src/cleanup.rs#L1373-L1381) 解析 ready flag PID，[cleanup.rs:1457-1458](../../../src-tauri/src/cleanup.rs#L1457-L1458) 增加文件清扫分支（实际清扫受 FV-01 影响）；`stale_ready_flags_are_cleared_only_for_dead_owners` 与目录占位用例均通过。一次性 flag 本身无竞态（`running.swap(true)` 先于 `.take()`，仅一个调用能进入）。 |
| NF-02 | **Open** | 三态 `process_is_gone` 本身实现正确（[cleanup.rs:901-933](../../../src-tauri/src/cleanup.rs#L901-L933)：`WAIT_OBJECT_0→Some(true)`、`WAIT_TIMEOUT→Some(false)`、其他→`None`、OpenProcess 仅低 16 位 87→`Some(true)`），但清扫调用处 [cleanup.rs:1452](../../../src-tauri/src/cleanup.rs#L1452) 的闭包极性写反，见新发现 FV-01。 |
| NF-03 | **Closed** | 内存调用 `demo/build_ui_demo.py::build()` 与仓库 `demo/ui-demo.html` 比较：`ui_demo_sync=True`，两者均 106134 字符且 SHA-256 相等；`diff b898136..3869ef4` 中 demo 仅删除旧 `.local-bad` 并更新 `local-data-error` 的 class。截图文件本次未改动（只读约束下未重跑会覆盖 PNG 的脚本）。 |
| NF-04 | **Closed** | [docs/reviews/2026-12-27-full-review/README.md:10](README.md#L10) 已写复审 Approve / NF 处置；同目录已有 `REVIEW-FULL-2026-12-27-fixes-raw.md`（14703 bytes，末尾有 dsh badge）并列入文件表；[docs/reviews/README.md:11](../../../docs/reviews/README.md#L11) 与 [HANDOFF.md:24](../../../HANDOFF.md#L24) 已同步，无遗留待填占位符；`check_docs.py` 通过。 |

## 新发现

### FV-01 — Medium：NF-02 清扫存活闭包极性写反，活跃 helper 被当作可清扫、已退出者永不清理

**位置**：[src-tauri/src/cleanup.rs:1452](../../../src-tauri/src/cleanup.rs#L1452)（对照 [cleanup.rs:901-933](../../../src-tauri/src/cleanup.rs#L901-L933)、[cleanup.rs:1385-1397](../../../src-tauri/src/cleanup.rs#L1385-L1397)），契约 [docs/traps/runtime-storage.md:49](../../../docs/traps/runtime-storage.md#L49)

**证据**

```rust
// cleanup.rs:1450-1455
// A live or unprovable owner counts as alive (NF-02); ...
let alive = |pid: u32| process_is_gone(pid) != Some(false);
if kind.is_dir() {
    if helper_dir_is_stale(&name, modified, now, alive) {
        let _ = fs::remove_dir_all(entry.path());
```

```rust
// process_is_gone: Some(true) = 已退出, Some(false) = 仍存活, None = 未知
// owned_temp_is_stale: if alive(pid) { return false; }  // 只有 alive==false 才允许清扫
```

按当前表达式得到的真值表（已逐项核算）：

| `process_is_gone(pid)` | 语义 | `alive` 闭包结果 | 实际是否允许清扫（age > 10 分钟时） |
|---|---|---|---|
| `Some(true)` | 已退出 | `true != Some(false)` → **true** | **否（永远跳过）** |
| `Some(false)` | 仍存活 | `false` 语义的 `Some(false) != Some(false)` → **false** | **是（删除活跃 helper）** |
| `None` | 无法判断/拒绝访问 | `None != Some(false)` → **true** | 否（未知=存活，符合意图） |

**为何错**：闭包变量名与注释都是“alive（存活或未知为 true）”，但表达式 `process_is_gone(pid) != Some(false)` 把所有非“明确存活”的状态都映射为 true，把**明确退出**的 `Some(true)` 也当作“活着”；同时把明确存活的 `Some(false)` 映射为 false。正确写法应为 `!= Some(true)`（`Some(false)` 或 `None` 时为 true），即 `alive = !matches!(process_is_gone(pid), Some(true))`。现有测试没有发现该错误：`the_sweep_skips_live_helpers_and_foreign_names` 与 `stale_ready_flags_are_cleared_only_for_dead_owners` 都手工传入语义正确的 fake `alive` 闭包，`process_is_gone(std::process::id()) == Some(false)` 也只测了单函数，未测试清扫实际闭包组合。

**影响**：

1. **复现原始 IR-04 的活跃 profile 删除**：任意活跃 helper 的结果窗保留超过 10 分钟，再启动另一个 helper（例如手动运行 `--cleanup-helper`），其 `quota-tray-cleanup-<live-pid>` 目录会被 `remove_dir_all` 清扫（被锁文件可能保留，未锁文件会被删除），可能破坏仍存活 helper 的 WebView2 页面/缓存。
2. **准备清扫的遗留永不回收**：已退出 helper 的目录和已退出 main 的遗留 ready flag 满足 `Some(true)`，反而永远跳过，违背 T43/PLAN §5.5 “仅删除 owner 已退出的遗留”的目标。
3. 该行为与本次同步更新的 T43 文案（“owner provably exited / live helper's profile is never swept”）直接相反；触发面仍窄（需第二个 helper），但属于新提交引入的确定性反向逻辑，定 **Medium**。

**建议修复**：把闭包改为 `let alive = |pid: u32| process_is_gone(pid) != Some(true);`（或将 `owned_temp_is_stale` 参数改为 `gone: bool`，由调用方直接传 `process_is_gone(pid) == Some(true)`，避免双重否定）；抽取一个纯函数/真值表测试覆盖 `Some(true) / Some(false) / None` 三种输入并断言 sweep 允许性；最好再增加对实际 `sweep_stale_helper_dirs` 闭包的测试或集成测试，而不是仅用手工闭包测试 helper。

**验证状态**：已由源码表达式与真值表证明（确定性）；未启动真实桌面多 helper 进程复现。

## 本轮实跑检查

| 命令 | 结果 |
|---|---|
| `git status --porcelain`（开始、结束） | 两次均为空 |
| `git diff --stat b898136..HEAD` | 10 files changed, 354 insertions(+), 43 deletions(-)，HEAD `3869ef4` |
| `cargo test --locked --lib --offline`（`src-tauri`） | **154 passed, 0 failed**（含新增 `stale_ready_flags_are_cleared_only_for_dead_owners`） |
| `TZ=Asia/Shanghai npm run test:frontend` | **41 passed**，exit 0 |
| `npx tsc --noEmit` | exit 0 |
| `python scripts/check_docs.py` | `OK: docs are consistent`，exit 0 |
| `python scripts/check_command_acl.py` | OK，exit 0 |
| `python demo/check_contrast.py` | 20/20 pairs pass，exit 0 |
| `cargo fmt --check`；`git diff --check` | exit 0 |
| 内存调用 `build_ui_demo.build()` 与 `demo/ui-demo.html` 比对 | `ui_demo_sync=True`（106134 == 106134，SHA-256 相等） |
| 对 `alive = process_is_gone(pid) != Some(false)` 做三态真值表演算 | `gone → sweep_allowed=False`；`live → sweep_allowed=True`；`unknown → sweep_allowed=False`（FV-01） |

未运行 `bash scripts/gates.sh`（Lead 已运行全绿；其中测试本来就无法发现 FV-01，因为测试使用 fake 闭包）；未重跑 runtime smoke、cargo build、截图生成或审计命令（本轮仅 cleanup.rs、docs、demo 有改动，且只读约束下未重写截图）。cargo test 仍全绿的事实本身也说明现有测试覆盖不到该组合。

## 覆盖边界

- 本轮未启动真实 GUI/multi-helper 进程，未构造真实“活跃 helper 超过 10 分钟 + 第二个 helper”场景；FV-01 是源码逻辑与真值表的确定性证明，不需要动态复现，但其实际破坏程度（哪些文件被锁、删除范围）未做桌面实验。
- `process_is_gone` 内部各 Win32 分支未在“不存在的 PID / 高权限存活 PID”上动态实测；本次通过逐行检查和已有 `process_is_gone(std::process::id()) == Some(false)` 测试确认类型与编译，FV-01 与这些分支的正确性无关，问题只在清扫调用点的闭包。
- NF-03 截图字节未变来自主审自测；本次只独立确认 demo HTML 与生成器内存重建一致，未重跑 `demo/make_readme_shots.py`（会覆盖受追踪 PNG，违反只读约束）。
- 未修改、新建或删除任何仓库内文件；结束时 `git status --porcelain` 为**空**。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
