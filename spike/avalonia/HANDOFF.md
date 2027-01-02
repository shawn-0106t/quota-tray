# HANDOFF — Avalonia 实验分支（`spike/avalonia-demo`）

> **状态：2027-01-02：S0、S1、S2、S3、S4 全部 PASS；S4 视觉缺陷（§12 面板数字底部裁切、设置窗分段选项标签未居中）已修复并复核 PASS（S12：视觉回归 baseline FAIL → final PASS + 两轮独立审查 Approve，含复审返工 H-1/H-2）；S5 结论与交接完成，最终结论「Go（仅实验）」——owner 明确「这个版本只做实验，我不限制体积和运行内存上限」，故不进入产品化、不切主线/发版。** 前序代码与证据提交为 `b334797`、`7faefd8`，S5 文档提交为 `2f95a8b`，owner 决定修订见最新提交（以 `git log -1` 为准；分支 `spike/avalonia-demo`，远端 `origin/spike/avalonia-demo`，同步与工作树状态以 `git status -sb` 为准）。真实账号登录仍为 UNVERIFIED；owner 决定、结论与下一步见 `REPORT.md` S5、`PRODUCTIZATION.md`（已暂缓）与 §7。本文件是当前分支交接入口；原始实验计划全文保留在下方「原始实验计划」。

## 1. 一句话现状

**S0 骨架、S1 面板、S2 壳行为、S3 真实数据与资源测量、S4 次窗口/高风险面全部 PASS；§12 两项视觉缺陷已由 S12 修复并复核通过；S5 已完成，最终结论「Go（仅实验）」。** 分支现在有：可真实托盘常驻、188px 自定义菜单（Open/Refresh/Settings/Skills/Exit 全部可用）、失焦自动隐藏、300ms guard、单实例、tab 动效、夹取滚动、右下锚定 424 宽面板；设置窗（404 宽、内容测高、90% 上限、卡片滚动、固定标题与 Save 底栏、隔离 settings 持久化、中文 IME 实测通过）；只读 Kimi Skills 窗（404×520、懒加载/刷新）；四窗运行时跟随系统主题；WebView2 InPrivate 登录 PoC（`--login-host` 独立子进程，通道自检 PASS，真实登录 UNVERIFIED）。数据默认走 `QuotaTray.exe --test-fetch/--test-deepseek` 探针，S1 样例保留给截图与回归。S12 修复了大号数字底部裁切与设置窗分段标签居中，并把补偿从共享 `.num` 拆到 `.num-big`；同时修复 `QuotaHost` 三窗口次卡重叠，新增 `--kimi all-three` 惰性样例与视觉回归证据。**S5 与 owner 决定（2027-01-02）：S0–S4 + S12 全部 PASS，结论为 Go（仅实验）；owner 明确本版本只做实验、不限制体积和运行内存上限，因此体积/内存/trim/AOT 均只作观测记录，不作为实验门槛；产品化计划已暂缓。** 真实登录、真实账号数据、轮询、多 DPI/IME 独立证据、身份迁移、清理 helper 与发布工程仍未完成/未验证，如实保留但不阻断这一仅实验结论；详见 `REPORT.md` S5 与 `PRODUCTIZATION.md`（已暂缓）。仍只在主屏 225% 做了完整实测。

## 2. 分支、提交与工作区

| 项 | 值 |
|---|---|
| worktree | `../quota-tray-avalonia`（相对主仓库） |
| 分支 | `spike/avalonia-demo`，已推送 `origin/spike/avalonia-demo` |
| 基点 | `main` @ `a06147d`（未改 `main`、未改 `../quota-tray-slint`） |
| 外部变化 | 主工作区 `main` 已由外部 PR #91 到 `2447639`（CodeQL 配置）；不属本实验改动，本分支未合并/未触碰其产品文件 |
| 提交 | S5 文档提交 `2f95a8b` + owner 决定修订（最新提交，以 `git log -1` 为准）；前序代码/证据提交 `b334797`、`7faefd8`；跟踪分支 `origin/spike/avalonia-demo`，同步与工作树状态以 `git status -sb` 为准。更早阶段提交 `0411e77`（S4 视觉缺陷记录）、`c580fa7`（S4 文档）、`9ba75d0`（S4 代码+证据） |
| 本轮新增（S4） | Core：`SettingsStore.cs`、`SkillsScanner.cs`、`LoginCapture.cs` + 3 个测试文件（Core 196→249）；App：`Platform/ThemeController.cs`、`Platform/LoginHook.cs`、`LoginHost.cs`、`Views/SettingsWindow.axaml(.cs)`、`Views/SkillsWindow.axaml(.cs)`，改动 `App.axaml.cs`、`AppController.cs`、`AppOptions.cs`、`Program.cs`、`MainWindow`（Settings/TabChanged/子窗抑制/初始 tab 日志）、`MenuWindow`（Settings/Skills 启用）、`Styles.axaml`（S4 primitives/IME 输入框/开关/键盘 focus）、csproj（`UseWindowsForms`、`Microsoft.Web.WebView2 1.0.4129.50`）、`avalonia/Directory.Build.targets`（丢弃未用 WebView2 WPF 引用，app+测试项目 0 warning）、锁文件；`spike/avalonia/evidence/s4/**` 7 个证据脚本 + 辅助 `capture_ime_manual.py` + 截图/JSON/`publish-size.json`；`REPORT.md` S4 段、`HANDOFF.md` |
| 本轮新增（S12） | 产品/测试：`Themes/Styles.axaml`（`.num` 纯字体、新增 `.num-big`、`num-placeholder` 40 行盒）、`Views/KimiPane.axaml(.cs)`（`QuotaHost` 改 StackPanel、30px 使用点加 `num-big`、16px 次卡不继承补偿）、`Views/DeepSeekPane.axaml`（`BalanceTotal` 加 `num-big`）、`Views/SettingsWindow.axaml`（7 个 `seg-item` 居中）、`Models/PanelData.cs` + `Models/SampleData.cs` + `AppOptions.cs`（`KimiSampleState.AllThree` / `--kimi all-three`）；测试 `NumericTextStyleTests`、`KimiPaneLayoutTests`、`SampleDataTests`、`TestWorkspace` 与 `AppOptionsTests` 增项（App 36→46）。证据：`spike/avalonia/evidence/s12/**`（74 文件：tools 7、manifests 2、README、baseline.json/final.json、baseline 16、final 46）；`evidence/s4` 17 个 tracked 文件重生成；S1/S2/S3 历史证据未改 |
| 本轮新增（S5） | 文档/证据：`spike/avalonia/REPORT.md`（S5 最终结论、阶段总表、Tauri/Slint/Avalonia 测量对照、已知差异/未验证项、风险、owner 决定、复核与交接）、`spike/avalonia/PRODUCTIZATION.md`（原产品化计划草案，已按 owner 决定暂缓）、`spike/avalonia/evidence/s5/README.md`（收尾复跑记录）；本文件。无运行时代码改动 |
| 当前可运行内容 | `dotnet build avalonia` → 0 warning / 0 error；`dotnet run --project avalonia` 默认以托盘常驻启动（live 模式）；`--open settings|skills|login|menu` 可拉起次窗口（DEBUG）；`--show --source sample --kimi all-three` 可渲染三窗口（5h+Monthly 主卡 + Weekly 次卡） |

## 3. 阶段状态（验收口径以 `REPORT.md` 为准）

