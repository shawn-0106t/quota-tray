# Quota Tray

[![CI](https://github.com/shawn-0106t/quota-tray/actions/workflows/ci.yml/badge.svg)](https://github.com/shawn-0106t/quota-tray/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/shawn-0106t/quota-tray?style=flat-square)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/shawn-0106t/quota-tray/total?style=flat-square)](../../releases)
[![License: MIT](https://img.shields.io/github/license/shawn-0106t/quota-tray?style=flat-square)](LICENSE)
[![Platform: Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%2F11-lightgrey?style=flat-square)](#requirements)
[![Built with Tauri 2](https://img.shields.io/badge/built%20with-Tauri%202-24C8D8?style=flat-square)](https://tauri.app)

One tray icon for two quotas: **Kimi Code** plan usage and **DeepSeek** balance,
in a single 424 px panel with a provider tab. Windows 10/11, no installer, no
account of its own, no telemetry.

English | [中文](#中文)

Documentation map: [docs/README.md](docs/README.md) — user docs, current state, contracts, contributor guides and review archive in one place.

| Light | Dark |
| --- | --- |
| ![Both panel tabs and the settings window, light theme](docs/screenshot-light.png) | ![Both panel tabs and the settings window, dark theme](docs/screenshot-dark.png) |

Screenshots are generated from the shipped markup and stylesheets by
`demo/make_readme_shots.py`; the values are a snapshot, the layout is the product's.

## What it shows

**Kimi** — the plan windows the account actually returns: `5-hour` (left) and
`Monthly` (right) on the current plan, with a percentage, a progress bar and a
reset countdown (`Resets in 3h 33m`). A legacy response may still include
`Weekly`; when it arrives beside `Monthly` it is shown as a compact full-width
row below the pair. Windows the API did not return are not drawn. Below them:
the Extra Usage wallet (`Not activated` when the plan reports
`isEnabled: false`); the Kimi Code CLI version with an `Update` badge when a
newer release exists; and a local cache/decode block: cache hit rate for the
last 7 days and for today, request counts, decode speed and mean time to first
token.

**DeepSeek** — account balance (`Available` / `Insufficient balance`, granted
and topped-up amounts), one row per model with this month's cost, a token-share
bar, the cache hit rate and today's cost, then a month total. The top four
models by month cost are shown. A cache hit rate under 60%, or a balance under
¥10, turns red.

Both tabs share one panel: the tab you pick is remembered (`ActiveTab` in
`settings.json`), and the window resizes to its content, anchored to the
bottom-right corner.

## Requirements

- Windows 10 or 11, x64. The WebView2 runtime is required (preinstalled on
  Windows 11 and current Windows 10); the InPrivate sign-in window needs
  WebView2 Runtime **101.0.1210.39 or newer**, which current Evergreen installs
  satisfy.
- **Kimi tab**: the Kimi Code CLI, signed in on the same machine — the app reads
  its OAuth token from `~/.kimi-code/`.
- **DeepSeek tab**: a DeepSeek API key (for the balance) and/or a signed-in
  console session (for usage). Either can be entered from the settings window;
  the `Sign in…` window is the easiest way, and the fallback is a paste field.

## Install

Download `QuotaTray.exe` from [Releases](../../releases), put it anywhere and
run it. It is a single portable exe — no installer, no service, no admin rights.

- **Portable mode**: create an empty `portable.dat` next to the exe and the app's
  own files stay in that folder instead of `%APPDATA%\QuotaTray`: `settings.json`,
  `deepseek-credentials.json`, `deepseek-endpoints.json`, `deepseek-models.json`,
  `kimi-usage.json`, `deepseek-cache.json` and `webview.log`.
  - **Only the files travel.** The values inside `deepseek-credentials.json` are
    sealed with Windows DPAPI under the current account, so carrying the folder to
    another machine or Windows account leaves them unreadable by design: the
    settings window shows `Unreadable — re-enter`, and signing in again (or pasting
    a token) restores them. Kimi's token is not in the folder at all — it stays in
    `~/.kimi-code/`, so the target machine needs the Kimi Code CLI signed in.
  - **The browser profile does not.** The WebView2 profile stays in
    `%LOCALAPPDATA%\com.shawnqi.quotatray`. The `Sign in…` window runs in an
    InPrivate session, so closing it or `Clear` discards the console login; the
    app's own theme, interval, tab, credentials and caches all live in the files
    above, not in browser storage. The profile still holds the local windows'
    browser cache, and the first launch after upgrading from a pre-InPrivate build
    clears the legacy profile once, so portable mode is not a "leave no trace on
    the host" claim.
- **Start with Windows**: *Settings → Launch at Windows startup* writes a value
  under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` — user scope only. The
  value holds the exe path; after moving the folder, the next start repairs it
  automatically (a healthy entry is left alone).
- **Updating**: *Settings → App* shows the version you are running and whether a
  newer release exists; **Open release page** goes straight there. Download the
  new exe and replace the old one — the app checks only, it never downloads or
  patches itself (there is no installer for it to run). While a newer release is
  known, the panel shows an `Update` badge beside the wordmark and the tray
  tooltip gains a fourth line; both clear once you are current.
- **Removing your local data**: *Settings → App → Local data → Clear local data…*
  opens a confirmation that lists every item. Confirming closes Quota Tray and
  hands off to a small helper that waits for the app to exit and then removes,
  in normal mode, `%APPDATA%\QuotaTray` (including `shared\`), the WebView2
  profile `%LOCALAPPDATA%\com.shawnqi.quotatray` and the `QuotaTray` startup
  entry. In portable mode it removes only the seven app files beside the exe
  (`settings.json`, `deepseek-credentials.json`, `deepseek-endpoints.json`,
  `deepseek-models.json`, `kimi-usage.json`, `deepseek-cache.json`,
  `webview.log`) plus their `.tmp-<pid>` leftovers, the same WebView2 profile
  (shared by other Quota Tray copies under this Windows account — they rebuild
  their cache on the next start), and the startup entry only when it points to
  this exe. `QuotaTray.exe`, `portable.dat`, other files beside the exe, the
  normal `%APPDATA%\QuotaTray` data (which portable mode never writes) and
  `%USERPROFILE%\.kimi-code` are kept. Because `shared\` holds the DeepSeek
  credentials shared with other Quota Tray builds (normal mode), those builds
  need to sign in again. The helper window shows each target's real outcome; a
  failure is named and can be retried with `Try again`. There is no uninstaller
  and the exe itself is never deleted. (The confirmation's code is listed in
  [PLAN.md](PLAN.md) §5.5.)
- **Coming from DeepSeek Planbar**: Quota Tray does not read or import DeepSeek
  Planbar's `~/.deepseek-planbar/credentials.json`. If Quota Tray has no
  credentials of its own yet and `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` are
  not set, start with `Sign in…` or paste a credential in Settings; the old
  app's file is left untouched.
- The exe is unsigned, so SmartScreen may warn on first launch
  (*More info → Run anyway*).

## Where the numbers come from

| Data | Source |
| --- | --- |
| Kimi plan windows, Extra Usage | `GET https://api.kimi.com/coding/v1/usages` with the Kimi Code OAuth token |
| Kimi cache / decode | this machine's CLI session logs (`~/.kimi-code/sessions/…`), hence the `local` label |
| Kimi CLI version | `kimi --version`, plus the official changelog for the update badge |
| Quota Tray version | its own build number, compared with this repository's latest published release on the GitHub API |
| DeepSeek balance | `GET https://api.deepseek.com/user/balance` with the API key |
| DeepSeek usage | the platform console's usage endpoint, with the browser token captured by the sign-in window |
| DeepSeek model names | `GET https://api.deepseek.com/models` (falls back to a built-in table, then to the raw id) |

The two providers use different scopes and the panel says so: DeepSeek usage is
account-wide (the console aggregates it), while Kimi's cache/decode numbers are
local to this machine. The Kimi quota API carries no token data at all.

## Privacy

- The Kimi token is read-only and is sent only to `api.kimi.com`, as a Bearer token.
- DeepSeek credentials live in `%APPDATA%\QuotaTray\shared\deepseek-credentials.json`
  (or beside the exe in portable mode). Values are encrypted with Windows DPAPI
  and sealed behind a `dpapi:` prefix; key names stay readable. A credential set
  captured by another Windows account does not decrypt, which is intended.
- The `Sign in…` window loads `platform.deepseek.com` in a temporary **InPrivate**
  WebView2 window and gives that page **no** Tauri IPC surface. Only the console's
  own same-origin `Authorization: Bearer …` values are candidates; closing the
  window or `Clear` discards the console session. The cancelled capture navigation
  also carries the sanitized `usage` request URL shape and `x-app-version` value
  used for endpoint learning — never the raw `Authorization` header. A candidate
  token is verified with a real request before it replaces the stored one.
- Nothing is logged beyond local diagnostics: `webview.log` and the Kimi usage
  index record counts and states, never tokens, keys or message content. The app
  talks only to `api.kimi.com`, `api.deepseek.com`, `platform.deepseek.com` and
  `moonshotai.github.io` (the Kimi Code changelog), plus the GitHub API for two
  anonymous version checks (the Kimi CLI's, and its own). There is no telemetry
  endpoint.

## Command line

The self-checks run **before** the single-instance mutex, so they work next to
a live tray instance:

| Command | What it prints |
| --- | --- |
| `QuotaTray.exe --test-fetch` | Kimi quota once, JSON on stdout |
| `QuotaTray.exe --test-deepseek [--verbose]` | DeepSeek balance + usage once as JSON; `--verbose` adds endpoint/credential-source/aggregation diagnostics on stderr |
| `QuotaTray.exe --test-update` | one line: `local=… latest=… updateAvailable=… checkFailed=…` |
| `QuotaTray.exe --test-app-update` | one line: `current=… latest=… updateAvailable=… checkFailed=…` for this app (needs network; offline reports `checkFailed=True`) |
| `QuotaTray.exe --test-usage` | Kimi local usage aggregated twice (tree walk, then stat-only) — the two request counts must match |
| `QuotaTray.exe --test-ui` | builds the four app windows and prints `… OK` lines |
| `QuotaTray.exe --test-cleanup` | runs the local-data cleanup against a fixture inside `QUOTA_TRAY_CLEANUP_TEST_ROOT` (normal mode under `QUOTA_TRAY_APP_DATA_DIR`, portable mode from a copied exe beside `portable.dat`) and prints JSON; refuses with `isolation-required`, deleting nothing, when that root is missing or does not cover every target; never touches HKCU |
| `QuotaTray.exe --test-login [--verbose]` | credential source, a real token verification and a probe through the sign-in window's capture channel |

None of them prints a token or an API key. Set `QUOTA_TRAY_APP_DATA_DIR` to run
an isolated instance that never touches your real settings. `--test-cleanup`
requires `QUOTA_TRAY_CLEANUP_TEST_ROOT` to name an existing directory that
contains every deletion target and refuses otherwise; it only deletes inside
that fixture and skips the registry step.

## Build from source

Prerequisites: Node 22.18+ (the frontend tests use Node's built-in TypeScript
stripping), Rust stable (MSVC toolchain), Visual Studio C++ build tools, WebView2
runtime.

```bash
npm install
npm run dev              # Vite only (frontend)
npx tauri dev            # the full app
npx tauri build          # release exe in src-tauri/target/release/quota-tray.exe
npx tsc --noEmit         # npm run build does no type checking
npm run test:frontend    # pure frontend modules; set TZ=Asia/Shanghai first
cargo test --manifest-path src-tauri/Cargo.toml   # pure logic only
```

A debug `cargo build` does not embed the frontend (it points at the Vite dev
server), so only `npx tauri dev` or a release build renders the UI; the
`--test-*` flags work either way.

`npm run test:frontend` asserts local-time behaviour, so run it with
`TZ=Asia/Shanghai` (PowerShell: `$env:TZ='Asia/Shanghai'`); `scripts/gates.sh`
and CI set it for you.

```bash
PYTHONUTF8=1 python demo/build_ui_demo.py   # every window on one page
PYTHONUTF8=1 python demo/make_readme_shots.py  # the screenshots above
```

## Repository layout

One Tauri 2 app: `src/` holds the five pages (vanilla TS/CSS, one entry per
window, including the `cleanup` helper window), `src-tauri/src/` the Rust
backend (credentials, quota, DeepSeek client and parser, two pollers, tray,
windows, local-data cleanup helper, WebView2 recovery), `demo/` the frozen
design references and the zero-dependency review tooling, `docs/` the inherited
behaviour spec, the [documentation map](docs/README.md), the archived progress
history and the [review archive](docs/reviews/README.md). `AGENTS.md` carries the
file-by-file map — this table used to repeat it and drifted.

## Limitations

- Windows only. The tray menu, the DPAPI storage and the WebView2 sign-in window
  are all Windows-specific by design.
- DeepSeek usage comes from the platform console's internal endpoint, not from a
  documented API. When that shape or path moves, the app falls back through a
  candidate list, learns the new endpoint from the sign-in window, and otherwise
  shows a visible failure rather than wrong numbers.
- The DeepSeek balance needs an API key: signing in to the console does not
  expose it.
- A failed fetch keeps the last good values and shows `Fetch failed`; there are
  no error dialogs anywhere.

## License and attribution

MIT — see [LICENSE](LICENSE). Quota Tray merges two earlier MIT projects
(`kimi-planbar-tray` and `deepseek-planbar`); the attribution chain is in
[NOTICE](NOTICE). It is an unofficial tool and is not affiliated with Kimi
(Moonshot AI) or DeepSeek.

---

## 中文

文档导航：[docs/README.md](docs/README.md) —— 用户文档、当前状态、契约、开发指南与审查归档的统一入口。

一个托盘图标，两块额度：**Kimi Code** 套餐用量与 **DeepSeek** 余额，收在同一个
424 px 面板里，用 tab 切换。Windows 10/11，免安装，不自建账号，无遥测。

上图的截图由 `demo/make_readme_shots.py` 从产品自身的 HTML/CSS 生成——数值是快照，
布局就是产品本身。

### 显示内容

**Kimi** —— 接口实际返回的套餐窗口：当前套餐是 `5-hour`（左）+ `Monthly`（右），
带百分比、进度条和重置倒计时（`Resets in 3h 33m`）。旧套餐仍可能带 `Weekly`；
它与 `Monthly` 同时出现时，会以顶行下方一条紧凑的整行副卡显示。接口没返回的窗口
不会画出来。其下是 Extra Usage 钱包（套餐报 `isEnabled: false` 时显示
`Not activated`）；Kimi Code CLI 版本，有新版本时带 `Update` 标记；以及一块本机
缓存 / 解码读数：最近 7 天与今天的缓存命中率、请求数、解码速度、平均首 token 耗时。

**DeepSeek** —— 账户余额（`Available` / `Insufficient balance`，以及 Granted 与
Topped up 金额）；每个模型一行，含本月消费、token 份额条、缓存命中率与今日消费；
末行为本月合计。只显示本月消费最高的前 4 个模型。缓存命中率低于 60% 或余额低于
¥10 时标红。

两个 tab 共用一个面板：选中的 tab 会记住（`settings.json` 的 `ActiveTab`），
窗口高度随内容变化，右下角锚定。

### 运行要求

- Windows 10 / 11 x64，需要 WebView2 运行时（Win11 与较新的 Win10 已自带）；
  InPrivate 登录窗需要 WebView2 Runtime **101.0.1210.39 或更高版本**（当前
  Evergreen 安装均满足）。
- **Kimi 页**：本机装好并已登录 Kimi Code CLI——程序从 `~/.kimi-code/` 读它的
  OAuth token。
- **DeepSeek 页**：DeepSeek API Key（查余额）和/或已登录的网页会话（查用量）。
  两者都能在设置窗里填写；最省事的是点 `Sign in…` 开登录窗，兜底是手工粘贴。

### 安装

从 [Releases](../../releases) 下载 `QuotaTray.exe`，放到任意目录直接运行。
单文件绿色版：没有安装器、没有服务、不需要管理员权限。

- **便携模式**：在 exe 同级放一个空的 `portable.dat`，本程序自己的文件就都留在该目录，
  不写 `%APPDATA%\QuotaTray`：`settings.json`、`deepseek-credentials.json`、
  `deepseek-endpoints.json`、`deepseek-models.json`、`kimi-usage.json`、
  `deepseek-cache.json` 和 `webview.log`。
  - **只有文件跟着走。** `deepseek-credentials.json` 里的值按当前 Windows 账号用 DPAPI
    封装，换台机器或换账号拷过去解不开——这是有意的。设置窗会显示
    `Unreadable — re-enter`，重新登录（或粘贴 token）即可恢复。Kimi 的 token 根本不在
    这个目录，它在 `~/.kimi-code/`，所以目标机器仍需已登录 Kimi Code CLI。
  - **浏览器 profile 不跟着走。** WebView2 的 profile 仍在
    `%LOCALAPPDATA%\com.shawnqi.quotatray`。`Sign in…` 窗使用 InPrivate 会话，
    关闭它或点 `Clear` 后不保留 console 登录态；主题、刷新间隔、选中的 tab、凭证和
    缓存都在上面那些文件里，不在浏览器存储中。该目录仍保存本机窗口的浏览器缓存；
    从旧版（登录窗未使用 InPrivate）升级后的首次启动会一次性清理旧 profile，所以
    便携模式仍不是「在宿主机上零残留」的承诺。
- **开机自启**：*Settings → Launch at Windows startup* 只写
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，仅当前用户。值里是 exe 路径；
  目录搬走后，下一次启动会自动修回当前路径（健康的值不动）。
- **更新**：*Settings → App* 显示当前版本以及是否有新版本，**Open release page**
  直接打开那个 Release。下载新 exe 覆盖旧的即可——本程序只做检查，不会自己下载或打补丁
  （也没有安装器给它跑）。已知有新版本时，面板 wordmark 旁会出现 `Update` 徽标、托盘
  tooltip 会多一行提示；装上最新版后两者都会消失。
- **清空本机数据**：*Settings → App → Local data → Clear local data…* 会先弹出确认框
  逐项列出范围。确认后 Quota Tray 关闭，由一个独立 helper 等应用退出后再动手：普通模式
  删除 `%APPDATA%\QuotaTray`（含 `shared\`）、WebView2 profile
  `%LOCALAPPDATA%\com.shawnqi.quotatray` 与 `QuotaTray` 启动项；便携模式只删 exe 同级
  的七个应用文件（`settings.json`、`deepseek-credentials.json`、
  `deepseek-endpoints.json`、`deepseek-models.json`、`kimi-usage.json`、
  `deepseek-cache.json`、`webview.log`）及其 `.tmp-<pid>` 残留、同一个 WebView2 profile
  （与同一 Windows 账户下使用同一应用标识的其他 Quota Tray 副本共用，它们下次启动只重建
  缓存），以及仅在指向当前 exe 时的 `QuotaTray` 启动项。保留 `QuotaTray.exe`、
  `portable.dat`、exe 旁的其他文件、普通模式的 `%APPDATA%\QuotaTray`（便携模式本身不写）
  和 `%USERPROFILE%\.kimi-code`。普通模式会删掉与其他 Quota Tray 构建共用的
  `shared\` 凭证，那些构建需要重新登录。helper 窗口逐项显示真实结果，失败项会点名原因并
  提供 `Try again`。不提供卸载器，也绝不删除 exe 本身。（确认框与范围契约见
  [PLAN.md](PLAN.md) §5.5。）
- **从 DeepSeek Planbar 迁移**：Quota Tray **不会读取或导入** DeepSeek Planbar 的
  `~/.deepseek-planbar/credentials.json`。如果 Quota Tray 还没有自己的凭证，也没有设置
  `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` 环境变量，请在设置窗 `Sign in…` 或手工
  粘贴；旧应用的文件保持原样，不受影响。
- exe 未签名，首次运行 SmartScreen 可能提示（*More info → Run anyway*）。

### 数据来源

| 数据 | 来源 |
| --- | --- |
| Kimi 套餐窗口、Extra Usage | `GET https://api.kimi.com/coding/v1/usages`，带 Kimi Code OAuth token |
| Kimi 缓存 / 解码 | 本机 CLI 会话日志（`~/.kimi-code/sessions/…`），所以标签写 `local` |
| Kimi CLI 版本 | `kimi --version`，更新标记来自官方 changelog |
| Quota Tray 版本 | 自身的构建版本号，与本仓库最新已发布 Release 在 GitHub API 上比对 |
| DeepSeek 余额 | `GET https://api.deepseek.com/user/balance`，带 API Key |
| DeepSeek 用量 | 平台控制台的用量接口，带登录窗捕获的浏览器 token |
| DeepSeek 模型名 | `GET https://api.deepseek.com/models`（拿不到时回落内置表，再回落原始 id） |

两边的口径不同，界面上也写明了：DeepSeek 用量是**账号级**（平台控制台聚合），
Kimi 的缓存 / 解码是**本机**数字。Kimi 的额度接口本身没有任何 token 数据。

### 隐私

- Kimi token 只读，只发给 `api.kimi.com`（Bearer）。
- DeepSeek 凭证存在 `%APPDATA%\QuotaTray\shared\deepseek-credentials.json`（便携模式则在
  exe 同级），值用 Windows DPAPI 加密、以 `dpapi:` 前缀标记，键名保持可读。
  换个 Windows 账号拷过去解不开——这是有意的。
- `Sign in…` 窗加载 `platform.deepseek.com`，是临时 **InPrivate** WebView2 窗，且
  **不给该页面任何 Tauri IPC 命令面**；只捕获 console 自己同源请求的
  `Authorization: Bearer …` 作为候选 token，关闭窗口或 `Clear` 会结束该 console
  会话。被取消的捕获导航还会携带脱敏后的 `usage` 请求 URL 形状与 `x-app-version`
  用于端点学习，但不会带出原始 `Authorization` 头。候选 token 必须先通过一次真实
  请求验证才会替换已存凭证。
- 不记录 token、密钥、对话内容：`webview.log` 与本机用量索引只有计数与状态，
  里面没有它们，`--test-*` 也只打印状态。
  程序只访问 `api.kimi.com`、`api.deepseek.com`、`platform.deepseek.com` 与
  `moonshotai.github.io`（Kimi Code changelog），以及两条匿名的版本检查所走的
  GitHub API（Kimi CLI 的，和它自己的），没有遥测端点。

### 命令行自检

这些参数在单实例互斥锁**之前**处理，所以托盘里已有实例时也能跑：

| 命令 | 输出 |
| --- | --- |
| `QuotaTray.exe --test-fetch` | 拉一次 Kimi 额度，JSON 到 stdout |
| `QuotaTray.exe --test-deepseek [--verbose]` | 拉一次 DeepSeek 余额与用量，JSON；`--verbose` 把端点、凭证来源、聚合过程打到 stderr |
| `QuotaTray.exe --test-update` | 一行：`local=… latest=… updateAvailable=… checkFailed=…` |
| `QuotaTray.exe --test-app-update` | 一行：本应用的 `current=… latest=… updateAvailable=… checkFailed=…`（需联网；离线时 `checkFailed=True`） |
| `QuotaTray.exe --test-usage` | Kimi 本机用量扫两遍（先走树、再只 stat 增量），两遍请求数必须一致 |
| `QuotaTray.exe --test-ui` | 构造四个窗口并打印 `… OK` |
| `QuotaTray.exe --test-cleanup` | 在 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 下的夹具上跑一遍本地数据清理（普通模式用 `QUOTA_TRAY_APP_DATA_DIR`，便携模式用复制到夹具内、旁有 `portable.dat` 的 exe）并输出 JSON；该根缺失或未覆盖全部删除目标时以 `isolation-required` 拒绝且不删任何东西；永不触碰 HKCU |
| `QuotaTray.exe --test-login [--verbose]` | 凭证来源 + 一次真实验证 + 登录窗捕获通道的 probe |

都不会打印 token 或 API Key。设 `QUOTA_TRAY_APP_DATA_DIR` 可跑一个完全不碰真实配置
的隔离实例。`--test-cleanup` 要求 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向一个包含全部删除目标的
已存在目录，否则拒绝；它只删该夹具内的路径，并跳过注册表步骤。

### 从源码构建

前置：Node 22.18+（前端测试用 Node 自带的 TypeScript 类型擦除）、Rust stable（MSVC）、
Visual Studio C++ 生成工具、WebView2 运行时。

```bash
npm install
npm run dev              # 只跑前端（Vite）
npx tauri dev            # 完整应用
npx tauri build          # 产物：src-tauri/target/release/quota-tray.exe
npx tsc --noEmit         # npm run build 不做类型检查
npm run test:frontend    # 前端纯逻辑测试；先设 TZ=Asia/Shanghai
cargo test --manifest-path src-tauri/Cargo.toml   # 只覆盖纯逻辑
```

debug 版 `cargo build` 不内嵌前端（它指向 Vite dev server），所以只有
`npx tauri dev` 与 release 版能渲染界面；`--test-*` 两种都能跑。

`npm run test:frontend` 断言的是本地时间行为，跑之前设 `TZ=Asia/Shanghai`
（PowerShell：`$env:TZ='Asia/Shanghai'`）；`scripts/gates.sh` 与 CI 已经代设。

```bash
PYTHONUTF8=1 python demo/build_ui_demo.py      # 所有窗口合成一页
PYTHONUTF8=1 python demo/make_readme_shots.py  # 生成上面的截图
```

### 已知边界

- 仅 Windows。托盘菜单、DPAPI 存储与 WebView2 登录窗都是 Windows 专属。
- DeepSeek 用量来自平台控制台的内部接口，不是公开 API。路径或响应形状变化时，
  程序会依次试候选端点、从登录窗学习新端点，都失败则显示明确的失败提示，
  不会把错数字当对的显示。
- DeepSeek 余额需要 API Key：登录网页会话不暴露余额接口。
- 拉取失败时保留上一次成功的数据并显示 `Fetch failed`；全程序不弹任何错误对话框。

### 许可证与来源

MIT，见 [LICENSE](LICENSE)。Quota Tray 合并了两个此前的 MIT 项目
（`kimi-planbar-tray` 与 `deepseek-planbar`），完整归属链见 [NOTICE](NOTICE)。
非官方工具，与 Kimi（月之暗面）和 DeepSeek 均无关联。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
