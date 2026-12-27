# Security Policy / 安全策略

English | [中文](#安全策略)

## Supported versions

Only the latest release receives security fixes. There is no long-term branch.

| Version | Supported |
|---|---|
| latest tag | ✅ |
| older tags | ❌ (upgrade first) |

## Reporting a vulnerability

Please use GitHub's **private vulnerability reporting** (Security tab → *Report a
vulnerability*). Do **not** open a public issue or discussion for a security matter, and do
not paste credentials into one.

## What this app touches

The threat model is small on purpose; these are the boundaries worth checking.

- **Kimi credentials** are read only from `~/.kimi-code/` (`credentials/kimi-code.json` or
  `api_key` in `config.toml`) and sent as a Bearer token to
  `https://api.kimi.com/coding/v1/usages` — nowhere else, never logged.
- **DeepSeek credentials** live in `shared_dir()/deepseek-credentials.json`
  (`%APPDATA%\QuotaTray\shared`; portable mode: the exe directory), values sealed
  with Windows DPAPI (`dpapi:` prefix, keys readable). They are sent only to
  `api.deepseek.com` and `platform.deepseek.com`. A DPAPI blob does not decrypt under
  another Windows account — that is intentional. Quota Tray does **not** read,
  import or write DeepSeek Planbar's legacy
  `~/.deepseek-planbar/credentials.json`. Stored credentials come from the
  sign-in window, the paste fields, or the `DEEPSEEK_API_KEY` /
  `DEEPSEEK_USER_TOKEN` environment variables (which `Clear` cannot remove).
- **The DeepSeek sign-in window** loads `platform.deepseek.com` in a temporary
  **InPrivate** WebView2 session and is given **no** Tauri IPC surface. Closing the
  window or `Clear` discards that console session; the first launch after upgrading
  from a pre-InPrivate build clears the legacy shared profile once. Only the console
  document's own same-origin `Authorization: Bearer …` headers are candidates — a
  `Bearer` header on a fetch/XHR to any other origin is ignored before verification.
  The cancelled capture navigation also carries the sanitized `usage` request URL
  shape and `x-app-version` needed for endpoint learning, never the raw
  `Authorization` header. Every capture must carry the per-window nonce the host
  injected — it lives in the hook's closure, not on `window`, so a frame that
  navigates to the scheme on its own cannot produce it. The token is verified with a
  real request before it replaces the stored one.
- **The app windows** (panel, settings, skills, tray menu) are local pages and each gets
  its own application-command surface: `src-tauri/permissions/app.toml` defines the
  per-window command sets and `src-tauri/capabilities/*.json` grant each window only the
  set its page calls. The cleanup helper window (`cleanup`, created only by a
  `--cleanup-helper` process) is the fifth command surface: `cleanup_state` / `cleanup_run`
  / `cleanup_height` / `cleanup_close` / `cleanup_open_app`, no arbitrary paths or
  arguments, because the deletion plan is computed in Rust from fixed locations and the
  mode. Tauri 2 enforces that ACL for the app's own commands as well, and
  `scripts/check_command_acl.py` keeps the two sides in step, failing the build when a
  page invokes a command its capability does not grant. The sign-in window has no
  capability at all. The boundary that matters is the one above — remote content never
  gets a command surface — so anything that would let untrusted text reach those pages as
  markup would be a real finding.
