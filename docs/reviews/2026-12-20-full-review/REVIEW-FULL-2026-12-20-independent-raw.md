# Quota Tray 全量独立审查报告

## Verdict

**Approve（不阻塞合入，带 Low 跟进）**。本轮未发现 Critical、High 或 Medium；确认 **4 项 Low**：

| ID | Severity | 主题 |
|---|---|---|
| IR-01 | Low | 同时粘贴两项凭证时，`Clear` 不能取消整个保存任务，第二项的 usage token 仍会在 Clear 后保存 |
| IR-02 | Low | `h2 0.4.15` 的 RustSec DoS advisory 在 Windows 默认 reqwest 配置下可达，应升级 |
| IR-03 | Low | 较小 ICO 与 `tray.png` 的 LANCZOS overshoot 使部分全不透明像素低于页脚声明的 3:1 |
| IR-04 | Low | 生成的图标评审页展示的是 256px 图的再次缩放，不是交付的各尺寸帧；它掩盖了 IR-03 的一部分 |

其中 IR-03、IR-04 是生成物/工具链缺陷，IR-02 是依赖维护项。它们都是仓库既有问题，不是 `954cab1..HEAD` 的回归：HEAD `242be79` 相对 `main` 的净差异只有三份文档，运行时源码、图标与默认分支相同。

---

## 1. 审查对象与可复核证据

- 分支 `feat/kimi-blue-accent`，HEAD `242be79ddacb10dea59bb19124a60226ef62cbbb`，基线 `main`/`954cab1`。
- 审查前后 `git status --porcelain` 无输出；未修改任何源码、文档或 lockfile。
- 已读契约与历史：`AGENTS.md`、`PLAN.md`、`HANDOFF.md`、`docs/SPEC.md` 范围表与相关行为约定、`SECURITY.md`、`README.md`、`CHANGELOG.md`、`docs/README.md`、历史 review 索引/2026-12-19 状态页及其“明确不修/残余/后续 Low”。
- 以源码为真相，按要求从证伪角度检查，没有把测试通过或 HANDOFF 结论本身当证据。

### 本轮实际运行的只读检查

| 检查 | 结果 |
|---|---|
| `npm run test:frontend`（`TZ=Asia/Shanghai`） | **30 passed** |
| `cargo test --locked --lib --manifest-path src-tauri/Cargo.toml --offline` | **120 passed** |
| `npx tsc --noEmit`、`-p tsconfig.test.json`、`-p tsconfig.node.json` | 三项均 exit 0 |
| `cargo fmt --check`、`cargo clippy --all-targets --locked --offline -- -D warnings` | 均 exit 0 |
| `demo/check_contrast.py` | **20/20 pair pass** |
| `scripts/check_command_acl.py`、`scripts/check_docs.py`、`scripts/release/check_versions.py` | 均 exit 0；版本 1.0.9，Tauri 三方 2.12 |
| `npm audit --package-lock-only --offline --json` | **total 0**（共 78 个依赖条目） |
| `cargo audit --file src-tauri/Cargo.lock --no-fetch` | **exit 1：4 个 vulnerability、9 个 warning**，载入 1663 条 advisory（本地 advisory-db commit `c5d0516…`，2026-12-19） |
| `cargo tree --locked --offline --target x86_64-pc-windows-msvc …` | 用于下文 Windows 实际依赖与 feature 可达性判断 |
| Pillow 内存中重渲染并读取交付文件 | `icon.png == render(256)`、`tray.png == render(48)`、ICO 八个帧分别 `== render(s)`，确认交付物不是旧版本；未写任何生成物 |

未执行需要重写生成物或真实账号交互的门禁（`npm run build`、demo 再生、`runtime_smoke.py`、真实 GUI 登录/验收）；M1/M2/M3 的结论只做代码、依赖与既有记录复核，不冒充实机复验。

---

## 2. Findings

### IR-01 — Low：同时粘贴两项凭证时，`Clear` 不能取消整个保存流程

