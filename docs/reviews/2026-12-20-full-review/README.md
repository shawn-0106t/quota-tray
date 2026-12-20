# 2026-12-20 全量 review — 静紫回退后重新发起

本目录是这一轮全量 review 的唯一入口。本轮只读，没有改源码或 lockfile。

> **处置决定（2026-12-20）**：用户决定不修本轮 4 条 Low；IR-01..IR-04 连同旧 L1–L4 均接受为已知遗留（accepted / won't fix），不再作为待办。下文证据与建议保留作历史参考。

## 一眼看状态

- **基线**：`main` / `954cab1`。**审查对象**：本地分支 `feat/kimi-blue-accent` 的 HEAD `242be79`（未 push，工作树干净）。
- **范围**：整个仓库 + 上轮未决项（用户 2026-12-20 确认）。`954cab1..HEAD` 的净差异只有 3 个文档文件（`HANDOFF.md`、`PLAN.md`、`docs/case-quota-tray-panel.md`）；UI / 图标代码已回到 `main` 的静紫版，蓝改版 `664dd5d` 只在历史里。
- **方式**：主审生成 `REVIEW-PACK.md`（`--diff-from 954cab1`，gitignored）；独立只读审查员 `full-reviewer-r2`（provider `dsh-opencode-go`，model `deepseek-v4.1-flash`，reasoning effort `max`，加载 `code-review` skill）；主审逐条复算并做补充验证。
- **结论**：**Approve**。独立审查员未发现 Critical / High / Medium；确认 **4 条 Low**（IR-01..IR-04），主审复核后全部成立。没有新的阻塞项。**4 条 Low 已经用户 2026-12-20 决定不修，接受为已知遗留。**

## 发现与处置

| ID | 级别 | 来源 | 问题 | 主审结论 / 状态 |
| --- | --- | --- | --- | --- |
| IR-01 | Low | 独立审查员 | 同时粘贴 API key + usage token 时，验证中点 Clear 只取消在途字段，前端继续提交第二项，usage token 仍会落盘 | **确认，已接受不修**（用户 2026-12-20；代码路径，未做 GUI 动态复现） |
| IR-02 | Low | 独立审查员（上轮 `cargo audit` 未决项） | `h2 0.4.15` 的 RustSec DoS 可经 reqwest 默认 HTTP/2 + ALPN 到达 | **确认，已接受不修**（用户 2026-12-20；未升级 lockfile） |
| IR-03 | Low | 独立审查员（= 上轮 F1） | 小尺寸图标与 `tray.png` 的 LANCZOS 通道 overshoot 让少量 alpha=255 像素低于 3:1（声明的名义色为 3.606） | **确认，已接受不修**（用户 2026-12-20）；不是“非预乘”造成 |
| IR-04 | Low | 独立审查员 | `demo/icon-demo.html` 的尺寸样本是 `render(256)` 的再次缩放，不是交付的原生 ICO 帧，掩盖部分 IR-03 | **确认，已接受不修**（用户 2026-12-20） |

### IR-01 — 双字段手工粘贴时，Clear 不能取消整个保存流程

- **位置**：`src/settings.ts:313-348`（循环与错误处理在 `:330-337`，只禁用 `btn-save-cred` 在 `:325-327`；`Clear` handler 在 `:408-434`）；`src-tauri/src/lib.rs:331`、`:345-354`、`:378-392`。
- **证据**：`saveCredentials()` 顺序 `await invoke('save_credential', …)` 两项；任一项 `cleared` 错误只进 `problems[]`，循环继续。Clear 先 `note_clear()` 再擦除凭据；第一项在 Clear 前开始、返回 `cleared`，但前端随后发起的第二项 `save_credential` 读到的是 Clear **之后**的 `clears` 代际，因此正常通过并保存。
- **触发**：Settings → DeepSeek → “Paste a credential instead” → 同时填 API key 与 usage token → `Save credentials`（`Verifying…` 中 `Clear` 仍可点）→ 在 API key 的余额验证返回前点 `Clear`。最终 API key 没保存，usage token 却重新落盘并触发刷新。
- **Why wrong**：违反 PLAN/AGENTS 的 Clear-wins 不变量（手工粘贴验证期间遇到 Clear 应返回 `cleared`，不能写回）。后端单次调用是对的；前端把一次用户保存拆成两个串行调用，却在第一项被 Clear 取消后替用户继续提交第二项。
- **主审**：复读上述路径，确认成立；定级同意 Low（触发面窄，但直接破坏隐私预期和明确契约）。未做 GUI 动态复现。用户 2026-12-20 决定不修，接受为已知遗留。
- **修复建议（未采纳）**：catch 到 `'cleared'` 时立刻 `break`，不再启动余下字段；更彻底是把两项保存合并为一个后端命令、一次 `clears` 快照，任一代际变化整体失败。加 mock `invoke` 的前端测试：第一项 `cleared` 后第二项不得被调用。不要用禁用 Clear 来修。

