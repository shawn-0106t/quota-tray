# S1 面板 POC — 实现、证据与差异说明（NOTES）

- 分支：`spike/avalonia-demo`（未提交；由 lead 统一提交）
- 日期：2027-01-01
- 负责人：panel-dev（task-1）
- 结论：**S1 验收项在本机全部实测通过**；已知差异与未验证项见 §9，不虚报。
- 运行环境：Windows 11 build 26300；.NET SDK 10.0.405；Avalonia 12.2.2（`Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent2`）+ `AvaloniaUI.DiagnosticsSupport` 2.2.3；主屏物理 2880×1800、225%（DPI 216、Scaling 2.25），主屏工作区物理 (0,0)–(2880,1692)；截图时系统 `AppsUseLightTheme = 0`（Dark）。

> 证据文件都在 `spike/avalonia/evidence/s1/` 下；JSON 为物理像素与 DIP 实测值，不含本机绝对路径。

---

## 1. 交付文件

### 1.1 `avalonia/` 应用代码（本任务修改/新增）

| 文件 | 作用 |
|---|---|
| `avalonia/Themes/Tokens.axaml` | Light/Dark `ThemeDictionaries`：15 个色 token + `CardShadow`（对应 `src/theme.css`）；字体回退链 `AppFontFamily` |
| `avalonia/Themes/Styles.axaml` | PLAN §3.3 字阶与 §3.4 组件样式（只引用 token 资源；`FontFeatures=tnum`） |
| `avalonia/Themes/Icons.axaml` | 从 `index.html` 四个 footer SVG 生成的 `StreamGeometry` 资源（Console/Refresh/Settings/Exit） |
| `avalonia/Controls/MeterBar.cs` | 胶囊进度条控件（4px / 3px；值 0–100，轨道/填充由样式 `MeterBar.meter` 提供） |
| `avalonia/Models/PanelData.cs` | `KimiPanelData` / `DeepSeekPanelData` 与子记录（视图数据契约，S3 注入点） |
| `avalonia/Models/QuotaLayout.cs` | `quotaLayout()` 的 C# 移植（5-hour / Monthly / Weekly、legacy 顺序、空占位、副行 Weekly） |
| `avalonia/Models/TextFormat.cs` | 最小格式化：`Money`、`Tokens`（999,950 边界）、`HitRate`、`Percent`、`Count`（对应 `src/format.ts`） |
| `avalonia/Models/SampleData.cs` | S1 样例数据（demo/ui-demo.html 值 + `kimi_usages_managed_mixed.json` 钱包值），无网络/凭证 |
| `avalonia/Views/MainWindow.axaml(.cs)` | 424 宽透明无边框置顶窗、卡片、header、分段 tab、footer、测高/锚定、DWM 属性、`--report` |
| `avalonia/Views/KimiPane.axaml(.cs)` | Kimi：读数卡（动态构建）、Cache、Decode、Extra usage（含月限额子块）、CLI 行 |
| `avalonia/Views/DeepSeekPane.axaml(.cs)` | DeepSeek：余额块、模型行、hint、合计行 |
| `avalonia/Platform/NativeMethods.cs` | P/Invoke：`DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND)`、`GetDpiForWindow` |
| `avalonia/AppOptions.cs` | DEBUG-only CLI 参数解析（缺省=真实默认） |
| `avalonia/App.axaml(.cs)`、`avalonia/Program.cs` | 资源合并、Fluent2Theme、主题设置、启动参数、错误退出码 |
| `avalonia/QuotaTray.Avalonia.csproj` | 原有包版本不变；新增默认编译排除 `QuotaTray.Avalonia.Core/**` 与 `QuotaTray.Avalonia.Core.Tests/**`（这两个目录是其他队友并行创建的独立项目，本任务**未改动**其内容，也未加 ProjectReference） |
| 删除 `avalonia/MainWindow.axaml(.cs)` | 模板占位窗由 `Views/MainWindow.*` 取代 |

未触碰：`src/**`、`src-tauri/**`、`demo/**`、`PLAN.md`、`HANDOFF.md`、`AGENTS.md`、`spike/avalonia/REPORT.md`、`spike/avalonia/HANDOFF.md`、Core 项目。

### 1.2 证据与工具（`spike/avalonia/evidence/s1/`）

| 路径 | 内容 |
|---|---|
| `*.png`（17 张） | 真实屏幕截图：15 个状态矩阵 + 2 张点击交互截图（见 §4） |
| `geometry/<state>.json` | 每次启动由 `--report` 写出的 DIP 几何、主题变体、屏幕缩放/工作区、窗口位置、DWM HRESULT |
| `geometry/window-facts.json` | 15 次运行的 Win32 实测（`GetWindowRect`/`GetClientRect`/样式/DWM 属性 33 回读/捕获偏移） |
| `geometry/browser-reference.json` | 同一套样例在 headless Edge + 仓库自带 `src/theme.css`/`src/main.css` 下的高度对照 |
| `geometry/token-parity.json` | `theme.css` ↔ `Tokens.axaml` 16 项 token（含 shadow）逐项校验 |
| `geometry/pixel-analysis.json` | 15 张截图的像素级分析（paper、合成 token 色计数、四角、hair 边、进度条带、分段控件 bbox） |
| `geometry/window-verification.json` | 阴影/透明差分（静态纯色背板）与真实鼠标点击切 tab 验证 |
| `tools/capture_states.py` | 复现全部状态截图 + Win32 facts（Pillow，Per-Monitor-V2 aware） |
| `tools/browser_reference.py` + `tools/browser_reference.html` | 复现浏览器参考高度（运行时探测 Chrome→Edge） |
| `tools/verify_tokens.py` | token 校验 + 视图/样式硬编码色字面量检查 |
| `tools/analyze_pixels.py` | 复现像素级分析（依赖上面的截图与 JSON） |
| `tools/verify_window.py` + `tools/backdrop.py` | 复现阴影/透明差分与点击验证 |

---

## 2. 启动与状态选择

```powershell
# 在 worktree 根目录
dotnet build avalonia
dotnet run --project avalonia
# 或直接运行构建产物（DEBUG）：
avalonia\bin\Debug\net10.0-windows\QuotaTray.Avalonia.exe --theme dark --tab kimi --kimi managed
```

缺省（无参数）即真实默认：**跟随系统主题 + Kimi tab + Kimi managed + DeepSeek four**。不会写任何配置/状态文件，不访问网络、不读凭证。

