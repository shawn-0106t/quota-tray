# STATUS — Quota Tray

> 快照：**2026-12-06**，`main` = `11e9d8f`（PR #52 squash 合并），**v1.0.8 已发布**（2026-12-06，Latest；tag 指向 `11e9d8f`，draft 由 `release.yml` 生成、人工 Publish）。测试 **115** 个。v1.0.8 一轮证伪全量 + 一轮中性全量（approve，0 critical/high）均已处理或决策；旧 backlog 5 项仍在，中性审查另留 6 项 deferred polish（见「下一步」）。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时读这一份就能接手。**下一步：本收尾 PR（`docs/release-1.0.8`）合并后无 open PR；重生成 `REVIEW-PACK.md`（`--diff-from v1.0.8`）；deferred polish 与旧 backlog 见文末。**

## 现在的位置

- `main` = `11e9d8f`（2026-12-06，PR #52 squash 合并：Tauri JS 包 hold 在 2.12 线）；**最新已发布 release = v1.0.8**（2026-12-06；tag 指向 `11e9d8f`），上一个版本是 v1.0.7（2026-12-05）。
- **本收尾 PR（`docs/release-1.0.8`）合并后无 open PR**；#48、#49、#50、#51、#52 均已合并，head 分支随合并自动删除。
- 六个更早的 PR 已 squash 合并，远端 head 分支随合并自动删除：

| PR | 提交 | 内容 |
|---|---|---|
| #30 | `6ec6a3b` | `REVIEW-REPORT.md` 入库（外部六域审查报告，143 行） |
| #31 | `9ece08e` | cookie 0.18.1 → 0.18.3；清掉 `main` 上的 moderate Dependabot 告警 |
| #32 | `67e2d46` | **H2**：CLI 版本检查只缓存网络答案，local 每次重探 |
| #34 | `2695997` | DeepSeek today 改走控制台本地日 range 接口；审查后补逐文档形状守卫 |
| #35 | `954d403` | REVIEW-REPORT M1–M5 + L5（凭证刷新等待闸门、日志/索引降噪、索引迁到 config_dir、base 用 `Url` 解析、release 只读构建 + 写权限发布） |
| #36 | `037c1ed` | REVIEW-REPORT L1–L4、L7、L8（表头优先级、`*Live` 守卫、Clear 删缓存、5h 窗口规则、`1000K`、ACL 解析器） |

- 版本载体 **1.0.8**；`CHANGELOG.md` 顶部是 `## [1.0.8] — 2026-12-06`（英中对照），`## [1.0.7] — 2026-12-05` 已发布段在下面。
- `REVIEW-PACK.md` 是 gitignored 的生成物（`scripts/make_review_pack.py`），给外部 reviewer 用。上一轮按 `--diff-from v1.0.5` 生成（1014 KB / 20700 行）；下一次要用时重生成（`--diff-from v1.0.8`）。

## 这一轮做了什么（v1.0.7 → v1.0.8）

### v1.0.8 发布（2026-12-06）

- 三个功能/修复 PR，均带测试与同提交文档（PLAN/AGENTS/CHANGELOG/README）：
  - PR #48（`0d61693`）：**autostart 修复式自愈** —— `repair_auto_start` 在启动后的阻塞任务里核对 HKCU Run 值：`AutoStart` 为真且值缺失 / 读不出 / 确定指向不存在的文件时重写为当前 exe；健康值不动（`%VAR%` 与卷根不可达按未知处理，先探卷根防止拔掉的盘符被误判）；`AutoStart: false` 启动不删除。证伪轮后补了卷根探测与两个纯函数测试。
  - PR #50（`8628962`）：**空闲日 "today" 修复** —— `range_shape` 接受「行带 `buckets` 数组且全为空」的零用量文档（live fixture 的 `deepseek-chat` 行即是）；`buckets` 键缺失 / 改名、或桶里是另一个接口的键仍判漂移。修复前完全空闲的一天会让整轮 usage `Fetch failed` 并整天 30 s 重试。
  - PR #49（`9fdc60e`）：**更新提示** —— 已知新版本时托盘 tooltip 加第四行、面板 wordmark 旁出现 `Update` 徽标（点开 `open_latest_release`，地址是后端常量）；`get_state` 携带 `appUpdate`；仍然只检查不下载。demo 新增 `?update=1` 预览状态。