### IR-02 — `h2 0.4.15` 可达；其余 3 个 RustSec 按当前 Windows 调用图不可达

- **位置**：`src-tauri/Cargo.lock`（h2 0.4.15）、`src-tauri/Cargo.toml:22`；客户端入口 `src-tauri/src/deepseek/client.rs:52-61`、`src-tauri/src/quota.rs:96-105`、`src-tauri/src/update.rs:27-36`。
- **证据**：`cargo audit --file src-tauri/Cargo.lock --no-fetch` → exit 1：**4 vulnerability / 9 warning**。`cargo tree --locked -e features -i h2` 显示 `reqwest feature "default" → "http2" → hyper/http2 / hyper-rustls/http2 → h2`；本机 reqwest 0.13.5 源码确认 default 含 `http2`，`HttpVersionPref::All` 的 ALPN 列表含 `h2`，三处本仓客户端没有 `http1_only()` 或禁用 h2。
- **主审定级**：Low。利用前提是恶意、被攻陷或行为异常但通过 TLS 验证的对端在协商后的 HTTP/2 连接发空 DATA 帧洪水，仅影响可用性；固定公网端点使现实概率低。不能凭 advisory 标题升为 High。
- **修复建议（未采纳）**：锁文件升级 `h2 >= 0.4.16`；同时把其余 3 个包一起升过 audit（不涉及业务代码）。用户 2026-12-20 决定不修，lockfile 未改。

| Advisory / 包（锁文件版本） | Windows 实际依赖/调用路径核验 | 主审结论 |
| --- | --- | --- |
| RUSTSEC-2026-0258 — `h2 0.4.15` | reqwest 默认启用 http2；ALPN 含 h2；可达（协商相关） | **IR-02，Low**；升 `>=0.4.16` |
| RUSTSEC-2026-0382 — `rustls-webpki 0.103.15` | Windows 的默认 reqwest 用 `rustls-platform-verifier`（`Verifier::new`）→ `CertVerifyCertificateChainPolicy` / Windows 链校验；不走 `WebPkiServerVerifier::verify_server_cert` | 当前 Windows 路径不可达；仍应升 `>=0.103.16` |
| RUSTSEC-2026-0592 — `url 2.5.8` | 本仓源码没有 Rust `Url::origin()` 调用（`login.rs` 内嵌 JS 的 `.origin` 是 WHATWG JS，不是此 crate）；`Url::parse` 不触发该递归 | 当前调用图不可达；仍应升 `>=2.5.9` |
| RUSTSEC-2026-0383 — `webpki-root-certs 1.0.9` | Windows 实际依赖树无此包；只有 `--target all`（wasm 等 target 的依赖）才出现，不在交付二进制 | 不在 Windows 交付物；仍应升 `>=1.0.10` |

- **主审补充复验**：在临时 lock 副本（gitignored，不动 tracked 文件）把四包分别升到 `0.4.16` / `0.103.16` / `2.5.9`（另带 `form_urlencoded 1.2.3`） / `1.0.10` 后，`cargo audit --file <temp>/Cargo.lock` **exit 0**，9 条 warning 仍保留。尚未做升级后的完整构建/测试。
- 9 条 warning 不是本轮漏洞 findings（含 unmaintained / yanked / unsound；许多只在跨平台 target 相关）。

### IR-03 — 小尺寸图标的通道 overshoot（上轮 F1 的续报与归因更正）

- **位置**：`demo/make_icon.py:62`（`img.resize((size, size), Image.LANCZOS)`）；交付物 `src-tauri/icons/icon.ico`、`src-tauri/icons/tray.png`；声明 `demo/make_icon.py:237-239` / `demo/icon-demo.html:106-108`。
- **主审复测**（直接读交付 RGBA，alpha=255 的实心像素合成在 `#f3f3f3` 上）：16px 1/30 低于 3:1（最小 2.860）、20px 4/51（2.847）、24px 7/80（2.909）、32px 1/180（2.985）、48px 6/465（2.976）；`tray.png` 48px 同值。64/128/256px 未见低于 3:1。名义 `#8c74b1` 对 `#f3f3f3` 为 3.606:1。每帧与 `render(s, SHIPPED_BARS, RADIUS)` 的 RGBA 字节一致，不是旧文件。
- **归因更正**：主审把 8× 高分辨率画布转 `RGBa` 显式预乘后再 `resize(16, LANCZOS)` 回 `RGBA`，得到与普通 RGBA 路径相同的 30 实心 / 1 低于 3:1 / 最小 2.85964。因此不是“非预乘”造成，而是 **LANCZOS 负瓣在透明边界造成的通道 overshoot**。`HANDOFF.md` 的原措辞已改。
- **修复建议（未采纳）**：量化前夹回源色通道或换无负瓣滤波（需目视复核）；把交付 ICO 每帧与 `tray.png` 的实际像素检查纳入门禁，不再只测 `theme.css` 名义色。修完重生图标/评审页与说明。
- 影响：小尺寸亮色边界略浅、少量实心像素达不到自订门槛；不破坏形状辨识或数据读取。

