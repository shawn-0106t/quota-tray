# STATUS — Quota Tray

> 快照：**2026-12-03 01:00**，`main` = `67e2d46`，工作区有未提交的 STATUS 改动，无 open PR。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时读这一份就能接手。**下一步：按 `REVIEW-REPORT.md` 继续修（建议先 M1），或先发 v1.0.6。**

## 现在的位置

- `main` = `67e2d46`（2026-12-03 00:44）；最新已发布 release 仍是 **v1.0.5**（2026-11-29）。
- 三个 PR 已 squash 合并，远端 head 分支随合并自动删除：

| PR | 提交 | 内容 |
|---|---|---|
| #30 | `6ec6a3b` | `REVIEW-REPORT.md` 入库（外部六域审查报告，143 行） |
| #31 | `9ece08e` | cookie 0.18.1 → 0.18.3；清掉 `main` 上的 moderate Dependabot 告警 |
| #32 | `67e2d46` | **H2**：CLI 版本检查只缓存网络答案，local 每次重探 |

- 版本载体仍 **1.0.5**；`CHANGELOG.md` 有 `[Unreleased]`（H2 条目，英中双语）。
- `REVIEW-PACK.md` 是 gitignored 的生成物（`scripts/make_review_pack.py`），给外部 reviewer 用。

## 这一轮做了什么（v1.0.5 → main）

### H2：6 小时缓存只留网络答案（`src-tauri/src/update.rs`）

- **问题**：`check_cached()` 缓存整个 `UpdateStatus`（含 `local_version`）。升级 Kimi Code CLI 后点 Refresh，面板与设置窗仍显示旧版本和 `Update` badge，最长 6 小时，重启才恢复。
- **修法**：缓存键改成 `(Instant, String)`，只存 latest；`kimi --version` 每次检查都跑（5 s 超时），`verdict()` 用原 `parse_semver` 比较重算 `update_available`；失败不缓存。`check()` 与 `check_cached()` 共用 `tokio::join!`，`--test-update` 最坏耗时 15 s → 10 s。
- **可测试性**：`latest_cache()` 交出进程级实例（`ptr::eq` 固定单例，防止误传 `LatestCache::new()` 静默关掉缓存）；`is_fresh(at, now)` 把 6 h 边界做成纯函数（不拿 `Instant::now() - 7h` 造旧时间戳——Windows 上开机不足 7 小时会 panic）。`update.rs` 的测试 3 → 8 个。
- **契约**：`PLAN.md` §5.1、`AGENTS.md` 版本检查 trap（只缓存网络答案、local 每次重探）、`CHANGELOG.md` `[Unreleased]` 同步。

### 工具：review pack 带上「Review target」（`scripts/make_review_pack.py`）

`--diff-from REV` 把 `REV..HEAD` 的 commit message、stat 与完整 diff 插在 Contents 之前；header 不再声称「gates are green」（生成机没有 Rust 工具链时那是假话）；`CHANGELOG.md` 进 pack 的 Release history。

## 验证状态

- PR #32 的 `Build & test (windows-latest)` **绿**：CI 真实跑过 `cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings`、`cargo test --locked`（含 5 个新测试）、`tsc --noEmit`、`vite build` 与三个 Python gate。
- 本机**没有 Rust 工具链**（2026-11-30 环境快照记录 `cargo: not found`），本地 gates 跑不了，一律以 CI 为准；`scripts/check_command_acl.py` 本地跑过并通过。
- `main` 的 `67e2d46` 提交页显示 **5/6 checks**：差的那一个是 CodeQL 汇总项卡在 `queued`（2026-12-03 00:26 开始的 GitHub Actions 故障残留），不是必需检查。
- 合并提交的五个文件与 PR 头 `54efff7` 逐字节相同（squash 未改动内容）。

## REVIEW-REPORT 剩余项（`main` 上未做）

| ID | 位置 | 问题 |
|---|---|---|
| **M1** | `polling.rs` / `lib.rs` / `login.rs` | 凭证变更触发的刷新用 `try_lock`，撞上在跑的 fetch 就被丢：登录后仍显示 `Usage token not configured`（最长一个周期），Clear 后旧数字带新时间戳回来 |
| **M2** | `kimi_usage.rs` | 每 60 s 写一行心跳到 `webview.log`（约 100 KB/天），约 28 h 冲掉 WebView2 诊断记录 |
| **M3** | `deepseek/client.rs` | `usage_base_from()` 用 `find("/usage")`，可命中 query/fragment；改用 `url::Url` 校验 scheme / host / path |
| **M4** | `.github/workflows/release.yml` | `contents: write` + checkout 持久化 token 暴露给构建步骤；拆只读构建 + 写权限发布 job |
| **M5** | `kimi_usage.rs` | 与 Slint 分支共享 `INDEX_V` 的 schema 版本；**先 VERIFY**，同值则只需写进契约 |
| L1–L5、L7–L8 | 见报告 | 表头 `no-api-key` 盖掉 `token-expired`、快照无 `*Live` 防护、Clear 不清 `deepseek-cache.json`、5 h 卡回退、索引每 2 min 写、`1000K` 显示、ACL 脚本漏检嵌套泛型 |