- **审查**：证伪轮（code-reviewer 全量）发现 1 major + 2 minor（混合守卫收紧、卷根探测、title 复位），全部修复；中性轮（code-reviewer 全量）**approve**，0 critical/high，遗留 deferred polish 见「下一步」。
- **发布过程**：版本五载体 1.0.8 + CHANGELOG 定稿（PR #51，`97a698b`）；首次 tag 触发的 release 构建**失败**——`@tauri-apps/api` 2.13.0（上午 #45 Dependabot 带入）与 Rust `tauri` 2.12.7 版本失配，`npx tauri build` 拒绝构建，而 CI gates 不跑 `tauri build`；PR #52（`11e9d8f`）把 `@tauri-apps/*` hold 回 `~2.12.x`、加 dependabot ignore 与 AGENTS 说明；tag 重打到 `11e9d8f`，workflow 绿，draft 三资产（`QuotaTray.exe` 7,280,640 B、`QuotaTray-v1.0.8.zip` 4,206,420 B、`SHA256SUMS.txt`）与 GitHub digest 逐字一致，人工 Publish，Latest = v1.0.8。
- 本地验证：115 tests、fmt/clippy/tsc/vite/ACL/contrast 全过；`npx tauri build` + `--test-ui`（四窗口 OK）+ `--test-app-update`（发布前 latest=1.0.7、发布后 1.0.8）+ `--test-deepseek`（正常）通过；`--test-fetch` 返回 `token-expired`（本机 Kimi OAuth 过期，运行时状态）。

## 这一轮做了什么（v1.0.5 → main / PR #34–#36）

### v1.0.7 发布（2026-12-05）

- PR #41（七轮复审的全部修复 + 格式漂移提示）squash 为 `ee61f61`；PR #42（版本 bump + CHANGELOG 定稿）squash 为 `a28def8`。
- tag `v1.0.7` → `a28def8`；`release.yml` 生成 draft，assets 下载后 `sha256sum -c` 全过（`QuotaTray.exe` 7,271,424 B、`QuotaTray-v1.0.7.zip` 4,193,548 B、`SHA256SUMS.txt`），notes 由 CHANGELOG 英中两半合成；人工 Publish，Latest = v1.0.7。
- 本地 `npx tauri build` + `--test-ui`（四窗口 OK）+ `--test-deepseek`（正常）通过；`--test-fetch` 返回 `token-expired`（本机 Kimi OAuth 过期，运行时状态）。

### 全量复审修复（2026-12-05，`fix/full-review-findings`，待合并）