| 参数 | 取值 | 说明 |
|---|---|---|
| `--theme` | `system`（默认）\|`light`\|`dark` | `system` = `RequestedThemeVariant=Default`，跟随系统；`light`/`dark` 仅 DEBUG 强制 |
| `--tab` | `kimi`（默认）\|`deepseek` | 初始活动 tab |
| `--kimi` | `managed`（默认）\|`wallet`\|`legacy`\|`empty` | Kimi 样例状态 |
| `--deepseek` | `four`（默认）\|`no-key`\|`error` | DeepSeek 样例状态 |
| `--report <path>` | 文件路径 | DEBUG 诊断：`Opened` 后约 700ms 写出实测几何 JSON（同一次运行也照常显示窗口） |

- **仅 DEBUG**：`AppOptions.FromCommandLine` 在 Release 下直接返回 `Default`，不解析任何参数（代码路径检查；Release 未单独实跑，见 §9）。
- DEBUG 下未知参数/缺值 → `stderr` 输出 `quota-tray-avalonia: ...` 并以退出码 2 结束（不弹对话框）。
- 样例数据来源：Kimi 的 cache/decode/CLI 数值与 DeepSeek 四模型数值取自 `demo/ui-demo.html` 的样例脚本（与 README 截图同值）；`--kimi wallet` 的 ¥10.00 / ¥12.00 / ¥100.00 由 `src-tauri/tests/fixtures/kimi_usages_managed_mixed.json` 的 `amountLeft=1000000000`、`monthlyUsed.priceInCents=1200`、`monthlyChargeLimit=10000` 换算；其余为手写占位。不含真实 token 或账户数据。

### 状态矩阵（截图脚本 `capture_states.py` 使用同一组参数）

| 状态名 | 参数 | 内容 |
|---|---|---|
| `kimi-managed` | `--tab kimi --kimi managed` | 5-HOUR 31% + MONTHLY 12%（4px 条、倒计时）；CACHE 7D · LOCAL 99.5% / 3,169 requests · scanned 16:42；CACHE TODAY 99.7% / 807 requests；Decode 135.8 tok/s + First token 1.04 s · 3,166 calls；Extra usage `No data`；Kimi Code CLI `0.39.1` + `Update` chip；stamp `Updated 16:42` |
| `kimi-wallet` | `--tab kimi --kimi wallet` | 同 managed，但 Extra usage `¥10.00` + 月限额 4px 条（12%）+ `Used ¥12.00 this month / ¥100.00 limit` |
| `kimi-legacy` | `--tab kimi --kimi legacy` | 旧套餐：**WEEKLY 12% 在左、5-HOUR 31% 在右**（无 Monthly）；cache/decode/Extra `No data` 同上；CLI `0.39.1` 无 Update chip |
| `kimi-empty` | `--tab kimi --kimi empty` | 无窗口：中性 `--` 大占位；无 cache/decode；Extra usage `--`；CLI `Not detected`；stamp `Not configured`（中性） |
| `deepseek-four` | `--tab deepseek --deepseek four` | 余额 `¥45.44` / `Available` / `Granted ¥0.00 · Topped up ¥45.44`；4 个模型行（名称、金额、token 占比条、`tokens · cache`、today；V3.2 的 `cache 58.4%` 为红；第 4 行 `cache --`）；合计 `This month ¥44.40 · 897M tok` / `today ¥6.85` |
| `deepseek-no-key` | `--tab deepseek --deepseek no-key` | 余额 `--`、状态 `Not configured`（中性）、说明 `API key not set`；红 hint `Usage token not configured`；stamp `Not configured`（中性）；无合计行 |
| `deepseek-error` | `--tab deepseek --deepseek error` | 余额照常 `¥45.44 / Available`；红 hint `Usage fetch failed — retrying in 30s`；stamp `Fetch failed`（红）；无合计行 |

---

## 3. 实现要点（与 PLAN §3/§4 的对应）

- **窗口**：`Width=424`、`SizeToContent=Height`、`WindowDecorations=None`、`CanResize=False`、`ShowInTaskbar=False`、`Topmost=True`、`WindowStartupLocation=Manual`、`TransparencyLevelHint=Transparent`、`Background=Transparent`；内容根 `Shell` 透明，卡片 `Border Width=368 Margin=28 HorizontalAlignment=Center VerticalAlignment=Bottom`、`CornerRadius=12`、`BorderThickness=1`、`Background={DynamicResource PaperBrush}`、`BorderBrush={DynamicResource HairBrush}`、`BoxShadow={DynamicResource CardShadow}`。卡片**不设** `ClipToBounds`，阴影不被自身裁切。
- **高度**：`SizeToContent=Height` 令窗口高度 = 卡片 desired height + 上下 28 DIP 留白（= 内容 + 56）；`Card.Bounds.Height` 写入 `--report`。选中 tab 的 pane 是唯一 `IsVisible=true` 的 pane，另一 pane 不参与布局（等价于 main.ts 的单 pane 测高）。
- **锚定**：`PinToWorkArea()` 在 `OnOpened` 与 `SizeChanged` 时执行：`s = Screens.Primary.Scaling`，`wa = Screens.Primary.WorkingArea`（物理像素），`h = ClientSize.Height`（DIP），`X = round(wa.Right − (424 + 12 − 28)·s)`，`Y = round(wa.Bottom − (h + 12 − 28)·s)`，以 `Window.Position`（物理 `PixelPoint`）设置。等价于 `panel.rs::apply_panel_size`。
- **DWM 禁圆角**：`OnOpened` 里 `TryGetPlatformHandle().Handle` → `DwmSetWindowAttribute(hwnd, 33, 1)`；HRESULT 记入 report。
- **主题**：`App.axaml` 合并 `Tokens.axaml`；`App.OnFrameworkInitializationCompleted` 按 `AppOptions.Theme` 设置 `RequestedThemeVariant`（默认 `ThemeVariant.Default` → 跟随系统）；所有视图用 `{DynamicResource ...}` / 样式类，无硬编码色。
- **字体**：`Window FontFamily="{DynamicResource AppFontFamily}"` → `Segoe UI, Microsoft YaHei UI, Microsoft YaHei`；基础 `TextBlock` 样式设 `FontFeatures="tnum"`（OpenType 表格数字，对应 `font-variant-numeric: tabular-nums`）。
- **进度条**：`MeterBar` 直接绘制轨道与填充两个圆角矩形（半径=高/2，填充窄于胶囊时按 CSS 规则缩半径）；填充颜色 `AccentBarBrush`，轨道 `HairSoftBrush`，由样式 `controls|MeterBar.meter` 设置。
- **DeepSeek**：余额块、模型容器、hint、合计行各自 `IsVisible` 独立开关；模型行底部 hair 仅画到倒数第二行；份额条 = `monthTokens / max(monthTokens)`（token 份额而非金额）；`hit` 低命中率用 `hit-bad` 类 → `DangerBrush`。
- **Kimi**：`KimiPane.Render` 从 `KimiPanelData` 重建读数卡（`QuotaLayout.Compute` 决定卡序）；副行 Weekly（Monthly 仍在时的整行紧凑卡）已按 `src/main.css .field.secondary` 实现但**无 S1 样例/截图覆盖**（见 §9）。
- **Footer**：S1 为**展示占位**（4 个等高格子、16px 图标 + 10.5/500 标签、高 42、padding 5、hair 顶线），未绑任何动作/悬停；`Icon*` 取自 `index.html` 的 SVG path（生成到 `Icons.axaml`）。
- **无第三方 UI/MVVM 库、无 Web 字体、无网络资源**；新增包引用为 0。

