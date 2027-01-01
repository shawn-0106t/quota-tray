# HANDOFF — Avalonia 实验分支（`spike/avalonia-demo`）

> **状态：已按用户要求于 2027-01-01 23:14（Asia/Shanghai）停止，尚未恢复。** 本文件是当前分支的交接入口；原始实验计划全文保留在下方「原始实验计划」。所有未提交的实验产物已整理并提交，分支已推送 `origin/spike/avalonia-demo`。

## 1. 一句话现状

**S0 完成、S1 完成；S2 只完成了两个可行性 spike（生产行为代码一行未写）；S3 只完成了纯 C# Core 库与 196 个单测（未接入 app、未做资源测量）；S4/S5 未开始。现在还没有 Go / No-Go / 条件 Go 结论。**

## 2. 分支、提交与工作区

| 项 | 值 |
|---|---|
| worktree | `../quota-tray-avalonia`（相对主仓库） |
| 分支 | `spike/avalonia-demo`，已推送 `origin/spike/avalonia-demo` |
| 基点 | `main` @ `a06147d`；未改 `main`、未改 `../quota-tray-slint` |
| 外部变化备注 | 停止时主工作区 `main` 已由外部合并前进到 `2447639`（PR #91，CodeQL 配置），不属本实验改动；本实验分支持续基于 `a06147d`，未触碰其产品文件 |
| 提交 | `e463ee0` S0 骨架；`886af32` S1 面板 + 证据；`634a06f` S1 REPORT/HANDOFF；`a5df39f` S2 可行性 spike + S3 Core 库/196 测试检查点；其后一个提交保存本次暂停时的 HANDOFF/REPORT |
| 当前可运行内容 | 只有 S1 的**样例数据面板**；没有托盘、单实例、失焦隐藏、tab 动效、夹取滚动、真实数据接入 |

## 3. 阶段状态（验收口径以 `REPORT.md` 为准）

| 阶段 | 状态 | 已完成 | 未完成 / 说明 |
|---|---|---|---|
| S0 骨架 | **PASS** | worktree/分支、`spike/avalonia/HANDOFF.md`、Avalonia 12.2.2 模板改成 `net10.0-windows`、锁文件、`.gitignore`、真实启动与截图 | 无 |
| S1 面板 POC | **PASS** | Tokens Light/Dark、Kimi/DeepSeek 全状态、424 宽测高窗、368 卡片/12 圆角/阴影/DWM 禁圆角、右下锚定、17 张真实截图、几何/像素实测 | 仅主屏 225%；未测其它 DPI/运行时主题切换；tab 键盘导航、footer 动作留待后续 |
| S2 壳体行为 | **未完成（仅 spike）** | 两个 ≤30 分钟可行性 spike：内置 TrayIcon 不满足右键需求；WinForms `NotifyIcon` 与自建 Win32 `Shell_NotifyIcon` probe 均可构建运行（合成回调 PASS）；225% 透明窗/DWM/阴影 PASS，锚定误差 0.0 px | **生产实现未开始**：无托盘/菜单窗、单实例、失焦隐藏与 300ms guard、关闭只隐藏、tab 200/167ms 动效、工作区夹取与卡片内滚动、footer 动作。真实 Explorer 托盘左右键尚未人工点击验证 |
| S3 真实数据与测量 | **部分完成** | 纯 C# Core 类库（格式/布局/模型/解析/探针/tooltip）完成；`dotnet test` **196 passed / 0 failed**；API 文档 | **未接入 app**（主 csproj 尚无 Core 的 `ProjectReference`，app 仍用 S1 样例）；未做真实探针 UI、真实 tooltip、冷启动/内存/发布体积测量；无 S3 验收 |
| S4 次窗口/高风险面 | **未开始** | — | 需 S1–S3 通过且 owner 明确同意；中文 IME、WebView2 登录宿主未测 |
| S5 结论 | **未开始** | — | 无可发布的 Go/No-Go 建议；基于现有数据的初步信号仅是“S0/S1 视觉与几何可行，spike 未出现阻断”，不足以判定 Go |

## 4. 关键证据在哪里