### IR-04 — 图标评审页展示的是二次缩放，不是交付帧

- **位置**：`demo/make_icon.py:122-136`（四个候选都先 `render(256, …)`，`b64(img, size)` 在 `:114-117` 总是 `img.resize((size, size), Image.LANCZOS)`）；生成物 `demo/icon-demo.html:54-56` 的自述。
- **主审复算**：交付 ICO 每帧是循环里逐尺寸 `render(size, …)`（`:93-103`），但评审页的 `cells` / `16 x6` 来自 `render(256)` 再缩小。比较: 16px 实心像素 30 → 19；24px 低于 3:1 的实心像素 **7 → 2**；48px 实心 465 → 418、失败 6 → 4。预览样本与交付帧逐像素不同，并非舍入差，也与页面“never resampled from another size / actual pixels Windows shows at 100%”自述冲突。
- **影响**：设计与审查证据失真，低估了 IR-03 的部分越界像素。**修复建议（未采纳）**：`review_page()` 对每个展示尺寸直接调用 `render(s, …)`（或直接解码保存的 ICO 帧），`b64()` 不再 resize 原生尺寸；补“页面 shipped 样本 RGBA == 对应 ICO 帧”的自检。

## 验证记录（本轮，同一 HEAD `242be79`）

- 主审回退后已跑完整 `bash scripts/gates.sh` 全过：版本五载体、三项 `tsc`、Vite build、前端 **30 passed**、对比度 **20/20**、command ACL、`cargo fmt --check`、clippy `-D warnings`、cargo build、`cargo test` **120 passed**、`check_docs.py`、debug runtime smoke；`npx tauri build --no-bundle` 成功；最终 release exe 的 `runtime_smoke.py` 通过；亮/暗截图与 icon-demo 已目视确认静紫。
- 独立审查员复跑：`npm run test:frontend` 30 passed；`cargo test --locked --lib --offline` 120 passed；三项 tsc、`cargo fmt --check`、clippy、`check_contrast.py` 20/20、`check_command_acl.py`、`check_docs.py`、`check_versions.py`、`npm audit`（total 0）均通过；`cargo audit` exit 1（4 vulnerability / 9 warning）；未运行会写生成物的 build、真实账号或 GUI 流程。
- 审查期间 `git status --porcelain` 无输出；没有改源码、文档或 lockfile（本归档除外，由主审在审查结束后写入）。`REVIEW-PACK.md` 是 gitignored 生成物，不归档。

## 与上轮的关系 / 既有未决项

- 上轮 2026-12-19 的 Tauri v1.0.9 全量审查见 [上一轮归档](../2026-12-19-tauri/README.md)：M1–M3 已随 PR #61 合并，**L1–L4 仍未修**（本轮也接受为已知遗留，不修），不重复计为本轮 findings。
- 上轮 F1 并入本轮 **IR-03**，F2 已闭环；上轮由 `cargo audit` 追加的 4 个 advisories 本轮完成可达性复核（见上表）。
- 2026-12-19 的蓝改版已被 `242be79` 回退，当前代码与 `main` 的静紫版一致；本轮结论适用于当前分支。未把 HANDOFF 中已登记的 accepted residual / 明确不修项重复列出或升级。

## 残余风险与覆盖边界

- IR-01 是源码路径证明，未做 GUI 动态复现；触发前提是同时提交两个字段并在第一个远端验证返回前点 Clear。
- IR-02 的利用前提是受信 TLS 对端异常或已被攻陷；普通本地进程不能借它读取凭据或提权。
- IR-03 的对比度是交付原始 RGBA 在声明底色 `#f3f3f3` 上计算；Windows 任务栏 DPI 缩放/壁纸合成未做屏幕采样。
- 本轮没有重做真实账号的登录 / Clear 实机验收；M1–M3 只做只读代码与既有记录复核。`cargo audit` 会随 advisory 数据库变化，升级后仍需持续关注。

## 本目录文件

| 文件 | 内容 | 是否原样 |
| --- | --- | --- |
| [README.md](README.md) | 本页：状态入口、主审复核、验证、边界 | — |
| [REVIEW-FULL-2026-12-20-independent-raw.md](REVIEW-FULL-2026-12-20-independent-raw.md) | 独立只读审查员 `full-reviewer-r2` 的完整 closing message：4 Low、4 个 advisories 的可达性、验证与残余 | 正文原样 |

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
