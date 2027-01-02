# Avalonia 实验报告（S0–S4 + S12 视觉缺陷修复 + S5 结论）

> 基线：`main` @ `a06147d`（v1.0.13）。实验分支：`spike/avalonia-demo`，worktree `../quota-tray-avalonia`。计划全文见 `HANDOFF.md`。
>
> **2027-01-02 S5 完成（S0–S4 + S12 全部 PASS；最终结论：Go（仅实验））**：S0、S1、S2、S3、S4 为 PASS。S4 功能/高风险面（owner 手工中文 IME 实测通过；WebView2 登录 PoC 通道 PASS，真实账号登录未做、标 UNVERIFIED）之后，owner 肉眼自测发现 2 项视觉缺陷：面板大号数字底部被裁切、设置窗分段选项标签未居中；同日完成修复、视觉回归与两轮独立审查（首轮 Request Changes → 返工 → 复审 Approve），**S12 视觉回归 baseline FAIL → final PASS**，S4 视觉验收结论更新为 PASS。S5 已完成最终汇总、测量对照与结论；**owner 随后明确本版本只做实验、不限制体积和运行内存上限**，S5 结论据此修订为 **Go（仅实验）**，未验证项逐项标注。本报告只记录可复现证据。
>
> 主工作区 `main` 在本轮期间由外部 PR #91 前进到 `2447639`（CodeQL 配置）；本实验分支基于 `a06147d`，未改 `main` 产品文件、版本载体、发布线或 `../quota-tray-slint`。

> **最终结论（S5，2027-01-02）：Go（仅实验；不进入产品化）。** Avalonia 12.2.2 / .NET 10 壳已通过 S0–S4 与 S12 的全部实验验收。owner 明确「这个版本只做实验，我不限制体积和运行内存上限」，因此体积/运行内存/trim/AOT 均作为观测记录，不是本实验的放行门禁；[`PRODUCTIZATION.md`](PRODUCTIZATION.md) 随之暂缓。**本结论不包含产品化批准：不切主线、不发版、不替换正式版**；未验证项仍如实保留。

## 阶段总览

| 阶段 | 结论 | 证据 |
|---|---|---|
| S0 骨架 | **PASS** | 本文件「S0」、`evidence/s0/template-window.webp` |
| S1 面板 POC | **PASS** | 本文件「S1」、`evidence/s1/NOTES.md`、`evidence/s1/*.png` |
| S2 壳行为 | **PASS** | `evidence/s2/tray-interactions.json`、`motion.json`、`*.png`；S2 回归（7 个样例状态高度差 0） |
| S3 真实数据与测量 | **PASS** | `evidence/s3/live-states.json`、`refresh.json`、`resources.json`、`*.png`；Core 196 + App 31 单测 |
| S4 次窗口/高风险面 | **PASS** | `evidence/s4/settings.json`、`skills.json`、`layout-clamp.json`、`theme.json`、`ime-manual.json`、`ime-automation.json`、`login.json`、`login-probe.json`、`windows.json` 与截图（S12 后重生成）；当前 Core 249 + App 46 单测（S4 当时为 249 + 36） |
| S12 视觉缺陷修复（§12） | **PASS** | `evidence/s12/final.json`、`evidence/s12/README.md`、`evidence/s12/final/**` 截图/标注图；面板数字底缘 38/38、mcost 18/18、% 24/24、小字 102/102、分段标签 42/42、all-three 12/12；baseline FAIL → final PASS；窗口/pane 高度不变 |
| S5 结论与交接 | **PASS / Go（仅实验）** | 本文件「S5」、[`PRODUCTIZATION.md`](PRODUCTIZATION.md)（暂缓）、[`evidence/s5/README.md`](evidence/s5/README.md)；S5 复跑 build 0 warning / 0 error、Core 249 + App 46、S12 final PASS；owner 决定本版本只做实验、不限制体积/运行内存 |

---

## S0 — 建立实验骨架（PASS）

- 操作系统：Windows 11 家庭版中文版，10.0.26300（64 位）；主机显示 2880×1800、主屏工作区 2880×1692、225%（`GetDpiForSystem=216`）。第二屏存在（1920×1080 @ (2880,391)），本轮未测跨屏。
- .NET SDK 10.0.405；运行时 `Microsoft.NETCore.App` 10.0.16 / 8.0.34；Avalonia 12.2.2（`Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent2`），模板 `Avalonia.Templates` 12.2.2。
- worktree `../quota-tray-avalonia` + 分支 `spike/avalonia-demo`；`TargetFramework=net10.0-windows`；移除模板 Inter 字体；`RestorePackagesWithLockFile=true`；`.gitignore` 加 C# 产物规则（`bin/`、`obj/`、`TestResults/`、`*.binlog`、`artifacts/`）。
- 首次模板创建默认目标 `net11.0` 报 `NETSDK1045`，按 D2 改为 `net10.0-windows` 后构建通过；S0 构建 0 warning / 0 error。
- 复现：`dotnet new install Avalonia.Templates@12.2.2` → `dotnet new avalonia.app -n QuotaTray.Avalonia -o avalonia` → 调整目标框架 → `dotnet build avalonia`。

## S1 — 面板 POC（PASS；S2 重构后几何回归通过）

- `Themes/Tokens.axaml`（Light/Dark `ThemeDictionaries`，14 个颜色 token + `CardShadow`）、`Themes/Styles.axaml`、`Views/MainWindow.axaml(.cs)`、`KimiPane`、`DeepSeekPane`、`Controls/MeterBar.cs`。
- 424 DIP 宽透明无边框置顶窗；卡片 368 宽、圆角 12、1px hair、`BoxShadow`；`DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND)`；主屏工作区右下锚定；Win32/DPI/DWM/token 对照、17 张真实截图与像素分析见 `evidence/s1/NOTES.md` 与 `evidence/s1/geometry/`。
- S1 实测（旧）：与浏览器参考高度最大差 1.11 DIP；15/15 次锚定 0 误差；token 浅/深各 16/16；阴影/透明/圆角通过像素检查。
- **2027-01-02 S2 回归**：用当前 Debug 构建重跑 7 个浅色样例状态（Kimi managed/wallet/legacy/empty，DeepSeek four/no-key/error），窗口高度与 S1 存档逐一对比 **全部 diff = 0.00 DIP**（old=557.78/591.11/557.78/333.33/600.89/320.89/320.89，new 同值），卡片高度差也为 0。Token 与样式未改语义，仅新增菜单项与 `hint` 换行。

---

## S2 — 壳行为（PASS）

### 实现摘要

- **托盘**：自建 Win32 `Shell_NotifyIconW` 隐藏消息窗（`Platform/TrayIconHost.cs`），监听 `WM_APP+1` 回调：左键 `WM_LBUTTONUP`、右键 `WM_RBUTTONUP`/`WM_CONTEXTMENU`，右键时 `GetCursorPos` 取物理坐标；`TaskbarCreated` 重新 `NIM_ADD`；`NIM_MODIFY` 更新 tooltip；退出时 `NIM_DELETE` + `DestroyIcon` + `DestroyWindow`。未使用 Avalonia 内置 `TrayIcon`（spike 已证明它不暴露右键/光标），未引 WinForms。
- **图标**：引入 `../src-tauri/icons/icon.ico`（`demo/make_icon.py` 从同一 `SHIPPED_BARS`/`RADIUS` 生成的多尺寸 16/20/24/32/48/64/128/256 资源，与 `tray.png` 同源），通过 `LoadImageW` 按 `SM_CXSMICON`/`SM_CYSMICON` 取小图标 HICON；未手画。构建/发布输出到 `Assets/tray.ico`。
- **菜单**：`Views/MenuWindow.axaml(.cs)`，188 DIP 宽、24 DIP 透明留白、卡片 140 DIP、5 行 × 32 DIP；`Open` / `Refresh` / `Exit` 可用，`Settings` / `Skills` 为禁用占位（S4 才实现）；失焦/点外/Esc/选项点击后关闭；`ShowAtCursor` 按 `panel.rs::show_menu` 的公式在光标所在显示器做 DIP 换算、右侧 clamp 与底部上翻（`Platform/ScreenPlacement.cs`）。
- **单实例**：`Program.Main` 在启动 Avalonia 前获取 `Mutex("QuotaTray.Avalonia.SingleInstance")`；第二实例静默返回 0。
- **生命周期**：`AppController` 负责托盘常驻；不设置 `desktop.MainWindow`（否则 Avalonia 会自显），`ShutdownMode=OnExplicitShutdown`；默认启动仅托盘；仅菜单/托盘 `Exit` 真退出；`WM_CLOSE`/Alt+F4 与菜单窗关闭请求都只隐藏。
- **面板**：`MainWindow.axaml` 去掉 `SizeToContent`，窗口高由内容显式测量；`PanesHost` 显式高度 + `ClipToBounds` 放在 `ScrollViewer` 中；外壳 `Shell` 负责 opacity/translate 变换；`Deactivated` 触发失焦隐藏，隐藏动画 170ms 后真正 `Hide()` 并记录 `LastHideUtc`，托盘左键在其后 300ms 内忽略重开。
- **显隐动画**：打开 opacity 0→1 160ms linear、translateY 16→0 220ms `cubic-bezier(.215,.61,.355,1)`；关闭 opacity→0 130ms linear、translateY→12 160ms `cubic-bezier(.55,.055,.675,.19)`，170ms 后隐藏（`Platform/Motion.cs` 实现 cubic-bezier 求解与帧循环）。
- **Tab 动效**：点击后窗口先跳到较高 tab 的高度（对 225% 样例：1255→1352 px，位置 top 473→376、bottom 1728 不动），`PanesHost` 以 grow 200ms `cubic-bezier(0,0,0,1)` / shrink 167ms `cubic-bezier(1,0,1,1)` 动画，两个 pane 167ms 交叉淡入淡出（incoming 用 enter，outgoing 用 exit）；结束后 `SettleTab` 把窗口缩回目标高度并重新测量；连点先 settle 再开新动画；动画中到达的数据暂存，settle 时应用。
- **高度夹取**：`RefreshNaturalLayout` 测量当前 pane 的自然高；固定 chrome（边框+header+footer）在第一次布局时通过把 pane 单元折叠为 0 精确测得并缓存；自然窗高 = chrome + pane + 56；窗口夹到工作区高 − 2×PANEL_GAP（本机 728 DIP），pane 超出时把 `PaneScroller.MaxHeight` 设为 728−56−chrome，header/tab/footer 固定、卡片内滚动；底部右下锚定每次重算。
- **Footer**：Console 打开与 Tauri 相同的 `https://www.kimi.com/code/console?from=kfc_overview_topbar`（`UseShellExecute=true`）；Refresh 触发 S3 探针刷新；Settings 占位；Exit 退出。Footer 按钮加 `Background="Transparent"` 保证整块可点（此前只点中文字/图标才触发，属于本轮修掉的真实缺陷）。
- **调试开关（仅 DEBUG，Release 忽略命令行）**：`--theme system|light|dark`、`--tab kimi|deepseek`、`--source live|sample`、`--kimi managed|wallet|legacy|empty|all-three`、`--deepseek four|no-key|error`、`--show`、`--no-autohide`、`--report <json>`；带任一 `--kimi`/`--deepseek` 样例参数（且未显式 `--source live`）即进入完整样例模式，`--report` 隐含 `--show --no-autohide`。可选 `QUOTA_TRAY_AVALONIA_LOG` 仅 DEBUG 生效，记录生命周期/tooltip（不写 Release，不记录凭据）。

### 验收证据（2027-01-02，全部真实 OS 输入/截图）

| 项 | 结果 | 证据 |
|---|---|---|
| 仅托盘启动 | 主窗 `visible=false`，tray 窗口创建成功；`Shell_NotifyIconGetRect` 可取得图标区域（Windows 11 将其放入溢出面板） | `evidence/s2/tray-interactions.json` `startup`/`tray_icon_rect` |
| 真实托盘左键 | 打开溢出面板→截图定位紫色双条图标→真实鼠标左键：面板出现，954×1255 px，位置 (1962,473)–(2916,1728)，卡片右/下距工作区各 27 px（12 DIP） | 同上 `real_tray_left` |
| 真实托盘右键 + 菜单 | 真实右键后菜单可见，188×220 DIP（423×495 px，225%），位置在光标显示器的有效区内；亮/暗主题截图已保存 | `real_tray_right_light` / `real_tray_right_dark`、`menu-light.png`、`menu-dark.png` |
| 菜单 Open | 点第一行后菜单隐藏、面板显示 | `menu_open` |
| 菜单点外关闭 / Esc / Alt+F4 | 点外关闭菜单；菜单 `Closing` 取消并隐藏；面板 `WM_CLOSE` 隐藏且进程存活 | `outside_click`、`wm_close`；Esc 处理在 `MenuWindow.KeyDown`（未单独脚本断言） |
| 菜单 Exit | 真实点击最后一行：进程退出码 0；tray 图标 `Shell_NotifyIconGetRect` 不再可取得 | `menu_exit`、`dark_exit_code` |
| 失焦自动隐藏 | 真实点击背景使面板失焦：从点击到窗口不可见 0.1802 s（此前一轮 0.1824 s；约 0.18 s，含 170ms 隐藏收尾与轮询） | `blur_auto_hide` |
| 300ms tray guard | 失焦隐藏完成后立即（<300ms）投递托盘左键：保持隐藏；再等待 >300ms 后投递：显示 | `tray_guard` |
| 单实例 | 第二个 `--show` 实例 0.0588 s 内退出、exit code 0；第一个仍存活且未被第二实例显示 | `single_instance` |
| Tab 高度/锚定 | Kimi 954×1255 → DeepSeek 954×1352 → Kimi 954×1255；`grow_heights=[1255,1352]`、`shrink_heights=[1255,1352]`；grow 无 1638/中间窗高；shrink 在采样开始后 185.9 ms 落回 1255；left/bottom 两轮均不变 | `evidence/s2/motion.json`、`tab-motion-initial.png`、`tab-motion-deepseek-final.png`、`tab-motion-kimi-final.png`、`tab-motion-grow-mid.png`、`tab-motion-shrink-mid.png` |
| 工作区夹取 + 内部滚动 | `tall` fixture（18 行）自然窗高 1596.44 DIP，窗口夹到 728 DIP、位置 (1962,90)=期望；pane 自然高 1398.22 DIP，`PaneScroller.MaxHeight=529.78 DIP`、卡片高 672 DIP；真实滚轮后内容区像素变化，top 270px header/tab 与 bottom 120px footer 像素不变 | `evidence/s2/motion.json` `clamp`、`clamped-before.png`、`clamped-scrolled.png` |
| S1 样例回归 | 7 个样例状态窗口/卡片高度与 S1 存档完全一致（diff=0） | 本轮命令输出，见本文件 S1 段 |
| 配置/失败无弹窗 | 未配置/真失败/部分失败/漂移都只改 UI 文案，进程无对话框 | S3 截图与 `live-states.json` |

