# S2 可行性 spike 证据：托盘右键 + DPI/透明窗

- 分支：`spike/avalonia-demo`（worktree `quota-tray-avalonia`），基线 `main` @ `a06147d`
- 执行：2027-01-01 22:40–23:01（Asia/Shanghai），负责人 `spike-dev`（task-2）
- 约束：只做探测；未改 `avalonia/**`、`REPORT.md`、`HANDOFF.md`，未 commit/push；未移动/模拟用户鼠标或键盘输入；未修改系统显示设置；所有 probe 运行结束后已退出并清理托盘图标。
- 写入范围：`spike/avalonia/spikes/**`、`spike/avalonia/evidence/s2/**`。

## 0. 结论摘要（verdict）

| # | 问题 | Verdict | 一句话结论 |
|---|---|---|---|
| 1a | Avalonia 12.2.2 内置 `Avalonia.Controls.TrayIcon` 是否提供右键事件 + 光标坐标？ | **FAIL（不满足需求）** | 公开 API 只有 `Clicked`（`EventHandler`，`EventArgs.Empty`）与 `Command`；Win32 实现收到 `WM_RBUTTONUP` 只弹内置 `NativeMenu` 弹窗（`GetCursorPos` 仅内部使用），不暴露右键事件/坐标。无法在不 hack 的前提下实现“右键在光标处弹 188 宽自定义窗口”。 |
| 1b | WinForms `NotifyIcon` fallback 是否可行？ | **PASS（构建 + 运行；真实点击待人工验证）** | 加上 `<UseWindowsForms>true</UseWindowsForms>` 与 Avalonia 12.2.2 同进程编译运行成功；`NotifyIcon.MouseUp` 的 `MouseEventArgs.Button` 有 `Left/Right`，`Cursor.Position` 给出屏幕坐标（静态 API 已核实）；probe 用 `tray.png` 实际注册并自动移除了托盘图标。未做真实托盘点击（按约束不模拟系统输入）。 |
| 1c | Win32 `Shell_NotifyIcon` fallback 是否可行？ | **PASS（构建 + 运行 + 合成回调；真实点击待人工验证）** | 纯 Avalonia 进程（无 WinForms）内创建隐藏窗口，`Shell_NotifyIconW(NIM_ADD)=True`，自投递的 `WM_RBUTTONUP` 回调在 Avalonia 消息泵下被窗口过程收到，`GetCursorPos` 返回屏幕物理坐标，`NIM_DELETE=True`，干净退出。未做真实托盘点击。 |
| 1 推荐 | 托盘实现路径 | **推荐：自建 Win32 `Shell_NotifyIcon`（自有隐藏窗口）**；`WinForms NotifyIcon` 为可接受备选 | 两者本机都实际跑通；Win32 路线不引入 WinForms/System.Drawing 依赖、对 trim/AOT 更友好、对右键/坐标/图标/tooltip 完全可控；代价是多约 100–150 行 P/Invoke 样板。若优先最少代码可选 WinForms（代价见 §1.6）。**内置 `TrayIcon` 不足以满足右键自定义菜单需求。** |
| 2 | 透明无边框 + BoxShadow + DWM 禁圆角在真实本机 225% 缩放下的表现 | **PASS（225% 实测；其它缩放/多屏未测）** | 本机实测 225%（`GetDpiForSystem`/`GetDpiForWindow`=216，`RenderScaling`/`Screens.Primary.Scaling`=2.25）。424 逻辑宽 × (内容测高 336.8889 + 56 = 392.8889 逻辑高) 的窗口在物理像素上为 954×884；位置 (1962,844)；与工作区右下角的窗口锚定误差 0.0 物理 px，卡片右下边缘锚定误差 0.0 物理 px；`DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND=1)` 返回 `S_OK` 且读回 1；透明、圆角、阴影视觉正常，无裁切/黑底/异常边框。 |

**是否出现不可接受的 hack / 系统托盘冲突？** 没有。只是内置 `TrayIcon` 能力不足，fallback 在本机+Avalonia 12.2.2 下可运行；不需要反射/私有 API/劫持 `NativeMenu`。继续 S2 生产实现无需 owner 额外决策（仅剩真实托盘点击需人工点一次确认）。

---

## 1. Spike 1：托盘右键与光标坐标

### 1.1 环境与方法

