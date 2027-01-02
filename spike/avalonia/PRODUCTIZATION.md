# Quota Tray v2（Avalonia 壳）产品化计划草案（已暂缓）

> **当前状态：暂缓、仅归档，不执行（owner 决定，2027-01-02）。** owner 明确：「这个版本只做实验，我不限制体积和运行内存上限。」因此 S5 结论为 **Go（仅实验）**，不进入产品化；本文件不再是 S5 的放行门禁，不启动 P0–P4，不改 `main`、版本载体或发布线。
>
> 本文件原随 S5「条件 Go」产出，以下内容仅作为**未来若 owner 重新考虑 v2 产品化时**的参考；届时需由 owner 重新确认目标、发布约束与预算并重新启用，不能把本文件当作已批准的实施计划或当前待办。
>
> 输入：`REPORT.md` S5、`HANDOFF.md` 原始实验计划、`main` 的 `PLAN.md` 与 `AGENTS.md` 的 Critical traps、Slint 实验线 2026-11-21 的现场教训。S5 的证据口径与未验证项以 `REPORT.md` 为准。

## 1. 目标、优先级与边界

- **目标**：把已验证的 Avalonia 壳推进为可发布、可维护、可迁移的 v2 候选；保持 Quota Tray 的行为、数据口径、安全约束与用户数据。
- **优先级**：先解决发布形态/体积与后端单一事实源（P0），再补产品行为与登录/清理（P1–P2），然后做现场验证与发布工程（P3–P4），最后才谈切发布线。
- **不做什么**：
  - 不在本实验分支继续写产品代码，不合并 `spike/avalonia-demo` 到 `main`。
  - 不用 C# 重写全部业务后端，不长期维护两份数据实现；S3 已移植但未接线的 C# raw payload parser 必须在 P0 处置（删除或纳入对等验证/接线）。
  - 未过门禁不切 `release.yml`、不改版本载体、不发 release、不替换本机正式安装、不动 `../quota-tray-slint`。
  - 不把 PoC 的 probe 捕获说成真实登录闭环，不把 fixture 状态说成真实账号验收。
- **事实源**：行为合同以当前 `PLAN.md`、`docs/SPEC.md`、`docs/traps/` 与已发布 Tauri 为准；实验的 `REPORT.md` 只决定「Avalonia 是否值得继续」，不覆盖产品合同。

## 2. 放行门禁总表（未来产品化参考；当前不适用）

### 2.1 P0（是否投入产品化实施）

| 门禁 | 必须得到的结果 | 证据落点 |
|---|---|---|
| G0.1 发布形态 | 登录宿主不再把 WinForms/WebView2 拖进主壳；主壳恢复可用的 `sc-trim`（或 owner 明确接受另一形态），清掉可避免的 trim 警告；测得 fw / sc-single / sc-trim 载荷、启动、内存；完成单文件/AOT 评估（AOT 最小实验或书面不采用理由）；owner 书面接受运行时前提与体积预算 | 新分支的 P0 报告、publish 实测 JSON、AOT 结论 |
| G0.2 后端路线 | 对比「共享 Rust core（进程内/FFI）」与「常驻或短命 helper」，选一个；先处置 Core 已有 C# raw parser（1,329 行 / 59 测试、未接线）；明确不采用纯 C# 重写 1.5 万行业务，除非另有两个方案均被证伪的证据；给出接口/错误/构建/打包取舍 | 后端 ADR + raw parser 处置记录 + spike 证据（fixture 输出对照、启动/内存/包体） |
| G0.3 身份与迁移原则 | 写清 v2 切发布时如何取得 `QuotaTray.SingleInstance`、`QuotaTray` 自启值、`%APPDATA%\QuotaTray` 与 `shared` 凭据；旧 Tauri 退出、一次性导入、共存/回滚策略；beta 阶段是否继续用隔离身份 | 身份迁移 ADR（先设计，不在 P0 对真实用户目录实施） |
| G0.4 owner 决策 | 若未来重新启动产品化：由 owner 明确是否继续、可接受的发布形态/体积、真实登录与 DPI/IME 的放行位置、后端路线偏好 | 决策记录（可写在后续阶段 PLAN） |

