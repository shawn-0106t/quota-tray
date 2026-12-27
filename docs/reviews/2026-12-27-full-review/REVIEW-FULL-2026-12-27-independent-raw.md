# Quota Tray 2026-12-27 全量独立审查报告

> 归档说明：独立只读审查员 `full-reviewer` 在 `b9d0565`（分支 `feat/clear-local-data`，PR #80）给出的完整报告原文。仅把本机仓库绝对路径链接重写为仓库相对链接（`../../../…`），文末按归档约定追加 dsh badge；正文其余文字未改。

## Verdict

**Request Changes** — 核心实现总体成立，未发现 Critical/High；但 helper 启动失败时主进程仍会退出，清理可能静默未执行且无任何界面回执（IR-01，Medium）。其余为 Low 级契约、文档与测试覆盖缺口。

| ID | Severity | 主题 |
| --- | --- | --- |
| IR-01 | Medium | helper 就绪前主进程已退出；helper 构建/初始化失败无回执且清理静默不执行 |
| IR-02 | Low | `make_review_pack.py` 的 `SECTIONS` 漏掉全部 cleanup 新文件及关键脚本/测试 |
| IR-03 | Low | `credentials::load()` 在 env 命中前先迁移文件，违反“环境变量优先时不读不写文件” |
| IR-04 | Low | 临时目录清扫会删除仍存活超过 10 分钟的 helper 的 WebView2 profile |
| IR-05 | Low | `local_data_info` 失败提示使用红色故障样式，PLAN 要求中性提示 |
| IR-06 | Low | PLAN §4 / T11 仍记录加入 Local data 之前的 settings 高度 |
| IR-07 | Low | 自检文档未随 `--test-cleanup` 与第五个窗口同步 |
| IR-08 | Low | runtime smoke 未端到端覆盖“夹具根存在但不覆盖全部目标”的拒绝分支 |

## 审查对象与证据

- 仓库：`kimi-deepseek-quota-dashboard`（仓库根）
- 分支：`feat/clear-local-data`
- HEAD：`b9d05654de88e8a3b87ad72bfeda33dc37aebefa`（`b9d0565`）
- 基线：`main` / `origin/main` `f973676`；`954cab1..HEAD` 共 20 个提交、87 个文件、`+10765 / -836`。
- 审查前后 `git status --porcelain`：均为空（工作树干净）。未修改任何受追踪或未追踪仓库文件；临时审查产物均写系统 `%TEMP%` 并已删除。
- 已读契约与背景：[AGENTS.md](../../../AGENTS.md)、[PLAN.md](../../../PLAN.md)、[HANDOFF.md](../../../HANDOFF.md)、[SECURITY.md](../../../SECURITY.md)、[CHANGELOG.md](../../../CHANGELOG.md) 的 `[Unreleased]` / `[1.0.11]`、[docs/SPEC.md](../../../docs/SPEC.md) 相关章节、[docs/README.md](../../../docs/README.md)、[docs/traps/README.md](../../../docs/traps/README.md) 及六个领域文件、[2026-12-27 清理审查归档](../../../docs/reviews/2026-12-27-local-data-cleanup/README.md)、[2026-12-20 全量审查归档](../../../docs/reviews/2026-12-20-full-review/README.md)、[README.md](../../../README.md)、[CONTRIBUTING.md](../../../CONTRIBUTING.md)、ADR / 实施记录及本轮变更的源码、脚本、测试与生成物。
- 未读取任何真实凭据目录，未触碰真实 HKCU、真实用户数据或真实 WebView2 profile。

## 本轮实际运行的只读检查