- **Path:line**：`src/settings.ts:313-348`（关键 `:330-337`）；对应后端 `src-tauri/src/lib.rs:331`、`:345-354`、`:378-392`
- **Title**：多字段手工粘贴的第二次 `save_credential` 会在 `Clear` 完成后自动发出，重新保存 usage token。
- **Evidence**：
  - `settings.html:96` 的 `Clear` 与 `:100-124` 的两个输入框、`Save credentials` 同属 DeepSeek 分区。`saveCredentials()` 只禁用 `btn-save-cred`（`settings.ts:325-327`），`Clear` 仍可点击。
  - `:314-321` 同时收集非空 API key 与 usage token，`:330-337` 用 `for … await invoke('save_credential', …)` **顺序**提交；某一项失败只 `problems.push(...)`，继续下一项。
  - 后端每次调用在进入验证前读取当时的 `login.clears()`。Clear 在 `lib.rs:387-392` 调用 `new_session()` / `note_clear()` 并随后擦除凭证；第一项在 Clear 前已开始，因此返回 `"cleared"`。前端吞掉这个错误后继续调用第二项；第二次调用的代际快照已经是在 Clear 之后，所以 `:345-349` 不会拒绝它，`:350-354` 正常保存。
  - **真实触发路径**：Settings → DeepSeek → 展开 “Paste a credential instead” → 同时填 API key 与 usage token → 点 `Save credentials`（显示 `Verifying…`）→ 在第一个余额验证请求尚未返回时点 `Clear`。Clear 擦掉旧凭证并返回成功；API key 项因 `cleared` 不保存；随后客户端自行发起的 usage token 验证正常通过并落盘，再触发刷新与缓存。最终状态行重新显示 `Usage token: Configured`，红色 `cred-note` 只列 “API key: cleared while verifying — not saved”。
- **Why wrong / contract**：
  - `PLAN.md:178` 规定手工粘贴路径在验证期间遇到 Clear 应返回 `cleared`，“而不是把值写回去”；`AGENTS.md:232`、`CHANGELOG.md:1007-1011` 把它作为 Clear 必须胜出的既有不变量。后端单次调用做对了；前端把一个用户动作拆成两个串行调用，却只取消了已经在途的第一项，并在 Clear 后替用户继续提交第二项。这不是新的独立用户保存，而是同一个尚未结束的 `Save credentials` 任务。
  - 此结论是代码路径证明；**时序前提**是第一个 API key 验证尚未在用户点击 Clear 前完成（该请求单次超时 15 秒，慢网下窗口真实存在）。本轮未做 GUI 动态复现。
- **Impact**：用户明确执行 Clear 后，自己刚粘贴的浏览器 usage token 仍被持久化并重新填充 DeepSeek 用量与缓存，违背“清除期间不回流”的隐私预期；不涉及外部攻击者或权限提升。仅同时提交两个字段时触发，先提交 API key 的顺序使第二项 token 成为幸存者。
- **Suggested fix**：
  - `saveCredentials()` 的 catch 遇到 `String(error) === 'cleared'` 时立刻 `break`，不再启动余下字段的验证；更彻底的方案是把两个字段的保存做成一个后端命令，一次快照 `clears`，任何代际变化都整体失败。
  - 加前端行为测试（mock `invoke`：第一项返回 `cleared` 后第二项不得被调用）。不要用禁用 Clear 来“修”，那会把明确要求可用的取消操作锁住。

---

### IR-02 — Low：Windows 默认客户端启用 HTTP/2，`h2 0.4.15` 的 RustSec DoS advisory 可达