| 阶段 | 状态 | 已完成 | 未完成 / 说明 |
|---|---|---|---|
| S0 骨架 | **PASS** | worktree/分支、HANDOFF/REPORT、Avalonia 12.2.2、net10.0-windows、锁文件、真实启动与截图 | 无 |
| S1 面板 POC | **PASS** | Tokens Light/Dark、Kimi/DeepSeek 全状态、424 宽测高窗、368 卡片/12 圆角/阴影/DWM 禁圆角、右下锚定、17 张截图与几何/token 实测 | 仅主屏 225%；S2 重构后 7 个浅色样例状态高度 diff=0 |
| S2 壳行为 | **PASS** | Win32 `Shell_NotifyIconW` 托盘（真实左/右键）、188px 菜单（S2 时 Settings/Skills 为禁用占位，**S4 已启用**）、单实例、失焦隐藏、300ms guard、WM_CLOSE 仅隐藏、显隐动画、tab 200/167ms 动效、夹取 + 内部滚动、footer 动作 | 100/150/200% DPI、多屏混合 DPI、运行时缩放、TaskbarCreated 实机、Esc/Taskbar 固定图标点击未实测；`prefers-reduced-motion` 未实现 |
| S3 真实数据与测量 | **PASS** | Core 探针接入主 app；Kimi/DeepSeek 映射；隐藏真实 Kimi 无数据的 cache/decode/CLI 块；失败/未配置/last-good/漂移文案；真实 tooltip；FixtureProbe；Core 196 + App 31 单测；冷启动/内存/发布体积实测；**Core 另有从 Rust 移植的 raw payload parsers：`KimiQuotaParser.cs` 526 行、`DeepSeekParser.cs` 803 行、59 个解析测试（仅测试引用、未接入 live，S5 复核确认）** | 未用真实账号凭证跑有数据状态（只用隔离真实探针无凭据 + 惰性 fixtures）；无定时轮询/缓存/更新检查；trim 有 IL2026、AOT 未尝试；**raw parser 未接线，仅为后继实验/产品化需处理的事项，不阻断当前仅实验结论** |
| S4 次窗口/高风险面 | **PASS** | 设置窗（404 宽/内容测高/90% 上限/卡片内滚动/隔离 settings/重启回读/保存失败不关窗/阴影留白/主题保存即时生效/真实 tab 切换落盘 ActiveTab）；Skills 窗（404×520 三根只读、懒加载/Refresh、滚动、空态、阴影）；四窗运行时跟随系统主题；中文 IME 手工实测（owner：候选窗/上屏/退格/Esc 正常）+ 自动化文本输入预检（日志脱敏）；WebView2 登录 PoC（独立子进程、InPrivate、注入 hook、取消导航 nonce 捕获、kind=request 形状验证、无 host object/web message、不保存 token；probe PASS）；托盘/页脚菜单接线与焦点协同（含 `--no-autohide`）；Core 249 + App 46 测试（S4 时 36 + S12 新增 10），app/Release/Tests 构建 0 warning；S12 后 S4 七脚本与截图/JSON 重生成并全部 PASS | **S4 视觉缺陷已由 S12 修复并复核 PASS**（详见下一行与 REPORT S12 段）。真实账号登录未做（UNVERIFIED）；IME 证据等级为 owner 自述确认 + 修复前 DEBUG 日志（无候选窗/手工态截图或录屏；补录脚本等待超时未取得输入）；刷新间隔只持久化不驱动轮询；Auto-start 不写 HKCU Run；设置窗滚动以 `--settings-max-height 300` 验证（当前 225% 下自然高 675 < 上限 676.8）；标题栏拖动/保留位置、分段控件键盘操作未自动化；WebView2 PoC 不隐藏设置窗、不支持弹窗；本地数据清理 helper 不在范围。**S4 新增 WinForms+WebView2 使发布体积/trim 变差（见 §5/§11）**。详见 `REPORT.md` S4「已知差异 / 未验证」 |
| S12 视觉缺陷修复（§12） | **PASS** | 大号数字底缘修复（`.num` 纯字体 + `.num-big` 40 行盒/-8.5 底 margin；placeholder 40 行盒 + 调用方补偿）；设置窗 7 个分段标签居中；H-1 返工（16px 次卡不继承补偿）；H-2 返工（`QuotaHost` 改 StackPanel，三窗口不重叠）；新增 `--kimi all-three` 样例与测试；`evidence/s12/final.json`：数字 38/38、mcost 18/18、% 24/24、小字 102/102、标签 42/42、all-three 12/12、选中覆盖 complete；两轮独立审查（首轮 Request Changes → 返工 → 复审 Approve）；S4 七脚本、S2/S3 回归全部 PASS；7 样例高度与 settings 高度不变 | 已记录残余：视觉判据对约 1 px 轻微裁切记为灵敏度边界（2–3 px 可检出），按 Segoe UI/225% 标定；placeholder/empty/wallet/legacy/no-key/error 的逐像素验证在 gitignored 探针与 S3/S4 中，不在 tracked manifest；`--report` 的 `options.kimi` 对 all-three 输出 `allthree`（仅 DEBUG 字段）；真实 live 账号未截图。详见 REPORT S12「已知限制 / 残余」 |
| S5 结论与交接 | **PASS / Go（仅实验）** | 最终报告 `REPORT.md` S5、`PRODUCTIZATION.md`（已暂缓）、`evidence/s5/README.md`；S5 复跑 build 0 warning / 0 error、Core 249 + App 46、S12 离线复验 final PASS / baseline FAIL；owner 决定本版本只做实验、不限制体积和运行内存 | 结论：Avalonia 壳在实验范围内可行（Go（仅实验）），**不进入产品化**；体积/内存/trim/AOT 为观测记录，不是门槛；产品化计划暂缓。真实账号登录、真实数据/轮询、身份迁移、多 DPI/IME 独立证据、清理 helper 与发布工程仍未完成/未验证，如实保留但不阻断本结论。可选后续实验见 `REPORT.md` S5.6 与 §7 |

## 4. 关键证据在哪里

| 路径 | 内容 |
|---|---|
| `spike/avalonia/REPORT.md` | S0–S4 + S12 + S5 完整报告、验收表、资源测量、三方对照、未验证项、风险与独立审查 |
| `spike/avalonia/PRODUCTIZATION.md` | 原产品化计划草案；已按 owner「仅实验」决定**暂缓、仅归档**，当前不执行 |
| `spike/avalonia/evidence/s5/README.md` | S5 收尾复跑（构建/测试/锁文件/S12 离线复验/范围边界）与复核索引 |
| `spike/avalonia/evidence/s1/` | S1 状态矩阵、17 张 PNG、`geometry/*.json`、复现脚本 |
| `spike/avalonia/evidence/s2/tray-interactions.json`、`menu-{light,dark}.png` | 真实托盘左/右键、菜单打开/Open/Exit/外部关闭、失焦隐藏、300ms guard、WM_CLOSE、单实例 |
| `spike/avalonia/evidence/s2/motion.json`、`tab-motion-*.png`、`clamped-*.png` | tab 窗高时间线/中间帧、夹取与滚轮滚动前后（header/footer 像素不变） |
| `spike/avalonia/evidence/s3/live-states.json`、`live-*.png` | 13 个 live 场景（fixture full/legacy/error/partial/suspect/not-configured/tall + 隔离真实探针无凭据） |
| `spike/avalonia/evidence/s3/refresh.json` | footer Refresh 全量→部分失败（窗高 600.89→320.89 DIP，tooltip 带失败后缀） |
| `spike/avalonia/evidence/s3/resources.json` | 冷启动（Release→托盘 0.698s 中位 n=5；Debug `--show`→面板完整显示 1.343s 中位 n=5）、内存（43.2 / 108.4 MB 私有工作集，n=3）、发布体积 |
| `spike/avalonia/evidence/s4/settings.json`、`layout-clamp.json`、`settings-*.png` | 设置窗几何/夹取滚动、真实点击保存到隔离目录、重启回读、保存失败、ActiveTab 回读 |
| `spike/avalonia/evidence/s4/skills.json`、`skills-*.png` | Skills 窗几何、三根夹具 15 条渲染、滚轮滚动、Refresh 重扫 16 条、空态 |
| `spike/avalonia/evidence/s4/theme.json`、`theme-*.png` | 四窗（panel/settings/skills/menu）运行时跟随系统 Light/Dark（median luma 250↔24） |
| `spike/avalonia/evidence/s4/ime-manual.json`、`ime-manual-log.txt`、`ime-automation.json`、`ime-*.png` | owner 中文 IME 手工实测（日志 + 确认）+ 自动化 Unicode 文本提交/退格预检 |
| `spike/avalonia/evidence/s4/login.json`、`login-probe.json`、`login-host.png` | WebView2 登录 PoC：probe 通道 PASS、InPrivate、hook/伪造 nonce/无 host objects、交互宿主、父子进程生命周期、设置窗按钮拉起 |
| `spike/avalonia/evidence/s4/windows.json` | 页脚/托盘菜单打开子窗、失焦抑制、关闭 Settings 后面板收起、WM_CLOSE/关闭按钮隐藏 |
| `spike/avalonia/evidence/s4/tools/` | `verify_settings.py`、`verify_skills.py`、`verify_layout_clamp.py`、`verify_theme.py`、`verify_ime_automation.py`、`verify_login.py`、`verify_windows.py`、`s4_common.py` |
| `spike/avalonia/evidence/s12/README.md`、`final.json`、`baseline.json` | S12 视觉回归说明、修复后最终结果（PASS）与修复前基线（FAIL）；阈值、all-three、选中态覆盖、灵敏度/字体度量限制、flake 记录 |
| `spike/avalonia/evidence/s12/final/`、`baseline/` | S12 整窗截图（managed/all-three/DeepSeek four + 6 张设置图）与标注裁剪图（final 36、baseline 16 条，路径均校验存在） |
| `spike/avalonia/evidence/s12/manifests/`、`tools/` | 基线与最终清单；`verify_s12_visual.py`、`s12_glyph.py`、`s12_seg.py`、`s12_allthree.py`、`capture_s12_panels.py`、`capture_s12_settings_selected.py` |
| `spike/avalonia/evidence/s2/tools/verify_tray.py`、`verify_motion.py` | 真实 OS 输入/截图验收脚本 |
| `spike/avalonia/evidence/s3/tools/verify_live.py`、`measure_resources.py` | live 场景/刷新验收、资源测量脚本 |
| `spike/avalonia/tools/tray_controls.py`、`tray_click_panel.py`、`backdrop_low.py` | 托盘溢出面板定位/真实点击、干净截图背景等辅助工具 |
| `spike/avalonia/tools/FixtureProbe/` | 惰性测试探针（不提交 exe；支持 full/not-configured/error/partial/legacy/suspect/tall 与 `QUOTA_FIXTURE_FILES`） |

