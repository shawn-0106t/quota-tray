# STATUS — Quota Tray

> 快照：**2026-12-03 13:40**，`main` = `954d403`（#35 已合并），`fix/review-low` 上 **PR #36**（REVIEW-REPORT 的 L 组）已开、CI 绿，待审阅/合并。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时读这一份就能接手。**下一步：合并 #36 → 发 v1.0.6（`[Unreleased]` 已积累 9 条）。**

## 现在的位置

- `main` = `954d403`（2026-12-03 13:33，PR #35 squash 合并：REVIEW-REPORT 的 M 组 + L5）；最新已发布 release 仍是 **v1.0.5**（2026-11-29）。
- 一个 open PR：**#36** `fix/review-low` — REVIEW-REPORT 的 L 组（L1/L2/L3/L4/L7/L8；L6 按报告不动）。`Build & test (windows-latest)` 在 `bc89ace` 绿（91 tests）。
- 三个更早的 PR 已 squash 合并，远端 head 分支随合并自动删除：

| PR | 提交 | 内容 |
|---|---|---|
| #30 | `6ec6a3b` | `REVIEW-REPORT.md` 入库（外部六域审查报告，143 行） |
| #31 | `9ece08e` | cookie 0.18.1 → 0.18.3；清掉 `main` 上的 moderate Dependabot 告警 |
| #32 | `67e2d46` | **H2**：CLI 版本检查只缓存网络答案，local 每次重探 |

- 版本载体仍 **1.0.5**；`CHANGELOG.md` 有 `[Unreleased]`（today 与 H2 两条，英中双语）。
- `REVIEW-PACK.md` 是 gitignored 的生成物（`scripts/make_review_pack.py`），给外部 reviewer 用。

## 这一轮做了什么（v1.0.5 → main / PR #34 / PR #35）

### REVIEW-REPORT 的 L 组（PR #36，待合并）

- **L3**：`Clear` 现在一并删除 `deepseek-cache.json`（以及残留的 `.tmp`）——此前重启会先画出已清除账号的余额约两秒。只在清凭证真的落盘时删。
- **L4**：`parse_five_hour` 的回退从「找不到 300 分钟描述符」收紧为「整份报文没有任何描述符」；描述符存在但没有 5 小时那一个 ⇒ 空卡，不再把 `limits[0]`（可能是周窗口）画成 5h。三个测试分别钉住三条规则。
- **L7**：`fmtTokens` 的单位改按**取整后**的数判断，999,950–999,999 从 `1000K` 变成 `1M`；999,949 仍是 `999.9K`。
- **L1**：表头先判「真故障」再判「未配置」——没有 API Key 且 usage token 过期时显示 `Fetch failed`，与托盘 `(fetch failed)`、后端 `is_failure()` 同一口径。
- **L2**：`get_deepseek` / `get_kimi_usage` 的快照渲染加了 `*Live` 守卫，事件先到时不会被旧快照覆盖。
- **L8**：ACL gate 的 `invoke()` 正则换成小解析器：能读嵌套泛型（`invoke<Array<X>>('cmd')`），读不出字面量就 FAIL，`selftest()` 每次运行都自检——这个脚本的失败模式就是「假绿」。

### REVIEW-REPORT 的 M 组 + L5（PR #35，已合并）

