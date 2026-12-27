# 文档导航 / Documentation map

先看这里，再按角色进入对应文档。这个文件只做导航，不复制契约内容。

## 按角色入口

| 你是谁 / 要做什么 | 先读 | 再读 |
| --- | --- | --- |
| 第一次使用、安装、升级或查隐私说明 | [README.md](../README.md) | [SECURITY.md](../SECURITY.md) |
| 接手开发、需要知道现在做到哪一步 | [HANDOFF.md](../HANDOFF.md) | [AGENTS.md](../AGENTS.md) |
| 要改行为、UI 或数据口径 | [PLAN.md](../PLAN.md) | [AGENTS.md](../AGENTS.md) 的 traps；继承行为看 [SPEC.md](SPEC.md) |
| 想知道“这条为什么不能改” | [traps/README.md](traps/README.md) | [AGENTS.md](../AGENTS.md) 的 Critical behavioural traps 一句话底线 |
| 要跑测试、发版或提 PR | [CONTRIBUTING.md](../CONTRIBUTING.md) | [PLAN.md](../PLAN.md) §8、`scripts/gates.sh` |
| 想回看历史审查结论与修复记录 | [reviews/README.md](reviews/README.md) | 最近一轮：[2026-12-27 本地数据清理独立审查](reviews/2026-12-27-local-data-cleanup/README.md)；上一轮全量：[2026-12-20 全量 review](reviews/2026-12-20-full-review/README.md) |

## 文档分层

- **现行契约**：[PLAN.md](../PLAN.md)（设计、行为、阶段验收）、[AGENTS.md](../AGENTS.md)（文件地图、代码规范、不可回归 traps）、[SECURITY.md](../SECURITY.md)（威胁模型与边界）。
- **怎么读**：契约先看 [PLAN.md](../PLAN.md) 顶部的「怎么读」与目录；按任务找入口见 [AGENTS.md](../AGENTS.md) 的「按任务读哪里」。
- **当前状态**：[HANDOFF.md](../HANDOFF.md) 是快照，只保留现在的位置、当前改动与验证、剩余项与下一步；历史流水账在 [HANDOFF-archive.md](HANDOFF-archive.md)。
- **长期参考**：[docs/SPEC.md](SPEC.md) 是继承自 Kimi 的原始行为规格（已被 PLAN 取代的部分以 PLAN 为准）；[case-quota-tray-panel.md](case-quota-tray-panel.md) 是设计案例草稿，不是产品契约。
- **行为陷阱专题**：[docs/traps/README.md](traps/README.md) 是 AGENTS.md 的 Critical behavioural traps 的完整正文（六领域、T01–T43）；每条一句话底线仍在 [AGENTS.md](../AGENTS.md)。
- **ADR（新决定）**：[adr/README.md](adr/README.md) 记录 2026-12-20 起的新决定（模板、状态、索引）；旧决定表仍在 [PLAN.md](../PLAN.md) §2。
- **已接受的提案**：[proposals/2026-12-19-plan-agents-split.md](proposals/2026-12-19-plan-agents-split.md) 是 PLAN / AGENTS 的拆分方案，2026-12-20 按建议默认值接受并分阶段实施中（不是契约）。
- **历史存档**：[CHANGELOG.md](../CHANGELOG.md) 记录每个发布版本（`[Unreleased]` 是当前未发布改动）；[reviews/README.md](reviews/README.md) 归档历史审查快照；PLAN §8 的已完成阶段流水与 §9 的已定案条目分别在 [history/phase-plan.md](history/phase-plan.md) 与 [history/resolved-risks.md](history/resolved-risks.md)。以上均为历史，**不是**现行契约。
- **生成物**：UI 总览 `demo/ui-demo.html` 由 `demo/build_ui_demo.py` 生成；README 截图由 `demo/make_readme_shots.py` 生成；`REVIEW-PACK.md` 由 `scripts/make_review_pack.py` 按需生成，均不手改（`REVIEW-PACK.md` 不提交、不归档）。

## 文档约定

- 发布与文档漂移由 `scripts/check_docs.py` 检查：手写文档不出现 40 位 SHA、最新 dated CHANGELOG 与 HANDOFF 的最新发布和构建版本一致、HANDOFF 不超过 170 行、相对 `.md` 链接存在（含 `docs/` 下全部 Markdown，按文档所在目录解析）、HANDOFF/AGENTS 的 Rust 测试数与实际一致。
- 行为变化在同一改动里更新 `PLAN.md`、`AGENTS.md`、`CHANGELOG.md`（`[Unreleased]` 或对应发布段）；用户可见说明同步 `README.md`；安全边界变化同步 `SECURITY.md`。
- 新增审查按 `docs/reviews/README.md` 的约定建目录：`docs/reviews/YYYY-MM-DD-<主题>/README.md` 为状态入口，原始独立审查文本用 `*-raw.md` 原样保存。
- 所有 Markdown 文档文末统一带 dsh badge（`powered_by-dsh`，链接到 deepseek-harness 仓库；2026-12-20 起）；新建文档沿用现有文末行，归档 raw 的 badge 行为归档后追加，不计入原文。
- 当前已发布的版本号、分支状态与下一步只写在 `HANDOFF.md`/`CHANGELOG.md`/`git` 中；其他文档不重复维护易过期的事实（测试数仅由 `HANDOFF.md`/`AGENTS.md` 的 Rust 数字门禁约束）。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
