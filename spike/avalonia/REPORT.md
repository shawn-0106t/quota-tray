# Avalonia 实验报告（S0–S3）

> 基线：`main` @ `a06147d`（v1.0.13）。实验分支：`spike/avalonia-demo`，worktree `../quota-tray-avalonia`。计划全文见 `HANDOFF.md`。本报告只记录可复现证据；未验证项会明确标注。

## 阶段总览

| 阶段 | 结论 | 证据 |
|---|---|---|
| S0 骨架 | PASS | 本文件「S0」、`evidence/s0/template-window.webp` |
| S1 面板 POC | PASS | 本文件「S1」、`evidence/s1/NOTES.md`、`evidence/s1/*.png` |
| S2 壳行为 | 进行中（两个 spike 已完成并 PASS） | `evidence/s2/spikes.md`；生产实现待补 |
| S3 真实数据与测量 | 未开始（Core 进行中） | 待补 |
| S4 次窗口/高风险面 | 未开始（需 owner 明确同意） | 不启动 |

## S0 — 建立实验骨架（PASS）

### 环境与版本

| 项 | 实测 |
|---|---|
| 操作系统 | Microsoft Windows 11 家庭版 中文版，Version 10.0.26300，Build 26300，64 位 |
| .NET SDK | 10.0.405 |
| 运行时 | `Microsoft.NETCore.App` 10.0.16 / 8.0.34；`Microsoft.WindowsDesktop.App` 10.0.16 / 8.0.34（计划所列，模板构建使用 net10.0-windows） |
| Node / Python | Node v24.22.3；Python 3.13.17（仅参考） |
| Avalonia 模板 | `Avalonia.Templates` 12.2.2（`dotnet new install Avalonia.Templates@12.2.2`） |
| 模板生成目标 | 初始默认 `net11.0`，SDK 不支持；按 D2 改为 `net10.0-windows` 后成功 |
| NuGet 顶层包 | `Avalonia 12.2.2`、`Avalonia.Desktop 12.2.2`、`Avalonia.Themes.Fluent2 12.2.2`、`AvaloniaUI.DiagnosticsSupport 2.2.3` |
| 依赖锁定 | `RestorePackagesWithLockFile=true`，已生成并提交 `avalonia/packages.lock.json` |
| 显示 | 主屏 2880×1800 物理像素，工作区 2880×1692；2nd 屏 1920×1080，位于 (2880, 391)；225%（`GetDpiForSystem=216`，在 per-monitor-v2 aware 进程中测得） |
| 系统主题 | `AppsUseLightTheme=1`（浅色） |

> DPI 备注：非 DPI-aware 的 PowerShell 进程会读到虚拟化的 1280×800 / 96 DPI；调用 `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` 后测得真实 2880×1800 / 216 DPI。后续 DPI 检查必须用 aware 进程或应用自身 API。

### S0 改动与验证

- 创建 worktree `../quota-tray-avalonia` 与分支 `spike/avalonia-demo`（基线 `a06147d`）；计划已复制到 `spike/avalonia/HANDOFF.md`，并加入上方执行快照。
- 从 `avalonia.app` 模板生成 `avalonia/QuotaTray.Avalonia.csproj`；`dotnet build avalonia`：0 warning、0 error。
- 模板调整：`TargetFramework` 改为 `net10.0-windows`（D2）；移除 `Avalonia.Fonts.Inter` 包与 `.WithInterFont()`（D3/无 Web 字体、计划字体链由 S1 落地）；保留 12.2.2 模板默认的内置 `Fluent2Theme`（官方内置主题；S1 的 token 资源覆盖其颜色）；开启包锁文件。
- `.gitignore` 增加 C# 产物规则：`bin/`、`obj/`、`TestResults/`、`*.binlog`、`artifacts/`。
- 启动验证：`dotnet run --project avalonia --no-build` 成功启动真实窗口（进程 1 个，默认模板内容）；CUA 截图见 `evidence/s0/template-window.webp`。
- 首次模板创建时自动还原因 `net11.0` 报 `NETSDK1045`；改目标框架后 `dotnet build` 通过，无遗留错误。
- S0 验收：build/run 成功；工作树只含 `.gitignore`、`avalonia/**`、`spike/avalonia/**` 的实验改动；`main` 与 `../quota-tray-slint` 未改动。

### 复现命令

```powershell
git worktree add ../quota-tray-avalonia -b spike/avalonia-demo main
dotnet new install Avalonia.Templates@12.2.2
dotnet new avalonia.app -n QuotaTray.Avalonia -o avalonia
dotnet build avalonia
dotnet run --project avalonia --no-build
```

> 注：本机模板包 12.2.2 要求 `@12.2.2` 语法（旧的 `::12.2.2` 仅给出弃用提示仍可安装）。模板默认 TFM 为 `net11.0`，需按上表改为 `net10.0-windows` 后才能在本机 SDK 上构建。

## S1 — 面板 POC（PASS）

### 实现范围