| 路径 | 内容 |
|---|---|
| `spike/avalonia/REPORT.md` | 阶段总览与可复现证据；当前含 S0、S1、S2 spike、S3 Core 状态 |
| `spike/avalonia/evidence/s1/NOTES.md` | S1 实现、状态矩阵、17 张 PNG、`geometry/*.json`、差异与未验证项；复现脚本在 `evidence/s1/tools/` |
| `spike/avalonia/evidence/s2/spikes.md` | 两个 S2 spike 的 API 证据（反编译片段）、probe 源码/命令/日志、推荐方案、未验证项；probe 工程在 `spike/avalonia/spikes/` |
| `spike/avalonia/evidence/s3/core-api.md` | Core 公共 API、JSON 契约、集成示例、测试数、偏差与风险；测试在 `avalonia/QuotaTray.Avalonia.Core.Tests/` |
| `spike/avalonia/tools/measure-memory.ps1` | 私有工作集测量脚本（沿用 Slint 实验协议，尚未对 Avalonia 发布件执行） |

## 5. 已实测的关键数字

- 环境：Windows 11 家庭版 10.0.26300；.NET SDK 10.0.405；Avalonia 包/模板 12.2.2；主屏 2880×1800 物理像素、工作区 2880×1692、225%（`GetDpiForSystem=216`）。
- S1：424 逻辑宽 → 954 物理 px；`managed` 高 501 DIP（1255 物理）、`four` 545 DIP（1352 物理），与浏览器真实 CSS 最大差 **1.11 DIP**；15/15 次锚定 `expected==actual`；卡片右/下缘距工作区 12 DIP（27 物理 px）；token 对照浅/深各 16/16；圆角/hair/阴影/透明通过像素与分析验证。
- S2 spike：Win32 `Shell_NotifyIcon` probe `NIM_ADD=True`、合成 `WM_RBUTTONUP` → `GetCursorPos` 成功、`NIM_DELETE=True`、exit=0；225% 下 424×392.8889 DIP probe → 窗口 954×884 物理 px，位置 (1962,844)，窗口与卡片锚定误差 **0.0 px**；`DwmSetWindowAttribute(33,1)` 返回 S_OK、读回 1。
- S3 Core：`dotnet test avalonia/QuotaTray.Avalonia.Core.Tests` = **196 passed, 0 failed, 0 skipped**；tested formats/layout/parsers/probe/tooltip/status texts。
- **尚未测量**：Avalonia 冷启动到首帧、空闲/打开面板的 private working set、`dotnet publish` framework-dependent/self-contained 体积、trim/AOT 成败。因此不能引用资源占用结论。

## 6. 继续时的第一步（按顺序）

1. 先读 `REPORT.md`、`evidence/s2/spikes.md` 与 `evidence/s3/core-api.md`；确认仍停在 `spike/avalonia-demo`、`../quota-tray-avalonia`。
2. **实现 S2 生产代码**（本次叫停时尚未开始，任务板 `task-4` 仍为 in_progress/revision 2，但工作区无对应代码改动）：
   - 按 `spikes.md` 推荐使用自建 Win32 `Shell_NotifyIcon`（图标源自 `src-tauri/icons/tray.png`），不要用内置 `TrayIcon`，不要引入 WinForms；左右键、TaskbarCreated、退出清理。
   - 188 宽自定义菜单窗（Open/Exit 可用，Refresh/Settings/Skills 占位）、按光标显示器 work area clamp/flip、失焦/Esc 关闭。
   - 互斥量 `QuotaTray.Avalonia.SingleInstance`，第二实例静默退出。
   - 面板失焦隐藏、隐藏后 300ms guard、Alt+F4/关闭仅隐藏、仅 Exit 真退出；默认启动仅托盘（DEBUG `--show`），保留 S1 状态参数；Settings/Skills 抑制只有标志位，S4 前无法实测。
   - S1 的 `SizeToContent=Height` 与瞬时 tab 要改为显式高度与 PLAN §3.6 动效（预放大到较高 tab、grow 200ms / shrink 167ms、167ms 交叉淡入、连点 settle、底边不动）；超工作区高度时窗口夹取、卡片内部滚动、header/tab/footer 固定。
   - 补真实 225% 证据、菜单截图、单实例/失焦/关闭/退出测试；改 `spike/avalonia/REPORT.md` 后再提交推送。
3. **完成 S3 集成与测量**：
   - 主 csproj 增加 `<ProjectReference Include="QuotaTray.Avalonia.Core\QuotaTray.Avalonia.Core.csproj" />`；把 S1 `PanelData` 用 Core 结果映射（建议新增独立 adapter，保留 DEBUG 样例状态）。S3 真实数据来自 `ProbeClient` 调用现有 exe 的 `--test-fetch` / `--test-deepseek`，路径走 `QUOTA_TRAY_PROBE_EXE`（Core 无硬编码路径）。
   - Kimi 真实探针没有 S1 样例的 cache/decode/CLI 字段，真实模式应隐藏这些块；不要再造数据填空。
   - 接真实三行 tooltip；跑测试；补冷启动、内存、发布体积（framework-dependent、self-contained 单文件、可选 trim/AOT）测量并写入 REPORT；给出 S3 结论。