- OS：Windows 11 家庭版 中文版，`10.0.26300`（`RuntimeInformation.OSDescription` 在 probe 中为 `Microsoft Windows 10.0.26300`）
- .NET SDK `10.0.405`，运行时 `Microsoft.NETCore.App 10.0.16`，进程 x64
- Avalonia 包：`Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent2` `12.2.2`（来自本机 NuGet 缓存 `~/.nuget/packages/avalonia*/12.2.2`）
- 反编译工具（临时，已删除）：`ilspycmd 11.3.0.10298`，只读取 NuGet 缓存里的程序集，**未联网猜测 API**：
  - `Avalonia.Controls.TrayIcon`（`Avalonia.Controls.dll`）
  - `Avalonia.Win32.TrayIconImpl`（`Avalonia.Win32.dll`）
  - `Avalonia.Win32.Win32NativeToManagedMenuExporter`（`Avalonia.Win32.dll`）
- 反编译输出保存在本目录：`decompiled-Avalonia.Controls.TrayIcon.cs`、`decompiled-Avalonia.Win32.TrayIconImpl.cs`、`decompiled-Win32NativeToManagedMenuExporter.cs`（Avalonia 为 MIT 许可；仅作 API 证据）。
- 另核对 `Avalonia.Controls.xml` / `Avalonia.Win32.xml`（NuGet 包内 XML 文档）。

### 1.2 内置 `Avalonia.Controls.TrayIcon` 的公开 API（静态证据）

`decompiled-Avalonia.Controls.TrayIcon.cs`：

- 公开属性：`Icon`（`WindowIcon?`）、`ToolTipText`（`string?`）、`IsVisible`（`bool`）、`Menu`（`NativeMenu?`）、`Command`（`ICommand?`）、`CommandParameter`（`object?`）；只读 `NativeMenuExporter`。
- 公开事件只有一个：`public event EventHandler? Clicked;`（第 157 行；XML 文档：“Raised when the TrayIcon is clicked.”）。事件参数是 `EventArgs`（`EventArgs.Empty`），**没有 Button 信息，也没有坐标**。
- 公开方法：`Dispose()`、`SetIcons/GetIcons`（附加属性）。没有 `RightClicked`、`MouseUp`、`PointerPressed` 或任何坐标/位置 API。
- 挂载逻辑（第 260–268 行）：`_impl.OnClicked = () => { Clicked?.Invoke(this, EventArgs.Empty); Command?.Execute(...) }`；`ITrayIconImpl.OnClicked` 是 `Action?`，无参数。即使 Win32 后端内部拿到了 `GetCursorPos`，也没有把坐标传给托管层。

`decompiled-Avalonia.Win32.TrayIconImpl.cs`（`Avalonia.Win32.TrayIconImpl` 是 `internal class`，不能子类化）：

- 图标用 `NOTIFYICONDATA { hWnd = Win32Platform.Instance.Handle, uID = _uniqueId, uCallbackMessage = 2048 (WM_TRAYMOUSE) }` 注册（第 264–283 行）。
- `WndProc`（第 318–334 行）：
  ```csharp
  if (msg == 2048) {
      switch (((IntPtr)lParam).ToInt32()) {
      case 514: OnClicked?.Invoke(); break;      // WM_LBUTTONUP
      case 517: OnRightClicked(); break;         // WM_RBUTTONUP
      }
  }
  ```
- `OnRightClicked()`（第 336–355 行）：仅当 `MenuExporter.GetNativeMenu()` 非空且有菜单项时，用 `GetCursorPos(out lpPoint)` 把内置 `TrayPopupRoot`（Avalonia 渲染的 `NativeMenu` 弹出菜单）定位到光标处；**没有右键事件回调、没有位置输出**。若没有 `NativeMenu` 或为空，右键不做任何事。
- `Win32NativeToManagedMenuExporter` 只保存 `NativeMenu?`（无任何事件/回调透传）；`NativeMenu.Opening` 事件不经过它，且没有取消弹窗的 API。因此“给内置 TrayIcon 挂一个 NativeMenu，用 Opening 探测右键”的想法要么不被调用、要么仍弹出内置菜单，属于不可靠 hack——**不采用**。
- 结论：内置 `TrayIcon` 可用于“左键 `Clicked` + 内置 `NativeMenu` 右键弹窗”，但**无法**提供右键事件与光标坐标 → 无法做实验要求的自定义 188 宽菜单窗。**Spike 1a = FAIL（对需求而言）**。

### 1.3 WinForms `NotifyIcon` fallback probe

代码：`spike/avalonia/spikes/TrayProbe.WinForms/`（`TrayProbe.WinForms.csproj` 含 `<UseWindowsForms>true</UseWindowsForms>`，同时引用 Avalonia `12.2.2`、`Avalonia.Desktop`）。