---

## 4. 截图证据（真实窗口 × 真实屏幕）

截图方式：DEBUG 进程真实启动、等待 `--report` 后由 `tools/capture_states.py` 用 Pillow `ImageGrab.grab`（进程先 `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)`）抓取窗口在屏幕上的矩形，**物理像素 1:1**。未使用 `RenderTargetBitmap`（Avalonia 12.2.2 在 >100% DPI 下有阴影/偏移已知问题，且它不覆盖 DWM 合成与透明窗口路径）。

- 锚定位置下窗口物理宽 954 px（424×2.25），其右缘在 `wa.right + 36px`（见 §5），屏幕右侧 36 px 不可见，所以截图宽度为 **918 px**（可见部分）；完整窗口矩形/高度仍由 `window-facts.json` 记录。所有截图高 = 物理窗口高（未裁）。
- 截图路径（均在 `spike/avalonia/evidence/s1/`）：

**核心 4 张（验收要求：浅/深 × Kimi managed / DeepSeek 四模型）**

| 文件（相对 `spike/avalonia/evidence/s1/`） | 主题 | tab / 状态 | 窗口物理尺寸（完整） | PNG 尺寸 |
|---|---|---|---|---|
| `dark-kimi-managed.png` | Dark | Kimi managed | 954×1255 | 918×1255 |
| `light-kimi-managed.png` | Light | Kimi managed | 954×1255 | 918×1255 |
| `dark-deepseek-four.png` | Dark | DeepSeek four | 954×1352 | 918×1352 |
| `light-deepseek-four.png` | Light | DeepSeek four | 954×1352 | 918×1352 |

**其余状态（同样真实窗口，用于验证可切换与全状态覆盖）**

| 文件 | 主题 | tab / 状态 | 窗口物理尺寸 |
|---|---|---|---|
| `dark-kimi-wallet.png` / `light-kimi-wallet.png` | Dark / Light | Kimi wallet | 954×1330 |
| `dark-kimi-legacy.png` / `light-kimi-legacy.png` | Dark / Light | Kimi legacy（Weekly+5-hour） | 954×1255 |
| `dark-kimi-empty.png` / `light-kimi-empty.png` | Dark / Light | Kimi empty | 954×750 |
| `dark-deepseek-no-key.png` / `light-deepseek-no-key.png` | Dark / Light | DeepSeek no-key | 954×722 |
| `dark-deepseek-error.png` / `light-deepseek-error.png` | Dark / Light | DeepSeek error | 954×722 |
| `system-kimi-managed.png` | 跟随系统（实际 Dark） | 无 `--theme`，其余默认 | 954×1255 |

**交互截图（OS 鼠标真实点击切换 tab）**

| 文件 | 说明 |
|---|---|
| `interaction-light-tab-deepseek.png` | 从 Kimi 点击 DeepSeek 后：窗口 954×1352，底边/左边不动，右侧活动格填充变白 |
| `interaction-light-tab-kimi.png` | 再点击 Kimi 后：窗口回到 954×1255，与初始矩形逐像素一致 |

人工目视对照：与 `docs/screenshot-dark.png` / `docs/screenshot-light.png` 及 `demo/ui-demo.html` 的 Kimi/DeepSeek 状态结构、层级、配色一致；差异见 §9。未做字体抗锯齿级别的像素 diff（渲染后端与缩放不同，无意义）。

---

## 5. 几何与像素实测

### 5.1 来源与口径

- Avalonia 值：`geometry/<state>.json` 中 `card.height` / `window.*`（DIP，均含 1px 边框，卡片高度来自 `Card.Bounds.Height`），物理尺寸来自 `window-facts.json` 的 Win32 `GetWindowRect`/`GetClientRect`。
- 浏览器值：`geometry/browser-reference.json`。`tools/browser_reference.html` 链接**仓库真实的** `src/theme.css` + `src/main.css`，用与 `index.html` 相同的 DOM 形状、与 `index.ts`/`main.ts` 相同的样例赋值，在 headless Edge 读取 `#root.offsetHeight`（整像素）与 `scrollHeight + 2 + 56`（`reportHeight()` 公式）。
  - 注意：headless Edge 最小视口约 492 px，因此 harness 将 `html, body` 宽度固定为 424 px；`rootRect.width` 已核对为 368.00（`browser-reference.json` 每个状态可查）。
  - 另外 `demo/heights.py` 实测 `main-kimi` 501/557、`main-deepseek` 545/601，与 harness 的 `kimi-managed` 501/557、`deepseek-four` 545/601 互相吻合（同 CSS 的独立页面）。

### 5.2 高度对照（DIP；Avalonia 为小数，浏览器为整像素）

| 状态 | 浏览器 card（offsetHeight） | 浏览器 window（reportHeight） | Avalonia card | Avalonia window | Δcard | Δwindow |
|---|---|---|---|---|---|---|
| kimi-managed | 501 | 557 | **501.78** | **557.78** | +0.78 | +0.78 |
| kimi-wallet | 534 | 590 | **535.11** | **591.11** | +1.11 | +1.11 |
| kimi-legacy | 501 | 557 | **501.78** | **557.78** | +0.78 | +0.78 |
| kimi-empty | 278 | 334 | **277.33** | **333.33** | −0.67 | −0.67 |
| deepseek-four | 545 | 601 | **544.89** | **600.89** | −0.11 | −0.11 |
| deepseek-no-key | 265 | 321 | **264.89** | **320.89** | −0.11 | −0.11 |
| deepseek-error | 265 | 321 | **264.89** | **320.89** | −0.11 | −0.11 |