- **Path:line**：`src-tauri/Cargo.lock:1511-1512`（`h2 0.4.15`）；`src-tauri/Cargo.toml:22`；调用面 `src-tauri/src/deepseek/client.rs:52-61`、`src-tauri/src/quota.rs:96-105`、`src-tauri/src/update.rs:27-36`
- **Title**：受影响的 `h2` 不仅存在于锁文件，而且由默认 reqwest 客户端实际编入并协商；应升到 ≥0.4.16。
- **Evidence**：
  - `cargo audit --file src-tauri/Cargo.lock --no-fetch` 报 `RUSTSEC-2026-0258`：**h2 unbounded empty DATA frames**，类别 DoS，上游标注 Low severity，修复 `>=0.4.16`；若流未被积极排空，空 DATA 帧可无限排队，导致内存无界增长或在长度溢出时 panic。
  - `cargo tree --locked --offline --target x86_64-pc-windows-msvc -e features -i h2` 显示 `reqwest feature "default" → "http2" → hyper/http2 / hyper-rustls/http2 → h2`。本机 registry 的 reqwest 0.13.5 `Cargo.toml:113-118` 把 `http2` 列入 default；`:837-843` 的 rustls `HttpVersionPref::All` 把 ALPN 设为 `h2, http/1.1`。三处本仓客户端均只设 timeout 后 `.build()`，没有 `http1_only()`，也没有禁用 h2。
  - 这些客户端用于 `api.kimi.com`、`api.deepseek.com`、`platform.deepseek.com`、GitHub/changelog；使用 TLS 验证后的响应。没有发现不受信任站点可指定请求目标的入口。
- **Why wrong / contract**：仓库发运锁文件里仍带已知可利用的漏洞版本，且受影响解析路径已启用；`SECURITY.md` 支持最新发布接受安全修复。修复只涉及锁文件版本提升，不应以 “cargo tree 能看到包” 就定高，也不应因 advisory 标题是 DoS 就忽略可达性。
- **Impact**：**利用前提**是恶意或已被攻陷、或行为异常但仍通过 TLS 验证的对端/中间方在协商后的 HTTP/2 连接上发送特定空 DATA 帧洪水；可致客户端内存耗尽或崩溃，影响可用性。普通本地非特权进程不能凭此读取凭证或提权；现有固定公网端点使现实概率低，因此定 Low，不升 Medium。
- **Suggested fix**：单独提交依赖维护 PR，`cargo update -p h2 --precise 0.4.16`（或让最新 0.4.x 解析），保留其它三个补丁升级一起过 `cargo audit`；不改业务代码。不要在只读审查中修改当前 lockfile。

---

### IR-03 — Low：小尺寸图标与托盘图的 LANCZOS 通道 overshoot 仍使部分全不透明像素低于 3:1

- **Path:line**：`demo/make_icon.py:62`（`img.resize((size, size), Image.LANCZOS)`）；交付文件 `src-tauri/icons/icon.ico`、`src-tauri/icons/tray.png`；声明 `demo/make_icon.py:237-239` / `demo/icon-demo.html:106-108`
- **Title**：页脚 “silhouette clears 3:1” 对实际交付像素不成立；HANDOFF F1 的数量复现成立，但把原因称为“非预乘缩放”不准确。
- **Evidence（直接读取交付 RGBA，不调用会写文件的生成器 main）**：

| 交付帧 | alpha=255 的像素 | 合成到 `#f3f3f3` 后对比度 <3:1 的个数 | 最小值 |
|---|---:|---:|---:|
| ICO 16px | 30 | **1** | **2.860** |
| ICO 20px | 51 | **4** | **2.847** |
| ICO 24px | 80 | **7** | **2.909** |
| ICO 32px | 180 | **1** | **2.985** |
| ICO 48px | 465 | **6** | **2.976** |
| `tray.png`（48px） | 465 | **6** | **2.976** |

  名义色 `#8c74b1 = (140,116,177)` 对 `#f3f3f3` 为 **3.606:1**；实际全不透明像素出现更亮的 RGB，例如 16px 的 `(159,132,201,255)`、48px 的 `(156,129,197,255)`。交付物分别与 `render(s, SHIPPED_BARS, RADIUS)` RGBA 字节一致，说明 overshoot 来自当前生成算法而不是文件过期。64/128/256 帧本轮未发现低于 3:1 的实心像素。