运行命令（仓库根目录，PowerShell）：

```powershell
dotnet build spike/avalonia/spikes/TrayProbe.WinForms/TrayProbe.WinForms.csproj -c Debug
spike/avalonia/spikes/TrayProbe.WinForms/bin/Debug/net10.0-windows/TrayProbe.WinForms.exe --hold-ms 2500 --log spike/avalonia/evidence/s2/tray-winforms-probe.log
```

实际日志（`tray-winforms-probe.log`）：

```text
Avalonia initialized; runtime=10.0.16; process arch=X64
UI dispatcher is pumping Win32 messages (classic desktop lifetime, OnExplicitShutdown)
NotifyIcon type: System.Windows.Forms.NotifyIcon in System.Windows.Forms 10.0.0.0
NotifyIcon.MouseUp: System.Windows.Forms.MouseEventHandler
MouseEventArgs.Button: System.Windows.Forms.MouseButtons
MouseButtons values: None, Left, Right, Middle, XButton1, XButton2
Cursor.Position: System.Drawing.Point (static)
Cursor.Position now = (1145, 862)
NotifyIcon.Visible=True; icon from tray.png 48x48; text='Quota Tray S2 spike (auto-removes)'
Icon is shown now; it will be removed automatically by the probe timer
Auto-remove: Visible True -> False; disposing icon
NotifyIcon disposed and HICON destroyed
Avalonia dispatcher loop exited cleanly
exit=0
```

- 编译 0 warning / 0 error；运行退出码 0。
- 图标由 `src-tauri/icons/tray.png`（48×48 ARGB）经 `Bitmap.GetHicon()` → `Icon.FromHandle` 得到，实际 `Visible = true` 注册后在 2.5 s 自动移除并 `Dispose` + `DestroyIcon`。
- API 证据：`MouseUp` 事件是 `System.Windows.Forms.MouseEventHandler`，`MouseEventArgs.Button` 类型 `MouseButtons`（含 `Left`、`Right`）；`Cursor.Position` 是静态 `System.Drawing.Point`，probe 读到 `(1145, 862)`。生产代码可在 `MouseUp` 中用 `e.Button == MouseButtons.Right` 分支 + `Cursor.Position` 坐标，左键同理。
- **未验证**：真实托盘点击触发 `MouseUp`（按约束未移动鼠标/未做系统级输入模拟，所以日志里没有 `[event] NotifyIcon.MouseUp` 行）；`NotifyIcon` 对 Explorer 重启（TaskbarCreated）的自愈、225% 下托盘图标的清晰度、与 Avalonia 混用的其它副作用（焦点/消息循环/发布体积）未测。

### 1.4 Win32 `Shell_NotifyIcon` fallback probe（纯 Avalonia，无 WinForms）

代码：`spike/avalonia/spikes/TrayProbe.Win32/`（csproj 不含 `UseWindowsForms`，只引用 Avalonia `12.2.2` + `Avalonia.Desktop`）。

运行命令：

```powershell
dotnet build spike/avalonia/spikes/TrayProbe.Win32/TrayProbe.Win32.csproj -c Debug
spike/avalonia/spikes/TrayProbe.Win32/bin/Debug/net10.0-windows/TrayProbe.Win32.exe --hold-ms 1800 --log spike/avalonia/evidence/s2/tray-win32-probe.log
```

实际日志（`tray-win32-probe.log`）：

```text
Avalonia initialized; runtime=10.0.16; process arch=X64
Hidden window created: hwnd=0x1F0138; TaskbarCreated=0xC051
LoadImageW(icon.ico) -> hIcon=0x2CDC08DF (err=0)
Shell_NotifyIconW(NIM_ADD) -> True (err=0); cbSize=976; callbackMessage=0x8001; tip='Quota Tray S2 spike (auto-removes)'
Posted synthetic WM_TRAY_CALLBACK with lParam=0x205 (WM_RBUTTONUP) -> True; this is a self-post, not a real tray click
[callback] WM_TRAY_CALLBACK received: id=1; event=WM_RBUTTONUP; GetCursorPos -> (1145,862) ok=True
Shell_NotifyIconW(NIM_DELETE) -> True (err=0)
Hidden window destroyed; icon and HICON cleaned up
Avalonia dispatcher loop exited cleanly
exit=0
```

