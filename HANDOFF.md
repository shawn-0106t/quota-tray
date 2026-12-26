# HANDOFF — Quota Tray

> 快照：**2026-12-26（已完成并本地提交：移除旧版 DeepSeek Planbar 凭证导入，独立只读审查 Approve、未 push；下一项待用户选择：清理用户数据方案）**。最新发布 **v1.0.11**（2026-12-25，Latest）；上一版 v1.0.10（2026-12-20）。[最近一次全量 review 归档](docs/reviews/2026-12-20-full-review/README.md)。
> 本文件是进度快照，不是契约；契约在 [PLAN.md](PLAN.md)，代理规则在 [AGENTS.md](AGENTS.md)，文档统一入口见 [docs/README.md](docs/README.md)。
> 不在这里维护 `main` 的 40 位 SHA：需要时用 `git log --oneline -1`，`scripts/check_docs.py` 会拒绝手写 SHA。发布历史见 [CHANGELOG.md](CHANGELOG.md)；更早的交接流水账见 [docs/HANDOFF-archive.md](docs/HANDOFF-archive.md)。最新全量 review 见 [docs/reviews/2026-12-20-full-review/README.md](docs/reviews/2026-12-20-full-review/README.md)；2026-12-19 的 Tauri 全量审查与修复见 [docs/reviews/2026-12-19-tauri/README.md](docs/reviews/2026-12-19-tauri/README.md)。

## 现在的位置