4. **S4 仅在 S1–S3 通过且 owner 明确同意后启动**；随后做 S5 的汇总与 Go/No-Go。如果不再继续，明确向 owner 报告“实验停在 S1 完成、S2/S3 未验收”，不要把本分支当成可用产品。

## 7. 运行与验证命令（worktree 根）

```powershell
cd ../quota-tray-avalonia
dotnet build avalonia                                             # S1 面板：0 warning / 0 error（已复核）
dotnet run --project avalonia -- --theme dark --tab deepseek --deepseek four
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests                 # 196 passed（已复核）
dotnet build spike/avalonia/spikes/TrayProbe.Win32/TrayProbe.Win32.csproj
pwsh -File spike/avalonia/spikes/DpiWindowProbe/run-dpi-probe.ps1
```

- 当前 `dotnet run --project avalonia` **直接打开一个样例数据面板**，关闭窗口即退出；这是 S1 的临时生命周期，不是最终托盘行为。
- S1 DEBUG 参数：`--theme system|light|dark`、`--tab kimi|deepseek`、`--kimi managed|wallet|legacy|empty`、`--deepseek four|no-key|error`、`--report <json>`。Release 忽略参数（S1 的设计；尚未为 S2/S3 调整）。
- `QUOTA_TRAY_PROBE_EXE` 由 Core 使用；本实验没有提交任何 exe 或真实凭证。需本地探针时从主工作区构建现有 `quota-tray`，不要把其输出写入 repo。

## 8. 边界与卫生

- 允许且实际只动过的区域：`.gitignore` 的 C# 规则、`avalonia/**`、`spike/avalonia/**`。未改 `src/`、`src-tauri/`、`scripts/`、`tests/`、`demo/`、`PLAN.md`、`HANDOFF.md`、`AGENTS.md`、`CHANGELOG.md`、`package*.json`、`Cargo.*`、ci/release workflow；`main` 与 `../quota-tray-slint` 未动。
- 已在主仓库之外通过 `git status` 与 `git diff --name-only a06147d..HEAD` 核对范围；构建产物均被忽略，未提交 exe/dll/pdb/运行日志。所有证据文本无本机绝对路径、无 token/凭证；probe 使用占位/合成或隔离环境输出。
- 本次叫停后没有新增实际产品代码；S2 生产任务的代理在收到停止通知后确认没有修改或运行任何东西。任务板 `task-4` 可重新分配或关闭。
- 未做事项：GitHub PR、CI workflow、release、S4、S5、本地数据清理 helper（明确非目标）。

---

## 原始实验计划（2027-01-01 获批，原文）

> 这是为新对话准备的实验计划（2027-01-01 获批）。实验在独立 worktree/分支执行；S0 时把本文件复制到新 worktree 的 `spike/avalonia/HANDOFF.md`，证据写进 `spike/avalonia/REPORT.md`。计划里的事实已在本机/仓库核对过（`main` @ `a06147d`，v1.0.13）。

## 0. 目标、成功标准与非目标

**目标**：在不影响 Tauri 主线（v1.0.13）的前提下，用 C# + Avalonia 做一个可运行的 UI 壳实验，回答“是否值得作为下一代（v2）路线”。

**实验成功标准（Go/No-Go）**：
- S0–S3 全部通过，并有可复现证据（截图、实测尺寸、启动/内存/体积数据、REPORT）。
- S4 的两项高风险面（中文 IME、WebView2 登录宿主）有明确 PASS/FAIL 结论（可在 S1–S3 通过、owner 同意后再做）。
- 产出一份 Go / No-Go / 条件 Go 建议。

**明确非目标**：不重写全部后端（实验期不移植 1.5 万行 Rust）；不切发布线；不改 `main` 的版本/门禁/发布/产品代码；不发 release；不做本地数据清理 helper 的重新实现。

## 1. 已定的决策（新对话直接采用）