## 5. 已实测的关键数字（2027-01-02）

- 环境：Windows 11 家庭版 10.0.26300；.NET SDK 10.0.405；Avalonia 12.2.2；主屏 2880×1800、工作区 2880×1692、225%；第二屏未测。
- S2：真实托盘左键打开后窗 954×1255 px 位于 (1962,473)–(2916,1728)，卡片右/下距工作区 27 px；真实右键菜单 423×495 px（188×220 DIP）；失焦到窗口不可见约 0.18 s（终轮 0.1802 s）；二次实例 0.0588 s 内 exit 0；tab 窗高 1255→1352→1255，grow 只出现这两个高度，shrink 在采样后约 186 ms 落回，left/bottom 不动；`tall` 18 行 fixture 自然窗高 1596.44 DIP → 夹到 728 DIP，pane 1398.22 DIP，滚动区 max 529.78 DIP，header/footer 像素不变、内容区变化。
- S3：核心/应用单测 **196 + 31 = 227 passed**；Release fw 冷启动到托盘就绪中位 **0.698 s**（0.686–0.768，n=5）；Debug `--show` 到面板完整显示中位 **1.343 s**（1.329–1.354，n=5）；私有工作集托盘常驻 **43.2 MB**（43.2–43.3，n=3）、面板打开 **108.4 MB**（107.9–108.6，n=3），1 进程。
- 发布体积（payload 不含 100.16 MiB PDB；S3 `measure_resources.py` 按 1,048,576 字节折算，以下为 **MiB**）：fw **27.65 MiB** / 35 文件（exe 0.16 MiB，需 .NET 10 运行时）；sc-single **97.67 MiB**（exe 79.69 + native Skia/HarfBuzz/ANGLE 17.96 + icon）；sc-trim **37.55 MiB**（exe 19.57 + 同一组 native 17.96 + icon，带 IL2026 警告）。对照：Tauri 7.2 MB/10 进程 147–205 MB；Slint 约 25 MB/1 进程 81–122 MB（来自 Slint 分支既有报告，原单位未统一）。
- 对照结论（S3 构建）：内存明显低于 Tauri，面板打开后略低于/接近 Slint；启动时间 Tauri/Slint 未测，不能判优劣；**体积当时判断为负收益/需决策项**（自包含 trim 后 37.55 MiB 仍重于 Slint 约 25 MB、远重于 Tauri 7.2 MB；fw 27.65 MiB 依赖 .NET 10 运行时）。后由 owner 定为只做实验、不限制体积和运行内存，见 §7/§13。
- S4（2027-01-02）：核心/应用单测 **249 + 36 = 285 passed**（S4 当时；S12 后 App 为 46，见下）；设置窗自然高 **618 DIP** → 窗 **675 DIP**（+56+1），225% 下 909×1519 px、居中偏差 0.5 px、DWM=1；夹取用 `--settings-max-height 300` → 窗 404×300 DIP（`clamped=True`，标题/底栏不动）；Skills 窗 404×520 DIP、夹具 15 条 → Refresh 后 16 条；主题运行时切换四窗 median luma 250↔24（约 0.7–2 s 内落地）；WebView2 probe：InPrivate=true、hook=true、probe capture ok、fetch capture ok、forged nonce dropped=1、hostObjects=0、耗时 **3.34 s**；交互 host 客户端 2025×1530 px（900×680 DIP@225%）、HTTP 200；`--parent-pid` 父死 → exit 3；中文 IME owner 手工实测通过。
- S12（2027-01-02）：核心/应用单测 **249 + 46 = 295 passed**（S4 的 36 + S12 新增 10：NumericTextStyleTests 6、KimiPaneLayoutTests 1、SampleDataTests 2、AppOptionsTests 1）；`evidence/s12` baseline 数字目标 14/14 FAIL（0 PASS）、标签 28/28 FAIL → final 数字目标 **38/38**、mcost 18/18、`%` 单位 24/24、小字 102/102、标签 **42/42**、all-three **12/12**、选中覆盖 complete；7 样例状态高度与 S4 设置窗 675 DIP 均不变；all-three 窗高 **608.0 DIP**（954×1368 px）、次卡 50.222 DIP、16 DIP 值盒高 19.556 DIP、值盒底→bar 7.111 DIP、主卡 notes 底→次卡发丝线 clear gap 14.222 DIP；S4 七脚本重跑 PASS、S2/S3 回归 PASS；两轮独立审查（首轮 Request Changes → 返工 → 复审 Approve）。
- S4 体积（`evidence/s4/publish-size.json`，十进制 MB）：fw **29.39 MiB（30.82 MB）/ 41 文件**（S3 27.65 MiB；同口径 +1.74 MiB / +1.83 MB，runtimeconfig 新增 `Microsoft.WindowsDesktop.App` 10.0.0）；sc-single **140.02 MiB（146.82 MB）**（S3 97.67 MiB；同口径 +42.35 MiB / +44.41 MB；exe 126.99 + native 18.84 + loader/xml/icon）；**sc-trim 发布失败 NETSDK1175**（Windows Forms 不支持/不推荐裁剪；S3 为 37.55 MiB + IL2026）。trim 阻断与体积上涨是 S4 的主要实测发现；若未来考虑产品化，再评估把登录宿主拆出主壳或改纯 Win32 宿主后重测；当前仅实验且 owner 不设上限，不作为门槛。**S4 当前构建未复测内存/启动（S3 数据不代表 S4）**；publish 会改写 RID 锁文件，跑完已从 `.shots/s4/lock-before-publish/` 拷回当前锁文件。
- S5（2027-01-02）：不改运行时；复跑 build **0 warning / 0 error**、Core **249** + App **46**、四个项目 `--locked-mode` restore PASS；S12 离线复验（输出写到 `.shots/s5`，tracked 证据未覆盖）final **PASS**（38/38 数字、42/42 标签、12/12 all-three）、baseline 仍 **FAIL**（14/14 数字、28/28 标签）。三方测量对照与限制见 `REPORT.md` S5.3；**owner 明确本版本只做实验、不限制体积和运行内存上限后，结论修订为 Go（仅实验）**。