- 编译 0 warning / 0 error；运行退出码 0。
- 做法：在 Avalonia UI 线程上 `RegisterClassExW` + `CreateWindowExW` 创建隐藏窗口（带自定义 `WndProc`，保留委托防 GC），`LoadImageW(icon.ico, LR_LOADFROMFILE|LR_DEFAULTSIZE)` 取 HICON，`Shell_NotifyIconW(NIM_ADD, ref nid)`（`cbSize=976` 在 x64 上被 shell 接受，`NIF_MESSAGE|NIF_ICON|NIF_TIP`，`uCallbackMessage=WM_APP+1=0x8001`）。
- **验证了什么**：
  - `Shell_NotifyIconW(NIM_ADD)` 返回 `True`（err=0），`NIM_DELETE` 返回 `True`（err=0）→ 在本机 + Avalonia 进程里能实际注册/移除通知区图标。
  - Avalonia 12.2.2 的消息循环会把发给隐藏窗口的消息派发给自建 `WndProc`：probe 用 `PostMessageW(hwnd, WM_APP+1, 1, WM_RBUTTONUP=0x205)` **向自己的窗口合成投递**（不是系统级输入模拟），回调收到 `event=WM_RBUTTONUP`，并在回调里 `GetCursorPos` 成功读到 `(1145,862)`。
  - 隐藏窗口 + 自定义窗口过程与 Avalonia 主消息循环兼容，无需 WinForms、无需改 Avalonia 源码。
- **未验证 / 生产需补**：
  - 真实托盘点击（左/右键由 Explorer 发来的回调）未测；合成投递只证明“回调消息 → WndProc → GetCursorPos”链路。
  - `TaskbarCreated`（Explorer 重启后重新 `NIM_ADD`）分支已写但未触发（需真实重启 explorer 才能验证）。
  - probe 用 `src-tauri/icons/icon.ico` 作 HICON 以隔离“托盘机制”；生产要求用 `tray.png`（48×48）。若直接把 48px HICON 交给 shell，225% 下任务栏小图标（约 54px）可能有轻微缩放模糊；生产应像 Avalonia 内置实现那样按任务栏 DPI `LoadSmallIcon` 生成 HICON，或生成多尺寸 `.ico`。
  - 右键菜单的“物理光标坐标 → DIP 换算 + 按光标所在显示器工作区 clamp / 底部翻转”需照 `panel.rs::show_menu`（`MonitorFromPoint` + `GetDpiForMonitor`）移植；probe 只验证了 `GetCursorPos` 给出物理屏幕坐标。
  - tooltip 多行（3 行/4 行）内容与 128 字符上限、多显示器、`WM_CONTEXTMENU` 处理、退出时 `NIM_DELETE` 等属于生产实现细节，未逐一测试。

### 1.5 推荐方案与理由

**推荐：Spike 1 采用自建 Win32 `Shell_NotifyIcon`（自有隐藏窗口 + 自定义 WndProc），不使用内置 `TrayIcon`，也不默认引入 WinForms。**

理由：

1. 内置 `TrayIcon` 的公开 API 确定没有右键事件/坐标；Win32 实现把 `WM_RBUTTONUP` 绑定为内置 `NativeMenu` 弹窗，无法挂自定义 188 宽菜单窗（除非用反射/私有 API 等不可接受 hack）。
2. Win32 fallback 已在本机 Avalonia 12.2.2 进程里实际注册成功、消息回调与 `GetCursorPos` 链路跑通，证明没有与 Avalonia 消息循环/托盘冲突。
3. 不引入 `UseWindowsForms` / `Microsoft.WindowsDesktop.App.WindowsForms` 运行时依赖，不混用第二套 UI 框架；对后续 `dotnet publish` 的 self-contained/trim/AOT 体积与裁剪更可控（S3 会测发布体积）。
4. 完全控制左/右键消息语义（用 `WM_LBUTTONUP`/`WM_RBUTTONUP`，与 Tauri 参考实现的 MouseUp 语义一致）、tooltip、图标 DPI 与清理时机。

**备选：WinForms `NotifyIcon`**（若更看重代码量少）：probe 同样跑通且 API 明确有 `MouseEventArgs.Button` + `Cursor.Position`；代价是要加 `<UseWindowsForms>true</UseWindowsForms>`、把 `tray.png` 转 HICON、依赖 WinForms；且其内部实现/自动 TaskbarCreated 处理不受我们控制。两者都只剩“真实点击人工确认”一步；如果 owner 想最快落地，WinForms 方案代码约 30 行，Win32 方案约 100–150 行。