L6 是 `DISCUSS`（`token-expired` 按 failure 30 s 重试），报告明确「不修改」。

## 新发现：DeepSeek「today」按 UTC 日期取行（未修，2026-12-03 现场诊断）

- **症状**：本地 00:00–08:00 面板 `today` 恒为 ¥0.00；08:00 之后显示的是 **UTC 当天**（本地 08:00 → 次日 08:00），本地 0–8 点的量永远不算进「今天」。
- **根因**：`src-tauri/src/deepseek/parse.rs:66` 用 `Local::now().format("%Y-%m-%d")` 匹配月接口的 `days[].date`，而 `/api/v0/usage/{amount,cost}?month=&year=` 按 **UTC 日期**分桶。本地 12-03 01:00（UTC 12-02）时，今天的 45,094,710 tokens / ¥2.29 记在 `2026-12-02` 行，`2026-12-03` 是预建的空行。
- **证据（2026-12-03 01:00 前后实测，webbridge 在控制台页面复核）**：
  - 控制台「今天」（页面注明 GMT+8）：¥2.01 / 226 次 / 41,526,414 tokens —— 今天确实有量
  - 本地 12-02 全天 **0 tokens**；本地 12-03 已 **49,964,539**；UTC 12-02 窗口（= 本地 12-02 08:00 → 12-03 08:00）同值
  - 月接口 `days[]`：12-01 ¥0.15 / 844,879；**12-02 ¥2.29 / 45,094,710**；12-03 ¥0 / 0
  - `deepseek-cache.json` 的 `fetchedAt` = 00:53:31、`todayCost` = 0（数据新鲜，是取错了行）
- **修法（待做）**：today 改用控制台自己的 range 接口 `{base}/by_api_key/{amount|cost}?start=<本地 00:00 的 epoch>&end=<+86400>&tz=<本地偏移秒>`；amount 是 `series[].buckets[].usage{TYPE:number}`，cost 是 `data[0].series[].buckets[]{time,cost}`；month 总数继续用月接口。父项目 WPF 版是同一份逻辑，同样受影响；REVIEW-REPORT 未覆盖此条。

## 明确不修的（沿用，别再翻）

- `menu.css` 24px 阴影留白（差 2px，牵动 `panel.rs` 的菜单定位数学）。
- `menu_height` 上报后不重排（只在冷启动极短窗口期露半截）。
- 设置文件解析失败会把 `auto_start` 一起重置、启动不对账 HKCU —— AGENTS 明确「不做后台修复」。
- 「tag 读不出」与「网络失败」仍共用一个 `check_failed`（要新字段和文案，属设计决策）。
- 两处 6 h 缓存（CLI latest、app 自更新）都用 `Instant`，Windows 上不随睡眠推进（改墙钟要动 state 类型）。
- gitleaks 的 full history 只靠 `fetch-depth: 0`，未显式 `--all`。
- `apply_panel_size` 每个 tick 仍无条件 `set_size`/`set_position`（低风险）。
- login 的 `pending`/`verifying` 微时序（修法要 CAS 双检，窗口微秒级）。
- recovery：generation 先 bump 后 destroy（前提未经证实）、协调器 panic（release 是 `panic = "abort"`）。

## 下一步

1. **修「today 按 UTC 取行」**（见上一节）：today 走 range 接口，month 保持月接口；补 bucket series 的 fixture 测试。这比 M1 更常被用户看到。
2. **发 v1.0.6（可选）**：`[Unreleased]` 定版 → 五载体升 1.0.6 → `python scripts/release/check_versions.py` → PR → tag `v1.0.6` → `release.yml` 出草稿 → 人工发布。本地没有 Rust，fmt/clippy/test 由 tag workflow 重跑。
3. **继续 REVIEW-REPORT**：建议顺序 **M1 → M4 → M3 → M2**，M5 先 VERIFY；L 组可随附。
4. **Slint 分支**：H2 与它无关（那边没有 `check_cached`），仍落后 `main` 40+ 提交，v2.0.0 的七条切点未动。
