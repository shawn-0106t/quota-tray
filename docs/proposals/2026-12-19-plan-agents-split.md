# P4 方案（评审稿）：拆分 PLAN.md 与 AGENTS.md

> 日期：2026-12-19。状态：**已完成（2026-12-20）**，按 §7 的建议默认值分四个阶段落地（`docs/traps/`、6 个领域文件、PLAN §2 留原地、从 Phase 1 开始）。本文是方案存档，不是契约。
> 关联：[HANDOFF.md](../../HANDOFF.md) 的 P4、[docs/README.md](../README.md)、[本轮审查 README](../reviews/2026-12-19-tauri/README.md)。

## 1. 现状（测量）

| 文件 | 体量 | 结构 |
| --- | --- | --- |
| `PLAN.md` | 63.1 KB / 333 行 | 11 个二级节、10 个 `###` 小节 |
| `AGENTS.md` | 63.0 KB / 283 行 | 10 个二级节；`Critical behavioural traps` 34.5 KB（约 55%），42 条 `- **…**` trap |

`PLAN.md` 的大块：§5 数据契约 12.4 KB（其中 §5.2 DeepSeek 65 处引用）、§3 设计定稿 7.9 KB、§4 窗口与信息架构 3.1 KB、§8 阶段计划 2.4 KB、§7 平台行为 2.2 KB。
`AGENTS.md` 的大块：traps 34.5 KB、Testing 6.4 KB、Release process 5.9 KB、Repository layout 5.3 KB。

引用面（`git grep`，不含 `src-tauri/target` 与 `node_modules`）：**259 处 `PLAN §…`** 散在 Rust/TS/Python/Markdown/CI。热区：§5.2 65、§4 34、§5.3 29、§5.1 23、§5.4 19、§7 15、§6.4 14、§3.2 9、§3.5 8。这些是代码注释、评审归档与脚本里的指针，**不能重编号**。`AGENTS.md` 自己也有 15 处 `PLAN §…` 引用。

`scripts/check_docs.py` 的 `DOCS` 固定为 HANDOFF / AGENTS / PLAN / README / CONTRIBUTING；它还锁 HANDOFF ≤170 行、Rust 测试数、最新发布版本、相对链接等。任何把内容迁出或新增文档的动作都要同步扩检查，不能静默放过。

## 2. 目标与非目标

目标：

- `AGENTS.md` 回到可每轮通读的入口：只留规则、命令、最高风险 trap 与「改什么先读什么」的索引；详细 trap 移到专题文档。
- `PLAN.md` 保留全部**现行契约编号**，把历史（阶段流水、已决风险）剥离；新决策不再往已经很大的文档里追加。
- 259 处 `PLAN §…` 引用、全部相对链接、`check_docs.py` 继续成立。

非目标：

- 不改行为、不改测试，不为「短」删除仍在生效的规则。
- 不重写历史 review / CHANGELOG / archived HANDOFF。
- 不在本方案里立刻拆 §3 设计定稿、§5 数据契约这两个高引用合同块——它们才是 PLAN 的主体，收益/风险要单独评审。
- 不为了拆分改掉 PLAN 的小节标题文字（GitHub anchor 靠它）。

## 3. 原则（硬约束）

1. **PLAN 编号原地不动**：§5.2 永远是 `### 5.2 DeepSeek`。要移走细节，就在原 §X 留 2–5 行「本节细节已迁至 […]（链接），§X 仍是唯一入口」。
2. **单一事实来源**：搬走的内容在新家只出现一份，原位是链接不是副本。
3. **AGENTS 留「必须知道 + 必读表」**：安全边界、禁改项、破坏性操作、审查纪律、构建/门禁命令不搬；每条高风险 trap 的**粗体标题 + 一句话底线**留在 AGENTS 并链到详情，长段落进 `docs/traps/`。
4. **ADR 只记新决定**：`docs/adr/NNNN-短横线-标题.md`；只从约定日起，不补旧账。旧决策表留在 PLAN §2。
5. 每一步独立小 PR、可 revert；先搬内容，再谈数字/门禁。

## 4. 目标结构（提案）

```
docs/
  adr/
    README.md                      # 编号规则、状态、模板、索引
    0001-xxxx.md                   # 将来新决定
  traps/
    README.md                      # 索引 + 「改什么先读哪个」
    kimi-quota.md
    deepseek-data.md
    credentials-login.md
    window-ui.md
    runtime-storage.md
    updates.md
  history/
    phase-plan.md                  # PLAN §8 的阶段流水
    resolved-risks.md              # PLAN §9 的已决条目
  proposals/
    2026-12-19-plan-agents-split.md
```

`docs/README.md` 继续做唯一导航入口，新增「专题 / 提案」入口与一句话定位。

`docs/traps/` 的领域划分（只是草稿，实施时按 trap 逐条对表）：