**生产实现注意（来自本 spike 的证据）**：

- 用 `WM_LBUTTONUP`（0x0202）/`WM_RBUTTONUP`（0x0205）分支；不要在 `WM_LBUTTONDOWN` 立即动作（与 `tray.rs` 的 MouseUp 语义一致）。
- 右键坐标用回调时的 `GetCursorPos`（物理屏幕像素）；用光标所在显示器的 DPI 换算菜单逻辑坐标并 clamp/flip（参考 `panel.rs::show_menu`）。
- 处理 `RegisterWindowMessage("TaskbarCreated")` 重新 `NIM_ADD`。
- 图标从 `src-tauri/icons/tray.png` 在任务栏 DPI 下生成 HICON（或添加多分辨率 `.ico`）；不要手画图标（trap T34）。
- 退出时 `Shell_NotifyIconW(NIM_DELETE)` + `DestroyIcon` + `DestroyWindow`；不要同时启用内置 `TrayIcon` 与 fallback（会出现两个托盘图标）。
- 真实点击必须由人工在 100%/225% 下各点一次左键、右键确认（本 spike 按约束未做输入模拟）。

---

## 2. Spike 2：225% DPI、透明无边框窗、BoxShadow、DWM 禁圆角

### 2.1 本机实际显示缩放（实测）

用 DPI-aware 的 probe（先声明感知，避免非 DPI-aware 进程误读 96 DPI）测得：

| 项 | 实测值 |
|---|---|
| OS | Windows 11 家庭版 中文版，10.0.26300 |
| 屏幕物理分辨率 | 2880 × 1800（`GetSystemMetrics(SM_CXSCREEN/SM_CYSCREEN)`；Avalonia `Screens.Primary.Bounds = (0,0,2880,1800)`） |
| 主屏工作区（物理 px） | `(0, 0, 2880, 1692)`（Win32 `SPI_GETWORKAREA` 与 Avalonia `Screens.Primary.WorkingArea` 一致；底部任务栏占 108 px） |
| `GetDpiForSystem()` | 216 |
| `GetDpiForWindow(hwnd)` | 216 |
| Registry `HKCU\Control Panel\Desktop\WindowMetrics\AppliedDPI` | 216 |
| 缩放比例 | 216 / 96 = **2.25 = 225%** |
| Avalonia `Window.RenderScaling` | 2.2500 |
| Avalonia `Screens.Primary.Scaling` | 2.2500 |

**结论：本机确实为 225%，与计划一致，225% 已实测（未修改系统显示设置）。** 脚本 `run-dpi-probe.ps1` 在截图前调用 `SetProcessDpiAwarenessContext(-4)`（PER_MONITOR_AWARE_V2），否则 PowerShell 的 `GetSystemMetrics`/截屏坐标会被 DPI 虚拟化。

### 2.2 Probe 设计

代码：`spike/avalonia/spikes/DpiWindowProbe/`：

- `ProbeWindow.cs`：`Width = 424`（逻辑），`WindowDecorations = None`、`CanResize = false`、`ShowInTaskbar = false`、`Topmost = true`、`WindowStartupLocation = Manual`、`TransparencyLevelHint = [Transparent]`、`Background = Transparent`。
- 卡片：`Border Width=368`、`Margin=28`（四周 28 逻辑阴影留白）、`CornerRadius=12`、`BorderThickness=1`（hair 色）、`Background=White`、`BoxShadow = new BoxShadow { OffsetX=0, OffsetY=8, Blur=18, Spread=0, Color=#1F000000 }`（即 `0 8 18 #1F000000`）；内容为占位文本 + 4 行 46 逻辑高行，全部占位、无真实数据。
- 内容测高：**先让卡片挂到窗口的可视树并完成布局**，在 `Loaded` 优先级读取 `card.Bounds.Height = 336.8889`（不含 Margin），`windowHeight = card.Bounds.Height + 56 = 392.8889` 逻辑 px；然后设置 `Height` 并用 Win32 物理像素计算 `Position`。
- 位置公式（与 `panel.rs::apply_panel_size` 相同，物理 px）：`X = round(waRight − (424 + 12 − 28) × s)`，`Y = round(waBottom − (h + 12 − 28) × s)`，`s = 2.25`。
- `mode=default`：不调用 `DwmSetWindowAttribute`；`mode=donotround`：`Opened` 后 `DwmSetWindowAttribute(hwnd, 33, ref pref=1, 4)`，再用 `DwmGetWindowAttribute(hwnd, 33)` 读回。
- 截图用外部 PowerShell 在 `Ready` 后 250 ms 用 `Graphics.CopyFromScreen` 抓取桌面的真实合成像素；截图区域为窗口矩形外加 36 px（裁剪到主屏工作区，避开任务栏和个人托盘区域）。为隐私与可复现，probe 在透明窗后方显示一块中性渐变背景窗（`BackdropWindow`，显示 “S2 DPI probe backdrop”），因此截图里的背景是 probe 自己的纯色渐变，而不是用户真实桌面窗口。
- 复现命令（仓库根目录）：