| # | 决策 | 理由 |
|---|---|---|
| D1 | 新 worktree `../quota-tray-avalonia`，分支 `spike/avalonia-demo`，从 `main`（`a06147d`）切出 | 镜像已有 Slint 实验线 `../quota-tray-slint`（`spike/slint-demo`）；`main` 保持干净；`main` 是 PR-only + required check + enforce_admins |
| D2 | Avalonia **12.2.2** + `Avalonia.Templates 12.2.2`（NuGet 当前最新稳定；11.x 线最新 11.3.24），目标 `net10.0-windows`，从 `avalonia.app` 模板起步 | 本机 .NET SDK 10.0.405、运行时 8.0.34/10.0.16 已装；统一锁版本；若 12.x 遇阻可整体回退 11.3.24 并记录 |
| D3 | P0/P1 只用内置 Fluent 主题 + 自建 `ThemeDictionaries` token 资源；不引第三方 UI 库（FluentAvalonia/Semi 等）、不引 MVVM 框架 | 减少变量；先验证壳与几何；需要时再加 |
| D4 | 实验阶段**不重写业务后端**：S1/S2 用 `src-tauri/tests/fixtures/*.json` 与内置样例 ViewModel；S3 调现有 exe 的 `--test-fetch` / `--test-deepseek` 拿真实 JSON | 先验证 UI 与 Avalonia 可行性；后端最终路线（纯 C# 移植 / Rust `quota-core` cdylib + P/Invoke / Rust helper 子进程）留到 Go 决策，不在本实验动工 |
| D5 | 实验期不碰真实用户数据：状态目录用 `%APPDATA%\QuotaTray-Avalonia`（或临时目录），单实例名用 `QuotaTray.Avalonia.SingleInstance`；沿用 Slint 的「两应用一账号」隔离思路 | 避免与正式版抢互斥量/自启/设置；采用发布时另立迁移计划 |
| D6 | 实验文档放 `spike/avalonia/`（中文），代码/注释/commit message 用英文 | `scripts/check_docs.py` 只扫 `docs/` 下新 md 的相对链接；`spike/` 不进文档门禁，也不影响 `main` 的必过检查 |
| D7 | 不触碰 `src/`、`src-tauri/`、`scripts/`、`tests/`、`demo/`、`PLAN.md`、`HANDOFF.md`、`AGENTS.md`、`CHANGELOG.md`、`package*.json`、`Cargo.*`、`release.yml`、`ci.yml`、`gates.sh` | 实验边界。允许新增：`avalonia/**`、`spike/avalonia/**`、`.gitignore` 的 C# 规则、可选 `.github/workflows/ci-avalonia.yml` |

## 2. 已核实的本机环境（无需重查）

- 仓库：当前工作区根目录（`main` worktree），`main` = `a06147d`（v1.0.13）；工作区只有一个未跟踪的 `quota-tray-medium-findings.md`（不带到新 worktree，勿动）。已有 worktree `../quota-tray-slint`（`spike/slint-demo`，不要动，可读作参考）。
- .NET：SDK **10.0.405**；运行时 `Microsoft.NETCore.App` 8.0.34/10.0.16、`Microsoft.WindowsDesktop.App` 8.0.34/10.0.16。
- Avalonia 模板：**未安装**（`dotnet new list` 无 avalonia）；NuGet 缓存里没有 Avalonia 包；NuGet 源 `nuget.org` 已启用且可达（请求会重定向到 `nuget.azure.cn`）。
- WebView2 Runtime 159.x 已装（S4 才用）。
- 最新环境依赖清单为 `~/.kimi-code/env-snapshot/环境依赖清单_2026-12-25.md`（7 天前，未过期），与实测一致。
- 红线：不提交真实 token/凭证/`%APPDATA%` 数据；不写本机绝对路径进 git 文件（文档里用相对路径/`~`/`%APPDATA%`）；不动版本载体（`check_versions.py` 仍要求五处一致）。

## 3. 代码与数据契约（实现前先读）

