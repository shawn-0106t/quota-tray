# Code Review Report: Quota Tray (fix/six-domain-review)

> **归档说明（2026-12-19 移入 `docs/reviews/`）**：这是历史审查报告的快照，不是现行契约。其提出的 H2、M1–M5、L1–L5、L7、L8 已在后续版本处理，L6 明确不改，H1 记录为既定例外；处置见 [CHANGELOG.md](../../CHANGELOG.md) 与 [HANDOFF.md](../../HANDOFF.md)。文首 `Source: REVIEW-PACK.md` 是生成时使用的输入包名（gitignored，不归档，需要时用 `scripts/make_review_pack.py` 重新生成）。

- Source: `REVIEW-PACK.md`
- Verdict: **Request Changes**
- Severity scale: High / Medium / Low（沿用 pack 内定义）
- 说明：pack 无行号，位置以「文件 + 函数」标注。

## 执行须知（给执行 agent）

1. 按「执行顺序」逐项处理；每项完成后运行对应「验收」，再进入下一项。
2. 标记为 `VERIFY` 的项需先确认前提，前提不成立则跳过并在结果中注明。
3. 标记为 `DISCUSS` 的项不要修改，只在结果中列出。
4. 不要修改「已关闭」中的项。
5. 每项修复需补充或更新测试；无法写测试的项在结果中说明原因。
6. 全部完成后运行完整 test suite 及 `scripts/check_command_acl.py`。

## 已关闭

| ID | 原问题 | 结论 |
|---|---|---|
| H1 | `renderDeepseek()` 中 `no-user-token` 以 `hint bad` 红字显示 | Owner 判定不算问题，不修改 |

---

## High

### H2 - Kimi Code CLI 本地版本被 6h 缓存 `[VERIFY: owner 实测中]`

- **File**: `src-tauri/src/update.rs`
- **Location**: `check_cached()`
- **范围**: 仅 Kimi Code CLI 版本检查；`selfupdate.rs`（Quota Tray 自更新）不受影响。
- **Issue**: 整个 `UpdateStatus`（含 `local_version`）缓存 6h。用户升级 CLI 后点 Refresh，面板和设置窗仍显示旧版本及 `Update` badge，最长 6h，重启 app 才恢复。
- **Fix**: 只缓存网络侧的 latest；local 每次重新探测（`kimi --version`，已有 5s 超时），再用原 `check()` 的比较逻辑计算 `update_available`。

```rust
// 示意
let local = detect_local_version().await;   // 不缓存
let latest = cached_latest().await;         // 6h 缓存仅作用于此
// 复用原有比较逻辑计算 update_available
```

- **验收**:
  - 单元测试：latest 命中缓存时，local 变化会反映在返回的 `UpdateStatus` 中。
  - 单元测试：local >= latest 时 `update_available == false`。
  - 网络请求频率不变（latest 仍为 6h 一次）。

---

## Medium

### M1 - 凭证变更后的自动刷新可能被静默丢弃

- **Files**: `polling.rs`, `lib.rs`, `login.rs`
- **Location**: `safe_refresh_deepseek`，调用方为 `save_credential` / `clear_credentials` / `verify_and_save`
- **Issue**: 刷新用 `try_lock`。若此时已有一次 fetch（定时轮询或手动 Refresh）正持锁运行，凭证变更触发的这次刷新直接丢弃。正在运行的 fetch 使用旧凭证，结果写入后重排下次轮询：
  - 登录后：面板仍显示 `Usage token not configured`；`no-user-token` 不算 failure，不走 30s 快速重试，要等一个完整周期（最长 30 min）。
  - Clear 后：旧账号数字带新时间戳写入面板。
- **触发条件**: 凭证变更恰逢 fetch 进行中。网络正常时概率低；接口慢时（多 base 走查最长约 90s）明显升高。
- **Fix**: 增加 `rerun` 标志（如 `AtomicBool`）。凭证变更类调用在 `try_lock` 失败时置位；持锁者结束前检查并清除该标志，若已置位则用当前凭证立即再跑一次。

- **验收**:
  - 测试：fetch 持锁期间调用 `safe_refresh_deepseek(credential_change)`，锁释放后会再执行一次 fetch，且使用新凭证。
  - 测试：非凭证变更的普通 `try_lock` 失败行为保持不变（不重复触发）。

### M2 - 心跳日志挤掉 WebView2 诊断记录

- **File**: `kimi_usage.rs`
- **Location**: `run()`
- **Issue**: 每 60s 无条件写一行到 `webview.log`（约 100 KB/天）。日志超过 256 KB 截断到 128 KB，约 28h 后真实 WebView2 故障记录被冲掉，SPEC 22.1 的诊断用途失效。
- **Fix**: 仅在 signature 变化或扫描出错时写日志。
- **验收**: 测试或代码审查确认：signature 不变且无错误时不写日志。

### M3 - `usage_base_from()` 未排除 query/fragment