- **M1 凭证变更的刷新不再被吞**：保存 / 登录成功 / `Clear` 三条路径改为在单飞闸门上**等待**（`safe_refresh_deepseek_after_credentials`），轮询、手动 Refresh、悬停仍走 `try_lock` 拿 last-good——排队会饿死轮询，但换证的那次不能丢。三个测试钉住策略（`only_a_credential_change_waits` + 两个门测试）。
- **M2 心跳日志**：`kimi-usage` 只在 signature 变化时写 `webview.log`，不再每分钟一行。
- **L5 索引写入**：`if dirty` 才 `save_index`，不再每 2 min 重写约 100 KB。
- **M5 VERIFY 结果与假设不同**：Slint 分支 `quota-core/src/kimi_usage.rs` 写 `v: 1`、没有 `tail` 字段、读取时**不校验**版本（它的注释写 `config_dir`，代码却用 `shared_dir`）。共享同一索引会让两个构建互相丢弃/误续游标，所以本仓库的索引移到 `config_dir()`，测试钉住路径与 `INDEX_V = 3`；代价是升级后首次启动多一次全量扫描。
- **M3 base 解析**：`usage_base_from` 改用 `reqwest::Url`（即 `url::Url`，不新增依赖），只对 `parsed.path()` 切 `/usage`——query 允许（控制台一直带 `?month=`），但永远进不了 base；userinfo / 非默认端口 / 非 https / 伪后缀 host / `usagefoo` 全部拒绝。第一次实现把 query 一律拒掉，被 CI 用真实模板用例抓回。
- **M4 release workflow**：workflow 级 `contents: read`，构建 job `persist-credentials: false` 且去掉 rust cache；assets 与 notes 走 artifact 交给新增的 `publish` job（唯一 `contents: write`，只跑 `gh release`）。

### DeepSeek "today"：改走控制台自己的本地日 range 接口（PR #34，已合并）

- **症状**：本地 00:00–08:00 面板 `today` 恒为 ¥0.00；08:00 之后显示的是 **UTC 当天**（本地 08:00 → 次日 08:00），本地 0–8 点的量永远不算进「今天」。
- **根因**：`parse.rs` 用 `Local::now().format("%Y-%m-%d")` 匹配月接口的 `days[].date`，而 `/api/v0/usage/{amount,cost}?month=&year=` 按 **UTC 日期**分桶。2026-12-03 12:14（UTC 04:14）实测：控制台「今天」是 ¥2.84 / 295 次 / 68,711,520 tokens，而月接口 `days[]` 把这一整天的量记在 `2026-12-02` 行，`2026-12-03` 行只有 3,433,695（= 本地 08:00 之后那一段）。给月接口加 `tz=28800` 没有任何变化——它忽略该参数，所以只能换接口。
- **修法**：today 改用控制台「今天」页签自己发的请求 `{base}/by_api_key/{amount,cost}?start=<本地 00:00 的 epoch>&end=<+86400>&tz=<本地偏移秒>`。`parse.rs::parse_today` 按 `series[].model` 求和（同一模型多把 API Key 合并成一行，`REQUEST` 不计 token，金额按 1e-8 量子归整），`apply_today` 折进月载荷；`days[]` 从此一律不读。`has_range_shape` 在记住 base 之前拒掉「range URL 返回月文档」这种软 200（两个接口共用 `data.biz_data` 信封）。日窗口请求失败即整条用量失败（保留 last-good + `Fetch failed` + 30 s 重试）：**today 宁可缺，不可假**。
- **证据**：同一时刻用控制台会话直接打 range 接口，算出 ¥2.84 / 295 次 / 68,711,520 tokens，与页面显示逐位一致；range 接口的 `bucket` 会随窗口变（1 天 = 3600 s，7 天 = 86400 s），所以汇总不依赖桶大小。
- **测试**：新增 2 个 fixture（`amount_today.json` / `cost_today.json`，照 live 响应裁剪）与 9 个测试；`the_month_payloads_days_rows_never_become_today` 是回归诱饵。`cargo test` 76 → **85**（`AGENTS.md` 里原写的 63 早已过时，同批更正）。
- **契约**：`PLAN.md` §5.2（端点、`days[]` 不读、失败语义）、`AGENTS.md` 新 trap「today 永不取 `days[]`」、`CHANGELOG.md` `[Unreleased]` 双语条目。

### H2：6 小时缓存只留网络答案（`src-tauri/src/update.rs`）