### S2 已知差异 / 未验证

- 只实测本机 **225% 单主屏**；100%/150%/200%、混合 DPI 多屏、运行时改缩放与 `WM_DPICHANGED` 未测。
- 托盘左/右键是**真实 OS 鼠标事件**（图标在 Win11 溢出面板内），已实跑通过；未测试把图标固定到任务栏后的直接点击（机制同一回调）以及 Explorer 重启后的 `TaskbarCreated` 重加（代码路径存在，未制造 explorer 崩溃验证）。
- 菜单 `Settings` / `Skills` 是禁用占位；S4 才实现真实次窗口；footer `Settings` 同理。
- 面板 `Show` 的 160/220ms 动画已实现并在 `resources.json` 的 `--show` 冷启动里计入总耗时；未单列「失焦后重新显示」的逐帧录屏。Tab 动效有中间帧与窗高采样。
- 未实现 `prefers-reduced-motion`（HTML 版有）；悬停托盘 10s 预取未实现（等 S3 数据源，当前仅启动/手动 Refresh）。
- 仅主屏显示（与 Tauri 版一致），多屏主窗移动不在本实验范围。
- 菜单 `Settings`/`Skills` 禁用时仍显示在菜单里（视觉降透明度），这是计划允许的占位方案。
- 托盘悬停 tooltip 在右键后可能会短暂停留（Windows 自身 tooltip 行为）；截图脚本移开光标后已消除，不视为产品缺陷但记录现象。

---

## S3 — 真实数据接入与资源测量（PASS）

### 实现摘要

- 主 app 增加 `<ProjectReference Include="QuotaTray.Avalonia.Core\QuotaTray.Avalonia.Core.csproj" />`；旧 `Models/QuotaLayout.cs`、`Models/TextFormat.cs` 删除，改用 Core 的 `QuotaLayouts` / `Formats`，避免两份格式化/布局实现漂移。
- `Models/PanelDataFactory.cs`：把 Core 的 `QuotaResult` / `DeepseekResult` 映射为现有 `KimiPanelData` / `DeepSeekPanelData`；使用 `StatusTexts` 的 header/余额/用量/模型/钱包文案、`Formats` 的金额/token/百分比/倒计时/阈值、`QuotaLayouts.Build`。**真实 Kimi 模式隐藏 cache/decode/CLI 块**（探针没有这些字段，不造假数据）；DeepSeek 的 `byModel` 直接按后端预过滤结果渲染，不二次过滤/截断；drift、部分失败、未配置、last-good 均由 Core 规则驱动。
- `AppController`：默认 `QUOTA_TRAY_PROBE_EXE` 指向现有 `QuotaTray.exe` 时，用 `ProbeClient` 并发运行 `--test-fetch` 与 `--test-deepseek`（不传 `--verbose`，只解析 stdout；stderr 丢弃）；启动时一次、footer/菜单 Refresh 再跑；单飞 + queued 刷新；退出取消并杀进程树。探针缺失/失败显示 `Fetch failed`（不回退到样例/内置 fixtures 冒充真实数据）；无凭据显示 `Not configured`。`lastKimi`/`lastDeepSeek`/`lastCurrency` 由 Core `FillMissingFrom` 与 lastCurrency 规则维护。tooltip 更新为 `TrayTooltip.Compose` 三行（含失败后缀），`NIM_MODIFY` 返回成功。
- 新增 `QuotaTray.Avalonia.Tests`（xUnit，30→31 条）覆盖：样例/实时映射（Kimi managed/失败/未配置、DeepSeek 完整/错误/未配置/部分失败/漂移/空月/不二次过滤/币种记忆）、菜单放置公式、三次/贝塞尔动效、DEBUG 参数解析。Core 既有 196 条不动。
- 新增 `spike/avalonia/tools/FixtureProbe`（惰性测试工具，**不是产品代码**）：实现 `--test-fetch` / `--test-deepseek` 的 fixture 输出，支持 `full|not-configured|error|partial|legacy|suspect|tall` 场景与 `QUOTA_FIXTURE_FILES` 文件驱动刷新；供 S3 截图/Refresh 证据使用，不提交 exe/不读真实凭证。

### 数据与状态验证（`evidence/s3/live-states.json`，13 个场景全部 PASS）

| 场景（截图） | 探针/环境 | 结果 |
|---|---|---|
| `full` Kimi/DeepSeek 亮/暗 | FixtureProbe | 5h 31% + Monthly 12% + Extra 钱包 ¥10.00；DeepSeek 余额 ¥45.44、4 模型、低命中率红色、汇总；tooltip `Quota Tray / Kimi 5h 31% · month 12% / DeepSeek ¥45.44`；窗高 382.22（Kimi）/600.89（DeepSeek）DIP |
| `legacy` Kimi | FixtureProbe | Weekly 左 12%、5-hour 右 31%、Extra No data；tooltip `5h 31% · week 12%` |
| `error` 两 provider | FixtureProbe | 红 `Fetch failed`、空占位；tooltip `Kimi -- (fetch failed)` / `DeepSeek -- (fetch failed)` |
| `partial` DeepSeek | FixtureProbe | 余额 ¥45.44 仍为 Available；用量错误行 `Usage token expired — sign in again to sync`；header 红 `Fetch failed`；tooltip `DeepSeek ¥45.44 (fetch failed)` |
| `suspect` DeepSeek | FixtureProbe | 漂移提示完整换行（两行）且中性色；余额与更新时间正常 |
| `not-configured` 两 provider | FixtureProbe / 真实 Tauri 探针隔离环境 | `Not configured`；DeepSeek 余额 `--`、`API key not set`、`Usage token not configured`；tooltip `Kimi -- / DeepSeek --`；真实探针在临时 `KIMI_CODE_HOME`/`APPDATA`/`LOCALAPPDATA`/`QUOTA_TRAY_APP_DATA_DIR` 且移除 `DEEPSEEK_*` 环境变量下运行，只产生无凭据状态 |
| `tall` DeepSeek | FixtureProbe | 18 行触发窗高夹取与内部滚动（见 S2 表） |
| Refresh 全量→部分失败 | FixtureProbe 文件模式 | footer 真实点击 Refresh 后窗高 600.89→320.89 DIP、右下锚点不变、tooltip 增加 ` (fetch failed)` |

> 说明：真实 Tauri 探针只用于隔离后的「无凭据」端到端路径，**没有**用真实账号凭证跑过有数据状态；有数据布局由惰性 FixtureProbe 驱动并在报告/文件名中标注，输出不入库、不含真实 token/账号信息。`full` 场景的数字来自手写样例/既有脱敏 UI demo 值。

### 测试（本轮最终）

```text
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests  -> 196 passed, 0 failed
dotnet test avalonia/QuotaTray.Avalonia.Tests       ->  31 passed, 0 failed
dotnet build avalonia                              -> 0 warning / 0 error (Debug)
```

FixtureProbe 构建：`dotnet build spike/avalonia/tools/FixtureProbe`（0 warning / 0 error）。

### 资源测量（`evidence/s3/resources.json`）

测量脚本：`evidence/s3/tools/measure_resources.py`（要求先按脚本头部的 publish 命令生成产物）。内存口径沿用 Slint 实验的 `spike/avalonia/tools/measure-memory.ps1`：`Win32_PerfFormattedData_PerfProc_Process.WorkingSetPrivate`（即任务管理器「内存（专用工作集）」口径）；应用始终 1 个进程。

> 体积单位说明：`measure_resources.py` 用 `1,048,576` 字节折算，虽然 JSON 字段名写作 `*_mb`，S3 的 payload 数值实际是 **MiB**；S4 的 `evidence/s4/publish-size.json` 用十进制 **MB**（`1,000,000` 字节）。本节与 S5.3、S4「体积影响」表已按各自来源标注单位，跨 S3/S4 的增量统一按同一口径换算后再比较。

| 指标 | 实测 | 说明 |
|---|---|---|
| Release（framework-dependent）冷启动 → 托盘图标就绪 | **中位 0.698 s**（0.686–0.768，n=5） | `Popen` 到轮询 `EnumWindows`+`Shell_NotifyIconGetRect` 成功（2ms 间隔），启动带 FixtureProbe 的 live 模式 |
| Debug `--show` 冷启动 → 面板完整显示 | **中位 1.343 s**（1.329–1.354，n=5） | Debug 构建，`--show --no-autohide`，起点到日志 `Panel show complete`（220ms 显隐动画结束）；含 Debug 启动开销与诊断支持，不是 Release 数字 |
| 托盘常驻（面板未打开）私有工作集 | **43.2 MB**（43.2–43.3，n=3） | Release fw，隐藏 6s 后；同轮 working set 约 106 MB |
| 面板打开后私有工作集 | **108.4 MB**（107.9–108.6，n=3） | 真实托盘点击打开后 4s；同轮 working set 约 186–187 MB |
| 自包含单文件（一次测量） | 隐藏 43.4 MB / 打开 108.5 MB | `sc-single`，同 Scripts 口径单次 |
| trim 单文件（一次测量） | 隐藏 42.8 MB / 打开 107.9 MB | `sc-trim`，单次 |
| 发布体积：framework-dependent（fw） | **27.65 MiB** payload（35 文件；exe 0.16 MiB）；带 PDB 共 127.81 MiB（PDB 100.16 MiB） | 需目标机有 .NET 10 运行时；`artifacts/publish/fw` |
| 发布体积：self-contained single-file（sc-single） | **97.67 MiB** payload（exe 79.69 MiB + `libSkiaSharp.dll` 11.09 + `av_libglesv2.dll` 5.14 + `libHarfBuzzSharp.dll` 1.73 + icon 0.01）；带 PDB 共 197.83 MiB | `PublishSingleFile` 下 native Skia/HarfBuzz/ANGLE 仍是独立文件；`artifacts/publish/sc-single` |
| 发布体积：self-contained single-file + trim（sc-trim） | **37.55 MiB** payload（exe 19.57 MiB + 同一组 native 17.96 MiB + icon）；带 PDB 共 137.71 MiB | `PublishTrimmed=true -p:TrimMode=partial` 构建成功；带 IL2026 警告（`MainWindow.WriteReport` 的反射式 JSON，只在 DEBUG `--report` 用到）；`artifacts/publish/sc-trim` |
| 产物运行冒烟 | fw / sc-single / sc-trim 三者均真实托盘左键开面板、菜单 Exit 退出，exit code 0 | `tray_click_panel.py` 循环；见本轮记录 |

对照（来自 Slint 分支既有报告，不是本轮重测；原记录单位 MB，未统一）：Tauri 发布 exe 约 7.2 MB、常驻 10 进程 147–205 MB；Slint 发布约 25.0 MB、1 进程，空闲 81–82 MB、面板画过约 122 MB。

**测量脚本/复现命令**（在 worktree 根）：

```powershell
dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 --self-contained false -o artifacts/publish/fw
dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o artifacts/publish/sc-single
dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true -p:TrimMode=partial -o artifacts/publish/sc-trim
dotnet build avalonia
dotnet build spike/avalonia/tools/FixtureProbe
PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/measure_resources.py
```

> 体积统计均区分 `.pdb`：发布目录里出现的 100.16 MB PDB 不应随产品分发；`payload` 一栏是去掉 PDB 后的实际分发文件。本轮未做单文件压缩/裁剪的稳定性保证；trim 构建的 IL2026 说明生产化前必须处理（把 `WriteReport` 的 JSON 序列化改为源生成或移出 Release 编译）。
>
> **锁文件副作用**：`dotnet publish -r win-x64` 会让 NuGet 按 RID 改写 `avalonia/packages.lock.json`（并给 Core 锁文件加入 RID 段；trim 还会临时加入 `Microsoft.NET.ILLink.Tasks`）。本轮实验结束时已把两份锁文件还原到正常 `dotnet restore` 状态（`dotnet restore --locked-mode` 通过）；复跑 publish 后如要提交，先 `git restore avalonia/packages.lock.json avalonia/QuotaTray.Avalonia.Core/packages.lock.json`，不要把 RID/ILLink 改写带进正常构建的锁文件。`-p:RestorePackagesWithLockFile=false` 不能与已存在的锁文件同时使用（NU1005）。