**P0 的停止条件（满足任一即保持 Tauri / 条件 No-Go）**：

1. 拆分登录宿主或改纯 Win32 宿主后，主壳仍无法 `sc-trim`，且 owner 不能接受 framework-dependent 的运行时前提或自包含体积；
2. 共享 Rust core 的进程内/FFI 与 helper 方案在真实构建、错误边界或打包上均不可行，而纯 C# 重写会被迫复制主要后端；
3. 无法设计出安全、可回滚、不会让旧 Tauri 与 v2 同时争抢同一账号/自启/凭据的身份迁移路径；
4. owner 认为体积/维护成本/剩余风险不足以支持 v2。

### 2.2 Beta 与 v2 发布前必须满足（P1–P4 的累计门禁）

| 门禁 | 必须达到 |
|---|---|
| G1 行为/数据对等 | Tauri 既有行为按合同在 v2 成立：两个 provider 的凭据/解析/失败语义、last-good、单飞、失败 30 s 重试、配置间隔轮询、托盘 tooltip、CLI/App 版本检查、Skills、缓存/本地用量等；缺失项必须有 owner 明示决定，不得默默删功能 |
| G2 真实登录与凭据 | 真实 DeepSeek 账号在独立 InPrivate 宿主内完成一次「打开 → 登录 → 捕获同源 Bearer → 校验 → 保存 → 刷新出真实数据 → Clear 后失效」的闭环；token 不落日志/报告；DPAPI/shared 兼容；`verify-before-save`、Clear 必赢、候选 base 轮询、T24–T32 全部守住 |
| G3 真实数据与轮询 | 真实账号（或 owner 授权的隔离测试账号）在 v2 下显示真实 Kimi/DeepSeek 数据与错误；配置的 Refresh interval 真正驱动周期轮询与退避；探针输出不直接展示给用户；所有失败/部分失败/未配置/last-good 均有 UI 语义 |
| G4 现场覆盖 | 100/150/200% DPI、主屏右下锚定、至少一个多屏/混合 DPI 场景；中文 IME 独立候选窗/上屏/退格/Esc 证据（人工录制或自动截图）；TaskbarCreated（资源管理器重启后托盘恢复）；关闭/重开子窗、键盘可达性、WM_CLOSE 等回归 |
| G5 清理与自启 | v2 有与现版同等安全等级的本地数据清理 helper（白名单、隔离根、单写者、ready 握手、便携模式不误删、`--test-cleanup` 隔离证明，见 T43）；Auto-start 写入与自愈策略明确且经过隔离测试 |
| G6 发布工程 | 版本载体与门禁覆盖 v2 实际产物；`ci-avalonia.yml` 存在并成为 required check；`release.yml` + `make_release_zip.py` 能产出可校验的 v2 资产（exe/zip/SHA256SUMS）；`--test-*` 诊断入口和 runtime smoke 覆盖 v2；文档/陷阱/CHANGELOG 与回滚方案完成 |
| G7 视觉与回归 | 以 S12 为起点保持可复现视觉回归，覆盖主要状态与设置标签/数字；明确其 225%/Segoe UI 标定边界；产品化换字体/DPI 后重新标定门槛 |

**G1–G7 未全绿前，不发布 v2.0.0、不替换 `QuotaTray.exe` 发布资产、不把 v1 用户的默认更新指向 v2。** Beta 可作为独立身份的预览资产（另名/隔离目录/隔离互斥量），不得与正式 Tauri 抢同一身份或自动迁移真实数据。

## 3. P0 — 限定范围的技术 spike

### P0.1 发布形态与登录宿主拆分

**已知问题（S4/S3 实测）**：