- 设计/几何：`PLAN.md` §3（§3.1 结构、§3.2 token、§3.3 排版、§3.4 组件、§3.6 动效）、§4（窗口）；token 唯一源 `src/theme.css`；`src/main.ts`（`reportHeight`、`playTabSwitch`、MOTION、clamp/滚动语义）；`src/view.ts`（Kimi 卡片布局 `quotaLayout()`：有 Monthly 时 5-hour 左+Monthly 右，旧套餐 Weekly 左+5-hour 右，二者同在时 Weekly 作整行副卡）、`src/format.ts`（金额/token/百分比/倒计时/阈值）。
- 关键几何（来自 `src-tauri/src/panel.rs` / `src/main.ts`）：面板窗口宽 **424** 逻辑 px（含左右各 **28** 阴影留白 ⇒ 卡片宽 **368**）；窗口高 = 内容高 `scrollHeight + 2 + 56`（`SHADOW_ROOM=56`）；卡片圆角 12、1px hair；右/下锚定 `X = wa.right − (424 + 12 − 28)·s`，`Y = wa.bottom − (h + 12 − 28)·s`（PANEL_GAP=12，主显示器工作区）；菜单宽 188；设置/技能窗宽 404；DWM 禁自动圆角（参考 `lib.rs::apply_no_round`）。托盘图标用 `src-tauri/icons/tray.png`（与 `demo/make_icon.py` 同源，不要手画）。
- 行为：`AGENTS.md` 的 Critical traps；`PLAN.md` §5.1/§5.2（数据与文案语义）、§5.5（清理，不在本实验）、§7（平台行为）。Kimi 当前布局以 `src/view.ts` 为准（v1.0.11 起是 5-hour + Monthly）。
- 参考实现（只读）：Slint 实验线 `../quota-tray-slint/PARITY.md`（66 行行为矩阵）、`spike/HANDOFF.md`、`spike/p2/heights_ref.py`/`heights-ref.json`、`spike/p5/mem_footprint.ps1`、`scripts/parity/check_tokens.py`。只是行为/测量参考，不照搬 Rust 代码。

## 4. 分阶段执行

每阶段结束：`spike/avalonia/REPORT.md` 写证据 → 提交 commit（英文，`spike(avalonia): …`）→ push 分支备份。**一次只做一个阶段，不要把 S4 提前**。

### S0 — 建立实验骨架

命令（在 `main` 的 worktree 根执行；先确认 `../quota-tray-avalonia` 不存在）：

```powershell
git worktree add ../quota-tray-avalonia -b spike/avalonia-demo main
cd ../quota-tray-avalonia
dotnet new list | Select-String avalonia    # 应无；若已有模板则跳过安装
dotnet new install Avalonia.Templates::12.2.2
dotnet new avalonia.app -n QuotaTray.Avalonia -o avalonia
dotnet build avalonia
dotnet run --project avalonia
```

要做：
1. `.gitignore` 追加 C# 产物规则（`bin/`、`obj/`、`TestResults/`、`*.binlog`、`artifacts/`；已确认仓库没有已跟踪的 `bin/`/`obj/`、`*.exe`/`*.log` 已忽略）。
2. `avalonia/` 项目：确认所有 Avalonia 包版本为 `12.2.2`；开启可复现还原（`RestorePackagesWithLockFile` → 提交 `packages.lock.json`；或至少在 REPORT 记录 `dotnet list package`）。
3. 目录约定：
   ```
   avalonia/
     QuotaTray.Avalonia.csproj
     Themes/Tokens.axaml
     Views/MainWindow.axaml(.cs) ...
     packages.lock.json
   spike/avalonia/
     HANDOFF.md      # 本计划落盘 + 状态表/环境/命令/决策
     REPORT.md       # 证据与结论（每阶段追加）
   ```
4. `spike/avalonia/HANDOFF.md` 记录：计划全文/状态、分支与基线、环境版本、命令、决策表、下一步。`REPORT.md` 记录：`dotnet --version`、模板/包版本、OS build、显示缩放、build/run 结果、截图路径。
5. 可选（S1 有代码后再加）：`.github/workflows/ci-avalonia.yml`，参照 `../quota-tray-slint/.github/workflows/ci-slint.yml` 的隔离思路：`push` 到 `spike/avalonia-demo` + `pull_request`，路径过滤 `avalonia/**`、`.github/workflows/ci-avalonia.yml`；步骤 `actions/setup-dotnet`、`dotnet restore --locked-mode`（若用锁文件）、`dotnet build -c Release`、`dotnet test`。不改 `ci.yml`、`release.yml`、branch protection。

**验收**：`dotnet build avalonia` 与 `dotnet run --project avalonia` 成功出窗口；`git status` 只包含上述路径；`main` 与 `../quota-tray-slint` 未改动。

### S1 — 面板 POC（核心视觉与几何）

