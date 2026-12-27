# ADR（Architecture Decision Records）

> 2026-12-20 启用。记录**新**的已定决策；历史决策仍在 [PLAN.md](../../PLAN.md) §2 的决策表，不回填 ADR。ADR 不是契约正文：行为契约以 PLAN 为准，ADR 说明一项新决定为什么这么做。

## 约定

- 文件名：`NNNN-kebab-case-title.md`（四位编号，递增；[0000-template.md](0000-template.md) 不计入编号）。
- 状态：`Proposed` → `Accepted`（或 `Rejected`）；被替代时改为 `Superseded by ADR-XXXX`，不要删除。
- 每条 ≤ 1 页，字段固定：Status / Date / Context / Decision / Consequences / Links。
- 新决定落地时写 ADR，并在这里的索引登记一行；不要改旧 ADR，修订就新开一条并标记 superseded。
- 对应 PLAN 的章节号（如 `PLAN §5.2`）是稳定引用，ADR 引用它们时不要重编号。

## 索引

| ADR | Status | Date | Title |
|---|---|---|---|
| [0001](0001-local-data-cleanup.md) | Accepted | 2026-12-27 | Local-data cleanup ships as a one-click helper that exits the app first |

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