- 对 `main @ 90a29dd` 做全仓库只读复审（code-reviewer：0 critical / 2 major / 10 minor），全部修复；随后对修复分支再做一次全量复审（又发现 2 major / 7 minor，同样已修），对 HEAD `46c34d6` 做第三轮独立全量（1 major / 7 minor），对 HEAD `0c02dec` 做第四轮独立全量（2 major / 6 minor），对 HEAD `0200604` 做第五轮独立全量（2 major / 6 minor），对 HEAD `175cd1d` 做一轮**中性**复审（1 major / 6 minor），再对 HEAD `d6ea956` 做一轮中性复审（0 major / 5 minor，见下）：
  - **M1 调度代际**：`Schedule` 新增 `generation`；`restart()` 在 delay 锁内清 hint 并自增，`retime_if` 丢弃跨 restart 的 retime，保存设置后的 2 s 首刷不再被在途刷新覆盖（SPEC 16.5）。新增测试 `a_restart_invalidates_a_retime_from_before_it`。
  - **M2 余额错误被 last-good 掩盖**：`main.ts` 余额分支改 error-first——数字保留，状态行报 `balanceStatusText`，红色判定抽成 `balanceErrorIsFailure`。
  - **Clear 失败提示**：`settings.ts` 用独立 owner `clear-failed`，不再被 `deepseek-credentials-changed` 触发的刷新抹掉；成功的 Clear / 手工保存会替换或清除它。
  - **Kimi gate 覆盖状态写入**：`_gate` 持有到函数末尾，与 DeepSeek 侧一致（PLAN §5.3）。
  - **扫描任务失败保留上期**：`kimi_usage` 不再 `unwrap_or_default()`（`JoinError` 即取消；release 下 panic 走 abort），保留上一份数字并只记一次日志。
  - **第二轮 Major 1**：gate 被占用时轮询循环原会把 last-good 当成整轮成功、直接睡满周期，在途抓取失败后的 30 s 重试又因代际过期被丢弃；现在 `safe_refresh` 用 `None` 表示「已有抓取在途」，循环保持 2 s 短 tick，gate 释放后立即重取。
  - **第二轮 Major 2**：DeepSeek 的调度代际改在 `acquire_gate` **之后**（fetch 开始时）读取；凭证刷新在 gate 上等待期间保存设置，不再丢掉它自己的 retime。
  - **第二轮 Minor**：`clear-failed` 提示的丢弃改由事件载荷驱动（`saved` / `cleared` 才丢，未知值保留；成功登录或手工保存会清掉旧提示；凭据不可读时也保留）；DeepSeek 的 usage 半边从 last-good 回填时不写缓存（避免冷启动把昨天的 `today` 盖上新时间戳；余额不受影响）；200 报文识别键类型不对或内容不可用（`{"limits":[1]}`、`{"usage":{}}`）按 `parse-error`；ACL gate 对过度授权同样失败；review pack 补两个 range fixture 并去掉硬编码的 fixed 清单；AGENTS 测试数改 98。
  - **5 小时描述符字符串 duration**：`is_five_hour_window` 走 `get_i64`，新增测试 `a_string_shaped_window_duration_is_still_the_five_hour_window`。
  - 文档/脚本：`SECURITY.md` 改为描述实际生效的 per-window 命令 ACL；`CONTRIBUTING.md` 修正联网参数说明；README host 清单补 `moonshotai.github.io`；review pack 契约加 `SECURITY.md` / `NOTICE`；release zip 非 git 兜底排除 `REVIEW-PACK.md`；`no-user-token` 红色记为 PLAN §3.5 / AGENTS 的既定例外。
- `scripts/gates.sh` 全绿（109 tests）；`tsc`、`vite build`、contrast、ACL、fmt、clippy、`cargo test` 均过。

### 第三轮全量复审（2026-12-05，HEAD `46c34d6`，独立 reviewer）

- 新一轮整树复审（1 major / 7 minor），修掉 1–7：
  - **Major 内容守卫只查键**：`{"limits":[{"detail":{}}]}`、`{"usage":{"used":null}}` 仍会被当成空账号；现在 `detail` / `usage` 至少要有一个能读出的数字，`usages.limit_7d.used_ratio` 也要求可读，并补测试。
  - 命名 5 小时条目 `detail` 读不出数字时不再借用 `limits[0]`（会把周窗口画成 5 小时），空卡是唯一答案；原测试改名并改断言。
  - 手工粘贴保存写完后重读 `clears`，命中则擦掉刚写入的值并报 `cleared`（pre-check 与写入之间的窗口）。
  - `Clear` 的返回值改看读取路径是否还有值，而不是共享文件那次写入是否成功。
  - Kimi 用量索引 `tail` 改为 FNV-1a 摘要，`INDEX_V` 4（升级后重建一次索引），兑现 SECURITY 的「不含消息内容」。
  - 文档：AGENTS 的 capabilities 路径、索引 tail / Clear 后置检查措辞；CONTRIBUTING 的孤儿表格行。