- 最大绝对差 **1.11 DIP**（kimi-wallet），其余 ≤ 0.78 DIP；在 PLAN 允许的 ±1–2px 量级内。原因：Avalonia/Skia 的文本行盒与 Chromium/LayoutUnit 的行高取整不同；浏览器 `offsetHeight` 取整而 Avalonia 记录到 1/2.25 DIP（物理整像素）。
- 物理窗口高（`round(windowDip × 2.25)`）：Kimi managed/legacy **1255**、wallet **1330**、empty **750**、DeepSeek four **1352**、no-key/error **722**。与 Tauri 现版（以浏览器报告的整数 DIP × 2.25 再取整）相比，Kimi managed 为 1255 vs 557×2.25=1253（+2 px）；DeepSeek four 同为 1352；其余状态无现版数字，仅与 CSS harness 对照（差 ≤ 2 物理 px）。
- 卡片像素高（DIP×2.25）：managed/legacy 1129、wallet 1204、empty 624、DeepSeek four 1226、no-key/error 596；均与 DIP 记录吻合（Avalonia 布局落点正好在物理整像素上）。

### 5.3 锚定与窗口物理事实（15 次运行一致）

- 公式：`X = wa.right − (424+12−28)·s`，`Y = wa.bottom − (h+12−28)·s`；本机 `wa=(0,0,2880,1692)`、`s=2.25`。实测所有 15 次 `expectedX == positionX == 1962`、`expectedY == positionY`：

| 状态 | h（DIP） | 窗口物理尺寸 | 窗口左上（物理） | 窗口右下（物理） | 卡片可见底边 y | 卡片右缘 x |
|---|---|---|---|---|---|---|
| kimi-managed / legacy / system | 557.78 | 954×1255 | (1962, 473) | (2916, 1728) | 1665 | 2853 |
| kimi-wallet | 591.11 | 954×1330 | (1962, 398) | (2916, 1728) | 1665 | 2853 |
| kimi-empty | 333.33 | 954×750 | (1962, 978) | (2916, 1728) | 1665 | 2853 |
| deepseek-four | 600.89 | 954×1352 | (1962, 376) | (2916, 1728) | 1665 | 2853 |
| deepseek-no-key / error | 320.89 | 954×722 | (1962, 1006) | (2916, 1728) | 1665 | 2853 |

- 卡片右缘 2853 = 2880 − 27 px（12 DIP），卡片底边 1665 = 1692 − 27 px（12 DIP）→ 卡片距工作区角始终 **12 DIP**。
- 窗口右缘 2916 = 2880 + 36 px（16 DIP 越出屏幕）、底缘 1728 = 1692 + 36 px（越过工作区底 16 DIP 进入任务栏区域但仍在屏内）→ 与 `panel.rs` 注释中已接受的「窗口比工作区角多出 `PANEL_MARGIN − PANEL_GAP = 16 DIP`」一致；因此右侧 36 物理 px 在截图外。
- Win32 实测（`window-facts.json`）：窗口 DPI **216**；`exStyle = 0x00200008` → `WS_EX_TOPMOST` + `WS_EX_NOREDIRECTIONBITMAP`；`layered=false`；`toolWindow=false`、`appWindow=false`、`hasOwner=true`（Avalonia 用隐藏 owner 实现 `ShowInTaskbar=False`，未做任务栏按钮逐项枚举）；`DwmGetWindowAttribute(33)` 回读 **1**（DWMWCP_DONOTROUND），`DwmSetWindowAttribute` HRESULT **0**（15 次均成功）。
- 未做：窗口夹取到工作区高度（`.clamped` / 滚动）——S1 样例最高 601 DIP < 工作区 752 DIP，未触发；留 S2。多屏/其它缩放见 §9。

### 5.4 圆角、hair 边框、阴影

**圆角（12 DIP = 27 px @225%）**：15 张截图四角（左上/右上/左下/右下）沿 45° 对角线向内找第一个**精确 paper 色**像素，偏移均为 **10 px**；理论弧线在 `27·(1−1/√2) = 7.91 px` 处，加 1 DIP 边框及抗锯齿后第一个纯 paper 像素落在 10 px，与 12 DIP 半径相符。每张截图 `(card_left+2, card_top+2)` 处像素不是 paper（是桌面/背板），说明圆角外是透明的（数据见 `pixel-analysis.json.corners`）。

**1px hair**（顶部中点向下、左侧中点向右的像素序列）：

| 主题 | offset 0（外缘 AA） | offset 1 | offset 2 起 | hair 合成预期 | 结论 |
|---|---|---|---|---|---|
| Light | `(15,15,15)`（桌面） | `(219,218,217)` | paper `(251,250,249)` | `#21000000` over paper = 219,218,217 | 精确命中 |
| Dark | `(45,45,45)`（桌面+AA） | `(52,52,51)` | paper `(24,24,23)` | `#1FFFFFFF` over paper = 52,52,51 | 精确命中 |

**阴影**（`tools/verify_window.py` + `backdrop.py`）：把窗口临时移到全屏内 (300,150)，下方垫一块 topmost 纯色背板 `#7A8088`（`bgUniform=true, 1.0`），抓「有窗」→ `ShowWindow(SW_HIDE)` 抓「无窗」→ 再显示抓第二张（`windowStable=true`，两次有窗画面完全一致）；差分即窗口自身贡献。窗口恢复到锚定位置的行为未变，此移动仅为让四边留白都可见而做的测量步骤。

| 主题 | 阴影明显支持（Δ≥2/255，从卡片边起算）top / bottom / left / right | 换算 DIP | 各边最大 Δ（top/bottom/left/right） | 窗口四边外缘最大 Δ | 结论 |
|---|---|---|---|---|---|
| Dark（`#59000000`） | 16 / 32 / 24 / 24 px | 7.1 / 14.2 / 10.7 / 10.7 DIP | 11 / 33 / 21 / 21 | 0 / 0 / 0 / 0 | 63 px（28 DIP）留白内完全淡出 |
| Light（`#1F000000`） | 10 / 26 / 18 / 18 px | 4.4 / 11.6 / 8.0 / 8.0 DIP | 4 / 12 / 7 / 7 | 0 / 0 / 0 / 0 | 同上 |