- **Why wrong / contract**：图标评审页明确声称交付的剪影在浅色任务栏达到 3:1（AGENTS/PLAN 将图标可读性及 1.4.11 非文本对比作为设计约束，页脚给出 3.61/4.07 的承诺）。实际只有少量边缘全不透明像素越界；它不是功能故障，也不据此宣称已完成任何 WCAG 法律合规判定，故为 Low。最终屏幕上还要经 Windows 合成/缩放，本轮只验证交付 RGBA 在声明底色上的结果。
- **对 HANDOFF 归因的反证**：额外把 8× 高分辨率画布转成 Pillow 的显式预乘模式 `RGBa`，`resize(16, LANCZOS)` 后再转回 `RGBA`，得到与普通 RGBA 路径**完全相同**的结果：30 个全不透明像素、最小值 2.859640。故锅不在“非预乘”这一实现细节，而是 **LANCZOS 负瓣振铃在透明边界造成的通道 overshoot 在预乘与不预乘路径都存在**（虽先预乘反预乘仍留下高于源色的 RGB 且 alpha 舍入到 255）。建议更正 HANDOFF `:42` 的原因表述，保留其正确的最小值/计数结论。
- **Impact**：小尺寸任务栏/快捷方式的亮色边界比设计基准略浅，少量实心像素达不到自订对比门槛；不破坏形状辨识或数据读取。
- **Suggested fix**：
  - 在量化前把 overshoot 的 RGB 夹回源色（至少对全不透明像素保证 RGB 不超过 `#8c74b1` 的通道意义），或改用不产生负瓣的滤波（本轮内存试验 HAMMING 五个尺寸 0 fail，但 alpha 覆盖更实，需目视后选；BOX 也同样无 overshoot，不能只看门槛数字）。
  - 生成器/门禁直接解每个交付 ICO 帧及 `tray.png`，对 alpha=255 像素在浅/深声明底色上计算对比度；把实际帧检查纳入门禁，而不是只测 `theme.css` 的名义色。重新生成受影响的图标/评审页与更新说明。

---

### IR-04 — Low：图标评审页的样本是 `render(256)` 的二次缩放，不是交付的原生帧

- **Path:line**：`demo/make_icon.py:131-135`（调用 `b64(icon, s)` 与 `zoom = b64(icon,16)`），`b64` 在 `:114-117` 总是 `img.resize((size,size), Image.LANCZOS)`；生成物声明 `demo/icon-demo.html:54-56`
- **Title**：“x6 column … the actual pixels Windows shows at 100%” 与生成的像素不符，评审样本低估并扭曲了真实小尺寸帧的对比度表现。
- **Evidence**：
  - 交付 ICO 是循环中逐尺寸 `render(size, …)` 生成（`:93-103`），本轮已证实每帧等于对应 `render(s)`；`tray.png` 等于 `render(48)`。
  - 但 `review_page()` 的四个候选 `cuts` 全部先调用 `render(256, …)`（`:123-126`），随后所有 `cells` 和 16×6 `zoom` 都从这张 256px 图经 `b64()` 再缩小。它并没有读取刚生成的 ICO 原生帧。
  - 内存对比“交付 `render(s)`”与“评审页实际嵌的 `render(256).resize((s,s),LANCZOS)`”：16px 全不透明像素 **30 → 19**，RGBA 不同的像素 **149/256**；24px 低于 3:1 的实心像素 **7 → 2**（最小 2.909 → 2.976），不同 **154/576**；48px 实心 **465 → 418**、失败 **6 → 4**，不同 **481/2304**。这些不是无损缩放舍入差。
