# Changelog

All notable changes to Quota Tray are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Each section carries
the English notes first, then the Chinese mirror.

## [Unreleased]

### Changed

- CodeQL now runs from the repository's own advanced-setup workflow
  (`.github/workflows/codeql.yml`): it is triggered by pushes to `main` that
  touch code, HTML, YAML or workflow files, a weekly schedule and manual
  dispatch, not by pull requests or docs-only changes. Dependency/version-only
  commits are deliberately left to the weekly schedule, since CodeQL still
  reads `package.json` / `Cargo.toml` as inputs.

### 中文

- CodeQL 改用仓库内的 advanced setup workflow（`.github/workflows/codeql.yml`）：
  只在推送到 `main` 且改动涉及代码、HTML、YAML 或 workflow 文件时触发，另保留
  每周定时与手动触发；PR 与纯文档改动不再触发扫描；纯依赖/版本号改动则有意交由
  每周定时覆盖（CodeQL 仍会读取 `package.json` / `Cargo.toml` 等 manifest）。

## [1.0.13] — 2027-01-01

### Fixed

- CLI version checks (issue #84) no longer block the local `kimi --version`
  result behind the changelog/GitHub requests: the local and network lanes
  publish `update-status` independently and merge atomically under the state
  lock, each with its own non-queueing single-flight gate. A failed local
  probe keeps the last-known version and its badge (only a first-ever failure
  reads `Not detected`), and a late network answer can no longer overwrite a
  newer local version.
- The local probe budget is now 60 s (Kimi's native startup swap runs a smoke
  check with a 30 s budget before parsing arguments) and the child is put in a
  `KILL_ON_JOB_CLOSE` Job Object, so the old 5 s `kill_on_drop` can no longer
  leave a `staged.json.swap-<pid>` claim that serves the old version for five
  minutes, or orphan re-exec/smoke grandchildren holding the probe's pipes.
- Manual Refresh now shows a row-local `Checking…` state on the `Kimi Code CLI`
  row (badge hidden until it settles), separate from the provider quota
  `Updated HH:MM` stamp. Showing the panel or settings, or switching provider
  tabs, also triggers a silent passive recheck at most once per 30 s.

### 中文

- **CLI 版本检查（issue #84）**：本地 `kimi --version` 结果与网络最新版本结果
  分别发布 `update-status`，不再被 changelog/GitHub 请求拖住；两条通道各自
  单飞（不排队）并在状态写锁下原子合并。本地探测失败保留 last-known 版本与
  徽标（只有首次探测失败才显示 `Not detected`），迟到的网络结果也不会覆盖
  更新的本地版本。
- 本地探测预算提高到 60 s（Kimi 原生 Windows 启动会在解析参数前执行 staged
  换装，其 smoke check 预算为 30 s），子进程绑定 `KILL_ON_JOB_CLOSE` 的
  Job Object：旧的 5 s `kill_on_drop` 不再会留下 `staged.json.swap-<pid>`
  claim 导致后续五分钟都报告旧版本，也不会遗留占用探测管道的 re-exec / smoke
  孙进程。
- 手动 Refresh 时 `Kimi Code CLI` 行显示独立的 `Checking…` 状态（完成前隐藏
  `Update` 徽标），与 provider quota 的 `Updated HH:MM` 时间戳分开；显示面板
  或设置窗、切换 provider tab 也会触发静默被动重查，最多每 30 秒一次。

## [1.0.12] — 2026-12-27

### Added

- **Clear local data…** in *Settings → App → Local data* (PLAN §5.5): a
  confirmation dialog lists exactly what will be removed and kept (initial focus
  on `Cancel`, Escape/scrim cancels, Tab trapped), then `Clear data and exit`
  closes Quota Tray and hands off to a helper process of the same exe. Normal
  mode removes `%APPDATA%\QuotaTray` (including `shared\`), the WebView2 profile
  `%LOCALAPPDATA%\com.shawnqi.quotatray` and the `QuotaTray` startup entry;
  portable mode removes only the seven whitelisted files beside the exe plus
  their `.tmp-<pid>` leftovers, the shared WebView2 profile, and the startup
  entry only when its absolute path provably points at this exe (relative or
  `%VAR%` values are skipped). `QuotaTray.exe`, `portable.dat`, other
  files beside the exe, `%APPDATA%\QuotaTray` in portable mode and
  `~/.kimi-code` are never touched. The helper waits for the main process to
  exit and holds `QuotaTray.SingleInstance` while it runs, uses its own
  throwaway WebView2 profile under `%TEMP%` so it cannot recreate the profile it
  just deleted, and reports every target's real outcome (`Removed`, `Not
  present`, `Skipped — another copy`, or a named failure with `Try again`). A
  failed item never stops the remaining steps.
- `quota-tray.exe --test-cleanup` runs the cleanup against a fixture that must
  live inside the existing directory named by `QUOTA_TRAY_CLEANUP_TEST_ROOT`
  (normal mode under `QUOTA_TRAY_APP_DATA_DIR`; portable mode from a copied exe
  beside `portable.dat` with fixture-local `LOCALAPPDATA`/`APPDATA`), without
  touching the real registry. Without that root — or when a computed target
  falls outside it — it refuses with `isolation-required` and removes nothing.
  `scripts/runtime_smoke.py` now asserts that refusal against a populated
  would-be victim and then exercises both isolated modes. The settings
  confirmation uses the new `--scrim` token; the helper window and the
  confirmation are in `demo/ui-demo.html` / the prototype.

### Changed

- Quota Tray no longer reads or imports DeepSeek Planbar's
  `~/.deepseek-planbar/credentials.json`. A first run, or an upgrade with no
  Quota Tray credential file of its own (and no `DEEPSEEK_API_KEY` /
  `DEEPSEEK_USER_TOKEN` environment credentials), now starts unconfigured and
  needs `Sign in…` or a pasted credential instead of silently inheriting
  another app's account. Existing Quota Tray credential files keep working; a
  legacy `importedFrom` field in them is ignored (and dropped when a pre-split
  file is migrated), and `--test-deepseek --verbose` no longer reports
  `imported` as a credential source.

### Fixed

- The local-data cleanup helper proves it is ready before the main app leaves
  (full review 2026-12-27, IR-01): the main process passes a `--ready-file`
  flag, waits up to 8 s for the helper page's first `cleanup_run`, and
  kills the child and returns `helper-start-failed` without hiding windows when
  it exits early or never becomes ready. A WebView2 build failure or a page
  that never loads can no longer make Quota Tray vanish without a result
  window. The settings confirmation's fallback now allows the 8 s handshake.
- `credentials::load()`/`status()` return the environment pair before any file
  access when both `DEEPSEEK_API_KEY` and `DEEPSEEK_USER_TOKEN` are set, so
  env-first really does not read, migrate or write credential files (IR-03).
- The helper-profile sweep removes only directories whose embedded pid is no
  longer alive and whose mtime is older than 10 minutes; a live helper's temp
  profile is never swept (IR-04).
- The `local_data_info` failure note is neutral again (no `--danger`; PLAN
  §5.5) (IR-05).
- Contracts and docs: `PLAN.md` §4 / §5.5 and T11/T31/T43 record the current
  settings height (card 863 / window 919) and helper behaviour; CONTRIBUTING
  lists `--test-cleanup` as offline; README/AGENTS say `--test-ui` builds the
  four app windows (IR-06, IR-07). `scripts/make_review_pack.py` now covers
  every first-party source/test/script/config file (cleanup included) and
  refuses to generate a pack with an unlisted tracked file (IR-02); the runtime
  smoke adds an existing-but-non-covering fixture-root refusal case (IR-08).

### 中文

- **Settings → App → Local data → `Clear local data…`**（PLAN §5.5）：先在卡片内弹出
  确认框，逐项列出会删除与保留的内容（初始焦点 `Cancel`，`Esc`/点遮罩取消，`Tab` 圈在框内）；
  点 `Clear data and exit` 后 Quota Tray 关闭，由同一 exe 以 `--cleanup-helper` 启动的独立
  helper 接手。普通模式删 `%APPDATA%\QuotaTray`（含 `shared\`）、WebView2 profile
  `%LOCALAPPDATA%\com.shawnqi.quotatray` 与 `QuotaTray` 启动项；便携模式只删 exe 同级
  白名单里的七个应用文件及其 `.tmp-<pid>` 残留、共享的 WebView2 profile，以及仅在其绝对
  路径能证明指向当前 exe 时才删的 `QuotaTray` 启动项（相对路径或含 `%` 的值跳过）。`QuotaTray.exe`、`portable.dat`、exe 旁其他文件、
  便携模式下的 `%APPDATA%\QuotaTray` 与 `~/.kimi-code` 永不触碰。helper 等主进程退出后
  取得并持有 `QuotaTray.SingleInstance` 互斥锁，WebView2 profile 放在 `%TEMP%` 的临时
  目录（不会重建刚删掉的 profile），逐项如实报告结果（`Removed` / `Not present` /
  `Skipped — another copy` / 带原因并可用 `Try again` 重试的失败项），单项失败不阻断其余步骤。
- 新增 `quota-tray.exe --test-cleanup`：夹具必须位于 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向的
  已存在目录内（普通模式走 `QUOTA_TRAY_APP_DATA_DIR`，便携模式用同一夹具根内的复制 exe +
  `portable.dat` + 夹具内 `LOCALAPPDATA`/`APPDATA`），不触碰真实注册表；没有该根或任何删除
  目标落在根外时以 `isolation-required` 拒绝且不删任何东西。`scripts/runtime_smoke.py` 先在
  一个装满数据的“假想受害者”上断言该拒绝，再跑两种隔离模式。设置确认框使用新 token
  `--scrim`；helper 窗口与确认框已加入 `demo/ui-demo.html` 与交互原型。

- Quota Tray 不再读取或导入 DeepSeek Planbar 的
  `~/.deepseek-planbar/credentials.json`。首次运行、或升级时没有 Quota Tray
  自己凭证文件（也没有 `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` 环境变量凭证）
  的用户将从「未配置」开始，需要通过 `Sign in…` 或手工粘贴配置，不再静默继承
  其他应用的账号。已有的 Quota Tray 凭证文件继续可用（其中旧版遗留的
  `importedFrom` 字段会被忽略，拆分前副本迁移时还会被移除），
  `--test-deepseek --verbose` 不再输出 `imported` 作为凭证来源。
- **修复（2026-12-27 全量 review，IR-01..IR-08）**：本地数据清理的主进程现在要等
  helper 页面写就绪标记（`--ready-file`，最多 8 s）后才隐藏窗口并退出；helper 提前
  退出或没就绪会被杀掉并返回 `helper-start-failed`，应用保持运行、不删任何东西。
  `DEEPSEEK_API_KEY` 与 `DEEPSEEK_USER_TOKEN` 同时存在时 `load()`/`status()`
  不读、不迁移、不写任何文件；临时 helper profile 的清扫只处理 pid 已退出且 mtime
  超过 10 分钟的目录；`local_data_info` 失败提示改回中性样式。同步修正 PLAN/T11/
  T31/T43 的 settings 高度与 helper 行为说明、CONTRIBUTING 的离线自检清单、
  README/AGENTS 的 `--test-ui` 窗口数；review pack 补齐受追踪源文件并在漏列时拒绝
  生成，runtime smoke 增加「夹具根存在但不覆盖目标」的拒绝用例。

## [1.0.11] — 2026-12-25

### Changed

- Kimi quota now follows the plan windows the API actually returns. `QuotaResult.windows` is a list of `QuotaWindow { kind, percent, resetAt }` (`five_hour`, `weekly`, `monthly`), and the old `fiveHour` / `week` fields are gone from the frontend and `--test-fetch`. A response carrying managed `usages.limit_5h` / `limit_month_total` uses only those named windows: still-present top-level `usage` / `limits` cannot paint a fake Weekly or override a managed value, `limit_month_code` is never the monthly card, a present supported `used_ratio` outside 0..=1 (managed, or a legacy `usages.limit_7d`) fails the whole parse and keeps the last-good snapshot, and a missing `limit_5h` may fall back only to an explicitly described 300-minute / 18,000-second legacy entry. Legacy responses keep the old `limits[]` / `usage` parsing.
- The Kimi panel draws 5-hour (left) + Monthly (right) for current plans, keeps Weekly + 5-hour for plans without Monthly, and shows a still-returned Weekly as one compact full-width card below the pair when Monthly is present. Missing windows draw no card; an empty list shows one neutral `--` placeholder. The tray tooltip joins only the windows that exist, in `5h → week → month` order. A failure replays the whole last-good snapshot, while a success replaces it so a removed Weekly disappears.
- Contract and generated artefacts are in step: `PLAN.md` §5.1, `docs/SPEC.md` §14/§16, README (both halves), AGENTS / traps (T42), `demo/ui-demo.html` (current two-card plan plus a legacy three-window panel), the README screenshots, and `scripts/runtime_smoke.py` (`windows: []` when unconfigured).

### Fixed

- The managed 5-hour window was blank on payloads spelling the descriptor unit `TIME_UNIT_MINUTE` (the live 2026-12-25 shape). Both `UNIT_*` and `TIME_UNIT_*` spellings for the supported minute (300) and second (18,000) units are accepted now, and an unknown unit is no longer guessed from the number 300.

### 中文

- Kimi 额度改为跟随接口实际返回的套餐窗口：`QuotaResult.windows` 是 `QuotaWindow { kind, percent, resetAt }` 列表（`five_hour` / `weekly` / `monthly`），前端与 `--test-fetch` 不再输出旧的 `fiveHour` / `week`。报文只要带 managed `usages.limit_5h` 或 `limit_month_total`，就只认这些具名窗口：仍存在的顶层 `usage` / `limits` 不能画出假 Weekly 或覆盖 managed 值，`limit_month_code` 不能冒充月额度，已出现的受支持窗口比例越界/非有限值（managed，或旧模式里的 `usages.limit_7d`）会让整次解析按 `parse-error` 失败并保留整组 last-good；缺少 `limit_5h` 时只允许回退到带明确 300 分钟 / 18,000 秒描述符的旧条目。旧响应继续走旧的 `limits[]` / `usage` 解析。
- Kimi 面板：当前套餐为 5-hour（左）+ Monthly（右）；没有 Monthly 的旧套餐保持 Weekly + 5-hour；仍返回 Weekly 且同时有 Monthly 时，Weekly 作为顶行下方一条紧凑的整行副卡。缺席窗口不生成卡片，一个窗口都没有时只留一个中性的 `--` 占位。托盘 tooltip 只拼实际存在的窗口，顺序 `5h → week → month`。失败时整体回放上一份 last-good 快照，成功则整体替换，移除的 Weekly 不会残留。
- 契约与生成物同步：`PLAN.md` §5.1、`docs/SPEC.md` §14/§16、中英文 README、AGENTS / traps（T42）、`demo/ui-demo.html`（当前两卡套餐 + 旧三窗口示例）、README 截图与 `scripts/runtime_smoke.py`（未配置时 `windows: []`）。
- **修复**：managed 5h 窗口在描述符写作 `TIME_UNIT_MINUTE`（2026-12-25 线上形态）时曾为空；现在分钟与秒的 `UNIT_*` / `TIME_UNIT_*` 拼写都接受，未知单位不会再凭 300 这个数字猜成分钟。

## [1.0.10] — 2026-12-20

### Changed

- The DeepSeek sign-in window now runs in a WebView2 **InPrivate** session, so
  closing it or `Clear` discards the console session. On the first launch after
  upgrading from a pre-InPrivate build, the app clears the legacy shared WebView2
  profile once (`login-profile-cleanup.v1` marker). The Clear confirmation now
  asks the user to sign in again for a new usage token.
- The sign-in hook captures `Authorization: Bearer …` only from same-origin
  console requests; cross-origin fetch/XHR headers are ignored before
  verification. Fetch (including `URL`, `Request` and `HeadersInit` shapes), XHR
  and localStorage cases are pinned in `tests/frontend/login-hook.test.ts`.
- Documentation is consolidated: `docs/README.md` is the map, review snapshots
  live under `docs/reviews/`, `HANDOFF.md` records the current uncommitted state,
  and the stale generated `REVIEW-PACK.md` was removed (regenerate on demand).

### Fixed

- `scripts/release/check_versions.py` now also requires the Rust `tauri` crate and
  `@tauri-apps/api` / `@tauri-apps/cli` to share one major.minor line;
  `.github/dependabot.yml` holds cargo `tauri` minor/major for coordinated
  upgrades so a standalone bump cannot pass CI and fail only the tag-triggered
  release build.

### 中文

- **调整**：DeepSeek 登录窗改用 WebView2 **InPrivate** 会话，关闭窗口或 `Clear`
  即丢弃 console 登录态；从旧版（登录窗未使用 InPrivate）升级后的首次启动会一次性
  清理旧的共享 WebView2 profile（`login-profile-cleanup.v1` marker）。Clear 成功
  提示改为要求重新登录以授权新的 usage token。
- **修复**：登录 hook 只捕获 console 自己同源请求的 `Authorization: Bearer …`，
  跨源 fetch/XHR 的请求头在验证前忽略；fetch、Request、XHR 与 localStorage 场景由
  `tests/frontend/login-hook.test.ts` 覆盖。
- **文档**：新增 `docs/README.md` 文档导航，历史审查归档到 `docs/reviews/`，
  `HANDOFF.md` 更新为当前状态，并删除过期的生成物 `REVIEW-PACK.md`（需要时
  再生成）。
- **工程**：`scripts/release/check_versions.py` 新增 Rust `tauri` crate 与
  `@tauri-apps/api`、`@tauri-apps/cli` 的 major.minor 一致性检查；
  `.github/dependabot.yml` hold 住 cargo `tauri` 的 minor/major，避免单独 bump
  通过 CI 却只在 tag 发版构建失败。

## [1.0.9] — 2026-12-06

### Added

- `npm run test:frontend`: the pure frontend modules now have a test suite
  (`tests/frontend/`) running on Node's built-in test runner — no bundler, no DOM,
  no new dependency. It pins the formatters' real traps (the `fmtTokens` 999,950
  boundary, two-decimal money, the thresholds) and the version-row labels that the
  panel and settings renderers used to hold inline.
- `scripts/runtime_smoke.py`: the no-credential self-checks (`--test-fetch`,
  `--test-deepseek`, `--test-usage`) run against a built exe in an isolated temp
  root, with a session tree generated at run time so the 7-day window cannot
  expire. Wired into CI, `release.yml` and `scripts/gates.sh`.
- `scripts/check_docs.py`: a documentation drift gate — no hand-written 40-char
  SHA, the CHANGELOG's newest dated section and HANDOFF's "latest release" must
  match the build, HANDOFF stays under 170 lines, relative `.md` links resolve, and
  the Rust test count quoted in HANDOFF/AGENTS is pinned to `cargo test --lib`.

### Changed

- `src/common.ts` split into `format.ts` (formatters and thresholds) and
  `view.ts` (version-row labels); `common.ts` re-exports both, so every existing
  import and the rendered output are unchanged.
- `HANDOFF.md` is back to a handoff snapshot: the v1.0.5–v1.0.8 review narrative
  moved to `docs/HANDOFF-archive.md`, and its `main` pointer no longer carries a
  SHA that goes stale on the next commit.

### Fixed

- A `Clear` that lands while the sign-in window's verified token is being
  written could be undone: the login path checked the clear generation only
  before the write, so a wipe that finished first could be followed by the
  token being written back. It now re-reads the generation after the write and
  wipes what it just wrote — the rule the manual-paste path already used.
- Negative token counts in a DeepSeek payload saturated to `i64::MIN` and
  printed as a giant negative; they are clamped to zero now.
- Two writers of `deepseek-endpoints.json` (the poll worker and the sign-in
  window's hook) could interleave their read-modify-write and leave an
  unparseable file; a process-wide lock serialises them.
- `--test-ui` / `--test-login` no longer import the legacy
  `~/.deepseek-planbar/credentials.json` into their temp root.
- Autostart write/remove failures now leave a `webview.log` line instead of
  disappearing.
- `fmtUpdated`'s timezone test no longer passes vacuously on a UTC runner: the
  suite pins `TZ=Asia/Shanghai` and fails loudly when it is not set.

### 中文

- **新增**：`npm run test:frontend` —— 前端纯逻辑模块有了测试（`tests/frontend/`），
  跑在 Node 自带的 test runner 上，不需要 bundler、DOM 或新依赖；覆盖格式化器的真实边界
  （`fmtTokens` 的 999,950、两位小数金额、阈值）以及原先内联在面板/设置渲染函数里的版本行
  文案。
- **新增**：`scripts/runtime_smoke.py` —— 无凭证自检（`--test-fetch`、
  `--test-deepseek`、`--test-usage`）在隔离的临时根目录里跑，会话树在运行时生成，
  7 天窗口不会过期；已接入 CI、`release.yml` 与 `scripts/gates.sh`。
- **新增**：`scripts/check_docs.py` —— 文档漂移门禁：手写文档不出现 40 位 SHA；
  `CHANGELOG.md` 最新带日期小节与 HANDOFF 的「最新发布」必须等于构建版本；HANDOFF 不超过
  170 行；相对 `.md` 链接必须存在；HANDOFF/AGENTS 引用的 Rust 测试数钉在
  `cargo test --lib` 的实际值上。
- **调整**：`src/common.ts` 拆成 `format.ts`（格式化与阈值）与 `view.ts`（版本行文案），
  `common.ts` 继续 re-export，现有 import 与渲染结果不变。
- **调整**：`HANDOFF.md` 回到交接快照：v1.0.5–v1.0.8 的审查流水账移入
  `docs/HANDOFF-archive.md`，顶部不再写必然过期的 `main` SHA。
- **修复**：登录窗验证成功后写入的 token，可能被同时发生的 `Clear` 再次复活——现在写后重读
  clear 代际并擦掉刚写入的值（与手工粘贴路径同一规则）；DeepSeek 负数 token 夹到 0；
  `deepseek-endpoints.json` 的两个 writer 加进程内锁；`--test-ui` / `--test-login`
  不再把旧版凭证导入临时目录；autostart 写/删失败会写 `webview.log`；前端时区测试固定在
  `Asia/Shanghai`，在 UTC runner 上不再恒真。

## [1.0.8] — 2026-12-06

### Added

- A newer published release now surfaces passively: while one is known, the tray
  tooltip gains a fourth line (`Update <version> available`) and the panel shows
  an `Update` badge beside the wordmark that opens the latest release page. Both
  clear when no newer release is known; a failed check adds neither, and the app
  still only checks — it never downloads or installs anything. The verdict also
  travels in `get_state`, so the panel renders it from its first frame.

### Fixed

- A moved or replaced portable exe lost its autostart without a trace: the Run
  entry keeps the path that was current at the last settings save, and Windows
  launches nothing when that file is gone. The app now repairs the entry at
  startup when it is missing, unreadable or names a file that no longer exists;
  a healthy entry is left alone (running a copy from elsewhere cannot repoint
  autostart) and `AutoStart: false` never deletes outside an explicit save.

- A fully idle day could fail the whole usage fetch as a format drift: the
  "today" range guard accepted `series: []` but rejected per-model rows whose
  `buckets` array is present but empty — the shape the console actually returns
  for idle models (the live cost fixture's `deepseek-chat` row). The pane then
  showed `Fetch failed` and retried every 30 s all day. Those empty-row
  documents now pass either guard (nothing to read); rows that lost the
  `buckets` key entirely (a renamed shape) and buckets that exist but speak the
  other endpoint's key are still rejected.

### 中文

- **新增**：已知有新版本时，托盘 tooltip 在常规三行后多一行 `Update <version>
  available`，面板 wordmark 旁出现 `Update` 徽标（点开即最新 Release 页面）；没有新
  版本时两者消失，检查失败也不加任何提示——程序仍然只检查，不下载、不安装。判定同时
  进入 `get_state`，面板首帧就能画出结论。

- **修复**：portable exe 被移动或替换后，开机自启会静默失效——Run 值里存的是上次保存
  设置时的路径，目标文件不在了，Windows 登录时就什么都不启动。现在 app 启动时会做一次
  修复式自愈：Run 值缺失、读不出或指向的文件已不存在时，重写为当前 exe 路径；值健康时
  不动（从别处试运行副本不会改走自启目标），`AutoStart` 为假时启动不删除（只有显式
  保存才会删）。

- **修复**：完全空闲的一天可能被当成格式漂移而整个 usage 抓取失败——「今天」range 守卫
  放行 `series: []`，但会拒绝逐模型给出、`buckets` 数组存在但为空的行（控制台对空闲模型
  实际返回的形状，live cost fixture 的 `deepseek-chat` 行即是）；面板因此整天显示
  `Fetch failed` 并每 30 秒重试。现在这类空行文档两种守卫都放行（没有可读的东西）；
  `buckets` 键整体缺失（改名的形状漂移）、或桶里是另一个接口的键，仍然判形状不符。

## [1.0.7] — 2026-12-05

### Fixed

- A settings save could lose its 2 s first refresh to a refresh that was already
  in flight: the in-flight call re-timed the restarted cycle with the superseded
  schedule's delay. Each provider's schedule now carries a generation, a retime
  from before the restart is dropped (SPEC 16.5), and the poll loop keeps its
  short tick when a fetch was already in flight, so that fetch's 30 s failure
  retry is not swallowed.
- The DeepSeek balance block kept its last-good number but reported `Available`
  beside it while the current fetch had failed. The status line now names the
  error (`Rate limited`, `Key invalid`, …) and the number stays (PLAN §5.2).
- A failed `Clear` lost its explanation to the status refresh its own event
  triggers, so the unchanged credentials came with no visible reason.
- The Kimi single-flight gate covered only the fetch, not the last-good write; it
  now spans the whole refresh like the DeepSeek one (PLAN §5.3).
- A cancelled Kimi-usage scan (or a panicked one in a debug build — the release
  profile aborts) was replaced by an all-zero snapshot; the previous numbers are
  kept and the failure is logged once.
- The five-hour window descriptor read `duration` as an integer only, so a
  string-shaped `"300"` dropped the card; it now uses the same number-or-string
  reader as the rest of the payload.
- A named five-hour entry whose `detail` cannot be read no longer borrows
  `limits[0]`: the weekly window could be drawn under the five-hour heading.
- A `Clear` that lands between the manual-paste generation check and its write
  now wipes the value the save just wrote; the generation is re-read after the
  write, and the command reports the clear as the winner.
- `Clear` reports success from the readable state rather than from the shared
  file's write alone: a missing shared file beside a cleared private copy is
  cleared.
- The Kimi usage index stores a digest of the last log bytes instead of the
  bytes themselves (schema v4; the index is rebuilt once on upgrade), keeping
  the "no message content" promise in `SECURITY.md`.
- A 200 body whose recognised key carries the wrong type or no readable numbers
  (`{"limits":"oops"}`, `{"limits":[1]}`, `{"limits":[{"detail":{}}]}`,
  `{"usage":{}}`) read as an empty account and overwrote the last-good numbers;
  it is a failed fetch now.
- A DeepSeek failure that carries the usage half over from last-good no longer
  writes `deepseek-cache.json`: a cold start cleared the error fields and
  painted yesterday's `today` under a fresh stamp (PLAN §5.2: today may be
  missing, never invented). A carried balance still caches — it has no per-day
  claim.
- An all-zero DeepSeek month is checked against the raw body now: when the
  month aggregates are zero but the raw `total` rows still carry a positive
  non-`REQUEST` value (`days[]` is never evidence), the pane says the response
  format may have changed (and points at Settings' update check) instead of
  drawing a quiet month; `webview.log` gets one line per process (PLAN §6.4
  layer 4).
- A "today" range document answering the month URL is rejected before the base
  is remembered: both endpoints share the `data.biz_data` envelope, and
  accepting one parsed it as an all-zero month, cached the zero and pinned that
  base (PLAN §5.2's per-document rule).
- A half whose own error is `no-api-key` / `no-user-token` is no longer refilled
  from last-good: a stale balance no longer sits under "Not configured".
- A named five-hour entry with an empty `detail` object yields no card, and
  `window: {}` no longer counts as usable content.
- `Clear` verifies both readable copies; a pre-split private file the other
  build still reads cannot be reported as cleared.
- The Kimi usage event also fires every five minutes, so the pane's "scanned"
  stamp cannot freeze on a healthy but idle scan.
- Stale comments/docs: the gate description (`None`, not last-good), the
  polling doc and test message, and PLAN's index line now says digest
  (schema v4).
- A usage-only DeepSeek account (the sign-in flow stores just the browser
  token) kept `Not configured` in the panel header while its usage was live;
  the stamp now says `Not configured` only when both halves are configuration
  states, and keeps `Updated HH:MM` when either half is live.
- A failed `Clear` that left values in the pre-split private copy lost its
  explanation because the status read the empty shared copy first;
  `credential_status` now reports `privateCopyHoldsValues`, so the note
  survives.
- The quota content guard requires finite numbers and a wallet that carries a
  gate or a balance: `{"usage":{"used":"NaN"}}` and `{"booster_wallet":{}}` are
  failed fetches now.
- The format-drift hint is its own line now, so live `today` rows stay visible;
  only an empty month list is replaced (PLAN §6.4 layer 4).
- A live but empty `wire.jsonl` keeps its index state: the prune dropped
  zero-length entries, so the index was rewritten every other tick while such a
  file existed.
- Docs: the gate text says `None` (busy) instead of last-good, CONTRIBUTING
  lists `build --locked` and stops calling nine steps "four gates", and the
  SPEC fallback menu id is corrected.
- A readable five-hour card no longer turns a numberless `usage` object into a
  confident 0 % week: without the console's own ratio, the weekly card needs a
  readable `limit` plus `used` or `remaining`, and the same predicate gates the
  five-hour `detail`.
- `window: {}` no longer counts as a descriptor: an empty window object cannot
  hide a readable five-hour card from the `limits[0]` fallback.
- The inherited SPEC no longer claims docs-only pushes skip CI, the ACL comment
  stops claiming `close_login` is dispatched, and the generated all-windows
  demo includes the new drift line.
- `Clear` now needs an on-disk marker: if both credential files were absent and
  both writes failed, the command reported success and the one-time legacy
  import could resurrect the credentials on the next load.
- Docs: PLAN records the five-minute usage-event heartbeat, the per-half cache
  rule and the App settings section; SPEC §16.3's quota parsing matches the
  current guards.
- The command-ACL gate now fails on an over-grant too — a command granted to a
  window whose page never calls it — not only on a missing grant.
- Docs and scripts: `SECURITY.md` describes the per-window app-command ACL that
  actually ships, `CONTRIBUTING.md` no longer calls `--test-app-update` the only
  network flag, the README host list includes the Kimi Code changelog host, the
  review pack carries `SECURITY.md`, `NOTICE` and the two range fixtures, and
  the release zip's non-git fallback excludes `REVIEW-PACK.md`. The usage
  hint's red `no-user-token` is recorded in PLAN §3.5 / AGENTS as the deliberate
  exception to "red = failure only" (owner decision, REVIEW-REPORT H1).

### 中文

- **修复**：保存设置后的 2 s 首刷可能被一次在途刷新覆盖——那次刷新用已被替换的周期重排了
  新循环。现在每个 provider 的 schedule 带代际号，restart 之前的 retime 会被丢弃（SPEC 16.5）；
  轮询循环发现已有抓取在途时保持短 tick，不会吞掉那次抓取失败后的 30 s 重试。
- **修复**：DeepSeek 余额块保留 last-good 数字时，若本轮抓取失败，状态行仍显示 `Available`。
  现在状态行报当前错误（`Rate limited`、`Key invalid` 等），数字照常保留（PLAN §5.2）。
- **修复**：`Clear` 写盘失败时，失败说明会被它自己的事件触发的状态刷新抹掉，用户看不到
  凭据为何还在。
- **修复**：Kimi 的 single-flight 闸门只罩住 fetch，没罩住 last-good 写入；现在与 DeepSeek
  一样覆盖整个刷新（PLAN §5.3）。
- **修复**：Kimi 用量扫描被取消（或 debug 构建里 panic；release 配置为 abort）时会被替换成
  全零快照；现在保留上期数字，并只记一次日志。
- **修复**：5 小时窗口描述符只按整数读 `duration`，字符串型 `"300"` 会让卡片消失；现在与
  报文其余数字一样走 number-or-string 读取。
- **修复**：被命名的 5 小时条目若 `detail` 读不出数字，不再借用 `limits[0]`——否则周窗口
  会被画成 5 小时。
- **修复**：手工粘贴保存若与 `Clear` 在检查与写入之间交错，写完后会再读一次代际并擦掉刚写入
  的值，命令报 `cleared`。
- **修复**：`Clear` 的成功与否改看「读取路径还有没有值」，而不是共享文件那次写入是否成功；
  共享文件不存在、私有副本已清空也算已清除。
- **修复**：Kimi 用量索引只存最后几个日志字节的摘要，不存原始字节（schema v4，升级后会重建
  一次索引），兑现 `SECURITY.md` 的「不含消息内容」。
- **修复**：200 报文里被识别的键类型不对或没有可读数字（`{"limits":"oops"}`、
  `{"limits":[1]}`、`{"limits":[{"detail":{}}]}`、`{"usage":{}}`）会被当成空账号并覆盖
  last-good 数字；现在按 `parse-error` 处理。
- **修复**：DeepSeek 失败时若 usage 半边从 last-good 回填，不再写 `deepseek-cache.json`：
  冷启动会清掉错误字段，把昨天的 `today` 盖上新的时间戳（PLAN §5.2：today 宁可缺，
  不可假）；回填的余额没有按日口径，仍可缓存。
- **新增**：DeepSeek 全零月份现在会对照原始报文检查——month 聚合全为 0（today 不参与
  判定，`days[]` 也不算证据）、但原始 `total` 行仍有非 `REQUEST` 正数时，面板提示
  「响应格式可能已变化」，并指向设置窗的版本检查，而不是画成一个安静的月份；
  `webview.log` 每个进程只记一行（PLAN §6.4 第 4 层）。
- **修复**：`today` 的 range 文档若答在 month URL 上，会在记住 base 之前被拒——两个端点
  共用 `data.biz_data` 信封，接受它会把它解析成全零月份、写入缓存并钉住那个 base
  （PLAN §5.2 的逐文档规则）。
- **修复**：自己那半是 `no-api-key` / `no-user-token` 时，不再从 last-good 回填——旧余额
  不会再挂在「Not configured」下面。
- **修复**：命名 5 小时条目的 `detail` 是空对象时不再画出 0% 卡片；`window: {}` 也不再
  算作可用内容。
- **修复**：`Clear` 现在检查两份可读副本；另一构建仍在读的 pre-split 私有文件不会让
  「已清除」成为假话。
- **修复**：Kimi 用量事件每 5 分钟也发一次心跳，健康但空闲的扫描不会让面板的
  「scanned」时间戳冻结。
- **文档**：闸门注释改为 `None`（不再是 last-good）、polling 文档与测试消息、PLAN 的
  索引行改为摘要（schema v4）。
- **修复**：只有登录 token 的 DeepSeek 账号（usage 实时、余额 `no-api-key`）表头仍报
  `Not configured`；现在只有两半同时是配置态才报，任一半实时则保持 `Updated HH:MM`。
- **修复**：`Clear` 失败但 pre-split 私有副本仍有值时，状态先读空的共享副本导致失败提示
  被刷掉；`credential_status` 新增 `privateCopyHoldsValues`，设置窗据此保留提示。
- **修复**：内容守卫要求有限数字与可用钱包——`{"usage":{"used":"NaN"}}`、
  `{"booster_wallet":{}}` 现在按失败处理。
- **修复**：格式漂移提示改为独立一行，实时的 `today` 行不再被盖掉；只替换空的月份列表
  （PLAN §6.4 第 4 层）。
- **修复**：存在但为空的 `wire.jsonl` 现在保留索引状态；此前 prune 会丢弃零长度条目，
  导致每隔一个 tick 重写索引。
- **文档**：闸门文案改为 `None`（忙）而非 last-good；CONTRIBUTING 补上 `build --locked`
  并把「四条门禁」改为「门禁」；SPEC 的 fallback 菜单 id 修正。
- **修复**：可读的 5 小时卡不再把无数字的 `usage` 对象画成自信的 0% 周卡——没有控制台
  自己的 ratio 时，周卡需要可读的 `limit` 加 `used` 或 `remaining`；同一判定也用于
  5 小时 `detail`。
- **修复**：`window: {}` 不再算描述符；空的 window 对象不会再把可读的 5 小时卡挡在
  `limits[0]` 回退之外。
- **文档**：继承的 SPEC 不再声称纯文档 push 跳过 CI；ACL 注释不再声称 `close_login`
  由 `menu_action` 派发；生成的 all-windows demo 补上了新的漂移提示行。
- **修复**：`Clear` 现在要求磁盘上留有标记文件——如果两份凭证文件本来都不存在、两次写入
  又都失败，命令会报失败，而不是让一次性 legacy import 在下次 load 时把凭证复活。
- **文档**：PLAN 补上 5 分钟用量事件心跳、按半边的缓存规则与 App 设置分区；SPEC §16.3
  的配额解析改为与当前守卫一致。
- **修复**：命令 ACL gate 现在对「过度授权」同样失败——页面从不调用的命令被授予某个窗口
  也算缺口，不再只查漏授。
- **文档与脚本**：`SECURITY.md` 改为描述实际生效的 per-window 命令 ACL；`CONTRIBUTING.md`
  不再称 `--test-app-update` 是唯一联网参数；README 的访问域名清单补上 Kimi Code changelog
  host；review pack 带上 `SECURITY.md`、`NOTICE` 与两个 range fixture；release zip 的非 git
  兜底排除 `REVIEW-PACK.md`。用量行 `no-user-token` 的红色已在 PLAN §3.5 / AGENTS 记录为
  "red = failure only" 的既定例外（owner 决定，REVIEW-REPORT H1）。

## [1.0.6] — 2026-12-03

### Fixed

- The panel header could say a neutral `Not configured` while the tray reported
  `(fetch failed)` for the same payload: a missing API key was examined before an
  expired usage token, so the error the user could actually fix stayed hidden. A
  real failure now outranks the configuration states.
- The first DeepSeek / Kimi-usage snapshot could overwrite a newer event that
  landed while its IPC round trip was in flight; both now follow the `*Live` rule
  the quota and update snapshots already used.
- `Clear` left `deepseek-cache.json` on disk, so a restart painted the removed
  account's balance for the two seconds before the first fetch landed. The cache
  is deleted together with the credentials.
- The five-hour card could be drawn from `limits[0]` when the payload named its
  windows but none of them was the five-hour one — that drew the weekly window
  under the five-hour heading. A window descriptor decides now, and a redefined
  set yields no five-hour card instead of a guess.
- `999,950` tokens formatted as `1000K`; it reads `1M` now (both are the same
  number, only one is a number people parse).
- The command-ACL gate's regex stopped at the first `>` of a generic argument, so
  `invoke<Array<X>>('cmd')` was invisible to it and the gate could stay green with
  an ungranted command in the page. It parses nested generics now, fails on a
  call it cannot reduce to a literal, and runs its own cases on every pass.
- The Kimi usage scan no longer writes a heartbeat line to `webview.log` every
  minute, nor rewrites its ~100 KB index when nothing changed. Sixty lines an
  hour pushed the WebView2 diagnostics the log exists for out of its 256 KB
  window within about a day; a steady account now logs only when a number moves.
- The Kimi usage index moved from the shared account directory to this app's own
  config directory. The two Quota Tray builds version that file differently — the
  Slint shell writes `v: 1`, has no `tail` field and never checks the version it
  reads — so a shared file made each build discard or mis-resume the other's
  cursor. The numbers are derived from the same session logs either way; only the
  incremental cursor is now per app. The cost is one full rescan (~1 s) on the
  first launch after upgrading.
- A credential change could be swallowed by a fetch that was already running: the
  refresh after saving a credential, `Clear` or a completed sign-in went through
  the single-flight gate's "return last-good" path, so the pane kept
  `Usage token not configured` after a sign-in for up to a whole period (there is
  no 30 s retry — "not configured" is not a failure), and the cleared account's
  numbers came back under a fresh timestamp. Those three paths now wait for the
  in-flight fetch instead of skipping it.
- DeepSeek's `today` figure was read from the month endpoint's `days[]` rows,
  which the platform buckets by **UTC** date. At UTC+8 that printed
  `today ¥0.00` every night until 08:00 and the previous UTC day's usage
  afterwards — the local day is split across two rows and neither one is
  "today". Today now asks the console's own range endpoint
  (`/usage/by_api_key/{amount,cost}?start&end&tz`) for the local midnight
  window, exactly what the console's "today" tab sends; the month endpoint and
  its arithmetic are unchanged. A day the range pair cannot answer now fails
  the usage fetch (last-good numbers plus `Fetch failed`) instead of drawing
  ¥0.00. Checked against the live console: the endpoint's ¥2.84 / 295 calls /
  68,711,520 tokens were the page's own numbers, digit for digit.
- Upgrading the Kimi Code CLI could leave the `Kimi Code CLI` row and its
  `Update` badge on the old version for up to six hours: the six-hour cache held
  the whole status, `local_version` included, so only a restart re-ran `kimi
  --version`. Only the published latest version is cached now; the local probe
  runs on every check.
- The Kimi usage index's atomic write built its temp file in the shared account
  directory and renamed it into the config directory. Those are one volume in a
  default install, so it normally worked — but with `%APPDATA%` unset
  `config_dir()` falls back to the exe's folder while `shared_dir()` stays under
  `%USERPROFILE%`, and a copy running from another drive then hit a rename that
  failed with its error swallowed. The index never landed, so the panel fell to
  zero on every other tick and re-walked the whole session tree on the tick after
  — the numbers blinked between 0 and the real ones every two minutes, while the
  scan still called itself incremental. A failed rename also left a `.tmp-<pid>`
  in the shared folder for good. Settings, credentials, the endpoint/model
  caches, the DeepSeek cache and this index now share one atomic writer, which
  keeps its temp beside the target and deletes it on both failure paths.
- `Clear` deleted `deepseek-cache.json`, but a fetch already in flight still held
  the credential that had just been removed and wrote the old numbers back on
  its way out, under a fresh timestamp: the next launch painted the cleared
  account for the two seconds before the first fetch landed. The write now asks
  whether a credential exists at the moment it lands, not whether the fetch that
  produced the numbers had one — and the read asks the same question, so a cache
  whose delete failed cannot be repainted for an account that is gone.

### 中文

- **修复**：同一份报文下，面板表头可能显示中性的 `Not configured`，而托盘显示 `(fetch failed)`
  ——旧的判断先看「没有 API Key」，把已经过期的 usage token 盖掉了，而后者才是用户能修的那一个。
  现在真故障优先于「未配置」。
- **修复**：DeepSeek / Kimi 用量的第一份快照可能覆盖掉在往返期间到达的更新事件；两者现在都按
  quota/update 已有的 `*Live` 规则处理。
- **修复**：`Clear` 没有删除 `deepseek-cache.json`，重启后会先画出已清除账号的余额约两秒。
  现在清凭证时一并删除缓存。
- **修复**：报文带了窗口描述符但不是 5 小时窗口时，5 小时卡仍会退回 `limits[0]`——等于把周窗口
  画成 5 小时。现在由描述符决定；一组重新定义过的窗口得到空卡，而不是猜测。
- **修复**：`999,950` 个 token 会显示成 `1000K`，现在是 `1M`。
- **修复**：命令 ACL gate 的正则在泛型参数的第一个 `>` 处截断，`invoke<Array<X>>('cmd')` 对它
  完全不可见，可能带着未授权的命令保持「绿」。现在能解析嵌套泛型，读不出字面量就报错，并把
  自测用例带进每次运行。
- **修复**：Kimi 用量扫描不再每分钟往 `webview.log` 写一行心跳，也不再在什么都没变时重写约
  100 KB 的索引。每小时 60 行会把 256 KB 日志窗口里真正要看的 WebView2 诊断记录冲掉；现在
  账号安静时就不写日志。
- **修复**：Kimi 用量索引从共享账号目录移到本应用自己的 config 目录。两个 Quota Tray 构建
  对这个文件的 schema 版本不同——Slint 版写 `v: 1`、没有 `tail` 字段、读取时也不校验版本——
  共享只会让双方互相丢弃或误续游标。数字本来就由同一批会话日志算出；现在只有增量游标是各自
  私有的。代价是升级后首次启动多一次全量扫描（约 1 s）。
- **修复**：凭证变更触发的刷新可能被已经在跑的抓取吞掉——保存、`Clear` 或登录成功后的那次刷新
  撞上单飞闸门时走了「直接返回 last-good」的分支，于是登录后面板最长一个周期仍显示
  `Usage token not configured`（「未配置」不算 failure，没有 30 s 快重试），Clear 后旧账号的
  数字还会带着新时间戳回来。这三条路径现在会等那次在跑的抓取，而不是把自己丢掉。
- **修复**：DeepSeek 的 `today` 原先取自月接口的 `days[]`，而平台按 **UTC 日期**分桶——
  UTC+8 下每晚 00:00–08:00 都显示 `today ¥0.00`，08:00 之后显示的是前一个 UTC 天的用量
  （本地一天被切成两行，没有一行是「今天」）。现在 today 走控制台自己「今天」页签的 range
  接口（`/usage/by_api_key/{amount,cost}?start&end&tz`），按本地 00:00 开窗；月接口与它的
  计算口径不变。range 取不到的那一天，现在整条用量报 `Fetch failed`（保留上次数字），不再画
  一个 ¥0.00。已与控制台对账：接口算出的 ¥2.84 / 295 次 / 68,711,520 tokens 与页面显示逐位一致。
- **修复**：升级 Kimi Code CLI 后，`Kimi Code CLI` 行与 `Update` badge 可能继续显示旧版本、
  最长六小时——6 h 缓存把整个状态（含 `local_version`）一起存了，只有重启才会重新执行
  `kimi --version`。现在只缓存网络侧的 latest，local 每次检查都重新探测。
- **修复**：Kimi 用量索引的原子写把临时文件建在共享账号目录，却 rename 到 config 目录。默认安装里
  这两处同卷，所以通常能用；但 `%APPDATA%` 未设置时 `config_dir()` 回退到 exe 所在目录、
  `shared_dir()` 仍在 `%USERPROFILE%` 下，程序放在另一个盘上就会撞上必然失败的 rename，而错误被
  吞掉。索引于是永远不落盘：奇数 tick 的 `scan_known` 从空索引开始，面板掉到 0；偶数 tick 的全量
  扫描再把它补回真值——数字每两分钟在 0 与真实值之间跳，而那个全量扫描同时还在走整棵会话树，
  却仍自称增量。rename 失败时共享目录还会永久留下一个 `.tmp-<pid>`。现在设置、凭证、端点/模型
  缓存、DeepSeek 缓存与这个索引共用一个原子写，临时文件就在目标旁边，两条失败路径都会删掉它。
- **修复**：`Clear` 会删掉 `deepseek-cache.json`，但已经在跑的抓取仍握着刚被删除的那份凭证，
  返回时把旧账号的数字写了回去，还带着新时间戳——重启后面板会先画已清除账号的余额约两秒。
  现在缓存写入问的是「落盘这一刻还有没有凭证」，而不是「抓取时有没有」；读取也问同一个问题，
  所以删除失败的那份缓存不会被重新画给一个已经不存在的账号。

## [1.0.5] — 2026-11-29

### Added

- The settings sheet has an `App` section: the version this build was compiled
  from, plus a check against the latest published GitHub release. When a newer
  tag exists the row reads `1.0.4 → 1.0.5` and **Open release page** goes
  straight to it, where the portable exe sits. It is a check only — nothing is
  downloaded, nothing is replaced, and nothing about the user leaves the
  machine. Command line: `--test-app-update`.

### Changed

- The settings sheet's `Save settings` button now sits in a fixed footer instead
  of at the end of the scrolling content. Adding the `App` section pushed the
  sheet to 756px, and on a short work area (752px here, so a 677px window) the
  button started below the fold — the sheet had only ~19px of headroom, so no
  amount of tightening would have fixed it. The card is now title bar / scrolling
  pane / footer, and only the middle scrolls; the height the window receives
  includes the footer.

### Fixed

- A `ProcessFailedKind()` read failure fell through to "log only" and never
  marked the window dead, so a real crash was treated as a known-benign process
  exit and the dead shell was shown again. It now classifies as a renderer
  failure: reload, then rebuild on a repeat.
- A renderer reload that failed left the window's `dead` mark cleared — the mark
  was dropped when the reload was *scheduled*, not when it succeeded, and the
  `reload()` error was thrown away. WebView2 does not re-report a reload that
  failed, so the blank shell stayed showable for the rest of the session. The
  mark is now cleared only on a successful reload, and a failed one escalates to
  a rebuild.
- The settings sheet could call a version check "Up to date." when no check had
  run at all: the single-flight gate answers with the cached value, and "not
  checked yet" was indistinguishable from "nothing newer". It no longer reports
  a verdict until there is one.
- A **failed** self-update check kept the previous success's timestamp, so the
  sheet served `Check failed` from cache for six hours without retrying.
- A forced check answered with the `checked: false` placeholder when another
  check was in flight, and the 30 s floor also blocked the retry the sheet
  itself invites. A forced check now waits for the in-flight one, reuses an
  answer that landed while it waited (so a click costs at most one request), and
  only the background check obeys the floor.
- A DeepSeek usage response without the `data.biz_data` envelope parsed as an
  all-zero month, which overwrote the last-good cache and pinned the endpoint
  that produced it. It is now a parse failure: the last-good numbers stay and
  the poll retries.
- A remembered DeepSeek endpoint was abandoned only on 404/410, so one stale
  base answering 401/403/429/5xx blocked the healthy candidates for good (the
  pane read "token expired" for a token the platform accepted). Every failure
  now moves on to the next base; only a walk with no success reports one.
- The refresh interval is snapped to one of the four offered values (1/5/10/30)
  on load and on save instead of being clamped to 1-30: a hand-edited `2` used
  to poll every two minutes while the sheet displayed 5.
- A failed `SystemParametersInfoW` left the work area zeroed, which sized every
  window to a few pixels and parked it off-screen — a tray icon with no window.
  It now falls back to the full screen.

- The background copy that mirrors a pre-split credential file into the shared
  directory could resurrect the values a `Clear` had just removed. The copy is
  now serialised against Clear and refuses to write an emptied file back.
- A field whose DPAPI blob would not open read as "Not configured" instead of
  "Unreadable — re-enter" whenever the *other* field still decrypted; the status
  is per field now.
- A credential Windows DPAPI refused was silently stored in plaintext and
  reported as saved. The save now fails instead, which the sheet already shows
  as "could not write the credential".
- A finite-but-absurd money value (`1e300`) saturated to ¥92,233,720,368.55;
  out-of-range amounts read as missing.
- The Kimi cache block double-counted a session log that was rewritten in place
  to a *larger* size — the tail was read twice and the new prefix never, and the
  inflated numbers were persisted. The scan now fingerprints the resume point and
  re-scans from zero when it moved.
- A seconds-precision `time` in a session log landed the records in 1970, where
  the index prune dropped them for good: the cache block went empty with no hint.
  Ten-digit stamps are read as seconds.

- The CLI row in the Kimi pane is a real button now: it opened the release page
  on click but could not be reached by keyboard, while every other action in the
  panel could.
- "Not configured" was painted red in the DeepSeek pane while the header showed
  the same state neutrally; both are neutral now (red is for failures).
- The settings sheet could disable its own "Check for updates" button while a
  background check was running — and invite a click ("click … to retry") on the
  control it had just disabled. A superseded answer can no longer overwrite a
  newer one.
- A skills scan failure left the previous rows on screen under "Failed to load
  skills", and a double click on Refresh ran two scans at once. The list is
  cleared on failure and the button is disabled while a scan runs.
- A show request that arrived while a window was being rebuilt was dropped, so a
  tray click during a recovery round did nothing. The round now clears only the
  requests it actually served.
- The tray menu was clamped against the primary monitor's work area even when the
  cursor was on another screen, which dragged it back to the primary's edge.

- The DeepSeek capture channel no longer trusts the page unconditionally: the
  sender checks the document's own origin (a third-party frame could call it)
  and every capture carries a per-window nonce that the injected hook holds and
  the page cannot read.
- The app's own commands are declared in a permission (`app-default`) and
  granted to the four windows. Behaviour is unchanged — this is the first half of
  splitting the command surface per window.

- The Kimi cache block now shows when the local scan ran (`3,169 requests ·
  scanned 14:52`, `M/D ` when it was an earlier day). It was the one block on the
  panel that could go stale without saying so.
- The Kimi Code CLI version check is cached for six hours. It ran `kimi
  --version`, fetched a third-party changelog and fell back to the GitHub API on
  every launch and every manual Refresh; a failure is still not cached, so the
  next refresh retries.
- The 5-hour card is chosen by the payload's window descriptor when one is
  present, instead of always `limits[0]`: a reorder would have swapped the
  5-hour and weekly cards.
- The command surface is split per window. `quit_app` is reachable from the panel
  only; the settings sheet, the skills list and the tray menu each get just what
  their page calls. A missing grant is a silent rejection in the webview, so
  `scripts/check_command_acl.py` cross-checks the permissions, the capabilities
  and every `invoke()` in each page — locally and in CI.
- The Kimi usage index wrote schema `v: 3` while the reader still accepted only
  `v: 1`, so every load discarded the file it had just written: `scan_known`
  reported an all-zero window every other minute and the "incremental" path
  re-read every session log. Reader and writer now share one `INDEX_V`.
- A `Class::Missing` recovery event rebuilt its window without re-checking it: a
  shell healed by a reload while the event waited in the queue was destroyed and
  rebuilt again, spending one of the three slots a crash storm is allowed and
  delaying the show the user asked for. The event now shows a healthy window.
- **Check for updates** could not actually re-ask: the 30 s floor applied to
  `force: true` too, a forced call that met an in-flight check returned the
  `checked: false` placeholder, and a background call could invalidate the
  click's answer. Forced checks now wait for the gate and really ask, and the
  answer is pushed to an open sheet as `app-update-status`.
- `release.yml` claimed to mirror `gates.sh` but skipped the contrast and
  command-ACL checks — the two gates a tag push cannot get from `ci.yml`. Both
  run before the build now.
- A half-configured environment (only `DEEPSEEK_API_KEY`, or one env value plus
  one from the file) was reported as `source: file`/`none`, so the sheet dropped
  its "Clear does not remove them" line and `--test-deepseek --verbose` claimed
  no environment value was in use.
- A usage 2xx with a valid envelope but no `data.biz_data` was remembered as the
  working base before `parse_usage` rejected it, pinning a base that fails every
  poll. The shape is checked before the base is saved.
- `/models` was refetched on a 24 h/1 h timer; one attempt per process is the
  rule (a rename reaches the panel on the next launch). Restored, and the
  always-true "unknown id" trigger went with it.
- A live `booster_wallet` with neither `isEnabled` nor `status` (a third rename)
  was rendered as activated, printing the monthly-limit estimate as money. The
  snake_case key is fail-closed; the documented camelCase shape is unchanged.
- The settings sheet registered its listeners with `Promise.all`, so one
  rejection left every control unwired. It uses `allSettled`, like the panel.
- DeepSeek usage amounts were always printed in `¥` while the balance honoured
  `currency`; a USD account now sees `$` in both.
- A tray icon that failed to build aborted the process (`setup`'s `?` plus
  `panic = "abort"`); it now retries every 5 s and logs once.
- The command-ACL script was blind to a capability for the sign-in window, any
  `remote` block, and aliased `invoke` imports. All three fail the check now.
- Smaller: theme values are normalised on load and save like the tab and the
  interval; `parse_semver` rejects a fourth segment; the CLI's GitHub fallback
  no longer truncates `v2.9.0-rc1` to `2.9.0` (while still accepting the scoped
  `@moonshot-ai/kimi-code@0.31.1` tag); a failed skills scan is reported
  instead of cached as an empty list; a `get_state` snapshot can no longer
  overwrite a newer `quota-updated`/`update-status`; a Refresh clicked during a
  scan runs afterwards; an empty credential form is neutral, not red; the Kimi
  pane's last row keeps its 10px; the CSP names the IPC origin; a learned usage
  base is sanitised before it reaches `webview.log`; and `gates.sh` runs
  `--locked` like CI.
- The second review round's fixes: `show_healed` now consumes its `pending_show`
  record (a later round could re-show a window nobody asked for); both providers
  refill last-good values only on a real fetch failure (an unconfigured provider
  no longer keeps stale numbers on screen, and the usage-error line is reachable
  again); the remembered DeepSeek usage base is re-validated against the platform
  host before a token is sent to it; the live wallet's gate is read by value (a
  null or string gate is not "activated"); a failed `Clear` reports failure
  instead of "cleared"; a permanently failing tray build exits after a minute so
  it cannot leave an invisible process holding the single-instance mutex; the
  command-ACL check understands every capability shape, `webviews`, inline
  capabilities and glob labels; the CLI tag parser keeps the scoped
  `@moonshot-ai/kimi-code@0.31.1` form; and the changelog heading parser no
  longer truncates a pre-release heading into a stable version.

### 中文

- **新增**：设置窗多了 `App` 分区——当前构建的版本号，以及与 GitHub 最新已发布 Release 的比对。
  有新版本时那一行显示 `1.0.4 → 1.0.5`，**Open release page** 直接打开该 Release（便携 exe 就在
  那里）。这里**只检查，不下载也不替换**，也不把任何与用户相关的信息发出去。命令行自检：
  `--test-app-update`。
- **变更**：设置窗的 `Save settings` 从滚动内容末尾移到固定底栏。加了 `App` 分区后抽屉内容是
  756 px，在矮工作区（本机 752 px，即 677 px 窗口）上按钮直接落到折叠线以下——收起态本来只剩约
  19 px 余量，再怎么压缩也装不下，所以改结构：卡片变成 标题栏 / 滚动区 / 底栏，只有中间滚，
  上报给窗口的高度把底栏也算进去。
- **修复**：WebView2 recovery 的两处白屏路径：
  - `ProcessFailedKind()` 读失败落到「只记日志」且不标 dead，真崩被当成已知良性进程退出，
    死壳照样再显示。现在归类为渲染进程失败：先重载，重复失败再重建。
  - 渲染进程重载失败时，窗口的 `dead` 标记却已经被清掉——它是在**安排重载**时清的，不是在重载
    成功时清的，而 `reload()` 的错误被直接丢掉。WebView2 不会重报一次失败的重载，于是那个白壳
    到会话结束都能被 show 出来。现在只有重载成功才清标记，失败则立即升级为重建。

- **修复**（自更新检查）：① 一次都没查过的状态被渲染成「Up to date.」——闸门被占用时返回的是缓存，
  而「没查过」和「没有更新」在载荷里长得一样；现在没有答案就不给结论。② **失败**的检查保留着上一次
  成功的时间戳，于是「Check failed」会被缓存供应六小时、不再重试。③ 强制检查在另一轮检查进行中
  会返回 `checked: false` 占位，30 秒地板连界面自己邀请的重试也挡住；现在强制检查等待在途检查，
  等待期间已有答案就直接复用（一次点击最多一个请求），地板只约束后台调用。
- **修复**（DeepSeek 数据层）：④ 没有 `data.biz_data` 信封的 200 会被解析成全零月份，覆盖 last-good
  并把产出它的端点记成首选；现在是解析失败。⑤ 记住的端点原来只在 404/410 才放弃，一个返回
  401/403/429/5xx 的旧 base 能永久挡住健康候选（面板显示「token 过期」，而平台其实接受这个 token）
  ——现在任何失败都继续走下一个 base，只有全都不通才报错。
- **修复**（运行时）：⑥ 刷新间隔在读取和保存时都归一到 1/5/10/30（原来只是 clamp 1–30，手改出来的
  `2` 会按两分钟轮询，而设置窗显示 5）。⑦ `SystemParametersInfoW` 失败时工作区是零，所有窗口会被算成
  几十像素并摆到屏幕外（只剩托盘图标）；现在回退到整屏。

- **修复**（DeepSeek 凭证）：① 后台把旧凭证文件镜像到共享目录时，可能把刚被 `Clear` 清掉的值写
  回去；现在这次拷贝与 Clear 互斥，且拒绝把空文件写回。② 一个字段解不开、另一个还能解开时，它被
  显示成「Not configured」而不是「Unreadable — re-enter」；现在是逐字段判断。③ DPAPI 失败时凭证
  会被**明文**落盘却报告成功；现在写入失败（界面已有的「could not write the credential」）。
  ④ 金额 `1e300` 会饱和成 ¥92,233,720,368.55；越界一律按缺失处理。
- **修复**（Kimi 本机统计）：⑤ 会话日志被就地重写成**更大**的文件时，尾巴被重复计入、新前缀一次
  都没算，而且这个错误会写进索引；现在用「续读点前的指纹」判定，位置变了就从零重扫。
  ⑥ 秒级 `time` 会被归到 1970 并被索引剪掉，缓存块直接空掉；现在 10 位时间戳按秒处理。

- **修复**（前端）：① Kimi 面板的 CLI 行改成真正的 `<button>`——它点了会开 Release 页，却只能
  用鼠标，而面板里其它操作都能用键盘。② DeepSeek 面板的「Not configured」原来画成红字，和表头的
  中性处理自相矛盾；现在两处都是中性（红只给失败）。③ 设置窗在后台检查进行时会把「Check for
  updates」按钮禁掉，而文案还在邀请你点它；同时一个过期的回答可能覆盖更新的回答。④ skills 扫描
  失败时旧列表仍留在「Failed to load skills」下面，连点 Refresh 还会并发两次扫描。
- **修复**（recovery）：⑤ 窗口重建期间到达的 show 请求被丢掉（托盘点一下没反应）；现在只有本轮
  真正服务过的请求才会从 `pending_show` 清掉。
- **修复**（托盘）：⑥ 光标在副屏时，菜单仍按主屏工作区夹取，会被拽回主屏边缘；现在按光标所在
  显示器的工作区定位。

- **修复**（安全）：DeepSeek 捕获通道不再无条件信任页面——发送函数自己校验文档 origin（此前
  页面里任何 frame 都能直接调用它），并且每次捕获都必须带上宿主注入的 per-window nonce；nonce 只
  存在于 hook 的闭包里，页面读不到，自己导航到该 scheme 的 frame 也伪造不出来。
- **变更**：应用自己的命令现在声明在一个权限里（`app-default`），授予四个窗口。行为不变，这是
  「按窗口收窄命令面」的第一步。

- **新增**：Kimi 缓存块现在会写清本机扫描时间（`3,169 requests · scanned 14:52`，非当天
  时前缀 `M/D `）——面板上唯一一个会静默变旧却不说的地方。
- **变更**：Kimi Code CLI 的版本检查加了 6 小时缓存（原来每次启动、每次手动刷新都会跑
  `kimi --version` + 拉第三方 changelog + 可能回落到 GitHub API；失败仍然不缓存，下次重试）。
- **修复**：5 小时卡在有 `window` 描述符时按描述符选，不再永远取 `limits[0]`——数组一重排就会
  把 5 小时和周窗口对调。
- **变更**：命令面按窗口拆开。`quit_app` 只有面板能调；设置窗、skills 窗、托盘菜单各自只拿到
  本页真正用到的命令。授权缺失是 webview 里的静默 reject，所以新增
  `scripts/check_command_acl.py` 交叉校验权限、capability 与每页的 `invoke()`，本地与 CI 都跑。

- **修复**（本轮 review，Critical）：Kimi 用量索引的写端升到 `v: 3`，读端仍只认 `v: 1`——每次
  加载都把自己刚写的索引丢掉。结果 `scan_known` 每两分钟报一次全零、Kimi 缓存块每分钟消失一次，
  所谓「增量」变成每两分钟全量重扫。读写现在共用一个 `INDEX_V`，并补了 round-trip 测试。
- **修复**（recovery）：`Class::Missing` 事件不再无条件重建——窗口可能在事件排队期间已被 reload
  救活；现在出手前复查存活，健康的窗直接 show，不再白白消耗「30 秒 3 次」的重建配额。
- **修复**（自更新检查）：点 Check for updates 现在真的会重新问——30 秒地板只约束后台调用；
  force 撞上进行中的检查会等这一轮，不再返回 `checked: false` 占位；后台调用也不能再把点击的
  答案顶掉。检查完成会发 `app-update-status`，开着的设置窗自己更新。
- **修复**（发布链路）：`release.yml` 补回 contrast 与 command-ACL 两道门禁——tag push 不触发
  `ci.yml`，这两项此前在发版前完全没跑。
- **修复**（DeepSeek 凭证）：只设半个环境变量（或 env + 文件各一半）时，`source` 不再报成
  `file`/`none`；设置窗「Clear 不会移除环境变量」那行恢复显示，`--test-deepseek --verbose`
  也不再谎报。
- **修复**（DeepSeek 数据）：没有 `data.biz_data` 的 2xx 不再被记为可用 base（此前会钉死坏端点、
  每次轮询都 parse-error）；`/models` 回到「每次启动最多一次」，去掉 24h/1h 定时重抓；钱包的
  snake_case 形态缺两个 gate 字段时按未开通处理。
- **修复**（前端/运行时）：设置窗的 listen 改 `allSettled`（一个失败不再让整窗控件失效）；USD
  账号的用量金额也显示 `$`；托盘创建失败改为 5 秒重试而不是 abort；`get_state` 快照不再覆盖
  更新的事件；扫描中点的 Refresh 会在扫描结束后补跑；空输入改中性色；Kimi 页最后一行恢复 10px。
- **修复**（护栏/周边）：ACL 脚本现在对「给 login 窗的 capability」「任何 remote 块」「别名
  invoke」直接失败；`Theme` 与 tab/interval 一样归一化；`parse_semver` 拒绝四段版本；CLI 的
  GitHub 兜底不再把 `v2.9.0-rc1` 当成 `2.9.0`；skills 扫描失败返回失败而不是缓存空列表；学到的
  usage base 进日志前先清洗；CSP 补 `connect-src ipc: http://ipc.localhost`；`gates.sh` 与 CI
  一样用 `--locked`。

- **修复**（第二轮复审）：`show_healed` 现在消费 `pending_show`（否则后续某一轮会重弹一个
  没人请求的窗口）；两个 provider 的 last-good 回填都只在真实抓取失败时发生（未配置不再留着
  旧数字，「usage error」那行恢复可达）；记住的 DeepSeek usage base 在使用前重新校验 host
  （防止被改过的端点文件把 token 送到别处）；钱包的 gate 改成按值判（null/字符串不再算
  「已开通」）；`Clear` 写盘失败会报失败而不是「已清除」；托盘构建永久失败会在 60 秒后退出，
  不再留下一个隐形进程占着单实例 mutex；ACL 脚本能识别所有 capability 形态、`webviews`、
  内联 capability 与 glob 标签；CLI 的 tag 解析保留 `@moonshot-ai/kimi-code@0.31.1` 这种
  scoped 形态；changelog 标题解析不再把预发布标题截成稳定版。

## [1.0.4] — 2026-11-21

### Fixed

- Fetches are single-flight per provider. The poll loop, the tray's hover
  prefetch, the manual Refresh and the credential/sign-in refreshes could each
  start one, so two ran at once: the slower won the write, and the pane could
  settle on an older sample than the one it had already drawn. A success that
  started earlier could also overwrite a newer failure, leaving the status line
  claiming nothing had failed. A refresh that arrives while one is in flight now
  keeps the last-good result and returns; it does not queue, because the
  in-flight fetch lands with a newer sample anyway and a queue would starve the
  poll loop (the hover prefetch fires every 10 s while one DeepSeek fetch can
  take ~90 s).

### 中文

- **修复**：抓取按 provider 单飞。轮询循环、托盘悬停预取、手动刷新，以及凭证变更/登录成功后的
  刷新各自都会发起抓取，于是两次可能并发：慢的那次赢得写入，面板可能停在比已经画过的更旧的样本
  上；更早开始的成功还可能覆盖更晚的失败，状态行于是声称什么都没失败。抓取进行中到达的刷新现在
  直接返回 last-good，不排队——进行中的那次本来就会带回更新的样本，而排队会饿死轮询循环（悬停
  每 10 秒一次，而 DeepSeek 一次抓取最坏约 90 秒）。

## [1.0.3] — 2026-11-21

### Fixed

- The DeepSeek usage fetch now rejects the platform's HTTP 200 error envelope.
  A dead token answers `200 {"code":40003,…,"data":null}`; the fetch accepted it,
  `parse_usage` returned an all-zero month, and the cache overwrote the
  last-good numbers while the failing base was remembered. Every 2xx body now
  goes through `token_accepted` before the base is saved.
- Numbers: `get_i64` accepts a float or a decimal string (the documented numeric
  fallback), `used: null` falls through to `limit - remaining`, and the
  aggregation counters saturate instead of overflowing on hostile input.
- `settings.json` is written through a temp file + rename, so a crash cannot
  leave a truncated file that silently resets every setting.
- Clear bumps the login epoch and the clear generation **before** the credential
  file is wiped; a verification finishing in between can no longer write the
  token back. `credentials::save` returns whether the write landed, and both
  paths stop claiming a save that did not happen: the sign-in window says
  `verified, not saved`, the paste field `save-failed`.
- The hovered scrollbar thumb is legible now. `--ink-3` measured 2.11:1 light /
  2.34:1 dark against the paper, and that thumb is the only affordance telling
  you a pane scrolls (WCAG 1.4.11 asks for 3:1). It is 3.21:1 / 3.35:1, and
  `demo/check_contrast.py` reads the values out of `src/theme.css`, so the pair
  cannot drift from the gate again.
- A millisecond `expires_at` is divided by 1000 instead of being read as
  seconds. A millisecond stamp looked valid until the year 5138, so an expired
  Kimi token kept being sent and the pane said `Fetch failed` where it should
  say `Expired — sign in with the Kimi CLI`.
- The DeepSeek usage fetch no longer gives up on the first base that answers
  with the platform's error envelope: a remembered endpoint that went stale used
  to pin itself and fail every poll until the next sign-in. It walks the
  candidates the way verification does, and reports `token-expired` only when no
  base accepts the token.
- An out-of-range number reads as missing instead of saturating: a hostile
  `amountLeft` used to arrive as `i64::MAX` and render a ¥92bn wallet.
- The balance endpoint's reply is checked before it is believed. A 200 carrying
  the platform's error envelope (or a gateway page) used to parse as "¥0.00,
  unavailable": it overwrote the good numbers under a fresh timestamp and, since
  the manual paste field verifies a key with this same call, a refused key could
  be saved. Such a body is a `parse-error` now and the last-good numbers stay.
- The sign-in window's capture hook only accepts a token from
  `platform.deepseek.com`. The hook runs in every document that window loads,
  and an SSO or help page carries its own `Bearer` header — that token was being
  sent to DeepSeek for verification.
- A usage endpoint that answers 2xx with a body that is not JSON is no longer
  remembered as the endpoint. It used to be saved, fail to parse, and then be
  retried on every poll forever, with re-signing in unable to clear it.
- A Kimi reply whose keys nothing recognises is a failed fetch, not an empty
  account: it reported `--` on both cards and "Not activated" on Extra while the
  header claimed a fresh `Updated`, and it replaced the last-good numbers.
- Official model names refresh again. The `/models` guard was "once per
  process", set before the request, so one failure at startup — or the cache
  simply turning 24 h old in a long-running tray icon — froze the names for the
  rest of the session, which is the one path PLAN §6.1 relies on for a vendor
  rename to arrive without a release.
- An unconfigured provider reads as `Not configured` instead of `(fetch failed)`
  and no longer re-polls every 30 s: `no-token` / `no-api-key` / `no-user-token`
  are states the user fixes, not failures. The stamp also keeps `Updated HH:MM`
  while the balance is live and only the usage token is missing. A Kimi CLI
  token that has merely *expired* is still a failure — it leaves yesterday's
  percentages on screen, so it keeps the marker and the fast retry.
- Closing the settings sheet with Alt+F4 now runs the panel's collapse check,
  like the in-page X does. Before, the panel's blur had been suppressed while
  the sheet was open and no new one arrived, so an always-on-top panel stayed
  parked at the tray corner until the user clicked some other window.
- A panel-hide that never gets its acknowledgement no longer disables hiding for
  the rest of the session: the re-entry guard is released when the emit fails and
  by a watchdog, instead of latching on.
- The header stamp cannot flip to the incoming provider before its pane does: a
  quota event that lands inside the 200 ms switch used to print the new
  provider's timestamp over the old body. It is re-rendered at the cross-fade and
  again when the switch settles.
- A persisted DeepSeek tab is applied before the first height report, so the
  window is not briefly sized for the Kimi card on startup.
- A theme change that arrives during the `get_state` round trip is no longer
  overwritten by that (stale) snapshot; `theme_watch` only emits on change, so
  the window used to sit on the wrong theme until the OS flipped again.
- The skills list's hovered scrollbar thumb steps up to `--ink-3` like the panel
  and settings panes, instead of staying at `--hair` (≈1.35:1) on the app's
  longest scroll area.
- CI runs `demo/check_contrast.py`, so a token edit can no longer walk the
  contrast pairs back while every other gate stays green.

### 中文

- **修复**：DeepSeek usage 抓取现在会拒绝平台的 HTTP 200 错误信封。失效 token 返回
  `200 {"code":40003,…,"data":null}`，旧代码照单全收，`parse_usage` 得到「全零月份」，
  缓存覆盖 last-good 数字，还把失败的 base 记住。现在每个 2xx body 先过
  `token_accepted`，通过后才记住 base。
- **修复**：数字处理——`get_i64` 接受浮点或十进制字符串（文档承诺的 numeric
  fallback）；`used: null` 回退到 `limit - remaining`；聚合计数器改为饱和加法，恶意输入
  不再溢出。
- **修复**：`settings.json` 改为临时文件 + rename，崩溃不会留下截断文件、把所有设置
  静默重置为默认值。
- **修复**：Clear 先 bump 登录 epoch 与 clear 世代，再清凭证文件；期间完成的验证不会
  把 token 写回。`credentials::save` 返回是否真正写盘成功，两条路径都不再假装保存成功：
  登录窗显示 `verified, not saved`，手工粘贴显示 `save-failed`。
- **修复**：悬停时的滚动条拇指看得清了。`--ink-3` 在纸色上实测 2.11:1（浅）/
  2.34:1（深），而它正是「这一格能滚」的唯一提示（WCAG 1.4.11 要求 3:1）。现在
  3.21:1 / 3.35:1，且 `demo/check_contrast.py` 直接解析 `src/theme.css`，两边不会再
  各自漂移。
- **修复**：毫秒版 `expires_at` 先除 1000，不再被读成「有效到 5138 年」——过期 token
  会一直被拿去请求，面板显示 `Fetch failed` 而不是 `Expired — sign in with the Kimi
  CLI`。
- **修复**：DeepSeek usage 抓取不再在第一个返回错误信封的 base 上放弃：被记住的端点
  一旦失效，以前会把自己钉死、之后每次轮询都失败，直到用户重新登录。现在按校验路径
  同样的方式走完候选，只有没有任何 base 接受该 token 时才报 `token-expired`。
- **修复**：越界数字按「缺失」处理，不再饱和：恶意的 `amountLeft` 以前会变成
  `i64::MAX`，钱包显示成 922 亿。
- **修复**：余额响应先验形状再采信。带平台错误信封（或网关页面）的 200 以前会被解析成
  「¥0.00 不可用」：它用一个新时间戳覆盖掉好数字，而且手工粘贴框正是用这次调用校验
  API key，所以被平台拒绝的 key 也能存下来。现在这种 body 一律 `parse-error`，保留
  last-good 数字。
- **修复**：登录窗的捕获钩子只接受来自 `platform.deepseek.com` 的 token。钩子在这个窗口
  加载的每一个文档里都会运行，而 SSO / 帮助页自带 `Bearer` 头——那个 token 以前会被送去
  DeepSeek 做校验。
- **修复**：返回 2xx 但 body 不是 JSON 的 usage 端点不再被记成可用端点。以前它会被保存、
  解析失败，然后每次轮询都重试同一个端点，重新登录也救不回来。
- **修复**：Kimi 响应里没有任何一个已知键时算抓取失败，而不是空账户：以前两张卡显示
  `--`、Extra 显示「Not activated」，表头却写着新的 `Updated`，还把 last-good 数字换掉。
- **修复**：官方模型名恢复刷新。`/models` 的守卫是「每进程一次」且在请求前置位，所以启动时
  一次失败——或者托盘常驻超过 24 小时后缓存自然过期——都会把名字冻结到进程结束；而
  PLAN §6.1 承诺的正是「厂商改名 24 小时内到面板、不需要发版」。
- **修复**：未配置的 provider 显示 `Not configured` 而不是 `(fetch failed)`，也不再每 30 秒
  重轮询：`no-token` / `no-api-key` / `no-user-token` 是需要用户处理的状态，不是失败。余额
  正常、只缺 usage token 时，表头保持 `Updated HH:MM`。Kimi CLI 的 token **只是过期**仍算
  失败——它会把昨天的百分比留在屏上，所以保留失败标记与快重试。
- **修复**：用 Alt+F4 关闭设置窗现在也会跑面板的收起判定，和页面内的 X 一致。以前设置窗
  在时面板的失焦被抑制，关窗又不会产生新的 blur，于是一个 always-on-top 面板会一直停在
  托盘角，直到用户去点别的窗口。
- **修复**：一次没有等到确认的 `panel-hide` 不再让本场会话再也无法隐藏面板：发射失败时
  释放重入守卫，另有看门狗兜底。
- **修复**：表头不会在 pane 之前翻到新 provider：切换的 200 ms 里落地的额度事件，以前会在
  旧内容上打出新的时间戳。现在在交叉淡入处翻一次，切换收尾时再补一次。
- **修复**：持久化的 DeepSeek tab 在第一次高度上报之前就生效，启动时不会再被短暂量成
  Kimi 卡片的高度。
- **修复**：`get_state` 往返期间到达的主题变更不再被那份（可能过期的）快照覆盖；
  `theme_watch` 只在变化时发射，所以窗口以前会一直停在旧主题，直到系统再切一次。
- **修复**：skills 列表悬停时的滚动条拇指跟面板、设置窗一样抬到 `--ink-3`，不再停在
  `--hair`（约 1.35:1）——那是全应用最长的滚动区。
- **门禁**：CI 新增 `demo/check_contrast.py`，token 改动不能再悄悄把对比度退回去而其它门禁
  全绿。

## [1.0.2] — 2026-11-19

### Fixed

- "Verify before save" now actually verifies. The DeepSeek platform answers
  **HTTP 200** for a bad usage token and puts the failure in the body
  (`{"code":40003,"msg":"Authorization Failed (invalid token)","data":null}`), so
  the sign-in window and the manual paste field both accepted every candidate
  they were handed — a wrong or half-finished token replaced a working one, and
  `--test-login` printed `verify=ok` for any string longer than 20 characters.
  Verification reads the envelope now, and a base that rejects the candidate is
  skipped instead of ending the walk: a remembered dead endpoint could otherwise
  lock a valid token out. A candidate that fails *transiently* (`network-error`,
  `rate-limited`, `server-error`, a 5xx) is re-tried once before the window gives
  up — the page never resends a token it already reported, so a blip on the
  finished one used to cost a whole sign-in. A refused token is reported as
  `token-expired` even when the walk continues past it — unless the base it lands
  on fails at the transport level, where the one re-try above wins and the
  refusal is reported on the next pass. The paste field keeps saying "invalid or
  expired — not saved" instead of blaming whichever endpoint came last. Closing the sign-in window while a token is being verified now
  discards that token; 1.0.1 saved it in the background after the window was
  gone. (Reproduced against the live endpoint 2026-11-15; the balance endpoint is
  not affected — `api.deepseek.com` answers 401 for a bad key.)
- The settings sheet keeps its title. The whole card used to be the scroll box,
  so once the window was capped at 90% of the work area — which a short work
  area reaches as soon as the manual-paste block is opened — `Quota Tray
  Settings` scrolled out of view and the scrollbar ran up over the title row.
  The card is a flex column now, like the skills window: the title bar stays
  put, only the pane below it scrolls, and the scrollbar starts under the
  title. The height report measures the content (title bar + the pane's
  `scrollHeight` + the card's borders) instead of `max(offsetHeight,
  scrollHeight)`, plus one spare pixel, so the physical-pixel rounding at e.g.
  125% cannot park a scrollbar in a sheet that fits.
- Clear now sticks while a pasted credential is still being verified. The manual
  paste field verified first and saved afterwards with nothing invalidating it, so
  clearing during that window (up to ~30 s across three candidate bases) wrote the
  value back and the sheet reported the credential as configured again. The save is
  gated on a clear-only generation counter, checked between the verification and the
  write; the sign-in window's own epoch is deliberately not used there, because
  opening or closing that window must not throw away a paste the user is waiting on.
- The Kimi pane reads the live quota payload again. Both window figures were wrong
  against the endpoint's current shape (verified 2026-11-19): the Extra Usage
  wallet is keyed `booster_wallet` at the top level, not `boosterWallet`, so the
  card said "Not activated" for an active wallet; and the weekly window reported
  `0` because `usage` carries `limit`/`remaining` instead of `used`, with the real
  ratio in `usages.limit_7d.used_ratio`. The weekly percentage now prefers that
  ratio, then `used`/`limit`, then `limit - remaining` (today's 0.13 % still
  rounds to `0` on screen — the point is that the number can move again); the not-activated defence
  also covers the live `status` field (only `STATUS_ACTIVE` counts), which the old
  `isEnabled` check never saw.

### Changed

- The DeepSeek credentials and the network-derived caches moved into
  `%APPDATA%\QuotaTray\shared`, so a second Quota Tray build sees the account
  the user configured once instead of asking for it again. What belongs to one
  app stays in its own directory: `settings.json`, `webview.log` and the
  last-good `deepseek-cache.json`. An existing credential file is copied to the
  shared directory on first launch and left where it was, so nothing is lost on
  upgrade and a build that still reads the old path keeps working.

### 中文

- **修复**：「验证后保存」现在真的会验证。DeepSeek 平台对无效的 usage token 回
  **HTTP 200**，失败写在 body 里（`{"code":40003,…,"data":null}`），只判状态码等于
  任何候选都算通过——登录窗与手工粘贴兜底都可能把错的或没完成的 token 顶掉原本
  正常的那个，`--test-login` 也会对任何超过 20 个字符的串打印 `verify=ok`。
  现在会读信封里非零的 `code`，并且某个候选 base 被判拒时继续试下一个：记住的坏
  base 否则会让有效 token 永远登不进去。候选 token 遇到**临时性**失败
  （`network-error` / `rate-limited` / `server-error` / 5xx）会在窗口放弃前重试一次；
  页面对已经上报过的 token 不再重发，所以完成态 token 上的一次抖动以前等于白登一次。
  被拒的 token 现在统一报 `token-expired`（不再跟着 walk 的最后一条错误走），除非它落
  到的那个 base 是**传输层**失败——那种情况让上面的一次重试优先，下一轮再报拒绝。
  手工粘贴的文案稳定为「invalid or expired — not saved」，不会因为某个 base 的
  5xx/404 而变成「server error / verification failed」。**行为变化**：在验证途中
  关闭登录窗，这次验证的结果会被丢弃——1.0.1 会在窗口消失后仍在后台把 token 存下。
  （2026-11-15 对真实接口复现；余额接口不受影响，`api.deepseek.com` 对坏 key 回 401。）
- **修复**：设置窗的标题不再被卷走。整张卡片原来是滚动容器，窗口一被夹到工作区
  90%（工作区一矮，打开「Paste a credential instead」就会被夹），
  `Quota Tray Settings` 就跟着内容滚出视野，滚动条也从标题那一行开始。现在卡片
  是 flex 列（与 Kimi Skills 窗同一结构）：标题栏固定，只有它下面的 pane 滚动，
  滚动条从标题下方开始。高度上报改成量内容（标题栏 + pane 的 `scrollHeight` +
  卡片边框），不再用 `max(offsetHeight, scrollHeight)`，并多留 1px 给物理像素
  取整——否则 125% 缩放下视口可能比内容短 0.4px，会在本来放得下的卡片上常驻一条
  滚动条。
- **修复**：手工粘贴的凭证还在验证时按 Clear，现在留得住。那条路径先验证、再写盘，
  中间没有任何作废机制，所以在这个窗口里（三个候选 base 最长约 30 s）点 Clear，
  验证返回后会把值写回去，设置窗随即又显示「已配置」。现在写盘前多一道「清空代次」
  校验，判定点落在验证之后、写盘之前；这里故意不用登录窗自己的 epoch——开窗/关窗
  不该把用户正在等的粘贴作废。
- **修复**：Kimi 面板重新读对了线上报文。按 2026-11-19 实测的接口形状，两个窗口数字都是错的：
  Extra Usage 钱包的顶层键是 `booster_wallet` 而不是 `boosterWallet`，所以明明是开通状态，
  卡片却一直显示「Not activated」；周窗口恒为 `0`，因为 `usage` 只有整数 `limit`/`remaining`
  没有 `used`，真正的比例在 `usages.limit_7d.used_ratio`。现在周百分比依次取该比例 →
  `used`/`limit` → `limit - remaining`（今天 0.13% 在屏上仍四舍五入成 `0`，重点是
  这个数字重新会动了）；「未开通」的两副形状也都判到了——没有 `isEnabled`
  时看 `status`，只认 `STATUS_ACTIVE`，旧的 `isEnabled=false` 判据保留。
- **变更**：DeepSeek 凭证与三个网络缓存挪到 `%APPDATA%\QuotaTray\shared`，这样
  第二个 Quota Tray 构建能直接看到已经配好的账号，不用再配一遍。属于单个应用自己的
  东西留在各自目录：`settings.json`、`webview.log`、以及记录「本应用上次成功时间」的
  `deepseek-cache.json`。已有的凭证文件会在首次启动时复制到共享目录并原地保留，升级
  不丢配置，仍读旧路径的构建也能继续工作。

## [1.0.1] — 2026-11-15

### Added

- `scripts/release/check_versions.py`, run by CI on every push and by the
  release workflow before it builds: a release is one version written in five
  files (`package.json`, `package-lock.json`, `tauri.conf.json`, `Cargo.toml`,
  `Cargo.lock`) and only one of them is read by the build, so a half-bumped
  tree used to stay green. `--tag vX.Y.Z` also checks the pushed tag.

### Changed

- Tab switching between Kimi and DeepSeek now follows Windows' own motion
  values instead of a 120ms linear fade. The card grows into the taller tab
  (200ms, entrance curve `cubic-bezier(0,0,0,1)`) or shrinks back (167ms, exit
  curve `cubic-bezier(1,0,1,1)`); both panes cross-fade over the same 167ms (the
  old content fades out on the exit curve so it covers the cell until it has
  closed), and the window is pre-sized to the taller tab before the first
  animated frame
  (and re-sized once more if data lands while that resize is in flight), and the
  animation re-reads the live height before it starts, so the card's top edge no
  longer jumps: it animates, and a data tick that lands mid-switch retargets
  instead of snapping at the end. The bottom edge, the action footer and the
  tray-corner anchoring stay put. On a clamped work area the card caps itself at
  the viewport and scrolls, so the header and the provider tab stay reachable.
  `prefers-reduced-motion` switches instantly.

### 中文

- **新增**：`scripts/release/check_versions.py`——一次发版的版本号写在五个文件里
  （`package.json`、`package-lock.json`、`tauri.conf.json`、`Cargo.toml`、
  `Cargo.lock`），而构建只读其中一个，半升级的树以前不会报错；现在 CI 每次推送
  都跑一遍，发版工作流在建 exe 之前带 `--tag` 跑（顺带校验 tag）。
- **变更**：Kimi / DeepSeek 的 tab 切换改用 Windows 原生 motion 的时长与曲线，
  不再是 120ms linear。卡片长高到较高的那个 tab（200ms，进场
  `cubic-bezier(0,0,0,1)`）、缩回 167ms（退场 `cubic-bezier(1,0,1,1)`）；两个 pane
  用同一组 167ms 交叉淡入淡出（旧内容走退场曲线，压在上面盖到格子收完才消失），
  三者同帧起跑。窗口在切换
  开始时放大到较高者（resize 期间数据到达时会再放大一次），动画起跑前再重读一次
  实时高度，所以卡片顶边不再瞬移而是平滑移动；切换途中到达的数据会让窗口与终点
  关键帧一起重新对齐，不会在收尾时「啪」一下补齐。底边、底部动作行与托盘角的贴边
  关系都不动。后端把窗口夹到工作区时，卡片改为限制在视口内并自行滚动，header 与
  provider tab 仍然点得到。`prefers-reduced-motion` 下瞬时切换。

## [1.0.0] — 2026-11-14

First stable release. Behaviour is unchanged from 0.1.0 — same app, with the
release gate now in place (full review, CI on every push, branch protection,
CodeQL, Dependabot) and the dependency set current.

### Changed

- Dependency updates: `vite` 8.3.8, `tauri-plugin-opener` 2.7.3 and `base64`
  0.23.1. The base64 major only touches the DPAPI credential blob's
  `STANDARD.encode` / `STANDARD.decode`, whose output is unchanged — the
  round-trip test and `--test-login`'s real request both still pass.

### 中文

首个稳定版本。行为与 0.1.0 一致——同一套程序，只是发布门禁到位（全量审查、
每次推送跑 CI、branch protection、CodeQL、Dependabot），依赖也升到当前版本。

- **变更**：依赖升级——`vite` 8.3.8、`tauri-plugin-opener` 2.7.3、`base64`
  0.23.1（只影响 DPAPI 凭证 blob 的 `STANDARD.encode` / `STANDARD.decode`，
  输出不变；往返测试与 `--test-login` 的真实请求都通过）。

## [0.1.0] — 2026-11-14

### Added

- Phase 1 baseline: the `kimi-planbar-tray` rust edition (Tauri 2 + vanilla
  TS/HTML/CSS) is imported at the repository root as the starting point for
  Quota Tray.
- `docs/SPEC.md` / `docs/SPEC_EN.md`: the inherited behaviour specification,
  with a scope table marking which chapters still govern the merged app.
- Phase 3 DeepSeek backend, ported from `deepseek-planbar`'s WPF service:
  balance on `api.deepseek.com`, console usage on `platform.deepseek.com`,
  the `data.biz_data` object/array tolerance, `REQUEST` excluded from tokens
  and money, today-only `days[]` aggregation, all-zero placeholder filtering
  and the top-4-by-month-cost selection. Nothing renders yet — the data stops
  at the `get_deepseek` command and the `deepseek-updated` event.
- DeepSeek credentials in `config_dir()/deepseek-credentials.json`: key names
  readable, values DPAPI-sealed behind a `dpapi:` prefix. Resolution is
  `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` → that file → a one-time import of
  the parent app's plaintext `~/.deepseek-planbar/credentials.json` (read-only;
  the parent keeps working). A decrypt failure means "not configured".
- DeepSeek display names follow the vendor: the official `name` from
  `GET api.deepseek.com/models` wins over the built-in table, so a rename
  reaches the panel within the 24 h cache TTL without a new release. Aggregate
  console rows (`A & B`) and non-`deepseek-*` ids are shown verbatim.
- Usage endpoint candidate chain (`/api/v0/usage` → `/api/v1/usage`): a 404/410
  walks to the next candidate and the answer is remembered.
- `--test-deepseek [--verbose]` self-check, and 13 new Rust tests covering the
  DeepSeek parser (four fixtures ported from the parent repo) plus the
  credential prefix handling and a DPAPI round trip.
- A separate poller for DeepSeek with its own schedule and last-good slot, so
  one provider's failure never blanks or retimes the other. Refresh and hover
  prefetch now cover both providers.
- The Kimi/DeepSeek segmented tab and the DeepSeek pane: balance block
  (`Available` / `Insufficient balance`, `Granted … · Topped up …`), one row
  per model (official display name, month cost, token-share bar, cache hit rate
  and today's cost), and a month total row. Usage failures replace the rows
  with a single hint line; balance and usage report independently.
- The selected tab persists as `ActiveTab` in `settings.json`, so the next
  launch opens on the same provider.
- Thresholds from `PLAN.md` §5.2 are live in the pane: a cache hit rate under
  60% and a balance under ¥10 (or `is_available=false`) turn red. They only
  colour output and live in the frontend, so no unused Rust is shipped.
- The settings window gained the two read-only sections from `PLAN.md` §4: CLI
  version (with the newer release when one exists), Kimi credential source and
  OAuth expiry, and the DeepSeek credential statuses. Statuses only — the IPC
  payload has no field that could carry a token or a key.
- The DeepSeek sign-in window (`login.rs`): the console itself, with an injected
  hook that watches the `Authorization` header the page already sends (and
  `localStorage.userToken` as the fallback). It reports a candidate through a
  navigation to `quotatray://capture` that the host cancels, so the remote page
  gets no Tauri IPC surface — no `remote` capability, no ACL entry. The window
  is temporary: destroyed on close, outside the recovery set, built again for
  the next sign-in.
- The DeepSeek sign-in window now opens **above** the settings sheet instead of
  underneath it: it is `always_on_top` like every other window in the app, and
  the sheet is hidden while the console is up and restored when it closes.
- **Signing in no longer leaves a blank, dead window.** The sign-in window was
  built inside the `open_login` command, and Tauri runs a sync command on the
  main thread while `WebviewWindowBuilder::build()` dispatches to that same
  thread and waits for it — the window appeared, the command never returned,
  and everything after it (page navigation, logging, the sheet hide) never ran.
  Both login commands now hand the work to the async runtime. The sheet is also
  hidden only after the window is built, so a failure there cannot cost the user
  the sheet. Panics are logged to `webview.log` (`panic: … (file:line)`) —
  a windowed app has no console, and a silent panic looks like a hung window.
- A candidate token is verified with one real `amount` request before it
  replaces the stored one; a rejected candidate leaves the credential alone and
  the window open with the reason in its title. The console emits several
  intermediate tokens during sign-in, so a token that arrives while another is
  being verified replaces the queued one and is retried when that verification
  fails — the page never resends a token it already reported. `Clear` empties
  the credential file but keeps it, so the one-time legacy import cannot
  resurrect what the user just removed.
- The manual fallback survived: a collapsed "Paste a credential instead" block
  in the settings window verifies each non-empty field and saves only what
  passes.
- `Clear` now also closes an open sign-in window and discards any verification
  that is still in flight, so a capture cannot put the usage token back right
  after the user removed it. The settings window says what can still bring it
  back: opening "Sign in…" stores the token the console's own session already
  carries — that is that window's job, and it is why a cleared token can
  reappear without the user typing anything.
- `--test-login [--verbose]`: credential source, a real token verification, then
  the sign-in window plus a probe fired through the injected hook — `LoginWindow
  capture channel OK` proves injection, the cancelled-navigation channel and the
  host parser without a human signing in.
- The sign-in hook also reports the shape of the console's own usage request, so
  a moved endpoint and a bumped `x-app-version` are learned from the live page
  and remembered in `deepseek-endpoints.json` (`PLAN.md` §6.3). The
  `--test-login` probe carries a marker the host refuses to learn from, so a
  diagnostic run cannot overwrite what the console taught the app.
- The settings sheet scrolls when its content is taller than the window. The
  backend caps the window at 90% of the work area; on a short work area (this
  machine: 752 logical px) the expanded "Paste a credential instead" block
  (824) used to be clipped by `overflow: hidden`, so the bottom of the sheet —
  and the Save credentials button — was unreachable. The card now scrolls
  itself (`#root { max-height: calc(100vh - 56px) }`) behind a 4px themed
  scrollbar inset from its edge, and the height report uses
  `max(offsetHeight, scrollHeight)` so the window still sizes itself from the
  real content.
- The window shadow is tighter (`0 8px 18px` instead of `0 12px 40px`). The
  40px blur reached past the 28px shadow margin and was cut off by the window
  edge, which read as a hard dark ring around the card rather than a shadow.
- A bilingual `README.md` (English half, then 中文) with requirements,
  install/portable/autostart notes, the data-source table per provider, the
  privacy boundary, the self-check table and the build commands.
- `docs/screenshot-{light,dark}.png`: the README's two screenshots, cropped out
  of the all-windows demo by `demo/make_readme_shots.py` - generated like every
  other review asset, never hand-cropped.
- A release pipeline: `.github/workflows/ci.yml` (gitleaks over the full
  history, then fmt/clippy/build/test and the frontend type-check on
  `windows-latest`) and `.github/workflows/release.yml` (a `v*` tag must match
  `tauri.conf.json`, then build, package and open a **draft** Release whose
  notes come from the matching CHANGELOG section; publishing stays manual).
- `scripts/release/make_release_zip.py`: source snapshot (`git ls-files`, so it
  cannot drift from `.gitignore`) with the portable exe at the zip root, the
  staged release assets and a `sha256sum`-compatible `SHA256SUMS.txt`, all
  written through `.part` files so a failed run never leaves a mismatched pair.

### Changed

- The release ships as a single portable exe: `bundle.targets` is empty and the
  build runs `--no-bundle`, so there is no NSIS installer and no Start Menu
  shortcut. The draft release carries `QuotaTray.exe`, `QuotaTray-v0.1.0.zip`
  and `SHA256SUMS.txt`, and `scripts/release/make_release_zip.py` knows only
  that exe.
- The panel's header stamp follows the active tab (`Updated HH:MM` /
  `Fetch failed` / `Not configured`), and a DeepSeek cache older than today
  prints `Updated M/D HH:MM` instead of a bare time.
- Every money value now prints two decimals (`¥3.00`, `¥0.00`, `¥49.52`) in
  both providers. The WPF parent's "whole yuan drops the fraction" rule is
  deliberately not carried over: next to `¥49.52`, a `¥3` reads like a
  different unit.
- The DeepSeek payload is now filtered where it is produced:
  `visible_models` (drop all-zero placeholder rows, keep the top four by month
  cost) runs at the end of `fetch_diag`, so the IPC result, the
  `deepseek-updated` event and the cache carry exactly the rows the pane draws,
  and the frontend does not repeat the rule.
- Switching tabs fades the incoming pane in over 120ms while the window height
  changes in the same frame. A true cross-fade was not used: stacked panes
  measure the taller one, and the bottom-anchored window would have jumped to a
  height belonging to the tab that is not on screen.
- All four windows now share the frozen D design language: warm paper cards,
  hairline rows, uppercase micro-labels, 30/600 tabular numerals, one violet
  accent for usage and one red for failures. The settings and skills windows
  drop their old flat WPF skin, and the tray menu becomes a plain ghost list.
- The main panel and the settings window are now content-sized. The frontend
  reports `panel_height` / `settings_height`; the backend resizes with
  `LogicalSize`, re-pins the panel's bottom-right corner `PhysicalPosition`
  and re-centres the settings sheet.
- The settings sheet swaps the radio buttons and pills for the shared
  segmented control, and its window height now follows the content instead of a
  fixed 464.
- Product identity: `Quota Tray` / `com.shawnqi.quotatray` / `quota-tray.exe`,
  version reset to 0.1.0.
- Single-instance mutex renamed to `QuotaTray.SingleInstance`, so the app can
  coexist with the two parent apps during the migration.
- Config directory `%APPDATA%\QuotaTray` (portable mode unchanged: an empty
  `portable.dat` next to the exe); autostart value name `QuotaTray`; the
  diagnostic override variable is now `QUOTA_TRAY_APP_DATA_DIR`.
- Tray tooltip, window titles, fallback quit menu and the GitHub `User-Agent`
  now say Quota Tray.
- The tray tooltip carries both providers on their own lines (`Quota Tray` /
  `Kimi 5h 31% · week 12%` / `DeepSeek ¥46.81`), each with its own
  ` (fetch failed)` suffix, and either poller renews the whole text.
- The settings sheet's Save button is now `Save settings`, next to the
  credentials block's own `Save credentials`: the two actions write different
  things and no longer share a verb.
- The failure hint reads `Fetch failed` (panel header) and ` (fetch failed)`
  (tray tooltip) instead of `Update failed`, which read like the CLI version
  check had failed — that is a separate path.
- Closing the settings window now collapses the panel when it lost focus:
  the suppressed blur never arrives on its own, so the panel used to linger
  until the next click elsewhere.
- The single accent is a quiet violet (`#8c74b1` light / `#9d88bc` dark)
  instead of Kimi blue. Same jobs — usage bars, chips, focus rings — and each
  theme keeps its own lightness ladder so both stay above 3:1 on the track and
  4.5:1 for chip text.
- The `Update` chip is a tag-shaped rounded rectangle (radius 4) instead of a
  pill, and its light-theme fill rises from 10% to 18% of the accent so it
  reads as a tinted block the way the dark one already did.
- `demo/panel-demo-e.html` becomes the frozen design: D's structure and type
  with the reworked accent, an accent ring on the selected cell (the neutral
  hairline measured 1.16/1.82 against the track, under WCAG's 3:1 for a state
  indicator), and the tag chip. `panel-demo-d.html` is kept unchanged as the
  previous reference. `demo/compare.html`, `heights.py` and `check_contrast.py`
  cover E too.
- The ring lives in `--seg-ring`, so the settings window's segmented control is
  ringed the same way the panel tab is: one token, one look, and no second way
  to express "selected". `demo/seg-ring-problem.html` records why.
- The inherited Kimi "K" mark is replaced by Quota Tray's own icon: two accent
  bars on a transparent field, i.e. the panel's progress-bar motif. It is
  generated from geometry by `demo/make_icon.py` (256 PNG, eight-size ICO, and
  the 48px cut the tray embeds), never hand-drawn, and the tray's programmatic
  fallback draws the same bars instead of the old blue ball.
- A Kimi cache / decode block in the panel (`PLAN.md` §5.1):
  two readout columns (`Cache 7d · local`, `Cache today`) with bars and request
  counts, plus `Decode 135.7 tok/s` and the mean time to first token. The numbers
  come from the CLI's own session logs — the quota API has no token data — so the
  label says `local`. Hidden entirely until a scan finds prompt tokens.
- `--test-usage`: scans the session logs twice (walk, then stat-only) and prints
  the aggregated JSON; the two passes report the same counts, which is the
  incremental-scan proof.
- `demo/ui-demo.html`: every window on one page - both panel tabs, the settings
  sheet, the skills window, the tray menu, the notification area and the
  sign-in title bar - generated from the shipped markup and stylesheets by
  `demo/build_ui_demo.py`, so it cannot drift from the product.

### Fixed

- A recovery reload left the panel blank: the renderer was reloaded while its
  window stayed visible, and no `panel-show` follows a reload, so `#root` kept
  its initial `opacity: 0` inside a window the user could still see and click.
  The page now paints its first frame when it loads into an already-visible
  window, so a recovered crash no longer reads as a hung, empty panel.
- `demo/ui-demo.html` was losing to its own product CSS: the demo stage rules
  came before `theme.css`, which resets `html`/`body` at equal specificity, so
  the page could not scroll, lost its light-theme floor and stretched the skills
  card to the viewport. The stage rules now come last, and the skills rows use
  the product's `skill` class. The README screenshots were re-cropped from the
  corrected page, and `make_readme_shots.py` now refuses to write an image whose
  crop ring is not one flat background colour — the restored 30 px stage padding
  had moved the cards 60 device px and the fixed crop was silently cutting a
  card and leaving half a caption line at the top.
- `demo/shot.sh` produced no screenshot when the output path was absolute: the
  script pasted `$PWD` in front of it unconditionally, so the browser was handed
  `C:/repo/C:/elsewhere/x.png`. Absolute paths now pass through untouched.

### 中文

- **新增**：Phase 1 基线导入——`kimi-planbar-tray` 的 rust 版（Tauri 2 +
  vanilla TS/HTML/CSS）落到仓库根目录；`docs/SPEC.md` 与 `docs/SPEC_EN.md`
  作为继承行为规格一并拷入，并在首页标注各章在合并版的效力。
- **新增**：Phase 3 DeepSeek 后端（移植自 `deepseek-planbar` 的 WPF 服务）——
  `api.deepseek.com` 余额、`platform.deepseek.com` 控制台用量、`biz_data`
  对象/数组两种形态、`REQUEST` 既不计 token 也不计金额、`days[]` 只取本地今天、
  过滤全零占位模型、按本月消费取前 4。尚未接 UI：数据停在 `get_deepseek`
  命令与 `deepseek-updated` 事件。
- **新增**：DeepSeek 凭证存放在 `config_dir()/deepseek-credentials.json`，
  键名明文、值以 `dpapi:` 前缀经 DPAPI 加密；读取顺序为环境变量
  `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` → 该文件 → 一次性导入旧版明文的
  `~/.deepseek-planbar/credentials.json`（只读，旧版照常可用）；解密失败按
  「未配置」处理。
- **新增**：展示名以厂商上游为准——`GET api.deepseek.com/models` 的官方
  `name` 压过内置表，改名后最长 24 小时（缓存 TTL）即生效，无需发版；
  控制台的组合行（`A & B`）与非 `deepseek-*` id 原样显示。
- **新增**：用量端点候选链（`/api/v0/usage` → `/api/v1/usage`），遇 404/410
  换下一个并记住可用的那个。
- **新增**：`--test-deepseek [--verbose]` 自检；13 个 Rust 测试覆盖 DeepSeek
  解析（4 份 fixtures 从父仓库移植）、凭证前缀处理与 DPAPI 往返。
- **新增**：DeepSeek 独立 poller，自带调度与 last-good 槽位——任一 provider
  失败都不会清空或改写另一个；Refresh 与托盘悬停预取现在覆盖两个 provider。
- **新增**：Kimi/DeepSeek 分段 tab 与 DeepSeek 面板——余额块（`Available` /
  `Insufficient balance`、`Granted … · Topped up …`）、每模型一行（官方展示名、
  本月金额、token 份额条、命中率与今日消费）、本月合计行；用量失败时整块换成
  一行提示，余额与用量各自报错互不影响。
- **新增**：选中的 tab 持久化到 `settings.json` 的 `ActiveTab`，下次启动仍停在
  同一个 provider。
- **新增**：`PLAN.md` §5.2 的两个阈值落地——命中率 <60% 标红、余额 <¥10 或
  `is_available=false` 标红；只决定颜色，放在前端，不往 Rust 里塞死代码。
- **新增**：设置窗加上 `PLAN.md` §4 的两个只读分区——CLI 版本（有新版时一并显示）、
  Kimi 凭证来源与 OAuth 到期时间、DeepSeek 两个凭证的状态。只报状态：IPC 载荷
  里没有任何能带出 token 或密钥的字段。
- **新增**：DeepSeek 登录窗（`login.rs`）——窗口本身就是 console，注入的 hook 监听
  页面自己发出的 `Authorization` 头（兜底读 `localStorage.userToken`），把候选 token
  通过一次被宿主取消的 `quotatray://capture` 导航送出来，远程页面拿不到任何 Tauri
  IPC 命令面（因此不需要 `remote` capability，也不需要 ACL 条目）。窗口是临时的：
  关闭即销毁、不在 recovery 集合里，下次登录重新创建。
- **修复**：DeepSeek 登录窗现在**置顶**，不再开在设置窗下面——它与其它窗口同一档
  `always_on_top`；打开登录窗时收起设置窗，关窗后再放回来。
- **修复**：点 `Sign in…` 不再留下「空白且关不掉」的窗口。原来登录窗是在 `open_login`
  命令里直接建的，而 Tauri 把同步命令跑在主线程上，`WebviewWindowBuilder::build()`
  又要跳到主线程并等它完成——窗口出现了、命令却永远回不来，后面的事（页面导航、日志、
  收起设置窗）一件都没发生。现在两个登录命令都把活交给 async runtime；收起设置窗也挪到
  建窗之后，建窗万一失败不会连设置窗一起丢掉。另加 panic 日志（`webview.log` 里的
  `panic: … (file:line)`）：窗口程序没有控制台，静默 panic 和卡死看起来一模一样。
- **新增**：候选 token 先用一次真实 `amount` 请求验证，通过才替换已存的凭证；被拒的
  候选保持窗打开、原因写在窗口标题上，已存凭证不受影响。登录过程会吐多个中间
  token，所以验证期间到达的新候选会顶掉排队中的那个，并在本次验证失败后重试——
  页面不会把已经上报过的 token 再发一次。`Clear` 把凭证文件写成空值
  而不删除它，否则一次性旧版导入会把刚清掉的凭证导回来。
- **新增**：手工兜底保留——设置窗里折叠的「Paste a credential instead」会逐个验证
  非空字段，只有通过的才落盘。
- **修复**：`Clear` 现在会顺手关掉开着的登录窗，并丢弃仍在验证中的候选——否则清掉之后
  那次捕获又会把 usage token 写回去。设置窗也把「什么会让它回来」写清楚了：点
  `Sign in…` 会把 console 自己会话里已有的 token 存下来，这正是那个窗口的职责，所以
  清空的 token 可能在没手动输入的情况下自己回来。
- **新增**：`--test-login [--verbose]`——先报凭证来源并做一次真实验证，再建登录窗并用
  注入的 hook 自己打一发 probe；`LoginWindow capture channel OK` 即「注入生效 +
  导航被拦 + 宿主解析」三件事的证据，不需要真人登录。
- **新增**：登录窗的 hook 还上报 console 自己用量请求的形状，端点搬家与
  `x-app-version` 升版都能从活页面学到并记进 `deepseek-endpoints.json`（`PLAN.md` §6.3）。
  `--test-login` 的 probe 带一个宿主拒绝学习的标记，诊断命令不会覆盖 console
  教会的端点。
- **变更**：header 时间戳跟着当前 tab 走（`Updated HH:MM` / `Fetch failed` /
  `Not configured`）；DeepSeek 缓存跨天时显示 `Updated M/D HH:MM`，避免把前一天的
  数据读成刚取的。
- **变更**：所有金额一律两位小数（`¥3.00` / `¥0.00` / `¥49.52`），两个 provider
  统一；旧版「整元省略小数」的规则不再沿用——放在 `¥49.52` 旁边，`¥3` 会被读成
  另一个单位。
- **变更**：DeepSeek 载荷在生产处就过滤——`visible_models`（去掉全零占位行、
  按本月消费取前 4）改在 `fetch_diag` 结尾执行，IPC 结果、`deepseek-updated`
  事件与缓存都只留面板要画的行，前端不再重复同一条规则。
- **变更**：切 tab 时入场 pane 淡入 120ms，窗口高度同帧变更。没有做真正的交叉
  淡入——两个 pane 叠在一格里量出的是较高的那个，底部锚定的窗口会跳到没显示的
  那个 tab 的高度。
- **变更**：四个窗口统一到定稿 D 版视觉——暖纸底、发丝线分行、大写微标签、
  30/600 等宽数字、单一蓝表示用量、单一红表示故障；设置窗与技能窗不再是旧的
  扁平皮肤，托盘菜单改为 ghost 列表。
- **变更**：主面板与设置窗改为内容自适应高度（`panel_height` /
  `settings_height`）——主面板右下角钉在工作区角 12px，设置窗改高后重新居中；
  设置窗用分段控件替代 radio / pill，窗口高度跟着内容走。
- **变更**：产品标识改为 `Quota Tray` / `com.shawnqi.quotatray` /
  `quota-tray.exe`，版本归零到 0.1.0；单实例互斥锁改名
  `QuotaTray.SingleInstance`（迁移期可与两个旧版并存）；配置目录
  `%APPDATA%\QuotaTray`，自启值名 `QuotaTray`，诊断覆盖变量改为
  `QUOTA_TRAY_APP_DATA_DIR`；托盘 tooltip、窗口标题、兜底退出菜单与
  GitHub `User-Agent` 统一为 Quota Tray。
- **变更**：托盘 tooltip 改为两个 provider 各占一行（`Quota Tray` /
  `Kimi 5h 31% · week 12%` / `DeepSeek ¥46.81`），各自带自己的
  ` (fetch failed)` 后缀；任一侧刷新都会重算整段文字。
- **变更**：设置窗底部按钮改名 `Save settings`，与凭证区自己的
  `Save credentials` 并列——两者写的是不同的东西，不再共用一个动词。
- **变更**：失败文案改为 `Fetch failed`（面板 header）与 ` (fetch failed)`
  （托盘 tooltip），原来的 `Update failed` 读起来像 CLI 版本检查失败，
  而那是另一条独立的路。
- **变更**：关掉设置窗时若面板已失去焦点就顺手收起——被抑制的那次 blur 不会
  自己补来，之前面板要等到下一次点击别处才收。
- **变更**：唯一强调色从 Kimi 蓝换成静紫（浅 `#8c74b1` / 深 `#9d88bc`）——
  用途不变（用量条、chip、focus ring），只换色相让面板更安静；深浅两套明度
  阶梯分别达标（对轨道 ≥3:1、chip 文字 ≥4.5:1）。
- **变更**：`Update` chip 从胶囊改成 tag 形状的圆角矩形（radius 4），浅色底纹
  从 10% 提到 18%，才和深色一样看得出是一块带色的底。
- **新增**：`demo/panel-demo-e.html` 成为新的定稿——结构、字体与 D 完全一致，
  换上静紫强调色、活动格改紫 ring（中性发丝线对轨道只有 1.16 / 1.82，低于 WCAG
  对状态标识的 3:1）、chip 改 tag 形状。`panel-demo-d.html` 原样保留作为上一版
  定稿；`compare.html`、`heights.py`、`check_contrast.py` 都已覆盖 E。
- **变更**：ring 落在 `--seg-ring` 上，设置窗的分段控件与面板 tab 从此共用同一个
  值——一个 token、一种观感，不再有第二处「只靠填充差表达选中」。
  `demo/seg-ring-problem.html` 记录了这个取舍的前后对比。
- **变更**：图标从继承来的 Kimi「K」标换成 Quota Tray 自己的双条配额条（透明底、
  紫 `#8c74b1`）——就是面板进度条的语言。三件套由 `demo/make_icon.py` 用几何生成
  （256 PNG、8 尺寸 ICO、托盘用的 48px），不手绘；托盘失败兜底也改成同样的双条，
  不再是那颗蓝球。
- **新增**：Kimi 面板的缓存 / 解码块（`PLAN.md` §5.1）——
  两列读数（`Cache 7d · local` / `Cache today`，各带条与请求数），下面一行
  `Decode 135.7 tok/s` 与平均首 token 时间。数字来自 CLI 自己的会话日志（额度接口
  没有 token 数据），所以标签写 `local`；扫不到数据时整块隐藏。
- **新增**：`--test-usage`——把会话日志扫两遍（先走树、再只 stat）并打印聚合 JSON；
  两遍请求数一致即证明增量扫描没有重复计数。
- **新增**：`demo/ui-demo.html`——所有窗口一页看全（两个面板 tab、设置窗、技能窗、
  托盘菜单、通知区、登录窗标题栏），由 `demo/build_ui_demo.py` 从真实 HTML/CSS
  生成，不会与产品走样。
- **修复**：设置窗内容比窗口高时改为**卡片自己滚动**。后端把窗口夹在工作区 90% 以内，
  在工作区矮的机器上（本机逻辑高度 752）展开「Paste a credential instead」后的 824 会被
  `overflow: hidden` 切掉，底部的 Save credentials 根本够不着。现在 `#root` 自己限高并
  滚动，滚动条是 4px、嵌在卡片边缘内侧的细条；上报高度改用
  `max(offsetHeight, scrollHeight)`，窗口仍按真实内容定尺寸。
- **变更**：窗口阴影收紧（`0 8px 18px`，原 `0 12px 40px`）。40px 模糊超出 28px 的阴影
  留白，被窗口边缘裁断，看起来像卡片外面套了一圈硬边而不是阴影。
- **新增**：中英双语 `README.md`（英文在前、中文在后）——运行要求、安装 / 便携 /
  自启、两个 provider 的数据来源表、隐私边界、自检命令表与构建命令。
- **新增**：`docs/screenshot-{light,dark}.png`——README 的两张截图，由
  `demo/make_readme_shots.py` 从「所有窗口一页」里裁出；与其它评审产物一样是
  生成物，不手工截图。
- **新增**：发布线——`.github/workflows/ci.yml`（全历史 gitleaks，再在
  `windows-latest` 上跑 fmt / clippy / build / test 与前端类型检查）与
  `.github/workflows/release.yml`（`v*` tag 必须与 `tauri.conf.json` 版本一致，
  然后构建、打包并开一个**草稿** Release，正文取自 CHANGELOG 对应小节；
  发布仍是人工动作）。
- **新增**：`scripts/release/make_release_zip.py`——源码快照（取自 `git ls-files`，
  不会与 `.gitignore` 走样）内含便携版 exe，外带 release 资产改名与
  `sha256sum` 兼容的 `SHA256SUMS.txt`；全部经 `.part` 中转，失败时不会留下
  与校验和不匹配的那一半。
- **修复**：recovery 的 reload 路径会让面板变成一片空白——渲染进程崩溃后页面重载，
  但窗口仍是可见的，而 `panel-show` 只由 `show_panel` 发出，`#root` 于是停在初始的
  `opacity: 0`，用户看到的是一个能点、却什么都没有的窗口。现在页面加载时若发现窗口
  已经可见就先画出首帧，崩一次不再像是卡死。
- **修复**：`demo/ui-demo.html` 的舞台样式被它自己的产品 CSS 盖掉——舞台规则排在
  `theme.css` 之前，同特异性下主题对 `html`/`body` 的重置（透明、不滚动）胜出，于是
  评审页不能滚动、浅色底丢失、skills 卡被拉成视口高。舞台规则改为最后注入，skills 行
  也改用产品里的 `skill` 类名。README 截图随后按新布局重裁，`make_readme_shots.py`
  加了一条「裁切外圈必须是单一背景色」的断言——舞台 30px 内边距恢复后整页下移 60
  设备像素，旧裁切框正悄悄切掉第三张卡、顶上还留半行小标题。
- **修复**：`demo/shot.sh` 在输出路径为绝对路径时截不到图——脚本无条件把 `$PWD`
  拼在前面，浏览器收到的是 `C:/repo/C:/elsewhere/x.png`；现在绝对路径原样透传。
- **变更**：只发便携 exe——`bundle.targets` 置空、构建走 `--no-bundle`，不再提供
  NSIS 安装包与开始菜单快捷方式；草稿 Release 只有 `QuotaTray.exe`、
  `QuotaTray-v0.1.0.zip` 与 `SHA256SUMS.txt` 三件，打包脚本也只认这一个 exe。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