| 文件 | 承载（示例） |
| --- | --- |
| `kimi-quota.md` | Extra Usage 单位与 `isEnabled`/status、Kimi 凭证链、本地 Kimi 用量的比例/缓存口径 |
| `deepseek-data.md` | 解析容错、all-zero month、today 不能取 `days[]`、fetch 边界预过滤、yuan/cents、endpoint、模型名是元数据 |
| `credentials-login.md` | 登录窗是唯一临时窗口、不能在命令线程建窗、capture channel、verify before save、credential statusing、单 base 拒绝不等于 token 死、两个 build 一个账号、清空写空文件与 clear 代次 |
| `window-ui.md` | 面板高度/底部锚定、provider tab、header stamp、颜色语义、卡片阴影 28px、生成图标、tray tooltip |
| `runtime-storage.md` | 单实例、失败语义、双 poller、credential-change 单飞、缓存归属、portable mode、DPI |
| `updates.md` | CLI 更新与 app 自更新是两条路、只查不换、`open_latest_release` 不收 URL、检查失败不是 fault、6h 缓存 |

## 5. 分阶段计划

| 阶段 | 做什么 | 不做什么 | 验收 / 备注 |
| --- | --- | --- | --- |
| **0 评审** | 本文件 | 任何正文 | 等你对 §7 的四个问题表态 |
| **1 目录与导读** | PLAN 顶部加「怎么读」+ 目录；AGENTS 顶部加「按任务读哪里」小表；`docs/README.md` 补入口 | 不改正文、不改编号 | `check_docs.py`；仅新增链接/标题；独立小 PR。TOC 用已有标题的 anchor，最好别改标题 |
| **2 AGENTS traps 搬出** | 42 条 trap 的详细信息进 `docs/traps/*.md`；AGENTS 每条留「粗体标题 + 一句话底线 + 链接」，再加必读表；再评估 Testing / layout 的压缩 | 任何 must-not 规则的内容不变；不动代码 | AGENTS 目标 ≤ 30 KB（先做完再实测）；逐条核对 42 条一条不少；`git diff --color-moved`；所有相对链接可解析；`PLAN §` 引用数不减 |
| **3 PLAN 历史剥离** | §8 的 P0–P5 流水与后记 → `docs/history/phase-plan.md`，§8 留短表 + 链接；§9 已决条目 → `docs/history/resolved-risks.md`，§9 只留未决 | §4 / §5 / §7 正文与编号不动；§2 旧决策表暂不动 | 逐节 diff 只应看到搬移；`check_docs.py`；`git grep -o 'PLAN §'` 计数不降 |
| **4 ADR 常态化** | `docs/adr/README.md` + 模板；PLAN §2 加一句「新决定立 ADR，本表只做索引」；`docs/README.md` 列入导航 | 不迁移旧决策、不为旧决定补写 15 篇 ADR | 模板：Status / Date / Context / Decision / Consequences / Links，≤1 页；只从约定日起 |
| **5（可选，后议）合同块拆分** | 如果还嫌 PLAN 大，再单独评审把 §5 的细节挪去 `docs/contracts/*.md`，原位留摘要 + 链接 | 259 个编号不动 | 建议不要与 2–4 同一批做 |

预期：**Phase 2 的收益最大**（AGENTS 从 63 KB 降到 ~30 KB 左右）；Phase 3 只搬历史，能去掉大约 2–3 KB 正文，别把「PLAN 会因此变得很短」当承诺。PLAN 的体量主要是现行契约（§3/§5），真正的瘦身得等一次「合同重写」，本轮不做。

## 6. 验收与回滚

- 每个 PR：`python scripts/check_docs.py`、`git diff --check` 通过；只动 `.md`（Phase 2/3 不动代码）。
- 搬移类 PR 用 `git diff --color-moved` 审，并对两个集合做前后比对：
  - trap 的粗体标题集合：42 条前后一致；
  - PLAN 的 `^##` / `^###` 标题集合：编号与文字一致。
- 相对链接逐个存在（`check_docs.py` 的 `LINK_DOCS` 目前只查固定几份文档，拆分时要把它扩到新文件或全部 docs）。
- 若 `PLAN §…` 的指向内容被搬走，原 § 仍须存在并有指针；`git grep -o 'PLAN §'` 总量不减。
- 回滚简单：内容只是搬家，反向 PR 把链接换回正文即可。

## 7. 待评审的四个决定

1. 目录名：`docs/traps/`（沿用 trap 一词）可以吗？还是更中性的 `docs/invariants/`？
2. traps 的粒度：先分 6 个领域文件、每个 ≤ ~8 KB，是否合适？
3. PLAN §2 的旧决策表：保持原地（建议），还是将来也转成 ADR？
4. 实施时机：**P2 已合并（PR #61）**，可以从 Phase 1 开始（撰写时 `PLAN.md` / `AGENTS.md` 的 M1/M2/M3 未提交改动已随 PR #61 合并，原先的冲突已消失）——是否同意？

## 8. 实施记录

- 2026-12-20：用户确认继续，按 §7 的建议默认值完成 Phase 1–4。Phase 1：PLAN「怎么读」+ 目录、AGENTS「按任务读哪里」；Phase 2：实测 41 条 traps 原文迁至 `docs/traps/` 六领域（AGENTS 留一句话底线 + T01–T41 链接，约 65 KB → 39 KB）；Phase 3：PLAN §8 流水与 §9 已决条目迁至 `docs/history/`；Phase 4：`docs/adr/README.md` + `0000-template.md`，PLAN §2 指向「新决定走 ADR」。每阶段独立 PR 合并，`check_docs.py` 现在检查 `docs/` 下全部 Markdown 链接；全部 Markdown 文末统一带 dsh badge。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