### S3 初步判断（仅就体积/内存/启动）

- **内存：正收益；启动：有实测但无基线对照**。Release 0.70 s 到托盘图标就绪（Tauri/Slint 启动未测，不能据此判定快慢）；常驻 43 MB、打开面板 109 MB，明显低于 Tauri 的 147–205 MB/10 进程，与 Slint 的 81–122 MB/1 进程相比也略低；单进程，无 WebView2。
- **体积：当时判断为负收益/需决策（后由 owner 定为仅实验、不设体积/内存上限，见 S5.6）**。framework-dependent 27.65 MiB 但要求用户有 .NET 10 运行时（与 Tauri 7.2 MB 单 exe 的部署形态不同）；自包含单文件未裁剪 97.67 MiB，裁剪后 37.55 MiB，仍重于 Tauri 7.2 MB 和 Slint 约 25 MB。trim 版本能运行，但带 IL2026 警告，不能据此直接当作可发布产物。AOT 未尝试。
- 因此 S3 作为**实验**通过（接入正确、状态覆盖、测量完整）；当时把体积列为 Go 条件项，但 2027-01-02 owner 明确本版本只做实验、不限制体积和运行内存上限后，体积已转为实验观测记录而非门禁（见 S5.1/S5.6）。

### S3 已知差异 / 未验证

- 未用真实账号凭证跑有数据的 live 探针；只跑无凭据真实路径 + FixtureProbe 有数据路径（前者证明真实 exe/隔离语义，后者证明布局/映射）。真实凭据下的字段/数值仍需用户手工用 `QUOTA_TRAY_PROBE_EXE` 指向已构建的 `QuotaTray.exe` 验证；输出不落库。
- 真实探针调用是启动一次 + 手动 Refresh，**没有定时轮询**、没有退避重试、没有 CLI 版本/App 更新检查、没有 Kimi cache/decode/CLI local usage 扫描（探针不含）；这些属于后续产品化或 S4/S5 范围。
- 没有实现设置窗/技能窗/WebView2 登录；因此 S3 没有真实验证「自启动」「设置持久化」「清数据」等；S4 才做。
- 自包含/trim 发布只做了单次打开面板+Exit 的冒烟与一次内存采样；trim 未做完整回归或警告清理，AOT 未尝试。
- 托盘 tooltip 只校验了 log 与 `NIM_MODIFY` 返回 true，未对悬浮视觉做像素截图。
- 深色主题是强制参数截图；系统运行时主题切换（跟随系统变更）未在 S3 重测。

---

## S4 — 次窗口与高风险面（PASS；视觉缺陷已由 S12 修复复核）

> 2027-01-02：owner 明确要求继续 S4。设置窗、Skills 窗、运行时主题切换、中文 IME 手工实测与 WebView2 登录 PoC 全部完成；本地数据清理 helper 按计划不在实验范围。

### 实现摘要

- **Core**：`QuotaTray.Avalonia.Core/SettingsStore.cs`（`ExperimentSettings`：Theme / RefreshMinutes / AutoStart / ActiveTab，与 Tauri `settings.json` 同 PascalCase 字段；normalize 规则照 `settings.rs`；隔离目录 `%APPDATA%\QuotaTray-Avalonia`，`QUOTA_TRAY_AVALONIA_STATE_DIR` 供测试覆盖；原子写 temp+rename、失败清理 temp）；`SkillsScanner.cs`（移植 `skills.rs`：三根 `~/.kimi-code/skills`、`~/.agents/skills`、`~/.kimi-code/plugins/managed/<plugin>/skills`，`KIMI_CODE_HOME` 覆盖，前 4 KiB frontmatter、BOM/GBK lossy、排序）；`LoginCapture.cs`（`quotatray://capture` URI 解析、nonce 与 20 字符候选判定）。
- **主题**：`Platform/ThemeController.cs` 每 700 ms 读 `HKCU\...\Personalize\AppsUseLightTheme`（与 `theme_watch.rs` 同口径：0=dark，缺省/其他=light），更新 `Application.RequestedThemeVariant`。`--theme light|dark` 仍是 DEBUG 的强制 pin；未传 `--theme` 时读回保存的 Theme；`--theme system` 跟随系统。四窗全部走 `DynamicResource` + `ThemeDictionaries`，运行时切换即时生效；Settings 保存后立即应用新主题。
- **设置窗**（`Views/SettingsWindow.axaml(.cs)`）：404 宽；28 DIP 透明留白、卡片 348（12 圆角 / 1px hair / BoxShadow 完整画在 28 留白内，不加会裁掉阴影的 `ClipToBounds`）、DWM `DWMWCP_DONOTROUND`；标题栏固定 + 滚动 pane + 固定 Save 底栏。自然窗高 = 测得自然卡片高 + 56 + 1（1 为物理像素取整余量），夹到 `max(120, 工作区高×0.9)`（`--settings-max-height` 仅 DEBUG 用于验收滚动）；首开与高度变化时按主屏工作区居中，同高重开保留拖动后的位置（标题栏 `BeginMoveDrag`）。三行设置：Theme（System/Light/Dark）、Refresh interval（1/5/10/30 min，向上取整）、Auto-start（只存隔离 settings，**不写 HKCU Run**）；另有 local-only 的 IME 测试输入框与 DeepSeek sign-in PoC 入口。Theme/Refresh interval 分段格 `Focusable=True`，支持方向键/Home/End/Space/Enter；IME 测试框的 DEBUG 日志只记录 `length / nonAscii / sha256_8`，**不记录原文**。Save 写隔离目录后收起窗口；写失败则显示红字 `Could not save settings. Nothing was changed.`、自动滚到底部、窗口不关且目标文件不被破坏。**`ActiveTab` 在真实切换面板 tab 时即落盘（只改 ActiveTab，其余偏好不动，对应 `set_active_tab`），启动未传 `--tab` 时读回；Settings 的 Save 不覆写 ActiveTab，DEBUG `--tab` 覆盖值不会写回。**
- **Skills 窗**（`Views/SkillsWindow.axaml(.cs)`）：404×520 固定、首次居中后保留拖动位置、DWM 禁圆角；标题栏固定 + summary（`N skills` / `No skills found` / `Loading…` / `Failed to load skills`）+ `Refresh` + 可滚动列表。懒加载（首次打开才扫描）并缓存；`Refresh` 重扫，扫描期间的多次点击合并为一次 pending refresh；按 source 分组大写标题，行两行截断 + tooltip，无描述显示 `(no description)`；所有外部文本只进 `TextBlock`，只读不写任何 Kimi 配置。
- **窗口接线**：`MenuWindow` 的 Settings / Skills 启用（真实托盘右键菜单）；面板页脚 Settings 启用；`AppController` 持有 Settings/Skills/Theme/stateDir 并统一调度。子窗打开期间 `MainWindow.SetChildWindowOpen(true)` 抑制面板失焦隐藏；关闭 Settings 后 150 ms 判定「面板可见且未获焦点」则 `HidePanel()`（`panel.rs::collapse_after_settings_close`）；关闭 Skills 不触发该判定（与 Tauri 一致）；`--no-autohide` 下该判定短路（任何自动隐藏路径都不执行）。子窗的关闭按钮、`WM_CLOSE`/Alt+F4 只隐藏；`Settings` 关闭按钮与 `WM_CLOSE` 都会走同一隐藏/知晓路径；应用 Exit 时才真正关闭。`--open settings,skills,login,menu`（DEBUG，逗号分隔）与 `--settings-max-height` 仅 DEBUG 生效；`--login-host` 在单实例互斥之前分派。
- **WebView2 登录 PoC**：`avalonia/LoginHost.cs` 作为短命子进程（`--login-host [--probe --report <json>] [--parent-pid <pid>]`）运行；WinForms 原生窗口（`DeepSeek sign-in`，900×680 DIP、最小 640×480、居中、TopMost、原生标题栏）。`Microsoft.Web.WebView2` **1.0.4129.50**；独立 profile（`QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR` 或 `%LOCALAPPDATA%\QuotaTray-Avalonia\WebView2`，绝不使用正式版的 `com.shawnqi.quotatray`）；`CreateCoreWebView2ControllerOptions().IsInPrivateModeEnabled = true` 并用 `Profile.IsInPrivateModeEnabled` 运行期读回。导航前 `AddScriptToExecuteOnDocumentCreatedAsync(LoginHook.HookJs)` 注入（移植 `login.rs`：文档/发送方 origin 门、只认同源 `Authorization: Bearer`、三种 HeadersInit 形状、fetch/XHR/localStorage 兜底、usage 请求形状上报；每窗口随机 nonce）。`NavigationStarting` 取消所有 `quotatray:` 导航，仅处理带本窗口 nonce 的 `probe`/`token`/`request`，<20 字符的 token 忽略；**不保存、不验证、不记录任何 token**。probe 另发一次不带 probe 标记的同源 usage 请求（测试 `x-app-version: poc-probe-version`）以验证 `kind=request` 的形状上报（host 只记录标志/版本串，不持久化、不学习）。不注册任何 host object、不订阅 `WebMessageReceived`、不设 WebResourceRequested；`NewWindowRequested` 一律取消。设置窗 `Open sign-in window…` 以 `--login-host --parent-pid <主进程 pid>` 拉起子进程（一次一个）；父进程退出后子进程约 1 s 内关闭（exit 3）。csproj/Directory.Build.targets 增加 `UseWindowsForms=true`、WebView2 包，并在解析程序集前丢弃未使用的 `Microsoft.Web.WebView2.Wpf` 引用（否则 app 与测试项目都会触发 WindowsBase 5.0 vs 4.0 的 MSB3277；该 target 放在 `avalonia/Directory.Build.targets`，测试项目也 0 warning）。

### 验收证据（2027-01-02，真实 UI / 注册表 / 子进程）