- 当前 Avalonia 主项目同时带 `UseWindowsForms=true` 与 `Microsoft.Web.WebView2 1.0.4129.50`，用于 `--login-host` PoC；
- framework-dependent payload **30.82 MB（十进制 MB，折合 29.39 MiB）/ 41 文件**，`runtimeconfig.json` 需要 `Microsoft.NETCore.App` + `Microsoft.WindowsDesktop.App` 10；自包含单文件 **146.82 MB（十进制，折合 140.02 MiB）**；`sc-trim` 因 **NETSDK1175** 失败；
- S3（无 WinForms/WebView2）曾得到 fw 27.65 MiB、sc-single 97.67 MiB、sc-trim 37.55 MiB（带 IL2026；该警告来自 DEBUG 的反射式 JSON，是 P0 应清掉的项）。注意 S3 的 `resources.json` 与 S4 的 `publish-size.json` 单位不同，不要直接相减。

**备选（按推荐顺序评估）**：

1. **独立登录宿主 exe**：把 WinForms/WebView2 代码移到单独项目（主壳只负责启动/监控/关闭），主壳移除 `UseWindowsForms` 与 WebView2 包引用，恢复 trim；登录宿主可以是 framework-dependent（若接受 Desktop Runtime）或进一步评估纯 Win32/COM 自包含宿主。主壳 + 宿主的总分发载荷必须一起报告，不能只报主壳。
2. **纯 Win32/COM WebView2 宿主**：用 Win32 窗口 + `ICoreWebView2`（无 WinForms）替换 PoC 宿主；可以放在主壳内（若可 trim、无 WinForms 运行时依赖）或与 1 组合成独立宿主。先做最小 spike 验证 InPrivate、注入/取消导航捕获与关闭生命周期。
3. **维持现状**：只有 owner 明确接受 fw 30.82 MB（29.39 MiB）需 Desktop Runtime、sc-single 146.82 MB（140.02 MiB）且放弃 trim 时才成立；S5 不建议。

**P0.1 要交出的证据**：

- 主壳/宿主分别的 publish 目录、去掉 PDB 后的 payload、文件数、runtimeconfig 依赖；
- 三种形态（或最终候选形态）的启动到托盘、稳定态 private working set、面板打开后内存、进程数；live 探针/登录宿主运行时的额外进程要单列；
- 登录宿主 PoC 在隔离 profile 下 `--probe` PASS（InPrivate、注入、probe capture、伪造 nonce 丢弃、无 host object、关闭/父进程退出）；不要求真实账号；
- `dotnet test` 全过、app/Release 构建 0 warning；trim 发布无 NETSDK1175，清掉或隔离 DEBUG 反射 JSON 的 IL2026；
- **单文件/AOT 评估**：先以单文件 + trim 为主路线；AOT 作为备选，在 trim 后体积/启动仍不达标或 owner 要求时做最小 publish 实验（记录 Avalonia/XAML、反射式 JSON、WebView2 兼容性、体积与启动结果），或给出有依据的不采用理由（例如与 WinForms 不兼容）；
- 测试不读取真实 `%APPDATA%\QuotaTray`、HKCU Run 或真实 token。publish 后的 RID 锁文件改写按现有约定还原，不把 RID/ILLink 写进正常锁文件。

**P0.1 建议目标**：主壳恢复接近 S3 的 trim 体积（37.55 MiB 是基线，不是承诺），并把「主壳 + 登录宿主」的总量、运行时前提和启动体验交给 owner 确认；在 owner 书面接受前不进入 P1。

### P0.2 后端路线