- 两主题阴影均远未触及 28 DIP 留白边界（最远 32 px < 63 px），窗口边缘四行/列 diff 为 **0**，无裁切硬边；Avalonia 的 `BoxShadow` 在 225% 下由 Skia 按 DPI 放大，视觉范围窄于「CSS blur 半径」的字面半径，但颜色/偏移/淡出均正确。`BoxShadow` token 未按结果调参。
- 透明留白采样：窗口四角内侧 3px 处与左右/上中点（远离阴影处）在「有窗」截图里 RGB 均严格等于背板 `(122,128,136)`，证明窗口这些区域像素级透明。
- 四角 `maxDiff3x3`：Dark 左上/右上 5/5、左下/右下 16/16；Light 2/2、5/5 —— 下角与上角仍有少量阴影透出，因为阴影是圆角矩形整体在卡片**背后**模糊绘制，会在圆角被切掉的区域下面继续着色；这不是不透明，留白采样点（更靠外）为纯背板可证。

### 5.5 token 像素核对（15 张截图；`pixel-analysis.json`）

- **paper 精确命中**：Dark 卡片内部众数 `(24,24,23)`（`#181817`），Light `(251,250,249)`（`#fbfaf9`）；均为各自卡内像素的第一名（例如 `dark-kimi-managed` 789,600 / 911,472 = 86.6%；`light-kimi-managed` 790,290 / 911,472 = 86.7%）。15/15 全部 `paper.match=true`。
- **半透明 token 的合成像素**（token 以 alpha 叠在 paper 上，截图取色应与「alpha over paper」逐通道取整一致）：
  - Dark：ink-1 `(218,218,218)`（精确 5,695 px @ managed）、ink-2 `(154,154,153)`（8,110）、hair `(52,52,51)`（7,719）、hair-soft `(40,40,39)`（5,002）、tint `(44,41,48)`（within2 3,326，chip 抗锯齿致精确值少）、accent-bar/seg-ring `(157,136,188)`（9,127）、seg-track `(38,38,36)`（35,489）、seg-on `(58,58,55)`（22,603）。
  - Light：ink-1 `(25,25,24)`（5,644）、ink-2 `(100,100,100)`（6,876）、hair `(219,218,217)`（7,717）、hair-soft `(233,232,231)`（4,976）、tint `(231,226,236)`（3,322）、accent-bar/seg-ring `(125,97,166)`（9,127）、seg-track `(241,240,236)`（35,528）、seg-on `(255,255,255)`（22,610）。
- **danger 红**：`cache 58.4%` 小字在 Dark 四模型截图中精确命中 `(255,107,107)` 119 px（within2 141）；Light 为 `(180,35,24)` 110 px（within2 118）。`deepseek-no-key` / `error` 的 hint 与 `Fetch failed` 也命中（Dark exact 426 / 663 px，Light 388 / 607 px）；其它状态 exact 0（不出现红色）。数值在 `pixel-analysis.json` 的 `tokenPixelCounts.danger`。
- **未被面板消费的 token**：`ink-3`（仅滚动条拇指，S1 无滚动条）、`accent`（视图不直接使用，进度条用 accent-bar）、`scrim`（设置窗确认框）在字典中已按 CSS 定义并校验，但视图无消费者；`ink-3` 在截图中的少量 exact 命中（≤ 9 px）是文字抗锯齿偶然落点，非样式使用。`stage` 仅 demo 预览底色，按 HANDOFF 未纳入运行时字典。
- **无硬编码色**：`verify_tokens.py` 扫描 `Themes/Styles.axaml` 与 `Views/*.axaml`（去掉 XML 注释后）正则 `#[0-9a-fA-F]{6,8}` → **0 处**；视图颜色只通过资源引用/样式类。
- **token 字典逐项对照**：`token-parity.json` — Light **16/16**、Dark **16/16** 匹配（15 个色 + shadow）。映射如下（CSS 写法 `#RRGGBBAA` → Avalonia `#AARRGGBB`）：

| CSS token（`src/theme.css`） | Avalonia 资源（`Tokens.axaml`） | Light（Avalonia） | Dark（Avalonia） |
|---|---|---|---|
| `--paper` | `PaperBrush` | `#FFFBFAF9` | `#FF181817` |
| `--ink-1` | `Ink1Brush` | `#E6000000` | `#D6FFFFFF` |
| `--ink-2` | `Ink2Brush` | `#99000000` | `#8FFFFFFF` |
| `--ink-3` | `Ink3Brush` | `#70000000` | `#5CFFFFFF` |
| `--hair` | `HairBrush` | `#21000000` | `#1FFFFFFF` |
| `--hair-soft` | `HairSoftBrush` | `#12000000` | `#12FFFFFF` |
| `--accent` | `AccentBrush` | `#FF8C74B1` | `#FF9D88BC` |
| `--accent-bar` | `AccentBarBrush` | `#FF7D61A6` | `#FF9D88BC` |
| `--accent-ink` | `AccentInkBrush` | `#FF6C5293` | `#FFB5ABC4` |
| `--tint` | `TintBrush` | `#2E8C74B1` | `#269D88BC` |
| `--danger` | `DangerBrush` | `#FFB42318` | `#FFFF6B6B` |
| `--scrim` | `ScrimBrush` | `#70101010` | `#A6000000` |
| `--seg-track` | `SegTrackBrush` | `#FFF1F0EC` | `#FF262624` |
| `--seg-on` | `SegOnBrush` | `#FFFFFFFF` | `#FF3A3A37` |
| `--seg-ring` | `SegRingBrush` | `#FF7D61A6` | `#FF9D88BC` |
| `--shadow: 0 8px 18px …` | `CardShadow`（`BoxShadows`） | `0 8 18 0 #1F000000` | `0 8 18 0 #59000000` |

### 5.6 进度条 / 分段控件（像素量测）

- **Kimi 4px 条**：精确填充色横向连续带，带高 9 物理 px = **4.0 DIP**；反推填充宽度（轨道 157 DIP = 353.25 px）：