- **File**: `deepseek/client.rs`
- **Location**: `usage_base_from()`；`load_usage_base()` 复用同一函数做复验
- **Issue**: 用 `find("/usage")` 截取 base，可命中 query 串。例：`https://platform.deepseek.com/api?x=/usage/amount` 得到 base `…/api?x=/usage`，与注释所述「不可能带 query/fragment」的不变量不符。控制台页面中的脚本可调用 `window.__quotaTrayCapture` 写入此类 base。
- **实际风险**: 低。host 不变；reqwest 跨 host 重定向会去掉 Authorization；走查可自愈。属安全边界不变量失效。
- **Fix**: 改用 `url::Url` 解析：
  - scheme 必须为 `https`；
  - host 精确匹配允许列表；
  - 不允许 query、fragment、userinfo、非默认 port；
  - path 最后一段必须为 `usage`。
- **验收**: 新增测试覆盖：query 中含 `/usage`、fragment 中含 `/usage`、userinfo、错误 host、子域伪装（如 `deepseek.com.evil.com`）均被拒绝；现有合法 base 用例仍通过。

### M4 - Release workflow 写权限 token 暴露给构建步骤

- **File**: `.github/workflows/release.yml`
- **Location**: `draft-release` job
- **Issue**: `contents: write` 为 workflow 级权限；`actions/checkout` 默认 `persist-credentials: true`，token 留在 `.git/config`，后续 `npm ci` lifecycle 脚本、cargo `build.rs`、rust-cache 恢复内容均可读取。
- **Fix**:
  - checkout 加 `persist-credentials: false`；
  - workflow 级权限改为 `contents: read`；
  - 构建 job 只读，产物通过 artifact 传给独立的 publish job，仅该 job 设 `contents: write`；
  - release 构建不使用缓存。
- **验收**: workflow 静态检查通过；构建 job 中不存在写权限 token。

### M5 - 与 Slint 版共享索引的 schema 版本 `[VERIFY]`

- **File**: `kimi_usage.rs`
- **Location**: `parse_index()`，`shared_dir`
- **前提**: 先确认 Slint 分支的 `INDEX_V`。若同为 3，本项关闭，只需执行下面「Fix」的第二条。
- **Issue**: 版本不匹配即整份丢弃。若两边 `INDEX_V` 不同且同时运行，会互相丢弃对方的索引，导致每次全量重读；`scan_known` 读到空索引时报全零，缓存块周期性闪烁。
- **Fix**:
  - 统一 `INDEX_V`；
  - 将 schema 版本写入共享契约文档，并在两边各加一个测试固定版本值。
- **验收**: 测试断言 `INDEX_V` 等于契约值。

---

## Low

| ID | File / Location | Issue | Fix |
|---|---|---|---|
| L1 | `src/main.ts` / `renderStamp()` | `no-api-key` 先返回中性 `Not configured`，盖掉同时存在的 usage `token-expired`；托盘显示 `(fetch failed)`，两处不一致 | 调整优先级，让 `token-expired` 优先，或使 header 与托盘逻辑一致 |
| L2 | `src/main.ts` / bootstrap | `get_deepseek` / `get_kimi_usage` 快照无 `*Live` 防护，事件先到时可能被旧快照覆盖 | 仿照 quota/update 的 `*Live` 写法 |
| L3 | `lib.rs` / `clear_credentials` | Clear 不删除 `deepseek-cache.json`；重启后约 2s 显示已清除账号余额，数据残留磁盘 | Clear 时一并删除缓存文件，并清空内存状态 |
| L4 | `quota.rs` / `parse_five_hour()` | 有 window 描述符但无 300 分钟项时回退到 `limits[0]`，可能把周窗口当 5h 显示（假设性，暂无真实报文） | 仅在完全无描述符时回退；否则返回 None |
| L5 | `kimi_usage.rs` / `scan_inner()` | `if dirty \|\| walk` 每 2 min 无条件写约 100 KB，与「only persist movement」注释矛盾；Roaming 目录在企业环境可能走网络 | 改为仅 `dirty` 时写入 |
| L6 | `polling.rs`, `client.rs` / DeepSeek `token-expired` | 按 failure 每 30s 重试（每轮最多 4 请求），重试无法修复该状态 | `DISCUSS`：是否改为按正常周期重试。不修改 |
| L7 | `common.ts` / `fmtTokens()` | 999,950 - 999,999 显示为 `1000K` | 按舍入后的值判断单位，进位到 1000K 时改用 M；补边界测试 |
| L8 | `scripts/check_command_acl.py` / `invoked()` | 正则不识别嵌套泛型（如 `invoke<Array<X>>('cmd')`），静默漏检导致 gate 假绿 | 无法解析的 `invoke(` 调用直接报 FAIL；补测试 |

---

## 执行顺序

1. M1
2. H2（等 owner 实测确认后执行）
3. M2
4. M4
5. M3
6. M5（先 VERIFY）
7. L3, L7, L8, L5, L2, L1, L4
8. L6 不执行，仅列出

## What Looks Good（无需改动）

- 捕获通道：取消导航 + per-window nonce + origin gate，登录窗无 IPC 面；ACL 按窗口拆分，并有静态 gate。
- 信封校验与多 base 走查：transient 优先于 refusal；先校验形状再记住 base。
- 文件写入统一 temp + rename；凭证读改写由 `FILE_LOCK` 串行化；epoch / clears 计数器语义清晰。
- 数值防御：saturating、`is_finite` 过滤、1e-8 量子归整，均有测试。
- pack 中列出的已修项（C1 `INDEX_V`、recovery 存活复查、force 路径复用答案、`/models` 每进程一次、base 形状校验等）已核对，无回归。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