## 6. 运行与验证命令（worktree 根）

```powershell
cd ../quota-tray-avalonia
dotnet build avalonia                                             # 0 warning / 0 error
dotnet test avalonia/QuotaTray.Avalonia.Core.Tests                 # 249 passed
dotnet test avalonia/QuotaTray.Avalonia.Tests                      # 46 passed（S4 时 36）
dotnet build spike/avalonia/tools/FixtureProbe                     # 0 warning / 0 error
dotnet run --project avalonia                                     # live 模式；默认只驻留托盘
dotnet run --project avalonia -- --show --source sample --kimi managed --deepseek four
dotnet run --project avalonia -- --show --source sample --kimi all-three   # 5h+Monthly 主卡 + Weekly 次卡（S12）
dotnet run --project avalonia -- --show --no-autohide --theme dark --tab deepseek --deepseek four --report .shots/report.json
dotnet run --project avalonia -- --theme light --source sample --open settings
dotnet run --project avalonia -- --theme light --source sample --open settings --settings-max-height 300
dotnet run --project avalonia -- --theme light --source sample --open skills
dotnet run --project avalonia -- --login-host --probe --report .shots/login-probe.json
```

- 默认 `Source=Live`（Debug/Release 同）；任何 `--kimi`/`--deepseek` 样例参数（且未显式 `--source live`）切到完整 S1 样例集；`--source sample|live` 显式指定。`--report` 隐含 `--show --no-autohide`（截图/回归用）。
- `--show`、`--no-autohide`、`--source`、`--report` 与全部样例参数仅 DEBUG 生效；Release 忽略命令行、只走 live + 仅托盘启动。
- S4 DEBUG 参数：`--open settings|skills|login|menu`（可逗号多值，如 `--open menu` 在光标处打开菜单）；`--settings-max-height <dip>`（覆盖设置窗 90% 上限，验收滚动用）。`--login-host` 不是 DEBUG 限制：它在单实例互斥之前分派，设置窗按钮也会以 `--login-host --parent-pid <pid>` 拉起独立子进程。`--theme light|dark` 只强制本次运行的有效主题，不改变设置窗回填/保存值；未传 `--theme` 时启动读回隔离 settings 的 Theme。
- Live 探针路径由 `QUOTA_TRAY_PROBE_EXE` 提供（指向现有 `QuotaTray.exe` 或 FixtureProbe 的构建产物）；缺失/失败显示 `Fetch failed`，不弹窗、不回退到样例数据。
- 证据脚本（需先 `dotnet build avalonia` 与 `dotnet build spike/avalonia/tools/FixtureProbe`）：

```powershell
$env:PYTHONUTF8='1'
python spike/avalonia/evidence/s2/tools/verify_tray.py
python spike/avalonia/evidence/s2/tools/verify_motion.py
# 可选：隔离验证真实 Tauri 探针的无凭据路径
$env:QUOTA_TRAY_REAL_PROBE = '<existing debug quota-tray.exe path>'
python spike/avalonia/evidence/s3/tools/verify_live.py
# 资源测量：先按 REPORT.md 的 publish 命令生成 artifacts/publish/{fw,sc-single,sc-trim}
python spike/avalonia/evidence/s3/tools/measure_resources.py
# S4（隔离状态目录 .shots/s4；verify_theme 会短暂切换 HKCU AppsUseLightTheme 并在 finally 恢复）
python spike/avalonia/evidence/s4/tools/verify_settings.py
python spike/avalonia/evidence/s4/tools/verify_skills.py
python spike/avalonia/evidence/s4/tools/verify_layout_clamp.py
python spike/avalonia/evidence/s4/tools/verify_theme.py
python spike/avalonia/evidence/s4/tools/verify_ime_automation.py
python spike/avalonia/evidence/s4/tools/verify_login.py
python spike/avalonia/evidence/s4/tools/verify_windows.py
# S12 视觉回归（需先构建 Debug；capture 使用隔离状态目录/独立进程；S4 截图需已重生成）
python spike/avalonia/evidence/s12/tools/capture_s12_panels.py
python spike/avalonia/evidence/s12/tools/capture_s12_settings_selected.py
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/baseline.json --out spike/avalonia/evidence/s12/baseline.json --crops spike/avalonia/evidence/s12/baseline --expect fail
python spike/avalonia/evidence/s12/tools/verify_s12_visual.py --manifest spike/avalonia/evidence/s12/manifests/final.json --out spike/avalonia/evidence/s12/final.json --crops spike/avalonia/evidence/s12/final --expect pass
# 可选：owner 在场时手工 IME 补录（等待上屏 → 自动截图 + 脱敏日志；本次等待超时未取得输入）
python spike/avalonia/evidence/s4/tools/capture_ime_manual.py --timeout 240
```

- 托盘自动化说明：实验图标在 Windows 11 溢出面板里；`tray_controls.open_overflow` 用 `Shell_NotifyIconGetRect` 打开溢出，再按紫色双条像素定位图标做真实鼠标点击，不会去点子任务栏上生产版的固定图标。
- S4 证据脚本环境：设置状态默认走 `QUOTA_TRAY_AVALONIA_STATE_DIR`（脚本统一放 `.shots/s4/...`）；WebView2 PoC profile 走 `QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR`（脚本用 `.shots/s4/verify-wv2`）；Skills 证据用 `USERPROFILE` + `KIMI_CODE_HOME` 指向 `.shots/s4/...` 夹具目录，不读真实技能内容。
- S12 样例/证据：`--kimi` 新增 `all-three`（惰性样例：5-Hour 31% + Monthly 12% + Weekly 73%；`--report` 的 `options.kimi` 仍输出 `allthree`，属已知小差异）。S12 验证脚本离线读截图，输出 `baseline.json`/`final.json` 与标注图；捕获脚本与 S4 相同走隔离状态目录，不读真实账号数据。

## 7. 下一步（S5 已收尾；当前仅实验，产品化暂缓）

1. **S5 已按 owner 决定完成**：最终结论 **Go（仅实验）**。owner 明确「这个版本只做实验，我不限制体积和运行内存上限。」`REPORT.md` S5 是结论与原始测量的事实源，`PRODUCTIZATION.md` 已暂缓、仅归档，`evidence/s5/README.md` 是收尾复跑记录。开新对话先读本文件（尤其 §1/§2/§3/§7/§13）+ `REPORT.md`（S5 段与 §S5.4 观测记录）；核对 `git status -sb` 干净、与 `origin/spike/avalonia-demo` 同步、`dotnet build avalonia`（0 warning / 0 error）、Core 249 + App 46、四项目 `--locked-mode` restore 通过。
2. **没有待批的产品化/P0 动作**：不启动 P0/P1–P4，不拆登录宿主、不追 trim/AOT，不切主线、不改版本载体或 `release.yml`，不发版。`PRODUCTIZATION.md` 是已暂缓的原计划，不能当作当前门禁；`main`、`../quota-tray-slint`、版本号、`PLAN.md`、`CHANGELOG.md`、发布线与本机正式安装均未被本实验改动。
3. **体积/运行内存/启动不是门槛**：S4 体积（含 sc-trim NETSDK1175 失败）、AOT 未尝试、S3 的内存/启动数据都只作记录；不要因体积/内存阻断实验结论、要求拆分宿主或重做 AOT，除非 owner 另行决定产品化。
4. **若 owner 要继续实验**（不自动开始）：可选方向见 `REPORT.md` S5.6 —— ① 真实 DeepSeek 账号登录闭环实验（InPrivate → 捕获 → 校验 → 保存 → Refresh → Clear，不提交真实 token）；② 真实账号数据与轮询/失败退避实验；③ 多 DPI/多屏、TaskbarCreated 与 IME 独立录制；④ 如继续数据层，先处置 Core 里未接线的 C# raw parser（删除或纳入对等验证/接线）。具体选哪个由 owner 指定；仍不改 `main` 或发布线。
5. **未验证/残余不因收尾消失**：真实账号登录 UNVERIFIED、真实凭据 live 数据未在 Avalonia 壳验收、IME 独立录制缺失、多 DPI/多屏与 TaskbarCreated 未实机、周期轮询/退避/更新检查/本地 usage/清理 helper 未实现；S12 1px 灵敏度与次要状态覆盖限界见 `REPORT.md` S5.4 与 S12「已知限制 / 残余」。这些是实验事实，不阻断「仅实验」结论，也不表示产品化已通过。

