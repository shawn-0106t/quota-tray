# 2026-12-27 本地数据清理（一键 helper）独立审查

> 历史审查快照，不是契约。现行行为以 [PLAN.md](../../../PLAN.md) §5.5 为准；进度看 [HANDOFF.md](../../../HANDOFF.md)；变更记录见 [CHANGELOG.md](../../../CHANGELOG.md) 的 `[Unreleased]`。

## 对象与方式

- 分支 `feat/clear-local-data`，基线 `main` `f973676`；未提交工作区（`git diff` + 未跟踪新文件，清单见下）。
- 独立只读 subagent `cleanup-review`：模型 `dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review` 技能，以证伪为导向（假设至少存在 2 处缺陷），不修改任何文件，不触发真实清理/真实凭证请求。
- 输入：`HANDOFF.md` 的 2026-12-27 一节、`PLAN.md` §5.5、`docs/plans/2026-12-27-cleanup-data-flow-demo.html`、`docs/adr/0001-local-data-cleanup.md` 与 `docs/plans/2026-12-27-cleanup-local-data.md`，以及全部改动/新增源码、脚本、文档与生成物。
- 原始结论原文：[第一轮](cleanup-review-round1-raw.md)（Request Changes）→ [第二轮](cleanup-review-round2-raw.md)（Approve）。

## 结论与处理

| 轮次 | 结论 | 发现 | 处理 |
|---|---|---|---|
| 1 | **Request Changes** | 1 High / 1 Medium / 5 Low（+1 nit）：① `--test-cleanup` 未强制隔离，直接运行会删真实 `%APPDATA%\QuotaTray`/WebView2 profile 或真实便携文件；② 便携模式把相对 Run 值（`QuotaTray.exe`、`.\QuotaTray.exe`）经 helper CWD 的 `canonicalize` 误判为当前 exe 而删除；③ `cleanup_close` 在清理运行中仍可退出，`Try again` 起跑前旧结果按钮仍可点；④ helper 高度上报经 `panel::work_area_phys` 的回退日志可重建 `webview.log`/config 目录；⑤ 目录护栏 `Path::starts_with` 对大小写与 `.`/`..` 拼写不严；⑥ 进度条 `aria-valuenow` 0–100 对 `aria-valuemax=4`；⑦ `io-error` 无明确文案、helper 构建失败日志被立即删除、ACL 注释笔误。 | 全部修复：`QUOTA_TRAY_CLEANUP_TEST_ROOT` 夹具根（`run_test` 在删除前校验每个目标 canonical 后落在已存在根内，否则 `isolation-required` 退出 1；smoke 先跑“假想受害者”拒绝用例）；`run_value_matches_exe` 只判绝对路径候选；`cleanup_close` 运行中返回 `busy`，`retryCleanup`/`openApp` 同步禁用按钮；`panel::work_area_phys_silent`（helper 专用无日志查询），构建失败保留临时目录；目录护栏拒绝 `.`/`..` 并做大小写不敏感 + canonical 比对；ARIA 0–100；`io-error` 文案与测试；ACL 注释。 |
| 2 | **Approve** | 7 项全部 Closed，无阻断回归；3 条非阻断备注（HANDOFF 旧数字/护栏描述、`retryCleanup` 在异常下按钮滞留、`QUOTA_TRAY_CLEANUP_TEST_ROOT` 是显式授权根而非“一次性目录”证明）。 | 前两条本轮顺手修复/补齐（HANDOFF 最终记录 13 条 cleanup 测试、smoke 三用例、护栏细节；`retryCleanup` 在 `done` 快照分支恢复按钮）；第三条作为设计残余记录在 `docs/plans/2026-12-27-cleanup-local-data.md` §5 与本审查中。 |

## 独立审查方复核过的检查（第二轮，均为更新后的工作区）

- `cargo test --locked --lib` → **150 passed**（cleanup 13 条）；`cargo fmt --check`；`cargo clippy --locked --all-targets -- -D warnings`。
- `npx tsc --noEmit`、`npx tsc -p tsconfig.test.json`、`npm run test:frontend` → 41 passed。
- `python scripts/check_command_acl.py`、`python scripts/check_docs.py`、`python demo/check_contrast.py`（20/20）、`git diff --check`。
- `python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe`：`--test-cleanup` 拒绝（无夹具根、无删除）→ 普通模式 → 便携模式全部 PASS。

## 未验证 / 残余（按审查原文记录）

- 审查员未运行真实桌面 GUI / helper 窗口，未触碰真实 HKCU 或真实 profile；桌面端 helper 窗口、主进程交接与设置确认框由实施方另行以隔离环境 + 临时测试构建/浏览器 DOM 测试台验证，临时构建钩子已在最终代码中还原。
- `QUOTA_TRAY_CLEANUP_TEST_ROOT` 是显式授权根：故意把它指向过宽的真实目录仍会授权删除根内的真实目标（环境变量名、文档、默认拒绝与 smoke 降低误用可能；未要求进一步收紧）。
- helper 临时 profile 的清扫只看 10 分钟年龄；正常运行中 helper 持有互斥锁，第二个 helper 不可达，故仅强杀/异常路径可能短期遗留再由下次清扫处理。

## 文件

- [cleanup-review-round1-raw.md](cleanup-review-round1-raw.md) — 第一轮独立审查原文（归档后仅在文末追加 dsh badge）。
- [cleanup-review-round2-raw.md](cleanup-review-round2-raw.md) — 第二轮独立复审原文（同上）。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