- `avalonia/Themes/Tokens.axaml`：Light/Dark `ThemeDictionaries`，14 个色彩 token + `CardShadow`（`0 8 18 #1F000000` / `#59000000`）逐项对照 `src/theme.css`；字体资源为 `Segoe UI, Microsoft YaHei UI, Microsoft YaHei`，基础文字启用 OpenType `tnum`。
- `avalonia/Themes/Styles.axaml` + `Icons.axaml`：PLAN §3.3/§3.4 的字阶与组件样式；视图/样式里无硬编码 hex 颜色。
- `avalonia/Views/MainWindow.axaml(.cs)`：424×内容高＋56 透明留白、无边框置顶、不占任务栏；368 宽卡片、12 圆角、1px hair、`BoxShadow`；`DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND)`；按主屏工作区物理像素右下锚定。
- `avalonia/Views/KimiPane.*`、`DeepSeekPane.*`、`Controls/MeterBar.cs`、`Models/*`：Kimi managed/wallet/legacy/empty 与 DeepSeek 四模型/no-key/error 两主题状态；样例数据均为占位或脱敏 fixture 派生，无网络/凭证。
- DEBUG-only 参数：`--theme system|light|dark`、`--tab kimi|deepseek`、`--kimi managed|wallet|legacy|empty`、`--deepseek four|no-key|error`、`--report <json>`；缺省跟随系统主题 + Kimi managed + DeepSeek four。Release 忽略参数。

### 验收证据

完整数据、复现脚本与差异见 `evidence/s1/NOTES.md`；以下为其摘要。

| 项 | 实测结果 |
|---|---|
| 构建 | `dotnet build avalonia`：0 warning / 0 error；无第三方 UI/MVVM 库、无 Web 字体 |
| 真实窗口截图 | 17 张 PNG（`evidence/s1/*.png`），含验收要求 4 张：`dark-kimi-managed.png`、`light-kimi-managed.png`、`dark-deepseek-four.png`、`light-deepseek-four.png`；另有 wallet/legacy/empty/no-key/error × 2 主题、system 默认与 2 张 OS 鼠标点击切 tab 截图 |
| 窗口尺寸（完整） | 424 逻辑宽 = 954 物理 px（225%）；物理高：Kimi managed/legacy 1255、wallet 1330、empty 750、DeepSeek four 1352、no-key/error 722；可见截图宽 918（屏幕外 36px 透明区） |
| 高度对照 | 与 headless Edge 真实 `src/theme.css`+`main.css` 对照：managed 501 vs 501.78、four 545 vs 544.89、wallet 534 vs 535.11、legacy 501 vs 501.78、empty 278 vs 277.33、no-key/error 265 vs 264.89 DIP；最大差 **1.11 DIP** |
| 锚定 | 15/15 次 `expected == actual`；X=1962；卡片右缘 2853 = 2880−27、底缘 1665 = 1692−27 物理 px（12 DIP 间距）；外窗右缘 2916（同现版已知超界 36px 透明区） |
| Win32 / DWM | DPI 216；DWM attr 33 HRESULT=0、读回 1；窗口样式 TOPMOST + NOREDIRECTIONBITMAP、无 APPWINDOW |
| 圆角 / hair / paper | 四角对角线首个精确 paper 像素 10px（理论弧 7.91+1px 边）；hair 1px 像素合成：浅 (219,218,217)、深 (52,52,51)；paper 众数命中 15/15（浅 251,250,249 / 深 24,24,23） |
| 阴影 / 透明 | 纯色背板差分：窗口外缘最大 Δ=0；Δ≥2 的支撑半径在 28 DIP 留白内（暗 t/b/l/r 16/32/24/24px，浅 10/26/18/18px）；透明留白采样 RGB 严格等于背板 |
| Token 对照 | `src/theme.css` ↔ `Tokens.axaml` 浅/深各 **16/16** 项一致（含 shadow）；Views/Styles 中 hex 字面量 0 |
| 进度条 / 分段控件 | Kimi 条高 4.0 DIP、宽度差 ≤1.19px；DeepSeek 条高 3.11 DIP、宽度差 ≤0.5px；15/15 活动格与 `--tab` 一致 |
| 切 tab 交互 | OS 鼠标点击 DeepSeek：窗口高 1255→1352，左/底边不动，活动格中心 289→664.5；再点 Kimi 回 1255，矩形完全一致 |

### 已知差异与未验证项（S1）

- 字体度量带来 ±1–2 DIP 级差异：与 CSS 参考的高度差最大 1.11 DIP；未逐字做 CJK 回退字体截图对比。
- S1 为瞬时切换 tab，不含动效；无工作区高度夹取/内部滚动（样例最高 601 DIP < 752 DIP 工作区，未触发）；分段控件暂无键盘方向键与可见 focus ring；footer 四个动作是展示占位——均由 S2 接续（footer 的 Settings/Skills 真实窗口属 S4，不在 S1–S3）。
- 仅在主屏 225% 实测；100/150/200% 缩放、多屏混合 DPI、运行时切换系统主题未实测；`AppsUseLightTheme` 启动跟随在各次运行中验证（截图期间系统实际为 Dark）。
- 合成鼠标点击早期一次第二击未命中，脚本加重试后最终全通过；真实操作路径本身可见。

> 说明：S1 阶段结束时未加入 `QuotaTray.Avalonia.Core` 项目引用；该核心库为并行的 S3 工作，在 S3 阶段接入，见后续章节。
