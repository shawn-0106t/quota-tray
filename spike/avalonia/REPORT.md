# Avalonia 实验报告（S0–S3）

> 基线：`main` @ `a06147d`（v1.0.13）。实验分支：`spike/avalonia-demo`，worktree `../quota-tray-avalonia`。计划全文见 `HANDOFF.md`。
>
> **2027-01-02 更新（继续执行）**：S0、S1、**S2、S3 均为 PASS**。S4 尚未开始：owner 已明确选择“更新 HANDOFF，将在新的对话中开启 S4”，本轮不启动；S5 尚未做最终 Go/No-Go 汇总。本报告只记录可复现证据；未验证项逐项标注。
>
> 主工作区 `main` 在本轮期间由外部 PR #91 前进到 `2447639`（CodeQL 配置）；本实验分支基于 `a06147d`，未改 `main` 产品文件、版本载体、发布线或 `../quota-tray-slint`。

## 阶段总览

| 阶段 | 结论 | 证据 |
|---|---|---|
| S0 骨架 | **PASS** | 本文件「S0」、`evidence/s0/template-window.webp` |
| S1 面板 POC | **PASS** | 本文件「S1」、`evidence/s1/NOTES.md`、`evidence/s1/*.png` |
| S2 壳行为 | **PASS** | `evidence/s2/tray-interactions.json`、`motion.json`、`*.png`；S2 回归（7 个样例状态高度差 0） |
| S3 真实数据与测量 | **PASS** | `evidence/s3/live-states.json`、`refresh.json`、`resources.json`、`*.png`；Core 196 + App 31 单测 |
| S4 次窗口/高风险面 | 未开始（等 owner 明确同意） | 不启动 |
| S5 结论 | 未完成（待 S4） | 现仅给出「条件评估」结论，见文末 |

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
- **调试开关（仅 DEBUG，Release 忽略命令行）**：`--theme system|light|dark`、`--tab kimi|deepseek`、`--source live|sample`、`--kimi managed|wallet|legacy|empty`、`--deepseek four|no-key|error`、`--show`、`--no-autohide`、`--report <json>`；带任一 `--kimi`/`--deepseek` 样例参数（且未显式 `--source live`）即进入完整样例模式，`--report` 隐含 `--show --no-autohide`。可选 `QUOTA_TRAY_AVALONIA_LOG` 仅 DEBUG 生效，记录生命周期/tooltip（不写 Release，不记录凭据）。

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

| 指标 | 实测 | 说明 |
|---|---|---|
| Release（framework-dependent）冷启动 → 托盘图标就绪 | **中位 0.698 s**（0.686–0.768，n=5） | `Popen` 到轮询 `EnumWindows`+`Shell_NotifyIconGetRect` 成功（2ms 间隔），启动带 FixtureProbe 的 live 模式 |
| Debug `--show` 冷启动 → 面板完整显示 | **中位 1.343 s**（1.329–1.354，n=5） | Debug 构建，`--show --no-autohide`，起点到日志 `Panel show complete`（220ms 显隐动画结束）；含 Debug 启动开销与诊断支持，不是 Release 数字 |
| 托盘常驻（面板未打开）私有工作集 | **43.2 MB**（43.2–43.3，n=3） | Release fw，隐藏 6s 后；同轮 working set 约 106 MB |
| 面板打开后私有工作集 | **108.4 MB**（107.9–108.6，n=3） | 真实托盘点击打开后 4s；同轮 working set 约 186–187 MB |
| 自包含单文件（一次测量） | 隐藏 43.4 MB / 打开 108.5 MB | `sc-single`，同 Scripts 口径单次 |
| trim 单文件（一次测量） | 隐藏 42.8 MB / 打开 107.9 MB | `sc-trim`，单次 |
| 发布体积：framework-dependent（fw） | **27.65 MB** payload（35 文件；exe 0.16 MB）；带 PDB 共 127.81 MB（PDB 100.16 MB） | 需目标机有 .NET 10 运行时；`artifacts/publish/fw` |
| 发布体积：self-contained single-file（sc-single） | **97.67 MB** payload（exe 79.69 MB + `libSkiaSharp.dll` 11.09 + `av_libglesv2.dll` 5.14 + `libHarfBuzzSharp.dll` 1.73 + icon 0.01）；带 PDB 共 197.83 MB | `PublishSingleFile` 下 native Skia/HarfBuzz/ANGLE 仍是独立文件；`artifacts/publish/sc-single` |
| 发布体积：self-contained single-file + trim（sc-trim） | **37.55 MB** payload（exe 19.57 MB + 同一组 native 17.96 MB + icon）；带 PDB 共 137.71 MB | `PublishTrimmed=true -p:TrimMode=partial` 构建成功；带 IL2026 警告（`MainWindow.WriteReport` 的反射式 JSON，只在 DEBUG `--report` 用到）；`artifacts/publish/sc-trim` |
| 产物运行冒烟 | fw / sc-single / sc-trim 三者均真实托盘左键开面板、菜单 Exit 退出，exit code 0 | `tray_click_panel.py` 循环；见本轮记录 |

对照（来自 Slint 分支既有报告，不是本轮重测）：Tauri 发布 exe 约 7.2 MB、常驻 10 进程 147–205 MB；Slint 发布约 25.0 MB、1 进程，空闲 81–82 MB、面板画过约 122 MB。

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