**现状**：S3 起 Core 已经包含从 Rust 移植的 C# raw payload parsers：`KimiQuotaParser.cs`（526 行，解析 `/coding/v1/usages`）与 `DeepSeekParser.cs`（803 行，解析 DeepSeek balance/usage/today/drift），合计 1,329 行、59 个解析测试。它们目前只被测试引用；主程序 live 路径通过运行 `QuotaTray.exe --test-fetch/--test-deepseek` 取得结果 JSON，再由 `ProbeClient → ProbeJson` 解析（`ProbeClient` 只调用 `ProbeJson`）。凭据、网络、轮询、缓存、登录、清理、更新等其余业务仍在 Rust，但「只移植了格式化/布局」的描述不成立：仓库已有一份未接线的第二实现。Slint 线曾有 `quota-core` 抽取，但其分支停留在 2026-11-21，早于 `main` 的 v1.0.7–v1.0.13 多轮修复（调度/凭据清除标记、InPrivate、managed windows、清理 helper、CLI 两车道/Job Object 等）；**只能作结构参考，不能直接合并旧实现**。

**方案对照**：

| 方案 | 优点 | 代价/风险 | 备注 |
|---|---|---|---|
| 共享 Rust core → 进程内 native library（C ABI/P-Invoke 或等价） | 业务单一事实源；稳定态 1 进程；避免为内部数据重复 JSON 序列化 | Rust/C# 边界、panic 不能越过 FFI、构建链更复杂、打包与 trim/AOT 交叉影响 | 若做，先发零依赖的文本/JSON 边界小实验验证 ABI、错误与释放 |
| 共享 Rust core → helper（常驻或短命） | 隔离好、边界清晰、易调试；可先复用现有 `--test-*` 形状 | 多进程/IPC/启动开销；必须管理子进程生命周期、崩溃与权限，测量口径要重做 | 短命探针最简单但频繁轮询成本高；常驻要证明不泄漏、退出清理干净 |
| 纯 C# 重写业务 | 单语言、边界最少；Core 已有 raw payload parser 可少写一段解析 | 约 1.5 万行 Rust 的逐项对等成本极高；现有 raw parser 只覆盖解析且未接线，凭据/网络/轮询/缓存/登录/清理/更新仍需全部对齐；失败语义/traps 容易漂移 | 仅在 1、2 均被实测证伪、且 owner 接受成本时考虑；默认不推荐 |

**P0.2 要交出的证据**：

- 用共享 core 的候选实现读取既有 fixtures（至少涵盖 Kimi managed/legacy/钱包/失败与 DeepSeek full/partial/error/suspect/未配置），输出与当前 Tauri 探针的 JSON/字段语义逐项对照；对比可写成测试或报告，不提交真实 token；
- 对现有 C# raw parsers 给出明确处置：若选共享 Rust core，默认删除/移出生产代码（测试可保留作迁移对照，但不得形成第二事实源）；若选纯 C# 路线，则把它们接入 live 并补齐全链路对等证明；
- 测量候选接入后主壳的启动/内存/进程数与打包影响（尤其 FFI 的 native 资产是否又破坏 trim）；
- 错误/panic/取消/超时边界和凭据不泄漏；子进程或 FFI 的退出清理；
- 选择一条路线并写明排除其它路线的证据。若选 helper，说明短命 vs 常驻与预计调用频率；若选 FFI，先证明失败不会拖垮壳。

**P0.2 建议**：先处置 Core 已有但未接线的 C# raw parsers（避免继续扩成第二实现），再优先验证共享 Rust core 的 FFI 路线，失败再评估 helper；把 `--test-*` 的「诊断输出形状」与「内部调用」分开，避免把测试接口当长期架构。

### P0.3 身份与迁移 ADR

要写清楚而不在 P0 动真实用户数据：

- 正式身份：`QuotaTray.SingleInstance`、`HKCU\...\Run\QuotaTray`、`%APPDATA%\QuotaTray`（含 `shared\deepseek-credentials.json` 等）与便携模式的 `portable.dat` 边界；
- v2 首次启动：检测旧 Tauri 是否运行/是否留下自启；需要旧版退出后持锁；导入 settings 的字段（含 `ActiveTab`、主题、间隔、自启）并保留 `shared` 凭据（DPAPI 绑定同一 Windows 用户）；
- 双版本共存：v2 beta 继续用隔离身份（如 `QuotaTray.Avalonia` 一类）时不写正式目录、不写正式自启；正式切换时先卸载/禁用旧自启，再写 v2 自启；
- 回滚：保留旧 Tauri 可执行文件与数据兼容路径，迁移失败不能丢旧 settings/凭据；不自动删除未知文件；
- 卸载/清理：v2 的清理 helper 沿用既有白名单与隔离语义（T43），不得因身份迁移新增对用户目录的宽泛删除。

