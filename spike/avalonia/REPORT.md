# Avalonia 实验报告（S0–S3）

> 基线：`main` @ `a06147d`（v1.0.13）。实验分支：`spike/avalonia-demo`，worktree `../quota-tray-avalonia`。计划全文见 `HANDOFF.md`。本报告只记录可复现证据；未验证项会明确标注。

## 阶段总览

| 阶段 | 结论 | 证据 |
|---|---|---|
| S0 骨架 | PASS | 本文件「S0」、`evidence/s0/template-window.webp` |
| S1 面板 POC | 进行中 | 待补 |
| S2 壳行为 | 未开始（两个 spike 进行中） | 待补 |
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