```powershell
pwsh -File spike/avalonia/spikes/DpiWindowProbe/run-dpi-probe.ps1
```

- **一次实现修正记录（有方法论价值）**：最初在控件尚未挂入窗口时 `card.Measure(...)`，既包含 `Margin=28×2` 又使用了未初始化的字体度量（392.0 vs 挂载后 392.8889），导致窗口高度多算 56 → 卡片底部比锚定目标高 124 物理 px。改为“挂载后按 `card.Bounds.Height` 测内容、不含 Margin，再 `+56`，设置 `Height` 后在 `LayoutUpdated` 之后测量”后，所有锚定误差为 0。生产实现必须按此顺序（未挂载/未完成布局的测量值不可信）。

### 2.3 实测结果（`mode=default` 与 `mode=donotround` 各一次）

测量数据来自 `dpi-window-default.json`、`dpi-window-donotround.json`（两份日志均以 `exit=0`、`closing: stopRequested=True timeout=False` 结束，进程正常退出）。

| 指标 | default | donotround | 说明 |
|---|---|---|---|
| `dwm.cornerPreference` 读回 | 0（未设置，`hr=0`） | **1**（`DwmSetWindowAttribute(33, 1)` 返回 `0x00000000` = S_OK；读回 1，`hr=0`） | DWM 接受并保存 `DWMWCP_DONOTROUND` |
| 逻辑设置 | 宽 424；高 392.8889；卡片 `Bounds=(28,28,368×336.8889)`；`DesiredSize`（含 Margin）= 424×392.8889 | 同左 | 内容测高 336.8889 + 56 = 392.8889 |
| Avalonia `Bounds` / `ClientSize` / `FrameSize` | 424 × 392.8889 | 同左 | 无额外非客户区 |
| Avalonia `Position` | PixelPoint(1962, 844) | 同左 | 物理 px |
| 期望窗口矩形（公式） | left 1962, top 844, right 2916, bottom 1728 | 同左 | `X=2880−408×2.25=1962`；`Y=1692−(392.8889−16)×2.25=844` |
| `GetWindowRect` | `(1962, 844, 2916, 1728)`，**954×884** | 同左 | 物理 px |
| `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS=9)` | `(1962, 844, 2916, 1728)`，`hr=0` | 同左 | 与 `GetWindowRect` 完全一致（无隐藏 DWM 边框） |
| `GetClientRect` / `ClientToScreen(0,0)` | `(0,0,954,884)` / `(1962,844)` | 同左 | 客户区=整窗，954×884 |
| 物理尺寸期望 | `424×2.25 = 954`；`392.8889×2.25 = 884.0` | 同左 | 实际 954×884，误差 0 |
| 窗口锚定误差（相对理想 right=2916 / bottom=1728） | **0.0 / 0.0 px** | 同左 | 尺寸误差也 0.0 / 0.0 |
| 卡片右/下边缘锚定误差（Avalonia 卡片几何换算到物理） | **0.0 / 0.0 px** | 同左 | 实际卡片 right=2853 = `waRight−12×2.25`；bottom=1665 = `waBottom−12×2.25` |
| 最大绝对锚定误差 | **0.0 px** | **0.0 px** | 满足“≤1 物理 px”目标 |

补充几何事实（与 `panel.rs` 的已知取舍一致）：

- 窗口矩形 right=2916 超出屏幕右边界 2880 **36 物理 px**（16 逻辑 px）；bottom=1728 超出工作区底部 1692 **36 物理 px**（进入底部任务栏带 36 px，任务栏总面积 108 px）。即“窗口本身比卡片边缘多出 `PANEL_MARGIN−PANEL_GAP=16` 逻辑 px 的透明、可命中区域”，与现版 `panel.rs` 注释里的 accepted tradeoff 相同。卡片可见边缘仍严格离工作区右下角 12 逻辑 px（27 物理 px）。
- 因为窗口右侧 36 px 在屏幕外，卡片右侧阴影只有约 27 px 在屏幕内，最外侧部分被屏幕边界裁掉（见截图右缘）；这是布局公式的直接结果，不是渲染错误。底部透明带覆盖任务栏但不遮挡（透明），截图为避开任务栏/托盘隐私未包含该 36 px 带。