实现：
- **Tokens**：`Themes/Tokens.axaml` 用 `ThemeDictionaries`（Light/Dark）逐项照抄 `PLAN §3.2`/`src/theme.css`：`paper, ink-1, ink-2, ink-3, hair, hair-soft, accent, accent-bar, accent-ink, tint, shadow, danger, scrim, seg-track, seg-on, seg-ring`（`stage` 仅 demo 用）。`--shadow: 0 8px 18px #0000001f/59` 映射到 Avalonia `BoxShadow`（颜色 `#AARRGGBB`）。颜色只用 token，不写死。
- **字体**：`Segoe UI, Microsoft YaHei UI, Microsoft YaHei` 回退链（PLAN §3.3）；等宽数字若框架支持则开，不支持记录差异。
- **主窗**：宽 424，`SystemDecorations="None"`，透明背景（`TransparencyLevelHint` + `Background="Transparent"`），置顶、不占任务栏、不可缩放；代码里按内容测高设窗口高（内容 + 56 留白，匹配 `reportHeight`），右下角锚定（按 §3 公式，主屏工作区）；启动后 P/Invoke `DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND=1)` 禁 DWM 圆角（`TopLevel.TryGetPlatformHandle()` 拿 HWND，`Opened` 后调用）。卡片：368 宽、圆角 12、1px hair、BoxShadow，四周 28 透明留白不裁切。
- **内容**：header（Quota Tray + 当前 provider 的 stamp 占位）+ 分段 tab + Kimi / DeepSeek 两页样例数据：
  - Kimi managed：5-HOUR + MONTHLY 两列（百分比、4px 进度条、倒计时）、wallet 行、CLI 版本行、Cache 7d/today + Decode 块（见 `PLAN §3.1` 注释与截图）；
  - Kimi legacy：Weekly + 5-hour 布局；Kimi 无数据 → 中性 `--` 占位；
  - DeepSeek：余额块 + 4 个模型行（名称/金额/占比条/meta/today）+ 合计行；另做 no-key 与 usage 失败 hint 两个状态。
  - 样例数据来自 `src-tauri/tests/fixtures/*.json` 或手写 ViewModel；不含真实 token/隐私。
- **主题**：跟随系统（`AppsUseLightTheme` 或 Avalonia `PlatformSettings` 主题变化事件）+ 一个仅 debug 的强制 light/dark 开关便于截图。
- **不做的**：托盘、动画、真实网络请求留到后续阶段。

**验收**：
- 424 × (内容+56) 窗口，卡片 368、圆角 12、阴影在 28px 留白内淡出；浅/深两主题各截图一张（Kimi managed、DeepSeek 4 模型）。
- 代表人物状态都能显示；无 WebView/HTML/JS；1 个进程。
- 卡片高度与布局符合 `PLAN §3.4`；文字层级（13/500、11/400、30/600、10.5/400 等）按 §3.3 实现，允许 ±1–2px 的抗锯齿差异并记录。
- `REPORT.md` 记录：窗口/卡片实测像素、与 `demo/ui-demo.html` 或 Tauri 现版的对照（`demo/heights.py` 在本机 Edge headless 可能不可用；不可用则手工量并注明），以及已知差异清单。

### S2 — 壳行为：托盘、动画、DPI、失焦、单实例

先做 ≤30 分钟的两个可行性 spike（结果先写 REPORT，再动大代码）：
1. 托盘：内置 `Avalonia.Controls.TrayIcon` 能否给出右键事件/光标坐标？不行则 fallback `System.Windows.Forms.NotifyIcon`（项目加 `<UseWindowsForms>true</UseWindowsForms>`，`MouseUp` 有 button + 坐标）或 Win32 `Shell_NotifyIcon` P/Invoke。选型与理由写 REPORT。
2. 透明无边框 + DWM 禁圆角 + BoxShadow 在 225% DPI 下的实际表现。

实现：
- 托盘：图标 `src-tauri/icons/tray.png`；左键 toggle 面板；右键在光标处弹 188 宽自定义菜单窗（Open / Refresh / Settings / Skills / Exit；先只实现 Open / Exit 可用，其余占位或隐藏）；菜单失焦/点击后隐藏；tooltip 先静态三行（`Quota Tray` / `Kimi …` / `DeepSeek …`，真实数字留 S3）。
- 单实例：`CreateMutexW("QuotaTray.Avalonia.SingleInstance")`，第二实例静默退出。
- 失焦自动隐藏 + 隐藏后 300 ms 托盘点击 guard；`Settings/Skills` 打开时抑制；Alt+F4 / close 只隐藏不退出（继承 `PLAN §7` 与 traps）。
- tab 切换：参照 `src/main.ts` MOTION——预放大到两 tab 较高者、内容 grow 200ms / shrink 167ms、`cubic-bezier(0,0,0,1)`、enter/exit、交叉淡入 167ms；结束缩回目标高度；内容高于工作区时 `.clamped`（卡片内滚动、header/tab 固定）。用 Avalonia `Animation`/`Transitions` 实现，数值可先近似但需记录并对照。
- DPI/定位：225% 本机验证右下角锚定（目标漂移 ≤1 物理 px；Slint 线做到 0）；100/150/200% 留人工检查单（可改缩放时测）；多屏按主屏工作区（与现版一致）。
- 悬停预取暂不实现（等 S3 数据源）。