| 状态 | 条（按 y 从上到下） | 预期宽度 px | 实测精确色连续段 px | 差（物理 px） |
|---|---|---|---|---|
| kimi-managed / legacy（两主题相同） | 5h 31% / Monthly 12% / Cache 7d 99.5% / Cache today 99.7% | 109.51 / 42.39 / 351.48 / 352.19 | 109 / 42 / 351 / 351 | −0.51 / −0.39 / −0.48 / −1.19 |
| kimi-legacy | 左 12% / 右 31% / Cache 两列 | 42.39 / 109.51 / 351.48 / 352.19 | 42 / 109 / 351 / 351 | 同量级（顺序按 Weekly 左、5-hour 右） |
| kimi-wallet | 追加 Extra 月限额 12%（全宽 338 DIP = 760.5 px） | 91.26 | 91 | −0.26 |

- **DeepSeek 3px 条**：带高 7 物理 px = **3.11 DIP**；全宽轨道 760.5 px；四条（100% / 184200311÷665797039 / 41203311÷665797039 / 9033112÷665797039）：

| 模型 | 预期宽度 px | 实测 px | 差 |
|---|---|---|---|
| DeepSeek-V4.1-Flash（100%） | 760.5 | 760 | −0.5 |
| DeepSeek-V4.1-Pro（27.666%） | 210.4 | 210 | −0.4 |
| DeepSeek-V3.2（6.189%） | 47.06 | 47 | −0.06 |
| DeepSeek-V4.1-Reasoner-Pro-Max-Extended（1.357%） | 10.32 | 10 | −0.32 |

  （精确色段略短于几何宽度是两端圆角抗锯齿/取整所致，≤1.2 px。）`kimi-empty`、`deepseek-no-key`、`deepseek-error` 无数值进度条（带数 0，只有活动格的 seg 环边，被带高过滤排除）。
- **分段控件**：15/15 张截图中，精确 `seg-track` 色 bbox = x 97..856、y 154..235（760×82 px ≈ 338×36 DIP，含 padding 3 和轨道圆角 12）；精确 `seg-on` bbox：Kimi 活动时 x 106..472（367 px ≈ 163 DIP，165 DIP 格宽减 2×1 DIP 环），DeepSeek 活动时 x 482..847；居中判定活动格与 `--tab` 全部一致。`seg-ring` 精确色在活动格上下边形成 2 px 高横带（y 161..162、227..228），即 1 DIP 环。

### 5.7 字号/层级（代码映射，视觉抽查）

`brand 13/500`、`stamp 11/400`、`label 10/500 + LetterSpacing 0.8 + LineHeight 12`（大写文本固定大写存储：`5-HOUR`/`MONTHLY`/`WEEKLY`/`CACHE 7D · LOCAL`/`CACHE TODAY`/`BALANCE`）、`num 30/600 LineHeight 31.5 LetterSpacing −0.3`、`num-unit 15/500`、`note 10.5/400`、`row-label 12/400`、`row-value 13/600`、`row-value.muted 13/500`、`chip 9.5/500 LineHeight 13.3`（`Border` padding 8,2、radius 4、`TintBrush` 底/`AccentInkBrush` 字）、`seg-item 12.5`（未选 400/Ink2，选 500/Ink1）、`status 11/400`、`mname 12.5/500`（单行省略）、`mcost 15/600`、`meta 10.5/400`、`hint 11/400 LineHeight 16.5`、`total 10.5/400`、`footer 10.5/500`、`num-placeholder 30/500 Ink2`。均落在 `Styles.axaml`，无内联字号散落。小数/半像素行高（31.5/13.3/16.5）由 Avalonia 直接接受；抗锯齿/字形差异导致 ±1 px 级视觉差（见 §9）。

---

## 6. 交互验证

1. **实时 OS 点击切 tab**（`tools/verify_window.py` 的 `tabClick`，`window-verification.json`）：
   - 初始（light, kimi managed）：window rect `(1962,473)–(2916,1728)`，954×1255；活动格白色填充中心 x=289 px（左格）。
   - 点击 DeepSeek 格中心（物理 2627,668 一带）：rect → `(1962,376)–(2916,1728)`，954×**1352**；左边 1962、底边 1728 不变（向上长高、底边锚定）；活动格白填充中心 x=**664.5**（右格）。截图 `interaction-light-tab-deepseek.png`。
   - 点击 Kimi 格（新窗口 top 下 y≈571，x≈2251）：rect 回到 `(1962,473)–(2916,1728)`，954×**1255**，与初始矩形完全一致；白填充中心回到 **289**。截图 `interaction-light-tab-kimi.png`。
   - `checks` 全部 `true`；活动格 x 分界按轨道宽 760 px 的一半判定。说明：合成鼠标点击在早期一次运行中第二击曾未命中，工具因此对点击做最多 4 次重试等待矩形变化；最终运行全部通过。tab 切换本身为瞬时（无动画，S2）。
2. **主题**：`--theme light/dark` 下图 15 次的 `themeVariants.actual` 分别为 Light/Dark；无 `--theme` 的 `system-kimi-managed` 实际 = **Dark**，与截图时系统 `AppsUseLightTheme=0` 一致（跟随系统启动路径已验证；运行中切换系统主题未改注册表测试，见 §9）。

---

## 7. 与 `demo/ui-demo.html` / Tauri 现版的对照结论

- **高度**：见 §5.2；managed 501 vs 501.78、four 545 vs 544.89，几乎重合；legacy（仅 Weekly+5-hour）与 managed 同高 501/501.78（CSS harness 同结论）；其它状态差 ≤1.11 DIP。
- **宽度/圆角/留白**：window 424 DIP、card 368 DIP、margin 28 DIP、radius 12 DIP（27 px）、hair 1 DIP、阴影 token 与位置均与 `main.css`/`theme.css`/`panel.rs` 一致，实测见 §5.3–5.5。
- **颜色**：字典 32 项（2 主题 × 16）逐项一致；截图关键纯色/合成色精确命中。
- **布局**：AC 内容结构对照 `index.html`/`main.css`：header（`.hdr padding 12 14 0`）→ seg（`margin 10 0 12`，track padding 3 radius 12 高 36）→ pane（左右 14）→ footer（高 53：1px 顶线 + padding 5 + 42 按钮）。DeepSeek 余额块 padding `2 0 10`、模型行 `9 0`、meta `7` 上距、合计 `8 0 10`、hint `10 0` 均按 CSS 写入 XAML/代码。
- **未做/差异**：见 §8。

---

## 8. 给 S2 / S3 的接口说明

### 8.1 S2（壳行为）

