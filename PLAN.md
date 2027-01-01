# PLAN — Quota Tray

> 状态：**设计定稿，P1–P5 已落地（2026-11-14）**。
> 视觉基准：`demo/panel-demo-e.html` 冻结了**结构 / 字体 / 强调色与其余 token**；唯一的例外是 `--shadow`——E 之后按实测从 `0 12px 40px` 收紧到 `0 8px 18px`（§3.2），因为 40px 模糊会被 28px 的阴影留白裁成硬边，这一项以本文件与 `src/theme.css` 为准，**不要照 E 复原**。**所有窗口的当前成品快照**是 `demo/ui-demo.html`（由 `demo/build_ui_demo.py` 从真实 HTML/CSS 生成，改版后重跑即可，不要手改）。`demo/compare.html` 保留 A/B/C/D 四版仅作对照，不再演进。
> 本文件是行为与设计的契约。改动设计或行为前先改这里，再改代码。
>
> **怎么读**：改行为、数据口径或 UI 时，先读 §3–§7，再看 `AGENTS.md` 的 traps；接手进度看 `HANDOFF.md`，导航看 `docs/README.md`。§2 是已定决策索引，§8 是阶段验收，§9 是风险与未决；`PLAN §…` 的编号被代码注释与评审引用，**不要重编号**。
>
> **目录**：[§1 目标与非目标](#1-目标与非目标) · [§2 决策记录](#2-决策记录已定不再讨论) · [§3 设计定稿（E 版）](#3-设计定稿e-版) · [§4 窗口与信息架构](#4-窗口与信息架构) · [§5 数据契约](#5-数据契约) · [§6 DeepSeek 漂移加固](#6-deepseek-漂移加固) · [§7 平台行为约定（不可回归）](#7-平台行为约定不可回归) · [§8 阶段计划与验收](#8-阶段计划与验收) · [§9 风险与未决](#9-风险与未决) · [§10 设计审阅工具](#10-设计审阅工具demo) · [§11 命名与路径](#11-命名与路径)

---

## 1. 目标与非目标

**目标**：把一个 Kimi Code 额度托盘应用（`kimi-planbar-tray`）和一个 DeepSeek 余额/用量托盘应用（`deepseek-planbar`）合成**一个** Windows 托盘程序：一个托盘图标、一个面板、用 tab 在 Kimi / DeepSeek 之间切换、一个设置窗、一个设置文件。

**非目标**：
- 不做多平台（仅 Windows 10/11）。
- 不做历史曲线、导出、告警推送。
- 不复刻原仓库的 qt/ egui/ wpf/ 三个版本；本仓库只有 Tauri 一条实现线。
- 不改原仓库；两个原仓库保持独立发布。

## 2. 决策记录（已定，不再讨论）

> 2026-12-20 起，**新的**已定决定用 [docs/adr/README.md](docs/adr/README.md) 的 ADR 记录；本表保留历史决策索引，不迁移、不再追加。

| 决策 | 结论 | 理由 |
|---|---|---|
| 技术栈 | Tauri 2 + Rust 后端 + vanilla TS/HTML/CSS | kimi 的体验（滑入动画、失焦隐藏、DPI 规则、WebView2 recovery）只存在于其 `rust/` 版；单 exe ~6MB，WebView2 系统自带，DeepSeek 的登录捕获本来也依赖它 |
| 代码基线 | 复制 `kimi-planbar-tray/rust/` 到本仓库根目录 | 直接继承已验证的窗口/托盘/recovery 逻辑，不重写 |
| 视觉方向 | E 版：C 的结构 + A 的字体 + A 的配色（收敛到两色），强调色为自定静紫 | 结构上 C 的两行 header + 无框读数区最清爽；字体上 A 的全 sans 比 mono 更耐看；配色上 A 的暖纸底 + alpha 墨阶，砍掉多余色相；2026-11-14 在 D 之上换强调色并给 tab 加紫 ring（见 §3.4/§3.5） |
| 字体 | 全系统字体，零下载；**不用 Inter** | `kimi-planbar-tray` 本身就是 `'Segoe UI', system-ui, sans-serif` 一条声明；Windows 小字号下 Segoe UI 的 hinting 最优，Inter 需打包字体且与 CJK 混排基线不一致 |
| 数字字体 | sans + `tabular-nums`，**不使用 mono** | 等宽数字的"代码感"与托盘工具的定位不符；`tabular-nums` 已能保证刷新不跳宽 |
| 强调色 | 单一静紫（`#8c74b1` / dark `#9d88bc`），两个 tab 共用 | 2026-11-14 用户决定：弃用 Kimi 蓝，换成自定的低彩度紫（取 CLI `gentle` 主题 primary 的色相 264°、彩度 28%，重算明度阶梯）。仍是唯一功能强调色，DeepSeek 品牌蓝、成功绿、警告琥珀全部取消，红只留给真实故障 |
| tab 控件 | 灰底轨道 + 等宽单元格 + 活动块用 1px 内描边 ring（**不用投影**） | 去投影后更平面；ring 比阴影更省视觉噪音 |
| 合并版仓库 | 新建独立 repo，两个原仓库不动 | 原仓库有各自的 CI/发布线，合并进去会污染语义 |
| 产品名 | **Quota Tray**；`com.shawnqi.quotatray`；`quota-tray.exe` | — |
| 托盘 / 应用图标 | 双条配额条（`#8c74b1` 透明底，7u 宽、radius 1.6），由 `demo/make_icon.py` 生成三件套 | 复用面板的进度条语言；四个候选里只有它在 16px 仍读得出形状（2026-11-14 用户选定 A）。图标是品牌标示，不属于 §3.5 对面板强调色的两条职责 |
| 版本 | 1.0.0 起 | — |
| DeepSeek 登录捕获 | 进 v1 | 与现版功能对齐；代价是 WebView2 COM 互操作是本项目风险最高的一块 |
| DeepSeek 凭证存储 | `shared_dir()/deepseek-credentials.json`（= `%APPDATA%\QuotaTray\shared`，两个 Quota Tray 构建共用；便携模式下就是 exe 目录），值用 Windows DPAPI 加密（`dpapi:` 前缀）；**不读取、不导入**旧版 `~/.deepseek-planbar/credentials.json`，首次使用由用户在设置窗登录或粘贴 | API Key 能花钱，不该落明文盘；账号侧事实（凭证、网络缓存）两个 Quota Tray 构建共用，配置/窗口状态各自私有；不继承其他应用的旧明文凭证，首次配置明确由用户完成 |
| 自更新 | **只查不换**（2026-11-29）：比对 GitHub 最新 Release 与编译期版本，有更新就在设置窗给出「当前 → 最新」和一个打开 Release 页面的按钮；不下载、不替换、不需要签名密钥 | 官方 `tauri-plugin-updater` 在 Windows 上只会执行 MSI / NSIS 安装包（`install_inner`），而本仓库只出便携 exe（P5 决定），没有安装步骤给它跑——把一个裸 exe 交给它，只会从临时目录再起一个实例。只读检查 + 让用户自己下载替换，是便携模型下唯一不引入安装器的做法 |

## 3. 设计定稿（E 版）

### 3.1 结构骨架

```
┌─ 424px 窗口（含 28px 阴影留白），卡片 368px，圆角 12 ─┐
│ Quota Tray                              Updated 18:14 │  ← 13/500 + 11/400
│ ┌───────────────────────────────────────────────────┐ │
│ │      Kimi        │        DeepSeek                │ │  ← 分段控件：轨道 + 等宽格
│ └───────────────────────────────────────────────────┘ │
│ WEEKLY              │  5-HOUR                        │  ← 10/500 大写 .08em
│ 12 %                │  31 %                          │  ← 30/600 + 15/500
│ ▬▬▬▬░░░░░░░░░░      │  ▬▬▬▬▬▬░░░░░░░░                │  ← 4px 胶囊
│ Resets in 2d 18h    │  Resets in 3h 33m              │  ← 10.5/400
├───────────────────────────────────────────────────────┤  ← 1px hair
│ Extra usage                                  No data  │
├───────────────────────────────────────────────────────┤
│ Kimi Code CLI                       0.39.1  (Update)  │
├───────────────────────────────────────────────────────┤
│   Console     Refresh     Settings      Exit          │  ← 4 个 ghost 按钮
└───────────────────────────────────────────────────────┘
```

Kimi 页在配额读数下面多一块**缓存 / 解码读数**（2026-11-14，见 `demo/ui-demo.html`）：两列同构读数（`Cache 7d · local` / `Cache today`，各带进度条与请求数），下面一行 `Decode 135.7 tok/s` 加注 `First token 1.05 s · 3,156 calls`。没有数据时整块隐藏，面板回到原来的高度。

DeepSeek tab 用同一套骨架：`BALANCE` + `Available` / `¥66.50` / `Granted … Topped up …` → 每模型一行（名称 + 金额 / 占比条 / `1.33M tok · cache 80%` + `today ¥0.30`）→ 合计行（`This month ¥3.00 · 2.45M tok` + `today ¥0.30`）。用量失败时模型行整块换成一行提示（`.hint`），合计行隐藏；余额块与模型列表各自独立报错（§5.2）。

header 右上角的时间戳属于**当前 tab 的 provider**：切 tab 时一起换（`Updated 18:14` / `Fetch failed` / `Not configured`）。跨天缓存的 DeepSeek 数据显示 `Updated M/D HH:MM`，避免把昨天的时间读成今天。

**关键几何**：Kimi 读数区是**两列裸文本**（无填充、无描边、无圆角），列间距 24px，标签与下方行标签左对齐到面板 14px 内边距。

### 3.2 色彩 token

| token | light | dark | 用途 |
|---|---|---|---|
| `--stage` | `#e7e7e4` | `#0f0f12` | demo/预览底色，运行时透明 |
| `--paper` | `#fbfaf9` | `#181817` | 面板底 |
| `--ink-1` | `#000000e6` | `#ffffffd6` | 主文字、数字 |
| `--ink-2` | `#00000099` | `#ffffff8f` | 次文字、标签、说明（10–12px 也达标） |
| `--ink-3` | `#00000070` | `#ffffff5c` | **仅图标/装饰**，不可用于文字；唯一消费者是悬停时的滚动条拇指，须 ≥3:1（WCAG 1.4.11，30% / 26% 只有 2.11 / 2.34） |
| `--hair` | `#00000021` | `#ffffff1f` | 分区发丝线 |
| `--hair-soft` | `#00000012` | `#ffffff12` | 进度条轨道 |
| `--accent` | `#8c74b1` | `#9d88bc` | 强调紫（选中态之外的强调基准）：浅 3.84:1、深 5.65:1 对纸面 |
| `--accent-bar` | `#7d61a6` | `#9d88bc` | 进度条填充、focus ring（对轨道 4.17 / 4.68，≥3:1） |
| `--accent-ink` | `#6c5293` | `#b5abc4` | chip 文字（对 tint 5.04 / 6.56，≥4.5:1）；彩度低于条（28%→18%），小字更干净 |
| `--tint` | `#8c74b12e` | `#9d88bc26` | chip 底。浅色用 **18%** 而非 10%：10% 在纸面上只有 1.12 的提亮，和深色的 1.24 不成对，chip 会显得没上色 |
| `--shadow` | `0 8px 18px #0000001f` | `0 8px 18px #00000059` | 卡片投影（窗口透明，四周 28px 留白）；模糊必须小到在留白内淡出——原来的 `0 12px 40px` 会被窗口边缘裁断，看起来像硬边 |
| `--danger` | `#b42318` | `#ff6b6b` | 故障红 |
| `--scrim` | `#10101070` | `#000000a6` | 设置窗确认框遮罩（只在卡片内，深浅两主题各一份；非文字色，不进对比度配对） |
| `--seg-track` | `#f1f0ec` | `#262624` | 分段控件轨道；footer hover 底 |
| `--seg-on` | `#ffffff` | `#3a3a37` | 活动格底 |
| `--seg-ring` | `#7d61a6` | `#9d88bc` | 活动格内描边 = 强调色。原来的中性发丝线对轨道只有 1.16 / 1.82，不满足 1.4.11；换紫后 4.46 / 4.82，面板 tab 与设置窗分段控件共用同一个值 |

### 3.3 排版

- 字族：`'Segoe UI', system-ui, -apple-system, 'PingFang SC', 'Microsoft YaHei UI', 'Microsoft YaHei', sans-serif`（与 `kimi-planbar-tray` 的 rust 前端同一条）。
- 全局 `font-variant-numeric: tabular-nums`。
- 层级：字标 13/500 · 时间戳 11/400 · tab 12.5（未选 400 / 选中 500）· 微标签 10/500 大写 `letter-spacing: .08em` · 主数字 30/600 · 单位 15/500 · 行标签 12/400 · 行值 13/600 · 说明 10.5/400 · footer 10.5/500 · chip 9.5/500。
- 行值里的纯文字（`No data` / `Not activated`）用 13/500，不继承 600。

### 3.4 组件规格

| 组件 | 规格 |
|---|---|
| 分段控件 | margin `10 0 12`，padding 3，轨道 radius 12；格高 30、radius 8、`flex: 1`；活动格 `--seg-on` + `inset 0 0 0 1px --seg-ring`。**`--seg-ring` 就是强调色**（2026-11-14 起）：填充差只有 1.14 / 1.33，靠它补到 4.46 / 4.82 才过 1.4.11。面板 tab 与设置窗分段控件是同一个组件、同一个 token，不允许再出现「只靠填充差」的第三处；面板侧只多一个 `.seg.provider` 的 margin，标记仍是 `<label><input type=radio>` + `.seg-item`（键盘用方向键切换） |
| 读数列 | `grid-template-columns: 1fr 1fr; gap: 24px`，列内 padding `10 0 11` |
| 进度条 | 高 4、radius 2、轨道 `--hair-soft`、填充 `--accent-bar`、`margin-top: 9`；模型占比条高 3、`margin-top: 8` |
| 分行 | `border-top: 1px --hair`，padding `9 0`；**最后一个子块** `padding-bottom: 10`（父容器不再加底部内边距，否则该行会光学偏上） |
| DeepSeek 余额块 | padding `2 0 10`；`BALANCE` 标签与右侧状态（11/400 `--ink-2`，`Available` 不着色、`Insufficient balance` 用红）同一行；大数字沿用 30/600，`is-danger` 时转红；说明行 `Granted … · Topped up …` |
| DeepSeek 模型行 | 与普通行同高（`9 0`），行间 hair、末行不画底线；名称 12.5/500 单行省略 + `title`（官方名可能很长），金额 15/600 右对齐不参与省略；占比条用模型 token 份额（`monthTokens / 本组最大值`，非金额份额）；meta 行 `token · cache 命中率` 与 `today` 分列两端 |
| DeepSeek 合计行 | hair 顶线，padding `8 0 10`，10.5/400 `--ink-2`，左右两列 |
| 提示行 `.hint` | 顶线 + padding `10 0`；11/400/1.5 `--ink-2`；故障态用 `--danger`。它可能单独收尾整块，所以自带底部内边距（本表「分行」那条规则） |
| chip | **tag 形状**：radius 4（不是胶囊）、padding `2 8`、`--tint` 底 + `--accent-ink` 字；深浅两主题都要真的看出底色，浅色因此用 18% |
| footer | `grid 4`，`gap 2`，padding 5，按钮高 42、radius 8、图标 16、hover 底 `--seg-track` |
| 开关 | 轨道 38×20、radius 9999、1px `--ink-2` 描边；钮 14、inset 2；开启态轨道 `--ink-1`、钮 `--paper`、位移 18px；150ms 过渡；整行是点击目标；**单色，不占强调色**（强调色只给用量） |
| 焦点 | `outline: 2px solid --accent-bar; outline-offset: 2px` |

### 3.5 颜色语义

- **图标是品牌标示**：托盘 / exe 图标用同一个紫，但那是身份色，不是面板里的状态信号——不要因为图标是紫的，就给面板再加一处紫。
- **强调色 = 用量 + 选中态**。只有两个角色：用量（进度条、chip）与「这一格被选中」（分段控件活动格的 ring）。色相是实现选择，不是规则本身：2026-11-14 起是静紫 `#8c74b1` / `#9d88bc`（原来是 Kimi 蓝）。除此之外强调色不得出现——不做"高用量变色"，不给开关、勾选、按钮上色。
- **红 = 故障**（余额不足、token 过期、Key 失效、更新失败、解析失败、命中率 <60%）。唯一的记录在案例外是 DeepSeek 用量行的 `no-user-token`：它仍按红色渲染，owner 2026-12-03 明确保留（REVIEW-REPORT H1）；其余「未配置」状态保持中性，这条例外不得外推。
  这里的「更新失败」指**抓取**失败（`Fetch failed`）。自更新**检查**失败不是故障：GitHub 连不上时应用功能完好，用户也没有可修的东西，所以设置窗那一行用次级墨色、只提示重试（§5.4）。
- **墨 = 一切正常**。`Available` 不着色，用量百分比不着色。

### 3.6 动效

- 面板开场：opacity 160ms linear + translateY 16→0 220ms `cubic-bezier(.215,.61,.355,1)`；收场 130/160ms，结束后回调后端真正隐藏（沿用 kimi 的 `finish_hide` 语义）。
- tab 切换（2026-11-15 按 Windows 原生 motion 重做）：**窗口跳一次，卡片自己长**。时长/曲线取 WinUI 的 page-refresh 一组（[Timing and easing](https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing)）：长高 200ms 用进场曲线 `cubic-bezier(0,0,0,1)`（fast out, slow in），收缩 167ms 用退场曲线 `cubic-bezier(1,0,1,1)`（slow out, fast in，`ControlFastAnimationDuration`）；两个 pane 用同一组 167ms 交叉淡入淡出（进场/退场曲线）。淡出**故意不取** WinUI 的 83ms `ControlFasterAnimationDuration`：旧 pane 画在新 pane 之上，提早淡完会在格子还没收完时露出一条光秃秃的 `--paper` 空白带（`DeepSeek → Kimi` 中段约 190px、持续约 40ms），所以让它盖到收合结束。依据：官方把「在 tab / 左侧导航项之间切换」定义为 page refresh（incoming slide up + fade in，[Page transitions](https://learn.microsoft.com/en-us/windows/apps/design/motion/page-transitions)），顶层内容切换优先用 quick fade，容器尺寸变化属另一类 container transform，且父级（容器）动得比子级（内容）久。旧 pane 被提离文档流后按 CSS 2.1 绘制顺序画在新 pane **之上**，所以那 167ms 的重叠是「旧内容淡出、露出新内容」，不是新压旧。
- 窗口为什么不参与逐帧 resize：Windows 自己从不这样（`AnimateWindow` 只能整窗淡入/滚动，`ThemeTransition` 只在一个固定表面内动内容）。所以切换时先把窗口**一次性**放大到两屏中较高者（不可见：卡片底边锚定，多出来的空间在卡片上方、透明），再让 `.panes` 的高度在 WebView 内动，卡片高度随之变化；footer 与卡片底边一起钉住不动，屏幕上移动的只有卡片顶边（header + tab 条）。结束时窗口缩回新高度，卡片纹丝不动。动画起跑前会**重读一次**实时高度：poll tick / `deepseek-updated` 恰好落在 resize 期间时，窗口按新高度再放大一次、终点关键帧也用新值，不会停在过期高度再「啪」一下补齐。
- 结构约束：两个 pane 共用一个 `.panes` 单元格（`position: relative; overflow: hidden`），切换时旧的 pane **被提离文档流**（`.pane-leaving { position: absolute }`），所以量到的高度永远只由屏幕上那个 pane 决定。把两个 in-flow pane 叠进同一格就会量到较高的那个，窗口随之按没显示的 tab 定尺寸。面板的 `#root` 因此改成窗口内 bottom-anchored（`body.panel > #root`）：稳态与 top-anchored 完全一致，但窗口短暂高于内容时卡片不会浮到托盘角上方。底边锚定把「窗口不够高」的裁切从卡片底部移到**顶部**，所以内容高于实时视口时卡片加 `.clamped`（`max-height: calc(100vh - 56px)` + 内部滚动，与设置窗同一套 4px 滚动条）：后端把窗口夹到工作区时 header 与 provider tab 不会被裁掉，否则用户会被锁在切不走的那个 tab 上。判定在两处做——`reportHeight()` 每次 resize 落地后判一次，切换则在起跑前再判一次（否则长高那 200ms 一直被裁）。这一判定走 JS 而不是纯 CSS 的 `100vh` 上限：窗口尺寸按物理像素取整，125% 缩放下视口可能比内容短 0.4px，纯 CSS 会在本来放得下的卡片上常驻一条滚动条；`reportHeight()` 上报的始终是 `scrollHeight + 2`（内容高），不是被夹过的 `offsetHeight`，否则窗口会跟着一起缩小。
- 连点打断：切到一半再点，先 `settleTab()` 瞬时落定到上一次的目标，再从当时的实测高度重新起跑；`tabRun` 世代号在 `resetTabMotion()` 里自增，所以被 settle 掉的那一次即使 coroutine 还挂在 rAF 上（面板被收起后 rAF 暂停），醒来也只会看到过期世代号而退出。
- 全局 `prefers-reduced-motion` 关掉 CSS 过渡与动画；`main.ts` 另有一处 `matchMedia` 判断（WAAPI 不吃 CSS 的 `@media` 重置），命中时走瞬时切换。

## 4. 窗口与信息架构

| 窗口 | 尺寸 | 定位 | 说明 |
|---|---|---|---|
| `main` | 424 × 自适应（典型 330–545 + 56 留白） | 工作区右下角 12px | 无边框、透明、置顶、不占任务栏、启动时隐藏 |
| `settings` | 404 × 自适应（内容上报，上限工作区 90%；收起态 card 863 / window 919，展开手工粘贴后以 `demo/heights.py` 实测为准（2026-12-27）） | 屏幕居中 | 分区：通用 / Kimi 只读信息 / DeepSeek 凭证 / App |
| `skills` | 404 × 520 | 屏幕居中 | Kimi 专属、只读、零后台开销 |
| `menu` | 188 × N | 托盘光标处 | Open / Refresh / Settings / Skills / Exit |
| `login`（DeepSeek） | 900 × 680（最小 640 × 480） | 居中 | 临时窗：关闭即销毁，不进 recovery 集合；运行在 WebView2 **InPrivate** 会话中（需 WebView2 Runtime ≥ 101.0.1210.39），关闭窗口或 `Clear` 都会丢弃 console 登录态。内容就是 console 本身，所以保留**原生标题栏**（关窗按钮与状态行都在那里）。**必须置顶**（与其它窗口同一档），否则会开在设置窗下面；打开时顺手把设置窗收起、关窗后再放回来——两个置顶窗叠在一起时，点哪个关窗都像没反应 |
| `cleanup`（本地数据 helper） | 404 × 自适应（内容上报，上限工作区 90%；实测成功 334 / 失败 366） | 屏幕居中 | 只在 `--cleanup-helper` 进程里动态创建（不进 `tauri.conf.json` 的四个配置窗口，也不在 recovery 集合）；进度清单 / 结果列表；窗口不可拖、置顶、无任务栏按钮；见 §5.5 |

面板高度由前端测量内容后上报（`panel_height`），后端用 `LogicalSize` 改高 + `PhysicalPosition` 把窗口**右下角钉回原位**，并按工作区高度夹取；`show_panel` 先按当前 tab 定尺寸再显示，避免可见跳变。tab 选择持久化到 settings.json 的 `ActiveTab`：切换时前端调 `set_active_tab`，后端只改这一个字段并落盘，不碰两个 poller、调度与 last-good 槽位。两个 pane 只有活动那个参与布局（另一个 `hidden`），所以上报的高度天然是当前 tab 的，后端不需要按 tab 记住两套尺寸。

设置窗同样内容自适应（`settings_height`），首次打开（或高度变化时）按工作区居中，同高度重复打开只钉尺寸、不动位置——用户拖动过标题栏的位置不会被重置；以后加分区（P4 的 DeepSeek 凭证）不需要再写死高度。窗口高度上限是工作区 90%。卡片结构与 Kimi Skills 窗一致（2026-11-19）：`#root` 是 flex 列，标题栏 `flex: none` 留在滚动区之外，只有 `.pane` 是滚动容器（`#root { max-height: calc(100vh - 56px) }`、`#root > .pane { overflow-y: auto }`，滚动条 4px、内缩在卡片内侧、从标题下方才开始）——展开「Paste a credential instead」后内容更高（新增分区块后请用 `demo/heights.py` 复测），在 1280×752 逻辑工作区下窗口被夹到 677，此时标题不动、pane 自己滚动，不会再把标题和底部按钮一起卷走。**收起态本身也已超限**：2026-11-29 加上 `App` 分区后内容 756、窗口 812；2026-12-27 加上 `Local data` 后实测 card 863 / window 919（`demo/heights.py` 同页 CDP 读取，见 HANDOFF），窗口被夹到上限 677（卡片 621）——这是内容自适应的必然结果，不是布局 bug。**处置（同日在 `demo/settings-save-demo.html` 的四个版式里选定 C）**：`Save settings` 移出滚动区，卡片变成 header / `.pane` / `.footer` 三段，`.footer` 是 `.pane` 的**兄弟**而不是子节点，所以只有中间滚、主操作永远在屏上；底栏内距 12/14 px，上沿那条分隔线用 `box-shadow: 0 -1px 0 var(--hair)` 画而不是 `border`，免得把高度再加 1px。上报的是**内容高**：标题栏 + `pane.scrollHeight` + `footer.offsetHeight` + 卡片上下 1px 边框（`scrollHeight` 无论是否正在滚动都是 pane 的自然内容高，报被夹过的 `offsetHeight` 会让窗口跟着一起缩小），再加 57——多出的 1px 是「窗口高度按物理像素取整」的余量：125% 缩放下视口可能比内容短 0.4px，纯 CSS 上限会在本来放得下的卡片上常驻一条滚动条。设置窗居中，这 1px 只是透明留白；面板底边锚定不能这么做，所以那边走 JS 的 `.clamped` 判定。

设置窗四个分区（前三个 2026-11-14 落地，**App** 于 v1.0.5 加入）：**通用**（主题 / 刷新间隔 / 开机自启 + 底部 `Save settings`）、**Kimi 只读**（CLI 版本、凭证来源与 OAuth 到期时间）、**DeepSeek 凭证**（两个凭证各自「已配置 / 未配置 / 无法解密」，`Sign in…` 与 `Clear`，以及 `<details>` 折叠的手工粘贴兜底）、**App**（本构建版本、`Check for updates`、`Open release page`；只检查不自动安装，见 §5.4；以及 2026-12-27 加入的 `Local data` 区块与 `Clear local data…`，确认框见 §5.5）。只读分区**只显示状态，永不显示凭证值**（后端没有任何字段能送出去）；红色只给真正坏掉的状态（Kimi token 过期、密文解不开），「未配置」用次级墨色——失败本身由面板 header 报。

**DeepSeek 登录窗**（`src-tauri/src/login.rs`）：窗口加载 `https://platform.deepseek.com/`，运行在 WebView2 **InPrivate** 会话中（关闭窗口或 `Clear` 即丢弃 console 登录态），注入一段 hook 只监听 console 自己**同源**请求发出的 `Authorization: Bearer …`（跨源请求的 Bearer 忽略；并兜底读 `localStorage.userToken`），把候选 token 通过一次**被宿主取消的私有 scheme 导航**（`quotatray://capture?…`）送出来——远程页面拿不到任何 Tauri IPC 命令面，所以不需要 `remote` capability / ACL 条目。候选 token 必须先做一次真实 `amount` 请求验证（登录过程会吐多个中间 token），通过才 DPAPI 落盘、发 `deepseek-credentials-changed` 并立刻刷新；失败则把原因写进窗口标题、窗保持打开可继续登录（失败语义见 §7）。状态只走窗口标题——内容页是第三方的，不往里注入 UI。

已知取舍：窗口 = 卡片 + 两侧 28px 阴影留白，卡片距工作区角 12px，因此窗口本身会越出工作区角 16px。那条是透明但仍参与 hit-test 的窄带，面板打开时压住任务栏右下角的一小块点击区。改法是让卡片内缩到 28px，与「12px 间距」冲突，故保留并记录在此。

## 5. 数据契约

### 5.1 Kimi

- 端点：`GET https://api.kimi.com/coding/v1/usages`（Bearer）。
- 凭证链：`~/.kimi-code/credentials/kimi-code.json` 的 `access_token`（`expires_at` 须 > now + 30s）→ 回退 `~/.kimi-code/config.toml` 中 `base_url` 含 `api.kimi.com/coding` 的 `[providers.*]` 的 `api_key`；`KIMI_CODE_HOME` 覆盖家目录。
- **Extra Usage 单位**：`booster_wallet.balance.amountLeft`（2026-11-19 线上是 snake_case 顶层键，旧的 `boosterWallet` 仍兼容；钱包内部字段是 camelCase）是 **1e-8 元**，转分用 `(raw + 500000) / 1000000`；`priceInCents` 已是分；所有 JSON 数字按字符串建模（容忍数字型）。
- 未开通的两副形状都要判 `Not activated`：`isEnabled=false`，或没有 `isEnabled` 而 `status` 不是 `STATUS_ACTIVE`——两种情况下 `amountLeft` 都是估算值，不是余额。
- **窗口是列表，不是两个固定字段**（2026-12-25 月额度迁移）：`QuotaResult.windows: QuotaWindow[]`，`QuotaWindow { kind: five_hour | weekly | monthly, percent, resetAt? }`；每种窗口最多一项，按 `five_hour → weekly → monthly` 返回。接口没给的窗口直接缺席，不生成 `--` 卡；`--test-fetch` 输出同一结构，不再保留旧的 `fiveHour` / `week` 字段。`extra`、凭证、端点、Authorization 与 Extra Usage 的独立月度金额条不变。
- **managed 模式优先**：只要 `usages.limit_5h` 或 `usages.limit_month_total` 键存在就是 managed。Weekly / Monthly 只来自身份明确的 `usages.limit_7d` / `usages.limit_month_total.used_ratio`；顶层仍会出现的旧 `usage` / `limits` 不得被当作周额度或覆盖 managed 值。`limit_month_code` 是月总额里的 Code 分项，绝不进入 `windows`，也不能在缺少 `limit_month_total` 时冒充月额度。5-hour 取 `usages.limit_5h.used_ratio`；仅当 `limit_5h` 缺项时，可从带合法 300 分钟（或 18,000 秒）描述符的顶层 `limits[]` 条目回退，managed 不做 `limits[0]` 的位置猜测。
- **缺项与坏值分开**：可选窗口缺席是正常；已出现的受支持窗口（含 managed 窗口，以及旧模式里显式出现的 `usages.limit_7d`）若 `used_ratio` 不是有限数或不能读成 0..=1 的比例，整次 Kimi 解析按 `parse-error` 处理，保留 last-good，不能悄悄少画一张卡或退回 `usage` 整数计数；`reset_time` 缺失或不可解析只让该卡没有倒计时（不补 0% 或别的重置时间）。字符串形式的比例仍兼容。顶层 `usage.resetTime` 只在旧模式补周窗口，不补 managed 卡。
- **旧响应仍走旧解析**：没有上述两个 managed 键时，5-hour 仍按 `limits[]` 的 `window` 描述符选（有描述符但不是 5 小时 ⇒ 不出 5h 卡，不猜 `limits[0]`），完全没有描述符时才取 `limits[0]`；Weekly 百分比按 `usages.limit_7d.used_ratio` → `usage.used/limit` → `usage.limit - usage.remaining` 的优先级取，`usage.resetTime` 仍作旧模式的周重置时间，只有 ratio 也出卡（resetAt 空）。描述符接受 `UNIT_MINUTE` / `TIME_UNIT_MINUTE`（300 分钟）与 `UNIT_SECOND` / `TIME_UNIT_SECOND`（18,000 秒），未知单位不会凭 300 猜成分钟。
- **失败时保留整组 last-good**：只有真实失败（`is_failure()`）才把上一份的 `windows`、`extra`、`fetchedAt` 整体复制过来（`error` 保留）；刷新成功整体替换列表。旧套餐切到新套餐后，成功报文里缺席的 Weekly 立即消失，只有之后的失败才会回放上一份快照。
- **面板与托盘同一口径**：`view.ts::quotaLayout()` 决定卡片。有 Monthly 时顶行是 5-hour 在左、Monthly 在右；没有 Monthly 的旧套餐保持 Weekly 左 + 5-hour 右；Weekly 与 Monthly 同时存在时 Weekly 是顶行下方一条紧凑的整行副卡；缺席窗口不生成空卡，一个窗口都没有时只留一个中性的 `--` 占位。卡片沿用百分比取整、进度条夹取、`formatReset` 倒计时与 `.quota` / `.field` / `.bar` 样式。托盘只拼实际存在的窗口，固定顺序 `5h → week → month`（如 `Kimi 5h 5% · month 2%`），全空为 `Kimi --`，` (fetch failed)` 后缀照旧。
- CLI 版本（issue #84）：`kimi --version` **每次检查都重新执行**（不缓存：升级 CLI 后点 Refresh 就要生效）；新版徽章来自官方 changelog（GitHub API 兜底），**只有 latest 进 6 h 缓存**，失败不缓存。探测预算 **60 s**：Kimi 原生 Windows 启动会在参数解析前执行 staged 换装（其自身 smoke check 上限 30 s），旧的 5 s 超时会杀掉换装中的进程并留下 5 分钟有效的 `staged.json.swap-<pid>` claim，使后续探测持续报告旧版本。探测子进程绑定 `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` 的 Job Object，超时/退出时终止整棵进程树（含 re-exec 与 smoke 孙进程）并关闭其继承的 stdout/stderr 管道；Job 设置失败按探测失败返回 `None`。本地探测与网络请求**各自单飞**（`try_lock`，重叠调用不排队）且**独立发布** `update-status`：启动/手动 Refresh 先发布 `checking: true`，本地探测结束立即发布 `checking: false` 与版本（失败保留 last-good 本地版本，只有首次探测失败才 `Not detected`；`check_failed` 仍只由网络 lane 决定），网络 lane 完成后再发布 latest 与徽标；两条 lane 都在 `update` 写锁下原子合并，旧结果不能覆盖新结果。面板/设置显示与切换 tab 会触发 **30 s 节流**的静默被动重查；`Checking…` 只属于 CLI 行，header `Updated HH:MM` 仍只属于 quota 抓取。
- **缓存命中与解码速度来自本机会话日志**（2026-11-14 落地，`src-tauri/src/kimi_usage.rs`）：
  - 服务端没有这组数字——`usages` 只有窗口百分比与钱包，官方文档也只有额度与计费口径。CLI 自己的记录里有：`sessions/<workspace>/<session>/agents/<agent>/wire.jsonl` 的 `usage.record`（`usageScope=turn`）带 `inputCacheRead` / `inputCacheCreation` / `inputOther` / `output`。
  - 命中率 = `cacheRead ÷ (cacheRead + cacheCreation + inputOther)`，按**求和后再相除**，不是"每次命中率的平均"。`inputCacheCreation` 目前恒为 0，但公式保留它。
  - 解码速度 = `Σoutput ÷ ΣllmServerDecodeMs`（`event` 记录里的每次调用计时），首 token = 平均 `llmServerFirstTokenMs`。这是**服务端解码阶段的平均速度**，不是墙上时钟吞吐。
  - 窗口只有两个：**最近 7 天**（含今天）与**今天**，按 `time`（epoch ms）落到本地日历日。
  - 只读 `usage` 相关字段，绝不成段保留对话内容；`message.meta.usage` 是同一组数字的副本、`usageScope=session` 是会话合计，两者都不计，否则翻倍。
  - 索引 `config_dir()/kimi-usage.json`：每个文件记录已读字节长度、mtime、末尾字节的 FNV-1a 摘要（schema v4，不存原始字节）与按天的小计。**不共享**——两个 Quota Tray 构建对该文件的 schema 版本不同（Slint 分支写 `v: 1`、没有 tail、读取时不校验版本），共享只会让双方互相丢弃或误续游标（REVIEW-REPORT M5，2026-12-03 VERIFY）；数字仍由同一批日志算出，两边一致。追加只读新字节；文件变短或等长重写则清掉它的小计重扫；只保留 30 天。原子写与其他所有自有 JSON 文件共用 `settings::write_atomic`——临时文件就在目标旁边（不是 `shared_dir()`）：跨卷 `rename` 会失败，失败被吞掉时索引永远不落盘，**奇数 tick 的 `scan_known` 从空索引开始（面板掉到 0，并发出一条全零事件），偶数 tick 的全量扫描再补回真值**——数字每两分钟在 0 与真值之间跳，走树也一次没省下。后台任务启动先走一次全量（走树约 0.1 s + 首次读约 1 s），之后**每分钟一次、隔分钟走一次目录树**（走树约 0.1 s，只 stat 约 30 ms），数字变了、或距上次发送满 5 分钟（心跳，用于刷新面板的扫描时间戳）时发 `kimi-usage-updated`。
  - 与 DeepSeek 的口径差异必须写在界面上：DeepSeek 是账号级（平台控制台聚合），Kimi 是**本机 CLI**——面板标签写 `Cache 7d · local`。

### 5.2 DeepSeek

- 余额：`GET https://api.deepseek.com/user/balance`（Bearer API Key）。
- 模型元数据（**仅供展示名**，不参与用量口径）：`GET https://api.deepseek.com/models`（Bearer 同一 API Key）；回落顺序与缓存策略见 §6。
- 用量：`GET https://platform.deepseek.com/api/v0/usage/{amount,cost}?month=&year=`（Bearer userToken + `x-app-version: 1.0.0` + Chrome UA + `Accept: */*`）。
- **今天的用量走控制台自己的 range 接口**（2026-12-03 修）：`GET {base}/by_api_key/{amount,cost}?start=<本地 00:00 的 epoch>&end=<+86400>&tz=<本地偏移秒>`，与控制台「今天」页签发出的请求逐字相同。月接口的 `days[]` 按 **UTC 日期**分桶，本地一天会被切成两行，任一行都不是「今天」——本地 00:00–08:00 面板恒为 ¥0.00，08:00 之后显示的则是 UTC 当天（即本地 08:00 → 次日 08:00）。响应形状与月接口不同：`amount` 是 `data.biz_data.series[].buckets[].usage{类型:数值}`，`cost` 是 `data.biz_data.data[0].series[].buckets[]{time,cost}`；两者都按 `series[].model` 求和（同一模型的多把 API Key 合并成一行），`REQUEST` 仍不计 token。两个文档共用 `data.biz_data` 信封，所以**形状守卫必须逐文档**：`has_amount_range_shape` 要求桶里有 `usage`、`has_cost_range_shape` 要求有 `cost`；单一谓词会把 amount 文档放行到 cost 路径、记住那个 base，再在新鲜时间戳下画出 `today ¥0.00`。零用量日回 `series: []`，或逐模型列出、`buckets` 数组存在但为空的行（控制台枚举模型、不省略空闲模型；live cost fixture 的 `deepseek-chat` 行即是），两种谓词都放行（没有可读的东西）；**`buckets` 键缺失（改名的形状漂移）或桶里是另一个接口的键**，都判形状不符。
  **失败语义与边界**：日窗口与月窗口各自请求、各自走候选链，一条 fetch 因此是 4 个请求（月 amount/cost + 日 amount/cost），最坏耗时约为原来的两倍；窗口在发日请求**之前重新读一次时钟**（否则 23:59 起跑的轮询会把窗口定成昨天）。**日窗口失败即整条用量失败**：保留 last-good、报 `Fetch failed`、30 s 后重试；冷启动时月合计与它一起不可用（月数据其实已经取到，但「月有、today 假」的组合是骗人的）。**today 宁可缺，不可假**——把取不到的一天画成 ¥0.00 正是这一条要修的缺陷。要让月合计单独活下来，得给 `UsageInfo` 加 today 错误字段并由前端决定怎么画，那是设计变更，不做。month 仍取 UTC 月（该接口不认 `tz`），today 是本地日，所以本地每月 1 日 00:00–08:00 会出现 `This month ¥0.00` 而 `today` 非零——UTC 月与本地日的口径差，已知并接受。`verify_user_token` 仍只探 `/amount?month=`，`--test-login` 的 `verify=ok` 不再等于「面板能取到用量」。
- 凭证链：`DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` 环境变量优先（命中即用，不读也不写文件）→ `shared_dir()/deepseek-credentials.json` → 未配置。**不读取**旧版 DeepSeek Planbar 的 `~/.deepseek-planbar/credentials.json`；新安装、或没有 Quota Tray 自己凭证文件时，首次启动从「未配置」开始，由用户在设置窗 `Sign in…` 或手工粘贴。拆分前的位置（`config_dir()/deepseek-credentials.json`）仍作为只读兜底：读到后按当前 `CredFile` 结构重新序列化写入 `shared_dir()`（旧文件保留不动，`importedFrom` 等未知旧字段不复制；已清空或无法解析的旧文件不写入），这样另一个构建立刻能看到账号；`Clear` 两处都写空，避免旧路径把刚清掉的凭证又答回来。手工粘贴那条路径单独受 `LoginState::clears`（只由 Clear 自增）保护，判定点在**验证之后、写盘之前**：验证期间用户点了 Clear，就返回 `cleared` 而不是把值写回去；这里不用 `epoch`，因为那个计数器在登录窗开关时也会变，而开窗不该作废用户正在等的粘贴。
  文件格式 `{"v":1,"apiKey":"dpapi:<base64>","userToken":"dpapi:<base64>"}`：**键名明文、值加密**，值用 Windows DPAPI（`CryptProtectData` + `CRYPTPROTECT_UI_FORBIDDEN`）逐字段保护。旧构建写出的文件可能多带一个 `importedFrom` 字段；现在不再写出它，读取时按 serde 未知字段忽略，已有凭证照常可用；拆分前副本迁移到 `shared_dir()` 时按当前结构重新序列化，旧字段不会被复制过去。
  读取按前缀判断：带 `dpapi:` 的解密，不带的按明文接受（手工调试与「退回明文」的逃生口，结构不用改）。解密失败按「未配置」处理，`--test-deepseek --verbose` 必须区分 `credential source: env | file | none | undecryptable`，且**永不打印密钥**。
  `Clear` 会把文件写成空值而不是删除它：两份副本都要被清空或写成空文件（另一构建仍可能读拆分前的位置），`clear_landed` 只有在至少一份原始 JSON 形状有效的空凭证文件（`v: 1` 且 `apiKey`、`userToken` 都是空字符串）落盘、且每份存在的副本都是这种有效空记录时才返回成功；损坏、截断、`{}`、错版本或错字段名的文件不算空标记并会阻止成功，写盘失败不能报成功。手工 `Clear` 对 `env` 来源无效——设置窗因此显式写出这一行。
  采用前先验证（PLAN §4）：API key 走一次 `user/balance`，浏览器 token 走一次 `usage/amount`；只有通过才落盘，坏值不会顶掉工作正常的值。
  **取数路径同样读信封**（2026-11-21）：`fetch_usage_body` 的每个 2xx 也先过 `token_accepted`；错误信封返回 `token-expired`，不能当「全零月份」写进 `deepseek-cache.json`，也不能在通过之前记住 base——否则一次过期 token 会把 last-good 覆盖成 ¥0.00，并让失败端点成为首选。
  **2xx 不等于通过**（2026-11-15 实测）：平台对无效 token 回 `HTTP 200` + `{"code":40003,"msg":"Authorization Failed (invalid token)","data":null}`，所以浏览器 token 的验证必须读 body 里非零的 `code`（`data: null` 本身不算拒绝——零用量账号可能长这样）；一个候选 base 被判拒时**继续试下一个**，记住的 base 可能是坏的，直接返回会永久锁死有效 token 的登录。临时性失败（`network-error` / `rate-limited` / `server-error`）对**同一个**候选重试一次——页面的钩子按 `lastToken` 去重，被丢掉的候选不会重发；`token-expired` 不重试。已经见过拒绝时，后续 base 的**非临时**失败也报 `token-expired`，临时失败仍交给重试。关闭登录窗或 `Clear` 都会 bump `epoch`：在途的验证不得保存、改标题或关闭之后才出现的窗口。
  一次只验一个：验证期间到达的新候选顶掉队列里的旧候选，并在本次验证失败后重试——页面按自己的 `lastToken` 去重，被丢掉的候选不会被重发，等于白登一次。`--test-login` 的 probe URL 带 `quotatray=probe` 标记，宿主据此拒绝学习端点。
  有意的取舍：密钥绑当前 Windows 账号，便携盘插到别的账号下解不开（重填即可）；Quota Tray 同一账号的两个构建共用 `shared_dir()` 的密文；旧版 DeepSeek Planbar 的明文文件不读取、也不回写，两个应用互不影响。
- 缓存：`config_dir()/deepseek-cache.json`（原子写 temp + rename，失败保留上次成功值）。**写前要求落盘这一刻仍有凭证**：`Clear` 删文件是在单飞闸门外执行的，而在途抓取握着刚被删除的那份凭证，返回时会把旧账号的数字写回去（还带新时间戳），重启就重新画出来——所以缓存写入问的是「现在有没有凭证」，不是「抓取时有没有」。半配置（只有其中一项）仍算有凭证。**读侧同样要问**：`load_cache` 在没有凭证时直接返回空，这样即使 `Clear` 的删除失败（文件被杀软短暂占用），那份旧账号的数字也不会在每次启动时被重新画出来、并且再也没人覆盖它；`clear_cache` 还会按前缀清掉这个文件的 per-pid 临时文件。**门的粒度是「有没有账号」，不是「是不是同一个账号」**：换号（粘贴/登录）时在途的那份会留在缓存里；换号路径等待的那次刷新通常几秒内覆盖它，但**那次刷新失败时** `fill_missing_from` 会按 §5.3 保留 last-good，于是前一个账号的数字留在盘上，直到某次抓取成功；中间崩溃的话，下次启动直接画出来。DPAPI 解不开的凭证按「没有凭证」处理（便携盘换 Windows 账号 ⇒ 冷启动从空开始）。**usage 半边是从 last-good 回填的就不写缓存**（余额半边可以）：回填的 `today` 盖上本次时间戳后，冷启动会把它当成新数据画出来；实现是 `polling.rs` 的 `!refilled.usage`（PLAN §5.2「today 宁可缺，不可假」）。
- 错误码：`key-invalid` / `token-expired` / `rate-limited` / `server-error` / `http-N` / `network-error` / `parse-error`；余额与用量两类错误互相独立。
- 解析：`data.biz_data` 既可能是对象也可能是数组（取 `[0]`）；`total[]` 按模型聚合，`REQUEST` 计请求不计 token，`PROMPT_CACHE_HIT/MISS_TOKEN` 算命中率；**`days[]` 一律不读**——它是 UTC 日期（见上一条 range 接口），月载荷里那行「今天」只是预建的空行；today 只来自 range 响应，`parse_today` 按模型求和后再 `apply_today` 折进月载荷；金额保 double 精度、token 取整（`round_ties_even`，即 .NET `Math.Round` 的默认中点舍入）；**金额按 1e-8 元量子归整**（与本页钱包 `amountLeft` 同一单位）—— 逐条 f64 求和的末位漂移会让面板显示 `24.279870719999998` 而不是 `24.27987072`，归整后与旧版 decimal 逐位一致。负的 token/金额会被夹到 0（负数经 `as i64` 会饱和成 `i64::MIN`，面板会打印一个巨大的负数）。**已知残余**：月接口的 `amount` / `cost` 共用同一个形状谓词（`has_month_usage_shape`），无法像 range 那对那样逐文档区分——两份月文档都是 `biz_data` + `total[]`，且解析端刻意兼容 object/array 两种容器；因此「cost URL 返回 amount 文档」这类软 200 不会被识别，金额与 token 会互相误读。该风险记录在此，不通过砍掉兼容性来修（2026-12-06 全量 review M2）。过滤全零占位与取前 4 由 `visible_models` 在 fetch 边界执行，见下方「展示口径」最后一条。
- 阈值：命中率 <60% 标红（不含琥珀档）；余额 < ¥10 或 `is_available=false` 标红。两个判定只在**前端**（`format.ts` 的 `isLowCacheHit` / `isLowBalance`，由 `common.ts` re-export）存在——它们只决定颜色、不影响数据，放进 Rust 就会成为没有调用方的死代码。
- 展示口径：
  - 金额一律**两位小数**（`¥3.00` / `¥0.00` / `¥49.52`；2026-11-14 用户决定）：旧版 `FmtMoney` 的「整元省略小数」不再沿用，Kimi 的 `fmtYuan(cents)` 同步改成两位，避免同一面板里出现两种写法。DeepSeek 的单位是**元**、Kimi 的是**分**，两个入口不要混用；`currency == "USD"` 用 `$`。`demo/panel-demo-e.html` 的示例金额与 `docs/SPEC.md` §12.5 已同步这条规则；A–D 四版是被否决的历史对照，里面的 `¥10` / `¥100` 保持原样，**不要拿它们当格式依据**。
  - token：`1.33M` / `284K`（M 最多两位、K 最多一位、去掉尾零）。
  - 命中率：一位小数、无尾零；没有 prompt token 的行显示 `cache --`（不着色）。
  - 模型占比条是 **token 份额**（本模型本月 token ÷ 本组最大），不是金额份额。
  - 过滤全零占位与「按本月消费取前 4」在 `fetch_diag` 结尾统一做一次：IPC 载荷、`deepseek-updated` 事件与 `deepseek-cache.json` 里都只留面板要画的行，前端不再二次筛选，两份逻辑不可能漂移。诊断行（`--verbose` 的逐模型一行）在那之前打印，所以仍能看到全部模型。
- 错误码 → 文案（配合 §5.3：数字保留、状态行说明）：
  - 余额：`no-api-key` → `Not configured` + 说明行 `API key not set`；`key-invalid` → `Key invalid`；`rate-limited` → `Rate limited`；其余（含 `http-N` / `network-error` / `parse-error`）→ `Fetch failed`。
  - 用量（整块换成一行提示）：`no-user-token` → `Usage token not configured`（不写「仅余额可用」——余额块自己会说，两个凭证都缺时那句还会自相矛盾）；`token-expired` → `Usage token expired — sign in again to sync`；`rate-limited` → `Usage was rate limited — retrying in 30s`；其余 → `Usage fetch failed — retrying in 30s`。本月没有用量（模型列表为空）→ `No usage data this month`，不着红。
  - header 时间戳跟当前 tab：**真故障优先于「未配置」**（2026-12-03 补 L1）——余额与用量两个错误里只要有一个不是 `no-api-key` / `no-user-token`，就是 `Fetch failed`（红）。剩下的情况：两个错误**同时**是配置态（`no-api-key` + `no-user-token`）→ `Not configured`，**中性色**（红只留给失败）；只要有一半是实时的（登录只存了 usage token、余额是 `no-api-key`，或只有 `no-user-token` 而余额实时），表头就保持 `Updated HH:MM`，各自区块带自己的配置提示；正常 → `Updated HH:MM`，非当天 → `Updated M/D HH:MM`（DeepSeek 会跨会话复用缓存，只写时刻会把昨天读成今天）。这条与后端 `is_failure()` 及托盘 `(fetch failed)` 的口径一致。

### 5.3 轮询与失败语义

- 启动 2s 后首次拉取；正常间隔 1/5/10/30 分钟（默认 5）。
- **抓取单飞**：每个 provider 同时只能有一次抓取在跑（轮询、悬停预取、手动 Refresh、凭证变更/登录
  成功后的刷新共用同一个闸门）。抓取进行中到达的周期调用（轮询、悬停预取、手动 Refresh）**不排队**，
  报告「忙」（`None`）；轮询循环保持 2 s 短 tick，等闸门释放后重取。进行中的那次会带回更新的样本，
  而排队会饿死轮询——悬停每 10 秒一次，DeepSeek 一次抓取最坏约 90 秒，
  30 秒快重试会被整队压在后面。
  **凭证变更是唯一例外**（2026-12-03 修，CC REVIEW-REPORT M1）：手工粘贴保存、登录窗验证成功、
  Clear 这三条路径在闸门被占时**等待**，而不是报告「忙」——进行中的那次拿的是用户刚替换或
  清掉的凭证，它的结果会顶一整个周期（登录后最长 30 min 仍显示 `Usage token not configured`，
  因为「未配置」不算 failure、不走 30 s 重试；Clear 后旧账号的数字带新时间戳回来）。等待有界：
  一次用户操作，被等的那次每个请求 15 s 超时；顺序也由闸门保证——最后写入面板的一定是换证之后
  的那次抓取。
- 失败：保留上次成功数据 + 状态行提示，30s 后快速重试；成功后回正常周期。失败文案统一为 **`Fetch failed`**（面板 header 红字）与 **` (fetch failed)`**（托盘 tooltip）—— 原来的 `Update failed` 容易被误读成 CLI 版本检查失败，而那是一条独立的路。**「未配置」不是失败**：`no-token` / `no-api-key` / `no-user-token` 不写这两个标记、不走 30s 快重试（按正常周期即可），因为用户要做的不是等重试而是去配置；Kimi CLI token 过期（`token-expired`）仍是失败——它会把旧数字留在屏上，必须带标记。
- 托盘 tooltip 合并两个 provider（2026-11-14 定稿，三行）：

  ```
  Quota Tray
  Kimi 5h 31% · month 12%
  DeepSeek ¥46.81
  ```

  首行是产品名（两个 provider 都没数据时 tooltip 仍能自报家门），后两行各自带自己的 ` (fetch failed)` 后缀，所以 Kimi 挂了不会吞掉 DeepSeek 的余额。Kimi 行只拼实际存在的窗口（固定顺序 `5h → week → month`；旧套餐可同时有 `week` 与 `month`，全空写 `Kimi --`）。DeepSeek 行只放余额（`fmtMoney` 同口径，永远两位小数；`USD` 用 `$`）；余额缺失写 `--`。任一侧刷新都会重算整段 tooltip。
- 托盘悬停预取两个 provider，10s 节流。
- 两个 provider 各自独立 poller，共用上述语义。

### 5.4 自更新检查（只查不换）

- **两条互不相干的版本检查**：`update.rs` 问的是「Kimi Code CLI 是不是最新的」（SPEC §17 移植，面板的 `Kimi Code CLI` 行 + `Update` badge）；`selfupdate.rs` 问的是「Quota Tray 自己是不是最新的」（设置窗 `App` 分区）。两条路的字段不能互相顶替。
- 端点 `GET https://api.github.com/repos/shawn-0106t/quota-tray/releases/latest`，`User-Agent: QuotaTray`（GitHub API 强制），10 s 超时，只读 `tag_name`。**草稿 Release 本来就不会被这个端点返回**，所以「tag → 草稿 → 人工 Publish」的发版门禁原样保留。
- 判定：tag 只接受裸的 `vX.Y.Z` / `X.Y.Z`（去掉前导 `v` 后交给 `update.rs` 的 `parse_semver`）。带 `-` 的预发布、分支名一类读不出来的一律按**检查失败**处理，不当成版本——把 beta 当稳定版推出去比什么都不说更糟。只有**严格大于**编译期版本（`env!("CARGO_PKG_VERSION")`，与 `tauri.conf.json` 由 `check_versions.py` 保证一致）才算有更新。
- 缓存与节流：一次运行只在**启动后 5 s** 静默查一次（错开 2 s 的首轮抓取），结果缓存在 `AppState`，**只有成功才盖时间戳**（6 h 窗口）。失败的检查不盖，否则一次离线启动会把 `Check failed` 钉在设置窗上一整天。设置窗每次打开问一次（`force: false` 走缓存，30 s 地板内不重复发请求），按钮问一次（`force: true`，不受地板限制）。单飞：后台调用在检查进行中直接返回缓存；强制调用等待在途检查结束，若等待期间已有成功答案就复用它，否则再发一次请求。
- 失败语义：`check_failed: true` + `latest: None`，静默，不弹对话框（§7）。前端文案 `Check failed — click Check for updates to retry`，次级墨色（§3.5）。
- 呈现（被动提示，仍不下载不安装）：启动 tick / 设置窗 / 按钮共用同一份 `AppState` 判定——已知新版本时（`update_available` 且 `latest` 存在），托盘 tooltip 在常规三行后加一行 `Update <latest> available`（检查失败不加，§3.5），面板 header 的 wordmark 旁出现 `Update` 徽标（点击调 `open_latest_release`，地址仍是后端常量，只开浏览器）；没有新版本时两者都消失。`get_state` 携带 `appUpdate`，晚到的快照不会丢判定。
- 「打开 Release 页面」的地址是**后端常量**（`selfupdate::RELEASES_URL` + `/latest`），命令不接受前端传 URL：让 renderer 决定弹哪个地址，等于给它一个任意 URL 的打开能力。
- 结果不落盘：不进 `settings.json`，也不新增持久字段——它不是一个用户偏好。
- 为什么不直接上官方插件、为什么不做自动替换：见 §2 决策记录。

### 5.5 本地数据清理（一键 helper，2026-12-27）

- **入口与确认框**：`Settings → App → Local data` 的次按钮 `Clear local data…`；说明句是 `Settings, saved sign-ins, caches and the startup entry on this PC. Quota Tray stays installed.`。点击先调 `local_data_info` 取模式（`normal` / `portable`），再在设置卡片内打开 `role="dialog"` 的确认层：逐项列出「This will remove」与「Kept」，初始焦点在 `Cancel`，`Tab` 圈在框内，`Esc` 或点遮罩取消并回到触发按钮，背景 `.hdr/.pane/.footer` 设 `inert`；取消不产生任何写入或删除。确认按钮写 `Clear data and exit`。普通模式必须写明 `%APPDATA%\QuotaTray\shared` 随目录删除、其他 Quota Tray 构建需要重新登录；便携模式必须写明 WebView2 profile 与本 Windows 账户下使用同一应用标识的其他副本共用、它们下次启动只重建缓存。`local_data_info` 失败时只在按钮下方给中性提示，不打开说不清范围的确认框。
- **确认后的进程编排**：`clear_local_data` 以 `--cleanup-helper --wait-pid <主进程 pid> --theme light|dark --ready-file <按主进程 pid 命名的临时标记>` 启动同一 exe 的 helper 进程，并在**确认 helper 页面就绪后**才继续（页面第一次调用 `cleanup_run` 写一次该标记，最多等 8 s；helper 提前退出或超时未写标记就杀掉它并返回 `helper-start-failed`，应用保持运行、不删任何东西；`already-started` 防连点）。就绪后隐藏全部窗口并在约 120 ms 后 `app.exit(0)`；页面没加载或 WebView2 建窗失败的 helper 不会误让主进程先退出。helper 不拿启动时的单实例互斥锁：它等待主进程退出（15 s 上限）且 `QuotaTray.SingleInstance` 可被取得，然后**持有这个互斥锁直到 helper 结束**，保证清理期间不会有新主实例写同一批文件；`Open Quota Tray` 先释放它再以无参数拉起 `QuotaTray.exe`（约 80 ms 后 helper 退出），`Close` 直接退出 helper。等待超时/锁被占则只报 `Wait for Quota Tray to exit — Failed`，**不执行任何删除**，结果视图的 `Try again` 可重试；helper 运行中忽略 `CloseRequested`（Alt+F4）且 `cleanup_close` 命令返回 `busy`，只有 `running == false` 时结果视图的 `Close` 才能退出它，`Try again` 起跑时先同步禁用旧结果视图的按钮。
- **helper 的 WebView2 profile 在 `%TEMP%\quota-tray-cleanup-<pid>`**（`WebviewWindowBuilder::data_directory`）：绝不能使用 `%LOCALAPPDATA%\com.shawnqi.quotatray`，否则删完 profile 又会被 helper 自己的 WebView2 重建。helper 不调用 `recovery::log`（会在 `config_dir()` 重建 `webview.log`），定位窗口用的工作区查询也走无日志版本（`work_area_phys_silent`），panic 日志写进该临时目录；helper 构建窗口失败时保留临时目录（含 `webview.log`）到下次清扫，不立刻删掉唯一诊断；`context.config_mut().app.windows.clear()` 让 helper 只建 `cleanup` 一个窗口（`cleanup.html` + `cleanup.ts`/`cleanup.css`，capability `cleanup.json` 只授予 `app-cleanup` 的五个命令）。退出后尽力删除临时目录（最多 40×150 ms）；下次 helper 启动只清扫「名字里的 pid 已退出且 mtime 超过 10 分钟」的遗留目录与 ready 标记（pid 存活或权限不足无法判定时跳过），存活 helper（结果窗可长期打开）的临时 profile 不会被误删。
- **清理范围 · 普通模式**：`config_dir()`（即 `%APPDATA%\QuotaTray`，含 `shared\`）整个目录、`app_local_data_dir()`（`%LOCALAPPDATA%\com.shawnqi.quotatray` 的 WebView2 profile 与 `login-profile-cleanup.v1`）、HKCU Run 的 `QuotaTray` 值（存在即删）。保留 `QuotaTray.exe`、`portable.dat`、`%USERPROFILE%\.kimi-code` 及其他目录。
- **清理范围 · 便携模式**：exe 同级**只删固定白名单文件** `settings.json`、`deepseek-credentials.json`、`deepseek-endpoints.json`、`deepseek-models.json`、`kimi-usage.json`、`deepseek-cache.json`、`webview.log`，以及它们的原子写残留 `<上述文件名>.tmp-<pid>`（`<pid>` 仅 ASCII 数字；`notes.tmp-1` 之类不算）；只扫 exe 目录的直接子项，不整目录删、不递归、目录型同名项不碰。随后删共享的 `%LOCALAPPDATA%\com.shawnqi.quotatray`；HKCU Run 的 `QuotaTray` 仅在值能解析出并证明指向当前 exe 时删除（绝对路径的大小写、引号、尾随参数、规范化路径都比对；含 `%`、空值、相对路径（如 `QuotaTray.exe` / `.\QuotaTray.exe`，登录时由系统搜索路径解析，不能证明指向本 exe）或解析不出一律不删；指向其他 exe 不删）。保留 `QuotaTray.exe`、`portable.dat`、其他同级文件与子目录、`%APPDATA%\QuotaTray`、`%USERPROFILE%\.kimi-code`。
- **安全护栏与隔离**：目录目标必须是绝对路径、至少有一个真实路径分量、不含 `.`/`..` 分量、且既不是 exe 自身也不包含 exe（大小写不敏感；路径存在时还比对 canonical 路径；`APPDATA` 缺失时 `config_dir()` 会回落到 exe 目录，删它等于删程序）——否则拒绝并报 `Failed — refused for safety`，其余步骤照常执行。`QUOTA_TRAY_APP_DATA_DIR` 覆盖下 config 与 app-local 目录都落到这个隔离根：只删该根、不碰真实注册表（`startup-entry` 报 `skipped` / `isolation`），`--test-cleanup` 同样永不触碰 HKCU。
- **如实回报**：每项结果只有 `removed` / `absent` / `skipped`（`other-copy`、`unparseable`、`isolation`）/ `failed`（`in-use`、`access-denied`、`unsafe-path`、`still-running`、`io-error`），由 `cleanup-view.ts` 映射成英文文案（`io-error` 显示 `Failed — I/O error`）。失败项标红并写出原因，绝不把没删完显示成成功；一步失败不阻塞其余步骤。WebView2 profile 删除在单次运行内重试 20×150 ms，仍失败则如实报失败。helper 页面轮询 `cleanup_state`（100 ms）显示四步进度（等待退出 / 删除设置、凭证与缓存 / 删除 WebView2 profile / 删除启动项）与结果列表；成功时 `Close` + `Open Quota Tray`，失败时 `Close` + `Try again`（重跑整份幂等清单）；运行中重新判定状态则不重启清理。
- **边界**：不做完整卸载、不提供卸载器、不删 `QuotaTray.exe`；`--test-cleanup` 无窗口、打印 JSON（`ok` / `mode` / `items`，拒绝时 `error: isolation-required`）。它**只在** `QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向一个存在的绝对目录、且本次计算出的每个删除目标（普通模式：config 与 profile 目录；便携模式：exe 目录与 profile 目录）规范化后都落在该根内时才动手；环境变量缺失或覆盖不到目标就拒绝并**不删任何东西**（该参数在单实例互斥锁之前分派，不能靠调用者自觉加环境变量）。`scripts/runtime_smoke.py` 先断言无夹具根时拒绝且无删除，再分别在隔离 override 根（普通模式）与夹具根内的复制 exe + `portable.dat` + 夹具内 `LOCALAPPDATA`/`APPDATA`（便携模式）下各跑一遍。helper 窗口的排版/文案只来自 `cleanup-view.ts` 与 `cleanup.css`（E tokens；`--scrim` 只在设置确认框）；进度条 ARIA 为 0–100（与宽度同口径）。

## 6. DeepSeek 漂移加固

模型名本来就是数据（`usage[].model`），新模型只会显示原始 ID，官方另有公开端点可提供展示名称；接口路径/参数则是硬编码常量。四层加固：

1. **零成本 + 官方命名元数据**：显示名按四段回落 —— 官方 `GET https://api.deepseek.com/models` 的 `name`（Bearer 同一 API Key，按 id 精确匹配）→ 静态表（已知 id，离线兜底）→ 规则派生（去 `deepseek-` 前缀、`v4-pro` → `V4 Pro`、剥离 `-0`/日期后缀）→ 原始 id。
   **优先级于 2026-11-14 调整（用户决定）**：官方名压过静态表，且必须跟随厂商上游的实际命名变动 —— 上游改名后最长 24 小时（缓存 TTL）即反映到面板，不需要发新版本；静态表退化为「拿不到网络时的兜底」。派生只对 `deepseek-*` 形式的 id 生效，含空白的组合行（如 `A & B`）与外部 id 原样显示，不做任何改写。
   刷新与缓存：启动后首次校验抓一次；出现未知 id 时补抓一次（每次启动最多一次）；结果写 `shared_dir()/deepseek-models.json`，TTL 24 小时；无 API Key、请求失败或 `name` 缺失都静默回落到下一段。只取 `id` 与 `name`，其余字段（`context_window` / `effort` / `api_capabilities`）与额度面板无关，不解析、不落盘。
   注意：该端点属于 `api.deepseek.com`，与用量所在的 `platform.deepseek.com` 内部接口无关，**不解决路径/参数漂移**；用量口径来自平台控制台聚合，可能出现组合行（`A & B`）或已下线模型，因此**永不因为某个 id 不在 `/models` 里就丢弃它的用量**。
   诊断：`--test-deepseek --verbose` 打印所用端点 + 响应顶层键 + 每模型聚合 + `/models` 命中情况。
2. **候选链**：常量之外准备候选（`/api/v0/usage` → `/api/v1/usage` …），遇 404/410 逐个试，成功后写入 `shared_dir()/deepseek-endpoints.json`，之后优先用记住的。
3. **从登录窗学习**：hook 已经能看到 console 发出的每个请求；除 `Authorization` 外，把该请求的 `{url, 方法, 非敏感头}` 记成模板（token 仍只进 `deepseek-credentials.json`），路径/参数名/`x-*` 头都能自愈。
   2026-11-14 落地范围：**学习 `usage` 基础路径与 `x-app-version`**，写进 `shared_dir()/deepseek-endpoints.json`（`usageBase` / `appVersion` / `learnedAt`）；`usageBase` 取「去掉 `/amount`、`/cost` 之后的前缀」，只接受 `https://platform.deepseek.com/…/usage` 形式，`appVersion` 只接受 24 字符以内的 `[A-Za-z0-9._-]`——值来自远程页面，必须能挡住头注入。学到的基础路径与 `fetch_usage_body` 记住的端点是同一个字段，下次请求直接用它打头。页内只在签名（URL + 版本）变化时才上报，避免 console 自己轮询时反复触发。其余参数名/自定义头暂不学习，等真出现漂移再扩。
4. **兜底提示**（2026-12-05 落地）：HTTP 200 但 **month** 聚合全为 0（today 不参与判定——正常的 today 不得掩盖坏掉的 month）、而原始月报文的 `total` 行里仍有非 `REQUEST` 的正数时（`days[]` 一律不读，不算证据），`fetch_usage` 在 `apply_today` 之后调用 `usage_looks_unparsed` 置 `UsageInfo.usage_suspect`；面板用中性提示替换空列表：`Usage may be incomplete — the response format may have changed. Check for updates in Settings.`，并只在每个进程写一次 `webview.log`。它是诚实信号，不是失败：数字不改、不触发 30 s 重试。重取不会修复格式漂移（同一解析器），所以动作指向设置窗的版本检查，而不是「重新同步」。

边界：若上游改为服务端签名/设备指纹/验证码，静态重放无效，只能靠同进程 WebView2 的真实会话，或改抓页面数据。

## 7. 平台行为约定（不可回归）

- **单实例**：命名互斥锁 `QuotaTray.SingleInstance`（新名字，迁移期可与两个旧版并存）。
- **DPI**：窗口尺寸用 `LogicalSize`、位置用 `PhysicalPosition`（tao 在 `WM_DPICHANGED` 上会二次缩放物理尺寸）。
- **Win11 圆角**：每个窗口 `DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND`，圆角由 CSS 自绘。
- **便携模式**：exe 旁存在 `portable.dat` 时 `config_dir()` 与 `shared_dir()` 都等于 exe 目录，`settings.json`、`deepseek-credentials.json`、`deepseek-endpoints.json`、`deepseek-models.json`、`kimi-usage.json`、`deepseek-cache.json`、`webview.log` 全部留在该目录，否则 `%APPDATA%\QuotaTray`（共享文件在其 `shared\` 下）。便携只搬**文件**：凭证的值按 Windows 账号 DPAPI 封装，换账号/换机器解不开，设置窗显示 `Unreadable — re-enter`，重新登录是预期修法；Kimi 凭证始终来自 `~/.kimi-code`（`KIMI_CODE_HOME` 可覆盖），不随目录搬迁。**WebView2 的 user-data 目录不在便携范围内**（仍是 `%LOCALAPPDATA%\com.shawnqi.quotatray`）：登录窗使用 InPrivate 会话，关闭窗口或 `Clear` 后不保留 console cookies/localStorage；旧版默认持久 profile 会在升级后的首次启动被一次性清理（`login-profile-cleanup.v1` marker），之后的该目录只留本机四窗口的浏览器缓存。主题、间隔、tab、凭证、缓存不放在浏览器存储里，而在上面那些文件里；把 profile 指向可移动/只读卷只会换来空白窗口，所以不做，也不对外宣称「宿主机零残留」。开机自启是 HKCU 值 + 写入时的 exe 路径，不属于便携状态；目录搬走后，下一次启动会按下面「修复式自愈」把失效的值修回当前路径。
- **开机自启**：HKCU Run，仅用户域，永不请求管理员权限。Run 值只在显式保存设置时重写（`apply_auto_start`）；app 启动时在后台线程另做一次**修复式自愈**（`repair_auto_start`，避开离线网络路径的 SMB 超时）：`AutoStart` 为真而 Run 值缺失、读不出或**确定**指向不存在的文件（portable exe 被移动/替换）时，重写为当前 exe 路径。健康的值不动——从别处试运行一个副本不得改走自启目标；文件系统答不出或**卷根不可达**（可移除卷无介质、拔掉的盘符、离线映射盘/网络共享——`try_exists` 对这些同样回 `Ok(false)`，所以先探测卷根再判死）按「未知」处理、不重写；含 `%` 的 REG_EXPAND_SZ 式值读不到展开结果，同样不动。`AutoStart` 为假时启动不删除（删除只由显式保存触发）。任务管理器/设置里的禁用标记写在 `StartupApproved` 而不改 Run 值，自愈看到的是健康值，不会把它重新启用。诊断/测试实例（`QUOTA_TRAY_APP_DATA_DIR`）不参与。已知残余：`settings.json` 解析失败时 `load()` 回落默认值，自愈看不到 `AutoStart: true`，之后的一次保存会删掉 Run 值。
- **本地数据清理**：见 §5.5。helper 只能在主进程退出并取得 `QuotaTray.SingleInstance` 后删除；它用 `%TEMP%` 里的独立 WebView2 profile、不写 `config_dir()` 日志；便携模式只按白名单删文件，相对路径的 Run 值不判为当前 exe；`QuotaTray.exe`、`portable.dat`、`portable.dat` 之外的无关文件与 `%USERPROFILE%\.kimi-code` 永不触碰；`--test-cleanup` 无夹具根或目标越界时拒绝且不删任何东西；任何失败都以 `failed` 项留在结果窗，不静默、不假装成功。
- **面板交互**：托盘左键开合；失焦自动隐藏（settings/skills 打开时抑制）；隐藏后 300ms 内的托盘点击忽略（同一次点击造成的失焦）。**关掉设置窗要补一次收起判定**：抑制期间那次 blur 已经被丢掉，关窗也不会再产生新的 blur，所以 `close_settings` 之后 150ms 检查「面板可见且未获焦点」则收起（150ms 是留给 Windows 把焦点交还面板的时间）。
- **WebView2 recovery**：沿用 kimi 的策略——`ProcessFailed` 时就地重建窗口，不重启进程，`ExitRequested` 时 `prevent_exit`；重建单飞 + 1/2/5s 退避 + 30s 内 3 次封顶；诊断写 `webview.log`，永不写 token。
- **错误呈现**：所有 IO / 注册表 / 进程 / HTTP 失败都静默吞掉，只通过界面文字与状态字段暴露，**不弹对话框**。
- **settings.json**：`{ Theme, RefreshMinutes, AutoStart, ActiveTab }`，PascalCase，`serde(default)` 容忍缺字段；`ActiveTab` 缺省回 `kimi`，写入时也只接受 `kimi` / `deepseek` 两个值（其他一律当 `kimi`）。

## 8. 阶段计划与验收

> 2026-12-20 起，已完成的 P0–P5 阶段流水与 P5 之后记录迁至 [docs/history/phase-plan.md](docs/history/phase-plan.md)（原文存档，仍承载 `PLAN §8` 的引用）。现行验收口径看 §3–§7 与 `scripts/gates.sh`；新迭代不再往 §8 追加。

| 阶段 | 状态 | 验收原文 |
| --- | --- | --- |
| P0–P5 | 已完成（2026-11-14） | [阶段计划历史](docs/history/phase-plan.md) |
| P5 之后 | 迭代记录（2026-11-15 起） | 同上 |

## 9. 风险与未决

> 2026-12-20 起，已定案的历史条目（原文的删除线项）迁至 [docs/history/resolved-risks.md](docs/history/resolved-risks.md)。当前仍生效的风险与未决如下。

- **底部锚定改高**：`set_size` + `set_position` 在可见窗口上可能闪一帧；缓解：一次命令内完成、面板未显示时先定尺寸。
- **登录窗的通道可证伪**：`--test-login` 不依赖真人登录，它用 hook 自己的发送函数（`window.__quotaTrayCapture`）发一发 `kind=probe`，宿主收到即打印 `LoginWindow capture channel OK`，否则 `LOGIN-FAIL`。这条断言是「注入生效 + 导航被拦 + 消息解析」三件事的合成证据。
- **私有接口漂移**：见 §6；失败必须表现为可理解提示 + 可重试。
- **内存**：WebView2 常驻约 300MB，与现版 kimi 一致，不做优化承诺。
- **未决**：
  - **设置窗开关边界**：`--hair` 只给到 1.34:1（轨道描边），低于 WCAG 1.4.11 的 3:1。已改为 `--ink-2` 描边（5.67:1 亮 / 6.26:1 暗），开启态是 `--ink-1` 实心轨道，两态都能分辨；与 tab ring 同一取舍：状态不靠填色差，靠形状与位置。

## 10. 设计审阅工具（`demo/`）

```bash
PYTHONUTF8=1 python demo/build_ui_demo.py   # 所有窗口的一页快照（从真实 HTML/CSS 生成）
PYTHONUTF8=1 python demo/make_icon.py       # 图标三件套 + 图标评审页
bash demo/shot.sh demo/panel-demo-e.html out.png "bare=1&theme=dark&tab=ds" 560 900 2
PYTHONUTF8=1 python demo/crop_panel.py out.png out-crop.png 424 2
PYTHONUTF8=1 python demo/heights.py        # 五版 × 两 tab × 五状态的高度表
PYTHONUTF8=1 python demo/check_contrast.py # token 对的 WCAG 比值
```

`ui-demo.html` 支持 `?theme=dark` 与 `?focus=<id>`：后者给指定元素加 `:focus-visible`，用来审只存在于交互中的
键盘焦点环（`version-row` 这种行内按钮）。`focus({ focusVisible: true })` 是 Chromium 里让程序化聚焦也画
键盘环的开关，缺了它截图会「证明」一个其实没渲染的状态。

`shot.sh` 自动探测 Chrome → Edge（Windows 浏览器不能写 MSYS 路径，脚本内部用 `cygpath` 转换）。临时截图写 `.shots/`（已 gitignore），用完即删。

`demo/settings-save-demo.html` 是**冻结的决策记录**（2026-11-29）：设置窗的保存按钮放哪，四个版式并排画在真实的 404×677 窗口里。C（固定底栏）已按 §4 实现，A/B/D 是被否的备选——只作对照，不再演进，也没有生成器（和 `panel-demo-a/b/c.html` 同一类）。

## 11. 命名与路径

| 项 | 值 |
|---|---|
| 产品名 | `Quota Tray` |
| identifier | `com.shawnqi.quotatray` |
| crate / 前端包名 | `quota-tray` |
| exe | `quota-tray.exe` |
| 配置目录 | `%APPDATA%\QuotaTray`（便携模式：exe 同级） |
| 诊断覆盖变量 | `QUOTA_TRAY_APP_DATA_DIR` |
| DeepSeek 凭证 | `shared_dir()/deepseek-credentials.json`（值 `dpapi:` 加密，键名明文；不读取旧版 `~/.deepseek-planbar/credentials.json`） |
| DeepSeek 缓存（last-good） | `config_dir()/deepseek-cache.json`（时间戳含义是「本应用上次成功」，不共享） |
| DeepSeek 展示名 / 端点 | `shared_dir()/deepseek-{models,endpoints}.json`（账号侧，两个构建共用） |
| Kimi 本地用量索引 | `config_dir()/kimi-usage.json`（每个会话文件的已读字节 + 按天小计，只留 30 天；**不共享**，见 §5.1） |
| 日志 | `config_dir()/webview.log` |
| 清理 helper | 同一 exe 以 `--cleanup-helper --wait-pid <pid> --theme light\|dark` 启动；窗口 label `cleanup`；临时 WebView2 profile `%TEMP%\quota-tray-cleanup-<pid>` |
| 清理自检 | `quota-tray.exe --test-cleanup`（须 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 覆盖全部删除目标，否则拒绝；隔离根或夹具内复制 exe + `portable.dat`；不碰真实注册表；JSON 输出） |
| Release 资产 | `QuotaTray.exe`（便携）、`QuotaTray-v<ver>.zip`（源码 + 便携 exe）、`SHA256SUMS.txt`（不含安装包，2026-11-14 决定） |

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