**验收**：托盘左键/右键/菜单、失焦隐藏、Alt+F4、二次启动静默、225% 锚定、tab 切换无裁切/无跳变；证据：截图序列或录屏 + 文字记录。若自定义右键菜单只能靠不可接受的 hack 或与系统托盘冲突，在 REPORT 记为风险并先停下与 owner 确认，不要硬做。

### S3 — 真实数据接入 + 资源测量

实现：
- 数据接入（默认 CLI 探针，不重写后端）：C# 启动时 / Refresh 时运行现有 `QuotaTray.exe` 的 `--test-fetch`、`--test-deepseek`（JSON 在 stdout；`--verbose` 的诊断在 stderr，不显示给用户）；exe 路径从环境变量 `QUOTA_TRAY_PROBE_EXE` 或 dev 配置读，不硬编码；找不到/失败 → 回退到内置 fixtures 或显示 `Fetch failed`/`Not configured`（不弹对话框）。探针跑在单实例互斥之前，可与正式托盘并存。需要本地 exe 时：`(cd ../kimi-deepseek-quota-dashboard/src-tauri && cargo build)`（debug 的 `--test-*` 可用，不依赖前端）。
- 最小 C# 格式化/归类移植（`Format/` 目录）：金额（两位小数、`fmtMoney`）、token 缩写（`fmtTokens` 999,950 边界）、百分比取整、重置倒计时、header stamp（Updated HH:MM / 跨天 M/D HH:MM / Fetch failed / Not configured）、`is_low_balance`(<¥10)/`is_low_cache_hit`(<60%)、`quotaLayout()` 的卡片顺序规则。加测试项目（xUnit 或 MSTest）覆盖这些纯函数；数据用 fixtures/手写样例，不用真实 token。
- 托盘 tooltip 换成真实三行/失败后缀（`Kimi 5h 5% · month 2%` 规则按 `src-tauri/src/tray.rs`/`PLAN §5.1`；先做静态字符串拼接即可）。
- 测量（写入 REPORT）：
  - 冷启动到首帧可见（秒；记录方法）；
  - 空闲 private working set（面板未打开、打开后各一次；协议参考 `../quota-tray-slint/spike/p5/mem_footprint.ps1`）；
  - 发布体积：`dotnet publish avalonia -c Release -r win-x64 --self-contained false`（framework-dependent）与 `--self-contained true -p:PublishSingleFile=true`；可选 trim/AOT 尝试并记录成败/体积；
  - 对照基线：Tauri 10 进程 147–205 MB / 7.2 MB exe；Slint 1 进程 81–122 MB / 约 25 MB exe（来自 Slint 线 2026-11-21 的实测）。

**验收**：两个 provider 的真实数据（或明确标注的 fixtures）正确显示；无凭证/网络失败显示既有语义文案且无弹窗；测试通过；测量表完整；REPORT 给出“体积/内存/启动是否可接受”的初步判断。

### S4 — 次窗口与高风险面（仅当 S1–S3 通过且 owner 明确同意后做）

- 设置窗（404 宽、内容高+56、居中、工作区 90% 上限、卡片内滚动、标题栏固定）：主题 / 刷新间隔 / 自启三行 + `Save settings`；Save 只写隔离目录 `%APPDATA%\QuotaTray-Avalonia\settings.json`（字段名与现有 `settings.json` 兼容，便于未来迁移）；**中文 IME 在手工粘贴输入框实测**（必过项）。
- Skills 窗（404×520 + 滚动）：读 Kimi skills 的三个根并展示（只读；可按 `quota-core::skills`/`skills.rs` 规则简化）——若时间紧可列为可选项。
- 主题即时切换：四个窗口随系统切换（Light/Dark `ThemeDictionaries`）。
- WebView2 登录 PoC：用 `Microsoft.Web.WebView2` 在独立宿主窗（Avalonia `NativeControlHost` 嵌 HWND，或独立 Win32/WinForms 宿主；可参考 Slint 的 `--login-host` 子进程思路）加载 `https://platform.deepseek.com/`，复用现有注入钩子/取消导航捕获/同源 Bearer/InPrivate 逻辑（对照 `src-tauri/src/login.rs`）；只证明“能打开 + 能捕获一个候选 + 不发 IPC”，不要求完整集成，不提交真实 token。
- 本地数据清理 helper：**不在本实验范围**（后续产品化再议），文档里注明。