- **切 tab / 动画**：`MainWindow.SelectTab(ProviderTab)` 与 `ApplyTab()` 目前瞬时切换（`KimiView.IsVisible`/`DeepSeekView.IsVisible`，两者在同一个 `Grid` 中）。S2 可保留两个 `UserControl` 作为 pane，在同一 `Grid` 内实现 main.ts 的「一次预放大窗口到较高 tab → 卡片高度动画 200/167ms → settle 缩回」；`SizeToContent=Height` 需改为显式 `Height`（动画/夹取阶段），稳态仍保持「高度 = 卡片 + 56」与 `PinToWorkArea()` 底边锚定。
- **锚定/夹取**：`PinToWorkArea()` 已按 `panel.rs` 公式实现（`Screens.Primary.WorkingArea` 物理像素 × `Scaling`）；**未做**工作区高度夹取与 `.clamped` 内部滚动（S2 补：`max_h = wa.Height/s − 2×12`，超限时卡片裁切高度=窗口−56，内容在卡片内 `ScrollViewer`，并保留 header/tab 固定）。
- **分段控件**：现状是 `Border.seg-cell` + `PointerPressed`（瞬时切换，无键盘方向键/焦点环）。S2 建议改成自定义 `ControlTheme` 的 `RadioButton` 或补 `KeyDown`（←/→ 切 tab）与 `:focus-visible` 样式（`accent-bar` 2px、offset 2）；样式入口集中在 `Themes/Styles.axaml` 的 `Border.seg-cell(.active)` 与 `TextBlock.seg-item(.selected)`。
- **Footer**：`MainWindow.axaml` 里 4 个 `Border Height=42` 是 S1 展示占位，无点击/悬停；S2/S3 接 Console/Refresh/Settings/Exit 命令、hover 底 `SegTrackBrush`、`#version-row` 的 `Update` chip 行为（当前 chip 只按 `KimiPanelData.CliUpdateAvailable` 显示/隐藏）。
- **DWM/无边框**：`NativeMethods.TryDisableRoundedCorners(hwnd)` 在 `OnOpened` 调用一次；保持 attr 33 = 1。窗口置顶/无任务栏/透明来自 `MainWindow.axaml` 属性。
- **Tray/失焦/单实例**：S1 未实现；当前 Alt+F4/关闭即退出（正常生命周期）。S2 加隐藏/显示时复用 `PinToWorkArea()` 即可保持右下锚定。
- **诊断**：`AppOptions.ReportPath`（`--report`）在 S2 动画期间可用于验证中间高度；`AppOptions` 的解析位于 `#if DEBUG` 内，新增调试开关请沿用该模式。

### 8.2 S3（真实数据注入）

