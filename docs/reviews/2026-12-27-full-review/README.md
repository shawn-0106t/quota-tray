# 2026-12-27 全量 review — PR #80 分支（一键清理 helper 之后）

本目录是这一轮全量 review 的唯一入口。审查轮只读，未改源码或 lockfile；审查后按用户决定修复并复审（见“修复与复审”）。

## 一眼看状态

- **基线**：`main` `954cab1`（上一轮全量 review 基线；本轮 `main` 为 `f973676`）。**审查对象**：分支 `feat/clear-local-data` 的 HEAD `b9d0565`（未合并的 PR #80；工作树干净）。
- **范围**：整个仓库；重点 `954cab1..HEAD` 的 87 个文件、+10765/-836（Kimi 月额度迁移 #71、移除 legacy 凭证导入 #79、清理用户数据 helper #80、P4 文档拆分、依赖升级 #77/#78）。
- **方式**：主审先跑 `bash scripts/gates.sh`（全绿：前端 41、Rust 150、runtime smoke 7 项、对比度 20/20 等）；独立只读审查员 `full-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort `max`，加载 `code-review` skill）审查全仓并独立复跑门禁；主审逐条复算并补充验证。
- **结论**：独立审查员首轮 **Request Changes**——**1 Medium（IR-01）+ 7 Low（IR-02..IR-08）**，0 Critical / 0 High；主审复核后全部成立；修复后复审 **Approve**（IR-01..IR-08 全 Closed，新增 4 个不阻断的 Low 并已处理，见下）；最终确认（`a890454`）**Approve**（FV-01 Closed，未发现新缺陷）。
- **用户决定（2026-12-27）**：修复全部 8 条（直接改当前分支、提交到 PR #80）、归档本轮 review、删除根目录过期 `REVIEW-PACK.md`。

## 发现与处置

| ID | 级别 | 问题 | 主审复核 | 状态 |
|---|---|---|---|---|
| IR-01 | Medium | helper 就绪前主进程已退出；helper 构建/初始化失败或页面未加载时无回执、清理静默不执行 | 确认；另补「helper 窗口建成功但 `cleanup.html` 脚本没跑、隐藏窗口永远不 show、`cleanup_run` 未调用」同一根因 | **已修**（见下） |
| IR-02 | Low | `make_review_pack.py` 的 `SECTIONS` 漏掉 cleanup.*、cleanup capability、fixtures、前端测试、`runtime_smoke.py`、`check_docs.py`、`format.ts`/`view.ts`、新 docs 等 | 确认；主审用临时输出实证（66 个内容节均无这些文件）；是 `954cab1` 前已有的漂移，PR #80 让它影响更大 | **已修** |
| IR-03 | Low | `credentials::load()` 在 env 判断前迁移，违背 PLAN「命中即用，不读也不写文件」；`status()` 也读 private 副本 | 确认；`954cab1` 前已存在，非本轮回归，不在已接受清单 | **已修** |
| IR-04 | Low | 临时目录清扫只按 mtime > 10 分钟，会误删存活超 10 分钟的 helper 的 profile | 确认；清扫在取单实例锁之前，活跃 helper 的结果窗可长期打开 | **已修** |
| IR-05 | Low | `local_data_info` 失败提示固定 `note bad`（`--danger`），PLAN §5.5 要求中性提示 | 确认 | **已修** |
| IR-06 | Low | PLAN §4 / T11 仍写 settings 高度 756 / 921，本轮实测 863 / 919 | 确认 | **已修** |
| IR-07 | Low | CONTRIBUTING 离线清单漏 `--test-cleanup`；README/AGENTS 把 `--test-ui` 说成 every window（实际 4 个配置窗口） | 确认 | **已修** |
| IR-08 | Low | runtime smoke 只覆盖「没设夹具根」的拒绝，未端到端覆盖「根存在但不覆盖目标」 | 确认；审查员手工用无关根实测当前行为正确（`isolation-required`，零删除） | **已修** |

### 主审复算要点

- **IR-01**：`clear_local_data` 原只把 `spawn_helper` 的 CreateProcess 成功当启动成功；helper 的 `tauri::Builder::build` 失败只写 `%TEMP%/webview.log` 后 return，主进程仍隐藏窗口并在 120 ms 后 `app.exit(0)`。此外窗口虽建成功但页面未加载时，`cleanup_height`/`cleanup_run` 都不会被调用，helper 永久隐藏、清理不执行——同一根因。主审另核 `app.exit(0)` 产生 `ExitRequested { code: Some(0) }`，不会被主程序的 `prevent_exit`（仅拦 `code.is_none()`）挡住。
- **IR-02**：`SECTIONS` 只有旧文件；`cleanup.rs`（1939 行）、`cleanup.ts`、`cleanup-view.ts`、`capabilities/cleanup.json`、`runtime_smoke.py` 等均不在 pack 内容节。
- **IR-03**：`load()` 先 `migrate_to_shared()` 再读 env；`status()` 还无条件 `file_holds_values(&private_file())`。`954cab1` 的旧 `load()` 也是同样顺序。
- **IR-04**：`sweep_stale_helper_dirs` 仅按 mtime 判旧，且在 `run_helper` 一开始、取锁之前执行；注释里的「live helper 的 profile 不会超过 10 分钟」不成立。
- **IR-05**：`settings.html` 的 `#local-data-error` 固定 `class="note bad"`（`.note.bad { color: var(--danger); }`），PLAN §5.5 写「中性提示」。
- **IR-06**：`HANDOFF.md` 与实施记录实测 settings 863 / 919；PLAN L143/L151 与 T11 仍为 756 / 921。
- **IR-07**：`CONTRIBUTING.md` 中英文离线清单只列 `--test-usage` 与 `--test-ui`；README 英文 L169 与 AGENTS L142 的 `every window` 与 `--test-ui` 只建四个配置窗口的实现不符。
- **IR-08**：smoke 的拒绝用例只 `pop("QUOTA_TRAY_CLEANUP_TEST_ROOT")`；normal/portable 两个成功用例的根都覆盖全部目标。