- **PLAN §6.4 第 4 层（2026-12-05 按 owner「不被静默误导」落地）**：month 与 today 聚合全为 0、而原始月报文的模型行仍有非 `REQUEST` 正数时，`usage_looks_unparsed` 置 `UsageInfo.usage_suspect`；面板把空列表替换为中性提示 `Usage may be incomplete — the response format may have changed. Check for updates in Settings.`，`webview.log` 每个进程只记一行。它不是失败：数字不改、不触发 30 s 重试；重取修不了格式漂移，所以动作指向版本检查。

### 第四轮全量复审（2026-12-05，HEAD `0c02dec`，独立 reviewer）

- 新一轮整树复审（2 major / 6 minor），全部修复：
  - **Major 月份形状守卫只看信封**：range 文档答在 month URL 上会被解析成零月份、写缓存并钉住 base；新增 `has_month_usage_shape`（信封 + 排除两种 range 形状），month 请求与 `parse_usage` 共用，并补测试。
  - **Major 漂移提示被 today 压制**：判定改成只看 month（正常的 today 不再掩盖坏掉的 month），并跳过 `days[]`（按设计不聚合，不算证据）；补「零 total + 正 days」测试。
  - 只按本半的错误回填（`no-api-key` / `no-user-token` 不回填）；空 `detail` 对象不再画 0% 卡、`window: {}` 不再算可用内容；`Clear` 检查两份可读副本；Kimi 用量事件每 5 分钟心跳刷新 scanned 时间戳；过期注释与 PLAN 索引行修正。
- `scripts/gates.sh` 全绿（105 tests）。

### 第五轮全量复审（2026-12-05，HEAD `0200604`，独立 reviewer）

- 新一轮整树复审（2 major / 6 minor）：
  - **Major header**：只有登录 token 的账号（usage 实时、余额 `no-api-key`）表头仍报 `Not configured`；改为只有两半同时是配置态才报，任一半实时就保持 `Updated HH:MM`。
  - **Major failed Clear**：共享副本已空、pre-split 私有副本仍有值时，`load()` 只看共享导致失败提示被刷掉；`credential_status` 新增 `privateCopyHoldsValues`，设置窗据此保留提示。
  - Minor：内容守卫要求有限数字与可用钱包（`"NaN"`、`{"booster_wallet":{}}` 不再算内容）；漂移提示改为独立一行，不再盖掉实时 today 行；空 `wire.jsonl` 保留索引状态（不再隔 tick 重写）；PLAN/AGENTS 的闸门文案改为 `None`/busy；CONTRIBUTING 与 SPEC 的文档修正。
  - **已知遗留**：单个 `usageBase` 仍服务四个文档（review-m4，本次未动）。
- `scripts/gates.sh` 全绿（106 tests）。

### 中性复审（第六轮，2026-12-05，HEAD `175cd1d`，不假设缺陷）

- 结果 1 major / 6 minor，结论「fix later，日常使用不受影响」。已修：
  - **Major 逐卡守卫**：可读的 5 小时卡会让无数字的 `usage` 画成 0% 周卡；`parse_week` 现在没有 ratio 时要求「可读 limit + used/remaining」，同一判定用于 5 小时 `detail`。
  - `window: {}` 不再算描述符，不再挡住 `limits[0]` 回退；重新生成 `demo/ui-demo.html`；修正 SPEC 的 `paths-ignore` 旧说法与 `close_login` 的 ACL 注释。
- 记录为 backlog（未动）：skills 窗在 renderer reload 后停在 Loading；env 提示会覆盖失败 Clear 的说明；sessions 根目录不可读时会清空索引；`close_login` 是死命令。
- `scripts/gates.sh` 全绿（108 tests）。

### 第七轮中性复审（2026-12-05，HEAD `d6ea956`）

