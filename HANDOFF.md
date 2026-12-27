# HANDOFF — Quota Tray

> 快照：**2026-12-27（v1.0.12 已由维护者人工 Publish 为 Latest（2026-12-27 21:49:05 +08:00）；[PR #80](https://github.com/shawn-0106t/quota-tray/pull/80) 与发布 PR [#81](https://github.com/shawn-0106t/quota-tray/pull/81) 均已 squash 合入 main；三资产与 `SHA256SUMS.txt` 发布前后已核对；同日全量 review（首轮 Request Changes：1 Medium + 7 Low）的 IR-01..IR-08 及复审新 Low / 最终确认发现（NF-01..NF-04、FV-01）均已修复并复审/最终确认 **Approve**）**。最新发布 **v1.0.12**（2026-12-27，Latest）；上一版 v1.0.11（2026-12-25）。[最近一次全量 review 归档](docs/reviews/2026-12-27-full-review/README.md)。
> 本文件是进度快照，不是契约；契约在 [PLAN.md](PLAN.md)，代理规则在 [AGENTS.md](AGENTS.md)，文档统一入口见 [docs/README.md](docs/README.md)。
> 不在这里维护 `main` 的 40 位 SHA：需要时用 `git log --oneline -1`，`scripts/check_docs.py` 会拒绝手写 SHA。发布历史见 [CHANGELOG.md](CHANGELOG.md)；更早的交接流水账见 [docs/HANDOFF-archive.md](docs/HANDOFF-archive.md)。最新全量 review 见 [docs/reviews/2026-12-27-full-review/README.md](docs/reviews/2026-12-27-full-review/README.md)（上一轮为 [2026-12-20](docs/reviews/2026-12-20-full-review/README.md)）；2026-12-19 的 Tauri 全量审查与修复见 [docs/reviews/2026-12-19-tauri/README.md](docs/reviews/2026-12-19-tauri/README.md)。

## 现在的位置

- **当前（2026-12-27）**：清理用户数据（方案 A · 一键 helper）已实施并通过两轮独立审查 **Approve**；随后全量 review（独立审查员 Request Changes，1 Medium + 7 Low）的 IR-01..IR-08、复审新 Low NF-01..NF-04 与最终确认发现 FV-01 均已修复并复审/最终确认 **Approve**，[PR #80](https://github.com/shawn-0106t/quota-tray/pull/80) 已 squash 合入 `main`（`5d5b9c2`），本地门禁 `bash scripts/gates.sh` 全绿（Rust 155、前端 41、smoke 8 项）。v1.0.12 已通过 [PR #81](https://github.com/shawn-0106t/quota-tray/pull/81) 发布：发布改动仅含五处版本载体、`CHANGELOG.md` 定稿、`AGENTS.md` 发布历史与 `HANDOFF.md`，无运行时改动；PR 已 squash merge 为 `727aac8`，轻量 tag `v1.0.12` 指向同一提交，Release run [52114622705](https://github.com/shawn-0106t/quota-tray/actions/runs/52114622705) 全成功，维护者已人工 Publish。本机正在运行的已发布 `QuotaTray.exe`（v1.0.11，另一目录）持有真实单实例互斥锁，验证全程未停止或替换它。
- 最新发布 **v1.0.12** 已 Published 为 **Latest**（2026-12-27 21:49:05 +08:00，维护者人工 Publish；[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.12)，release ID `499584635`）；上一版 v1.0.11（2026-12-25）。五个版本载体均为 `1.0.12`；`CHANGELOG.md` 顶部 `## [Unreleased]` 为空，`## [1.0.12] — 2026-12-27` 为最新已发布定稿段。发布 PR [#81](https://github.com/shawn-0106t/quota-tray/pull/81) 已 squash merge（merge commit `727aac8`，2026-12-27），轻量 tag `v1.0.12` 指向同一提交。上一版的 PR [#74](https://github.com/shawn-0106t/quota-tray/pull/74) 已 squash merge（merge commit `99c3106`，2026-12-25 20:00:13 +08:00），轻量 tag `v1.0.11` 指向同一提交。
- Kimi Code 月额度迁移已通过 PR [#71](https://github.com/shawn-0106t/quota-tray/pull/71) 合入 `main`（squash merge commit `21e0cfd`，2026-12-25）；`main` 与 `origin/main` 同步，特性分支已删除。用户已确认候选 release 构建（仓库相对路径 `src-tauri/target/release/quota-tray.exe`，构建于 2026-12-25 16:05:41，文件版本仍为 `1.0.10`）人工检查无问题。v1.0.11 发布改动仅含五处版本载体、`CHANGELOG.md` 定稿、`AGENTS.md` 发布历史与 `HANDOFF.md`，不改变运行时行为。
- PR [#61](https://github.com/shawn-0106t/quota-tray/pull/61) 已 squash merge（merge commit `cb7538f`），包含 2026-12-19 Tauri 全量审查的 M1/M2/M3 修复；审查 Low L1–L4 未修（已接受为已知遗留，不修）。PR [#63](https://github.com/shawn-0106t/quota-tray/pull/63) 已把 2026-12-20 全量 review 归档合入 `main`（`f19aaec`）；`main` 仍 PR-only。
- 2026-12-20 重新发起的全量 review 已完成并归档：[2026-12-20 全量 review](docs/reviews/2026-12-20-full-review/README.md)。独立审查员 + 主审结论 **Approve**，0 Critical / 0 High / 0 Medium，**4 Low（IR-01..IR-04）已由用户决定不修，接受为已知遗留**；旧 L1–L4 也接受为已知遗留、不修。
- 根目录只保留标准项目文档；历史审查在 `docs/reviews/`。`REVIEW-PACK.md` 是可再生的 gitignored 输入包，本轮审查后已删除，不归档；需要外部 reviewer 时用 `python scripts/make_review_pack.py` 重新生成。
- 上一版 v1.0.10 于 2026-12-20 17:51:54 +08:00 Published（[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.10)），三资产与 `SHA256SUMS.txt` 发布前已核对；v1.0.11 发布后它不再是 Latest。
- v1.0.11 已由维护者于 GitHub UI 手动 Publish（[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.11)）。Publish 后复核：`draft=false`、`prerelease=false`、`publishedAt=2026-12-25T13:13:20Z`（21:13:20 +08:00）；三资产状态均为 `uploaded`，大小与 SHA-256 digest 与发布前核对值逐项一致；GitHub release 列表已将 v1.0.11 标为 **Latest**。
- v1.0.12 已由维护者于 GitHub UI 手动 Publish（[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.12)，release ID `499584635`）。Publish 后复核：`draft=false`、`prerelease=false`、`publishedAt=2026-12-27T13:49:05Z`（21:49:05 +08:00）；三资产状态均为 `uploaded`，大小与 SHA-256 digest 与发布前核对值逐项一致（`QuotaTray.exe` 7,561,728 B `579e4d62…fe19`、`QuotaTray-v1.0.12.zip` 4,598,126 B `907dc3d8…9205`、`SHA256SUMS.txt` 168 B `7d34093b…915`）；GitHub release 列表已将 v1.0.12 标为 **Latest**。发布前下载实测：exe FileVersion/ProductVersion `1.0.12`；zip 含 157 个文件 = tag 的 156 个 tracked 文件 + 根级 `QuotaTray.exe`，zip 内五处版本载体与 `CHANGELOG.md` 最新段均为 `1.0.12`；发布说明由 release workflow 从 `[1.0.12]` 生成（英文 + 中文完整）。

## 2026-12-27 全量 review 与 IR 修复（PR #80 已合入 main）

- **审查**：独立只读 subagent `full-reviewer`（`dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review`）在 `b9d0565`（`954cab1..HEAD` 全仓）给出 **Request Changes**：1 Medium + 7 Low（IR-01..IR-08），无 Critical/High；主审逐条复算全部成立。归档：[2026-12-27 全量 review](docs/reviews/2026-12-27-full-review/README.md)（含原样 raw）。
- **用户决定**：修复全部 8 条（直接改当前分支、提交到 PR #80），归档本轮 review，并删除根目录过期的 `REVIEW-PACK.md`（2026-12-25 遗留、gitignored）。
- **修复（IR-01..IR-08）**：① helper 就绪握手：`clear_local_data` 变 async，传 `--ready-file` 并等 helper 页面首次 `cleanup_run` 写标记（8 s 上限）；helper 提前退出/超时则杀掉并返回 `helper-start-failed`，应用保持运行、不隐藏窗口；就绪后才隐藏窗口并在 120 ms 后退出；设置窗兜底 4 s → 12 s。② `make_review_pack.py` 的 `SECTIONS` 补齐 cleanup.*、cleanup capability、fixtures、前端测试、`runtime_smoke.py`、`check_docs.py`、`format.ts`/`view.ts`、`docs/traps/` 等，并加「受追踪评审面文件漏列即拒绝生成」自检。③ `credentials::load()`/`status()` 在 env 两半齐全时直接返回 `Source::Env`，不迁移、不读文件（`resolve_with`）；半 env 仍迁移。④ helper 临时 profile 清扫只删「合法 pid 且进程已退出、mtime > 10 分钟」的目录（`helper_dir_is_stale`/`helper_dir_pid`）。⑤ `local-data-error` 改中性 `note`（去掉 `bad`/`local-bad`）。⑥ PLAN §4、§5.5 与 T11/T31/T43 更新到最新实测/行为（settings 863/919）。⑦ CONTRIBUTING 离线清单加 `--test-cleanup`；README/AGENTS 的 `--test-ui` 改为四个应用窗口。⑧ `runtime_smoke.py` 新增「已有但无关的夹具根」拒绝用例。
- **验证**：`cargo test --locked --lib` **155 passed**（新增 5：env 优先、清扫存活判定、就绪等待、陈旧 ready 标记、清扫三态真值表）；前端 41；`bash scripts/gates.sh` 全绿（版本载体、tsc ×3、Vite build、对比度 20/20、ACL、fmt/clippy/build/test、docs、runtime smoke 8 项含新增拒绝用例）；`make_review_pack.py` 临时生成通过；`demo/build_ui_demo.py` 重生后 `demo/ui-demo.html` 与源码同步（截图重算后字节未变）；`git diff --check` 干净。
- **复审与状态**：独立审查员对 `b898136` 复审 **Approve**——IR-01..IR-08 全部 Closed，无新 Critical/High/Medium；提出 4 个不阻断的新 Low（NF-01 ready flag 重试残留/非文件判定与清扫、NF-02 清扫三态 liveness、NF-03 未重生 demo、NF-04 归档占位符），已全部修复并随 NF 提交 `fix: polish cleanup helper readiness, sweep and demo (NF-01..NF-04)` 推送、PR #80 更新；原文见归档的 `REVIEW-FULL-2026-12-27-fixes-raw.md`。**最终确认**（对 `3869ef4`）为 Request Changes：仅 NF-02 的清扫闭包极性写反（FV-01 Medium：存活被当可清扫、已退出永不清理），已改为 `sweep_owner_alive(gone) = gone != Some(true)` 并加三态真值表测试（提交 `fix: correct the cleanup sweep liveness polarity (FV-01)`，`a890454`）；收尾确认对 `a890454` **Approve**（FV-01 Closed，未发现新缺陷；见归档 `REVIEW-FULL-2026-12-27-final-raw.md` 与 `REVIEW-FULL-2026-12-27-final-confirm-raw.md`）。**PR 检查**（最终提交 `a2d0075`）：`Build & test (windows-latest)`、`Secret scan (gitleaks)` 与 CodeQL（actions / javascript-typescript / python / rust）均 SUCCESS。**PR #80 已于 2026-12-27 由用户决定 squash 合并为 `5d5b9c2` 合入 `main`**，随 v1.0.12 发布（已 Published）。

## 2026-12-26 移除旧版外部凭证导入（完成，已合入 main）

- **需求**：用户确认删除自动读取外部旧应用明文凭证文件的一次性导入机制；新装与升级用户不再继承外部凭证，需要时走 `Sign in…` 或手工粘贴。
- **范围**：只移除 `deepseek::credentials` 的 legacy import 分支、`Source::Imported`、`imported_from` 与对应说明/测试；保留 `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` → `shared_dir()/deepseek-credentials.json`（含拆分前 `config_dir()` 兜底副本、DPAPI、DPAPI 迁移与 Clear 语义）的现有链路，不改其他功能。
- **实施**：`src-tauri/src/deepseek/credentials.rs` 删除 `OLD_FILE_LABEL`、`read_legacy`、`legacy_path`、`exists`、`Source::Imported`、`imported_from`/`importedFrom` 与 `load()` 的导入分支；`credential source` 只剩 `env | file | none | undecryptable`。`save()` 去掉第三参数并更新 `lib.rs`、`login.rs` 调用点；旧格式字段 `importedFrom` 由 serde 忽略，拆分前副本迁移改为经当前 `CredFile` 重新序列化（`migration_text`），保留密文值并丢弃旧字段，已清空/不可解析的拆分前文件不覆盖共享副本。`clear_landed()` 按原始 JSON 校验：至少一份有效空记录（`v:1` 且 `apiKey`、`userToken` 均为空串）在盘上，任何存在的兄弟副本也必须是有效空记录；损坏、截断、`{}`、错版本、错字段名都会阻止成功。凭据读写/迁移/清除抽出路径参数的 `load_from`/`save_at`/`clear_at`/`migrate_between` 供隔离真实路径测试，测试并入既有 `credentials` 单测（总数保持 150）。`scripts/runtime_smoke.py` 增加隔离测试：在临时用户目录放置假的旧版外部凭证文件，不带 `QUOTA_TRAY_APP_DATA_DIR` 运行正常凭证链，断言仍为 `no-api-key` / `no-user-token` 且不生成自有凭证文件。
- **文档**：同步 `PLAN.md`（§2 表、§5.2、§11）、`AGENTS.md`、`README.md` 中英提示、`SECURITY.md`、`docs/traps/credentials-login.md`（T29、T32）、`CHANGELOG.md` 的 `[Unreleased]`。历史归档与 CHANGELOG 旧版本段保持原文。
- **独立审查**：默认模型只读 subagent `legacy-import-review`（已加载 `code-review`）首轮 **Request Changes**：1 Medium（拆分前文件迁移仍逐字复制旧 `importedFrom`，与文档矛盾）+ 4 Low（改了 HANDOFF 的历史测试计数、`clear_landed` 把损坏文件当空标记却称写盘失败不报成功、SECURITY/CHANGELOG 漏写环境变量凭证来源、旧格式兼容测试只测 serde）。首轮修复后复审仍 **Request Changes**（无 Critical/High/Medium，原 Medium、历史计数、env 文档已关闭；剩 3 个 Low）：① `readable_empty` 仍把 `{}`、错版本、错字段名的合法 JSON 当空凭证，且合法 shared + 损坏 private 的混合状态也放行；② `PLAN.md` 第 188 行仍写“原样复制”与 189 行新迁移语义矛盾；③ 旧格式兼容与迁移写回仍缺自动化真实路径测试。本轮已修复：`clear_landed` 改原始 JSON 形状校验并让任何无效兄弟副本阻止成功；统一 PLAN 迁移措辞；把 load/save/clear/migrate 抽出路径参数函数，并在既有单测中覆盖迁入→load→save（保留未改半边、剔除旧字段）→clear→unconfigured 全链路以及 `{}`/错版本/错键名/混合损坏副本地块。第三轮只读复审结论 **Approve**：上轮 3 项 Low 全部 Closed，路径参数化未改变锁与回退语义，未发现新的需阻断问题，仍存在发现：无。
- **验证**：Rust 单测 **150 passed**；`bash scripts/gates.sh` **all gates passed**（版本载体、tsc ×3、Vite build、前端 35 passed、对比度 20/20、ACL、cargo fmt、clippy `-D warnings`、cargo build --locked、cargo test --locked 150、check_docs、debug runtime smoke）；新增 smoke 步骤对“旧版外部凭证被忽略”做断言并 PASS。隔离 `APPDATA`/`KIMI_CODE_HOME` 探针确认旧格式拆分前文件迁移后共享副本不含 `importedFrom`、密文字段保留。
- **状态（2026-12-27 核对）**：实施、本地门禁与独立审查全部完成，已通过 PR [#79](https://github.com/shawn-0106t/quota-tray/pull/79) 合入 `main`；`main` 与 `origin/main` 同步。本机正在运行的旧 `QuotaTray.exe` 是否已替换尚未核对。

## 2026-12-27 清理用户数据（方案 A · 一键 helper）（已实施，独立审查 Approve，PR #80 已合入 main，随 v1.0.12 发布）

- **用户确认（2026-12-27）**：直接改原仓库当前工作区；独立只读审查委派默认模型 `dsh-opencode-go/deepseek-v4.1-flash`、reasoning effort=max（加载 `code-review`）；完成后提交到新分支并开 PR，不合并、不发版；顺手补齐交互原型的便携模式确认框与范围说明。
- **入口与确认框**：`Settings → App` 新增 `Local data` 区块与 `Clear local data…`；点击先调 `local_data_info` 取 `normal`/`portable`，在卡片内打开 `role="dialog"` 确认层：逐项「This will remove」/「Kept」、初始焦点 `Cancel`、Tab 圈内、Esc/遮罩取消并归还焦点、背景 `inert`、确认按钮 `Clear data and exit`；取消零写入。普通模式写明 `%APPDATA%\QuotaTray\shared` 与其他构建需重新登录；便携模式写明白名单与共享 WebView2 profile（其他副本只重建缓存）。确认后 `clear_local_data` 以 `--cleanup-helper --wait-pid <pid> --theme light|dark` 启动同一 exe 的 helper，隐藏全部窗口并于 120 ms 后退出；启动失败返回 `helper-start-failed` 且应用不退出。helper 内新开 `cleanup` 窗口（`cleanup.html`/`cleanup.ts`/`cleanup.css`，capability `cleanup.json` 仅授 `app-cleanup` 五命令），页面用 `cleanup-view.ts` 的纯映射与 100 ms `cleanup_state` 轮询显示四步进度与逐项结果；成功 `Close`/`Open Quota Tray`，失败 `Close`/`Try again`；运行中忽略关窗且 `cleanup_close` 返回 `busy`，`Try again`/`Open Quota Tray` 起跑时先同步禁用结果按钮，状态未变（重试未启动）时恢复可用。
- **helper 编排（`src-tauri/src/cleanup.rs`）**：等 `--wait-pid` 进程退出（15 s 上限）且 `QuotaTray.SingleInstance` 可取得后**持有**该互斥锁直到 helper 结束（单一写入者）；`Open Quota Tray` 先释放锁再无参拉起主程序；`Close` 直接退出。helper 在 `%TEMP%\quota-tray-cleanup-<pid>` 用 `WebviewWindowBuilder::data_directory` 建自己的 WebView2 profile（绝不碰 app profile，避免删完又重建），不调用 `recovery::log`（窗口定位用无日志的 `panel::work_area_phys_silent`），panic 日志写临时目录，构建窗口失败时保留该目录（含 `webview.log`）到下次清扫而不是立即删除；退出后 40×150 ms 尽力删临时目录，超过 10 分钟的遗留在下次 helper 启动时清扫；`context.config_mut().app.windows.clear()` 让 helper 只建 `cleanup` 窗口；`main.rs` 在 `install_panic_log` 与互斥锁之前分派 helper 与 `--test-cleanup`。
- **范围与安全**：普通模式删 `%APPDATA%\QuotaTray`（含 `shared\`）、`%LOCALAPPDATA%\com.shawnqi.quotatray`、HKCU Run `QuotaTray`；便携模式只删 exe 同级七个白名单文件 + `<名>.tmp-<数字>` 残留（不递归、不删同名目录、不删无关 `*.tmp-*`）、共享 WebView2 profile、仅在绝对路径能证明指向当前 exe 时才删的 Run 值（大小写/引号/尾随参数/规范化路径；相对路径、`%VAR%`、空值、其他 exe 都不删）；`QuotaTray.exe`、`portable.dat`、无关文件、便携模式下的 `%APPDATA%\QuotaTray`、`%USERPROFILE%\.kimi-code` 永不触碰。目录目标须为绝对路径、含真实分量、不含 `.`/`..`、且不是/不包含运行中 exe（大小写不敏感，路径存在时比对 canonical 路径），否则拒绝并报 `unsafe-path`，其余步骤继续。每项结果 `removed`/`absent`/`skipped`/`failed`（`in-use`/`access-denied`/`unsafe-path`/`still-running`/`io-error`，`io-error` 显示 `Failed — I/O error`）；profile 单次运行重试 20×150 ms 后才报失败。`QUOTA_TRAY_APP_DATA_DIR` 下两个应用目录折叠为隔离根、只删它且跳过注册表；`--test-cleanup` 必须由 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 声明已存在夹具根且每个计算出的删除目标 canonical 后都在根内，否则以 `isolation-required` 退出 1 且不删任何东西，永不触碰 HKCU。
- **测试与验证**：Rust 单测 **150 passed**（cleanup 新增 13：普通/便携/隔离根计划、白名单与 `.tmp-<pid>` 严格匹配、条件 Run 值（含相对路径不判为当前 exe）、exe 包含目录拒绝（含大小写变体/`..` 拼写）、注入删除失败仍继续其余项、io 错误码映射、便携 marker、`--test-cleanup` 夹具根包含性）；`npm run test:frontend` **41 passed**（`cleanup-view.test.ts` 6 条）；`scripts/runtime_smoke.py` 新增 `--test-cleanup` 三步（无夹具根时对装满数据的“假想受害者”拒绝且不删任何东西、普通模式在 override 夹具根、便携模式在夹具根内复制 exe + `portable.dat` + 夹具内 `LOCALAPPDATA`/`APPDATA`）全 PASS；`bash scripts/gates.sh` 全绿（含版本载体、tsc ×3、Vite build、对比度 20/20、ACL、cargo fmt/clippy/build/test、docs、runtime smoke）。桌面端：嵌入前端的 debug 构建下，真实 helper 窗口经 WebView2 CDP 验证结果视图（`Local data cleared`）、override 根被删、`Close` 退出并截图（深色）；主进程→helper 交接用临时测试构建（alt mutex/identifier + 一次性 auto-confirm 钩子，隔离 override 根）实跑通过并已全部还原；设置确认框用 Edge headless 加载真实 `dist/settings.html` + mock IPC 跑 21/21 检查（两套清单、焦点、Tab 圈内、Esc/遮罩/取消零写入、失败恢复、成功忙态与 4 s 兜底）；404px 宽截图复核。生成物：`demo/ui-demo.html` 加入 helper 成功/失败两态并重测高度（settings 863/919、cleanup-done 278/334、cleanup-failed 310/366；其余不变），`demo/make_readme_shots.py` 裁剪框改为 `(30,548,2690,2420)` 并重生 `docs/screenshot-{light,dark}.png`（1200×845），对比度 20/20；`demo/heights.py` 的 Edge `--dump-dom` 在本机仍为空（既有环境问题），高度用同页 CDP 读取；原型支持 `?mode=portable` 并已截图复核便携确认框。
- **文档**：`PLAN.md`（§3.2 `--scrim`、§4 cleanup 窗口与 App 区块、新增 §5.5、§7、§11）、`AGENTS.md`（布局/自检/150 测试/T43）、`docs/traps/runtime-storage.md`（T43）与索引、`README.md` 中英（清理说明、`--test-cleanup`、五页面）、`SECURITY.md` 中英（清理边界）、`CONTRIBUTING.md`（`--test-cleanup` 与 smoke）、`CHANGELOG.md` `[Unreleased]`、`docs/README.md`、`docs/adr/0001-local-data-cleanup.md` + ADR 索引、`docs/plans/2026-12-27-cleanup-local-data.md`、交互原型 `docs/plans/2026-12-27-cleanup-data-flow-demo.html`（便携确认框与范围已同步，新增“确认框范围”切换）。
- **独立审查**：独立只读 subagent `cleanup-review`（默认模型 `dsh-opencode-go/deepseek-v4.1-flash`，reasoning effort=max，加载 `code-review`）。首轮 **Request Changes**：1 High（`--test-cleanup` 未强制隔离，直接运行会删真实数据）+ 1 Medium（便携 Run 相对路径经 helper CWD 的 canonicalize 误判为当前 exe）+ 5 Low + 1 nit（运行中 `cleanup_close`、`Try again` 旧按钮竞态、work-area 回退日志重建 `webview.log`、目录护栏大小写/点段、ARIA 范围、`io-error` 文案与构建失败日志丢失、ACL 注释）。全部修复后复审 **Approve**（7 项全关，无阻断回归）；两条非阻断备注（HANDOFF 计数/描述、`retryCleanup` 在异常 `done` 快照下按钮恢复）已顺手修复，第三条（`QUOTA_TRAY_CLEANUP_TEST_ROOT` 是显式授权根而非一次性目录证明）记为设计残余。原文与逐项修复见 [docs/reviews/2026-12-27-local-data-cleanup/README.md](docs/reviews/2026-12-27-local-data-cleanup/README.md)。
- **提交/PR**：分支 `feat/clear-local-data` 提交 `e480739`（`feat: add one-click local-data cleanup helper`）并推送，[PR #80](https://github.com/shawn-0106t/quota-tray/pull/80) 已创建；后续 IR/NF/FV 修复提交 `b898136`、`3869ef4`、`a890454` 与文档提交 `a2d0075` 推送后，PR 正文列明验证项与独立审查两轮结论。最终本地门禁 `bash scripts/gates.sh` 全绿（Rust 150、前端 41、runtime smoke 含拒绝+普通+便携），release `npx tauri build --no-bundle` 成功且 release exe 的 runtime smoke、`--test-ui`（4 窗口 OK）与无夹具根 `--test-cleanup` 拒绝（exit 1、受害者文件仍在）均通过。PR #80 的 GitHub 检查全绿：`Build & test (windows-latest)`、`Secret scan (gitleaks)` 与 CodeQL（actions / javascript-typescript / python / rust）均 SUCCESS。2026-12-27 经用户决定 squash 合并为 `5d5b9c2` 合入 `main`，随 v1.0.12 发布（已 Published）。
- **未动/边界**：本机已发布的 `QuotaTray.exe`（v1.0.11，另一目录）未被停止或替换；没有在真实 `%APPDATA%\QuotaTray`、真实 WebView2 profile 或真实 HKCU 上执行清理（全部用隔离 override 根/临时目录，注册表步骤由单测与纯规则覆盖）。PR #80 合入时未发版、未改版本载体；后续 v1.0.12 release PR 才 bump 版本。

## 2026-12-25 Kimi Code 月额度迁移（已合入 main，随 v1.0.11 发布）

- **数据契约**：`QuotaResult.windows: QuotaWindow[]`（`QuotaWindow { kind: five_hour | weekly | monthly, percent, resetAt }`）替换旧 `fiveHour` / `week`；Rust、`--test-fetch`、IPC 类型、前端与 tray 全部同口径，不再保留旧字段兼容层。`limit_month_code` 不进入窗口。
- **managed 解析**：`usages.limit_5h` 或 `usages.limit_month_total` 键存在即 managed，只认 `usages.limit_5h` / `usages.limit_7d` / `usages.limit_month_total`；顶层仍存在的 `usage` / `limits` 不再生成假 Weekly、不能覆盖 managed 值。缺 `limit_5h` 时只从带合法 300 分钟 / 18,000 秒描述符的顶层 `limits[]` 回退，不猜 `limits[0]`；已出现的受支持窗口（managed，或旧模式里显式出现的 `usages.limit_7d`）的 `used_ratio` 非有限 / 越界 / 类型错 ⇒ 整次 `parse-error`，`reset_time` 缺失或坏只丢倒计时。
- **旧套餐兼容**：两个 managed 键都不存在时沿用旧 `limits[]` / `usage` 解析（含 `usages.limit_7d.used_ratio` 优先级）；5h 描述符接受 `UNIT_MINUTE` / `TIME_UNIT_MINUTE` 与 `UNIT_SECOND` / `TIME_UNIT_SECOND`，未知单位不凭 300 猜成分钟；仍是旧 `resetTime` 只补旧模式周窗口。
- **last-good 整组快照**：仅真实失败（`is_failure()`）整体复制上一份 `windows` / `extra` / `fetchedAt` 并保留 `error`；成功整体替换列表，旧 Weekly 不残留；`fill_missing_from` 对成功结果不动。
- **面板**：`view.ts::quotaLayout()` 决定卡片——当前套餐 5-hour 左 + Monthly 右；无 Monthly 的旧套餐 Weekly 左 + 5-hour 右；Weekly 与 Monthly 同现时 Weekly 是顶行下方一条紧凑整行副卡；缺席不画卡，全空只画一个中性 `--` 占位。沿用百分比取整、`clampPercent`、`formatReset` 与 `.quota` / `.field` / `.bar`；`Cache 7d · local`、Extra Usage、DeepSeek、技能、设置、主题未改。
- **托盘**：`kimi_line` 只拼实际存在的窗口，固定顺序 `5h → week → month`；新套餐形如 `Kimi 5h 5% · month 2%`，旧三窗口 `Kimi 5h 10% · week 20% · month 3%`，全空 `Kimi --`，` (fetch failed)` 后缀照旧。
- **文档与生成物**：`PLAN.md` §5.1、`docs/SPEC.md` §14/§16、`AGENTS.md`、`docs/traps/kimi-quota.md` T42、`docs/traps/README.md`、`docs/README.md`、中英 README、`CHANGELOG.md` `[1.0.11]`、`demo/build_ui_demo.py`（新两卡 + legacy 三卡示例）、`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png`、`scripts/runtime_smoke.py` 均已同步；`docs/plans/2026-12-25-kimi-quota-monthly.md` 标为已实施。
- **测试**：Rust 单测（**150 passed**）——新增 17 条，含脱敏混合响应 fixture `src-tauri/tests/fixtures/kimi_usages_managed_mixed.json`（顶层仍有 `usage`/`limits`，managed 只有 5-hour + Monthly）；前端 35 passed（`quota-layout.test.ts` 新增 5 条覆盖新两卡、旧无月两卡、旧三卡、缺席窗口与未知 kind）。

## 2026-12-25 迁移验证（实施轮及候选构建）

- **门禁**：实施轮及合入前（提交 `20802f7`）各跑一次 `bash scripts/gates.sh`，均全绿（版本载体、tsc ×3、`npm run build`、前端 35、对比度 20/20、ACL、`cargo fmt --check`、clippy `-D warnings`、`cargo build --locked`、当轮 Rust 单测 150 passed、`check_docs.py`、debug runtime smoke）；`git diff --check` 干净。PR #71 的 CI 全绿：Build & test (windows-latest)、Secret scan (gitleaks)、CodeQL（actions / javascript-typescript / python / rust）与 CodeQL 检查全部 pass。
- **release 构建**：`npx tauri build --no-bundle` 两次成功；最终 `src-tauri/target/release/quota-tray.exe` 为 16:05:41 构建（晚于全部源码修改），其 `scripts/runtime_smoke.py` 三项 PASS。
- **真实账号 `--test-fetch`**：最终 release（16:06）输出 `windows: [five_hour 17.4 resetAt 2026-12-25T18:11:15+08:00, monthly 3.38 resetAt 2027-01-12T08:00:00+08:00]`、`extra.state=NoData`、`error=null`，没有 `weekly`；同时直连 `/coding/v1/usages` 读到 `limit_5h.used_ratio=0.174`、`limit_month_total.used_ratio=0.0338`、`limit_month_code=0.0181`、无 `limit_7d`——两张卡的比例与重置时间逐项吻合（0.174→17.4，0.0338→3.38）。首次自检恰逢本机 OAuth token 15:45:34 过期返回 `token-expired`，用 Kimi CLI 正常请求刷新后重跑成功（最终验证时 token 到期 16:21:01），非代码缺陷。
- **最终 release 实时 UI**：`--test-ui` 输出四个窗口 OK。在它的隔离 app-data 里通过 WebView2 CDP 调用真实 `refresh_now` 后读取 DOM：`#quota-windows` 仅两张卡 `five_hour` 17%（width 17.4%，Resets in 2h 4m）与 `monthly` 3%（width 3.38%，Resets in 17d 15h），无 Weekly；dark 主题实际渲染正常。点击切到 DeepSeek 再切回 Kimi：active/hidden 状态正确，视口随内容 420 → 321 → 420，卡片保留 2 张。未动正在运行的旧 `QuotaTray.exe`（它占着单实例互斥锁）；本轮未启动第二个常驻实例或替换它，改用 release 自带的 `--test-ui` 隔离路径验证真实数据与渲染。
- **视觉/生成物**：`demo/ui-demo.html`（新两卡 + legacy 三卡示例）与 `docs/screenshot-{light,dark}.png`（1200×744）已由脚本重生成并对照两套主题；`check_contrast.py` 20/20。CDP 读取 `m-product`：main-kimi card 501 / window 557，legacy 551/607，deepseek 545/601，settings 756/812，skills 464/520，menu 172/220。注：`demo/heights.py` 的 Edge `--dump-dom` 在本机 Edge 159 返回空输出，故用同页 CDP 读取同两个指标；`heights.py` 的 PRODUCT_ROWS 已加 legacy 行。
- **独立审查**：独立只读 `quota-reviewer`（加载 code-review skill，task-1 / task-2）首轮 **Changes requested**：1 Medium（本次编辑误把 `docs/traps/kimi-quota.md` 的 T35 长行截断）+ 3 Low（T33 旧示例、`get_state` 被拒时配额区空白、managed 5h 回退遇坏 detail 提前放弃）+ 2 Nit。全部修复：T35 从 HEAD 逐字恢复（2259 字符，无截断标记）；T33 示例更新；`main.ts` 无 state 也画 `--` 占位；`parse_described_five_hour` 改 `find_map` 跳过不可用条目并补测试（Rust 150）；demo `?update=1` 覆盖 legacy。复审 **Remain Approve**，原 5 项全部关闭、未发现新缺陷。

## 2026-12-25 v1.0.11 发版验证

- **版本与 CI**：发布 PR #74 全绿（Build & test (windows-latest)、Secret scan (gitleaks)、CodeQL（actions / javascript-typescript / python / rust）与 CodeQL 检查）；合入后 `main` 的 CI run [51781647573](https://github.com/shawn-0106t/quota-tray/actions/runs/51781647573) 也 success。`check_versions.py --tag v1.0.11` 全载体与 Tauri 2.12 对齐；轻量 tag 已推送。
- **本机门禁与最终构建**：发布提交上 `bash scripts/gates.sh` 全绿（版本载体、tsc ×3、Vite build、前端 35 passed、对比度 20/20、ACL、cargo fmt、clippy `-D warnings`、cargo build --locked、cargo test --locked 150 passed、docs、debug runtime smoke）。`npx tauri build --no-bundle` 成功；最终 `src-tauri/target/release/quota-tray.exe` 为 19:47:35 构建（7,292,416 bytes，FileVersion/ProductVersion `1.0.11`），release `runtime_smoke.py` 三项 PASS，`--test-ui` 四个窗口 OK。
- **tag workflow**：[Release run 51781705312](https://github.com/shawn-0106t/quota-tray/actions/runs/51781705312) 全成功：Secret scan (gitleaks) 10 s、Build (windows-latest) 12:01:15–12:12:14 UTC（约 11 分钟）、Draft release (ubuntu-latest) 约 5 s；workflow 于 2026-12-25 20:12:25 +08:00 完成。维护者随后人工 Publish，GitHub 记录 `publishedAt=2026-12-25T13:13:20Z`（21:13:20 +08:00）。
- **三资产核对（发布前下载实算，发布后 API digest 不变）**：`QuotaTray.exe` 7,232,000 bytes（SHA-256 `1e81e4ac…10a16`，FileVersion/ProductVersion `1.0.11`）；`QuotaTray-v1.0.11.zip` 4,327,533 bytes（SHA-256 `64c5c1af…30506`，139 个 entry = tag 的 138 个 tracked files + 根级 exe，不含 `.git`/`dist`/`target`/`REVIEW-PACK.md` 等）；`SHA256SUMS.txt` 168 bytes（SHA-256 `04131ff1…78fc`；两条均已对照下载文件实算与 GitHub API digest，全部一致；根级 zip 内 exe 与独立 exe 同 SHA-256，zip 内五处载体均 1.0.11 且 CHANGELOG 最新为 `[1.0.11]`）。发布说明由 workflow 从 CHANGELOG 的 `[1.0.11]` 生成，英文 Changed/Fixed、中文段、资产说明齐全；Publish 后三资产仍为 `uploaded`、digest 与发布前相同。

## 剩余项

### 下一步（v1.0.12 已正式发布）

- **v1.0.12 已 Published 为 Latest**：[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.12)（2026-12-27 21:49:05 +08:00，维护者人工 Publish）；三资产与 `SHA256SUMS.txt` 发布前后均已核对，release 不再处于 draft。
- 发版闭环已完成：版本定稿、PR #81、tag `v1.0.12`、release workflow、人工 Publish 与 HANDOFF 记录均已完成；没有待办的 v1.0.12 发版动作。
- 后续如继续，只剩下面已接受的 Low 与旧 backlog（非本轮发布阻塞项）。

### 2026-12-19 全量审查的未修 Low（已接受不修；详见 [2026-12-19 Tauri 归档](docs/reviews/2026-12-19-tauri/README.md) 与主报告）

- **L1**：并发 CLI 版本检查乱序写，旧 local 结果晚到可覆盖新版本/Update badge；建议 generation 或单飞。
- **L2**：启动 autostart 自愈用旧 settings 快照，可能把用户刚关闭的自启重新写回；写前重读当前设置或共用锁。
- **L3**：设置/自启持久化失败完全无声，内存与界面却显示已保存；让 `settings::save` 返回结果并反馈/不关窗。
- **L4**：初始 tab 恢复后未重算 header stamp；极端竞态下 DeepSeek pane 残留 Kimi stamp，可在 `applyTab()` 后补 `renderStamp()`。

### 本轮修复审查接受的低风险残余

- 旧版回退再升级：先升级本构建（写 marker）→ 回退 v1.0.9 使用（旧登录窗把 console session 写回默认 profile）→ 再升级本构建，marker 已存在会跳过清理；旧 cookies 仍留磁盘，但新登录窗为 InPrivate，不会读取它们。需要彻底清除时删除本地 marker 后重启或清 WebView2 profile。
- 极旧 WebView2 Runtime（< 101.0.1210.39）下 `.incognito(true)` 不生效；README/PLAN 已注明最低版本，未增加旧 Runtime 的运行时探测。
- `<base href>` 相对 URL 语义差异仅理论推演，无证据 console 使用跨源 `<base>`，未记为缺陷。

### v1.0.8 中性审查遗留的 deferred polish（仍待 cleanup）

- `range_shape` 混合文档边界：一行 `buckets: []` + 一行改名 `buckets`（有内容）当前会被当成空闲日放行；建议「任一行缺 `buckets` 数组即失败」。
- `biz_data` 多币种：只读 `data[0]`（账号币种）的已知限制记录。
- tray tooltip 的 128 wchar 上限断言。

### 旧 backlog（沿用）

`usageBase` 单字段（review-m4）、skills reload、env-note priority、unreadable-root prune、dead `close_login`；`release.yml` 的 `timeout-minutes: 90`、PLAN today 措辞、range 整体失效与 `token-expired` 无退避、窗口描述符尾部追加风险、四份文档共用 base；#34 独立审查遗留（today 失败拖垮月合计的改法、`verify_user_token` 探 range、cost 的 `data[0].currency` 校验等）。v1.0.9 的专题修复记录见 [CHANGELOG.md](CHANGELOG.md) 的 `[1.0.9]`。

## 明确不修的（沿用，别再翻）

- `menu.css` 24px 阴影留白（差 2px，牵动 `panel.rs` 的菜单定位数学）。
- `menu_height` 上报后不重排（只在冷启动极短窗口期露半截）。
- 设置文件解析失败会把 `auto_start` 一起重置（启动对账 HKCU 已做；见 PLAN §7 已知残余）。
- 「tag 读不出」与「网络失败」仍共用一个 `check_failed`（要新字段和文案，属设计决策）。
- 两处 6 h 缓存（CLI latest、app 自更新）都用 `Instant`，Windows 上不随睡眠推进（改墙钟要动 state 类型）。
- gitleaks 的 full history 只靠 `fetch-depth: 0`，未显式 `--all`。
- `apply_panel_size` 每个 tick 仍无条件 `set_size`/`set_position`（低风险）。
- login 的 `pending`/`verifying` 微时序（修法要 CAS 双检，窗口微秒级；Clear 后的候选窗口已在 AGENTS 记残余）。
- recovery：generation 先 bump 后 destroy（前提未经证实）、协调器 panic（release 是 `panic = "abort"`）。
- `token-expired` 按 failure 每 30 s 重试（旧 REVIEW-REPORT L6，明确不改）。


[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