| 项 | 结果 | 证据 |
|---|---|---|
| 设置窗几何 | 窗口 404×675.11 DIP（225% 下 909×1519 px；naturalCard=618、+56+1）；居中偏差 0.5/0.5 px；`DwmGetWindowAttribute(33)` 读回 1（DONOTROUND）；**28 DIP 留白内可见卡片阴影**（左侧留白亮度 121.3→127.3，深色 109.4→127.3；backdrop 角像素纯色断言通过） | `evidence/s4/settings.json`、`settings-light.png` |
| 设置保存 / 重启回读 | 真实点击 Dark、10 min、Auto-start、Save → 隔离 `settings.json` = `{Theme:dark, RefreshMinutes:10, AutoStart:true, ActiveTab:kimi}`；窗口 0.03 s 内隐藏；**保存后同进程面板立即由浅转深（median luma 250→24）**；真实 `%APPDATA%\QuotaTray\settings.json` 与 HKCU Run `QuotaTray` 前后 hash/值不变；不带 `--theme` 重启 → 启动即 dark、回填 dark/10/true、几何不变 | `settings.json` save/restartReadback；`settings-selected.png`、`settings-restarted-dark.png` |
| 保存失败 | `settings.json` 为目录时 Save 失败：日志 `SaveSettings failed`、窗口保持打开、目录未被替换；红字提示可见（自动滚到底部） | `settings-save-failed.png`、`settings.json` failedSave |
| ActiveTab 兼容 | 真实点击 DeepSeek tab → 立即写 `settings.json`（只改 `ActiveTab=deepseek`，Theme/Refresh/AutoStart 保持默认）；无 `--tab` 重启 → 初始 tab DeepSeek；随后以 DEBUG `--tab kimi` 启动并 Save → `ActiveTab` 仍为 `deepseek`（强制值不回写） | `settings.json` activeTabRoundTrip |
| 设置窗夹取 / 滚动 | `--settings-max-height 300`：窗口 404×300 DIP（log：naturalCard=618、maxWindow=300、height=300、clamped=True）；滚轮后标题带与 Save 底栏像素不变、中部变化 | `layout-clamp.json`、`settings-clamped-top.png` |
| Skills 窗 | 404×520 DIP 居中（偏差 0.5/0 px）、DWM=1；**阴影留白亮度 121.3→127.3，backdrop 角像素纯色断言通过**；三根夹具 15 条按 Agents / Kimi Code / Plugin: demo-plugin 分组；滚轮后标题+摘要带像素不变、列表变化；Refresh 后新增 16 条；空根 `No skills found` 同几何 | `skills.json`、`skills-light.png`、`skills-refreshed.png`、`skills-empty.png` |
| 运行时主题切换 | 真实改 `HKCU\...\Personalize\AppsUseLightTheme` + 广播 `WM_SETTINGCHANGE`：settings+panel 250→24、skills 250→24→250、menu 250→24（median luma）；全部非裁切窗图通过 backdrop 纯色角像素断言（skills 三张不再有桌面文字泄漏；menu 图按卡片裁切、不含留白角）；日志 `Theme effective=light/dark configured=system forced=-`；原值恢复并读回（`restoredAppsUseLightTheme`） | `theme.json`、`theme-{light,dark}-{settings,panel,skills,menu}.png` |
| 菜单 / 页脚 / 焦点 | 页脚 Settings 打开后 panel 仍可见；子窗打开时点外部 panel 不隐藏；关闭 Settings 后 `Panel collapsed after settings close` 且 panel 隐藏；真实托盘右键菜单 Settings/Skills 行可点并打开对应窗、菜单关闭；Settings `WM_CLOSE` 隐藏且进程存活；Skills 关闭按钮隐藏且进程存活；Skills 真实渲染 15 条；`--no-autohide` 下关闭 Settings 后面板仍可见且无 collapse 日志 | `windows.json` |
| 中文 IME（手工，必过） | owner 用真实中文输入法在设置窗 Input test (IME) 实测并确认：候选窗、选词上屏、退格删除、Esc 取消全部正常；**证据等级**：owner 自述确认 + 修复前 DEBUG 明文日志（提交了 `是什么`、`里的快结束了附近的邻居` 11→0 逐字退格、组合拼音 `pinyin`）；无候选窗/手工态截图或录屏，日志本身不能独立区分 Esc 取消与退格；补录尝试未获得输入（窗口已超时关闭）。**修复后日志已脱敏为 length/nonAscii/sha256_8**；`ime-entered.png` 是自动化预检截图，不是手工态 | `ime-manual.json`、`ime-manual-log.txt`、owner 确认「已实测：全部正常」 |
| 文本输入自动化预检 | `KEYEVENTF_UNICODE` 提交 `中文输入测试：你好，世界！`（13 字）+ 2 次 Backspace → `…你好，世`（11 字）；DEBUG 日志只出现 `ImeBox length=13 nonAscii=True sha256_8=acfb2372` / `length=11 ... 668a6001`，断言原文不在日志；Save 后 `settings.json` 不含该文本 | `ime-automation.json`、`ime-entered.png`、`ime-after-delete.png` |
| WebView2 打开 | 交互 host 真实加载 platform.deepseek.com：HTTP 200、InPrivate=True、客户端 2025×1530 px（225% = 900×680 DIP）；`WM_CLOSE` 退出码 0 | `login.json` interactive、`login-host.png` |
| WebView2 捕获通道 | `--login-host --probe`：PASS；InPrivate=true、hookInjected=true、probeCaptureReceived=true、probeTokenCaptured=true（fake probe token 35 字，otherCandidates=0）、forgedNonceDropped=1、hostObjectsCount=0、**usageRequestShapeSeen=true、usageRequestAppVersion=`poc-probe-version`**（第二次不带 probe 标记的同源 usage fetch）、error=null；约 3.3 s | `login-probe.json`、`login.json` probe |
| WebView2 无 IPC / 无泄漏 | 运行期观察：页面侧 bridge probe `hasWebViewBridge=true` 但 `hostObjects=0`；伪造 nonce 的 `quotatray://capture` 被取消且不处理；报告与日志均不含 probe token 值；请求形状只记录标志/测试版本串。源码不变量（非运行期测量）：`tokenPersistenceImplemented=false`、`webMessageReceivedSubscribed=false`、`webResourceRequestedSubscribed=false`（`LoginHost` 中无此类代码，报告 note 已注明） | `login-probe.json`、`verify_login.py` 断言 |
| host 生命周期 | 设置页按钮拉起独立 `--login-host` 子进程（pid 不同）；host 关闭后主程序存活（0.06 s 后窗口消失）；`--parent-pid` 父进程被杀 → host exit 3 + 日志 `parent exited, closing` | `login.json` appButton/parentWatch |

### 测试（S4 当时；S12 后 App 测试为 46）

```text
dotnet build avalonia                              -> 0 warning / 0 error
dotnet build avalonia/QuotaTray.Avalonia.Tests -t:Rebuild -> 0 warning / 0 error
dotnet build avalonia/QuotaTray.Avalonia.csproj -c Release -> 0 warning / 0 error
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests -> 249 passed (196 + SettingsStore 35 + Skills 7 + LoginCapture 11)
dotnet test avalonia/QuotaTray.Avalonia.Tests      ->  36 passed (S4 时 31 + AppOptions 5；S12 新增 10 项后共 46)
dotnet restore <app|Core|Tests|Core.Tests> --locked-mode -> all pass
```

S4 证据脚本（S4 当时均 exit 0，S12 后重跑仍全部 PASS；详见 `spike/avalonia/evidence/s4/tools/`）：`verify_settings.py`、`verify_skills.py`、`verify_layout_clamp.py`、`verify_theme.py`、`verify_ime_automation.py`、`verify_login.py`、`verify_windows.py`（辅助：`capture_ime_manual.py`，需 owner 在线手工输入）。
S2/S3 回归复跑：`verify_motion.py`、`verify_tray.py`、`verify_live.py` 均 exit 0；复跑产生的 s2/s3 证据已 `git restore` 回原历史文件，S4 的菜单启用变化不覆盖 S2 历史截图。

### 已知差异 / 未验证

- **真实账号登录未做**：WebView2 通道用注入 hook 的 probe 与同源假 Bearer fetch 证明（能打开、能捕获候选、伪造 nonce 被丢弃、无 host object）；没有人工在控制台登录并捕获真实 token。真实登录闭环标 **UNVERIFIED**，需要 owner 用真实账号手动验证；PoC 不保存、不验证、不落盘 token。
- **中文 IME 证据等级**：owner 用真实中文输入法手工实测并确认候选窗/上屏/退格/Esc 正常（必过项按 owner 确认记为 PASS）；可归档证据是 owner 自述确认 + 修复前 DEBUG 明文日志（`ime-manual-log.txt`），**没有候选窗/手工态截图或录屏**；日志只能证明提交了中文与逐字退格、组合拼音出现后被清空，不能独立区分 Esc 取消与退格。修复后日志已脱敏（只记 length/nonAscii/sha256_8）；补录尝试（`capture_ime_manual.py`）等待 240 s 未获得输入而超时，因为窗口在 owner 回应前已自动关闭。若需更严格的独立复核，应在 owner 在场时重跑补录脚本获取手工态截图。组合期间 pinyin 文本会显示在 TextBox 中（Avalonia 内联组合）；未覆盖其它输入法与其它 DPI。
- Settings 的 Refresh interval 只持久化与回填；实验没有周期轮询器（S3 仅启动一次 + 手动 Refresh），因此该值不驱动轮询。Auto-start 同理只存在隔离 settings.json。
- 当前 225% 单屏下设置窗自然高 675 DIP 略低于 90% 上限 676.8 DIP；卡片内滚动/夹取用 `--settings-max-height 300` 的同一分支验证，未在更矮工作区实机复测。标题栏拖动与同高重开保留位置已实现（`BeginMoveDrag`），未做自动化拖动测试。
- Theme/Refresh 分段控件的键盘操作（方向键/Home/End/Space/Enter + focus 样式）已实现，但未做自动化键盘测试；`--no-autohide` 下关闭 Settings 不再触发收起（`verify_windows.py` 已覆盖）。
- WebView2 PoC 限制：不隐藏设置窗（Tauri 的 `hide_settings_soon` 未复刻）、不验证/保存/刷新/清除凭据、`NewWindowRequested` 被拒绝（控制台外链弹窗打不开）、设置窗按钮不受 Release/Debug 限制（`--login-host` 是真实模式）。InPrivate 由运行期 `Profile.IsInPrivateModeEnabled=true` + 独立 profile 目录证明，未额外做跨启动 localStorage 清理验证。
- 添加 `UseWindowsForms` + `Microsoft.Web.WebView2` 对发布体积/trim 的影响：见下方「S4 体积影响」；**trim 路径被 WinForms 阻断**。S5 曾把它列为发布形态评估项；owner 随后明确本版本只做实验、不限制体积和运行内存上限（见 S5.6），因此不再要求拆分登录宿主或恢复 trim/AOT。
- 多 DPI/多屏、TaskbarCreated 实机等 S2 遗留项仍未扩大验证范围。

### S4 体积影响（2027-01-02 实测，`evidence/s4/publish-size.json`）

为验证 `UseWindowsForms=true` + `Microsoft.Web.WebView2 1.0.4129.50` 的代价，按 S3 的同一组 publish 命令重测（publish 前备份锁文件、结束后拷回；产物在 gitignored `artifacts/publish/s4-*`）：

| 形态 | S3（无 WebView2/WinForms） | S4（当前） | 变化 / 备注；统一按 **MiB**（括号为十进制 MB） |
|---|---|---|---|
| framework-dependent（fw）payload | 27.65 MiB / 35 文件 | **29.39 MiB（30.82 MB）/ 41 文件** | **+1.74 MiB（+1.83 MB）**；`runtimeconfig.json` 依赖从仅 `Microsoft.NETCore.App` 变为 **`Microsoft.NETCore.App` + `Microsoft.WindowsDesktop.App`**（需要 .NET Desktop Runtime 10，而非仅 .NET Runtime） |
| self-contained single-file（sc-single） | 97.67 MiB | **140.02 MiB（146.82 MB）**（exe 126.99 MB + native Skia/HarfBuzz/ANGLE 18.84 MB 等） | **+42.35 MiB（+44.41 MB）**：WinForms/WindowsDesktop 被整体打进单文件 |
| self-contained trim（sc-trim） | 37.55 MiB（带 IL2026） | **发布失败：NETSDK1175「启用剪裁时，不支持或不推荐使用 Windows 窗体」** | S4 新阻断：主程序内使用 WinForms 后无法沿用 S3 的 trim 路线 |

> 单位更正：S3 的 JSON/脚本用 MiB，S4 的 `publish-size.json` 用十进制 MB；此前 S4 文档中的 `+3.17 MB` / `+49.15 MB` 是两种单位直接相减的错误。现按同一单位换算为 **+1.74 MiB（+1.83 MB）** / **+42.35 MiB（+44.41 MB）**；S3 仅保存两位小数的 MiB 显示值，差值按显示值计算（S4 原始字节为 fw 30,819,278 B、sc-single 146,820,721 B；若用未舍入的原始字节差，fw 约 1.745 MiB）。文件数口径一致（均不含 PDB）。方向不变，增量幅度以这里为准。

结论：S4 的 PoC 实现让体积/部署条件明显变差（尤其 trim 路线被阻断）。产品化若走 Go，应把登录宿主拆出主壳（独立小 exe/组件或纯 Win32 宿主）再决定发布形态；这是 S5 的重要输入，不影响 S4 作为可行性的 PASS。

### 独立审查（S4，2027-01-02）

- 按 owner 选择委派只读 subagent `s4-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review`，证伪导向）。首轮结论 **Request Changes**：Critical 0 / High 0 / **Medium 2** / Low 6 / Nit 1；审查期间只读、未改文件。首轮原文（英文/中文混排略）：① Medium 新窗卡片 `ClipToBounds` 裁掉阴影；② Medium `ActiveTab` 不随 tab 切换落盘且 DEBUG `--tab` 被 Save 回写；③ Low 测试项目构建 MSB3277；④ Low `--no-autohide` 被关闭 Settings 后的收起逻辑绕过；⑤ Low theme 证据的 skills 截图留白泄漏桌面内容；⑥ Low 登录证据把源码不变量当测量、`usageRequestShapeSeen` 未被覆盖；⑦ Low 手工 IME 证据缺独立录制；⑧ Low IME 测试框原文写 DEBUG 日志；⑨ Nit 分段控件不支持键盘。
- 处理（全部核实后修复）：M-01 移除两窗 Card 的 `ClipToBounds` 并在脚本断言阴影留白亮度梯度（浅 121.3→127.3、深 109.4→127.3）；M-02 `MainWindow.TabChanged` → `AppController.OnTabChanged` 只落盘 `ActiveTab`，`SaveSettings` 保留已持久化的 `ActiveTab`，`--tab` 强制值不回写，`verify_settings.py` 改为真实点击 DeepSeek tab 验证；L-01 把丢弃 WebView2 WPF 引用的 target 移到 `avalonia/Directory.Build.targets`，app 与 Tests rebuild 均 0 warning；L-02 `CollapsePanelAfterSettingsCloseAsync` 在 `DisableAutoHide` 时短路，`verify_windows.py` 新增 no-autohide 用例；L-03 capture 前把 backdrop 提到 topmost 且目标窗在其上、截后恢复，并断言留白角像素为 backdrop 色（0x7A8088 ±14），重生成全部主题截图；L-04 报告字段改为 `tokenPersistenceImplemented` / `webMessageReceivedSubscribed` / `webResourceRequestedSubscribed` 并注明是源码不变量，probe 增加第二次不带 probe 标记的同源 usage 请求，`usageRequestShapeSeen=true`、`usageRequestAppVersion=poc-probe-version`，且列为 PASS 条件；L-05 证据等级在 `ime-manual.json`/本报告明确降级为「owner 自述确认 + 日志，无独立录制」，补录脚本已提供但本次因窗口超时未取得输入，候选窗/Esc 依赖 owner 确认；L-06 IME 日志改为 `length/nonAscii/sha256_8` 且 UI 明示 never paste real credentials，`verify_ime_automation.py` 断言原文未入日志；N-01 分段格 Focusable + 方向键/Home/End/Space/Enter + focus 样式（未自动化）。
- 首轮审查同时指出：`--login-host`/WinForms 让 fw 运行时依赖新增 `Microsoft.WindowsDesktop.App`、trim 失败、发布体积需重测——已在「S4 体积影响」实测并记录。
- **复审（修复后，只读）**：`s4-reviewer` 第二轮结论 **Approve**：首轮 9 项全部 Closed，无 Critical/High/Medium 回归；另提出 N-1 Low（`SwitchTab` 等高中断分支漏发 `TabChanged`，该分支下 ActiveTab 不落盘）、N-2 Nit（probe 等待循环与超时文案未包含 `_usageRequestSeen`，存在理论竞态）、N-3 Nit（HANDOFF 占位/状态与 REPORT「全部截图」措辞）。已修复 N-1（等高分枝补发 `TabChanged`）、N-2（等待与超时判定含 usage 标志并写入错误文本）、N-3（措辞改为「非裁切窗图」；提交后替换哈希并确认 worktree 干净）。修复后主审复跑：Build(Debug/Release/Tests rebuild) 0 warning、Core 249 + App 36、S4 七个脚本全部 PASS、S2/S3 回归 exit 0（其中 `verify_tray.py` 有一次启动时 `Shell_NotifyIconGetRect` 尚未就绪的既有脚本时序 flake，立即重跑 PASS；未改 S2 脚本）。