- 中性整树复审：**0 Critical / 0 Major / 5 Minor**，结论「mergeable as-is」。全部处理：
  - **Clear 标记**：两份文件本来都不存在且两次写入都失败时，`clear()` 曾按「没有可读值」返回成功，下次 `load()` 会再跑一次性 legacy import；现在要求磁盘上至少落下一个空文件标记（`clear_landed`），并补测试。
  - 文档漂移：PLAN §5.1 的 5 分钟心跳、§5.2 的按半边缓存规则、§4 的第四个 `App` 分区；SPEC §16.3 的 5 小时/周卡规则改为与当前守卫一致；`deepseek/mod.rs` 的 `save_cache` 注释同步。
- `scripts/gates.sh` 全绿（109 tests）。

### REVIEW-REPORT 的 L 组（PR #36，已合并）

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

## 修掉的两个 major（分支 `fix/review-majors`，`9b3ebb9` + 后续修复提交）

### Major 1：`save_index` 的临时文件回到目标旁边（`kimi_usage.rs` + `settings.rs`）

- **症状**：索引的 tmp 建在 `shared_dir()`，`rename` 目标却是 `config_dir()/kimi-usage.json`——两个目录。默认安装同卷，所以通常能用；但 `APPDATA` 未设置时 `config_dir()` 回退到 exe 目录、`shared_dir()` 仍在 `%USERPROFILE%` 下，程序放在另一个盘上时 `rename` 必然失败，而失败被 `let _ =` 吞掉：索引永不落盘、每 poll 全量重扫、面板在正确值与零之间跳；`rename` 失败时还会永久留下 `.tmp-<pid>`（per-pid 名字没人回收）。
- **修法**：全仓库收敛成**一个**原子写 `settings::write_atomic(path, text)`——settings、凭证、端点/模型缓存、DeepSeek 缓存、Kimi 索引都走它；临时文件由 `path.parent()` 派生（永远与目标同目录），名字带 pid，`write` 与 `rename` 两条失败路径都删 tmp。`save_index` 拆成 `save_index_to(target, …)`，测试可指向临时目录。代价：硬杀会留下一个没人扫的 per-pid 孤儿（旧的固定名会被下次写入覆盖），`deepseek::clear_cache` 只清自己那个文件的兄弟。
- **测试**：`the_atomic_write_lands_and_cleans_up_after_itself`（settings；建目录、落盘、rename 失败不留 tmp——用「目标位置是个目录」制造失败，断言的是**整个目录的内容**而不是某个猜出来的名字）、`the_index_lands_beside_its_target_and_leaves_no_temp`（索引端到端：目录不存在也能落盘、`parse_index` 能读回、目录里只剩索引一个文件）。都走临时目录，不碰真实 `config_dir()`。

### Major 2：`Clear` 之后在途抓取不能把缓存写回（`deepseek/mod.rs`）

- **症状**：`clear_credentials` 的 `clear_cache()` 在单飞闸门外执行，而在途抓取在开始时已经读定旧凭证。它成功返回后 `save_cache` 会把旧账号的数字连新时间戳一起写回 `deepseek-cache.json`（紧接着等闸门的凭证刷新拿到 `no-api-key`，不算 failure、不写缓存），重启时 `load_cache` 又把它们画出来——正是 L3 删文件要防的那两秒。today 的 delta 把在途窗口从 2 个请求拉长到 4 个，命中率更高。
- **修法**：`save_cache` 落盘前问「**现在**还有没有凭证」（`cache_is_owned`），不是「抓取时有没有」；`load_cache` 读之前问同一个问题（`load_cache_if(dir, creds)`），所以删除失败（杀软短暂占用）的那份缓存也不会被反复画给一个已经不存在的账号；`clear_cache` 按前缀清掉这个文件的 per-pid 临时文件，不再是那个已经作废的固定名。半配置（只有 API Key 或只有 usage token）仍算有凭证；`env` 来源在 Clear 后依然成立，因此继续缓存。
- **测试**：`a_cleared_account_cannot_write_its_cache_back`（无凭证 → 文件不出现；只有 token → 写入并能读回）、`a_cache_left_on_disk_is_not_read_without_an_account`（读侧：文件在、账号没了 → 不画）。
- **残留窗口**（写进 PLAN §5.2 / AGENTS）：① `load()` 与 `rename` 之间理论上有微秒级竞态，彻底关掉要引入 `clears` 之类计数器，属状态机改动；② 门证明「有账号」，不证明「是同一个账号」——换号时在途那份会短暂留在缓存里，但换号路径等待的刷新会在几秒内覆盖，只有中间崩溃才露出来；③ DPAPI 解不开的凭证按「没有凭证」处理，便携盘换 Windows 账号后冷启动从空开始。
- **测试覆盖的边界**（两轮 review 都指出、作者认可）：`save_cache` 里 `credentials::load()` 那一行接线没有注入点，测不到「把旧凭证传进去」这种改法；门与写入器各有真实测试，接线只有一行、无分支。