## 8. 本轮安全/隔离说明

- 启动/刷新默认用 `QUOTA_TRAY_PROBE_EXE`；真实 Tauri 探针只在临时 `KIMI_CODE_HOME`/`APPDATA`/`LOCALAPPDATA`/`QUOTA_TRAY_APP_DATA_DIR` 且移除 `DEEPSEEK_*` 环境变量下运行，只产生无凭据的 `Not configured` 状态，证据中无真实账号数据。
- 所有有数据截图来自惰性 FixtureProbe（`full` 的数值是手写/既有 demo 样例；`tall` 的 18 行是压力夹具），文件名/报告均标注 fixture。
- `QUOTA_TRAY_AVALONIA_LOG` 仅 DEBUG 生效；记录生命周期/tooltip；不打印 token/凭据；Release 无日志。
- 未在真实 `%APPDATA%` 数据或凭证上做清理/删除操作（S12 也不涉及清理 helper）。
- **S4 隔离**：所有设置读写只落 `QUOTA_TRAY_AVALONIA_STATE_DIR`（证据脚本放 `.shots/s4/...`），默认才是 `%APPDATA%\QuotaTray-Avalonia`；`verify_settings.py` 断言真实 `%APPDATA%\QuotaTray\settings.json` 与 HKCU Run `QuotaTray` 前后未变。Skills 证据用夹具 `USERPROFILE`/`KIMI_CODE_HOME`，不读真实技能内容。WebView2 PoC 用独立 profile（`QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR`→`.shots/s4/verify-wv2`，默认 `%LOCALAPPDATA%\QuotaTray-Avalonia\WebView2`），不碰 `%LOCALAPPDATA%\com.shawnqi.quotatray`；token 从不落盘/进日志/进报告（探针只用假 token，断言证据与日志不含该值）。`verify_theme.py` 会短暂改 HKCU `AppsUseLightTheme` 并在 finally 恢复原值后读回确认。**IME 日志（S4 修复后）只记 `length/nonAscii/sha256_8`，不记原文**；`ime-manual-log.txt` 是修复前采集的手工测试日志（仅合成试验文本，无凭据）并已在 `ime-manual.json` 标明历史来源。截图抓取时临时把 backdrop 与目标窗先后置顶以隔离桌面其它窗口，抓后恢复。
- **S12 隔离**：`--kimi all-three` 仅使用 `SampleData` 的内存样例（5-Hour 31 / Monthly 12 / Weekly 73），无网络/凭据；S12 捕获脚本使用 `.shots/s12-verify/` 隔离状态目录与独立进程；最终证据仅来自惰性样例截图，不含真实账号数据。S12 重跑 S4/S2/S3 脚本沿用各自隔离环境；S2/S3 回归改写的历史证据已 `git restore` 还原，未混入提交。`evidence/s12/**` 与 `evidence/s4/**` 文本扫描无本机绝对路径、用户名或凭据；`annotatedCrops` 采用仓库相对路径。

## 9. 复现/证据脚本的依赖与环境

- Python 3.13 + Pillow（已在机器全局）；PowerShell 7（`measure-memory.ps1` 使用 `Get-CimInstance Win32_PerfFormattedData_PerfProc_Process`）。
- 截图背景由 `spike/avalonia/tools/backdrop_low.py`（普通非置顶纯色窗，留出任务栏）或 S1 的 `evidence/s1/tools/backdrop.py` 提供；`.shots/` 为 gitignored 临时产物，不入库。
- `artifacts/`（publish 产物）、`bin/`、`obj/` 均被 `.gitignore` 忽略；`packages.lock.json` 只提交正常 restore 状态（RID-less；`dotnet restore --locked-mode` 对 app/Core/Tests/Core.Tests 均通过）。注意 `dotnet publish -r win-x64` 会按 RID 改写 app/Core 锁文件（trim 还会加入 `Microsoft.NET.ILLink.Tasks`）；复跑 publish 前先把当前锁文件备份到 `.shots/`，publish 后拷回（不要用 `git restore`——S4 起 app/Tests 锁文件含 WebView2 的合法改动；还原到 HEAD 会丢掉它），不要把 RID/ILLink 改写带进正常构建的锁文件；`-p:RestorePackagesWithLockFile=false` 不能与已有锁文件并用（NU1005）。
- 未新增 `.github/workflows/ci-avalonia.yml`（计划中可选）；本轮没有从 CI runner 跑 Avalonia 构建/测试。
- S12 视觉回归额外依赖 Pillow + 标准库 + `WINDIR\Fonts\seguisb.ttf` 的 FreeType 自检（字体缺失时自检标记 `available=false` 并跳过，不影响 PASS/FAIL 的 app 断言）；无需网络或额外 NuGet。脚本按自身位置与 worktree 相对路径定位，不写本机用户绝对路径。

## 10. S4 完成记录（2027-01-02；下方 10.1–10.3 为当时启动清单，保留作历史）

> **已完成**：Owner 要求「继续 Avalonia 实验 S4」并同意委派独立只读审查（`s4-reviewer`，`dsh-opencode-go/deepseek-v4.1-flash`，effort=max，加载 `code-review`）。S4 结果：设置窗、Skills 窗、运行时主题切换、中文 IME 手工实测（owner：候选窗/上屏/退格/Esc 全部正常）、WebView2 登录 PoC 功能/高风险面均 PASS；独立审查结论与处理见 §11。**owner 后续肉眼自测发现 2 项视觉缺陷（§12），已由 S12 修复并复核通过（见 §12.1）**；真实账号登录未做，标 UNVERIFIED。下面 10.1–10.3 是交接时的落点提示，已按实际实现完成；实现与证据以 `REPORT.md` S4 段为准。

### 10.1 先核对基线

- worktree `../quota-tray-avalonia`、分支 `spike/avalonia-demo`，`git status -sb` 干净、与 `origin` 同步；最新提交 `d7237a3`（若新对话中已有新提交，以 `git log` 为准）。
- `dotnet build avalonia`（0 warning / 0 error）、`dotnet test avalonia/QuotaTray.Avalonia.Core.Tests`（196）、`dotnet test avalonia/QuotaTray.Avalonia.Tests`（31）。`dotnet restore` 用正常 RID-less 锁文件；`--locked-mode` 对 app/Core/Tests 应通过。
- 当前 app 结构：`App.axaml.cs`（主题在启动时一次性设置、创建 MainWindow/MenuWindow/AppController；**不设 `desktop.MainWindow`**，`ShutdownMode=OnExplicitShutdown`）、`AppController.cs`（托盘 + 菜单 + live 刷新循环）、`MainWindow.axaml(.cs)`（面板、动效、尺寸/夹取）、`MenuWindow.axaml(.cs)`（188px 菜单，Settings/Skills 目前是禁用占位）、`Models/PanelDataFactory.cs`、`QuotaTray.Avalonia.Core`（196 测试的纯逻辑库）、`QuotaTray.Avalonia.Tests`（31 测试）。

### 10.2 S4 要做的四件事（按风险/依赖排序）

