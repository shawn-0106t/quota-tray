# PLAN — Avalonia 实验（`spike/avalonia-demo`）

## 执行快照（2027-01-01）

- **分支 / 基线**：`spike/avalonia-demo`，从 `main` @ `a06147d` 切出；独立 worktree `../quota-tray-avalonia`。`main` 与 `../quota-tray-slint` 不改动。
- **当前状态（2027-01-01 23:10）**：S0 PASS、S1 PASS（提交 `886af32`）；S2 两个可行性 spike 均已 PASS/有结论，生产实现进行中；S3 核心库与 196 个单测已就绪待集成；S4 未获 owner 同意，不启动。证据以 `REPORT.md` 为准。
- **环境（实测）**：Windows 11 家庭版 / 10.0.26300；.NET SDK 10.0.405；Avalonia 模板与包 12.2.2；主屏 2880×1800 物理像素、工作区 2880×1692、缩放 225%（系统 DPI 216）；系统当前为浅色主题。
- **常用命令（worktree 根）**：`dotnet build avalonia`、`dotnet run --project avalonia`、`dotnet test avalonia/QuotaTray.Avalonia.Core.Tests`；截图/状态参数由 S1 在 `spike/avalonia/evidence/s1/NOTES.md` 记录。
- **S0 取舍**：模板默认 `net11.0` 与 SDK 不符，按 D2 改为 `net10.0-windows`；移除模板的 `Avalonia.Fonts.Inter` / `WithInterFont()` 以符合无 Web 字体与计划字体链；保留模板内置 `Fluent2Theme`（12.2.2 模板默认的内置 Fluent 主题），并开启 `RestorePackagesWithLockFile`。详见 `REPORT.md`。
- **下一步**：S1 集成与截图验收 → S2 按 spike 结论实现托盘/菜单/单实例/失焦/tab 动效/DPI → S3 接入 Core 与真实 CLI 探针、测量资源；每阶段性提交并推送。

---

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
