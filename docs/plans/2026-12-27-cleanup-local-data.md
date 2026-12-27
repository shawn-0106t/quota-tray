# 清理本机用户数据：一键 helper 实施记录

> 状态：**已实施（2026-12-27）**，行为契约并入 [PLAN.md](../../PLAN.md) §5.5、§7、§11；本文记录实施依据、范围与验证口径，不是日常维护的契约。交互原型见 [2026-12-27-cleanup-data-flow-demo.html](2026-12-27-cleanup-data-flow-demo.html)（仅演示，不执行清理）；决策见 [ADR 0001](../adr/0001-local-data-cleanup.md)。

## 1. 范围（用户 2026-12-27 确认）

- 只清理 Quota Tray 自己的用户数据，保留 `QuotaTray.exe`；不做完整卸载、不提供卸载器。
- 普通模式：`%APPDATA%\QuotaTray`（含 `shared\`）、`%LOCALAPPDATA%\com.shawnqi.quotatray`（WebView2 profile 与 `login-profile-cleanup.v1`）、HKCU Run `QuotaTray` 值。保留 `%USERPROFILE%\.kimi-code` 与其他目录；文案写明 `shared\` 与其他 Quota Tray 构建共用账号、它们需要重新登录。
- 便携模式：exe 同级只删固定白名单 `settings.json`、`deepseek-credentials.json`、`deepseek-endpoints.json`、`deepseek-models.json`、`kimi-usage.json`、`deepseek-cache.json`、`webview.log` 及 `<上述名>.tmp-<pid>`（pid 仅 ASCII 数字）；不整目录删、不递归。删共享的 `%LOCALAPPDATA%\com.shawnqi.quotatray`（同账户其他副本只重建缓存）；Run 值仅在指向当前 exe 时删。保留 `QuotaTray.exe`、`portable.dat`、其他同级文件/子目录、`%APPDATA%\QuotaTray`、`%USERPROFILE%\.kimi-code`。

## 2. 实现落点

| 层 | 文件 | 内容 |
|---|---|---|
| 后端计划/执行 | `src-tauri/src/cleanup.rs` | `CleanupMode` / `RegistryPolicy` / `CleanupContext`、白名单与 `.tmp-<pid>` 判定、Run 值解析与 `startup_disposition`、目录安全护栏、逐项结果、helper 运行时与五个命令、`--cleanup-helper` 入口、`--test-cleanup` |
| 后端接线 | `src-tauri/src/lib.rs` / `main.rs` / `state.rs` / `settings.rs` / `panel.rs` | `local_data_info`、`clear_local_data`（单次启动守卫、spawn helper、隐藏窗口、120 ms 后退出）；`install_panic_log_to`；helper/`--test-cleanup` 在互斥锁之前分派；`read_run_value_result` / `delete_run_value` / `portable_marker`；`primary_scale` / `work_area_phys` 暴露给 helper 居中尺寸 |
| 前端设置窗 | `settings.html` / `src/settings.ts` / `src/settings.css` / `src/theme.css` | `Local data` 区块与确认层（两套模式清单由 `local_data_info` 选择）；初始焦点 `Cancel`、Tab 圈内、Esc/遮罩取消、背景 `inert`；确认调 `clear_local_data`，失败/超时恢复并说明未删除；`--scrim` 与 `.btn.primary` 共享原语 |
| 前端 helper 窗 | `cleanup.html` / `src/cleanup.ts` / `src/cleanup.css` / `src/cleanup-view.ts` | 四步进度与逐项结果（`textContent` only）、`cleanup_state` 100 ms 轮询、`Try again` / `Close` / `Open Quota Tray`、按内容上报高度；`cleanup-view.ts` 纯映射由 `tests/frontend/cleanup-view.test.ts` 钉住 |
| ACL | `src-tauri/permissions/app.toml`、`capabilities/cleanup.json`、`scripts/check_command_acl.py` | 新增 `app-cleanup`（5 个命令，仅 `cleanup` 窗口）；`app-settings` 增 `local_data_info` / `clear_local_data`；ACL 脚本认识第 5 个页面，并只对真正 import `common.ts` 的页面计入其 `get_state` 调用 |
| 构建/生成物 | `vite.config.ts`、`demo/build_ui_demo.py`、`demo/heights.py`、`demo/make_readme_shots.py`、`demo/ui-demo.html`、`docs/screenshot-*.png` | 第 5 个 Vite 入口 `cleanup.html`；演示页加入 helper 成功/失败两态并重新测量 README 裁剪框（`CROP=(30,548,2690,2420)`，截图 1200×845） |

## 3. 关键决定

- **单一写入者**：helper 不抢启动互斥锁，先等主进程 pid 退出（15 s 上限）且 `QuotaTray.SingleInstance` 可用，再取得并持有到结束；`Open Quota Tray` 先释放再拉起主程序。这样清理期间新启动的主实例会照常因单实例检查退出，不会与删除赛跑。
- **helper 的 WebView2 profile 在 `%TEMP%\quota-tray-cleanup-<pid>`**：使用 `WebviewWindowBuilder::data_directory`；若沿用 app profile，删完会被自己的 WebView2 立即重建。helper 也不调用 `recovery::log`；panic 日志写到该临时目录，退出后最多重试 40×150 ms 删除；下次 helper 启动只清扫 pid 已退出且 mtime 超过 10 分钟的遗留目录（存活 helper 的临时 profile 不会被误删）。
- **不会重建被删的目录**：helper 在 `run_helper` 里清空 `context.config_mut().app.windows`，只动态创建 `cleanup` 窗口；`--cleanup-helper` 在 `main.rs` 中早于 `install_panic_log` 与互斥锁分派（`run_helper` 自己把 panic 日志定向到临时目录）。
- **失败如实回报**：每项 `removed` / `absent` / `skipped` / `failed` + 稳定 reason code；单项失败继续其余步骤；等待超时/互斥锁被占时不执行删除；`Try again` 重跑整份幂等计划。
- **护栏**：目录目标必须为绝对路径、含真实路径分量、不含 `.`/`..`、且不是 exe 或 exe 的祖先（大小写不敏感，并在路径存在时比对 canonical 路径；`APPDATA` 缺失时 `config_dir()` 会回落到 exe 目录）；`QUOTA_TRAY_APP_DATA_DIR` 隔离模式下 config 与 app-local 目录折叠到同一隔离根、只删它一次且不碰注册表。`--test-cleanup` 自身强制夹具根：只有 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向一个已存在绝对目录、且本次计算出的每个删除目标 canonical 后都在该根内才会动手，否则以 `isolation-required` 退出 1 且不删任何东西（普通模式：config 与 profile 目标；便携模式：exe 目录与 profile 目标）。便携 Run 值只接受绝对路径候选；相对路径产生不了"证明"，按 `unparseable` 跳过。
- **不改的语义**：`QuotaTray.SingleInstance` 名字不动（T05）；`~/.kimi-code`、`QuotaTray.exe`、`portable.dat` 永远不是目标；没有卸载器、不自动更新。

## 4. 验证

- **Rust 单测**：`cargo test --locked --lib` → **150 passed**，其中 `cleanup` 新增 13 条：便携白名单与 `.tmp-<pid>` 严格匹配（`notes.tmp-1` 不删）、普通/便携/隔离根三种删除计划与保留项、exe 所在目录目标被拒（含大小写变体与 `..` 拼写）、注入式删除失败仍继续其余项（`in-use` / `access-denied`）、Run 值的普通 vs 便携条件（大小写、引号、尾随参数、规范路径、`%VAR%`/空值/相对路径不删）、`io` 错误码映射、便携 marker 规则、`--test-cleanup` 夹具根包含性（含缺失尾部的路径与根外/`..` 拒绝）。
- **前端**：`npm run test:frontend` → **41 passed**（新增 `cleanup-view.test.ts` 6 条，含 `Failed — I/O error` 文案）；`npx tsc --noEmit` / `-p tsconfig.test.json` / `-p tsconfig.node.json`、`npm run build`、`check_command_acl.py`（含 `cleanup` 窗口）通过。
- **runtime smoke（隔离）**：`scripts/runtime_smoke.py` 新增 `--test-cleanup` 三步——先在装有 `settings.json`/`shared/` 的“假想受害者”上不带 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 运行，断言退出非 0、`ok:false`、`error:"isolation-required"` 且文件仍在；再跑普通模式（`QUOTA_TRAY_APP_DATA_DIR` = `QUOTA_TRAY_CLEANUP_TEST_ROOT` = 隔离根，含 `shared/`、`EBWebView`、临时残留）与便携模式（复制 exe 到夹具根内 `app/` + `portable.dat`，`LOCALAPPDATA`/`APPDATA` 都指向同一夹具根内，断言只删 7 个白名单文件 + 1 个 `.tmp-<pid>`、保留 exe/`portable.dat`/无关文件、不碰 `%APPDATA%\QuotaTray` 与同级无关目录）；不触碰真实注册表。
- **真实 helper 窗口（本地桌面）**：用嵌入前端的 debug 构建启动 `--cleanup-helper --wait-pid 999999 --theme dark`，WebView2 CDP 读取真实窗口：overlay 根目录被删、结果视图显示 `Local data cleared` / `Settings, credentials and caches — Removed` / `Startup entry — Skipped (test mode)`，点击 `Close` 后 helper 退出；截图对照深色主题。
- **主进程 → helper 交接（本地桌面，隔离 override 根 + 临时独立互斥锁/标识的测试构建，测后已还原）**：主进程自动触发与 `clear_local_data` 相同的命令后退出，helper 进程（`--cleanup-helper --wait-pid <main pid> --theme dark`）启动并删除 override 根；用于验证等待退出、接管互斥锁与清理真实路径。业务代码的最终构建不含任何测试钩子。
- **设置确认框（真实构建产物）**：Edge headless 加载 `dist/settings.html`，mock `window.__TAURI_INTERNALS__` 后 21/21 检查通过——普通/便携两套清单、初始焦点 `Cancel`、Tab 圈内、Esc/遮罩取消并归还焦点、背景 `inert`、取消不调用 `clear_local_data`、`helper-start-failed` 时对话框保持并提示未删除、成功时 `Closing…` 忙态与 12 s 兜底恢复（主进程先等 helper 页面写就绪标记，最长 8 s）。截图在 404px 宽（真实窗口宽度）检查两种模式。
- **设计生成物**：`demo/build_ui_demo.py` 重新生成 `demo/ui-demo.html`（含 helper 成功/失败两态与设置窗 `Local data` 区块）；`demo/check_contrast.py` 20/20；`demo/make_readme_shots.py` 重新生成 `docs/screenshot-{light,dark}.png`（1200×845）；`#m-product` 高度：settings card 863 / window 919，cleanup-done 278/334，cleanup-failed 310/366（其余未变：main-kimi 501/557、legacy 551/607、deepseek 545/601、skills 464/520、menu 172/220）。`demo/heights.py` 的 Edge `--dump-dom` 在本机仍返回空（旧已知问题），高度用同页 CDP 读取。
- **原型**：`docs/plans/2026-12-27-cleanup-data-flow-demo.html` 增加“确认框范围”普通/便携切换（`?mode=portable` 直达）、便携范围与条件启动项说明，并更新范围/备注与步骤说明。
- **不覆盖**：托管 runner 不跑需要桌面/真实 WebView2 的 helper 窗口测试；真实用户数据（真实 `%APPDATA%\QuotaTray`、真实 WebView2 profile、真实 HKCU）在开发与验证中未被删除或改写。