### Owner 肉眼补充验收（2027-01-02，记录时待修；已由下节 S12 修复）

> Owner 在自己测试过程中肉眼发现，主审已核对源码与截图并记录到 `HANDOFF.md` §12；S4 功能/高风险面仍为 PASS，但视觉验收需修复后复核，S5 之前处理。
>
> 后续（2027-01-02）：以下两项已由 S12 修复并经视觉回归与两轮独立审查复核 PASS，详见下节「S12 — 视觉缺陷修复与复核」；本段原文保留作缺陷记录。

1. **面板大号数字底部被裁切**：`evidence/s4/theme-light-panel.png`（及 `theme-*` 系列）里 “31 %” / “12 %” 等 `TextBlock.num` 数字底部像被水平切平（“3”/“2” 的底部弧线/overshoot 缺一截）；疑似 `Styles.axaml` 的 `num` / `num-placeholder` 照抄 CSS `line-height:1.05` 设了 `LineHeight=31.5`（FontSize 30），Avalonia/Skia 可能按行高/布局框裁剪字形 ink，而 Chromium 不会。`num-unit`、DeepSeek 余额（同 `num`）等也需检查。建议去掉/增大 `LineHeight` 或留出 padding 后对比截图，并重跑高度回归（pane 自然高可能变化）。
2. **设置窗分段选项标签未居中**：`evidence/s4/settings-light.png` 的 Theme / Refresh interval 文字靠左；根因是 `SettingsWindow.axaml` 的 7 个 `TextBlock.seg-item` 没写居中，`Styles.axaml` 的 `seg-item` 也无 alignment setter，而面板 tab 明确写了 `HorizontalAlignment="Center" VerticalAlignment="Center"`。修法：给设置窗分段文字（或统一样式）加水平/垂直居中，重截浅/深主题并对照 Tauri 参考。
3. **与 Tauri 一致的边界**：与 Tauri（WebView2/Chromium HTML/CSS）**逐像素完全一致**不是合理目标（排版引擎、字体 shaping/hinting/抗锯齿、`line-height` 语义、flex、`-webkit-line-clamp`、滚动条样式均不同，像素差异会长期存在；S1 已记录 ±1–2 DIP 容差）；但结构/几何/token/层级一致、肉眼无缺陷是可达到的。上述两项是**实现缺陷**而非引擎不可能，需在 S5 前修复，并把「肉眼视觉验收清单」（数字底缘、分段/按钮居中、行高与截断、滚动条、深浅主题对照）补进证据。

## S12 — 视觉缺陷修复与复核（2027-01-02，PASS）

> 背景：owner 肉眼自测发现 `HANDOFF.md` §12 的两项 S4 视觉缺陷。本轮用智能体团队协作完成修复、视觉回归、独立只读审查与返工；未改 `main`、版本载体、发布线或 `src/`、`src-tauri/` 产品代码。

### 根因与修改

- **面板大号数字底部裁切**：`Themes/Styles.axaml` 的 `TextBlock.num` 照 CSS `line-height: 1.05` 设了 `LineHeight=31.5`（FontSize=30）。最小实验实测 Segoe UI 30px 的自然行盒为 39.944 DIP；Avalonia 12.2.2 的首行 baseline 固定在盒顶 +32.37 DIP，与 LineHeight 无关，因此 31.5 DIP 盒的底部在 baseline 上方约 0.87 DIP。Avalonia/Skia 将字形 ink 裁在布局盒底部，225% 下切掉数字底部 2–3 px（如 “3” 的底弧、“1” 的竖干与 “%” 底缘）。
  - `.num` 改为**纯字体样式**：FontSize 30 / SemiBold / LetterSpacing -0.3 / Foreground，不设 Margin 或 LineHeight；
  - 新增 `TextBlock.num-big`（`LineHeight=40` + `Margin="0,0,0,-8.5"`），30 DIP 读数显式使用 `num num-big`：Kimi 主卡值（`KimiPane.BuildPrimaryCard`）、`CacheWeekValue`、`CacheTodayValue`、DeepSeek `BalanceTotal`；行占位仍为 31.5 DIP，后续内容与窗口高度不变；
  - `TextBlock.num-placeholder` 保留 40 DIP 行盒，由 `KimiPane.BuildQuota` 把占位符底 margin 由 11 调为 `11 − 8.5 = 2.5` DIP，保持 CSS 10/11 内边距与 52.5 DIP 行高；
  - 16 DIP 次卡 Weekly 数字只用 `.num` + 本地 `LineHeight=19.2`、无 margin 补偿。首轮独立审查发现的 H-1 回归（补偿若留在共享 `.num`，会把该值行盒压到 11.11 DIP 并与进度条相撞）经返工隔离；新增 `NumericTextStyleTests`（6 项）守卫。
- **设置窗分段标签未居中**：`Views/SettingsWindow.axaml` 的 7 个 `TextBlock.seg-item`（System/Light/Dark、1/5/10/30 min）显式加 `HorizontalAlignment="Center" VerticalAlignment="Center"`，与面板 tab 写法一致；未改分段高度/内边距/焦点/键盘/点击逻辑。
- **复审返工（H-2 及 all-three 样例）**：首轮独立审查还确认 `QuotaHost` 为无 RowDefinitions 的 Grid；live managed 响应同时带 `limit_7d` 与 `limit_month_total` 时（`KimiQuotaParserTests` 已支持的路径），Weekly 次卡会与 5-hour/Monthly 主卡重叠。返工将 `QuotaHost` 改为垂直 `StackPanel`，新增惰性样例 `KimiSampleState.AllThree` / `--kimi all-three`（Weekly 73% + 5-Hour 31% + Monthly 12%），并补 `KimiPaneLayoutTests`、`SampleDataTests`、`AppOptionsTests` 等测试。三窗口实测：窗口高 608.0 DIP（= managed 557.78 + 次卡 50.222），主卡行高 104.889、次卡 50.222、两行无重叠；16 DIP `73` 值盒高 19.556 DIP、值盒底→进度条 7.111 DIP。App 测试由 36 增至 46（新增 10 项）。

### 验证与证据（最终轮，`evidence/s12/final.json`，verdict=PASS）

| 项 | 结果 | 证据 |
|---|---|---|
| 构建 / 单测 | `dotnet build avalonia -t:Rebuild` 0 warning / 0 error（强制重建，DLL 晚于全部最终源码）；Core **249 passed** + App **46 passed**（36 原有 + 10 新增），0 failed | `evidence/s12/README.md` §3 |
| 大号数字底缘 | 修复前基线 14 个 30 DIP 圆底目标 0 PASS / 14 FAIL；最终 **38/38 PASS**（26 个原目标 + all-three 新增 12 个）；`bottomMassRatio` 0.712–0.917 → **0.278–0.504**（≤0.68），`opaqueRunRatio` 0.404–0.489 → **0.060–0.204**（≤0.32），`bottomSolidity` 0.864–0.958 → **0.250–0.625**（≤0.80），ink 高 46–47 → 49–50 px；阈值未放宽 | `evidence/s12/baseline.json`、`final.json`、`baseline/**`、`final/**`；`tools/verify_s12_visual.py` |
| 健康对照 / 自检 | mcost 18/18、`%` 单位 24/24、右侧小字 102/102 均 PASS；FreeType 现场渲染自检 17/17（30 DIP 0.004–0.005、15 DIP 0.138–0.186、16 DIP “3” 0.484） | `final.json` `panelGlyphs.controls/unitControls/smallTextControls/fontReference` |
| 设置窗分段标签 | 基线 4 图×7 标签 28/28 FAIL（dx −84.00…−39.81 px）；最终 6 图×7 标签 **42/42 PASS**，dx **−0.94…+1.00 px**（容差 ±2.5）、相对同 descender 对照的 dy 偏差 **0.00…+0.50 px**（±2.0）、topOffset −9.50/−8.50 px（参照 −9.50±2.0）；选中覆盖 required=True、complete=True、missing=[]（新增 Light+1 min、Light+30 min 选中态真实点击截图） | `final.json` `segLabels.summary/selectionCoverage`；`final/settings-*.png` |
| all-three 两行与 16 DIP 次卡 | **12/12 PASS**（浅/深各 6 项）：窗口 608.0 DIP；主卡 notes 底→次卡发丝线 clear gap **14.222 DIP**（≥4.0），无重叠；16 DIP `73` 的 `3` 底缘通过硬切口判据；`73` ink 底→次卡 bar 顶 **9.333 DIP**（≥6.0；探针值盒底→bar 7.111 DIP）；次卡 bar 4.0 DIP、填充 0.7298；次卡高 50.0 DIP（探针 50.222±1.0） | `final.json` `allThree`；`final/panel-kimi-allthree-{light,dark}.png` |
| 高度/几何回归 | 7 个样例状态窗口高度与 S1/S2 记录一致（Kimi 557.78/591.11/557.78/333.33；DeepSeek 600.89/320.89/320.89 DIP）；S4 设置窗 naturalCard 618.00、window 675.00 DIP、clamp 300.00 均不变 | `evidence/s12/README.md` §3；`evidence/s4/settings.json`、`layout-clamp.json` |
| S4 复测 | 七个脚本全部 PASS（`verify_settings`、`verify_skills`、`verify_layout_clamp`、`verify_theme`、`verify_ime_automation`、`verify_login`、`verify_windows`）；`evidence/s4` 的 8 个 JSON verdict=PASS，17 个 tracked 证据文件重生成（12 PNG + 5 JSON；JSON diff 仅时间戳/耗时/PID） | `evidence/s4/**`、`evidence/s12/README.md` §3 |
| S2/S3 回归 | `verify_tray.py`、`verify_motion.py`、`verify_live.py` 全部 exit 0；运行后 S2/S3 历史证据已 `git restore` 还原，无改动混入 | `evidence/s2/**`、`evidence/s3/**` 未改 |
| 可复现性 | 独立审查在当前构建上重新捕获 6 张 panel + 2 张选中态设置图，sha256 与存档逐一相同；`final.json` 14 个 `images[].sha256` 与实际文件 14/14 MATCH；`annotatedCrops` 36/36（final）、16/16（baseline）均存在 | 审查记录；`final.json`、`capture-panels.json`、`capture-settings-selected.json` |

### 独立审查（S12，2027-01-02）