| 命令 | 结果 |
| --- | --- |
| `git status --porcelain`（审查前、审查后） | 两次均为空 |
| `git rev-parse` / `git log` / `git diff --shortstat 954cab1..HEAD` | 分支、HEAD、基线与 87 文件变更量确认如上 |
| `cargo test --locked --lib --offline`（`src-tauri`） | **150 passed, 0 failed** |
| `TZ=Asia/Shanghai npm run test:frontend` | **41 passed, 0 failed** |
| `npx tsc --noEmit`；`npx tsc -p tsconfig.test.json`；`cargo fmt --check`；`git diff --check` | 全部通过（无错误输出） |
| `python scripts/check_docs.py` | `OK: docs are consistent`（运行了真实 cargo 计数探针） |
| `python scripts/check_command_acl.py` | `OK: every invoke() ... and no window is granted an unused command` |
| `python demo/check_contrast.py` | **20/20 pairs pass** |
| `python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe` | **7 项 PASS**：no-token、DeepSeek 未配置、legacy Planbar ignored、usage、cleanup 无夹具根拒绝、normal、portable |
| 在 `%TEMP%` 构造“override 目标在 A、夹具根为无关的已存在 B”，运行既有 debug exe `--test-cleanup` | 退出码 1，`error:"isolation-required"`，`items: []`，受害 `settings.json` 原样保留；临时目录已清理 |
| 导入 `demo/build_ui_demo.py` 的 `build()` 到内存，与 `demo/ui-demo.html` 逐字符比较（未写文件） | **一致**：106197 字符，SHA-256 前缀同为 `5a1de9c8034b8760` |
| PIL 读取 `docs/screenshot-{light,dark}.png` | 均为 1200×845；crop 边界有效（暗色外环仅 1/255 的重采样差） |
| `python scripts/make_review_pack.py --out <TEMP>/...md` | 生成 1036 KB / 21676 行；`cleanup.rs`、`cleanup.ts`、`cleanup-view.ts`、`cleanup.json`、`runtime_smoke.py` 均无 `###` 内容节；临时文件已删除 |
| `npm audit --offline` | `found 0 vulnerabilities` |
| `cargo audit --file src-tauri/Cargo.lock --no-fetch` | exit 1：4 vulnerability（`h2 0.4.15`、`rustls-webpki 0.103.15`、`url 2.5.8`、`webpki-root-certs 1.0.9`）+ 9 warning；与已接受 IR-02 完全一致，未升级为 finding |
| 在 `%TEMP%` 用 `rustc` 编译小探针创建目录 junction（未改仓库） | `symlink_metadata`：junction `is_dir=false, is_symlink=true`；`remove_dir_all` 只移除 junction、不触碰目标；`remove_file` 报 OS error 5。用于核对目录护栏的 Windows 行为 |

## Findings

### IR-01 — Medium：helper 启动失败无回执，主进程已退出且清理可能完全没有执行