## 对这两个修复的两轮独立 review（2026-12-03 晚）

**第一轮**（explore subagent + `code-review` skill，只读，审查工作区 diff）：**0 blocker / 1 major / 4 minor / 2 nit**，全部当场处理。

- **major**：原三个测试钉不住修复（`index_tmp_path` 那条是函数体复述；`save_cache` 的接线没覆盖）。→ 抽 `settings::write_atomic`（结构上不存在「别的目录」这个参数），删掉自证测试，把清理语义做成真实测试；接线缺口按上节说明保留。
- **minor**：① 文档把「跨目录」写成「跨卷」；② 凭证门只在写侧；③ `write` 失败路径留 tmp；④ STATUS 指向不存在的分支。
- **nit**：`!dir.exists()` 断言钉实现细节；原子写有三份实现且清理策略漂移 → 收敛成一份。

**第二轮**（提交 `9b3ebb9` 之后，同一方式，审查 `e29e10c..HEAD`）：**0 blocker / 0 major / 7 minor / 3 nit**。真问题都修了：

- 成因写错（**便携模式下 `config_dir()` 与 `shared_dir()` 是同一目录**，不可能跨卷；真实路径是 `APPDATA` 未设置时 exe 目录 vs `%USERPROFILE%`），且「tmp 一定留下」应为「rename 失败才留下、且是永久的」→ `CHANGELOG` 两版、`AGENTS`、本文件全部改正。
- `clear_cache` 第二行还在删旧的固定名 `.tmp`，重构后成了死代码 → 改为按前缀清扫 per-pid 临时文件。
- settings 的清理测试用名字前缀过滤，回退成固定名 `blocked.tmp` 仍会绿 → 改为断言整个目录内容。
- 读侧门零覆盖 → `load_cache_if(dir, creds)` + `a_cache_left_on_disk_is_not_read_without_an_account`（测试 94 → **95**）。
- 换号场景（门只证明「有账号」）→ 写进 PLAN/AGENTS 的已知边界，不修。
- STATUS 说「未提交」但改动已在提交里、以及「三处 `create_dir_all` 统一」不成立 → 本节改正。

**第三轮**（全量，`e29e10c..37ea29f`，CI 已绿故不查格式/编译）：**0 blocker / 0 major / 2 minor / 3 nit**。