- **问题**：`check_cached()` 缓存整个 `UpdateStatus`（含 `local_version`）。升级 Kimi Code CLI 后点 Refresh，面板与设置窗仍显示旧版本和 `Update` badge，最长 6 小时，重启才恢复。
- **修法**：缓存键改成 `(Instant, String)`，只存 latest；`kimi --version` 每次检查都跑（5 s 超时），`verdict()` 用原 `parse_semver` 比较重算 `update_available`；失败不缓存。`check()` 与 `check_cached()` 共用 `tokio::join!`，`--test-update` 最坏耗时 15 s → 10 s。
- **可测试性**：`latest_cache()` 交出进程级实例（`ptr::eq` 固定单例，防止误传 `LatestCache::new()` 静默关掉缓存）；`is_fresh(at, now)` 把 6 h 边界做成纯函数（不拿 `Instant::now() - 7h` 造旧时间戳——Windows 上开机不足 7 小时会 panic）。`update.rs` 的测试 3 → 8 个。
- **契约**：`PLAN.md` §5.1、`AGENTS.md` 版本检查 trap（只缓存网络答案、local 每次重探）、`CHANGELOG.md` `[Unreleased]` 同步。

### 工具：review pack 带上「Review target」（`scripts/make_review_pack.py`）

`--diff-from REV` 把 `REV..HEAD` 的 commit message、stat 与完整 diff 插在 Contents 之前；header 不再声称「gates are green」（生成机没有 Rust 工具链时那是假话）；`CHANGELOG.md` 进 pack 的 Release history。

## 验证状态

- **PR #36 的 `Build & test (windows-latest)` 绿**（`bc89ace`，0 annotations，**91 tests**）：L 组一次跑完；两次红分别是 rustfmt 的换行与 clippy 的 `redundant closure`。
- **PR #35 的 `Build & test (windows-latest)` 绿**（`fa8d623`，0 annotations，**89 tests**）：M 组改动与 L5 一次跑完；中途两次红分别是 M3 的 query 误拒（真实模板用例抓到）与 rustfmt。
- **PR #34 的 `Build & test (windows-latest)` 绿**（`e873c99`，run 47037731635，0 annotations）：`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings`、`cargo build --locked`、`cargo test --locked`（**85 passed**）、`tsc --noEmit`、`vite build` 与三个 Python gate 全过。前三次跑分别暴露了 rustfmt 的 3 处 chain 换行、`parse_today` 的一个真 bug（空 `buckets[]` 的 series 不建零行）与形状谓词 closure 的排版，都已修在分支上。
- **独立审查**（explore subagent + `code-review` skill，只读，覆盖 `67e2d46...d054e8f` 的 diff 与周边调用链）：0 blocker / 2 major / 6 minor / 4 nit。已修进本分支：**M1** 形状守卫按文档拆分（`has_amount_range_shape` 认 `usage`、`has_cost_range_shape` 认 `cost`；此前单一谓词会放行「cost URL 回 amount 文档」并 pin 住那个 base，返回 `Ok` + `todayCost=0`）、**m3** 日窗口在发请求前重读时钟、**n1** 删掉恒真的断言、**m6** 把 fixture 等价性限定到月聚合。**M2**（日窗口失败拖垮月合计，冷启动连月数据一起丢）、**m5**（月边界 `This month ¥0.00` 配非零 `today`）、**m4**（`verify_user_token` 只探月路径，`verify=ok` 不再等于面板可用）按审查建议写进 PLAN §5.2 / AGENTS trap，作为已知取舍。
- 本机**没有 Rust 工具链**（`cargo: not found`；`link.exe` 只有 Git 自带那个，没有 MSVC 链接器），本地 gates 只能跑非 Rust 那几项：`check_versions.py`、`check_contrast.py`（20/20）、`check_command_acl.py` 本地通过；`tsc`/`vite` 因为没装 `node_modules` 没跑，由 CI 覆盖。
- CodeQL 的汇总项对 PR 报 `neutral`：「1 configuration not found（`/language:rust`）」。这是 default setup 在 PR 上找不到 main 的配置，不是失败，PR #32 当时也出现过同类 `queued` 残留。
- 合并提交的五个文件与 PR 头 `54efff7` 逐字节相同（squash 未改动内容）——指已合并的 #32。

## REVIEW-REPORT 剩余项（`main` 上未做）