**P0.3 交付**：ADR（状态机、路径表、失败回退、需要新增的测试）；G0.3 未通过前不写正式身份/自启。

## 4. P1 — 共享后端与行为对等

通过 G0 后另立实现计划；建议顺序：

1. 先按 P0.2 的决策清理/处置 Core 既有 C# raw parsers，再提取/接入共享 Rust core（来自当前 `main` 的 `src-tauri` 或等价单一源），建立 C# 侧数据模型与序列化边界；不再新增第二份业务解析。
2. 接入凭据与设置：Kimi 凭据链、DeepSeek DPAPI/shared 凭据、隔离 settings 读写、ActiveTab 即时落盘、间隔归一、Auto-start 读取/保存/自愈（先写隔离目录的测试，再写正式身份）。
3. 接入数据面：DeepSeek amount/cost/usage/models、Kimi managed/legacy/wallet、月/今日范围形状、last-good、suspect/drift、endpoint 候选/学习；C# 只做展示映射。
4. 接入运行面：两个 provider 各自己的 poller/last-good；配置间隔 + 失败 30 s；单飞；手动/悬停刷新；凭据变更等待 gate；托盘 tooltip 三行 + update 行；hover prefetch。
5. 接入更新/辅助能力：CLI 版本检查（60 s Job-Object 限时、独立发布本地/网络、30 s 被动复查）、App 自更新 check-only、Skills 扫描、Kimi 本地 usage 扫描（cache/decode/CLI）、主题跟随系统。
6. 把诊断入口做成 v2 可执行的 `--test-*` 等价物；至少 `--test-fetch`、`--test-deepseek`、`--test-usage`、`--test-cleanup` 可无桌面/隔离运行，供 runtime smoke 使用。

**验收方向**：同一组 fixtures 上 v2 与 Tauri 的数据/显示语义一致；新增/保留的 traps 回归测试通过；不能用「实验 S3 已过」代替产品行为验收。删除/推迟任何 Tauri 已有功能都必须单独列 owner 决策，不能悄悄缩水。

## 5. P2 — 完整登录、凭据与清理 helper

### 5.1 登录与凭据（高风险）

- 采用 P0 选定的宿主方案；WebView2 运行在 InPrivate、独立 profile、无主壳 IPC/host object；
- 复用 `src-tauri/src/login.rs` 的注入 hook / 取消导航 `/capture` 语义（只接受同源 `Authorization: Bearer`、每窗口随机 nonce、短 token 忽略、`NewWindowRequested` 策略）；
- 补齐 PoC 没做的闭环：凭据状态/来源、校验（2xx + 干净 envelope，瞬时失败一次重试）、DPAPI 保存、`shared` 兼容、`verify-before-save`、Clear（先 bump epoch/clears 再写空记录，Clear 必赢）、endpoint 学习、UI 反馈；
- 错误/超时/关闭/父进程退出（含 WebView2 冷启动慢、用户取消、网络失败）只呈现中性 UI，不弹窗；
- 真实账号人工闭环 + 可复现证据（不提交真实 token、截图/日志脱敏）；证明 Clear 后旧捕获不能复活。

### 5.2 本地数据清理 helper

- 实验明确没做；产品化必须按现版语义补齐，不能把清理功能删掉或降级。
- 采用单写者：主进程退出并交接 `QuotaTray.SingleInstance`；helper 先写 ready 标记，主进程等就绪后才隐藏/退出；失败则保留应用并报 `helper-start-failed`；
- 隔离 profile 放 `%TEMP%`；普通/便携白名单、目录目标严格校验、注册表仅在绝对路径可证明指向当前 exe 时才删、`--test-cleanup` 必须有夹具根且拒绝未授权；
- 测试覆盖 ready/超时/早退、清扫陈旧目录、删除失败继续剩余项、便携 `<name>.tmp-<pid>` 白名单、单写者；安全口径以 T43 为准。