**位置**：[src-tauri/src/lib.rs:634-662](../../../src-tauri/src/lib.rs#L634-L662)、[src-tauri/src/cleanup.rs:1202-1211](../../../src-tauri/src/cleanup.rs#L1202-L1211)、[src-tauri/src/cleanup.rs:1358-1371](../../../src-tauri/src/cleanup.rs#L1358-L1371)、[src-tauri/src/main.rs:63-67](../../../src-tauri/src/main.rs#L63-L67)

**证据**

```rust
// lib.rs:645-660
if cleanup::spawn_helper(&exe, std::process::id(), &theme).is_err() { ... }
for window in app.webview_windows().values() { let _ = window.hide(); }
tauri::async_runtime::spawn(async move {
    tokio::time::sleep(Duration::from_millis(120)).await;
    handle.exit(0);
});
```

```rust
// cleanup.rs:1358-1370
match build {
    Ok(app) => { app.run(|_app, _event| {}); }
    Err(error) => {
        let _ = fs::write(temp_root.join("webview.log"), format!("cleanup helper: {error}\n"));
        return;
    }
}
```

**为何错**：`clear_local_data` 只把 `spawn_helper` 的 `CreateProcess` 成功当作“helper 启动成功”，随后无条件隐藏窗口并在 120 ms 后退出；helper 真正构建 WebView2 窗口、初始化临时 profile 的失败只写 `%TEMP%` 日志然后 `return`，没有退出码或 IPC 通知主进程。PLAN §5.5 要求“启动失败返回 `helper-start-failed`（应用保持运行、不删任何东西）”，并在 §5.5/§7 要求任何失败以 `failed` 项留在结果窗、不静默；当前只覆盖了创建子进程失败，未覆盖子进程就绪失败。

**影响**：当临时目录不可写/磁盘满、helper profile 初始化失败或 helper 启动阶段抛错/崩溃时，用户点击 `Clear data and exit` 后 Quota Tray 直接消失，既没有结果窗口，也没有任何错误提示；数据实际未删除，用户却可能以为已清空。日志仅在 `%TEMP%` 保留最多约 10 分钟，普通用户看不到。

**建议修复**：给 helper 增加可观测的就绪/失败握手（例如命名 event/pipe，或让主进程在退出前等待 helper 发出“窗口已建立并准备执行”信号，超时/失败则不退出并显示 `helper-start-failed`）；helper 初始化失败应返回非零退出码并由主进程捕获。至少不能让主进程在未确认 helper 存活时退出。

**验证状态**：代码路径证明；异常触发未做真实桌面/磁盘故障动态复现。

---

### IR-02 — Low：review pack 的 `SECTIONS` 未收录 cleanup 新文件与关键脚本/测试

**位置**：[scripts/make_review_pack.py:26-117](../../../scripts/make_review_pack.py#L26-L117)（对照 [scripts/make_review_pack.py:187-189](../../../scripts/make_review_pack.py#L187-L189)）

**证据**：`SECTIONS` 的 Rust 列表止于 `deepseek/parse.rs`，Frontend 列表只有旧的四个页面，capabilities 没有 `cleanup.json`，scripts 没有 `runtime_smoke.py` / `check_docs.py`，fixtures 没有 `kimi_usages_managed_mixed.json`。在 `%TEMP%` 实际生成 pack 后，以下内容节均不存在：

```text
cleanup.rs heading: False
cleanup.ts heading: False
cleanup-view.ts heading: False
cleanup.json heading: False
runtime_smoke.py heading: False
```

漏项至少包括：`src-tauri/src/cleanup.rs`、`src-tauri/capabilities/cleanup.json`、`cleanup.html`、`src/cleanup.ts`、`src/cleanup.css`、`src/cleanup-view.ts`、`src-tauri/tests/fixtures/kimi_usages_managed_mixed.json`、`tests/frontend/cleanup-view.test.ts`、`tests/frontend/quota-layout.test.ts`，以及更早的 `src/format.ts`、`src/view.ts`、`tests/frontend/*`、`scripts/runtime_smoke.py`、`scripts/check_docs.py` 等。脚本头部却声称 Contents 收录 “every reviewable file verbatim”。

**影响**：不依赖 `--diff-from` 的 pack 阅读者会完全看不到本轮最大新增模块 `cleanup.rs`（约 1900 行）、前端 helper 与 ACL，造成虚假覆盖感和审查遗漏；Lead 也明确确认了该事实。

**建议修复**：将新增 cleanup 文件、cleanup capability、新 fixture、前端测试及上述脚本/纯模块/测试补入 `SECTIONS`，并加一个自检（例如检查 `src-tauri/src`、`src`、`capabilities`、`scripts`、`tests` 下未被显式排除的受追踪文件是否均在列表内）。

**验证状态**：已验证（实际生成 pack 输出并删除临时文件）。

---

### IR-03 — Low：`credentials::load()` 在 env 命中前执行迁移，违反“环境变量优先不读不写文件”

**位置**：`src-tauri/src/deepseek/credentials.rs:77-103`、`src-tauri/src/deepseek/credentials.rs:306-320`，契约 `PLAN.md:190`

**证据**

```rust
pub fn load() -> Credentials {
    migrate_to_shared();                  // 读取 private，必要时写 shared
    load_from(&shared_file(), &private_file(), env_value(...), env_value(...))
}
fn load_from(...) -> Credentials {
    if env_key.is_some() && env_token.is_some() {
        // Both present: env wins outright and no file is read (PLAN §5.2).
        return Credentials { ... Source::Env ... };
    }
```

`status()` 还无条件调用 `private_file()` 的 `file_holds_values`（第 181 行）。PLAN §5.2 写明环境变量“命中即用，不读也不写文件”。

**为何错**：当 `DEEPSEEK_API_KEY` 与 `DEEPSEEK_USER_TOKEN` 同时存在时，`load_from` 确实不读文件，但 `load()` 已先无条件调用 `migrate_to_shared()`：只要 pre-split `config_dir()/deepseek-credentials.json` 存在且 shared 不存在，就会读取并重写凭据到 shared。注释里的“no file is read”与实际调用顺序矛盾。该路径在 954cab1 已存在，PR #79 重写迁移/加载逻辑时未顺带修正。

**影响**：纯环境变量部署也会在首次运行时读取本地旧文件并生成 `shared/deepseek-credentials.json`；在只读共享目录/审计场景下产生非预期写盘或副作用，违反文档化优先语义。不泄露到网络，但非预期落盘。

**建议修复**：在 `load()` 开头先取两个 env 值，若二者都存在直接返回 `Source::Env`（不调用迁移）；`status()` 在 env 两半齐全时也不应读取 private 副本判断 `private_copy_holds_values`，或在文档中明确改口。

**验证状态**：代码路径证明；未调用真实 `load()` 以避免写入真实配置目录。

---

### IR-04 — Low：临时目录清扫会删除仍存活超过 10 分钟的 helper 的临时 profile

**位置**：`src-tauri/src/cleanup.rs:1220-1243`、`src-tauri/src/cleanup.rs:1312-1315`，相关假设见 `docs/traps/runtime-storage.md:49`、`docs/adr/0001-local-data-cleanup.md:58-61`

**证据**

```rust
// cleanup.rs:1224-1242
let now = SystemTime::now();
for entry in entries.flatten() {
    if !name.to_string_lossy().starts_with(HELPER_TEMP_PREFIX) { continue; }
    let stale = now.duration_since(meta.modified()).map(|age| age > STALE_HELPER_TEMP_AGE)...
    if stale { let _ = fs::remove_dir_all(entry.path()); }
}
// cleanup.rs:1312-1313
pub fn run_helper(...) {
    sweep_stale_helper_dirs();
```

**为何错**：清扫只按 `%TEMP%/quota-tray-cleanup-*` 目录的 mtime 判断超过 10 分钟，并在 helper 取得单实例互斥锁**之前**执行。注释/ADR 称“a live helper's profile ... is never that old”，但 helper 结果窗口会一直保留且互斥锁一直持有，用户可以让它打开超过 10 分钟；此时再启动第二个 `--cleanup-helper`（例如手动运行该参数），新 helper 会在等待互斥锁前把旧 helper 的活跃 WebView2 profile 当作陈旧遗留删除（被锁文件可能留下，但未锁文件会被删）。

**影响**：触发面窄（需活跃 helper 超过 10 分钟且再次启动 helper），但会破坏仍存活 helper 的临时 profile/页面资源，属于清扫策略的真实错误假设。

**建议修复**：目录名中的 `<pid>` 可用来判断进程是否仍存活，存活则跳过；或在取得单实例锁后再清扫，并只处理确认无进程占用的目录。

**验证状态**：代码路径证明；未在真实桌面动态复现。

---

### IR-05 — Low：`local_data_info` 失败时显示红色故障样式，PLAN 要求中性提示

**位置**：`settings.html:155`、`src/settings.css:253-255`、`src/settings.ts:373-388`，契约 `PLAN.md:255`

**证据**

```html
<div class="note bad" id="local-data-error" role="status" hidden></div>
```
```css
.note.bad { color: var(--danger); }
```

**为何错**：PLAN §5.5 明确规定 `local_data_info` 失败时“只在按钮下方给中性提示”；实际元素固定带 `bad` 类，渲染为 `--danger` 红色。前端 catch 只改文字和 `hidden`，从未移除 `bad`。

**影响**：把所有本地数据详情读取失败（包括后端暂时不可用）呈现为红色故障，违背刚写入的 §5.5 文案契约，也与“中性引导”的设计意图不一致；视觉/状态语义误导，非功能阻断。

**建议修复**：为 `local-data-error` 去掉 `bad` 类或改用中性 `note` 样式（保留 `role="status"`），并确认选择器 `.local-data .local-bad` 的用途后清理死样式。

**验证状态**：代码与样式已验证。

---

### IR-06 — Low：PLAN §4 / T11 仍记录加入 Local data 之前的 settings 高度

**位置**：`PLAN.md:143`、`PLAN.md:151`、`docs/traps/window-ui.md:18`；实际测量记录见 `HANDOFF.md:34` 与 `docs/plans/2026-12-27-cleanup-local-data.md:39`

**证据**：PLAN §4 仍写 `当前 756，展开手工粘贴约 921`，§4 正文仍写 `内容 756 ... 窗口 812`；T11 仍写 `sheet's content (756px collapsed, ~921px with the manual-paste block open)`。而本轮实施记录明确记录新测量：`settings card 863 / window 919`，且 `demo/ui-demo.html` 已由脚本重生并与当前源码同步（本次内存重建比对一致）。

**为何错**：加入 `Local data` 区块后收起态内容 / 窗口高度已从 756 / 812 增至 863 / 919；PLAN 是行为/设计契约，T11 是验收用 trap 证据，二者仍是旧数字，且旧“约 19px 余量”的解释也不再成立。展开态约 921 同样必然过时，需重新测量而非沿用。

**影响**：后续改设置窗布局、计算工作区上限或写文档时会基于错误基线判断是否溢出；不影响当前运行行为。

**建议修复**：把 PLAN §4 与 T11 更新为最新实测：收起态 card 863 / window 919；对展开态重新用同页 CDP 测量后写入（不要直接猜增量）。也可删除易过期的具体数字，改为指向 `demo/heights.py` 与实施记录。

**验证状态**：已对照 HANDOFF、实施记录与生成物同步；本次未重跑浏览器高度测量（本机既有 Edge `--dump-dom` 已知问题）。

---

### IR-07 — Low：自检文档未随 `--test-cleanup` 与第五个窗口同步

**位置**：`CONTRIBUTING.md:56`、`CONTRIBUTING.md:192`、`README.md:169`、`AGENTS.md:142`；实现见 `src-tauri/src/lib.rs:1264-1268`、`src-tauri/src/cleanup.rs:1335`

**证据**

- CONTRIBUTING 英文：“only `--test-usage` and `--test-ui` run offline”；中文：“只有 `--test-usage` 和 `--test-ui` 可离线运行”。但同文件第 44 / 187 行已把 `--test-cleanup` 列为自检，且它不发网络请求、runtime smoke 在无网络条件下可跑通。
- README：“`--test-ui` builds every window”；AGENTS：“construct every window”。实际 `run_headless_windows` 只检查配置中的 `main` / `settings` / `skills` / `menu` 四个标签（`--test-login` 时额外 `login`），`cleanup` 窗口只在 `--cleanup-helper` 进程动态创建，不在 `--test-ui` 覆盖范围内。

**影响**：用户/维护者会误以为 `--test-cleanup` 需要网络，或误以为 `--test-ui` 已覆盖 cleanup helper 窗口，从而漏掉本地桌面验证；是文档准确性与测试边界认知问题。

**建议修复**：离线清单加入 `--test-cleanup`；把 README/AGENTS 的“every window”改为“the four app windows（`--test-login` 另建登录窗）”，并注明 cleanup helper 窗口需 `--cleanup-helper` 单独验证。

**验证状态**：文档与实现静态核对。

---

### IR-08 — Low：runtime smoke 未端到端覆盖“已有夹具根但未覆盖全部目标”的拒绝分支

**位置**：`scripts/runtime_smoke.py:225-249`、`scripts/runtime_smoke.py:256-283`；实现与单测见 `src-tauri/src/cleanup.rs:751-795`、`src-tauri/src/cleanup.rs:1880-1938`

**证据**：runtime smoke 的拒绝用例只 `pop("QUOTA_TRAY_CLEANUP_TEST_ROOT")`，验证“变量缺失”；normal 用例把 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 设成与目标相同的根，portable 用例也覆盖全部目标。现有 Rust 单测只调用纯函数 `test_fixture_is_isolated`，没有通过 `run_test` + 环境变量端到端验证“根存在但目标不落在根内”的分支。

**为何错**：`--test-cleanup` 在单实例之前分派，隔离检查是防止误删真实用户数据的唯一硬门槛；若未来接线回归成“只要根存在就授权”，`runtime_smoke.py` 的现有 refusal 用例（没设根）与纯函数单测都会继续通过。

**影响**：当前实现正确（我手工构造无关夹具根验证为 `isolation-required` 且零删除），但 CI 缺少该安全不变量的端到端回归保护。

**建议修复**：在 smoke 增加一个子用例：目标 override 根放在 A，`QUOTA_TRAY_CLEANUP_TEST_ROOT` 指向已存在的无关目录 B（或只覆盖 config 不覆盖 profile 的根），断言退出 1、`error=="isolation-required"`、A 中受害文件仍在。

**验证状态**：当前行为手工验证通过；问题为测试覆盖缺口。

## 重点区域的复核结论

1. **Kimi 月额度整合一致性**：`QuotaWindow { kind, percent, resetAt }` 已在 Rust 解析/IPC/`--test-fetch`/TS 类型/`quotaLayout`/托盘/测试间一致；运行时 grep 未发现 `fiveHour`/`week` 等旧字段残留（仅 cache week 与历史文档）。managed 判定、坏 ratio 整组失败、`limit_month_code` 不入卡、legacy 描述符单位和整组 last-good 均有实现与测试对应，未发现回归。
2. **PR #79 凭证链路**：legacy Planbar 读取代码已完全移除，runtime smoke 确实用 fake `~/.deepseek-planbar/credentials.json` 断言忽略且不留 shared 文件；DPAPI、两副本 Clear、`clear_landed` 原始 JSON 校验、`save_at` 失败语义基本成立。发现 IR-03（env 优先前仍迁移/读文件）。
3. **PR #80 cleanup helper**：`--wait-pid` 15 s 等待、取得并持有 `QuotaTray.SingleInstance`、`Open Quota Tray` 先释放锁再拉起、`Close`、临时 WebView2 profile、`app.windows.clear()`、panic 日志写 `%TEMP%`、无 `recovery::log`、`work_area_phys_silent`、普通/便携白名单与 `.tmp-<digits>`、Run 值 fail-closed、目录护栏、`app-cleanup` 精确五命令，均与 PLAN §5.5 / T43 对应。发现 IR-01（就绪失败静默退出）、IR-04（活跃临时目录被清扫）、IR-05（错误提示色彩）、IR-08（隔离拒绝 smoke 覆盖缺口）。`--test-cleanup` 无夹具根与已有根不覆盖目标两种拒绝均实测为 `isolation-required` 零删除。
4. **其它 954cab1..HEAD 改动**：`lib.rs`、`main.rs`、`panel.rs`、`settings.rs`、`state.rs`、`tray.rs`、前端类型/样式/生成器与依赖升级未发现功能回归；`demo/ui-demo.html` 可复现一致，截图尺寸/裁剪有效。`cargo audit` 的 4 个漏洞仍是已接受的 IR-02，`npm audit` 为 0。
5. **文档/脚本/契约漂移**：`check_docs.py` 通过，但其不检查高度数字、自检离线清单、`--test-ui` 窗口数或 review pack 覆盖，故未捕获 IR-02、IR-06、IR-07。`docs/reviews/README.md` 索引与实际归档目录一致；`docs/SPEC.md` 的 §16 窗口契约已同步。
6. **跨模块与 Windows 细节**：目录护栏大小写不敏感、拒绝 `.`/`..`（注：`Path::components()` 会规范化内部 `.`，契约字面要求未完全落到可观察行为，但同路径解析不造成删错）、canonical 检查与 exe 包含保护成立；winreg 0.56 对字符串做 UTF-16 解码而不展开 `REG_EXPAND_SZ`，因此 `%VAR%` 会保留并被 helper fail-closed 跳过；经临时 junction 实验确认 Rust 会把 junction 识别为 symlink 且 `remove_dir_all` 不跟随目标，而 helper 对目录型 link 走 `remove_file` 会得到 access denied（安全失败，不误删目标）。
7. **既有 accepted/deferred 项**：未重复报告 HANDOFF 的 L1–L4、IR-01..IR-04、deferred polish、明确不修项或 cleanup 初审的显式授权根残余；本轮未发现这些项在 `954cab1..HEAD` 内恶化或回归。

## 覆盖边界与残余风险

- 未重复运行 `bash scripts/gates.sh`、clippy、`npx tauri build`；Lead 已运行全门禁，本次只独立执行了上面列出的检查。
- 未启动真实 GUI/helper 窗口，未执行真实 `Clear local data`，未写或删真实 HKCU、`%APPDATA%`、`%LOCALAPPDATA%` 或 WebView2 profile；cleanup helper 的 UI 状态机、DPI/多屏、Alt+F4 和真实删除交接依赖静态审查、既有单测与归档记录。
- runtime smoke 使用的是工作区既有 `src-tauri/target/debug/quota-tray.exe`，本次未重新构建它；它证明该构建产物与夹具行为，源码正确性来自静态检查与 `cargo test`。
- IR-01、IR-03、IR-04 均为代码路径证明，未做故障注入动态复现；IR-01 的触发概率/具体失败场景属于窄条件，未将其升为 High/High。
- IR-06 的高度结论依据 HANDOFF / 实施记录中的 CDP 实测与本轮生成物同步检查；未在本次重新做浏览器高度测量。
- 现有 cleanup 单测中，`a_directory_target_containing_the_running_exe_is_refused` 的“大小写变体”用例会先被词法小写比较拦截，实际未走到 `canonicalize` 分支；`run_value_matching_handles_case_quotes_arguments_and_short_paths` 也未构造真实 8.3 短路径或 junction。本次用 `%TEMP%` 的独立 Rust 探针确认了当前 Windows 行为，但该自动化覆盖缺口未单列为 IR。
- `--test-cleanup` 的 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 是显式授权根（不是一次性目录证明），此前审查已记为设计残余；本轮不重复报告。
- 审查结束时再次运行 `git status --porcelain`，结果为空；工作树保持干净。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