| ID | 位置 | 问题 |
|---|---|---|
| ~~M1~~ | `polling.rs` / `lib.rs` / `login.rs` | ✅ #35：凭证变更（保存/登录/Clear）改为**等待**在跑的 fetch；轮询/悬停仍 try_lock。三个 tokio 测试钉住策略 |
| ~~M2~~ | `kimi_usage.rs` | ✅ #35：心跳只在 signature 变化时写 |
| ~~M3~~ | `deepseek/client.rs` | ✅ #35：改用 `reqwest::Url`（= `url::Url`，无需新依赖），只搜 `parsed.path()`；query 允许但不会进入 base |
| ~~M4~~ | `.github/workflows/release.yml` | ✅ #35：workflow 级 `contents: read`、checkout `persist-credentials: false`、去掉 rust cache；assets/notes 走 artifact 交给单独 `publish` job（`contents: write`） |
| ~~M5~~ | `kimi_usage.rs` | ✅ #35，VERIFY 结果与假设不同：Slint 分支写 `v: 1`、无 `tail`、读取不校验版本 ⇒ 改为索引放 `config_dir()`（不共享），测试钉住路径与 `INDEX_V = 3` |
| ~~L5~~ | `kimi_usage.rs` | ✅ #35：`if dirty` 才写索引 |
| ~~L1~~ | `src/main.ts` | ✅ #36：真故障优先于 `Not configured`，与托盘 / `is_failure()` 同口径 |
| ~~L2~~ | `src/main.ts` | ✅ #36：`get_deepseek` / `get_kimi_usage` 快照加 `*Live` 守卫 |
| ~~L3~~ | `lib.rs` / `deepseek/mod.rs` | ✅ #36：Clear 删除 `deepseek-cache.json`（+ `.tmp`） |
| ~~L4~~ | `quota.rs` | ✅ #36：只有「完全没有描述符」才回退 `limits[0]`；重新定义过的窗口集给空卡 |
| ~~L7~~ | `common.ts` | ✅ #36：999,950 起显示 `1M` |
| ~~L8~~ | `scripts/check_command_acl.py` | ✅ #36：小解析器 + 读不出即 FAIL + `selftest()` |
| L6 | `polling.rs` / `client.rs` | 报告标 `DISCUSS`：`token-expired` 按 failure 每 30 s 重试；**明确不改** |

L6 是 `DISCUSS`（`token-expired` 按 failure 30 s 重试），报告明确「不修改」。

（上一版此处的「DeepSeek today 按 UTC 取行」已修，见上文 PR #34；REVIEW-REPORT 未覆盖该条，父项目 WPF 版是同一份逻辑，同样受影响。）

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

1. **合并 #36**（CI 绿），`main` 即含全部可执行的 REVIEW-REPORT 项（H2、M 组、L1–L5、L7、L8；L6 明确不改）。
2. **发 v1.0.6**：`[Unreleased]` 定版（today + H2 两条）→ 五载体升 1.0.6 → `python scripts/release/check_versions.py` → PR → tag `v1.0.6` → `release.yml` 出草稿 → 人工发布。本地没有 Rust，fmt/clippy/test 由 tag workflow 重跑。
3. **继续 REVIEW-REPORT**：建议顺序 **M1 → M4 → M3 → M2**，M5 先 VERIFY；L 组可随附。
4. **#34 独立审查的遗留**（与上面 `REVIEW-REPORT` 的编号无关）：today 窗口失败拖垮月合计的行为改法（`UsageInfo` 加 today 错误字段，让月数据单独存活）、`verify_user_token` 顺带探一次 range、cost 的 `data[0].currency` 校验、`data: [{currency}]` 这种空区间变体，以及不可达分支的测试与 DST/负偏移注释。
5. **Slint 分支**：H2 与它无关（那边没有 `check_cached`），仍落后 `main` 40+ 提交，v2.0.0 的七条切点未动；today 的 UTC 缺陷那边同样存在（同一份解析逻辑），移植时要一起带上。