## 6. P3 — 现场验证与体验

- **真实数据**：用授权的真实账号在 v2 live 路径显示 Kimi/DeepSeek，覆盖成功、无凭据、失败、部分失败、suspect、legacy、三窗口 managed+weekly+monthly 等状态；证据可脱敏，不提交真实 token。
- **轮询与失败语义**：配置 1/5/10/30 min 间隔（测试可用缩短/注入时钟）验证周期、退避、30 s 重试、单飞、手动刷新、凭据变更等待、hover 预取、应用闲置后的调度恢复。
- **登录**：真实账号完整闭环（见 G2）；WebView2 冷启动/关闭/重试/超时；宿主与主壳进程生命周期。
- **IME**：真实中文输入法手工实测 + 独立录屏/截图/脱敏日志（含候选窗、上屏、退格、Esc、保存后读回与不泄露原文），记录输入法/DPI 环境；至少覆盖一个输入法与 225% 主屏。
- **DPI/多屏**：100/150/200% 单屏 + 主屏 225% 多屏/混合 DPI；右下锚定误差、夹取滚动、设置/Skills 居中、阴影/圆角、字体替换（若系统缺 Segoe UI 的预期）至少人工记录。
- **托盘/窗口生命周期**：TaskbarCreated 实机（重启 Explorer 或等价注入）、托盘溢出/固定图标、失焦隐藏、300 ms guard、Alt+F4/WM_CLOSE、子窗抑制/关闭收起、键盘焦点/分段控件、标题栏拖动位置。
- **视觉回归**：保留 `evidence/s12` 的可复现流程；产品化后按所用字体/DPI 重标定；把未进 tracked manifest 的次要状态补入或被 owner 明示接受。
- **Beta**：可用独立身份/名称发预览资产，明确「不替代正式版、不自动迁移」；收集崩溃、内存、DPI、登录与数据反馈；不在 beta 阶段争抢正式身份/自启/共享凭据的写权限（只读共享凭据需按 T31 设计）。

## 7. P4 — 发布工程、CI 与切换

1. **版本载体**：为 v2 定义完整载体清单（至少覆盖 app 项目/构建属性/锁文件与打包输入），在 `scripts/release/check_versions.py`（或 v2 等价门禁）单点校验；切换前保留现行五处 Tauri 载体不变，切换时不得留下失效门禁。
2. **CI**：新增按路径过滤的 `ci-avalonia.yml`（build/test/format/contrast/视觉/锁文件/静态检查），并在 GitHub 上设为 required check；CodeQL/gitleaks 覆盖 C#/Avalonia 资产。未在 runner 上实跑过不称绿。
3. **发布线**：`release.yml` 能构建 v2 发布产物（先 draft；若 P0 选择单文件/trim/AOT，按该形态固化产物），`make_release_zip.py` 打包 v2 exe/源 zip/`SHA256SUMS.txt`；源文件集继续受控，资产名/校验与实际字节一致；发布说明从 `CHANGELOG.md` 生成并保持双语。
4. **自更新与诊断**：v2 的 `--test-app-update`、自更新 check-only、`--test-*` 与 runtime smoke 全部接入 CI/本地门禁；明确从 v1 检查到 v2 release 时的更新提示路径（仍只提示、不自动下载/执行）。
5. **迁移与回滚**：按 P0.3 ADR 实施一次性迁移；旧 Tauri exe 保留备份/卸载说明；v2 迁移失败不破坏旧数据；切换后回滚步骤能被非开发者执行。
6. **文档/门禁**：更新 `PLAN.md`、`HANDOFF.md`、`AGENTS.md` 的相关段落/陷阱、`CHANGELOG.md`、`README`、`SECURITY.md`、`scripts/runtime_smoke.py` 与 review pack（若适用）；实验分支证据只作来源，不直接充当产品验收。
7. **发布动作**：只有 G1–G7 与版本/tag 门禁全绿、owner 人工检查 draft 资产并 Publish 才生效。发布后复核三资产大小/哈希与最新标记，记录进 `HANDOFF.md`。