- **M1 文档把症状写错**：我写的四处（CHANGELOG 英中、PLAN §5.1、AGENTS 索引 trap）都说「每个 tick / 每次轮询全量重扫」。实际 `scan_inner` 每次从磁盘 `load_index()`，索引写不进去时**奇数 tick 的 `scan_known` 从空索引开始**：面板掉到 0、并发一条全零事件，偶数 tick 的全量扫描再补回真值——每两分钟在 0 与真值之间跳，走树也一次没省下。四处 + `kimi_usage.rs` 的注释一起按实测改写；CHANGELOG 补上用户真正会抱怨的那一半。
- **M2 `clear_cache` 漏掉旧版本的固定名 tmp**：≤v1.0.5 的写入器用 `deepseek-cache.json.tmp`（失败不清理），而新前缀只匹配 `.tmp-<pid>`；改那一行时正好把它唯一的清扫路径删了 → 现在两行都删。
- **N1** `write_atomic` 注释说「两个写者」——per-pid 只对**跨进程**成立，同进程内两个写者（`deepseek-endpoints.json`）共用同一个 tmp；注释改成如实（crash guard，不是互斥）。
- **N2** `kimi_usage` 那条新测试的「beside」既不测也钉不住（同卷下把 tmp 放回 `shared_dir()` 仍会绿）；测试名与 AGENTS 的措辞改成它真正断言的东西，结构属性由 `write_atomic` 单点保证。
- **N3** STATUS 的「待 push + PR + CI」已过期 → 本节改正（PR #38、CI 绿、待合并）。

**没动的**：原 REVIEW-REPORT 的 5 minor / 3 nit 原样保留（`release.yml` 的 `timeout-minutes: 90`、PLAN 里 today 的措辞、`review-m3` 的窗口描述符风险等），本轮只修两个 major。

## 发版前的独立 review（2026-12-03，`v1.0.5..HEAD`）

- 方式：explore subagent + `code-review` skill，只读；与 `REVIEW-PACK.md` 同一范围。作者已回读代码复核两个 major，均成立。
- 结论：**0 blocker / 2 major / 5 minor / 3 nit**。

**Major（本轮已修，见上一节）**

1. ✅ **`save_index` 的迁移只做了一半**（`kimi_usage.rs:295` / `:328-330`）：tmp 仍建在 `shared_dir()`，`rename` 目标却是 `config_dir()/kimi-usage.json`。后果：`rename` 失败时共享目录永久残留 `kimi-usage.json.tmp-<pid>`（进程被硬杀后无人清理，且注释「另一个构建写同一个索引」已不成立）；`config_dir()` 与 `shared_dir()` 不同卷时（`APPDATA` 未设置 ⇒ exe 目录 vs `%USERPROFILE%`，便携模式不在此列——那时两者是同一目录）`rename` 恒失败且被 `let _ =` 吞掉，索引永不落盘、每 tick 全量重扫、面板在正确值与零之间跳。修法：读写共用 `index_path()` 的父目录（`path.parent()`），并补能钉住 writer 目标的测试。
2. ✅ **`Clear` 删掉的缓存会被在途抓取写回**（`lib.rs:376-380`、`polling.rs:144-146`、`deepseek/mod.rs:179`）：`clear_cache()` 在闸门外执行，而抓取在开始时已读定旧凭证；悬停预取那次成功返回后会 `save_cache` 重建文件，随后等待闸门的凭证刷新拿到 `no-api-key`（不算 failure，不写缓存）→ 旧账号数字留在盘上，重启被 `load_cache` 画出来。delta 把在途窗口从 2 个请求拉长到 4 个，命中率更高。修法：`save_cache` 写前要求「当前有凭证」（纯函数 + 测试），`clear_cache` 保留。

**Minor**

- **review-m1**：range 接口整体失效时月数据一起黑掉，且 `token-expired` 那条 30 s 重试无退避（每次约 5 请求）；至少写进 PLAN。
- **review-m2**：`today` 仍可经 last-good + 缓存跨午夜「假」一次（余额成功、用量失败时 refill 带新时间戳；屏幕即时路径安全，只有「失败 + 重启」露出）。PLAN 的「today 宁可缺，不可假」应收窄为「解析层不造假」。
- **review-m3**：上游若在原数组尾部追加新窗口描述符、而 `limits[0]` 仍是不带描述符的 5 小时项，L4 的规则会让 5h 卡消失（`quota.rs:239-248`）；PLAN 只写了收益。
- **review-m4**：一个 `usage_base` 供月/日四份文档共用（`client.rs:261-264`），base 只服务其中一类时会每次轮询改写两次 `deepseek-endpoints.json` 并多付 2 个 404，与 AGENTS「shared 文件保持用户触发、别加后台写者」冲突。
- **review-m5**：去掉 rust-cache 后 tag 构建是两次冷编译（debug + release），`release.yml:49` 的 `timeout-minutes: 60` 建议提到 90（未实测）。

