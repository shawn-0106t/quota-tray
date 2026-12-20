# PLAN §9 已定案的历史条目

> 2026-12-20 从 [PLAN.md](../../PLAN.md) §9「风险与未决」原文迁出（正文与删除线未改）。这些条目已经定案，不再是待决风险；现行契约看 PLAN §3–§7，尚未解决的条目仍留在 PLAN §9。

- ~~**WebView2 COM 互操作**~~（**2026-11-14 定案：登录窗完全不碰 COM**）：捕获通道是「页面导航到私有 scheme `quotatray://` + 宿主 `on_navigation` 取消」，全部走 Tauri 公开 API，所以不需要 `remote` capability、不需要 ACL 条目，也不需要让 `webview2-com` 与 wry 的版本对齐；`ProcessFailed` 那条路仍留在 `recovery` 里，两者互不影响。代价：①远程页面若改到「禁脚本注入」或把顶层导航拦死，捕获会失效，退回设置窗的手工粘贴（这条兜底入口因此必须保留）；②token 会短暂出现在一次被取消的导航 URL 里——它没有出进程、没有入库，也不写日志。
## 原 §9「未决」中已定案的三项

- ~~分段控件的活动格怎么表达选中~~（**已定，2026-11-14**：`--seg-ring` 取强调色，面板 tab 与设置窗共用。填充差 1.14 / 1.33 不够 1.4.11 的 3:1；紫 ring 对轨道 4.46（浅）/ 4.82（深），对活动块 5.08 / 3.63，四端全过。起因与前后对比见 **`demo/seg-ring-problem.html`**，该页已改为「记录」性质）。
- ~~托盘图标是否换新~~（**已定，2026-11-14**：换成自绘的双条配额条，见 §2；`demo/icon-demo.html` 保留四个候选的对照）。
- ~~skills 窗口是否也随 D 版换肤~~（已定：随 D 版换肤，2026-11-13 落地；E 起强调色变化同样适用于四个窗口）。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