- **启动与内存：正收益**。Release 0.70 s 到托盘图标就绪；常驻 43 MB、打开面板 109 MB，明显低于 Tauri 的 147–205 MB/10 进程，与 Slint 的 81–122 MB/1 进程相比也略低；单进程，无 WebView2。
- **体积：负收益/需决策**。framework-dependent 27.65 MB 但要求用户有 .NET 10 运行时（与 Tauri 7.2 MB 单 exe 的部署形态不同）；自包含单文件未裁剪 97.67 MB，裁剪后 37.55 MB，仍重于 Tauri 7.2 MB 和 Slint 约 25 MB。trim 版本能运行，但带 IL2026 警告，不能据此直接当作可发布产物。AOT 未尝试。
- 因此 S3 作为**实验**通过（接入正确、状态覆盖、测量完整），但体积是明确的 Go 条件项；不能仅凭本轮数据建议 Go。

### S3 已知差异 / 未验证

- 未用真实账号凭证跑有数据的 live 探针；只跑无凭据真实路径 + FixtureProbe 有数据路径（前者证明真实 exe/隔离语义，后者证明布局/映射）。真实凭据下的字段/数值仍需用户手工用 `QUOTA_TRAY_PROBE_EXE` 指向已构建的 `QuotaTray.exe` 验证；输出不落库。
- 真实探针调用是启动一次 + 手动 Refresh，**没有定时轮询**、没有退避重试、没有 CLI 版本/App 更新检查、没有 Kimi cache/decode/CLI local usage 扫描（探针不含）；这些属于后续产品化或 S4/S5 范围。
- 没有实现设置窗/技能窗/WebView2 登录；因此 S3 没有真实验证「自启动」「设置持久化」「清数据」等；S4 才做。
- 自包含/trim 发布只做了单次打开面板+Exit 的冒烟与一次内存采样；trim 未做完整回归或警告清理，AOT 未尝试。
- 托盘 tooltip 只校验了 log 与 `NIM_MODIFY` 返回 true，未对悬浮视觉做像素截图。
- 深色主题是强制参数截图；系统运行时主题切换（跟随系统变更）未在 S3 重测。

---

## S4 / S5 状态

- **S4 未开始**。按计划，S4 的次窗口（设置/Skills/主题即时切换）与两项高风险面（中文 IME、WebView2 登录宿主）必须等 S1–S3 通过且 **owner 明确同意** 后再做；owner 已决定在本轮结束后于**新对话**中开启 S4（本轮不启动），启动清单见 `HANDOFF.md` §10。S4 的本地数据清理 helper 明确不在实验范围。
- **S5 尚未完成**。当前只到 S3 通过后的「条件评估」：
  - 正面：S0/S1/S2/S3 全绿；视觉、动效、窗几何、托盘/菜单/失焦/单实例/夹取可复现；真实探针接入与失败语义有测试与隔离实跑；内存/启动优于 Tauri；单进程、无 WebView2 主壳。
  - 负面/条件：单文件自包含体积明显重于 Tauri 和 Slint（trim 后仍 37.55 MB 且有 IL2026）；S4 的 IME 与 WebView2 登录宿主尚未验证；多 DPI/多屏、运行时主题切换、系统托盘固定图标点击/TaskbarCreated 未实测。
  - 结论：**条件 Go（进入 S4）**。只有在 S4 的 IME 与 WebView2 PoC 明确通过，并且 owner 接受自包含发布体积（或接受依赖 .NET 10 运行时 / 完成 trim 硬化）后，才建议进入 v2 产品化；否则建议 No-Go 或只把工程经验保留在实验分支。

## 复现命令（worktree 根）

```powershell
dotnet build avalonia
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests
dotnet test avalonia/QuotaTray.Avalonia.Tests
dotnet build spike/avalonia/tools/FixtureProbe
dotnet run --project avalonia                      # 真实 live 模式；默认只驻留托盘
dotnet run --project avalonia -- --show --source sample --kimi managed --deepseek four
dotnet run --project avalonia -- --show --no-autohide --theme dark --tab deepseek --deepseek four --report .shots/report.json

# 运行证据脚本（需已构建 Debug；脚本自动使用惰性 FixtureProbe / 隔离环境）
$env:PYTHONUTF8='1'
python spike/avalonia/evidence/s2/tools/verify_tray.py
python spike/avalonia/evidence/s2/tools/verify_motion.py
# 可选：同时验证隔离的真实 Tauri 探针无凭据路径
$env:QUOTA_TRAY_REAL_PROBE = '<path to existing debug quota-tray.exe>'
python spike/avalonia/evidence/s3/tools/verify_live.py
PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/measure_resources.py   # 先按上文 publish
```

- 样例模式：`--kimi`/`--deepseek` 会切换到完整 S1 样例集（否则默认 Live）；`--source sample` 强制样例，`--source live` 可与样例参数并用强制真实数据。
- Release 构建忽略全部命令行参数：默认 live 探针数据；`QUOTA_TRAY_PROBE_EXE` 仍由环境变量提供；没有 `--show`，因此发布构建只能通过托盘打开面板。
- `QUOTA_TRAY_AVALONIA_LOG` 仅在 Debug 构建生效，用于生命周期/tooltip 证据；绝不打印凭据/token。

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
| `spike/avalonia/tools/tray_controls.py`、`tray_click_panel.py`、`backdrop_low.py` | 真实托盘自动化/背景工具（无产品依赖） |
| `spike/avalonia/tools/FixtureProbe/` | 惰性测试探针（不提交构建产物） |

- 范围卫生：本轮只修改/新增 `avalonia/**`、`spike/avalonia/**` 与 `.gitignore` 既有规则内的路径；`main`、版本号、发布 workflow、`../quota-tray-slint` 未动。没有提交真实 token、`%APPDATA%` 数据、exe/dll/pdb 或本机绝对路径。