## 8. 专属风险与 kill criteria（产品化阶段）

| 风险 | 早期信号 | 处置 |
|---|---|---|
| 登录宿主拆分后总包体仍大（主壳 + 宿主 + .NET 运行时/WebView2 启动） | P0.1 总量超出 owner 预算，或宿主需额外大运行时 | 改纯 Win32/COM 宿主；评估共享 runtime 的 fw 组合；仍不可接受则保持 Tauri |
| FFI 路线崩溃/内存泄漏/trim 冲突 | 边界实验失败、native 资产又破坏 trim 或 ABI 不稳 | 退回常驻/短命 helper 重新评估；不硬上 |
| 后端对等成本被低估 | 已有 1,329 行未接线的 C# raw parser；P1 若继续出现大量 C# 重写、合同测试频繁失败 | 先把 raw parser 处置成单一事实源；回到共享 Rust core；砍范围需 owner 决定；不要双实现 |
| 真实登录/安全门槛过不了 | 真实控制台行为变化、WebView2 冷启动超时、Clear 竞态 | 停在 P2，先修安全与一致性；不得以「PoC 曾 PASS」放行 |
| 双版本/身份迁移导致用户数据丢失或两托盘 | 用户同时跑旧 Tauri 和 v2；自启/锁冲突 | 强调单实例交接、备份、回滚；beta 用隔离身份；必要时发布前强制退出旧版 |
| 领域漂移（main 继续迭代 v1.x） | v2 分支落后修复/新 trap | 立项即定义同步点与 owner；每阶段 rebase/对照 main 的 traps 与测试，不冻结在旧行为 |
| 现场证据补不齐（DPI/IME/TaskbarCreated） | 只在大屏 225% 或合成输入下通过 | 加入 beta 准入门禁；明确未覆盖环境，不用自动化截图冒充人工 IME |
| 发布/CI 工程遗漏 | 只在本地 `dotnet build` 绿、release 资产缺失/版本不一致 | P4 清单 + draft release 演练；CI 进 branch protection 后才宣布就绪 |

## 9. 原建议的下一轮工作单（当前不执行；若未来 owner 重启产品化）

> 以下均未启动；当前版本只做实验，不执行本节。

1. 开新分支/新计划（不复用实验分支做产品实现），冻结 `main` 当前基线并在 P0 报告中记录。
2. P0.1：拆登录宿主（先做独立 exe + 主壳移除 WinForms/WebView2 引用），跑三种 publish 与登录 probe；如包体/运行时仍不理想，再做纯 Win32/COM 宿主 spike。
3. P0.2：处置 Core 既有 C# raw parser，并做最小 Rust core FFI spike（或先 helper 对照），用 fixtures 验证数据语义与错误边界，记录启动/内存/包体。
4. P0.3：写身份迁移 ADR，完成 owner 决策记录。
5. 回到 owner：P0 三项都有证据后再决定是否进入 P1；若否，关闭 Avalonia 线并保留此报告作为决策依据。

## 10. 最终定义（v2 可发布）

- S5 的条件全部关闭：发布形态/体积获 owner 接受，真实登录与真实数据/轮询闭环，身份迁移与回滚可执行，多 DPI/IME 有独立证据，清理 helper 与自启等价，CI/版本/发布/诊断门禁全绿；
- v2 在 `PLAN.md` 的合同与 `docs/traps/` 的安全底线内运行，旧 Tauri 用户有明确迁移路径；
- 若任一条件无法满足，保持 Tauri 主线并如实记录「No-Go / 条件 No-Go」，不切发布资产。