### 2.4 透明 / 阴影 / DWM 圆角视觉检查

截图（均 954×884，区域 = 工作区内的窗口 + 36 px 周围背景，由 225% DPI-aware 的 PowerShell 以物理像素 1:1 抓取）：

- `dpi-window-donotround.png`（主证据，DONOTROUND 已设置）
- `dpi-window-default.png`（对照，未设置 DWM 属性）
- 两张 PNG 的 SHA-256 相同：`AAF3BA9CD96B7425…`（完整值可由 `Get-FileHash` 复核；文件均 86,663 字节）→ **在本机 225%、该透明窗口上，DWM 默认圆角与 DONOTROUND 的最终合成像素完全一致**。
- 截图可见：
  - 中性渐变背景透过 28 逻辑 px 透明留白和卡片 12 逻辑圆角的四个角显示出来；无黑底、无不透明矩形角、无窗口边线/接缝。
  - 白色卡片圆角（半径约 27 物理 px）、1px hair 边、`0 8 18 #1F000000` 软阴影在下方/两侧清晰可见，并淡出在 28 逻辑留白内；无裁切（屏幕右缘因窗口越界 36 px 导致阴影最外侧被屏幕边界截断，见上）。
  - 四种卡片内文字/行布局按 2.25 缩放正常渲染，无模糊/错位；字号（13/11/10.5）与间距比例符合逻辑值。
  - `default` 与 `donotround` 输出逐字节相同：默认模式下 DWM 并未对这个全透明窗口产生可观察的圆角裁切/边框异常（可能因为透明像素区不显示 DWM 圆角/阴影）。**仍建议按 trap T08 在 `Opened` 后调用 `DwmSetWindowAttribute(hwnd, 33, 1)`**：调用成功且读回 1，零成本防御未来窗口背景/边框变化时 DWM 圆角干扰自绘圆角；不调用也没有在本 probe 中观察到视觉问题。

### 2.5 推荐实现路径（S2 生产）

1. 窗口：`WindowDecorations=None`、`CanResize=false`、`ShowInTaskbar=false`、`Topmost=true`、`WindowStartupLocation=Manual`、`TransparencyLevelHint=[Transparent]`、`Background=Transparent`；`Width=424`（逻辑）。
2. 内容测高：在窗口/内容挂载并完成布局后测卡片内容高（`Border.Bounds.Height`，不含 Margin；或内容根 `DesiredSize` 小心排除 Margin），窗口 `Height = contentHeight + 56`（逻辑）。避免在 `Opened` 事件回调里同步阻塞等待布局（会推迟首帧绘制）；用 `Loaded` 优先级/`LayoutUpdated` 后再测量与定位（probe 做法）。
3. 定位：使用物理像素的 `Window.Position = new PixelPoint(round(waRight − (424+12−28)×s), round(waBottom − (h+12−28)×s))`，其中 `wa` 用主屏工作区物理 px（Avalonia `Screens.Primary.WorkingArea` 或 `SPI_GETWORKAREA`），`s` 用主屏缩放（probe 中 `GetDpiForSystem()/96`、`GetDpiForWindow`、`RenderScaling`、`Screens.Primary.Scaling` 四者一致为 2.25）。**每次内容高度变化后重新设 `Height` 并重算 `Position`**（先尺寸后位置，锚定右下角）。
4. `Opened` 后用 `TopLevel.TryGetPlatformHandle().Handle` 取 HWND，调用 `DwmSetWindowAttribute(hwnd, 33, ref pref=1, 4)`（P/Invoke `dwmapi.dll`，`ref int`，4 字节）；可用 `DwmGetWindowAttribute(hwnd, 33, out int, 4)` 读回确认（probe 读回 1、HRESULT 0）。
5. BoxShadow 用 `0 8 18 #1F000000`（Avalonia `BoxShadow`：OffsetX=0, OffsetY=8, Blur=18, Spread=0, Color=#1F000000）；卡片 `CornerRadius=12`、四周 28 逻辑留白；阴影确实落在留白内且视觉正常。
6. 已知取舍：窗口矩形会超出工作区/屏幕右下 16 逻辑 px（透明区，仍可命中；覆盖任务栏右下 36 物理 px 的透明带，与 `panel.rs` 注释一致）。若产品不愿接受屏幕右缘阴影被截断或透明带命中任务栏区域，需要在生产阶段另调公式（本 spike 按现版公式不改设计）。