1. **设置窗（404 宽）**：
   - 视觉/几何按原始计划：404 宽、透明留白 28、卡片 12 圆角/1px hair/阴影、内容高 + 56、工作区居中、窗口高不超过工作区 90%、卡片内滚动且标题栏固定；同样 `DwmSetWindowAttribute(33, 1)`。可抽公共窗口壳/样式，避免破坏现有面板。
   - 三行设置：Theme（system/light/dark）、Refresh interval、Auto-start + `Save settings`。保存**只写隔离目录** `%APPDATA%\QuotaTray-Avalonia\settings.json`（可加环境变量覆盖测试目录；字段名与现版 `settings.json` 兼容，便于未来迁移）；重启读回。**绝不写真实 `%APPDATA%\QuotaTray` / HKCU Run**；不要接真实自启注册表。
   - 计划要求的「手工粘贴输入框」用于 **中文 IME 实测**：按计划加入一个可输入的文本框（可只做测试粘贴框、不保存真实凭证，或保存到隔离测试文件且明确标注试验用途）；必须由 owner/人工在真实输入法下实测中文候选、上屏、删除、Esc 取消，截图/录屏与文字记录证据。**不要把真实 token 提交/写进 repo。**
2. **Skills 窗（404×520，按时间可作可选项）**：只读三根目录并展示；规则参考 `src-tauri/src/skills.rs` / `quota-core::skills`，当前仓库有省事实现可参考。不要写任何 Kimi 配置。
3. **主题即时切换**：当前 `App.OnFrameworkInitializationCompleted` 仅启动时按 `options.Theme` 设 `RequestedThemeVariant`；S4 需让四个窗口随系统 Light/Dark 运行时切换（先核实 Avalonia 12 的 `PlatformSettings`/主题变更事件，是否需要订阅 `ColorValuesChanged` 并更新 `RequestedThemeVariant`；现有 Tokens 用 `ThemeDictionaries` + `DynamicResource`，应可直接切换）。记录运行时切换实测结果。
4. **WebView2 登录 PoC（高风险）**：
   - 用 `Microsoft.Web.WebView2` NuGet（先查本机缓存/确认版本），宿主可为独立 Win32/WinForms 子进程或 Avalonia `NativeControlHost`；参考 `src-tauri/src/login.rs` 的 InPrivate、同源 `/api/v0/users/current` Bearer 候选、取消导航捕获、版本头、`x-app-version`/usage base 学习与「不发 IPC」；PoC **不要求完整保存/验证/清理登录集成**。
   - 必须有：能打开 console、能在不侵入页面的前提下捕获一个候选（或用自有 hook 合成 sender 证明通道，同时说明真人登录未测部分）、登录窗无 Tauri IPC/不把 token 写入 repo/日志。
   - 真实账号登录需要 owner 手动参与；若本轮无法完成真人登录，如实标 `UNVERIFIED`，不要把合成 sender 说成真人登录通过。

### 10.3 现有代码挂点/约束（避免踩坑）

- **打开子窗口与失焦抑制**：`MainWindow.SetChildWindowOpen(true)` 已预留（S2/S3 未使用）；打开设置/Skills 前调用 true、关闭后 false。主窗 `Deactivated` 现在会直接 `HidePanel()`；请参考 `src-tauri/src/panel.rs::collapse_after_settings_close` 的 150ms 收尾逻辑，子窗关闭后按需隐藏/保留面板。子窗自己的失焦/Esc/Alt+F4 行为按 PLAN §4/§7 参考实现。
- **菜单/页脚接线**：`MenuWindow` 的 `SettingsItem`、`SkillsItem` 目前只有禁用样式；启用并加事件（`SettingsRequested`/`SkillsRequested`）。`MainWindow` 的 `SettingsAction` 目前占位（无事件）；其余页脚 Console/Refresh/Exit 已接好。`AppController` 持有两窗口，可新增打开/关闭与 `_suppressAutoHide` 协调。
- **窗口主题**：`MenuWindow`/`MainWindow` 的卡片颜色用 `DynamicResource`；新窗口请沿用 `Styles.axaml` 的 tokens/类。不要写死 hex。
- **托盘/菜单自动化**：`spike/avalonia/tools/tray_controls.py` 的 `open_overflow`/`accent_center` 针对紫色双条图标与当前 225% 屏（右工作区 2880×1692）；新窗口截图可复用 `backdrop_low.py`；`verify_tray.py`/`verify_motion.py` 可作为点击/断言写法参考。
- **调试参数**：`--show`、`--no-autohide`、`--source sample|live`、`--theme`、`--tab`、样例状态、`--report` 仅在 DEBUG 生效；`--report` 隐含 `--show --no-autohide`。Release 忽略参数。`QUOTA_TRAY_AVALONIA_LOG` 仅在 DEBUG 生效，不记录凭据/token。所有这些都不应被新代码破坏。
- **单实例/探针**：`Program.Main` 在 Avalonia 前拿 `Mutex("QuotaTray.Avalonia.SingleInstance")`；`AppController` 在 live 模式用 `ProbeClient` 跑现有 `QuotaTray.exe --test-fetch/--test-deepseek`。S4 不要改单实例名、不要读真实凭证文件或真实 `%APPDATA%\QuotaTray` 设置；本地数据清理 helper 明确不做。
- **面板尺寸/动效**：`RefreshNaturalLayout` 用第一次折叠 pane 测得的 `_cardChrome`（header/footer/边框）缓存，再按当前 pane 自然高与工作区夹取；窗口保持底部右下锚定。新窗口请复用已核对的几何/动效规则（`Platform/Motion.cs` 的 cubic-bezier、`ScreenPlacement.cs`、DWM 调用）。
- **测试/证据**：新纯逻辑（settings 读写/隔离、主题映射、skills 解析等）加 App 测试；手动 IME/WebView2 证据写 `REPORT.md` 和 `spike/avalonia/evidence/s4/`（并更新 HANDOFF、提交推送）。截图/文档不要含真实账号数据或本机绝对路径。
- **构建/锁文件**：`dotnet publish -r win-x64` 会改写 app/Core 的 `packages.lock.json`（trim 还会加 ILLink）；publish 后 `git restore` 还原锁文件。体积/trim 结论见 REPORT；若要产品化需要处理 trim IL2026、决定是否依赖 .NET 10 运行时，这些属 S5/产品化讨论，不在 S4 里顺手改发布线。

---

## 11. 独立审查与处理（S4，2027-01-02）