**验收**：设置保存到隔离目录并重启读回；IME 中文输入正常；WebView2 PoC 结论（PASS/FAIL + 证据）；若任一不通过，在 REPORT 记为 No-Go 条件/条件 Go。

### S5 — 结论与交接

- `spike/avalonia/REPORT.md` 汇总：每阶段 PASS/FAIL、证据路径、测量对照表（Tauri / Slint / Avalonia）、已知差异与未验证项、风险。
- 给出建议：**Go**（Avalonia 可作 v2 候选）需 S0–S3 全绿 + S4 的 IME/WebView2 有明确结论；否则 **No-Go / 条件 Go** 写明原因。
- 若 Go：另起一份产品化计划（不在此实施）：后端路线、`%APPDATA%`/互斥量/自启名的身份迁移、版本载体/五处门禁、`release.yml`/`make_release_zip.py`、`--test-*` 探针、清理 helper、单文件/AOT 发布、CI 进 branch protection。
- 推分支 `spike/avalonia-demo`；不开 PR 也可；若开 PR 用 Draft 并说明是实验，不改 `main` 的产品文件。

## 5. 风险与应对（先看这张表）

| 风险 | 何时暴露 | 应对 |
|---|---|---|
| Avalonia 内置 TrayIcon 不暴露右键事件/光标坐标 | S2 spike | fallback：WinForms `NotifyIcon`（`<UseWindowsForms>true</UseWindowsForms>`）或 Win32 `Shell_NotifyIcon`；都不行 → 记为 No-Go 信号 |
| 透明窗口/阴影/DWM 圆角在 DPI 缩放下异常 | S1/S2 | 先做 225% 实测；定位用物理像素（`Screens.Primary.WorkingArea` + scale）；参考 `panel.rs`/Slint `height.rs`；异常就不美化、记录 |
| 中文 IME 输入异常 | S4 | 尽早测；试 Avalonia 11.3.24 或替换输入控件；仍不行 → 条件 Go/No-Go |
| WebView2 宿主/InPrivate 不可行 | S4 | 独立宿主窗或子进程；fallback 仅手工粘贴 token（需 owner 决策）；写清限制 |
| 字体/数字度量导致与 HTML 不完全一致 | S1 | 接受合理差异（层级/颜色/间距/几何一致），禁止为像素对齐牺牲可维护性；记录 known diffs |
| NuGet 下载慢/重定向 | S0 | 已确认可达；失败时检查代理；只在本地设 NuGet 配置，不提交 |
| Avalonia 12 API 与既有 11.x 资料不同 | S1 起 | 以官方文档/模板为准；必要时回退 11.3.24 并把版本决策写 REPORT |
| 自包含体积大/启动慢 | S3 | 对比 framework-dependent、self-contained、trim/AOT；由 owner 决定是否接受 |
| 实验分支长期分叉 | 全程 | 只做 spike；改动仅限允许路径；Go 后另立产品化计划合并 |
| 误用真实凭证/隐私 | 全程 | fixtures/脱敏样例；真实探针输出不入库；不提交 `%APPDATA%` 文件；不打印 token |

## 6. 新对话开场（可直接粘贴）

> 接手 Avalonia 实验：先读 `AGENTS.md`、`PLAN.md` §3/§4、`src/theme.css`、`src/main.ts`、`src/view.ts`、`src-tauri/src/panel.rs`，以及本计划（执行时存到 `spike/avalonia/HANDOFF.md`）。基线 `main` @ `a06147d`；建 worktree `../quota-tray-avalonia`（分支 `spike/avalonia-demo`），按 S0 → S1 → S2 → S3 顺序执行，每阶段把证据写进 `spike/avalonia/REPORT.md` 并提交/推分支；S4 等 owner 明确同意再做；不要动 `main`、`src/`、`src-tauri/`、发布线与版本载体。第一步先跑 S0 并完成 S2 的两个 30 分钟可行性 spike（托盘右键事件、透明窗口/DWM 圆角），结果决定是否继续 S1。

## 7. 完成定义（实验结束时）

- 分支 `spike/avalonia-demo` 已推送到 origin；`spike/avalonia/HANDOFF.md` 与 `spike/avalonia/REPORT.md` 完整；`avalonia/` 可 `dotnet build` 并运行。
- S0–S3 有 PASS/FAIL 记录与证据；S4 有明确结论或写明未做原因；给出 Go/No-Go 建议。
- `main`、`quota-tray-slint` worktree、版本号、CHANGELOG/HANDOFF/PLAN、release workflow 均未被修改。
