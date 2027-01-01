# 行为陷阱（traps）索引

`AGENTS.md` 的 Critical behavioural traps 每条只留粗体标题 + 一句话底线 + 链接；完整正文在本目录的领域文件（2026-12-20 拆分，编号 T01–T44 与 AGENTS 一一对应）。T01–T10 是 inherited from `kimi-planbar-tray` 的原文，T11–T44 是 new in this project 的原文。**一句话底线是强制规则，本目录是证据与改动提示；两者冲突时以 [PLAN.md](../../PLAN.md) 与 [AGENTS.md](../../AGENTS.md) 的底线为准并修正本目录。**

| 领域文件 | 何时读 | 编号 |
| --- | --- | --- |
| [kimi-quota.md](kimi-quota.md) — Kimi 配额与本地用量 traps | 改 Extra Usage、Kimi 凭证链、额度窗口解析或本地用量口径时 | T01、T02、T03、T35、T42 |
| [deepseek-data.md](deepseek-data.md) — DeepSeek 数据与端点 traps | 改解析、today、端点、模型名或金额时 | T16、T17、T18、T19、T20、T21、T22、T23 |
| [credentials-login.md](credentials-login.md) — 凭证、登录与 Clear traps | 改登录窗、token 捕获/验证、Clear 或共享账号状态时 | T24、T25、T27、T28、T29、T30、T31、T32 |
| [window-ui.md](window-ui.md) — 窗口、面板与 UI traps | 改面板高度、tab、stamp、颜色、图标或阴影时 | T08、T10、T11、T12、T13、T33、T34、T36、T41 |
| [runtime-storage.md](runtime-storage.md) — 运行时、存储与恢复 traps | 改失败语义、单实例、portable、DPI、pollers、WebView2 恢复或本地数据清理 helper 时 | T04、T05、T06、T07、T09、T14、T15、T26、T43 |
| [updates.md](updates.md) — 更新检查 traps | 改 CLI 版本检查或应用自更新检查时 | T37、T38、T39、T40、T44 |

改一条 trap 的措辞前：先读对应的领域文件，改完同步 AGENTS 的一句话底线；任何 `PLAN §…` 引用都要继续可解析。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