**Nit**

- ACL 解析器 fail-closed：以后在 `src/*.ts` 写 `// invoke(cmd)` 的注释会让 gate 红（可接受，但要知道）；`invoke('it's')` 会把名字读成 `it\`；`const call = invoke; call('x')` 仍是静默漏，可把 `= invoke` 纳入那条拒绝正则。
- DST 日窗口是固定 86 400 s、`tz` 取 `now` 的偏移（只保证中国，测试里已注明）。
- `fetch_usage` 的编排层（query 拼装、`apply_today` 顺序）无测试；`today_query` 可抽成纯函数。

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
- 设置文件解析失败会把 `auto_start` 一起重置（`load()` 回落默认值，启动自愈看不到 `AutoStart: true`，随后保存会删掉 Run 值）。启动对账 HKCU 已做（PR #48，修复式自愈，PLAN §7）。
- 「tag 读不出」与「网络失败」仍共用一个 `check_failed`（要新字段和文案，属设计决策）。
- 两处 6 h 缓存（CLI latest、app 自更新）都用 `Instant`，Windows 上不随睡眠推进（改墙钟要动 state 类型）。
- gitleaks 的 full history 只靠 `fetch-depth: 0`，未显式 `--all`。
- `apply_panel_size` 每个 tick 仍无条件 `set_size`/`set_position`（低风险）。
- login 的 `pending`/`verifying` 微时序（修法要 CAS 双检，窗口微秒级）。
- recovery：generation 先 bump 后 destroy（前提未经证实）、协调器 panic（release 是 `panic = "abort"`）。

## 下一步

1. **发布后收尾**：本 PR（`docs/release-1.0.8`）合并后无 open PR；重生成 `REVIEW-PACK.md`（`--diff-from v1.0.8`）。Latest = v1.0.8 已确认。
2. **v1.0.8 中性审查的 deferred polish（下一轮 cleanup PR 候选）**：
   - `range_shape` 混合文档边界：一行 `buckets: []` + 一行改名 `buckets`（有内容）当前会被当成空闲日放行；建议「任一行缺 `buckets` 数组即失败」。
   - CI（`ci.yml` 三处）与 `scripts/gates.sh` 的 `python` 步骤补 `PYTHONUTF8=1`（`release.yml` 已设）。
   - PLAN §7 补一句：`AutoStart: true` 时缺失的 Run 值也会在启动时被补写（与任务管理器写入 `StartupApproved` 的禁用情形不同）。
   - 前端 `renderAppUpdate` / `renderVersion` 无自动化测试（引入 `node --test` 或明示接受）。
   - `biz_data` 多币种：只读 `data[0]`（账号币种）的已知限制记录。
   - tray tooltip 的 128 wchar 上限断言。
3. **旧 backlog（沿用）**：`usageBase` 单字段（review-m4）、skills reload、env-note priority、unreadable-root prune、dead `close_login`；以及此前的 review 5 minor / 3 nit（`release.yml` 的 `timeout-minutes: 90`、PLAN today 措辞、range 整体失效与 `token-expired` 无退避、窗口描述符尾部追加风险、四份文档共用 base）、#34 独立审查遗留（today 失败拖垮月合计的改法、`verify_user_token` 探 range、cost 的 `data[0].currency` 校验等）。
4. **Slint 分支**：H2 与它无关（那边没有 `check_cached`），仍落后 `main` 40+ 提交，v2.0.0 的七条切点未动；today 的 UTC 缺陷那边同样存在（同一份解析逻辑），移植时要一起带上。
5. **main 指针**：`11e9d8f`（v1.0.8 tag）；本收尾 PR 的 squash 提交见 `git log`。
