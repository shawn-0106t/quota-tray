# 独立审查员原始关闭消息（M2 / M3 / M1 修复，原文未改）

审查员：`tauri-fix-reviewer`（provider `dsh-opencode-go`，model `deepseek-v4.1-flash`，reasoning effort `max`）

---

## 第一次关闭消息

## 独立只读审查结果（基线 581016e + 当前未提交改动）

**Verdict：Approve（未发现阻断性 / Medium 及以上缺陷；仅 3 条 Low 级边界项，均不构成本次修复的阻断）**

严格只读完成：审查前后 `git status` 一致，未 `add/commit/format`，未运行 `quota-tray.exe` / `--test-*`。

---

### 一、已证实发现（均为 Low，无 High/Medium/Critical）

#### L1 — `fetch` 的两种标准 `HeadersInit` 形状不会被捕获（既有缺口，本 diff 未引入、也未回归）
- 位置：[`src-tauri/src/login.rs:645-653`](../../../src-tauri/src/login.rs#L645-L653)
- 触发条件：console 同源调用 `fetch(url, { headers: [['Authorization', 'Bearer …']] })`（sequence-of-pairs，WHATWG 标准 HeadersInit），或传普通对象但键名大小写不是 `Authorization`/`authorization`（如 `AUTHORIZATION`）。分支 `typeof headers.get === 'function'` 为假后只读 `headers.Authorization || headers.authorization`，数组和变体键名均取不到。
- 实际影响：该次同源请求的 Bearer 不会成为候选 token（**漏捕获，不泄露**；`localStorage` 兜底与后续请求仍可能补齐）。改前代码同样是 `headers.Authorization || headers.authorization`，不是本次回归。
- 现有测试为何没抓到：`tests/frontend/login-hook.test.ts` 只用了带 `.get()` 的假 Headers 和 `Authorization`/`authorization` 两种普通对象；我另用真实 `Request`/`Headers` 在 node vm 里跑了注入源码：`Request+Headers` 同源→捕获、跨源→忽略、`init: { headers: new Headers() }` 同源→捕获、XHR `URL` 对象→捕获、同源 XHR re-open→捕获；而 sequence-of-pairs 和 `AUTHORIZATION` 普通对象确为 MISSED。
- 最小修复（可选）：取 header 前用 `new Headers(headers)` 归一（包 try/catch），或补 pair 数组遍历与大小写不敏感键查找。优先级低。

#### L2 — 回退旧版再升级时，一次性清理会被旧 marker 永久跳过
- 位置：[`src-tauri/src/login.rs:156-174`](../../../src-tauri/src/login.rs#L156-L174)（marker 存在即 return）、`:234-242`（成功后写 marker）
- 触发条件：升级到本构建（首次启动清理 + 写 `login-profile-cleanup.v1`）→ 回退运行 v1.0.9 等旧构建（旧登录窗仍把 console cookies/localStorage 写回默认 profile）→ 再次升级到本构建。此时 marker 已在，清理被跳过。
- 实际影响：仅"回退—再升级"路径下旧 console cookies 留在磁盘（隐私残留）；新版登录窗是 InPrivate，**不会**读取该 profile，因此不存在"重开即被再次捕获"或 token 泄露。全新安装、普通升级、便携模式、测试 override 均不会触发。
- 现有测试为何没抓到：M1 的 Windows/WebView2 路径没有自动化测试。
- 最小修复（可选）：marker 名带版本号（如 `.v2`）或在旧构建忽略该 marker 的前提下改为每次发现 "profile 较新于 marker" 再清。

#### L3 — WebView2 Runtime < 101 时 `.incognito(true)` 静默失效，但 marker 仍会写入
- 位置：[`src-tauri/src/login.rs:104-108`](../../../src-tauri/src/login.rs#L104-L108)
- 依据：Tauri 2.12.7 `WebviewBuilder::incognito` 文档明示 Windows 需 Runtime ≥ 101.0.1210.39，更旧版本"does nothing"；wry 0.57.0 `webview2/mod.rs:397-423` 在 `env.cast::<ICoreWebView2Environment10>()` 失败时退回不带 options 的 `CreateCoreWebView2Controller`，`incognito` 被丢弃。本构建仍会在首次启动清理后写 marker，之后旧 profile 的 console 会话又会持久化，文档"关闭/Clear 即丢弃"不再成立。
- 实际影响：仅极旧 Evergreen Runtime 环境；2026 年实际风险很低。测试无法覆盖（不运行真实 WebView2）。
- 最小修复（可选）：若需严谨，可在 marker 里记录 runtime 版本或在该分支不写 marker/在文档注明最低 Runtime。列 Low 边界，不阻断。

---

### 二、未证实 / 理论性（不计缺陷）
- `<base href>` 语义差：[`src-tauri/src/login.rs:599-606`](../../../src-tauri/src/login.rs#L599-L606) `isConsoleUrl` 以 `location.href` 而非 `document.baseURI` 解析相对 URL；若 console 文档带跨源 `<base>`，`fetch('/x')` 实际落到 base 源却判为同源。但 console 文档内脚本本就可直接调用 `window.__quotaTrayCapture`/fetch wrapper，无可证明的提权面；且无证据 console 使用跨源 `<base>`。纯理论。
- 文档措辞：CHANGELOG/SECURITY/README 写"从旧版升级后的首次启动清理"，代码实际对**全新安装**的首启也清理一次（无害的清缓存）；仅措辞不严谨，非功能问题。
- `REVIEW-PACK.md`（gitignored 旧快照）仍含旧 `settings.ts` 文案与旧 AGENTS 文案，属生成物、非交付文档。
- M3 的 Dependabot `ignore` 只忽略 `tauri` 一个 crate，未列 `tauri-runtime-wry` 等辅助 crate；即便它们被单独 bump，CI 的 `cargo build --locked` 会直接编译失败，不会出现"假绿"。
- Dependabot `ignore` 不作用于 security updates；安全更新仍可提 PR，但届时新门禁会把它判红，不会假绿。

---

### 三、逐项核对通过的结论（含证据）

**M1（InPrivate + 一次性清理）**
- `.incognito(true)` 传递链已读源码确认：tauri 2.12.7 `WebviewWindowBuilder::incognito` → `webview_attributes.incognito` → tauri-runtime-wry 2.12.5 `lib.rs:4745 .with_incognito(...)` → wry 0.57.0 `webview2/mod.rs:414 controller_opts.SetIsInPrivateModeEnabled(incognito)`。InPrivate 是按 controller 的内存 profile，关闭唯一 InPrivate webview 后丢弃；`close()` 走 `CloseRequested` 放行 → 真销毁（`lib.rs:830-851` 未 `prevent_close`）。`Clear`（`lib.rs:403-404`）同样 `login::close`，且先 bump epoch/clears、先擦凭据。
- `clear_legacy_profile_once` 只在普通 GUI `run()` 的 setup（`lib.rs:968`）调用；`run_headless_windows`（`--test-ui`/`--test-login`）不调用，且那两个路径 WebView2 data 目录是临时 `test_root`。普通实例带 `QUOTA_TRAY_APP_DATA_DIR` 时 `AppDirectoriesOverride::Root` 生效：tauri-utils `AppDirectoryOverrides.local_data` 即 `app_local_data_dir`，同时默认 webview data_directory 也取自它（tauri 2.12.7 `manager/webview.rs:562-564`），所以 marker 与 profile 始终同根、override 下不会碰真实 profile。
- 时机/窗口/profile：setup 后 3s 从 `["main","settings","skills","menu"]` 取第一个存在的窗口 → 其 controller 的 `Profile()`（默认 profile，四窗共享，无 `profile_name`）→ `ClearBrowsingDataAll` 清全 profile。不涉及登录窗（此时不会有）。
- 完成回调/marker：`done_tx`/`callback_tx` 两个 `Arc<Mutex<Option<oneshot::Sender>>>`；早退错误（CoreWebView2/接口转换失败、`ClearBrowsingDataAll` Err）经 `done_tx` 发 Err，成功只由回调 `callback_tx` 发 Ok；仅 `Ok(Ok(Ok(())))` 后 `write_atomic(&marker)`（该函数自带 `create_dir_all`）。超时 15s、sender 丢弃、失败、marker 写失败均**不写 marker** → 下次启动自然重试；`with_webview` 派发失败也仅记日志、不写 marker。无 Key 路径重复清理；进程内有 `marker.exists()` 双检；跨进程由单实例插件挡住。`with_webview` 闭包只在主线程取 controller 并异步发起 Clear，回调里只做短锁 + oneshot send，未见死锁/所有权风险。
- `--test-login` 的 probe fetch 用字符串 URL + `Authorization` 普通键，仍被过滤判为同源并触发 candidate，探针路径无回归。

**M2（hook 过滤）**
- `isConsoleUrl` 用 `new URL(String(target), location.href).origin === 'https://platform.deepseek.com'` 做完整 origin 比较；字符串、`URL` 对象（`String(input)`）、`Request`（`input.url`）三种 fetch 输入均覆盖；XHR 用 WeakMap 在 `open` 记录 URL、`setRequestHeader('authorization')` 时校验（含 `URL` 对象与同一 XHR 重新 `open`）。`learnUsage` 未改。跨源与前后缀仿冒（`platform.deepseek.com.evil.example`）均被忽略；`new URL` 与 fetch 同用 WHATWG 解析器，未找到 origin 规范化绕过。`deliver`/`__quotaTrayCapture` 的 `location.origin` 门槛未动。
- 测试确实执行**真实注入源码**：正则从 `login.rs` 取 `const HOOK_JS: &str = r#"\n([\s\S]*?)\n"#;` 全文，在 `node:vm` 里跑；我实跑 `node tests/frontend/run.ts` = **29 pass / 0 fail**（含 6 条新 hook 用例），`npx tsc -p tsconfig.test.json` exit 0。

**M3（门禁 + Dependabot）**
- `check_versions.py:185-189` 在五载体检查通过后、`--tag` 前执行 `check_tauri_compat()`；失败 stderr + exit 1。实跑 `python scripts/release/check_versions.py`：五载体全 ok，并输出 `Tauri JS/Rust compatibility: Rust tauri=2.12.7; @tauri-apps/api=2.12.5, @tauri-apps/cli=2.12.6  ok (major.minor 2.12)`，exit 0。另用 13 组入参直测 `tauri_compat_verdict`：crate 2.13 / api 2.13 / cli 2.13、缺 api、无 crate、两个不同 minor 的 tauri 包、带 `v` 前缀、`(missing)` 全部 fail-closed；正常、2-part、预发布后缀、空格容忍返回 True。`major_minor` 取前两段并 int 归一。
- 调用点确认：`scripts/gates.sh:24`（`set -euo pipefail`）、`.github/workflows/ci.yml:63`、`.github/workflows/release.yml:89`（`--tag`）。
- Dependabot：cargo `ignore` 新增 `dependency-name: "tauri"` + `update-types: [version-update:semver-minor, version-update:semver-major]`，npm 原 `>=2.13.0` 两条保留；语法符合 GitHub 文档（ignore 的 `update-types` 用 `version-update:semver-*`，groups 的 minor/patch 原样），YAML 结构正确（缩进 6 空格在 cargo `ignore:` 下）。未实际触发远端 Dependabot 运行验证，属未覆盖。

**自动化门禁实跑**
- `cargo fmt --check` → exit 0；`cargo clippy --all-targets --locked -- -D warnings` → exit 0；`python scripts/check_docs.py` → OK。
- `cargo test --locked` → **109 passed / 11 failed**；11 条失败全部是 `temp dir: Os { code: 5, kind: PermissionDenied, message: "拒绝访问。" }` 或同源 `NotFound`（沙箱临时目录限制，涉及 credentials/kimi_usage/skills/settings/deepseek 的既有 temp-dir 用例），**与本次 diff 无关**，非缺陷。

---

### 四、未覆盖项（如实声明）
- 未运行任何真实 GUI / 真实登录 / `--test-*`：InPrivate 实际丢弃 console cookies/localStorage、`ClearBrowsingDataAll` 实际清掉旧 profile、真实运行时写 marker，均仅由 Tauri/wry 源码 + WebView2 文档语义推演。
- 未做 `with_webview`/COM 回调的真实运行时执行（仅静态审所有权与调用路径；`cargo clippy`/`cargo test` 证明类型可达，但无法在本会话动态执行）。
- 未触发真实 Dependabot 以确认 `ignore` 生效；未用真实 2.13 锁文件跑整仓 CI（只对纯函数与当前锁文件实跑）。
- M1 仍无自动化回归测试（Windows WebView2 特有路径）；M3 新增函数也无签入的单测（本次由我 ad-hoc 调用验证）。

参考：[`REVIEW-TAURI-2026-12-19.md`](REVIEW-TAURI-2026-12-19.md) 的 M1/M2/M3 需求原文；Dependabot `update-types` 语义参考 [GitHub Dependabot options reference](https://docs.github.com/zh/code-security/reference/supply-chain-security/dependabot-options-reference)。

-from dsh

---

## 第二次关闭消息（增量复核）

## 增量只读复核结论（通过，未发现新问题）

**最终 Verdict：Approve。L1 已解决；本次增量未引入新的安全、功能或门禁回归。**

### 1) `captureBearerHeaders` — 通过（[`src-tauri/src/login.rs:637-665`](../../../src-tauri/src/login.rs#L637-L665)，调用点 `:679`）
- 入口先做 `if (!headers || !isConsoleUrl(target)) return;`；`fromHeader`（`:632-636`）仍二次校验 `isConsoleUrl(target)`，三条形状分支都走 `fromHeader(value, target)`，**没有绕开目标 origin 过滤的路径**。
- 用真实注入源码（node vm + 真 `Request`/`Headers`）复测：`[['Authorization', …]]` 同源→捕获；同形状跨源→忽略；仿冒域 `AUTHORIZATION` 大写→忽略；仅原型链上带 `authorization` 的对象→忽略（`hasOwnProperty` 生效）；真 `Request`+`Headers` 同源→捕获；普通 `Authorization`→仍捕获。
- 细节：plain object 的 getter 抛错会冒到 fetch wrapper 的 `try/catch`（`learnUsage` 跳过、原 fetch 照发），与改前对 `headers.get` 的模式相同，非新增风险；pair 元素为 null 时 `String(pair[0])` 不匹配，安全。

### 2) 测试增量 — 通过（[`tests/frontend/login-hook.test.ts`](../../../tests/frontend/login-hook.test.ts)）
- 新用例 `sequence-of-pairs and mixed-case plain HeadersInit shapes are captured` 存在，使用两个独立 token 并断言 `fetchCalls.length === 2` 与两次 token 顺序；URL-object 用例保留。
- 实跑 `node tests/frontend/run.ts` → **tests 30 / pass 30 / fail 0**；`npx tsc -p tsconfig.test.json` exit 0；`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings` 均 exit 0。

### 3) WebView2 Runtime ≥ 101.0.1210.39 文档 — 通过
- `README.md:44-47`（英文 Requirements）与 `README.md:230-232`（中文运行要求）、`PLAN.md:139` 已补说明，措辞与 Tauri 2.12.7 `WebviewBuilder::incognito` 的官方平台说明一致，只声明要求、不再暗示旧 Runtime 下 InPrivate 生效。`python scripts/check_docs.py` → OK。

### 4) `check_versions.py` em dash 改动 — 通过
- diff 仅剩提示串 `…}; upgrade the Rust tauri crate and …` 由 em dash 改 ASCII 分号，无逻辑变化；实跑 `python scripts/release/check_versions.py` exit 0，兼容行输出正常。

### 残余与未覆盖（同上一轮，不阻断）
- L2（回退旧版再升级 marker 残留）按你们结论作为已接受的低风险残余记入交付说明。
- 未动态执行真实 GUI / WebView2（InPrivate 丢会话、`ClearBrowsingDataAll` 清旧 profile、marker 落盘仍为源码+框架文档推演）；`<base href>` 理论差异仍为未证实项；M1 无自动化回归测试。
- 本轮全程只读，复核前后 `git status` 仍为 11 个已修改 + 3 个未跟踪条目，未修改任何文件。

-from dsh

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