- 最新发布 **v1.0.11** 已 Published 为 **Latest**（2026-12-25 21:13:20 +08:00，维护者人工 Publish；[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.11)，release ID `497289014`）；上一版 v1.0.10（2026-12-20）。五个版本载体均为 `1.0.11`；`CHANGELOG.md` 顶部 `## [Unreleased]` 记录本轮改动，`## [1.0.11] — 2026-12-25` 为最新已发布定稿段。PR [#74](https://github.com/shawn-0106t/quota-tray/pull/74) 已 squash merge（merge commit `99c3106`，2026-12-25 20:00:13 +08:00），轻量 tag `v1.0.11` 指向同一提交。
- Kimi Code 月额度迁移已通过 PR [#71](https://github.com/shawn-0106t/quota-tray/pull/71) 合入 `main`（squash merge commit `21e0cfd`，2026-12-25）；`main` 与 `origin/main` 同步，特性分支已删除。用户已确认候选 release 构建（仓库相对路径 `src-tauri/target/release/quota-tray.exe`，构建于 2026-12-25 16:05:41，文件版本仍为 `1.0.10`）人工检查无问题。v1.0.11 发布改动仅含五处版本载体、`CHANGELOG.md` 定稿、`AGENTS.md` 发布历史与 `HANDOFF.md`，不改变运行时行为。
- PR [#61](https://github.com/shawn-0106t/quota-tray/pull/61) 已 squash merge（merge commit `cb7538f`），包含 2026-12-19 Tauri 全量审查的 M1/M2/M3 修复；审查 Low L1–L4 未修（已接受为已知遗留，不修）。PR [#63](https://github.com/shawn-0106t/quota-tray/pull/63) 已把 2026-12-20 全量 review 归档合入 `main`（`f19aaec`）；`main` 仍 PR-only。
- 2026-12-20 重新发起的全量 review 已完成并归档：[2026-12-20 全量 review](docs/reviews/2026-12-20-full-review/README.md)。独立审查员 + 主审结论 **Approve**，0 Critical / 0 High / 0 Medium，**4 Low（IR-01..IR-04）已由用户决定不修，接受为已知遗留**；旧 L1–L4 也接受为已知遗留、不修。
- 根目录只保留标准项目文档；历史审查在 `docs/reviews/`。`REVIEW-PACK.md` 是可再生的 gitignored 输入包，本轮审查后已删除，不归档；需要外部 reviewer 时用 `python scripts/make_review_pack.py` 重新生成。
- 上一版 v1.0.10 于 2026-12-20 17:51:54 +08:00 Published（[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.10)），三资产与 `SHA256SUMS.txt` 发布前已核对；v1.0.11 发布后它不再是 Latest。
- v1.0.11 已由维护者于 GitHub UI 手动 Publish（[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.11)）。Publish 后复核：`draft=false`、`prerelease=false`、`publishedAt=2026-12-25T13:13:20Z`（21:13:20 +08:00）；三资产状态均为 `uploaded`，大小与 SHA-256 digest 与发布前核对值逐项一致；GitHub release 列表已将 v1.0.11 标为 **Latest**。

## 2026-12-26 移除旧版 DeepSeek Planbar 凭证导入（完成，独立审查 Approve）

- **需求**：用户确认删除自动读取 `~/.deepseek-planbar/credentials.json` 的一次性导入机制；新装与升级用户不再继承旧版明文凭证，需要时走 `Sign in…` 或手工粘贴。
- **范围**：只移除 `deepseek::credentials` 的 legacy import 分支、`Source::Imported`、`imported_from` 与对应说明/测试；保留 `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` → `shared_dir()/deepseek-credentials.json`（含拆分前 `config_dir()` 兜底副本、DPAPI、DPAPI 迁移与 Clear 语义）的现有链路，不改其他功能。
- **实施**：`src-tauri/src/deepseek/credentials.rs` 删除 `OLD_FILE_LABEL`、`read_legacy`、`legacy_path`、`exists`、`Source::Imported`、`imported_from`/`importedFrom` 与 `load()` 的导入分支；`credential source` 只剩 `env | file | none | undecryptable`。`save()` 去掉第三参数并更新 `lib.rs`、`login.rs` 调用点；旧凭证文件里的 `importedFrom` 由 serde 忽略，拆分前副本迁移改为经当前 `CredFile` 重新序列化（`migration_text`），保留密文值并丢弃旧字段，已清空/不可解析的拆分前文件不覆盖共享副本。`clear_landed()` 按原始 JSON 校验：至少一份有效空记录（`v:1` 且 `apiKey`、`userToken` 均为空串）在盘上，任何存在的兄弟副本也必须是有效空记录；损坏、截断、`{}`、错版本、错字段名都会阻止成功。凭据读写/迁移/清除抽出路径参数的 `load_from`/`save_at`/`clear_at`/`migrate_between` 供隔离真实路径测试，测试并入既有 `credentials` 单测（总数保持 137）。`scripts/runtime_smoke.py` 增加隔离测试：在临时用户目录放置假的 `~/.deepseek-planbar/credentials.json`，不带 `QUOTA_TRAY_APP_DATA_DIR` 运行正常凭证链，断言仍为 `no-api-key` / `no-user-token` 且不生成自有凭证文件。
- **文档**：同步 `PLAN.md`（§2 表、§5.2、§11）、`AGENTS.md`、`README.md` 中英提示、`SECURITY.md`、`docs/traps/credentials-login.md`（T29、T32）、`CHANGELOG.md` 的 `[Unreleased]`。历史归档与 CHANGELOG 旧版本段保持原文。
- **独立审查**：默认模型只读 subagent `legacy-import-review`（已加载 `code-review`）首轮 **Request Changes**：1 Medium（拆分前文件迁移仍逐字复制旧 `importedFrom`，与文档矛盾）+ 4 Low（改了 HANDOFF 的历史测试计数、`clear_landed` 把损坏文件当空标记却称写盘失败不报成功、SECURITY/CHANGELOG 漏写环境变量凭证来源、旧格式兼容测试只测 serde）。首轮修复后复审仍 **Request Changes**（无 Critical/High/Medium，原 Medium、历史计数、env 文档已关闭；剩 3 个 Low）：① `readable_empty` 仍把 `{}`、错版本、错字段名的合法 JSON 当空凭证，且合法 shared + 损坏 private 的混合状态也放行；② `PLAN.md` 第 188 行仍写“原样复制”与 189 行新迁移语义矛盾；③ 旧格式兼容与迁移写回仍缺自动化真实路径测试。本轮已修复：`clear_landed` 改原始 JSON 形状校验并让任何无效兄弟副本阻止成功；统一 PLAN 迁移措辞；把 load/save/clear/migrate 抽出路径参数函数，并在既有单测中覆盖迁入→load→save（保留未改半边、剔除旧字段）→clear→unconfigured 全链路以及 `{}`/错版本/错键名/混合损坏副本地块。第三轮只读复审结论 **Approve**：上轮 3 项 Low 全部 Closed，路径参数化未改变锁与回退语义，未发现新的需阻断问题，仍存在发现：无。
- **验证**：`cargo test --locked --lib` **137 passed**；`bash scripts/gates.sh` **all gates passed**（版本载体、tsc ×3、Vite build、前端 35 passed、对比度 20/20、ACL、cargo fmt、clippy `-D warnings`、cargo build --locked、cargo test --locked 137、check_docs、debug runtime smoke）；新增 smoke 步骤打印 `PASS --test-deepseek: legacy Planbar credentials ignored`。隔离 `APPDATA`/`KIMI_CODE_HOME` 探针确认旧格式拆分前文件迁移后共享副本不含 `importedFrom`、密文字段保留。
- **状态**：实施、本地门禁与独立审查全部完成；已提交到本地 `main`（`fix(credentials): stop importing legacy Planbar credentials`，12 files，+286/−174），pre-commit 敏感扫描通过，尚未 push/release；本机正在运行的旧 `QuotaTray.exe` 尚未替换。

## 待办：清理用户数据（由用户选择方案，尚未实施）

- **状态**：用户要求先记录 HANDOFF；清理目标与方式待用户选择，尚未删除任何用户数据、未改相关代码。
- **目标**：为想卸载/清理的用户提供明确入口与范围；可选“只删除用户数据、保留应用本体”的一键能力。
- **候选清理范围（草案）**：普通模式为 `%APPDATA%\QuotaTray`、`%LOCALAPPDATA%\com.shawnqi.quotatray`、`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `QuotaTray` 值；便携模式只删除 exe 同级的应用自产文件，保留 `portable.dat` 与 exe 本体；不删除 `~/.kimi-code`、`~/.deepseek-planbar` 或其他目录。`%APPDATA%\QuotaTray\shared` 按设计与其他 Quota Tray 构建共用账号，确认文案需说明。
- **候选方案**：① 仅提供手动步骤/命令；② `Settings → App` 加 `清除本机数据（保留程序）`，确认后退出应用，由独立清理 helper 在进程退出后真正删除数据目录（推荐，避开运行中的 WebView2 文件锁）；③ 应用内就地重置，用 `ICoreWebView2Profile2::ClearBrowsingDataAll` 清 WebView2 profile 并清凭证/缓存/设置，不实际删除目录。
- **待用户选择**：清理目标（仅清 Quota Tray 用户数据并保留 exe / 完整卸载 / 是否连带清旧 `~/.deepseek-planbar` 残留）与方式（手动 / 一键 helper / 应用内重置）。若进入改代码阶段，按惯例另行确认直接改原仓库还是建副本、以及独立只读审查的模型/强度。

## 2026-12-25 Kimi Code 月额度迁移（已合入 main，随 v1.0.11 发布）

- **数据契约**：`QuotaResult.windows: QuotaWindow[]`（`QuotaWindow { kind: five_hour | weekly | monthly, percent, resetAt }`）替换旧 `fiveHour` / `week`；Rust、`--test-fetch`、IPC 类型、前端与 tray 全部同口径，不再保留旧字段兼容层。`limit_month_code` 不进入窗口。
- **managed 解析**：`usages.limit_5h` 或 `usages.limit_month_total` 键存在即 managed，只认 `usages.limit_5h` / `usages.limit_7d` / `usages.limit_month_total`；顶层仍存在的 `usage` / `limits` 不再生成假 Weekly、不能覆盖 managed 值。缺 `limit_5h` 时只从带合法 300 分钟 / 18,000 秒描述符的顶层 `limits[]` 回退，不猜 `limits[0]`；已出现的受支持窗口（managed，或旧模式里显式出现的 `usages.limit_7d`）的 `used_ratio` 非有限 / 越界 / 类型错 ⇒ 整次 `parse-error`，`reset_time` 缺失或坏只丢倒计时。
- **旧套餐兼容**：两个 managed 键都不存在时沿用旧 `limits[]` / `usage` 解析（含 `usages.limit_7d.used_ratio` 优先级）；5h 描述符接受 `UNIT_MINUTE` / `TIME_UNIT_MINUTE` 与 `UNIT_SECOND` / `TIME_UNIT_SECOND`，未知单位不凭 300 猜成分钟；仍是旧 `resetTime` 只补旧模式周窗口。
- **last-good 整组快照**：仅真实失败（`is_failure()`）整体复制上一份 `windows` / `extra` / `fetchedAt` 并保留 `error`；成功整体替换列表，旧 Weekly 不残留；`fill_missing_from` 对成功结果不动。
- **面板**：`view.ts::quotaLayout()` 决定卡片——当前套餐 5-hour 左 + Monthly 右；无 Monthly 的旧套餐 Weekly 左 + 5-hour 右；Weekly 与 Monthly 同现时 Weekly 是顶行下方一条紧凑整行副卡；缺席不画卡，全空只画一个中性 `--` 占位。沿用百分比取整、`clampPercent`、`formatReset` 与 `.quota` / `.field` / `.bar`；`Cache 7d · local`、Extra Usage、DeepSeek、技能、设置、主题未改。
- **托盘**：`kimi_line` 只拼实际存在的窗口，固定顺序 `5h → week → month`；新套餐形如 `Kimi 5h 5% · month 2%`，旧三窗口 `Kimi 5h 10% · week 20% · month 3%`，全空 `Kimi --`，` (fetch failed)` 后缀照旧。
- **文档与生成物**：`PLAN.md` §5.1、`docs/SPEC.md` §14/§16、`AGENTS.md`、`docs/traps/kimi-quota.md` T42、`docs/traps/README.md`、`docs/README.md`、中英 README、`CHANGELOG.md` `[1.0.11]`、`demo/build_ui_demo.py`（新两卡 + legacy 三卡示例）、`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png`、`scripts/runtime_smoke.py` 均已同步；`docs/plans/2026-12-25-kimi-quota-monthly.md` 标为已实施。
- **测试**：`cargo test --locked --lib`（**137 passed**）——新增 17 条，含脱敏混合响应 fixture `src-tauri/tests/fixtures/kimi_usages_managed_mixed.json`（顶层仍有 `usage`/`limits`，managed 只有 5-hour + Monthly）；前端 35 passed（`quota-layout.test.ts` 新增 5 条覆盖新两卡、旧无月两卡、旧三卡、缺席窗口与未知 kind）。

## 2026-12-25 迁移验证（实施轮及候选构建）

- **门禁**：实施轮及合入前（提交 `20802f7`）各跑一次 `bash scripts/gates.sh`，均全绿（版本载体、tsc ×3、`npm run build`、前端 35、对比度 20/20、ACL、`cargo fmt --check`、clippy `-D warnings`、`cargo build --locked`、`cargo test --locked` 137 passed、`check_docs.py`、debug runtime smoke）；`git diff --check` 干净。PR #71 的 CI 全绿：Build & test (windows-latest)、Secret scan (gitleaks)、CodeQL（actions / javascript-typescript / python / rust）与 CodeQL 检查全部 pass。
- **release 构建**：`npx tauri build --no-bundle` 两次成功；最终 `src-tauri/target/release/quota-tray.exe` 为 16:05:41 构建（晚于全部源码修改），其 `scripts/runtime_smoke.py` 三项 PASS。
- **真实账号 `--test-fetch`**：最终 release（16:06）输出 `windows: [five_hour 17.4 resetAt 2026-12-25T18:11:15+08:00, monthly 3.38 resetAt 2027-01-12T08:00:00+08:00]`、`extra.state=NoData`、`error=null`，没有 `weekly`；同时直连 `/coding/v1/usages` 读到 `limit_5h.used_ratio=0.174`、`limit_month_total.used_ratio=0.0338`、`limit_month_code=0.0181`、无 `limit_7d`——两张卡的比例与重置时间逐项吻合（0.174→17.4，0.0338→3.38）。首次自检恰逢本机 OAuth token 15:45:34 过期返回 `token-expired`，用 Kimi CLI 正常请求刷新后重跑成功（最终验证时 token 到期 16:21:01），非代码缺陷。
- **最终 release 实时 UI**：`--test-ui` 输出四个窗口 OK。在它的隔离 app-data 里通过 WebView2 CDP 调用真实 `refresh_now` 后读取 DOM：`#quota-windows` 仅两张卡 `five_hour` 17%（width 17.4%，Resets in 2h 4m）与 `monthly` 3%（width 3.38%，Resets in 17d 15h），无 Weekly；dark 主题实际渲染正常。点击切到 DeepSeek 再切回 Kimi：active/hidden 状态正确，视口随内容 420 → 321 → 420，卡片保留 2 张。未动正在运行的旧 `QuotaTray.exe`（它占着单实例互斥锁）；本轮未启动第二个常驻实例或替换它，改用 release 自带的 `--test-ui` 隔离路径验证真实数据与渲染。
- **视觉/生成物**：`demo/ui-demo.html`（新两卡 + legacy 三卡示例）与 `docs/screenshot-{light,dark}.png`（1200×744）已由脚本重生成并对照两套主题；`check_contrast.py` 20/20。CDP 读取 `m-product`：main-kimi card 501 / window 557，legacy 551/607，deepseek 545/601，settings 756/812，skills 464/520，menu 172/220。注：`demo/heights.py` 的 Edge `--dump-dom` 在本机 Edge 159 返回空输出，故用同页 CDP 读取同两个指标；`heights.py` 的 PRODUCT_ROWS 已加 legacy 行。
- **独立审查**：独立只读 `quota-reviewer`（加载 code-review skill，task-1 / task-2）首轮 **Changes requested**：1 Medium（本次编辑误把 `docs/traps/kimi-quota.md` 的 T35 长行截断）+ 3 Low（T33 旧示例、`get_state` 被拒时配额区空白、managed 5h 回退遇坏 detail 提前放弃）+ 2 Nit。全部修复：T35 从 HEAD 逐字恢复（2259 字符，无截断标记）；T33 示例更新；`main.ts` 无 state 也画 `--` 占位；`parse_described_five_hour` 改 `find_map` 跳过不可用条目并补测试（Rust 137）；demo `?update=1` 覆盖 legacy。复审 **Remain Approve**，原 5 项全部关闭、未发现新缺陷。

## 2026-12-25 v1.0.11 发版验证

- **版本与 CI**：发布 PR #74 全绿（Build & test (windows-latest)、Secret scan (gitleaks)、CodeQL（actions / javascript-typescript / python / rust）与 CodeQL 检查）；合入后 `main` 的 CI run [51781647573](https://github.com/shawn-0106t/quota-tray/actions/runs/51781647573) 也 success。`check_versions.py --tag v1.0.11` 全载体与 Tauri 2.12 对齐；轻量 tag 已推送。
- **本机门禁与最终构建**：发布提交上 `bash scripts/gates.sh` 全绿（版本载体、tsc ×3、Vite build、前端 35 passed、对比度 20/20、ACL、cargo fmt、clippy `-D warnings`、cargo build --locked、cargo test --locked 137 passed、docs、debug runtime smoke）。`npx tauri build --no-bundle` 成功；最终 `src-tauri/target/release/quota-tray.exe` 为 19:47:35 构建（7,292,416 bytes，FileVersion/ProductVersion `1.0.11`），release `runtime_smoke.py` 三项 PASS，`--test-ui` 四个窗口 OK。
- **tag workflow**：[Release run 51781705312](https://github.com/shawn-0106t/quota-tray/actions/runs/51781705312) 全成功：Secret scan (gitleaks) 10 s、Build (windows-latest) 12:01:15–12:12:14 UTC（约 11 分钟）、Draft release (ubuntu-latest) 约 5 s；workflow 于 2026-12-25 20:12:25 +08:00 完成。维护者随后人工 Publish，GitHub 记录 `publishedAt=2026-12-25T13:13:20Z`（21:13:20 +08:00）。
- **三资产核对（发布前下载实算，发布后 API digest 不变）**：`QuotaTray.exe` 7,232,000 bytes（SHA-256 `1e81e4ac…10a16`，FileVersion/ProductVersion `1.0.11`）；`QuotaTray-v1.0.11.zip` 4,327,533 bytes（SHA-256 `64c5c1af…30506`，139 个 entry = tag 的 138 个 tracked files + 根级 exe，不含 `.git`/`dist`/`target`/`REVIEW-PACK.md` 等）；`SHA256SUMS.txt` 168 bytes（SHA-256 `04131ff1…78fc`；两条均已对照下载文件实算与 GitHub API digest，全部一致；根级 zip 内 exe 与独立 exe 同 SHA-256，zip 内五处载体均 1.0.11 且 CHANGELOG 最新为 `[1.0.11]`）。发布说明由 workflow 从 CHANGELOG 的 `[1.0.11]` 生成，英文 Changed/Fixed、中文段、资产说明齐全；Publish 后三资产仍为 `uploaded`、digest 与发布前相同。

## 剩余项

### 下一步（v1.0.11 已正式发布）

- **v1.0.11 已 Published 为 Latest**：[release](https://github.com/shawn-0106t/quota-tray/releases/tag/v1.0.11)（2026-12-25 21:13:20 +08:00，维护者人工 Publish）；三资产与 `SHA256SUMS.txt` 已核对，release 不再处于 draft。
- 发版闭环已完成：版本定稿、PR #74、tag `v1.0.11`、release workflow、人工 Publish 与 HANDOFF 记录（PR #75 及本次更新）均已完成；没有待办的 v1.0.11 发版动作。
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