- **Why wrong / contract**：生成页的自述是“每个尺寸 8× 绘制并下采样，绝不从另一个尺寸再采样”，并把 x6 列指定为 100% 实际像素供设计评审；实际预览违反了同一段自述。审计者看评审页会以为 24px 只有 2 个坏像素，真实交付帧有 7 个；IR-03 之所以能在页脚继续宣称“clears 3:1”，与评审样本不是实际帧相符。
- **Impact**：维护者/审查者的视觉与对比度证据失真，可能阻碍发现图标回归；不直接影响用户运行。
- **Suggested fix**：`review_page()` 对每个展示尺寸直接调用 `render(s, …)`（或直接解码保存的 `icon.ico` 帧），`b64()` 不再 resize 已经原生尺寸的图；托盘上下文直接嵌 `tray.png`。若仍保留二次缩放对照，必须标明它是预览而非交付像素。加生成器自检“页面中的 shipped 16/20/24/32/48 样本 RGBA == 对应 ICO 帧”。

---

## 3. HANDOFF 未决项：RustSec 可达性与定级

`cargo audit` 的四个发现中，**只有 h2 构成当前 Windows 交付物的可达问题（IR-02，Low）**。其余三个保留为“锁文件应升级、但按当前 Windows 调用图不形成可定级漏洞”的依赖治理项，不能只凭 advisory 的 crypto-failure 类别升为 High：

| Advisory / package（锁文件版本） | Windows 实际依赖与调用路径核验 | 本轮结论 |
|---|---|---|
| **RUSTSEC-2026-0258 — h2 0.4.15** | Windows `cargo tree -e features -i h2` 有；reqwest default 的 `http2` 开启 hyper-rustls h2，`HttpVersionPref::All` 的 ALPN 含 h2；本仓 reqwest clients 未限制 HTTP/1.1。 | **可达（协商相关），Low — IR-02**；需恶意/异常受信对端，仅 DoS；补丁 ≥0.4.16。 |
| **RUSTSEC-2026-0382 — rustls-webpki 0.103.15** | Windows `cargo tree -i rustls-webpki` 有（rustls/hyper-rustls/reqwest/rustls-platform-verifier）。但本仓三个客户端 `client.rs:52-61`、`quota.rs:96-105`、`update.rs:27-36` 都使用默认 reqwest，未加自定义根、未关校验；reqwest 0.13.5 `async_impl/client.rs:758-760` 为此配置选择 `rustls_platform_verifier::Verifier::new`。`rustls-platform-verifier 0.7.1` 的 `verification/mod.rs:30-34` 在 Windows 只导出 `windows::Verifier`；其 `verify_server_cert` → `verify_certificate`（`windows.rs:598-674`）用 `CertGetCertificateChain` / `CertVerifyCertificateChainPolicy` 做链与主机名校验，只调用 rustls 的 `verify_tls12_signature` / `verify_tls13_signature` 做握手签名验证，**不调用**受 advisory 影响的 `WebPkiServerVerifier::verify_server_cert`。 | **当前 Windows TLS 校验路径不可达**；不单列为 finding。根因是受影响的可信中间证书路径校验代码没走；仍应升 ≥0.103.16 消除锁告警并覆盖未来改 verifier 的情况。Windows 自身信任策略不是该 crate advisor 的结论，未外推为“系统绝不信任任何问题证书”。 |
| **RUSTSEC-2026-0592 — url 2.5.8** | Windows 树有 `url`（reqwest、tauri、tao、tower-http、urlpattern 等）。advisory 仅影响 `url::Url::origin`（及 `url::quirks::origin`）对嵌套 `blob:` 的递归。仓库 Rust 源码中搜索 `.origin()`/`origin_ref` 只命中 `login.rs` 内嵌 JS 的 `.origin`（`:602,609,625`，WHATWG URL 的 JS 属性，不是 Rust `url` crate）；本仓用 `Url::parse` 后仅读 `scheme/host_str/port/username/password/path`（`client.rs:654-671`）。对直接依赖 `url` 的已编译 crate 源码搜索也未发现这些函数的调用点。 | **当前调用图不可达**；2.5.9 补丁属卫生升级，不定级。 |
| **RUSTSEC-2026-0383 — webpki-root-certs 1.0.9** | `cargo tree --target x86_64-pc-windows-msvc -i webpki-root-certs` **无输出（exit 0，nothing to print）**；仅 `--target all` 才经 `rustls-platform-verifier → reqwest` 出现。其 0.7.1 `Cargo.toml:94-100,114-120` 把根证书依赖限于非 Apple Unix/wasm；Windows verifier 用系统存储器，不编译这组 bundled roots。 | **不在 Windows 实际依赖树/交付二进制中**；不定级，锁文件统一升级到 ≥1.0.10。 |