## 5. 残余

- helper 的 `%TEMP%\quota-tray-cleanup-<pid>` 为尽力删除；被强杀时最多残留十分钟，下次 helper 启动清扫。
- `--test-cleanup` 的便携模式依赖环境变量 `LOCALAPPDATA` 解析 profile 目标（真实 helper 用 Tauri 的 known-folder 解析）；这只影响自检路径，不影响产品行为。
- `QUOTA_TRAY_CLEANUP_TEST_ROOT` 是显式授权根，不是“一次性目录”的证明：把它指向过宽的真实目录（如 `…\AppData`）仍会授权删除根内的真实目标；变量名、默认拒绝（`isolation-required`）与 smoke 的“假想受害者”用例降低误用，未再收紧。
- 正常模式删除 `%APPDATA%\QuotaTray\shared` 会让同一账户下其他 Quota Tray 构建（如 Slint spike）需要重新登录；WebView2 profile 被删会让它们下次只重建缓存。确认框已写明这两点。

## 6. 独立审查

独立只读 subagent（默认模型、reasoning effort=max，加载 `code-review`）首轮 **Request Changes**：1 High（`--test-cleanup` 未强制隔离）、1 Medium（相对 Run 值被按 helper CWD 误判为当前 exe）、5 Low + 1 nit（运行中 `cleanup_close`、`Try again` 按钮竞态、helper 工作区回退日志重建 `webview.log`、目录护栏大小写/点段、ARIA 范围、`io-error` 文案、构建失败日志丢失、ACL 注释）。全部修复后复审 **Approve**（7 项全关，无阻断回归）；两条非阻断备注（HANDOFF 计数/描述、`retryCleanup` 异常分支按钮恢复）已顺手修复，第三条（`QUOTA_TRAY_CLEANUP_TEST_ROOT` 为显式授权根）记为上面 §5 的设计残余。原文与逐项处理见 [2026-12-27-local-data-cleanup](../reviews/2026-12-27-local-data-cleanup/README.md)。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