## 修复与复审（2026-12-27，用户确认后）

- **修复提交**：`fix: address the full-review findings`（`git log --oneline -1`）；推送后 PR #80 更新。
- **改动**：
  - IR-01：`clear_local_data` 改 `async`，以 `--ready-file <主进程 pid 命名标记>` 启动 helper，最多等 8 s 等 helper 页面首次 `cleanup_run` 写标记；helper 提前退出/超时未写标记则杀掉并返回 `helper-start-failed`（应用保持运行、窗口不隐藏）；确认就绪后才隐藏窗口并在约 120 ms 后退出。设置窗兜底 4 s → 12 s。新增 `wait_for_helper_ready` 单测（flag/提前退出/超时）。
  - IR-02：`SECTIONS` 补齐 cleanup.rs / cleanup.html / cleanup.ts / cleanup.css / cleanup-view.ts / capabilities/cleanup.json / fixtures/kimi_usages_managed_mixed.json / tests/frontend/* / scripts/{runtime_smoke,check_docs,make_review_pack}.py / src/{format,view}.ts / docs/traps/* 等；新增 `uncovered_tracked_files()` 自检：受追踪评审面文件漏列即拒绝生成。临时输出验证通过。
  - IR-03：`credentials::load()`/`status()` 走 `resolve_with`；env 两半齐全时直接返回 `Source::Env`，不迁移、不读 private 副本；半 env 仍迁移并补全。新增 `complete_env_skips_files_and_migration` 单测。
  - IR-04：新增 `helper_dir_pid` / `helper_dir_is_stale`；清扫只处理合法 pid、pid 已退出且 mtime > 10 分钟的目录；`the_sweep_skips_live_helpers_and_foreign_names` 单测。
  - IR-05：`settings.html` 去掉 `bad` 类（改用中性 `note`），删死样式 `.local-data .local-bad`。
  - IR-06：PLAN §4 表格与正文、T11 改为 863 / 919 并以 `demo/heights.py` 为实测口径（展开态不再写死数字）。
  - IR-07：CONTRIBUTING 中英文离线清单加 `--test-cleanup`；README 英文与 AGENTS 的 `--test-ui` 改为四个应用窗口。
  - IR-08：`scripts/runtime_smoke.py` 增加「夹具根存在但为无关目录」的拒绝用例（退出 1、`isolation-required`、受害文件与无关目录都在）。
  - 契约/文档同步：PLAN §4/§5.5、T11/T31/T43、ADR 0001、实施记录、CHANGELOG `[Unreleased]`（Added/Changed/Fixed 与中文段）、HANDOFF。
- **复审**：独立审查员对 `b898136` 复审 → **Approve**：IR-01..IR-08 **全部 Closed**，未发现新的 Critical/High/Medium；提出 4 个不阻断的新 Low（NF-01..NF-04），已全部处理（见“复审新 Low 与处置”）。原文见 [REVIEW-FULL-2026-12-27-fixes-raw.md](REVIEW-FULL-2026-12-27-fixes-raw.md)。
- **验证（含复审后的 NF 修复与 FV-01）**：`cargo test --locked --lib` **155 passed**（首轮修复 +3；复审 NF-01 新增 1 条 ready-flag/三态 liveness 测试；FV-01 新增 1 条三态真值表测试）；`npm run test:frontend` **41 passed**；`bash scripts/gates.sh` **all gates passed**（版本载体、tsc ×3、Vite build、对比度 20/20、ACL、fmt/clippy/build/test 154、docs、runtime smoke 8 项含新增拒绝用例）；`make_review_pack.py --out <TEMP>` 通过（95 个内容节，cleanup 文件在内）；`demo/build_ui_demo.py` 重生后 `demo/ui-demo.html` 与源码同步（截图重算后字节未变）；`git diff --check` 干净；提交后工作树干净。
- **未合并、未发版**：PR #80 是否合并/发版由用户决定。

### 复审新 Low 与处置（NF-01..NF-04）

| ID | 级别 | 问题 | 处置 |
|---|---|---|---|
| NF-01 | Low | retry 会重新创建已删除的 ready flag 并在 `%TEMP%` 永久残留；flag 检查也用 `exists()`，同名的目录/不可删对象会被误判为就绪；清扫只处理目录 | **已修**：`CleanupRuntime.ready_file` 改为 `Mutex<Option<PathBuf>>`，首次 `cleanup_run` 用 `.take()` 只写一次（`Try again` 不重建）；`spawn_helper` 启动前删除 flag，非 `NotFound` 错误直接失败；`wait_for_helper_ready` 改用 `is_file()`；`helper_ready_flag_pid` / `helper_ready_flag_is_stale` 让清扫同时删除陈旧 flag（同样要求 pid 已退出 + mtime > 10 分钟）。新增 `stale_ready_flags_are_cleared_only_for_dead_owners` 测试并在 readiness 测试中加入“目录占位不算就绪”。 |
| NF-02 | Low | 清扫复用 `process_exited` 把 `OpenProcess` 失败一律当已退出，高权限存活 helper 可被低权限新 helper 误清扫 | **已修**：新增三态 `process_is_gone`（`WAIT_OBJECT_0` → 退出；`WAIT_TIMEOUT` → 存活；`ACCESS_DENIED` 等 → 未知；仅 Win32 87/无此进程算退出），清扫把“未知”当存活跳过；`process_exited` 只留给互斥锁等待。 |
| NF-03 | Low | 修改 `settings.html` / `settings.css` 后未重生 `demo/ui-demo.html` | **已修**：运行 `demo/build_ui_demo.py` 重生并提交；`make_readme_shots.py` 重算两主题截图结果字节未变，无需更新截图。 |
| NF-04 | Low | 归档索引、README、HANDOFF 的“复审完成”与“待填占位符”自相矛盾 | **已修**：本 README、复审原文、文件表、HANDOFF 与 `docs/reviews/README.md` 已按复审实际结果回填。 |

### 最终确认（FV-01，2026-12-27）

- 对 `3869ef4` 的只读确认结论为 **Request Changes**：NF-01、NF-03、NF-04 已 Closed，但发现 **FV-01（Medium）**——NF-02 的清扫闭包极性写反（`process_is_gone(pid) != Some(false)`：把“已退出”当活着、把“仍存活”当可清扫，原 IR-04 的活跃 profile 误删会复现，而真正遗留的目录/flag 永不回收）。确认原文见 [REVIEW-FULL-2026-12-27-final-raw.md](REVIEW-FULL-2026-12-27-final-raw.md)。
- 修复：抽出 `sweep_owner_alive(gone: Option<bool>) -> bool { gone != Some(true) }` 作为唯一极性点，清扫闭包改用它；新增 `the_sweep_treats_only_a_proven_exit_as_gone` 真值表测试（`Some(true)` 才可清扫，`Some(false)`/`None` 视为活着）；提交 `fix: correct the cleanup sweep liveness polarity (FV-01)`。
- 再次确认（`a890454`）：**Approve**——FV-01 Closed，未发现新缺陷；原文见 [REVIEW-FULL-2026-12-27-final-confirm-raw.md](REVIEW-FULL-2026-12-27-final-confirm-raw.md)。至此全部分级发现（IR-01..IR-08、NF-01..NF-04、FV-01）均已 Closed，无未决项。

## 验证记录（审查轮，HEAD `b9d0565`）

- 主审 `bash scripts/gates.sh` 全绿：版本载体、tsc ×3、Vite build、前端 41、对比度 20/20、ACL、fmt、clippy `-D warnings`、cargo build、Rust 150、check_docs、runtime smoke 7 项。
- 独立审查员复跑：`cargo test --locked --lib --offline` 150；`TZ=Asia/Shanghai npm run test:frontend` 41；tsc ×2、fmt、diff --check、`check_docs.py`、`check_command_acl.py`、`check_contrast.py` 20/20、runtime smoke 7 项；`npm audit --offline` 0；`cargo audit` 4 vulnerability + 9 warning（与已接受 IR-02 同口径）；`demo/ui-demo.html` 与生成器内存重建逐字符一致（106197 字符）；截图 1200×845；手工用无关夹具根执行 `--test-cleanup` 得到 `isolation-required` 且零删除；临时 `%TEMP%` junction 探针确认 Rust 对 junction 的行为。
- 审查前后 `git status --porcelain` 为空。

## 与上轮的关系 / 既有未决项

- 上轮 2026-12-20 全量 review（[2026-12-20 全量 review](../2026-12-20-full-review/README.md)）的 IR-01..IR-04 与旧 L1–L4 仍是已接受遗留；本轮未重复报告。`cargo audit` 的 4 个 advisory 仍是已接受口径（`h2` 可达为 Low，其余 Windows 路径不可达）。
- 本轮 IR-03 是 `954cab1` 前已有的顺序问题（上一轮未发现），不在已接受清单；本轮按新发现处理并修复。
- 单 PR 已有审查（Kimi 月额度：quota-reviewer；legacy 凭证：legacy-import-review；cleanup：cleanup-review）均已通过；本轮是对整合后仓库的重审，新发现见上表。

## 残余风险与覆盖边界

- IR-01 修复后：helper 在写就绪标记之后、真正开始删除之前若崩溃，主进程已经退出，仍会没有回执（更广的进程编排才可覆盖）；helper 8 s 未就绪即被杀，慢机器上可能需重试。
- 审查轮未重做真实桌面 GUI/helper 全流程与真实 HKCU/真实用户数据操作；IR-01 的新握手只做了单测与代码路径验证，未做真实桌面故障注入。复审若未运行桌面流程，同样只算静态/单测验证。
- `cargo audit` 数据随 advisory 库变化；本轮未升级 lockfile（4 个 advisory 沿用已接受口径）。
- 既有的 `demo/heights.py` Edge `--dump-dom` 在本机返回空的已知环境问题仍在；高度数字来自 HANDOFF 记录的同页 CDP 实测。
- 现有 cleanup 单测中 `a_directory_target_containing_the_running_exe_is_refused` 的大小写变体先被词法比较拦截、未走到 canonical 分支；`run_value_matching_...` 未构造真实 8.3 短路径/junction（审查员已披露，未单列 finding）。

## 本目录文件

| 文件 | 内容 | 是否原样 |
|---|---|---|
| [README.md](README.md) | 本页：状态入口、逐条复核、修复与复审、残余与边界 | — |
| [REVIEW-FULL-2026-12-27-independent-raw.md](REVIEW-FULL-2026-12-27-independent-raw.md) | 独立审查员 `full-reviewer` 审查轮完整原文 | 正文原样；仅把本机绝对路径链接重写为仓库相对链接（见下） |
| [REVIEW-FULL-2026-12-27-fixes-raw.md](REVIEW-FULL-2026-12-27-fixes-raw.md) | 同一审查员对修复提交 `b898136` 的复审原文（Approve + NF-01..NF-04） | 正文原样；链接改写规则同上 |
| [REVIEW-FULL-2026-12-27-final-raw.md](REVIEW-FULL-2026-12-27-final-raw.md) | 同一审查员对 NF 修复提交 `3869ef4` 的最终确认原文（Request Changes：FV-01） | 正文原样；链接改写规则同上 |
| [REVIEW-FULL-2026-12-27-final-confirm-raw.md](REVIEW-FULL-2026-12-27-final-confirm-raw.md) | 同一审查员对 FV-01 修复提交 `a890454` 的收尾确认原文（Approve，FV-01 Closed，无新缺陷） | 正文原样；链接改写规则同上 |

> 路径脱敏说明：raw 文件在归档时只把原文里的本机仓库绝对路径前缀改写为相对链接（`../../../…`），并按归档约定在文末追加 dsh badge；正文其余文字未改。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