- `cargo audit` 另有 **9 条 warning**（例如 unmaintained/yanked/unsound 的传递项，含 chrono、zbus/zvariant、glib、rustix 等；其中不少是跨平台 target 才相关）。它们不是本轮漏洞 findings；没有看到可据以升到 Medium 的 Windows 可达路径证据。
- HANDOFF 提出的四个修复版本范围与 advisory 的 `patched` 一致。本轮因只读约束**没有**改写 lockfile 复跑“升级后 exit 0”；IR-02 的修复只需版本提升，建议与其余三项一起做一个独立的 `cargo update` PR，然后重跑 audit、clippy、build、test。

---

## 4. 既有结论、已登记项与不重复列出的内容

- **上一轮图标 F1**：主审计数/最小值经本轮独立读取交付文件完全复现，仍是 Low，并入 IR-03。其“非预乘”的机制解释不成立，反证见 IR-03；不改变“需修复”的结论。
- **上一轮 F2（HANDOFF 过期）**：当前 HEAD 顶部已正确记录静紫回退、本地分支与未推送状态，`check_docs.py` 通过，不再列为问题。
- **M1/M2/M3 只读复核**：`login.rs:108` 的 `.incognito(true)`、`:158-256` 仅在 `ClearBrowsingDataAll` 成功回调后写 marker、登录 hook 的完整 origin 比较（`:599-665`）与 30 条前端测试中 7 条 hook VM 用例一致；`check_versions.py` 三方 major.minor 检查通过。未发现新的越权/泄露路径，但实机登录、关闭重开、旧 profile 清理本轮未重做，仍以既有实机记录为证据。
- **已登记未修项不冒充新 findings**：HANDOFF 的 L1 CLI 版本缓存并发乱序、L2 autostart 自愈旧快照、L3 设置持久化失败无声、L4 初始 tab 恢复后的 header stamp 竞态，以及 `range_shape` 混合文档 deferred，代码上仍存在/未被本次修改，仍按原计划跟进，不重复计数。明确不修清单（如菜单阴影留白、`token-expired` 30 s 重试等）未列为发现。
- 本轮检查未发现新的高危认证绕过、令牌外发/入日志、HTML 注入、路径越界或权限提升。外部数据渲染仍为 `textContent`；四个本地窗口 ACL 与页面调用一致、无 login capability；LLM 用量、日期分桶与凭据清理的既有防线与主要契约一致。

## 5. 残余风险与覆盖限制

1. 本轮遵守只读，不重建 release exe、不重新生成 demo、不跑真实账号 GUI；结论是 HEAD 源码与已交付生成物的静态/只读验证。动态 race IR-01 与 h2 利用条件均为已说明的可发生前提，不是实机复现。
2. IR-03 的比值是交付原始 RGBA 在页脚声明底色 `#f3f3f3` 上的值；Windows 任务栏具体壁纸、DPI 缩放与合成可能改变最终观感，未做屏幕像素采样；这不推翻“交付帧的部分实心像素已 overshoot、页脚绝对声明不成立”的证据。
3. 依赖 advisory 数据库随日期增长；升级后仍应持续运行 `cargo audit`。跨平台（非 Windows）目标出现的 `webpki-root-certs`、部分 warning 不属于本产品实际发运目标，但做跨平台构建时需重新 triage。
4. 真实 DeepSeek 私有控制台接口、Kimi CLI 日志格式与 GitHub API 仍可漂移，这是设计上持续监控/降级的残余风险，不是本轮新缺陷。

-from dsh

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