### 2.6 未验证项 / 风险（Spike 2）

- 只实测了当前系统缩放 **225%**（单主屏 2880×1800）。100% / 150% / 200% 未测（未改系统显示设置）；跨显示器混合 DPI、窗口在不同 DPI 显示器间移动（`WM_DPICHANGED`）、运行时改缩放未测。
- 本 probe 只验证浅色单卡片；深色主题、真实内容/字体（不同 DPI 下文本取整导致的小数高度）需在 S1/S2 生产实现中复测。本次内容高度 336.8889 → 物理 884.0 恰好整除、误差 0；其它高度值可能因 Avalonia/Windows 取整产生 ±1 物理 px 级误差，需在实现里每次内容变化后重新锚定并记录。
- 未测点击命中/穿透、失焦自动隐藏、焦点获取、Alt+F4、透明带对任务栏点击的影响（属于 S2 行为实现阶段）。
- 截图使用 probe 自带中性背景窗，只证明该背景下的透明/阴影/圆角；桌面壁纸/深色窗口下的视觉略有不同但合成原理相同。

---

## 3. 证据路径索引

| 路径 | 内容 |
|---|---|
| `spike/avalonia/spikes/TrayProbe.WinForms/` | WinForms `NotifyIcon` fallback probe 源码（`Program.cs`、csproj、app.manifest） |
| `spike/avalonia/spikes/TrayProbe.Win32/` | 纯 Win32 `Shell_NotifyIcon` fallback probe 源码（`Program.cs`、csproj、app.manifest） |
| `spike/avalonia/spikes/DpiWindowProbe/` | 透明无边框 DPI/DWM 窗 probe（`ProbeWindow.cs`、`App.axaml(.cs)`、`run-dpi-probe.ps1` 等） |
| `spike/avalonia/evidence/s2/decompiled-Avalonia.Controls.TrayIcon.cs` | Avalonia 12.2.2 `TrayIcon` 公开 API 反编译证据（`Clicked` 仅 `EventHandler`、`EventArgs.Empty`） |
| `spike/avalonia/evidence/s2/decompiled-Avalonia.Win32.TrayIconImpl.cs` | Win32 实现反编译证据（`WM_LBUTTONUP→OnClicked`、`WM_RBUTTONUP→OnRightClicked`、内部 `GetCursorPos`） |
| `spike/avalonia/evidence/s2/decompiled-Win32NativeToManagedMenuExporter.cs` | 仅保存 `NativeMenu`，无右键事件/Opening 透传 |
| `spike/avalonia/evidence/s2/tray-winforms-probe.log` | WinForms probe 实跑日志（exit=0） |
| `spike/avalonia/evidence/s2/tray-win32-probe.log` | Win32 probe 实跑日志（NIM_ADD/NIM_DELETE True、合成回调收到、GetCursorPos、exit=0） |
| `spike/avalonia/evidence/s2/dpi-window-default.json` / `.png` | 默认 DWM 圆角模式测量数据与截图 |
| `spike/avalonia/evidence/s2/dpi-window-donotround.json` / `.png` | DONOTROUND=1 模式测量数据与截图（主证据） |

## 4. 工具与清理

- `ilspycmd 11.3.0.10298` 曾临时安装到 `spike/avalonia/spikes/.tools/` 用于反编译 NuGet 缓存中的 Avalonia 12.2.2 程序集；证据已落盘，**`.tools/`（含工具二进制与 NuGet store）已删除，不在仓库/工作区保留**。
- probe 的 `bin/`、`obj/` 为构建输出，被仓库 `.gitignore` 的 `bin/`、`obj/` 规则忽略，不属于提交内容。
- 运行结束后核对：`DpiWindowProbe`、`TrayProbe.WinForms`、`TrayProbe.Win32` 均无残留进程；两个托盘 probe 均在退出前执行了 `Visible=false`/`NIM_DELETE` + `Dispose` 并记录 `exit=0`（无残留托盘图标）。
- 本 spike 未使用 `git commit` / `git push`，未改 `avalonia/**`、`REPORT.md`、`HANDOFF.md`，未改系统设置。
- 原始任务要求“每项 ≤30 分钟”；实际探测与证据整理合计约 21 分钟（22:40–23:01，含一次 DPI probe 测量/背景隐私修正重跑）。