- **Local-data cleanup** (`Settings → App → Clear local data…`) only deletes Quota Tray's
  own data after a confirmation: `%APPDATA%\QuotaTray` (with `shared\`), the WebView2
  profile `%LOCALAPPDATA%\com.shawnqi.quotatray`, and the HKCU Run value `QuotaTray` in
  normal mode; in portable mode only the seven whitelisted app files beside the exe plus
  their `.tmp-<pid>` leftovers, the shared profile, and the Run value only when it
  provably points at the current exe. The helper runs the same exe after the main process
  exits, must hold `QuotaTray.SingleInstance` before deleting anything, uses a throwaway
  WebView2 profile under `%TEMP%`, never touches `QuotaTray.exe`, `portable.dat`, other
  files beside the exe, `%APPDATA%\QuotaTray` in portable mode or `%USERPROFILE%\.kimi-code`,
  and refuses any directory target that contains the running exe (compared
  case-insensitively and on canonical paths). `--test-cleanup` requires
  `QUOTA_TRAY_CLEANUP_TEST_ROOT` to contain every deletion target and otherwise refuses
  (`isolation-required`) without deleting anything; it never touches HKCU. Anything that
  lets cleanup delete outside those targets is a real finding.
- **No telemetry, and no automatic install of anything.** The app makes two unrelated
  version checks, each a plain anonymous GET carrying nothing about the user or this
  machine: one compares the local Kimi CLI version with its own latest release, the other
  compares Quota Tray's build with this repository's latest published release. Neither
  downloads or executes anything — a newer version only draws a line and a link in the
  settings sheet, and the update itself is the user replacing the portable exe.
- **Autostart and settings** write HKCU and the config directory only. The app never asks
  for elevation and never writes HKLM.
- Logs (`webview.log`, the local usage index) record counts and states — never tokens,
  keys or message content. One autostart-repair line records the local path it replaced;
  log files stay on this machine and the app never uploads them.

## Examples worth reporting

- A token or API key leaving the machine, or landing in a log, a cache or a crash report.
- The sign-in window gaining any IPC/command surface, or capturing anything beyond the
  candidate token.
- Path handling that lets a crafted config, session log or credential file read or write
  outside its directory.
- Privilege escalation attempts, or writes outside HKCU / the config directory.

Out of scope: vulnerabilities in upstream dependencies (report them upstream) and purely
visual problems (a normal issue is fine).

---

# 安全策略

[English](#security-policy) | 中文

## 支持版本

仅最新 Release 接受安全修复，没有 LTS 分支。

| 版本 | 支持 |
|---|---|
| 最新 tag | ✅ |
| 更早的 tag | ❌（请先升级） |

## 报告漏洞

请使用 GitHub 的**私密漏洞报告**（Security 标签页 → *Report a vulnerability*）。安全
问题**不要**开公开 issue 或 Discussion，也不要把凭证贴进任何 issue。

## 这个程序会碰什么

威胁模型刻意做得很小，以下是值得核对的边界。

- **Kimi 凭证**只从 `~/.kimi-code/`（`credentials/kimi-code.json` 或 `config.toml` 的
  `api_key`）读取，只作为 Bearer token 发往
  `https://api.kimi.com/coding/v1/usages`，不外发、不写日志。
- **DeepSeek 凭证**存在 `shared_dir()/deepseek-credentials.json`（`%APPDATA%\QuotaTray\shared`；便携模式则是 exe 目录），值经 Windows DPAPI
  加密（`dpapi:` 前缀，键名明文），只发往 `api.deepseek.com` 与
  `platform.deepseek.com`。DPAPI 密文换一个 Windows 账号解不开——这是有意的。
  Quota Tray **不读取、不导入、不回写** DeepSeek Planbar 的旧版明文文件
  `~/.deepseek-planbar/credentials.json`。已存凭证来自登录窗、手工粘贴，或
  `DEEPSEEK_API_KEY` / `DEEPSEEK_USER_TOKEN` 环境变量（`Clear` 不会移除它们）。
- **DeepSeek 登录窗**加载 `platform.deepseek.com`，使用临时 **InPrivate** WebView2
  会话，且**不给**该页面任何 Tauri IPC 命令面；关闭窗口或 `Clear` 会丢弃该 console
  会话，从旧版（登录窗未使用 InPrivate）升级后的首次启动会一次性清理旧的默认
  profile。只把 console 文档自己同源请求的 `Authorization: Bearer …` 当作候选
  token——发往其他 origin 的 fetch/XHR 的 `Bearer` 会在验证前被忽略。被取消的捕获
  导航还会携带脱敏后的 `usage` 请求 URL 形状与 `x-app-version` 用于端点学习，但不会
  带出原始 `Authorization` 头。每次捕获还必须携带宿主注入的 per-window nonce（保存在
  hook 的闭包里而不是 `window` 上，非注入帧自行导航到该 scheme 无法伪造）。候选 token
  必须先通过一次真实请求验证才会替换已存凭证。
- **本地数据清理**（*Settings → App → Clear local data…*）在确认后只删 Quota Tray 自己的数据：普通模式删 `%APPDATA%\QuotaTray`（含 `shared\`）、WebView2 profile `%LOCALAPPDATA%\com.shawnqi.quotatray` 与 HKCU Run 值 `QuotaTray`；便携模式只删 exe 同级白名单里的七个应用文件及其 `.tmp-<pid>` 残留、共享的 WebView2 profile，以及仅在可证明指向当前 exe 时才删的 Run 值。helper 由同一 exe 在主进程退出后运行，删除前必须取得并持有 `QuotaTray.SingleInstance`，自己的 WebView2 profile 放在 `%TEMP%`；绝不触碰 `QuotaTray.exe`、`portable.dat`、exe 旁其他文件、便携模式下的 `%APPDATA%\QuotaTray` 或 `%USERPROFILE%\.kimi-code`，并拒绝任何包含运行中 exe 的目录目标（大小写不敏感并比对规范化路径）。`--test-cleanup` 要求 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 包含全部删除目标，否则以 `isolation-required` 拒绝且不删任何东西；永不触碰 HKCU。任何能让清理删到这些目标之外的缺陷都是真实问题。
- **没有遥测，也没有任何自动安装**。程序做两次互不相干的版本检查，各自都是一次匿名 GET，
  不带任何用户或本机信息：一次比较本机 Kimi CLI 版本与它自己的最新 release，另一次比较
  Quota Tray 自身的构建版本与本仓库最新已发布的 release。两者都不下载、不执行——有新版本
  只在设置窗里多一行字和一个链接，更新这件事由用户替换便携 exe 完成。
- **自启与设置**只写 HKCU 和配置目录，永不请求提权，永不写 HKLM。
- 日志（`webview.log`、本机用量索引）只记计数与状态，不含 token、密钥或对话内容；
  autostart 自愈的那一行会记录被替换的本地文件路径——日志只留在本机，程序不上传。

## 值得报告的问题

- token 或 API key 离开本机，或被写进日志、缓存、崩溃报告。
- 登录窗获得任何 IPC/命令面，或捕获了候选 token 之外的东西。
- 路径处理缺陷：构造过的配置、会话日志或凭证文件能读写其目录之外的路径。
- 提权企图，或写到 HKCU / 配置目录之外。

不在范围内：上游依赖自身的漏洞（请报给上游）；纯视觉问题（开普通 issue 即可）。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
