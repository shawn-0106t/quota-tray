# Kimi Code：从周额度切换到月额度的兼容改造

> 状态：**已实施（2026-12-25）**，行为契约已并入 [PLAN.md](../../PLAN.md) §5.1 与 `docs/SPEC.md` §14/§16；本文保留为实施依据与验收口径，不是日常维护的契约。
> 取证基线：Quota Tray `main` at `20a9e8f`；KimiCodeBar `main` at `c933e6dea1b0cf39ed3915e86151c52556a758a0`（v1.8.0 之后）。

## 1. 调查结论与目标

这次不能只把界面上的 `Weekly` 改成 `Monthly`，也不应把旧 `week` 字段直接接到月数据上。取证时 `web_fetch` 访问 `raw.githubusercontent.com` 遇到一次证书链错误（`UNABLE_TO_VERIFY_LEAF_SIGNATURE`）；改用 `gh api` 和 PowerShell 的正常 HTTPS 请求后读取成功，没有关闭 TLS 校验。GitHub API 和 Kimi 用量接口均可达。

- Kimi 官方客户端的 [managed schema](https://github.com/MoonshotAI/kimi-code/blob/main/packages/account/src/managed-usage.ts) 用 `usages.limit_5h`、`usages.limit_7d`、`usages.limit_month_total` 表示窗口，每个窗口是 `used_ratio`（0 到 1）和可选的 `reset_time`。官方[用量卡片](https://github.com/MoonshotAI/kimi-code/blob/main/apps/desktop/src/renderer/components/settings/PlanUsageCard.vue)只显示实际返回的窗口；Monthly 的主口径是 `limit_month_total`，`limit_month_code` 是月总额中的 Code 分项，不是另一张月额度卡。
- 2026-12-25 对当前账号的只读探测验证了这个混合形态：响应同时有旧顶层 `usage`、`limits` 和新 `usages`；`usages` 有 `limit_5h`、`limit_month_total`、`limit_month_code`，**没有** `limit_7d`。旧版却把仍存在的顶层 `usage` 画成了周额度，同时因为 5-hour 的 `timeUnit` 已变成 `TIME_UNIT_MINUTE`，5h 卡反而为空。顶层旧字段短期不会消失，不能把“顶层有 `usage`”当作旧套餐的判据。
- 对照了 [KimiCodeBar main（固定审阅版本）](https://github.com/xifandev/KimiCodeBar/commit/c933e6dea1b0cf39ed3915e86151c52556a758a0)。它的 [quota parser](https://github.com/xifandev/KimiCodeBar/blob/c933e6dea1b0cf39ed3915e86151c52556a758a0/macOS/KimiCodeBar/KimiCodeBarQuotaService.swift) 同样把 Monthly 限定为 `limit_month_total`、解析但不展示 `limit_month_code`，并把月度百分比限制在 0–100；当前 [主面板](https://github.com/xifandev/KimiCodeBar/blob/c933e6dea1b0cf39ed3915e86151c52556a758a0/macOS/KimiCodeBar/KimiCodeBarApp.swift) 是 **5-hour 在左、Monthly 在右**的双大卡，新套餐不再占一个周卡位。这些语义和布局值得同步。
- 但不照搬它的周窗口判定：参考实现的解析器仍会在顶层 `usage` 有值时就构造 `weekly`（当前主界面只是不再显示它）。如果我们的兼容界面仍消费这个字段，就会在今天的混合响应里复活“假周额度”。我们只在显式 `usages.limit_7d` 或纯旧格式响应中显示 Weekly。
- 目标是：新套餐显示 **5-hour + Monthly**，不显示 Weekly；旧套餐仍能显示接口实际返回的 Weekly 和 Monthly；数值、重置时间、失败保留、托盘和文档使用同一套口径。

## 2. 数据契约：从两个固定字段改为窗口列表

把 [quota.rs](../../src-tauri/src/quota.rs) 的 `QuotaResult.five_hour` / `week` 替换为 `windows` 列表，并同步 [common.ts](../../src/common.ts) 和 `--test-fetch` 的 JSON：

```text
QuotaWindow { kind: five_hour | weekly | monthly, percent: 0..100, resetAt?: RFC3339 }
QuotaResult { windows: QuotaWindow[], extra, fetchedAt, error }
```

- 每种窗口最多一项，按 `five_hour → weekly → monthly` 返回；接口没给的窗口直接缺席，不生成 `--` 卡或 `?`。
- `ExtraInfo`、凭证、HTTP 地址和 Authorization 完全不变。`limit_month_code` 不进入 `windows`，也不能在缺少 `limit_month_total` 时冒充月额度。
- 不保留旧的 `fiveHour` / `week` 输出作为兼容层：它们会把“周窗口不存在”表达成空值，继续诱发误标。这个内部自检输出的变化会同步到 smoke 和文档。

## 3. 后端解析与失败语义

在 [quota.rs](../../src-tauri/src/quota.rs) 中把窗口解析改为明确的来源选择：

1. **新 schema 优先**：只要 `usages.limit_5h` 或 `usages.limit_month_total` 键存在，就进入 managed 模式。Weekly 和 Monthly 只从 `usages.limit_7d` / `limit_month_total` 读取；**顶层 `usage` 不再参与周窗口计算**。5-hour 优先取 `usages.limit_5h.used_ratio`；仅当该入口缺项时，允许参考 KimiCodeBar 的兜底，从带合法 300 分钟描述符的顶层 `limits[]` 补 5-hour。顶层旧字段不能覆盖已给出的 managed 值。
2. **缺项与坏值分开**：没有某个可选窗口是正常缺席；某个已出现的受支持窗口若 `used_ratio` 不是有限数、不能读成 0 到 1 的比例，整次 Kimi 解析按 `parse-error` 处理，保留 last-good，不能悄悄少一张卡。`reset_time` 缺失或不可解析只使该卡没有倒计时，不以 0% 或新的重置时间代替。字符串形式的比例仍兼容，和仓库现有数字口径一致。
3. **旧响应仍走旧解析**：没有上述两个新入口时，继续从顶层 `limits[]` 取 5-hour、从 `usage` 取周计数，并保留旧的 `usages.limit_7d.used_ratio` 优先级。旧 `resetTime` 只在旧模式补周窗口；managed 模式不拿顶层 `usage.resetTime` 补月窗口。
4. **旧描述符的小修复**：接受 `TIME_UNIT_MINUTE` 与 `UNIT_MINUTE`，以及 18,000 秒的 `TIME_UNIT_SECOND` / `UNIT_SECOND`；未知单位不能凭 300 这个数字猜成分钟。它服务兜底和旧回退，不决定新套餐的 5-hour。
5. **保留整组 last-good**：把 `fill_missing_from` 改成在真实失败时整体复制上一份 `windows`、`extra` 和 `fetchedAt`，不再按字段拼接。刷新成功则用新列表整体替换上一份快照，所以从旧套餐切到新套餐后，成功响应中缺席的 Weekly 必须马上消失；只有刷新失败才保留旧快照并显示失败标记。窗口不落盘，不需要缓存迁移。

不新增端点、不改变轮询周期、30 秒失败重试或单飞规则；也不改 Extra Usage 的独立月度金额条。参考仓库的额度重置卡、多账号和本机用量看板不属于本次同步范围。

## 4. 面板与托盘

面板改为由 `windows` 渲染，外部数据只用 `textContent`：

- 新套餐的顶行是 **5-hour 在左、Monthly 在右**，与参考实现的最新主面板一致。只有旧 Weekly 时保持原来的 Weekly + 5-hour。若旧套餐同时有 Monthly 和 Weekly，5-hour 与 Monthly 留在顶行，Weekly 以一条紧凑的整行副卡放在下面；不要为了凑列数制造空卡。没有任何窗口时只留一个中性的 `--` 占位，失败仍由现有 header 状态说明。
- 卡片沿用现有百分比取整、进度条夹取、`formatReset` 倒计时和 `.quota` / `.field` / `.bar` 样式，不新增颜色，也不把 Extra Usage 改成配额。把“排哪些卡、每张卡的固定标签”放进 [view.ts](../../src/view.ts) 的纯函数中，`main.ts` 只创建节点、填数字和报告高度。三窗口布局继续走现有自适应高度。
- 托盘只拼接实际存在的窗口，标签为 `5h`、`week`、`month`，顺序为 `5h → week → month`。新套餐形如 `Kimi 5h 5% · month 2%`；旧套餐可以同时含 `week` 和 `month`；全空时仍是 `Kimi --`，` (fetch failed)` 后缀保持原样。
- **不要顺手动** `Cache 7d · local`：它统计的是本机会话日志的七日缓存命中率，和已被移除的周额度无关。DeepSeek、技能、设置和主题也不在改动范围内。

## 5. 验证、文档与生成物

**测试**

- Rust：加入一份脱敏的当前混合响应 fixture 和内联用例，固定“顶层仍有 `usage`/`limits`，但 managed 结果只有 5-hour 与 Monthly，没有 Weekly”；覆盖纯 managed 响应、旧套餐的三窗口、`limit_month_code` 不能替代月总额、比例越界/NaN/错误类型触发整体失败、重置时间缺失仍保留卡片、`TIME_UNIT_MINUTE` 和秒单位新旧拼写、managed 缺 5h 时旧描述符只补 5h。再测失败恢复整组快照、成功切换后旧 Weekly 不复活。
- 前端：在现有 `node:test` 体系内验证卡片标签和三种布局（新两卡、旧无月两卡、旧三卡），并确认缺席窗口不产生节点。Rust 的 `tray.rs` 测试覆盖新 tooltip、旧三窗口、缺项和失败后缀。更新 [runtime_smoke.py](../../scripts/runtime_smoke.py)：无凭证时 `--test-fetch` 的 `windows` 应为空且仍是 `no-token`。
- 测试不录入真实账号数据、token 或个人信息；当前响应只用于确定字段形态。

**文档与设计产物**

- 同一改动更新 [PLAN.md](../../PLAN.md) 的 Kimi 数据契约、展示和 tooltip 示例；更新 [docs/SPEC.md](../SPEC.md) 中仍适用的 §14/§16 Kimi 口径，避免旧继承规则与实现冲突。
- 同步 [AGENTS.md](../../AGENTS.md)、[docs/traps/kimi-quota.md](../traps/kimi-quota.md) 和说明索引，新增一条底线：新套餐判断以 managed `usages` 为准，不能把仍出现的顶层 `usage` 画成周额度。README 中英两半、CHANGELOG 的 `[Unreleased]`、HANDOFF 和文档门禁里的 Rust 测试数也一起更新。
- [build_ui_demo.py](../../demo/build_ui_demo.py) 改画 5-hour + Monthly 示例并覆盖旧三窗口示例，再生成 `demo/ui-demo.html` 和 README 截图。冻结的 `panel-demo-*.html` 不手改；亮、暗两套主题检查布局和对比度，`heights.py` 复核窗口高度。所有生成物由脚本重跑，不手改。

**验收**

1. Rust、前端、类型检查、构建、对比度、ACL、文档和 runtime smoke 全部通过；用真实账号对最终构建执行一次 `--test-fetch`，确认输出包含 5-hour 与 Monthly、没有 Weekly，且月百分比来自 `limit_month_total.used_ratio`、5h 百分比来自 `limit_5h.used_ratio`，不再由旧计数或顶层周字段填充。
2. 打开最终 release 构建，确认 Kimi 页显示 **5-hour / Monthly**，两套主题下数字、bar、重置倒计时正确；切页、高度自适应、手动刷新和托盘 tooltip 正常。旧套餐的三窗口布局以固定 fixture 和生成的 demo 验收，不依赖另一个真实账号。
3. 失败时数字仍保留并标为 `Fetch failed`；随后成功的新列表替换整组旧快照。DeepSeek、Extra Usage 和本地 Cache 7d 数值与行为不变。

## 6. 边界与落地顺序

先完成并锁定 Rust 契约与解析测试，再做前端和 tray，最后跑文档与生成物门禁；这样界面不会先于真实数据口径成形。假定旧套餐仍可能返回 Weekly，因此保留只读兼容；新套餐的界面和文案对齐上游和 KimiCodeBar。本次不提升应用版本、不创建 tag、不发布或替换正在运行的 exe，也不处理上游的 `limit_month_code` 分项展示。以上改动与验收完成后再单独决定发版。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