- **视图数据契约**：`avalonia/Models/PanelData.cs` 的 `KimiPanelData` / `DeepSeekPanelData`（纯 record，不含颜色/控件）。`KimiView.Render(KimiPanelData)`、`DeepSeekView.Render(DeepSeekPanelData)` 每次以新数据重建内容并自动触发 `SizeToContent` 重测高 + `SizeChanged` 重锚定。S3 只需把 `SampleData.Kimi/DeepSeek` 替换为真实数据映射（或添加新工厂）即可，无需改视图 XAML。
- **格式化/布局**：`Models/QuotaLayout.cs`（`quotaLayout()` 全量移植，含「Monthly + Weekly 同行外再整行副卡」规则）与 `Models/TextFormat.cs`（`Money`/`Tokens` 999,950 阈值/`HitRate`/`Percent`/`Count`，对应 `src/format.ts`）。若接入 `avalonia/QuotaTray.Avalonia.Core`（队友并行创建，命名空间 `QuotaTray.Avalonia.Core`，内含更完整的 `Formats`/`QuotaLayouts` 等），请在 csproj 添加 `ProjectReference` 并把本项目的 `Models/QuotaLayout`/`TextFormat` 或 `SampleData` 映射到 Core 的类型；当前根 csproj **只做了排除**（避免默认 glob 把 Core/*.cs 编入 app），未引用 Core、未改 Core 文件。
- **主题资源**：所有颜色由 `Themes/Tokens.axaml` 的 `ThemeDictionaries` 提供，界面用 `DynamicResource`/样式类；更改 `Application.Current.RequestedThemeVariant`（Light/Dark/Default）会即时刷新全部 DynamicResource 与 `MeterBar` 样式（`controls|MeterBar.meter` 的 Track/Fill Brush 是样式 Setter 里的 DynamicResource）。代码里动态生成的 `TextBlock`/`Border` 也全部只加样式类（如 `label`/`note`/`m-*`/`row-sep`），接入时保持同一约定即可。
- **进度条**：`MeterBar.Value` 接受 0–100（内部 clamp），`Height` 4（Kimi 读数/缓存/钱包）或 3（DeepSeek 占比）；`decimal`/负值由调用方 clamp（`SampleData` 已做 `Math.Clamp`/`Math.Min(100, …)`）。
- **错误/状态语义占位**：`DeepSeekPanelData.BalanceStatusIsBad`、`HintIsBad`、`StampIsError`、模型 `HitRateIsLow` 直接映射 PLAN §3.5/§5.2 的红/中性语义；S3 接入时按 `main.ts` 的 `balanceErrorIsFailure`/`usageHintText` 规则填充即可（`no-user-token` 的 hint 仍为红，余额/头部 `Not configured` 保持中性）。
- **未触碰**：`src-tauri/tests/fixtures/**`（只读参考），`avalonia/QuotaTray.Avalonia.Core/**`。

---

## 9. 已知差异、范围限制与未验证项（如实记录）

**S1 范围约定（有意不做，留给后续）**
1. 无托盘、无失焦隐藏、无单实例、无 tab 切换动画/开场动画；tab 切换为瞬时（但可点、窗口即时重算高度并重锚定）。
2. 无真实网络/探针/凭证读取；所有数据为 `SampleData` 样例。`--report` 仅调试几何。
3. 无窗口高度夹取/卡片内滚动（`.clamped`）；当前 7 个样例最高 601 DIP，小于工作区 752 DIP，不会触发。
4. 分段 tab 无键盘方向键/可见 focus ring（`Border` + `PointerPressed`，鼠标可用）；footer 四个按钮无动作、无 hover；S3/S2 接。
5. 不持久化任何设置/tab；不写 `%APPDATA%` 或注册表。

**与网页/现版的差异**
6. 高度：±1.11 DIP 以内（见 §5.2 明细）；物理窗口高最多差 2 px（Kimi managed 1255 vs Tauri 的 1253）。属于字体行盒/取整差异。
7. 排版：Avalonia/Skia 字形栅格化与 Chromium 不同（粗细/字宽/抗锯齿略有差异）；`LetterSpacing` 用 Avalonia `TextSpacing`（DIP），标签大小写通过视图文本固定大写实现（非 CSS transform），字母间距/换行在极端窄宽下可能不同；`FontFeatures="tnum"` 已启用但未做数字等宽单独验证。
8. 阴影：用真实窗口 + 背板差分实测（见 §5.4），未做「CSS 阴影像素曲线 vs Avalonia 阴影像素曲线」的逐像素对比；Avalonia 的模糊视觉扩散半径略窄（Δ≥2 范围 18–32 px，而 28 DIP 留白的上限是 63 px），但在留白内正确淡出、四边无裁切。`--shadow` token 未改。
9. 分段控件/进度条为自绘而非原生控件：焦点/键盘无障碍语义在 S1 不完整（见上）。
10. 窗口右侧 16 DIP（36 px）在锚定位置越出屏幕，是公式与现版一致的已知取舍（PLAN §4）；因此状态截图为 918 px 宽（缺少窗口最右 36 px；卡片本身完整可见，距屏幕右缘 27 px）。

**未验证 / 环境限制**
11. 仅在本机主屏 225%（2880×1800，工作区 1692 高）实测；100%/150%/200% 缩放、多显示器、混合 DPI、远程桌面未测。`PinToWorkArea` 只取 `Screens.Primary`，与现版「主屏工作区」一致，但跨屏行为未验证。
12. 系统主题「运行中切换」未验证（未改用户注册表）；仅验证启动时跟随（实际 Dark 与 `AppsUseLightTheme=0` 相符）以及 DEBUG 强制 light/dark。
13. Release 构建忽略调试参数的代码路径为 `#if DEBUG` 条件编译（逻辑上保证），S1 仅构建/运行 Debug；未单独构建 Release 实跑。
14. CJK 字体回退链已声明但 UI 全英文，未实际用中文/日文字符验证字形回退。
15. 「Monthly + Weekly 同时出现」的整行副卡 Weekly 样式已按 CSS 实现（`KimiPane.BuildSecondaryCard`），但 S1 状态矩阵没有该样例，未截图/像素验证；`QuotaLayout.Compute` 对此分支只做了代码级检查。
16. 任务栏隐藏通过 `ShowInTaskbar=False`（Avalonia 设置隐藏 owner；`hasOwner=true`、无 `WS_EX_APPWINDOW`）验证了窗口样式，未枚举任务栏按钮或做托盘区共存测试。
17. 真实点击切 tab 由合成 OS 鼠标事件触发（`SetCursorPos` + `mouse_event`），工具对首次未命中做了重试；不是人工鼠标操作。最终 `tabClick` 全部 `checks=true`。
18. 未做与 `docs/screenshot-*.png` 的图像像素 diff（两者缩放/渲染不同，不具可比性）；对照以结构目视 + 浏览器 CSS harness 的高度/颜色/条宽量测为准。
19. 证据截图的透明边缘会带出本机桌面/后台窗口的少量像素（真实窗口截图的必然结果）；截图只用于本仓库实验证据，未含 token/凭证。

---

## 10. 复现全部证据

```powershell
# 1) 构建并确认 0 error / 0 warning
dotnet build avalonia

# 2) 在 worktree 根运行（需 Windows 交互桌面；第 2–5 步为只读测量，不改产品/用户配置）
$env:PYTHONUTF8 = '1'
python spike/avalonia/evidence/s1/tools/capture_states.py     # 15 张截图 + geometry/*.json + window-facts.json（先建 Debug）
python spike/avalonia/evidence/s1/tools/browser_reference.py  # geometry/browser-reference.json（headless Edge/Chrome）
python spike/avalonia/evidence/s1/tools/verify_tokens.py      # geometry/token-parity.json（token 16/16 × 2 + 0 硬编码色）
python spike/avalonia/evidence/s1/tools/analyze_pixels.py     # geometry/pixel-analysis.json
python spike/avalonia/evidence/s1/tools/verify_window.py      # geometry/window-verification.json + 2 张 interaction-*.png
```

依赖：构建需 .NET 10 SDK 与 NuGet 缓存中的 Avalonia 12.2.2 包；测量脚本需 Python 3 + Pillow + numpy；`verify_window.py` 另需 tkinter 与可交互桌面；`browser_reference.py` 运行时探测浏览器（Chrome→Edge）。所有脚本用 `__file__` 相对定位仓库根，不含本机绝对路径。脚本运行后 `geometry/` 中为最新实测值；`tools/__pycache__` 已清理。

### 证据文件索引（`geometry/`）

| 文件 | 关键字段 |
|---|---|
| `<name>.json` × 15 | `options`、`themeVariants.{requested,actual}`、`screen.{scaling,bounds,workArea}`、`window.{handle,dpi,positionX/Y,clientWidth/HeightDip/Px,expectedX/Y,dwmDisableRoundHr}`、`card.{x,y,width,height,expectedWindowHeightDip}`、`state.{tab,stamp}` |
| `window-facts.json` | 每状态 `win32.{windowRectPx,clientRectPx,style,exStyle,topmost,toolWindow,appWindow,layered,noRedirectionBitmap,hasOwner,dwmCornerPreference,dwmCornerQueryHr,windowDpi}`、`capture.{offsetX/Y,width,height,offscreenRightPx}` |
| `browser-reference.json` | `states.<name>.{cardOffsetHeight,cardScrollHeight,reportedWindowHeight,rootRect,viewport}` |
| `token-parity.json` | `themes.{light,dark}[]`（token/resource/css/expected/actual/match）、`hardcodedColorsInViewsOrStyles`、`ok` |
| `pixel-analysis.json` | `<capture>.{paper,tokenPixelCounts,corners,hairEdge,accentBars,segmented}` |
| `window-verification.json` | `shadow.{dark,light}.{backdropUniformWhenHidden,backdropModeFraction,windowStableBetweenTwoGrabs,sides.<side>.{supportDistancePx,maxDiffByDistance,outerEdgeMaxDiff},outerWindowBoundary,transparentMarginSamples,transparentCornerDiffs}`、`tabClick.{steps,checks}` |