- 审查员 `s12-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，effort=max，加载 `code-review`，证伪导向）；两轮均只读，未改 tracked 文件。首轮结论 **Request Changes**：Critical 0 / High 2（H-1 本轮引入 `.num` 负 margin 泄漏使 16 DIP 次卡数字盒 19.56→11.11 DIP 并与 bar 相撞；H-2 既有 `QuotaHost` 无 RowDefinitions 使三窗口次卡与主卡重叠且 live managed 可达）/ Medium 1（M-1 视觉回归与单测未覆盖其它 `.num` 使用点/状态，证据部分只在 gitignored `.shots`）/ Low 3（L-1 `annotatedCrops` 路径与真实文件不一致；L-2 Light/1min/30min 无选中态证据；L-3 判据对约 1 px 裁切不敏感、单测硬编码 Segoe UI 度量）/ Nit 1。
- 处理：H-1 把补偿移到 `.num-big`（见上）；H-2 改 `QuotaHost` 为 StackPanel 并新增 all-three 样例/布局证据；M-1 增补 all-three 覆盖、选中态截图与 10 个测试（placeholder/wallet/legacy/no-key 等仍由 gitignored 探针与 S3 回归覆盖，标为残余）；L-1 修 `annotatedCrops` 为真实路径并加存在性断言；L-2 新增 2 张选中态截图；L-3 在 `evidence/s12/README.md` 明示灵敏度与字体度量限制；另修正 README 对照统计、JSON FreeType 注释与负向对照措辞。
- **复审结论 Approve**：H-1/H-2/L-1/L-2 全部 Closed；M-1 残余、L-3/N-1 作为有记录残余接受；无 Critical/High/Medium 新问题。剩余 Low/Nit：`README` 对照统计（已修）、JSON FreeType 注释（已修）、负向对照措辞（已修）、`--report` 的 `options.kimi` 对 all-three 输出 `allthree`（无连字符，仅 DEBUG 调试字段，已记录）、静态单测依赖源码树（已记录）。阈值未放宽，旧有 26 个数字目标/18 mcost/16 `%`/68 小字/28 标签的测量前后 0 diff，FIX2 仅新增检查。

### 已知限制 / 残余

- 视觉判据按 225% + Segoe UI Semibold 标定，能稳定检出 2–3 px 的切平；约 1 px 的轻微裁切可能漏检；换字体/DPI 需重标定。布局测试也使用 Segoe UI 度量常量（自然行高 39.944 DIP 等），不是跨字体证明。
- tracked S12 视觉样本覆盖 managed、DeepSeek four、all-three 与 6 张设置截图；placeholder/empty、wallet/legacy、DeepSeek no-key/error 的逐像素验证在 gitignored 的 `.shots/s12-num2/` 探针与 S3/S4 回归中完成，未纳入 tracked manifest（标为残余）。
- all-three 负向对照（旧样式）基于审查探针几何，不是旧二进制重拍；all-three 样例本身在本轮新增。真实 live 账号未截图；三窗口 live 路径与样例共用 `QuotaLayouts.Build → BuildQuota → StackPanel`。
- 首轮 FIX1 复测中 `verify_settings.py` 曾出现一次 ActiveTab 点击时序 flake（未改脚本/坐标原样重跑 PASS）；FIX2 最终轮七个脚本一次全部 PASS。既有 `verify_tray.py` 启动时序 flake 本轮未复现。
- `--kimi all-three` 的 DEBUG `--report` 字段 `options.kimi` 仍输出 `allthree`（仅调试字段；未改 `MainWindow.WriteReport`）。真实账号登录 UNVERIFIED、IME 独立录制缺失、多 DPI/多屏未实测、S4 体积/trim 结果已在 S5.4/S5.5 逐项记录；owner 2027-01-02 明确本版本只做实验、不限制体积和运行内存上限后，这些不再作为实验门禁（见下节）。

## S5 — 结论与交接（2027-01-02，PASS）

### S5.1 最终结论

**结论：Go（仅实验；不进入产品化）。**

- **实验范围可行**：Avalonia 12.2.2 / .NET 10 在目标 Windows 11 机器上完成了 S0–S4 的全部实验验收与 S12 视觉返修，面板/托盘/动效/夹取、设置与 Skills 次窗、运行时主题、中文 IME 手工实测、WebView2 登录通道 PoC 都有可复现证据；S3 构建（无 WinForms/WebView2）的常驻内存、冷启动、进程数已记录。结论仅限实验：Avalonia 壳在本机目标场景下可运行、可验证，值得继续做实验。
- **owner 口径（2027-01-02）**：owner 明确「这个版本只做实验，我不限制体积和运行内存上限」。因此，S4 的 fw/sc-single 体积、sc-trim 失败、AOT 未尝试等均作为技术观测保留，**不再作为本实验的放行条件、失败条件或待决事项**；本实验也不为发布形态拆分登录宿主。
- **不进入产品化/不切发布线**：真实账号登录、真实凭据 live 数据、周期轮询、身份迁移、多 DPI/多屏、IME 独立录制、清理 helper 与发布/CI 工程仍是未完成/未验证事实，**本报告不把它们转成当前待办或阻断项**；[`PRODUCTIZATION.md`](PRODUCTIZATION.md) 随 owner 的「只做实验」决定暂缓、仅归档，不启动 P0/P1–P4。**本结论不批准切主线、发版或替换正式版。**

实验计划成功标准逐项核对：

| 计划标准 | 结论 | 依据 |
|---|---|---|
| S0–S3 全部通过并有可复现证据 | **满足** | S0 骨架真实出窗；S1 几何/token/状态矩阵；S2 托盘/动效/夹取/单实例真实 OS 证据；S3 探针、fixture 状态、单测、启动/内存/体积实测；证据索引见文末 |
| S4 中文 IME 有明确结论 | **满足（证据等级见 S4）** | owner 用真实中文输入法实测：候选窗、选词上屏、退格、Esc 正常；归档证据为 owner 自述 + 修复前日志，无独立候选窗/手工态录屏；修复后日志已脱敏 |
| S4 WebView2 登录宿主有明确结论 | **PoC 满足；真实登录未验证** | InPrivate 打开控制台、注入 hook、合成 probe 捕获、伪造 nonce 丢弃、无 host object、请求形状上报均 PASS；未走真实账号登录，也未实现校验/保存/清除凭据。S4 验收只要求 PoC 通道，因此 PoC 记 PASS，真实登录记 UNVERIFIED |
| 给出 Go / No-Go / 条件 Go 建议 | **Go（仅实验）** | 本文件 S5；owner 2027-01-02 明确本版本只做实验、不限制体积和运行内存上限，故不定产品化路线；产品化计划已暂缓 |

> 口径提醒：S4 的 WebView2 验收是「能打开 + 能捕获一个候选 + 不发 IPC」的可行性 PoC，不是登录功能验收；本报告不会把它写成「真实登录已通过」。

### S5.2 阶段与验收总表

| 阶段 | 结果 | 关键证据与边界 |
|---|---|---|
| S0 建立骨架 | **PASS** | 独立 worktree/分支、Avalonia 12.2.2、`net10.0-windows`、锁文件、真实出窗；`evidence/s0/` |
| S1 面板 POC | **PASS** | 424 宽透明无边框窗、368 卡片/12 圆角/阴影/DWM 禁圆角、右下锚定、浅/深 token 与状态矩阵、17 张截图；`evidence/s1/`；仅主屏 225% |
| S2 壳行为 | **PASS** | 自建 Win32 托盘（真实左/右键）、188 DIP 菜单、单实例、失焦隐藏 + 300ms guard、WM_CLOSE 只隐藏、tab 动效、夹取滚动；`evidence/s2/`；100/150/200% DPI、多屏、TaskbarCreated 实机未测 |
| S3 真实数据与测量 | **PASS** | `--test-fetch`/`--test-deepseek` 探针、fixture 状态映射、失败/未配置/last-good/漂移文案、真实 tooltip、资源测量；`evidence/s3/`；真实凭据有数据状态未测，无周期轮询 |
| S4 次窗口与高风险面 | **PASS**（视觉缺陷后由 S12 修复复核） | 设置窗/隔离 settings 持久化/保存失败、Skills 窗、四窗运行时主题、IME 手工实测、WebView2 登录 PoC、菜单/页脚接线；`evidence/s4/`；真实登录 UNVERIFIED |
| S12 视觉缺陷修复 | **PASS** | `.num-big` 隔离补偿、`QuotaHost` StackPanel、all-three 样例、设置标签居中；视觉回归 baseline FAIL → final PASS（数字 38/38、标签 42/42、all-three 12/12），两轮独立审查 Approve；`evidence/s12/` |
| S5 结论与交接 | **PASS / Go（仅实验）** | 本文件、`HANDOFF.md`、[`PRODUCTIZATION.md`](PRODUCTIZATION.md)（暂缓）、[`evidence/s5/README.md`](evidence/s5/README.md)；S5 只改文档，复跑 build 0 warning / 0 error、Core 249 + App 46、S12 final PASS；owner 决定只做实验、不限制体积/运行内存 |

### S5.3 三方测量对照（Tauri / Slint / Avalonia）

> 口径：三列来自不同分支、不同日期与不同版本，不是同一时段的受控基准；Tauri/Slint 的数字沿用 Slint 实验线 2026-11-21 的实测，不在本轮重测，启动时间两线均未测。Avalonia 的内存/冷启动只有 **S3 构建**（无 WinForms/WebView2）的实测，S4 当前构建没有复测；体积区分 S3/S4。这里只能读数量级与方向，不能把差额当作当前版本的精确回归。体积单位：Avalonia 统一用 MiB（S4 JSON 原始为十进制 MB，括注）；Tauri/Slint 沿用原记录数值，原单位未统一。

| 指标 | Tauri（Slint 对照基线，1.0.4） | Slint（2026-11-21 记录） | Avalonia（2027-01-02；内存/启动=S3 构建，体积=S3/S4） |
|---|---|---|---|
| 壳/发布形态 | 1 个便携 exe，主壳依赖 WebView2；托盘常驻约 10 进程 | 1 个 exe（Skia 原生库编入）；登录宿主仍是独立 WebView2 子进程 | 主壳 1 进程、无 WebView2；登录 PoC 另起 `--login-host` WinForms + WebView2 子进程 |
| 发布体积（Avalonia 统一 MiB，括注十进制 MB） | 约 **7.2 MB** 单 exe（原记录） | 约 **25.0 MB** 单 exe（原记录） | **S4 当前**：fw **29.39 MiB（30.82 MB）/ 41 文件**（需 .NET 10 Desktop Runtime）；sc-single **140.02 MiB（146.82 MB）**；**sc-trim 失败（NETSDK1175）**。**S3 无登录宿主**：fw 27.65 MiB、sc-single 97.67 MiB、sc-trim 37.55 MiB（带 IL2026）；S3→S4 增量 fw +1.74 MiB、sc-single +42.35 MiB |
| 常驻内存（空闲、面板未打开；S3 构建） | **147–205 MB** 私有工作集；10 进程中约 9 个是 WebView2 | **81–82 MB** 私有工作集；1 进程 | **43.2 MB** 私有工作集；稳定态 1 进程（n=3）；S3 fw（无 WinForms/WebView2），live + FixtureProbe，子进程退出后测量 |
| 内存（面板打开后；S3 构建） | 未单列（同轮空闲区间 147–205 MB） | **约 122 MB** 私有工作集；1 进程 | **108.4 MB** 私有工作集（107.9–108.6，n=3）；稳定态 1 进程；同为 S3 fw 构建 |
| 冷启动（S3 构建） | 未测 | 未测 | S3 Release fw（live + FixtureProbe）到托盘图标就绪 **0.698 s** 中位（0.686–0.768，n=5）；Debug `--show` 到面板完整显示 1.343 s 中位（仅 Debug，不作跨线对比）。**S4 当前构建未复测** |
| 登录宿主 | 主进程内 WebView2 登录窗 | 独立 `--login-host` 子进程；真实 token 已闭环（该线记录） | 独立 `--login-host` 子进程，仅 PoC 通道：InPrivate/注入/取消导航捕获 PASS；真实登录 UNVERIFIED；主壳不需 WinForms，但 PoC 代码把 WinForms 带进了当前主项目 |

**判读**：

- **内存观测（S3 构建）**：常驻 43.2 MB、打开面板 108.4 MB，数值上低于 Tauri 的 147–205 MB 与 Slint 的 81–82 MB；owner 未设运行内存上限，本项仅作记录，不构成放行条件。冷启动只有 Avalonia 在 S3 构建上有数据（0.698 s 到托盘就绪），Tauri/Slint 未测，不能宣称更快；**S4 当前构建没有复测内存/启动**，不能把 S3 数字当成 S4 当前态。
- **体积/发布形态观测（非门禁）**：S4 当前 fw 29.39 MiB（30.82 MB）、sc-single 140.02 MiB（146.82 MB）、sc-trim 因 WinForms 触发 NETSDK1175 失败；S3 无登录宿主时 fw 27.65 MiB、sc-single 97.67 MiB、sc-trim 37.55 MiB（带 IL2026）。其中 S4 这组是带登录 PoC 的实测；**owner 不限制体积和运行内存，本版本只做实验**，因此不将其判为失败或要求拆分宿主、trim、AOT；若未来另行考虑产品化，再作为约束重新评估。
- **进程数口径**：Avalonia 的 1 进程指稳定态；live 模式启动/刷新时会短暂拉起 `QuotaTray.exe --test-*` 探针子进程，内存采样在探针退出后。仅作当前实验口径记录。

### S5.4 已知差异、未验证项与残余（观测记录；当前仅实验，非发布门禁）

| 类别 | 截至 S5 的现状 | 影响 / 处置 |
|---|---|---|
| 真实账号登录与凭据生命周期 | WebView2 只用注入 hook 的 probe + 假 token 验证了通道；没有人工登录，未实现校验、DPAPI 保存、迁移、清除、endpoint 学习、Refresh 后的登录态联动 | 真实登录 UNVERIFIED；当前仅实验结论不要求它通过，也不据此宣称登录可用；若后续继续实验或考虑产品化，再按安全合同补完整闭环 |
| 真实凭据下的 live 数据 | S3 只对真实 Tauri 探针跑了隔离后的无凭据路径；有数据的 Kimi/DeepSeek 状态由 FixtureProbe / fixtures 驱动 | 真实字段、真实数值、真实网络失败尚未在 Avalonia 壳上验收；当前仅实验结论不要求它通过（不以它作为通过条件）；若继续实验，可后续用真实账号跑一轮并脱敏归档 |
| 后端重复实现（S5 复核发现） | Core 从 S3 起已有一份 C# raw payload 解析：`KimiQuotaParser.cs`（526 行，解析 Kimi `/coding/v1/usages`）与 `DeepSeekParser.cs`（803 行，解析 DeepSeek balance/usage/today/drift），合计 1,329 行、59 个解析测试；目前只有测试引用，live 路径为 `ProbeClient → ProbeJson`，raw parser 未接入。凭据、网络、轮询、缓存、登录、清理、更新等仍在 Rust | 不能把现状描述为「只移植了格式/布局」；这是已存在的第二份业务实现。当前仅实验结论不因此阻断，但若继续数据层实验或未来产品化，需要先决定删除还是纳入对等验证/接线，不能长期双事实源 |
| 运行行为 | 只有启动一次 + 手动 Refresh；Refresh interval 仅持久化，不驱动轮询；无失败退避、30 s 重试、last-good 的周期路径、hover 预取、CLI 本地 cache/decode/CLI 版本检查、App 自更新检查 | 实验范围所限，不当作 S1–S4 失败；当前仅实验结论不以长期运行/轮询为条件；若继续实验或未来产品化，再按 Tauri 合同补齐并用测试证明 |
| 身份、自启与清理 | 实验互斥量 `QuotaTray.Avalonia.SingleInstance`、状态目录 `%APPDATA%\QuotaTray-Avalonia`；Auto-start 只写隔离 settings，不写 HKCU Run；本地数据清理 helper 明确不在范围 | 不能直接替换正式版：本版本仅实验，不写正式身份/自启，也不动真实数据；若未来切换，另需身份/数据迁移、自启修复/共存与 v2 清理 helper |
| DPI 与多屏 | 仅主屏 **225%** 完整实测；100/150/200%、混合 DPI 多屏、运行时缩放未测；TaskbarCreated 仅代码路径 | S2 验收边界；当前实验仅记录此限界；若继续实验，再补 100/150/200% 与多屏人工/自动检查 |
| 中文 IME | owner 手工确认候选窗/上屏/退格/Esc 正常；归档是 owner 自述 + 修复前明文日志，无独立候选窗/手工态录屏；修复后日志已脱敏（`length/nonAscii/sha256_8`） | 必过项按 owner 确认记 PASS，但证据等级有限；若继续实验可补独立录制或截图，不阻塞仅实验结论 |
| WebView2 PoC 限制 | 未隐藏设置窗；拒绝所有 `NewWindowRequested` 弹窗；不验证/保存/清除 token；独立 profile 只证明本次 InPrivate 标志，未做跨启动存储检查；冷 profile 首次启动耗时未系统测（Slint 线记录过最高 175 s） | PoC 边界已记录；当前仅实验，不要求拆分宿主或补全登录；若继续登录实验或未来产品化，再补全流程、超时/取消与冷启动预算 |
| 视觉与回归证据 | 与 Tauri 不是逐像素一致（Skia vs Chromium 字体 shaping/抗锯齿，允许 ±1–2 DIP）；S12 判据按 225% + Segoe UI 标定，约 1 px 裁切可能漏检；placeholder/empty/wallet/legacy/no-key/error 逐像素不在 tracked manifest；真实 live 账号未截图；`--report` 对 all-three 输出 `options.kimi=allthree` 属 DEBUG Nit | 视觉「无肉眼缺陷、结构/几何/token 一致」已达标；当前仅实验结论接受此限界；若换字体/DPI 或未来产品化再重标定，不承诺像素级复刻 |
| 构建/测量口径 | S3 内存/启动来自无 WinForms/WebView2 的 S3 fw 构建（live + FixtureProbe，子进程退出后）；S4 当前构建只测 publish 体积，未复测内存/启动 | 不能把 S3 的 43.2/108.4 MB、0.698 s 归给 S4 当前态；owner 未设体积/内存上限，本项仅记录测量口径；若继续发布形态实验再重测 |
| 其他交互/验证 | 分段控件键盘操作已实现未自动化；设置/技能标题栏拖动已实现未自动化；浮动开关的保存失败/重启回读已有脚本；关闭 Settings 后收起面板已验证；`--no-autohide` 已验证。另有：S2 菜单 Esc 与任务栏固定图标直接点击未单独自动化；托盘 tooltip 仅校验日志/`NIM_MODIFY`，未做悬浮视觉像素截图；`prefers-reduced-motion` 未实现；all-three 负向对照基于探针几何/旧样式模拟，不是旧二进制重拍 | 不阻塞仅实验结论；如继续实验或未来产品化再按现有自动化补足，不把人工未测写成已验证 |
| 构建产物验证 | S3 自包含/trim 发布只做一次打开面板 + Exit 冒烟与一次内存采样；trim 未做完整回归；S3 trim 带 IL2026；**AOT 未尝试** | 当前仅实验，体积/trim/AOT 均非门禁，仅记录技术事实；若未来产品化再评估 |
| 发布与 CI | 未加 `.github/workflows/ci-avalonia.yml`（计划可选），未在 GitHub runner 跑过 Avalonia；版本载体/五处门禁、`release.yml`、`make_release_zip.py`、`--test-*`、runtime smoke 仍只服务 Tauri | 实验不触碰发布线；本版本仅实验，不作发布候选；若未来切 v2，再完成 P4 发布工程与 branch protection |

### S5.5 风险与应对（产品化参考；当前不设门禁）

> owner 2027-01-02 已明确本版本只做实验、不限制体积和运行内存上限；下表是未来若考虑产品化时的风险清单与备选应对，**不是当前实验的通过条件或待办**。

| # | 风险 | 证据 / 触发点 | 应对与门禁 |
|---|---|---|---|
| R1 | 发布形态/trim 路线风险（仅未来产品化时） | S4 `publish-size.json`（十进制 MB）：fw 30.82 MB = 29.39 MiB 需 WindowsDesktop 运行时、sc-single 146.82 MB = 140.02 MiB、sc-trim NETSDK1175；S3 trim 为 37.55 MiB | 当前仅实验且 owner 不设上限，不阻断、不启动拆分；若未来产品化：先拆登录宿主/改纯 Win32 宿主，复测三种 publish，并评估 AOT；过不了则保持 Tauri / 条件 No-Go |
| R2 | 真实登录与安全语义未验证 | S4 只证明 probe 通道；真实账号 UNVERIFIED；校验/保存/清除未实现 | 当前仅实验，不阻断结论；若继续登录实验或未来产品化：按 T24–T32 实现完整登录（InPrivate、同源 Bearer、verify-before-save、Clear 必赢、DPAPI/shared、绝不记 token），并做真实账号手工闭环 + 可复现证据 |
| R3 | 后端路线选错、两份实现漂移 | Core 已有 C# 移植的 raw payload parsers（1,329 行、59 个测试，未接入 live）；Tauri 后端约 1.5 万行 Rust；Slint 线已有 `quota-core` 抽取但快照较旧、main 上没有 | 当前仅实验，不阻断结论；若继续数据层实验或未来产品化：先决定删除未接线的 C# raw parsers 或纳入对等验证/接线，再做后端路线 spike（共享 Rust core 的进程内/FFI 或 helper 对照），禁止双事实源 |
| R4 | 两个应用争同一账号/身份与数据 | 实验使用独立互斥量/目录；真实 `%APPDATA%\QuotaTray`、`shared`、HKCU Run 不应被实验写入 | 当前仅实验，不写正式身份/自启；若未来产品化：立身份迁移方案——旧 Tauri 先退出、一次性导入 settings、保留 `shared` 凭据、自启值重写、回滚路径；实现前不在真实用户目录试验 |
| R5 | 现场覆盖不足导致风险 | 仅 225% 主屏、IME 无独立录制、无真实账号数据、TaskbarCreated 未实机 | 当前仅实验记录限界，不阻断结论；若继续现场实验或未来 beta：补 100/150/200%/多屏与 IME 独立证据，以隔离/测试账号先跑 |
| R6 | 主分支继续前进导致实验分叉 | 实验基线 `a06147d`，main 已到 `2447639`（CodeQL 配置）且仍会变 | 若继续实验/未来产品化：先对齐 main 行为/契约与 traps；只保留一个后端事实源；切 v2 前评估回归 |
| R7 | 视觉回归只对特定字体/DPI 标定 | S12 判据对约 1 px 裁切可能漏检；字体/DPI 改变需重标定 | 当前仅实验记录限界；若换字体/DPI 或未来产品化再重标定，保留 `evidence/s12` 可复现回归，不宣称跨字体/DPI 已证明 |
| R8 | 发布/更新/清理 helper 工程缺失 | 未做 CI workflow、版本载体、release、自更新、清理 helper、`--test-*` | 当前仅实验，不触碰发布线；若未来产品化：P4 逐项落地并纳入 branch protection/门禁；清理 helper 必须遵守 T43 的隔离/单写者/冗余安全约束 |

### S5.6 Owner 决定与后续可选事项（2027-01-02 更新）

- **owner 决定（2027-01-02）**：「这个版本只做实验，我不限制体积和运行内存上限。」
- **对 S5 的生效**：
  - 结论由先前的「条件 Go」修订为 **Go（仅实验）**。它只确认 Avalonia 壳在本实验范围内可行，不进入产品化，也不做发布形态绑定。
  - 体积、运行内存、启动、trim、AOT 保留为观测数据：不是本实验的通过/失败条件，也不要求为它们拆分登录宿主、补测 trim 或补做 AOT（除非后续某个实验明确需要）。
  - [`PRODUCTIZATION.md`](PRODUCTIZATION.md) 暂缓、仅归档；原 S5.6 的四个产品化决策点不再待决，不启动 P0/P1–P4；不改 `main`、版本载体、`release.yml` 或发布资产。
  - 真实登录、真实账号 live 数据、周期轮询、多 DPI/多屏、IME 独立录制、清理 helper、raw parser 处置等仍是未完成/未验证事实，**不阻断本次「仅实验」结论**。
- **若继续做实验，可选方向（由 owner 下次按需指定，不自动启动）**：
  1. 真实 DeepSeek 账号登录闭环实验（InPrivate 捕获 → 校验 → 保存 → Refresh → Clear；仍不提交真实 token）。
  2. 真实账号数据与轮询/失败退避实验，补齐长期运行与真实凭据路径。
  3. 多 DPI/多屏与 TaskbarCreated 等现场实验；IME 独立录制补证。
  4. 如继续接触数据层，先处置 Core 已有未接线的 C# raw parser（删除或纳入对等验证/接线），避免双解析实现漂移。

### S5.7 验证与独立复核

- S5 不改运行时代码；收尾时在最终代码状态（前序 HEAD `7faefd8`）上复跑：`dotnet build avalonia` **0 warning / 0 error**；Core 测试 **249 passed**；App 测试 **46 passed**；四个项目 `dotnet restore --locked-mode` 全部通过。
- S12 证据离线复验（输出到 gitignored `.shots/s5/`，未覆盖 tracked 证据）：final `verdict=PASS`（38/38 数字目标、42/42 标签、12/12 all-three、36 张标注图），baseline 仍 `verdict=FAIL`（14/14 数字 FAIL、28/28 标签 FAIL）；复验脚本见 [`evidence/s5/README.md`](evidence/s5/README.md)。
- 范围核对：`a06147d..HEAD` 的变更仅落在 `avalonia/**`、`spike/avalonia/**` 与 `.gitignore`；`main`、`../quota-tray-slint`、版本载体、`release.yml`、issue 模板均未改动。
- 独立只读复核：由 `s5-reviewer` 完成，首轮 **Request Changes**（1 High + 3 Medium + 5 Low + 1 Nit）已逐条核对并修复，复审 **Approve**；完整记录见 S5.8。
- owner 决定后仅修订文档口径（结论改为 Go（仅实验）、撤销体积/内存/trim/AOT 门禁、暂缓产品化计划），不改变运行时代码、已验证结果或原始测量数据。
- owner 决定后的修订经 `s5-reviewer` 独立只读复审 **Approve**；4 条非阻塞措辞 Nit 已全部采纳，记录见 S5.8.1。

### S5.8 独立复核记录

- **审查员**：`s5-reviewer`（只读 subagent，`dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review`，以证伪为导向）；审查期间未修改任何文件。共享任务板 `task-1`。
- **首轮结论：Request Changes**（Critical 0 / High 1 / Medium 3 / Low 5 / Nit 1）。方向性结论「条件 Go」及未验证项口径获认可（该结论随后由 owner 决定修订为 Go（仅实验），见 S5.6），主要问题集中在产品化计划对后端现状的误述与测量口径/清单完整性——均为文档级修改，不涉及运行时代码。
- **逐条处理**：
  - **H-1（High）** 产品化计划误述后端现状：Core 已有 C# 移植的 `KimiQuotaParser.cs`（526 行）与 `DeepSeekParser.cs`（803 行），共 1,329 行、59 个解析测试；live 路径只用 `ProbeClient → ProbeJson`，raw parser 未接线。**已修**：REPORT S5.4「后端重复实现」/S5.5 R3、`PRODUCTIZATION.md` §1/G0.2/P0.2 方案表与证据/P1/风险/§9、`HANDOFF.md` §3/§13 如实写明，并在 P0.2 要求先决定删除或纳入对等验证/接线，不得双事实源。
  - **M-1（Medium）** S5.3/S4 体积表混用 S3 的 MiB 与 S4 的十进制 MB，导致 S3→S4 增量夸大。**已修**：统一按 MiB 并在括号标注十进制 MB；增量改为 **+1.74 MiB（+1.83 MB）** / **+42.35 MiB（+44.41 MB）**；S3 单位说明、S4 体积表、S5.3 与 `HANDOFF.md` §5 同步。
  - **M-2（Medium）** 内存/冷启动未注明来自 S3 构建，S4 当前构建未复测。**已修**：S5.3 表头/行、S5.4「构建/测量口径」、S5.1、`HANDOFF.md` §13 明示；`PRODUCTIZATION.md` P0.1 要求拆分后重测。
  - **M-3（Medium）** 原始 S5 要求覆盖单文件/AOT，AOT 在计划与未验证项中缺失。**已修**：`PRODUCTIZATION.md` G0.1/P0.1 证据与建议、REPORT S5.4 构建产物验证/S5.5 R1/S5.6、`HANDOFF.md` §7 增加 AOT 最小实验或书面不采用理由。
  - **L-1（Low）** 把没有基线对照的启动与内存并称「正收益」。**已修**：统一为「内存是正收益；启动有实测但无 Tauri/Slint 对照」；S3 初步判断与 HANDOFF 同步。
  - **L-2（Low）** 真实凭据 live 数据验收阶段写成 P2，与 `PRODUCTIZATION.md` 的 P3/G3 不一致。**已修**：统一为 P3（G3）。
  - **L-3（Low）** 提交前声称已推送/工作树干净及占位。**已修**：改为不声称瞬态状态的口径（以 `git status -sb`/`git log -1` 为准），并在提交前回填 S5.8/§13.1 与 `evidence/s5/README.md`，不再留占位。提交与推送是收尾动作，见最终交付。
  - **L-4（Low）** P0 晋级「两项」与 G0.3 不一致。**已修**：统一为 G0.1 发布形态 + G0.2 后端路线 + G0.3 身份迁移 ADR 均有证据，且 G0.4 owner 同意继续。
  - **L-5（Low）** S5.4 漏列既有残余。**已修**：补入 `prefers-reduced-motion` 未实现、S3 自包含/trim 仅冒烟/未完整回归、托盘 tooltip 未做悬浮像素截图、all-three 负向对照为探针几何而非旧二进制重拍、S2 菜单 Esc/任务栏固定图标直接点击未单独自动化。
  - **N-1（Nit）** 后端快照落后范围写成 v1.0.10–v1.0.13，部分修复实际属于 v1.0.7。**已修**：改为 v1.0.7–v1.0.13（HANDOFF §7 与 PRODUCTIZATION P0.2 同步）。
- **复审结论：Approve**。`s5-reviewer` 对修复后的文档独立复核：首轮 10 条全部 **Closed**（L-3 的剩余收尾动作——提交/推送与回填——由 lead 在本次提交中完成），未发现新的矛盾或事实错误。仅提一条非阻塞 Nit：fw 增量按显示值差为 +1.74 MiB（29.39−27.65），按未舍入原始字节差约 1.745 MiB；已在 S4 单位说明中写明「按显示值计算」并给出 S4 原始字节数，避免“按字节同口径”的误述。复审时工作树仍只有 4 个文档路径的改动，`HEAD=origin=7faefd8`，属于预期收尾状态；除本条已采纳的 Nit 与回填外未再改产品/证据。
- **owner 决定后的修订（2027-01-02）**：owner 明确「这个版本只做实验，我不限制体积和运行内存上限」。据此把 S5 结论由「条件 Go」改为 **Go（仅实验）**，移除体积/内存/trim/AOT 的实验门禁，并把 [`PRODUCTIZATION.md`](PRODUCTIZATION.md) 标为暂缓；原始测量、S0–S12 证据与上文首轮审查历史保持不变。该修订的只读复核结果见 S5.8.1。

#### S5.8.1 owner 决定修订的只读复核

- **审查员**：`s5-reviewer`（只读，未修改任何文件）；共享任务板 `task-3`。
- **复核结论：Approve**。独立核对：活跃结论统一为 **Go（仅实验）**；体积/运行内存/trim/AOT 已从门槛降为观测记录；`PRODUCTIZATION.md` 已暂缓、仅归档；原始测量、S0–S12 证据与两轮审查历史未被不当改写；无活跃的条件 Go/P0 要求残留，无误称产品化或发版获准；原始实验计划原文与主工作区 `avalonia-experiment-plan.md` 尾部一致；范围仅在 4 份文档，链接/敏感词检查通过。
- **非阻塞 Nit（4 条，已全部采纳）**：① 真实凭据 live 数据行语序（改为“不要求它通过（不以它作为通过条件）”）；② S4/S3 体积句的“这些”指代（改为“其中 S4 这组…”）；③ `HANDOFF.md` §5 仍写“产品化需把登录宿主拆出…”的旧门槛语气（改为“若未来考虑产品化…”并注明当前不设门槛）；④ `evidence/s5/README.md` “未改写”措辞过强（改为核心结论/结果未改写，仅补后续口径与状态注释）。均不涉及数据、结论或证据。
- 完整首轮/复审记录仍见 S5.8；本次修订只回填复核结果与上述措辞。

### S5.9 交付物与交接

- 交付物：本报告、`HANDOFF.md`、[`PRODUCTIZATION.md`](PRODUCTIZATION.md)（原条件 Go 产品化计划，已按 owner 决定暂缓、仅归档，当前不执行）、[`evidence/s5/README.md`](evidence/s5/README.md)。
- S5 文档与复核记录提交到 `spike/avalonia-demo`，推送目标为 `origin/spike/avalonia-demo`（最终同步与工作树状态以 `git status -sb`/`git log -1` 为准）；不合并 main、不发 PR（如需 PR，按计划用 Draft 并注明实验性质）。
- 下一步：按 owner 的「本版本只做实验」决定收尾，**无待批准的产品化/P0 动作**；`PRODUCTIZATION.md` 暂缓。若 owner 要继续实验，从 S5.6 的可选方向中另行指定，不自动启动，也不在本实验分支堆产品化代码。

## 复现命令（worktree 根）

```powershell
dotnet build avalonia
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests
dotnet test avalonia/QuotaTray.Avalonia.Tests
dotnet build spike/avalonia/tools/FixtureProbe
dotnet run --project avalonia                      # 真实 live 模式；默认只驻留托盘
dotnet run --project avalonia -- --show --source sample --kimi managed --deepseek four
dotnet run --project avalonia -- --show --source sample --kimi all-three   # 三窗口样例：5h+Monthly 主卡 + Weekly 次卡
dotnet run --project avalonia -- --show --no-autohide --theme dark --tab deepseek --deepseek four --report .shots/report.json
dotnet run --project avalonia -- --theme light --source sample --open settings
dotnet run --project avalonia -- --theme light --source sample --open settings --settings-max-height 300
dotnet run --project avalonia -- --theme light --source sample --open skills
dotnet run --project avalonia -- --login-host --probe --report .shots/login-probe.json   # WebView2 PoC 自检

# 运行证据脚本（需已构建 Debug；脚本自动使用惰性 FixtureProbe / 隔离环境）
$env:PYTHONUTF8='1'
python spike/avalonia/evidence/s2/tools/verify_tray.py
python spike/avalonia/evidence/s2/tools/verify_motion.py
# 可选：同时验证隔离的真实 Tauri 探针无凭据路径
$env:QUOTA_TRAY_REAL_PROBE = '<path to existing debug quota-tray.exe>'
python spike/avalonia/evidence/s3/tools/verify_live.py
PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/measure_resources.py   # 先按上文 publish

# S4 证据脚本（需已构建 Debug；均使用 .shots/s4 隔离状态/profile，不碰正式 %APPDATA%）
python spike/avalonia/evidence/s4/tools/verify_settings.py
python spike/avalonia/evidence/s4/tools/verify_skills.py
python spike/avalonia/evidence/s4/tools/verify_layout_clamp.py
python spike/avalonia/evidence/s4/tools/verify_theme.py        # 会短暂切换 HKCU AppsUseLightTheme，finally 恢复原值
python spike/avalonia/evidence/s4/tools/verify_ime_automation.py
python spike/avalonia/evidence/s4/tools/verify_login.py        # 需要网络；使用 .shots/s4/verify-wv2 独立 WebView2 profile
python spike/avalonia/evidence/s4/tools/verify_windows.py      # 真实托盘右键菜单 Settings / Skills 行

# S12 视觉回归（需先构建 Debug；capture 使用隔离状态目录与独立进程；S4 截图需已重生成）
python spike/avalonia/evidence/s12/tools/capture_s12_panels.py             # managed / all-three / DeepSeek four × 浅深
python spike/avalonia/evidence/s12/tools/capture_s12_settings_selected.py  # Light+1min、Light+30min 选中态截图
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/baseline.json --out spike/avalonia/evidence/s12/baseline.json --crops spike/avalonia/evidence/s12/baseline --expect fail
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/final.json --out spike/avalonia/evidence/s12/final.json --crops spike/avalonia/evidence/s12/final --expect pass

# S5 收尾复验（输出写到 gitignored .shots/s5，不覆盖 tracked 证据）
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/final.json --out .shots/s5/s12-final-recheck.json --crops .shots/s5/s12-final-crops --expect pass
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/baseline.json --out .shots/s5/s12-baseline-recheck.json --crops .shots/s5/s12-baseline-crops --expect fail
```

- 样例模式：`--kimi`（`managed|wallet|legacy|empty|all-three`）/`--deepseek`（`four|no-key|error`）会切换到完整样例集（否则默认 Live）；`--source sample` 强制样例，`--source live` 可与样例参数并用强制真实数据。
- Release 构建忽略全部命令行参数：默认 live 探针数据；`QUOTA_TRAY_PROBE_EXE` 仍由环境变量提供；没有 `--show`，因此发布构建只能通过托盘打开面板。
- `QUOTA_TRAY_AVALONIA_LOG` 仅在 Debug 构建生效，用于生命周期/tooltip 证据；绝不打印凭据/token。
- S4 新增 DEBUG 参数：`--open settings|skills|login|menu`（可逗号多值）、`--settings-max-height <dip>`。S4 环境变量：`QUOTA_TRAY_AVALONIA_STATE_DIR`（隔离设置目录，默认 `%APPDATA%\QuotaTray-Avalonia`）、`QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR`（PoC profile，默认 `%LOCALAPPDATA%\QuotaTray-Avalonia\WebView2`）。

## 证据索引

| 路径 | 内容 |
|---|---|
| `evidence/s0/` | S0 模板窗口截图 |
| `evidence/s1/` | S1 状态矩阵、17 张截图、几何/token 对照、脚本 |
| `evidence/s2/tray-interactions.json`、`menu-{light,dark}.png` | 真实托盘左右键、菜单、失焦、guard、关闭/单实例/退出 |
| `evidence/s2/motion.json`、`tab-motion-*.png`、`clamped-*.png` | tab 动效窗高时间线/中间帧、夹取与滚动前后 |
| `evidence/s3/live-states.json`、`live-*.png` | 13 个 live 场景（含真实探针隔离无凭据）与截图 |
| `evidence/s3/refresh.json` | footer Refresh 全量→部分失败 |
| `evidence/s3/resources.json` | 冷启动、内存、发布体积 |
| `evidence/s4/settings.json`、`layout-clamp.json`、`settings-*.png` | 设置窗几何/夹取滚动、真实点击保存、重启回读、保存失败、ActiveTab 回读 |
| `evidence/s4/skills.json`、`skills-*.png` | Skills 窗几何、三根夹具渲染、滚轮滚动、Refresh 重扫、空态 |
| `evidence/s4/theme.json`、`theme-*.png` | 四窗运行时跟随系统 Light/Dark 切换（真实注册表切换，median luma 对比） |
| `evidence/s4/ime-manual.json`、`ime-manual-log.txt`、`ime-automation.json`、`ime-*.png` | 中文 IME 手工实测（owner）+ 自动化提交文本预检 |
| `evidence/s4/login.json`、`login-probe.json`、`login-host.png` | WebView2 登录 PoC：probe 通道、InPrivate、无 IPC 面、交互宿主、父子进程生命周期、设置窗按钮拉起 |
| `evidence/s4/windows.json` | 页脚/托盘菜单打开子窗、失焦抑制、关闭 Settings 后面板收起、WM_CLOSE/关闭按钮隐藏 |
| `evidence/s4/tools/` | S4 证据脚本（`verify_*.py`、`s4_common.py`） |
| `evidence/s12/final.json`、`baseline.json`、`README.md` | S12 视觉回归：最终/基线结果、判据与阈值、all-three 与选中态覆盖、已知限制 |
| `evidence/s12/final/**`、`baseline/**` | S12 修复后/修复前整窗截图与标注裁剪图（36 个 final 标注条目、16 个 baseline 标注条目） |
| `evidence/s12/manifests/*.json`、`tools/*.py` | S12 清单与可复现脚本（`verify_s12_visual.py`、`s12_glyph.py`、`s12_seg.py`、`s12_allthree.py`、capture 脚本） |
| `PRODUCTIZATION.md` | 产品化计划草案（已按 owner 决定暂缓、仅归档；当前不执行） |
| `evidence/s5/README.md` | S5 收尾验证记录（构建/测试、S12 离线复验、范围卫生、独立复核索引） |
| `spike/avalonia/tools/tray_controls.py`、`tray_click_panel.py`、`backdrop_low.py` | 真实托盘自动化/背景工具（无产品依赖） |
| `spike/avalonia/tools/FixtureProbe/` | 惰性测试探针（不提交构建产物） |

- 范围卫生：本轮只修改/新增 `avalonia/**`、`spike/avalonia/**` 与 `.gitignore` 既有规则内的路径；`main`、版本号、发布 workflow、`../quota-tray-slint` 未动。没有提交真实 token、`%APPDATA%` 数据、exe/dll/pdb 或本机绝对路径。
