# 审查归档 / Review archive

这里保存**历史审查快照**，不是现行契约。当前行为以 [PLAN.md](../../PLAN.md)、[AGENTS.md](../../AGENTS.md) 和 [HANDOFF.md](../../HANDOFF.md) 为准；用户文档见 [README.md](../../README.md)；完整文档导航见 [文档导航](../README.md)。

| 日期 | 对象 / 来源 | 当时结论 | 当前状态 | 入口 |
| --- | --- | --- | --- | --- |
| 2026-12-03 | 外部六域审查（`fix/six-domain-review`，对应 v1.0.3 前后） | Request Changes；H2、M1–M5、L1–L5、L7、L8 修复；L6 明确不改；H1 记录为既定例外 | 已处理并入历史；L6 仍是明确不修项（见 [HANDOFF.md](../../HANDOFF.md)） | [2026-12-03-six-domain-review.md](2026-12-03-six-domain-review.md) |
| 2026-12-19 | Tauri v1.0.9 全量审查与 M1/M2/M3 Medium 修复（基线 `581016e`） | 主审 Request Changes（3 Medium、4 Low）；独立审查员对后端 Approve（3 Low） | M1、M2、M3 已通过 PR #61 合并（`cb7538f`）修复；L1–L4 为未处理的 Low；独立审查复核 Approve；详见目录入口 | [2026-12-19-tauri/README.md](2026-12-19-tauri/README.md) |
| 2026-12-20 | 静紫回退后的重新全量 review（分支 `feat/kimi-blue-accent`，HEAD `242be79`，基线 `main` `954cab1`） | 独立审查员 Approve（0 Critical / 0 High / 0 Medium，4 Low）；主审复核同意 | 用户 2026-12-20 决定不修 4 条 Low（IR-01..IR-04），接受为已知遗留；旧 L1–L4 也接受；未改源码或 lockfile | [2026-12-20-full-review/README.md](2026-12-20-full-review/README.md) |
| 2026-12-27 | 本地数据清理（方案 A · 一键 helper；分支 `feat/clear-local-data`，基线 `main` `f973676`） | 独立只读审查员（默认模型、reasoning effort=max，加载 `code-review`）首轮 Request Changes（1 High / 1 Medium / 5 Low + 1 nit），复审 **Approve**（7 项全关，无阻断回归） | 首轮 7 项全部修复并补测试/文档；复审 2 条非阻断备注已顺手处理，剩余一条为设计残余；PR 见 [HANDOFF.md](../../HANDOFF.md) | [2026-12-27-local-data-cleanup/README.md](2026-12-27-local-data-cleanup/README.md) |
| 2026-12-27 | 全量 review（PR #80 分支 `feat/clear-local-data`，HEAD `b9d0565`，基线 `954cab1`；独立审查员 `full-reviewer`、effort=max、加载 `code-review`） | 独立审查员首轮 **Request Changes**（1 Medium + 7 Low，无 Critical/High）；主审逐条复算全部成立；用户决定修复全部 8 条并归档；复审 **Approve**；最终确认曾提出 FV-01 Medium（清扫极性写反）→ 修复后收尾确认 **Approve**（FV-01 Closed，无新缺陷） | IR-01..IR-08、NF-01..NF-04、FV-01 全部 Closed，各轮原文已归档；PR #80 未合并、未发版 | [2026-12-27-full-review/README.md](2026-12-27-full-review/README.md) |
| 2027-01-01 | 全量 review（`main` `f01887d` + 未提交的 issue #84 修复工作树；独立审查员 `full-reviewer`、`deepseek-v4.1-flash-fast`、effort=max、加载 `code-review`） | 独立审查员 **Approve**（0 Critical/High/Medium；2 Low FR-01/FR-02 + 2 Nit FR-03/FR-04）；主审复核 FR-01/FR-02/FR-03 成立、FR-04 部分成立 | 4 条均未修，处置待用户决定；#84 修复与归档已提交到分支 `fix/issue-84-cli-update-check` 并开 [PR #85](https://github.com/shawn-0106t/quota-tray/pull/85)，未合并、未发版 | [2027-01-01-full-review/README.md](2027-01-01-full-review/README.md) |

## 约定

- 新增审查按 `YYYY-MM-DD-<主题>/` 建目录，目录内 `README.md` 是**唯一入口**：状态总览、已修/未修、验证、残余和文件索引。
- 原始独立审查消息、原始报告如需保留原样，用 `*-raw.md` 或 `REVIEW-*.md` 命名并在 `README.md` 索引；原始文本的正文不做改动——若生成时带本机绝对路径，可只把路径前缀重写为仓库相对链接（路径脱敏）并在入口注明。2026-12-20 起所有 Markdown 文档文末统一带 dsh badge；raw 文件里的 badge 行是归档后的模板追加，不算原文改动。
- `REVIEW-PACK.md` 是 `scripts/make_review_pack.py` 生成的 gitignored 输入包，不归档、不提交；需要时再生成。
- 已修复内容以 `CHANGELOG.md` 的 `[Unreleased]` 或发布段为准；当前状态与下一步看 `HANDOFF.md`。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