- **审查员**：按 owner 选择委派只读 subagent `s4-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review`，证伪导向）；未修改任何文件。
- **首轮结论**：**Request Changes** —— Critical 0 / High 0 / Medium 2 / Low 6 / Nit 1：M-01 设置/Skills 卡片 `ClipToBounds` 裁掉阴影；M-02 `ActiveTab` 不随真实 tab 切换落盘且 DEBUG `--tab` 被 Save 回写；L-01 测试项目构建新增 MSB3277；L-02 `--no-autohide` 被“关闭 Settings 后 150 ms 收起”绕过；L-03 theme 证据的 skills 截图留白泄漏桌面窗口内容；L-04 登录报告把源码不变量当测量、`usageRequestShapeSeen` 未被任何证据覆盖；L-05 手工 IME 缺独立录制证据；L-06 IME 测试框把原文写入 DEBUG 日志；N-01 分段控件不支持键盘。
- **处理**（全部已修复并复跑证据）：M-01 去掉两窗 Card 的 `ClipToBounds`，脚本断言阴影留白亮度（浅 121.3→127.3、深 109.4→127.3），重截全部图片；M-02 `MainWindow.TabChanged` → `AppController.OnTabChanged` 只把 ActiveTab 原子落盘，Save 保留已持久化 ActiveTab，`--tab` 强制值不回写，`verify_settings.py` 真实点击 DeepSeek tab + 重启 + 强制 tab 后 Save 三项验证；L-01 `avalonia/Directory.Build.targets` 统一丢弃未用 WebView2 WPF 引用，app/Release/Tests rebuild 全部 0 warning；L-02 `DisableAutoHide` 时收起判定短路 + `verify_windows.py` 新用例；L-03 抓图前后置顶 backdrop/目标窗并断言留白角像素（#7A8088±14），theme/skills/settings/layout 截图重生成；L-04 报告字段改名为源码不变量并显式注明，probe 增加第二次不带 probe 标记的同源 usage fetch，`usageRequestShapeSeen=true` / `usageRequestAppVersion=poc-probe-version` 纳入 PASS 条件，`verify_login.py` 同步；L-05 `ime-manual.json`/`REPORT.md` 已把证据等级降级为「owner 自述确认 + 修复前日志，无候选窗/手工态截图或录屏」，补录脚本 `capture_ime_manual.py` 等待 240 s 未取得输入（owner 回应时窗口已超时关闭）；L-06 IME 日志改为 `length/nonAscii/sha256_8`，UI 增加 never paste real credentials 提示，自动化断言原文不在日志；N-01 分段格 Focusable + 方向键/Home/End/Space/Enter + focus 样式（未自动化）。另补测发布影响：fw 30.82 MB（需 .NET Desktop Runtime）、sc-single 146.82 MB、sc-trim 因 NETSDK1175 失败（`evidence/s4/publish-size.json`）。
- **复审**：`s4-reviewer` 只读复审结论 **Approve**：首轮 9 项全部 Closed，无 Critical/High/Medium 回归；新发现 N-1 Low（`SwitchTab` 等高中断分支漏发 `TabChanged`）、N-2 Nit（probe 等待/超时条件未含 `_usageRequestSeen`）、N-3 Nit（HANDOFF 占位/状态与 REPORT 措辞）。N-1/N-2 已修（补发 `TabChanged`；等待与超时条件/文案含 usage 标志），N-3 已随提交处理（替换本文件哈希占位并确认 worktree 干净；REPORT 改为「非裁切窗图」）。修复后主审复跑：Debug/Release/Tests rebuild 0 warning、Core 249 + App 36、S4 七个脚本全 PASS、S2/S3 回归 exit 0（`verify_tray.py` 一次启动时序 flake 后重跑 PASS）。

---

## 12. Owner 肉眼自测发现（2027-01-02，已修复并复核 PASS）

> Owner 在自己测试时肉眼发现两个 **S4 视觉缺陷**；S4 的自动化证据（几何/像素/token 断言 + 独立代码审查）都没有覆盖到，因此 S4 功能/高风险面 PASS 不变，视觉验收当时记为「待修后复核」。以下现象、根因线索与建议修法由主审核对源码/截图后记录；**两项已于 2027-01-02 由 S12 修复并复核 PASS，结果见 §12.1（原文保留作缺陷记录）。**

1. **面板数字底部被裁切**（owner 肉眼）
   - 现象：大号数字（Kimi “31 %” / “12 %” / “99.5 %”、DeepSeek 余额 “¥45.44” 等同用 `num` 样式的数字）底部曲线/overshoot 像被一条水平线切平；可放大 `evidence/s4/theme-light-panel.png` 的 “31 %”/“12 %” 看到底缘与 “1” 的基线齐平、缺少自然的底部弧线/抗锯齿。该现象在现有证据截图里已存在，但 S1/S4 的几何/token 断言没检测字形 ink 边界，S4 之前也没人肉眼对照。
   - 可能根因：`Themes/Styles.axaml` 的 `TextBlock.num` 与 `num-placeholder` 照抄 CSS 设了 `LineHeight=31.5`（FontSize=30，CSS `line-height:1.05`）。Chromium 不会按行盒裁剪字形 ink；Avalonia/Skia 的 TextLayout/TextBlock 可能把字形底缘裁到行高/布局框内。`num-unit`（% 符号）与 DeepSeek 的 `mcost`/`row-value` 是否受影响需一并检查。
   - 建议排查/修法：最小复现（临时去掉或放大 `LineHeight`、或改 `MinHeight`/加 `Padding` 留出 overshoot），用同尺寸截图对比；修正后需保持与 Tauri 相同的视觉位置和间距（可通过负 margin 抵消多出的行高），并重跑高度回归（去掉/增大行高可能改变 pane 自然高，影响 S1/S2/S3 已记录的窗口高度与 `Evidence` 数字；若有意改变高度需更新 REPORT 对照并说明）。
   - 验收建议：浅/深主题下所有 `num` 数字底缘完整（无水平切口）；与主仓库 Tauri 参考 `docs/screenshot-light.png` / `demo/ui-demo.html` 肉眼对照；重生成 `theme-*-panel.png` 等证据；`dotnet test` + S2/S3/S4 回归脚本通过。

2. **设置窗分段选项标签未居中**（owner 肉眼）
   - 现象：设置窗 Theme（System/Light/Dark）与 Refresh interval（1/5/10/30 min）分段格里文字靠左，不在格内水平/垂直居中；`evidence/s4/settings-light.png` 可直接看到。
   - 根因（已核对源码）：`Views/SettingsWindow.axaml` 的 7 个 `Border.seg-cell` 里的 `TextBlock.seg-item` 没有设对齐；`Themes/Styles.axaml` 的 `TextBlock.seg-item` 也没有 alignment setter，TextBlock 默认左对齐。对比：面板 tab 的 TextBlock 显式写了 `HorizontalAlignment="Center" VerticalAlignment="Center"`（`MainWindow.axaml`），所以面板正常、设置窗左偏。Tauri CSS `.seg .seg-item { display:flex; align-items:center; justify-content:center; }` 即水平+垂直居中。
   - 建议修法：给设置窗 7 个 `TextBlock.seg-item` 加 `HorizontalAlignment="Center" VerticalAlignment="Center"`，或在 `Styles.axaml` 的 `TextBlock.seg-item` 统一加水平/垂直居中 setter（面板已显式设置，不受影响）；顺带检查 Skills/其它标签/按钮文本是否有同类对齐偏差。
   - 验收建议：Theme 三分段与 Refresh interval 四分段的文字在各自格内水平+垂直居中（浅/深主题、选中/未选中都对齐）；重生成 `settings-light.png` 等并肉眼对照 Tauri 参考。

**关于「UI 能不能和 Tauri 版完全一致」**：不建议承诺与 Tauri（WebView2/Chromium）**逐像素一致**——Tauri 用 HTML/CSS 排版与 Chromium 字体 shaping，Avalonia 用 Skia/HarfBuzz 自绘文本；字形度量/抗锯齿、`line-height` 语义、flex 布局、`-webkit-line-clamp`、滚动条样式等都要手工做等价实现，像素级差异会长期存在（S1 已记录字体/数字度量 ±1–2 DIP 的抗锯齿容差）。但「结构/几何/token/层级一致、肉眼无缺陷」是可达到的；上面两项是**实现缺陷**（少了对齐 setter、行高裁切），不是引擎做不到。S12 已把「肉眼视觉验收清单」（大号数字底缘、分段标签居中、选中/未选中、浅/深主题、三窗口次卡）落实为可复现视觉回归，以「视觉一致性」而不是「像素完全一致」作为 Go 条件；S4 视觉验收结论已更新为 PASS。

### 12.1 修复与复核结果（2027-01-02，PASS）

- **状态**：两项缺陷均已修复；S12 视觉回归 baseline FAIL（14/14 数字目标、28/28 标签）→ final PASS（数字 38/38、mcost 18/18、`%` 24/24、小字 102/102、标签 42/42、all-three 12/12、选中覆盖 complete）；两轮独立只读审查（首轮 Request Changes → 返工 → 复审 Approve）；S4 视觉验收 **PASS**。代码+测试+证据提交 `b334797`；完整证据 `evidence/s12/README.md`、`final.json`，摘要 `REPORT.md` S12 段。
- **数字裁切根因与修法**：`LineHeight=31.5` 的布局盒底部高于 baseline 约 0.87 DIP，Avalonia/Skia 按盒底裁掉 ink 底部 2–3 px（225%）。`.num` 改为纯字体样式；新增 `.num-big`（LineHeight=40 + Margin 0,0,0,-8.5）由 30 DIP 使用点（Kimi 主卡/cache、DeepSeek 余额）显式使用，行占位仍 31.5 DIP；`num-placeholder` 保留 40 行盒，调用方把底 margin 调为 2.5 DIP；16 DIP 次卡只使用 `.num` + 本地 LineHeight=19.2，无补偿。
- **分段标签**：`SettingsWindow.axaml` 7 个 `seg-item` 显式加水平+垂直居中（与面板 tab 一致）；浅/深、选中/未选中全查（新增 Light+1min、Light+30min 选中态截图）。
- **复审返工 H-1/H-2**：H-1 把补偿从共享 `.num` 移出，避免压扁 16 DIP 次卡数字（修复后值盒高 19.556 DIP、值盒底→bar 7.111 DIP、次卡高 50.222 DIP）；H-2 把 `QuotaHost` 从无 RowDefinitions 的 Grid 改为 StackPanel，修复 live managed 三窗口时 Weekly 次卡与主卡重叠（新增 `--kimi all-three` 与测试；窗高 608.0 DIP、主卡 notes 底→次卡发丝线 clear gap 14.222 DIP）。App 测试 36→46，Core 249；7 个样例高度与 S4 设置窗 675 DIP 均不变。
- **残余限制**：视觉判据按 225% + Segoe UI 标定，约 1 px 轻微裁切可能漏检；placeholder/wallet/legacy/no-key/error 的逐像素证据在 gitignored 探针与 S1–S4 回归中，未进 tracked manifest；`--report` 的 `options.kimi` 对 all-three 输出 `allthree`；真实 live 账号截图与真实登录仍 UNVERIFIED。详见 REPORT S12「已知限制 / 残余」。

---

## 13. S5 结论与交接记录（2027-01-02，PASS / Go（仅实验））

- **最终结论**：**Go（仅实验；不进入产品化）**。Avalonia 12.2.2 / .NET 10 壳通过 S0–S4 与 S12 的全部实验验收；owner 明确「这个版本只做实验，我不限制体积和运行内存上限。」因此不启动产品化、不切发布线，体积/运行内存/trim/AOT 不再作为实验门槛。**本结论不批准切主线、替换发布资产或发版。**
- **阶段汇总**：S0 PASS、S1 PASS、S2 PASS、S3 PASS、S4 PASS（视觉缺陷经 S12 修复复核）、S12 PASS、S5 PASS；逐项证据与边界见 `REPORT.md` S5.1–S5.4 与文末证据索引。实验成功标准中，S0–S3 全绿；S4 的 IME 按 owner 实测记 PASS（证据等级：owner 自述 + 修复前日志，无独立录制）；WebView2 PoC 通道 PASS，真实账号登录 UNVERIFIED（S4 原始验收仅要求 PoC，因此 PoC 记 PASS，但不等于产品登录验收）。
- **测量对照（不同分支/日期，仅读数量级；详见 REPORT S5.3）**：Tauri 1.0.4 基线约 7.2 MB、10 进程、空闲 147–205 MB；Slint 2026-11-21 记录约 25.0 MB、1 进程、空闲 81–82 MB / 面板后约 122 MB；Avalonia S3 无登录宿主 fw 27.65 MiB、sc-trim 37.55 MiB（带 IL2026），S4 当前 fw 29.39 MiB（30.82 MB）、sc-single 140.02 MiB（146.82 MB）、trim 失败；S3 构建实测托盘就绪 0.698 s（Release fw，n=5）、空闲 43.2 MB / 面板打开 108.4 MB（private working set，n=3）、稳定态 1 进程。**owner 未设体积/内存上限，这些是观测记录而非门槛；启动有实测但缺 Tauri/Slint 对照；S4 当前构建未复测内存/启动。**非同时段受控基准。
- **后端重复实现（复核发现，已记录）**：Core 从 S3 起已有 `KimiQuotaParser.cs`（526 行）与 `DeepSeekParser.cs`（803 行）两份 raw payload 解析移植，共 59 个解析测试；live 路径只用 `ProbeClient → ProbeJson`，raw parsers 仅测试引用、未接线。当前仅实验不因此阻断；若继续数据层实验或未来产品化，需先决定删除或纳入对等验证/接线，不能双事实源并存。
- **交付物**：`spike/avalonia/REPORT.md`（S5 最终汇总与三方对照）、`spike/avalonia/PRODUCTIZATION.md`（原产品化计划草案，**已按 owner 决定暂缓、仅归档**）、`spike/avalonia/evidence/s5/README.md`（收尾验证记录）、本文件。S5 未改产品代码、`main`、版本载体、`release.yml`、issue 模板或 `../quota-tray-slint`。
- **S5 收尾验证**：在当前代码状态（`7faefd8`）复跑 build **0 warning / 0 error**、Core **249 passed**、App **46 passed**、四项目 `restore --locked-mode` 通过；S12 离线复验写入 `.shots/s5/`，final **PASS**（38/38 数字、42/42 标签、12/12 all-three、36 张标注图）、baseline 仍 **FAIL**（14/14 数字、28/28 标签）；tracked 的 S4/S12 证据未覆盖。命令与结果见 `evidence/s5/README.md`。
- **独立复核**：首轮 Request Changes（1 High + 3 Medium + 5 Low + 1 Nit）已全部核对并修复；复审 Approve；owner 决定后的文档修订复核见 §13.1。
- **owner 决策 / 下一步**：owner 已决定本版本只做实验、不限制体积和运行内存上限；无待批的产品化/P0 动作，`PRODUCTIZATION.md` 暂缓，不进入产品化/发布。若继续实验，由 owner 从 `REPORT.md` S5.6 的可选方向中指定（不自动启动）。见 §7。

### 13.1 独立复核结果

- **审查员**：`s5-reviewer`（只读 subagent，`dsh-opencode-go/deepseek-v4.1-flash`，effort=max，加载 `code-review`，证伪导向）；未修改文件。任务板 `task-1`。
- **首轮：Request Changes** — Critical 0 / High 1 / Medium 3 / Low 5 / Nit 1（High：Core 已有 C# 移植的 raw payload parsers 1,329 行/59 测试未接线，产品化计划误述后端现状；Medium：S3 MiB 与 S4 MB 混用导致增量错误、S3/S4 内存启动口径未区分、AOT 漏项；其余为启动表述、P2/P3 门禁不一致、提交前状态/占位、G0 门禁不一致、残余漏列与版本归属 Nit）。
- **处理**：全部 10 条已核对并修复；完整逐条记录见 `REPORT.md` S5.8。关键数字已改为同口径增量（fw +1.74 MiB / +1.83 MB、sc-single +42.35 MiB / +44.41 MB）；AOT 已纳入 P0.1/G0.1；raw parser 已写入后端现状与 P0.2 处置要求。
- **复审：Approve**。`s5-reviewer` 只读复核确认首轮 10 条全部 Closed，未发现新矛盾或事实错误；仅提一条非阻塞 Nit（fw 增量按显示值差 +1.74 MiB、按未舍入原始字节差约 1.745 MiB），已采纳并改措辞/加原始字节说明。完整记录见 `REPORT.md` S5.8；交付物已提交（`2f95a8b`）。
- **owner 决定后的修订（2027-01-02）**：owner 明确本版本只做实验、不限制体积和运行内存上限；已把结论改为 Go（仅实验）、移除体积/内存/trim/AOT 门槛并暂缓 `PRODUCTIZATION.md`。
- **修订复核：Approve**。`s5-reviewer` 独立只读复核确认：活跃结论统一、无旧门槛/条件 Go/P0 残留、原始测量/证据/历史审查/原计划未被不当改写、无误称产品化获批；仅 4 条非阻塞措辞 Nit（已全部采纳，详见 `REPORT.md` S5.8.1）。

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
