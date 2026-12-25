# HANDOFF archive — Quota Tray

> 已归档的进度快照：v1.0.x 的发版、审查与调参记录。**只作历史，不是现状**——
> 现状在 `HANDOFF.md`，契约在 `PLAN.md`。之所以搬走：快照越积越厚，11 月 15 日的
> 调参会被当成今天的规则来读。
> 2026-12-06：本文件原名 `STATUS-archive.md`，同源的 `STATUS.md` 改名为 `HANDOFF.md`；
> 下文里的 "原文自 HANDOFF.md 搬入" 指改名后的同一份交接文档。

## 2026-12-05 → 2026-12-06 v1.0.5 → v1.0.8：七轮复审、today 修复与发版

> 以下原文自 `HANDOFF.md` 搬入（2026-12-06），只作历史。用户可见条目见 `CHANGELOG.md`。

### v1.0.8 发布（2026-12-06）

- 三个功能/修复 PR，均带测试与同提交文档（PLAN/AGENTS/CHANGELOG/README）：PR #48（`0d61693`）autostart 修复式自愈；PR #50（`8628962`）空闲日 "today" 修复；PR #49（`9fdc60e`）更新提示（托盘第四行 + 面板 `Update` 徽标，仍只查不换）。
- **审查**：证伪轮（code-reviewer 全量）发现 1 major + 2 minor，全部修复；中性轮（code-reviewer 全量）**approve**，0 critical/high。
- **发布过程**：版本五载体 1.0.8 + CHANGELOG 定稿（PR #51，`97a698b`）；首次 tag 触发的 release 构建**失败**——`@tauri-apps/api` 2.13.0 与 Rust `tauri` 2.12.7 版本失配，而 CI gates 不跑 `tauri build`；PR #52（`11e9d8f`）把 `@tauri-apps/*` hold 回 `~2.12.x`、加 dependabot ignore 与 AGENTS 说明；tag 重打到 `11e9d8f`，workflow 绿，draft 三资产（`QuotaTray.exe` 7,280,640 B、`QuotaTray-v1.0.8.zip` 4,206,420 B、`SHA256SUMS.txt`）与 GitHub digest 逐字一致，人工 Publish，Latest = v1.0.8。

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
- **minor**：① 文档把「跨目录」写成「跨卷」；② 凭证门只在写侧；③ `write` 失败路径留 tmp；④ HANDOFF 指向不存在的分支。
- **nit**：`!dir.exists()` 断言钉实现细节；原子写有三份实现且清理策略漂移 → 收敛成一份。

**第二轮**（提交 `9b3ebb9` 之后，同一方式，审查 `e29e10c..HEAD`）：**0 blocker / 0 major / 7 minor / 3 nit**。真问题都修了：

- 成因写错（**便携模式下 `config_dir()` 与 `shared_dir()` 是同一目录**，不可能跨卷；真实路径是 `APPDATA` 未设置时 exe 目录 vs `%USERPROFILE%`），且「tmp 一定留下」应为「rename 失败才留下、且是永久的」→ `CHANGELOG` 两版、`AGENTS`、本文件全部改正。
- `clear_cache` 第二行还在删旧的固定名 `.tmp`，重构后成了死代码 → 改为按前缀清扫 per-pid 临时文件。
- settings 的清理测试用名字前缀过滤，回退成固定名 `blocked.tmp` 仍会绿 → 改为断言整个目录内容。
- 读侧门零覆盖 → `load_cache_if(dir, creds)` + `a_cache_left_on_disk_is_not_read_without_an_account`（测试 94 → **95**）。
- 换号场景（门只证明「有账号」）→ 写进 PLAN/AGENTS 的已知边界，不修。
- HANDOFF 说「未提交」但改动已在提交里、以及「三处 `create_dir_all` 统一」不成立 → 本节改正。

**第三轮**（全量，`e29e10c..37ea29f`，CI 已绿故不查格式/编译）：**0 blocker / 0 major / 2 minor / 3 nit**。

- **M1 文档把症状写错**：我写的四处（CHANGELOG 英中、PLAN §5.1、AGENTS 索引 trap）都说「每个 tick / 每次轮询全量重扫」。实际 `scan_inner` 每次从磁盘 `load_index()`，索引写不进去时**奇数 tick 的 `scan_known` 从空索引开始**：面板掉到 0、并发一条全零事件，偶数 tick 的全量扫描再补回真值——每两分钟在 0 与真值之间跳，走树也一次没省下。四处 + `kimi_usage.rs` 的注释一起按实测改写；CHANGELOG 补上用户真正会抱怨的那一半。
- **M2 `clear_cache` 漏掉旧版本的固定名 tmp**：≤v1.0.5 的写入器用 `deepseek-cache.json.tmp`（失败不清理），而新前缀只匹配 `.tmp-<pid>`；改那一行时正好把它唯一的清扫路径删了 → 现在两行都删。
- **N1** `write_atomic` 注释说「两个写者」——per-pid 只对**跨进程**成立，同进程内两个写者（`deepseek-endpoints.json`）共用同一个 tmp；注释改成如实（crash guard，不是互斥）。
- **N2** `kimi_usage` 那条新测试的「beside」既不测也钉不住（同卷下把 tmp 放回 `shared_dir()` 仍会绿）；测试名与 AGENTS 的措辞改成它真正断言的东西，结构属性由 `write_atomic` 单点保证。
- **N3** HANDOFF 的「待 push + PR + CI」已过期 → 本节改正（PR #38、CI 绿、待合并）。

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

## 2026-11-29 v1.0.5：两轮审查、设置窗 App 分区与固定底栏（已发布）

> 这一节是发版前（17:35）的交接快照原文，发版完成后归档；用户可见条目见 `CHANGELOG.md` 的 `[1.0.5]`。

- **发版链路**：`main` `842aeb0` → `b55da5d`（tag `v1.0.5`，2026-11-29 发布为 Latest）。工作分支 `fix/six-domain-review`（`b35cddd`，比 main 多 1 个提交：六域审查的全部修复 + 两个安全项 + 文档精简，46 文件 / +1646 −1153）squash 为 `7c370e1`；`b55da5d` 是发版提交；`7a5b3a3` 只改 release notes 的双语换行。版本载体在发版时从 1.0.4 升到 1.0.5。
- **第一轮（六域审查，`b35cddd`）**：

| 域 | 内容 |
|---|---|
| 自更新 | 未检查态不再渲染 `Up to date.`（载荷加 `checked`）；**失败**的检查清时间戳；`force` 加 30 s 地板 |
| DeepSeek 数据 | usage 缺 `data.biz_data` 信封判 `parse-error`；两条 base 走查改成「任何失败都继续」，transient 优先于 refusal |
| DeepSeek 凭证 | 迁移与 Clear 互斥且拒绝写回空文件；`seal` 不再降级明文；undecryptable 改逐字段；金额越界按缺失；`verifying` 先取 pending 再放锁；endpoints/models 缓存改 temp+rename |
| recovery | `dead` 只在 `reload()` 成功后清，失败即升级重建；不可读 kind 归类为渲染失败；轮次中到达的 show 请求不再被吞 |
| 运行时 | 间隔归一到 1/5/10/30（读+写）；`work_area_phys` 失败回退整屏；托盘菜单按光标所在显示器夹取；`--test-login` 用一次性单线程 runtime |
| Kimi 数据 | 会话日志「增长式重写」用续读点指纹识别（索引 `v→3`）；10 位时间戳按秒；CLI 版本检查加 6 h 缓存；5 小时卡按 `window` 描述符选；缓存块显示扫描时间；`Bucket` 统一 camelCase |
| 前端 | CLI 行改真 `<button>`；`Not configured` 改中性；Check 按钮只在点击检查期间禁用且旧回答不覆盖新回答；settings 两个 `listen` 并行；skills 失败清空列表且防并发 |
| 安全 | 捕获通道：发送函数自校验 origin + per-window nonce（页面伪造不出）；命令按窗口拆（`quit_app` 只有面板能调），新增 `scripts/check_command_acl.py` 并在 CI 里跑 |
| 发布链路 | notes 门禁要求章节有实体条目且 `[Unreleased]` 为空；打包先全部 `.part`，exe→zip→sums 顺序落位 |
| 文档 | HANDOFF 历史搬进 `docs/HANDOFF-archive.md`（250→58 行）；删 `docs/SPEC_EN.md`（保留中文原版 `docs/SPEC.md`）；门禁清单收敛到 `scripts/gates.sh`；README 目录表指向 AGENTS；`demo/ui-demo.html` 支持 `?focus=<id>` |

- **第二轮（审这批修复本身）**：5 个分区独立复审，1 Critical / 4 High / 7 Medium / 24 Low，修掉 1C + 4H + 7M + 16 条机械性 Low；随后 5 分区复审又报 3 High / 8 Medium / 15 Low，**3 个 High 全部是本轮修法自身引入的**（recovery 的 `show_healed` 没消费 `pending_show`、CLI tag 正则误杀 `@scope/name@x.y.z`、last-good 回填让「未配置 / token 过期」文案不可达），同轮修掉；只剩 login 的 `pending`/`verifying` 微时序 1 条 Low。

| 级别 | 内容 |
|---|---|
| Critical | `kimi_usage` 索引读写版本不一致（写 `v:3`、读 `v:1`）→ 每两分钟全量重扫、另一分钟报全零；改成共用 `INDEX_V` + round-trip 测试 |
| High | recovery `Class::Missing` 先复查存活（不再重建刚被 reload 救活的窗）；自更新 force 语义（地板只约束后台、force 等闸门、`app-update-status` 事件、前端世代号）；`release.yml` 补 contrast/ACL；半个 env 的 `source`/`env` 修正 |
| Medium | usage base 先验形状再记；`/models` 回到每进程一次；钱包 snake_case fail-closed；设置窗 `allSettled`；用量金额跟随 `currency`；托盘创建失败重试；ACL 脚本补 login/remote/别名三项 |
| Low（已修） | Theme 归一化、`parse_semver` 四段拒绝、CLI 预发布 tag、skills 失败不缓存空表、快照不覆盖新事件、扫描中 Refresh 补跑、空输入中性、最后一行 10px、CSP connect-src、日志清洗、zip 顺序文档、`gates.sh --locked` |

- **验证**：`bash scripts/gates.sh` 全绿（两轮修复后重跑）：71 tests、`clippy -D warnings`、`tsc --noEmit`、`npm run build`、contrast 20/20、command-ACL、版本载体一致。运行时自检（debug exe，17:49-17:50）：`--test-usage` scan1/scan2 均为 `2834/1634`（C1 的实证，scan2 约 40ms）；`--test-app-update` = `current=1.0.4 latest=1.0.4`；`--test-deepseek` = balance + usage 正常；`--test-login` = 四窗 + `LoginWindow OK` + `capture channel OK` + `fetch capture OK`；`--test-ui` 四窗 OK。视觉产物（`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png`）已重生成。
- **明确不修**：recovery generation 先 bump 后 destroy（前提未证实）、协调器 panic（release profile 是 `panic = "abort"`，guard 不执行）。其余遗留清单随快照转入当时的 HANDOFF，由 2026-12-03 的快照继续跟踪。

## 2026-11-29 设置窗新增 App 分区（自更新检查，只查不换）

- 用户问「能否加 tauri updater」。查证：官方 `tauri-plugin-updater` 在 Windows 上只执行 MSI / NSIS 安装包（`install_inner`：NSIS 跑 `/S /UPDATE`、MSI 走 msiexec，然后 `exit(0)`），而本仓库 `bundle.targets = []`、PLAN §8 P5 已决定不出安装包；把裸 exe 交给它只会从临时目录再起一个未更新的实例。看完「便携自更新」（下载 → 校验 → 改名替换 → 重启）的机制后，用户决定：**只做检查 + 打开 Release 页面**，替换由用户自己下载覆盖。
- 落地：`src-tauri/src/selfupdate.rs`（端点、纯函数判定、`parse_tag` 只认裸 `vX.Y.Z`）、命令 `check_app_update` / `open_latest_release`、`--test-app-update`、`tests/fixtures/gh-release.json` 的 3 个解析/判定测试、设置窗第四个分区（`App`：版本行 + Check / Open release page + note）。`update.rs` 只把 `http_client` / `parse_semver` 提为 `pub(crate)`，语义未变。
- 语义要点：6 h 缓存**只给成功**盖时间戳（离线启动不会把 `Check failed` 钉一整天）；单飞；检查失败用次级墨色不用红（PLAN §3.5 已补一句区分「抓取失败」与「检查失败」）；`open_latest_release` 不收前端传的 URL。
- 契约与文档：PLAN §2 / §3.5 / §5.4（新）/ §8；AGENTS.md 五条 trap + 自检清单；SECURITY.md 那句「no auto-update check of its own」已改写；CHANGELOG `[Unreleased]`、README 双语。
- **设置窗保存按钮改结构（用户选 C）**：`App` 分区把抽屉推到 756 px，本机 752 px 工作区下窗口上限 677、卡片被夹到 621，`Save settings` 落到折叠线以下约 125 px；收起态只剩约 19 px 余量，压缩救不回来。四个版式（A 现状 / B 吸底 / C 固定底栏 / D 即时生效）画在 `demo/settings-save-demo.html`（404×677 真实窗口，pane 实测 client 573 / scroll 696，确实在滚），用户选 C：按钮移出 `.pane` 进 `.footer`，`reportHeight()` 加上 `footer.offsetHeight`。该 demo 已冻结为决策记录（生成器删掉，和 `panel-demo-a/b/c` 同类）。
- **recovery #3 修复 + #2 重新定性（2026-11-29）**：`ProcessFailedKind()` 读失败经 `KIND_UNREADABLE` 归类为「先重载、重复再重建」；同时修掉真正的白屏路径——`dead` 原来在**安排**重载时就清掉（不是重载成功时），且 `reload()` 的 `Err` 被丢弃，WebView2 又不会重报一次失败的重载，于是那个壳到会话结束都能被 show。现在只有重载成功才清 `dead`，失败（或窗口已不在）立即升级为重建。
  六域全量审查（同日）判定原「#2 · 重建批次期间 ProcessFailed 被丢」是**误诊**：`rebuild()` 只被唯一的协调器任务调用，而它 `await` 整轮，所以那个单飞闸门不可能被第二个调用撞上；并发的 `ProcessFailed` 本来就排在那条 mpsc 通道里、下一批合并处理。我先按原描述加的 `rebuild_queue`/`next_round` 是死代码，已整体回退（连同那条断言死代码的测试）。真正会丢的是**轮次进行中到达的 show 请求**（`pending_show` 在 do_rebuild 快照之后插入、又被 Ok 分支按 `labels` 清掉），已记为已知未修第 2 条，待单独决定。
- **全局 tauri CLI 卸掉**：PATH 上原来有个 `@tauri-apps/cli@2.12.1`（仓库用 2.12.6），`tauri build` 与 `npx tauri build` 会走不同版本；现在只剩 `npx tauri`（解析到本地 2.12.6）。
- 版本载体未动（仍 1.0.4），随下一次发版一起出；`main` 是 PR-only，改动走 PR。
- **同日清空远端 PR**：Dependabot #24（tauri 2.12.6→2.12.7，squash `9c850a0`）与 #23（@tauri-apps/cli 2.12.5→2.12.6，squash `db6b2dc`）都是 `mergeStateStatus=CLEAN`、所需检查（gitleaks + Build & test）全绿，已 squash 合并并 `git pull --ff-only`（只动两个 lock 文件）。拉取后按仓库规矩重跑门禁：`cargo fmt --check` / `clippy -D warnings` / `cargo test`（61 passed）/ `tsc --noEmit` / `vite build` / `check_versions.py` 六项全绿。

## 2026-11-21 PR #11（已合并）：usage 错误信封 + 数据层加固

- PR [#11](https://github.com/shawn-0106t/quota-tray/pull/11) squash 为 `183a686`（base `940e789`）。这是 Slint 分支全量审查里 **`main` 也有** 的那部分：usage 抓取的每个 2xx 先过 `token_accepted`（死 token 的 `200 + {"code":40003}` 不再变成全零月份、覆盖 last-good、记住坏 base）；`get_i64` 接受浮点/十进制字符串；`used:null` 回退到 `limit - remaining`；聚合计数器饱和；`settings.json` 临时文件 + rename；Clear 先 bump `new_session`/`note_clear` 再清文件；`credentials::save` 返回 bool，登录窗显示 `verified, not saved`、手工粘贴报 `save-failed`；新增 2 个测试（null used、numeric fallback）。
- CI：`Build & test (windows-latest)` 2m4s、gitleaks 10s、CodeQL rust 9m0s，全 pass；合并前 `mergeStateStatus=CLEAN`。
- Slint 线（`spike/slint-demo`，worktree `../quota-tray-slint`）：P5 完成；`PARITY.md` 66 行矩阵无 ❌；全量审查 1 Critical / 9 Major / 若干 Minor 全部修复（`7040338` + `d18137d`）；`ci-slint.yml` 首跑因 pinned toolchain 缺 `rustfmt` 失败，补 `components: rustfmt, clippy` 后 **5m10s 全绿**（run `44897311480`）；分支在 `32f4157` 并已推送。审查明细见 `spike/p5/REPORT.md` §9。
- **下一步（本段写于 PR #11 合并时，状态已由 2026-11-21 的发版段取代）**：① 拍板 Slint 与 Tauri 的发布线（`spike/HANDOFF.md` §9）；② 决定 `[Unreleased]` 是否打 `v1.0.3`；③ 真机缺口（100/150/200% DPI、多屏、登录成功 exit 0、网络失败文案）。①② 已于 2026-11-21 结案：v1.0.3 定版并合入，Slint 走测试版通道。

## 2026-11-21 v1.0.3：两个 Dependabot PR、发版、发版前审查

- **远端 PR 清空**：Dependabot [#9](https://github.com/shawn-0106t/quota-tray/pull/9)（`@tauri-apps/api` 2.12.4→2.12.5）与 [#10](https://github.com/shawn-0106t/quota-tray/pull/10)（`tauri` 2.12.5→2.12.6、`regex`、`tauri-build`）squash 为 `9a35c21` / `35d7112`；发版分支 rebase 到新 `main` 后用 `npm ci` + 全量 gates 重验。
- **发版 PR [#13](https://github.com/shawn-0106t/quota-tray/pull/13)**：五载体 1.0.3、`[Unreleased]` 定版为 `## [1.0.3] — 2026-11-21`，squash 为 `4150e19`；`main` 的 CI 2m 内 success；release exe 7,204,864 B、`FileVersion=1.0.3`、`--test-ui` 四窗 OK、`--test-deepseek` 打到真实余额。
- **发版前 delta 审查**（v1.0.2..main 只有 ~165/60 行、10 个文件；两个只读 `explore` + code-review skill）抓到 4 条真问题并已修（PR `fix/v1.0.3-review`）：usage 抓取在第一个「200 + 错误信封」的 base 上直接 return，被记住的失效端点会把自己钉死（现在按校验路径走完候选，只有没有任何 base 接受才报 `token-expired`）；`credentials::save` 在 shared 写失败、私有回退成功时仍报成功，而 `read_raw` 优先读 shared，等于「verified, saved」是假的（现在只有读路径真能看到才算成功）；`parse`/`kimi_usage` 各有两处求和没饱和；`amountLeft: 1e300` 经 `as i64` 饱和成 `i64::MAX`，钱包会显示 ¥922 亿（现在越界按缺失处理）。新增 2 个测试，且**都验证过「去掉修复就变红」**。
- **CHANGELOG 缺口**：PR #8（2026-11-20）的三条用户可见修复从来没进过 CHANGELOG——`--ink-3` 对比度、毫秒 `expires_at`、`limits[0]`（最后这条其实 v1.0.2 就是 `first()`，只是补了测试，所以不算用户可见）。前两条已补进 1.0.3，否则 Release notes 会漏报。
- **已知残余（不修，记录在案）**：Clear 与捕获之间有一个很窄的窗口——`submit_token` 在捕获时读 epoch，Clear bump 之后、`login::close` 再次 bump 之前落地的候选会采用新 epoch 并通过校验。实际要靠网络往返快过窗口销毁才可能命中，且 CloseRequested 的 `new_session()` 是第二道闸；Slint 壳用「kill + wait 再清」从根上避免。改状态机风险高于收益，留到两壳收敛时统一。

## 2026-11-21 全量审查（六域）

用户要求「保证质量，对 tauri 做一次全量 review」。做法：按域派六个只读 `explore`（加载 code-review skill）——Kimi 数据层、DeepSeek 数据层、运行时/命令、recovery+登录窗、前端、发布链路与文档契约——每条结论我自己回代码复核后才动手。

**已修（13 条，全部在 1.0.3 里）**：余额响应的形状校验（Critical：错误信封会被解析成 ¥0.00 并覆盖缓存，还让被拒的 API key 通过「验证后保存」）、捕获钩子的 origin 门（Critical：任何文档的 Bearer 头都会被送去 DeepSeek 校验）、非 JSON 的 2xx 不被记成 usage 端点、Kimi 空报文不再算成功、`used_ratio` 溢出、`/models` 的「每进程一次」守卫、未配置 ≠ 失败（托盘文案 + 30 秒重试）、Alt+F4 关设置窗的收起判定、`panel_hiding` 锁死、表头在 pane 之前翻、持久化 tab 的测量顺序、主题快照覆盖事件、skills 滚动条对比度。细节见 `CHANGELOG.md` 的 `[1.0.3]`。新增 4 个测试，其中 3 个验证过「去掉修复就变红」（53 tests）。

**两条判为不改**：① skills 窗关闭不跑收起判定——PLAN §7 要的就是「关 skills 后焦点回面板、面板保持可见且前台」，设置窗才需要补判定；② `fmtTokens` 在 999950–999999 会打印 `1000K`——只影响 50 个取值，仓库没有 JS 测试框架，改动收益低于回归风险。

**第二轮（审上面这批修复本身）**：又派了两个只读审查（Rust / 前端+CI），抓到 4 条真问题并已修——① 看门狗没有代次，`hide #1` 的看门狗会误清 `hide #2` 的闩，导致第二次 hide 的 `finish_hide` 变成过期回调、窗口不消失（现在 `panel_hide_gen` 对代，且超时直接**完成**这次 hide 而不是只清标志）；② Kimi CLI token **过期**被并进「未配置」，托盘会把旧百分比长期显示且不再 30 秒重试（现在 `describe().expired` → `token-expired`，真机 `--test-fetch` 已从 `no-token` 变成 `token-expired`）；③ 「未配置」被画成红字，违反「红只表示失败」（现在中性色，`PLAN.md` §5.2/§5.3 同步为实际规则）；④ 校验路径仍会把非 JSON 的 2xx 记成 usage base（现在跳过该 base）。另外 `/models` 的尝试改成原子领取（并发的两次 fetch 不会各发一次请求），并补了 pin 住 wire 错误码的测试（**55 tests**）。复审还指出 `no-user-token` 的表头行为与 PLAN 不符——按仓库规矩**改 PLAN**（新规则更诚实：余额仍是实时的，就写 `Updated`），不是把行为改回去。

**已知未修（按风险排序，需要单独决定）**：下面每条都标了归属——这些是**对 Tauri 构建做全量审查**时发现的（`【仅 Tauri】`），`【两壳】` 表示 Slint 壳通过同一份 `quota-core` 代码共享同一个缺口。

1. 【仅 Tauri】**两个 fetch 没有 single-flight**（**已于 v1.0.4 修复**：单飞 + 跳过不排队）：悬停预取与手动 Refresh 可并发，后到的旧样本会覆盖新的，且失败可能被成功样本吞掉（`polling.rs`）。要修得加每个 provider 的互斥或队列。
2. 【仅 Tauri】**仍未修（原描述有误，见下）**：rebuild 批次期间到达的 `ProcessFailed` 原来被丢弃，SPEC 22.4 要求排队合并（`recovery.rs:664`）。只有当两个窗口在同一秒内崩才触发。
3. 【仅 Tauri】**已于 2026-11-29 修复**：`ProcessFailedKind()` 读失败 → `LogOnly` 且不标 dead：真崩会被当成已知良性项，白屏窗口照常 show。
4. 【仅 Tauri】**`verifying` 有一条 µs 级保持 true 的路径**（`login.rs` 的 pending 分支在 epoch 检查之后又置 true）；命中后本次会话的候选只进队列不校验。
5. 【两壳】**`kimi_usage` 的增量索引只认「文件变小」**：被重写成**更大**的同一路径会从旧偏移续读并重复计数。
6. 【两壳】**`line.time` 没有量纲校验**：秒级时间戳会落进 1970 桶并被索引永久剪掉。
7. 【两壳】**`credentials.rs` 只有 1 个测试**：30 秒余量、TOML 正则、`describe()` 与 `resolve()` 的一致性全靠 `--test-fetch` 现场验证。
8. 【两壳】**`home_dir()?` 挡在 `KIMI_CODE_HOME` 之前**：服务/计划任务上下文里没有 `USERPROFILE` 时会误报未配置。
9. 【仅 Tauri】**`work_area_phys` 忽略 `SystemParametersInfoW` 的返回值**：失败时整个 `RECT` 为 0，窗口会算到屏幕外。
10. 【两壳】**自启只在 Settings 保存时对账**：settings 说开、注册表值丢了，只能靠用户再点一次 Save。
11. 【仅 Tauri】**capability 只覆盖 `core:default`**：应用自身命令不受 ACL 约束（四个本地窗口共享命令面），且 `core:default` 含 `tray:allow-remove-by-id` 等前端用不到的权限。已在 `SECURITY.md` 写清实际边界。
12. 【仓库】**打包脚本在两次 rename 之间被杀**会留下新 checksum 配旧 zip（`release.yml` 的 timeout 或 runner 取消）；`fmtTokens` 见上。

## v1.0.2 的四轮审查与处置（2026-11-15）

发版的是一条修复，但它被独立只读审查磨了四遍；每一轮都抓到真东西，记录在此以免重复劳动：

| 轮 | 范围 | 发现 | 处置 |
|---|---|---|---|
| 1 | P4 的登录链路（spike 线） | 1 Critical / 3 Major / 9 Minor（父进程存活检测、父进程侧 epoch 兜底会抹掉手工粘贴的凭证、`--test-signin` 会覆盖凭证文件……） | 全部处置，见 `spike/p4/REPORT.md` §4.3 |
| 2 | `5d95f1f` + `f92748f`（v1.0.2 定版） | 2 Major / 10 Minor（`Err` 从死代码变热路径却无重试；`AGENTS.md` 仍写「2xx 即通过」） | `c7f0594` + `96c8a3c` |
| 3 | `c7f0594` + `b016576` 的增量 | 1 Major / 6 Minor（拒绝优先级没覆盖所有出口；睡眠期间的新候选被吞；`reset()` 不 bump epoch） | `b016576` + `4ba92ee` |
| 4 | `4ba92ee` 的增量 | 2 Major / 7 Minor（拒绝优先级反过来吞掉了重试；`reset()` 把 bump 放到了「重新前置已有窗口」路径上） | `e6e30f7` |
| 5 | 整条验证路径通读（`a63b271` 之前的所有补丁） | 2 Major / 6 Minor（重试循环里 `set_title` 排在 epoch 闸门之前，被取代的 future 会写坏新窗口标题并偷走它的队列；`open()` 的前置分支 `reset()` 又破坏单飞） | `2d06418` |

第 3–5 轮抓的都是**上一轮修复自己引入的**问题（第 5 轮之前没人通读过拼起来的整条路径）。**已知缺口**（不打算在发版前修）：`verify_and_save` 的决策表没有测试，只测了 `transient()`——要钉住需要把决策抽成纯函数，那是一次结构改动，留给 P5；以及 `--test-login` 无法复现「验证在途时重新前置窗口」的时序，这条只能靠真人登录验一次。

## 一句话

**v1.0.2 已在 `https://github.com/shawn-0106t/quota-tray` 发布**（2026-11-19 16:07 UTC；当时标记 Latest，此后是 v1.0.3 / v1.0.4）：「验证后保存」读信封（1.0.1 对坏 token 照样通过）、设置窗标题固定、DeepSeek 凭证与网络缓存移入共享的 `%APPDATA%\QuotaTray\shared`、Kimi 报文解析修好（`booster_wallet` 与周窗口百分比）、Clear 在手工粘贴验证途中也留得住；另有一批审查 Minor 与发版门禁（`release.yml` 在构建前重跑 tsc/fmt/clippy/test）。上一版是 v1.0.1（2026-11-15）。

## 2026-11-15 tab 切换动效重做（按 Windows 原生 motion）

- **起因**：切 tab 时卡片顶边瞬移 73–215px（`demo/heights.py` 实测 Kimi 330 / DeepSeek 单模型 403 / 四模型 545），再叠 120ms linear 淡入、旧 pane 直接 `hidden`，读起来像闪一下。
- **做法**（契约见 `PLAN.md` §3.6，已重写）：窗口只在切换开始时**一次性**放大到两屏较高者（不可见——卡片在窗口内 bottom-anchored，多出来的空间在卡片上方且透明），`.panes` 的高度在 WebView 内按 WinUI 数值动：长高 200ms / 收缩 167ms、进场 `cubic-bezier(0,0,0,1)`；两个 pane 各 167ms 交叉淡入淡出（旧内容走退场曲线，盖到格子收完再消失——不用 WinUI 的 83ms，否则中段会露空白纸色）；结束时窗口缩回新高度、卡片不动。footer 与卡片底边一起钉住，移动的只有卡片顶边（header + tab 条）。
- **结构改动**：`index.html` 两个 pane 外包一层 `.panes`、`<body class="panel">`；`body.panel > #root` 改成窗口内 bottom-anchored；旧 pane 切换时提离文档流（`.pane-leaving`），所以测到的高度永远只由当前 tab 决定。`main.ts` 里的 `MOTION` 是唯一一处可调的时长/曲线，`prefers-reduced-motion` 走瞬时路径。
- **审查**（explore + code-review skill，只读）：1 Major / 6 Minor，全部处置——(1) `resetTabMotion()` 现在自增 `tabRun`，面板收起后停在 rAF 上的 coroutine 醒来只会看到过期世代号，不会再重放一次旧切换；(2) 动画起跑前重读实时高度，resize 期间的 poll tick 会触发一次 retarget，不再在收尾时「啪」一下补齐；(3) 底边锚定把裁切移到顶部，因此内容高于实时视口时给卡片加 `.clamped`（`max-height` + 内部滚动），避免工作区夹取时 header/tab 被裁掉；同时 `reportHeight()` 改报 `scrollHeight`（内容高）而不是被夹过的 `offsetHeight`；(4) 收缩改用退场曲线（原来两个方向都用进场曲线，首帧就走掉 45%）；(5) 「旧 pane 画在新 pane 之上」确认是刻意行为并写进契约；(6) demo 生成器显式剥掉 `body.panel > .root` 规则（demo 的 `<body>` 没有 `panel` 类，这些选择器本来就不命中，留着只是死规则）；(7) 三处文档与代码不一致的说法按实际行为改写。
- **二轮（delta）复查**：只审 7 处修复的 diff，又报 1 Major / 7 Minor，全部处置——**Major**：`.clamped` 在切换路径上完全没被维护，工作区夹取时整段长高动画会把 header + tab 顶出窗口上沿（修：`playTabSwitch` 起跑前按「实际视口 < 目标高度」再判一次）；**Minor**：`.clamped` 用 resize 前的视口判定，每次内容长高会闪一帧滚动条（修：挪到 resize 落地后的 rAF 里判）、460ms 救援定时器可能砍掉正在跑的动画（修：加 `tabStarted` 闸门，只救「动画没起来」的 coroutine）、滚动条 CSS 重复两遍、demo 剥规则的注释理由不成立且正则会跨注释匹配（修：`[^{}*/]*` + 改写理由）、AGENTS/CHANGELOG 的 "pre-sized ONCE" 与 retarget 矛盾、AGENTS 把设置窗的 `max(offsetHeight, scrollHeight)` 公式挂在面板上、HANDOFF 的验证指针指空。另确认 7 处修复中 `tabRun`、`cardHeight()` 算术、`scrollHeight + 2` 稳态等值、CSS 夹取几何、曲线/`fill: forwards` 清理都成立。
- **三轮（全量复核，逐条按前两轮对照）**：**0 Critical / 0 Major / 7 Minor**，结论「可以发 1.0.1」。已处置 7 条——表头时间戳比内容早 1–4 帧（`renderStamp()` 挪到 pane 翻转处，radio 仍即时反馈）、`switchTab` 的错误兜底缺世代号（`run` 提到调用方再比对）、`chrome` 与 `end` 量的是两个盒模型（`.panes > .pane { display: flow-root }`，今天零布局变化）、`reportHeight` 的 `.clamped` 判定拿旧 `natural`（rAF 里重测）、`package-lock.json` 仍写 1.0.0（已升）、收缩期空白带（`MOTION.fadeOut` 83 → 167，旧内容盖到格子收完）、CI 缺「载体版本一致」校验（新增 `scripts/release/check_versions.py`，CI 每次推送跑、release 带 `--tag` 跑）。
- **四轮（增量：`fadeOut` 167 + 版本门禁）**：2 Major / 8 Minor，全部处置——AGENTS 的发版步骤仍写「三处」而门禁要五处（改成五载体 + `npm install --package-lock-only`，第 4 步同步改口）、`Cargo.toml` 版本解析取「文件里第一个 `version =`」（改用 `tomllib` 读 `[package]`，`Cargo.lock` 也改成 tomllib 扫描，`version.workspace = true` 会如实报 missing）、`--tag ""` 被当成「不校验」（改成 `is not None` + `vX.Y.Z` 格式校验）、缺文件时抛 traceback（改成一行提示 + exit 1）、stdout 阻塞导致摘要印在表格之前（`flush=True`）、`fadeOut` 与格子时长之间的隐含不变量（`Math.min(fadeOut, 格子时长)` + 注释写明）、「v1.0.1 已发布且锁文件过期」措辞不实（1.0.1 其实未发）、AGENTS 仓库布局漏了新脚本、CHANGELOG 没提新门禁且 release 里门禁跑在 `npm ci` 之后（补 `### Added` / 中文「新增」，门禁提到 `npm ci` 之前）。
- **验证**：`npx tsc --noEmit` / `npm run build` / `cargo fmt --check` / `cargo test`（29 passed）/ `--test-ui`（四窗口 OK）全绿；用 CDP 逐帧采样真实打包产物：长高 200ms/进场曲线、收缩 167ms/退场曲线、内联固定值、结束时高度回调、连点打断后无残留，以及「resize 期间数据到达 → 窗口与终点一起 retarget」都对；README 截图重生成后与仓库**字节一致**（稳态几何未变）；真机 CU 截图 + 60fps 录屏：Kimi 1222 ↔ DeepSeek 585 切换后窗口高度精确等于卡片 + 56，录到的收缩过程逐帧无裁切（圆角与阴影完整）、footer 与底边不动。
- **发版（2026-11-15）**：提交 `311f076` push 后 CI 全绿（新门禁 `Version carriers agree` 作为第 3 步通过）；annotated tag `v1.0.1` push → `Release (draft)` 全绿（tag 门禁 → 构建 → 打包 → 取 CHANGELOG → 建草稿）；草稿三件资产 `QuotaTray.exe` 7,171,072 B、`QuotaTray-v1.0.1.zip` 3,981,792 B、`SHA256SUMS.txt` 167 B，下载后 `sha256sum -c` 两条 **OK**，**2026-11-15 07:30:32 UTC 已 publish 并标记 Latest**。

## 两次发版的记录（2026-11-14）

| 项 | v1.0.0 | v0.1.0 |
|---|---|---|
| tag | `v1.0.0`（annotated）→ `e984c61` | `v0.1.0`（annotated）→ `39f691d` |
| publish | 2026-11-14 13:02 UTC（Latest） | 2026-11-14 12:35 UTC |
| 资产 | `QuotaTray.exe` 7.17 MB、`QuotaTray-v1.0.0.zip` 3.97 MB（92 项 = 91 源文件 + 根目录 exe）、`SHA256SUMS.txt` | 同名同构，版本 0.1.0 |
| 资产校验 | 三件下载到本地 `sha256sum -c` → 两条 **OK** | 同 |
| 发布产物自检 | `--test-ui` 四个窗口 OK；`FileVersion` = 1.0.0；zip 内 `Cargo.toml` = 1.0.0 | `--test-ui` OK、`--test-fetch` `error: null` |
| notes | 取自 CHANGELOG 的 `## [1.0.0] — 2026-11-14` 段（英 + 中） | 取自 0.1.0 段 |
| 发版决策 | 依赖升级本身不单独发版（无用户可见变化），但用户要求以 1.0.0 声明稳定态，于是并入本次 | 首次发布 |

其余基础设施（两次发版共用）：仓库 public、`main` 受 `Build & test (windows-latest)` required check 保护且禁 force-push；secret scanning + push protection、CodeQL default setup（actions / python / js-ts / rust）、Dependabot + security updates、私密漏洞报告全部开启，且 PR 合并后自动删 head branch（`delete_branch_on_merge` 已开启，squash merge 后残留的 Dependabot 分支不再堆积）；社区文档八项齐、`community/profile` health = **100**。

| 事件 | 处置 |
|---|---|
| CodeQL `py/bad-tag-filter`（high，`demo/build_ui_demo.py`） | `aea5218` 加 `re.I`；第二轮换成尾标签 `[^>]*` 的写法（`4e123c2`），`<body>` 也加 `re.I`；`main` 扫描 0 结果，两条告警 **fixed**，生成物字节未变 |
| Dependabot 三个升级 | #1 vite 8.3.8、#2 tauri-plugin-opener 2.7.3、#3 base64 0.23.1（major）全部 squash 合并；合并后重跑 `tsc` / `vite build` / 29 tests（含 DPAPI 往返）全绿 |
| `glib` 依赖告警（GHSA-wrw7-89jp-8q8g） | Windows 目标下不进依赖图（`cargo tree -i glib --target x86_64-pc-windows-msvc` 无输出），当前 Tauri 线无 0.20 可解 → 按 `not_used` 关闭并附证据 |
| 本地验证的一个洞 | 合并后那次 `npm run build` 用的是 `node_modules` 里的旧 vite（lock 已更新但没重装）；已用 `npm ci` + 重建补齐，并跑真实路径验证 |

**没有待办的动作**：release 已发布、PR 已合并、告警已清。

## 发版前的三步（已完成，留档）

| 步 | 内容 | 结果 |
|---|---|---|
| 1 | 去掉 NSIS 安装包，只留便携 exe | `tauri.conf.json` 的 `bundle.targets = []`、`bundle.windows.nsis` 整块删除；`release.yml` 改 `--no-bundle`、资产列表三件、notes 与清单同步；`make_release_zip.py` 只认一个 exe；README / AGENTS / PLAN / CHANGELOG 一并改口 |
| 2 | 对整棵树做一次全量 code review | 只读 `explore` + `~/.agents/skills/code-review`，报 1 Major / 2 Minor / 8 处文档矛盾，**全部修掉**（明细见下节） |
| 3 | 全量测试 | 见「本轮验证结果」；含 CI 那条 `--no-bundle` 路径与便携模式实测 |

另新增 `docs/case-quota-tray-panel.md`：把现在这套 UI 写成 `rationalism-design` skill 的 case 草稿（窄面板高密度这一档，现有 8 个 case 都缺）。正文是英文、按现有 case 的骨架（When to Use / Colors / Type / Layout / Signature / Components / Anti-Examples / Why It Holds），末尾附「并入 skill 时还要做什么」。它是**草稿、不是产品文档**，用户会在新对话里并进 skill。

## 审查发现与处置

| 级 | 发现 | 处置 |
|---|---|---|
| Major | `demo/ui-demo.html` 的舞台 CSS 排在 `theme.css` 之前，被同特异性的 `html, body { background: transparent; overflow: hidden }` 覆盖：评审页不能滚动（半页窗口滚不到）、浅色底丢成纯白、`.win-skills .root { height: 464px }` 是死规则（同名规则被 scoped 注入版压掉），skills 卡被拉成视口高 | 舞台规则改为最后注入（`html, body` + `.win-skills .root`），重新生成 `demo/ui-demo.html` 与两张 README 截图：浅色底由纯白回到 `#e7e7e4`，与深色的 `#0f0f12` 成对；实测 skills 卡从视口高回到 **464px**、settings 606px |
| Minor（复验时补） | 舞台 30px 上内边距恢复后整页下移 60 设备像素，`make_readme_shots.py` 的固定裁切框因此切进第三张卡、顶部还留半行 demo 小标题；脚本只校验画布尺寸，静默通过 | 裁切框按 `getBoundingClientRect()` 实测重算为 `(30, 500, 2682, 1810)`，并加一条「裁切外圈必须是单一背景色」断言：以后布局再漂移会直接报错，不再悄悄切掉标题。新图 1200×593 |
| Minor | 评审页 skills 行写了 `skill-item`，产品是 `skill`（`src/skills.ts:36`），所以发丝线与 9px 内边距全丢 | 改类名并重新生成 |
| Minor | recovery 的 `ReloadThenRebuild` 首次失败只 `window.reload()`，之后不发 `panel-show`；而 `#root` 初始 `opacity: 0`，只有 `panel-show` 会加 `enter` → 面板可见时渲染进程崩一次，就留下一个能点、却什么都没有的窗口 | `main.ts` 在 bootstrap 末尾判断窗口是否已经可见，可见就先画首帧（`getCurrentWindow().isVisible()`，权限在 `core:default` 的 `window:default` 里）；启动时窗口隐藏，首帧淡入不受影响 |
| 文档 | `PLAN.md` 阴影行仍是 `0 12px 40px`（与同表 `--shadow` 行和 `theme.css` 相反）；`AGENTS.md` 写 settings 404x464（实际 404x360）；`docs/SPEC{,_EN}.md` 说 `--test-login` 未实现、发布线“待 P5 定义”；`demo/panel-demo-e.html` 与 `PLAN.md` / `AGENTS.md` 把 E 说成「冻结的 token 来源」（实际 `--shadow` 在 E 之后按实测收紧过）；`demo/make_icon.py` 页脚说托盘嵌 32px（代码是 48px）；`CHANGELOG.md` 写「one blue」（实际紫）与「404x347 today」；`README.md` 写「Nothing is logged」（实际写 `webview.log`，只是不含 token） | 全部按**已实现的 UI** 改掉，方向一律是「代码为准、反写文档」：产品 HTML/CSS/TS 一行没为了迁就 demo 或文档而改。E 的像素保持冻结，只在文件头注释里写明 `--shadow` 这一处刻意例外（PLAN §3.2 与 `theme.css` 为准，别照 E 复原）；`make_icon.py` 的页脚改动同时重新生成了 `demo/icon-demo.html`（三张图标本身字节未变） |

## 本轮验证结果

| 项 | 结果 |
|---|---|
| `cargo fmt --check` / `cargo clippy --all-targets --locked -- -D warnings` | 通过 |
| `cargo test --locked` | **29 passed** |
| `npx tsc --noEmit` / `npm run build` | 通过 |
| `npx tauri build`（本地路径） | exe 7.20 MB，`target/release/bundle/` **不再生成** |
| `npx tauri build --no-bundle`（CI 路径） | 同样只出 exe，无 bundle 目录 |
| `PYTHONUTF8=1 python scripts/release/make_release_zip.py` | `QuotaTray.exe` + `QuotaTray-v0.1.0.zip`（3.8 MB，82 个文件，根目录含便携 exe）+ `SHA256SUMS.txt` 三件 |
| `sha256sum -c SHA256SUMS.txt` | 两条全 OK；zip 内 `CHANGELOG.md` / `AGENTS.md` / `src/main.ts` / `demo/ui-demo.html` 与工作区逐字节一致 |
| `--test-fetch` | `error: null`（Kimi OAuth token 已恢复有效） |
| `--test-deepseek --verbose` | 余额与用量正常；`deepseek-flash` 官方名生效 |
| `--test-update` | `local=2.6.1 latest=2.6.2 updateAvailable=True` |
| `--test-usage` | 两遍扫描请求数一致（3815 / 1453）；`scan1` 218ms、`scan2` 72ms |
| `--test-ui` / `--test-login` | 四个窗口 OK；`verify=ok`、`LoginWindow capture channel OK`、`fetch capture OK` |
| 便携模式 | exe + 空 `portable.dat` 放临时目录跑 `--test-deepseek`，凭证 / 端点 / 模型缓存落在该目录，不写 `%APPDATA%` |
| 开机自启 | HKCU Run 下无 QuotaTray 值，与 `settings.json` 的 `AutoStart=false` 一致（只验了「关」这一侧） |
| 设计评审 | `build_ui_demo.py` / `make_readme_shots.py` / `make_icon.py` / `heights.py` / `check_contrast.py` 全部跑过；高度表未变，对比度 65/65 |
| 旧产物 | 仓库根的 `QuotaTray_0.1.0_x64-setup.exe` 已删除，不再属于任何一步 |

**没验到的**：recovery 的 reload 补救没有用真实的渲染进程崩溃跑过（强制崩溃要 DevTools 或注入故障）。已确认的是类型检查 / 构建通过、`allow-is-visible` 在 ACL 里、启动路径（窗口隐藏时 `isVisible()=false`）行为不变。

## 剩下（都不是发版动作）

1. **Kimi CLI 的 token 在 2026-11-14 20:50 过期了**（`expires_at` 正好落在那一刻），需要人在 CLI 里重新登录一次；在那之前面板的 Kimi 页显示 `Expired — sign in with the Kimi CLI`，`--test-fetch` 报 `no-token`。这是环境状态，不是缺陷。
2. 下次发版的流程：CHANGELOG 加 `## [Unreleased]` 段记录变更 → 定版写日期 → 打 `v<x.y.z>` tag → workflow 开草稿 → 核对资产与 `SHA256SUMS.txt` → publish。触发新版本的条件：用户可见的 bug 修复、安全修复、功能变更。
3. Dependabot 每周会开新 PR；合并走 required check，major 单独评估，合完本地按 `npm ci` + 重建的方式验一遍（别只看 `npm run build`）。

## 接手必须知道的

1. **工作区干净、已全部推送**：`main` = `39f691d`，tag `v0.1.0` 指向同一提交。`docs/case-quota-tray-panel.md`（设计 case 草稿，不是产品文档）也已入库。上一轮的三条交接（主线程建窗 / 窗口程序没有控制台 / Clear 的边界）仍然有效。
   **UI 的单一真源是产品本身**（`index.html` / `settings.html` / `skills.html` / `menu.html` + `src/*.css|ts` + Rust 行为）：`demo/ui-demo.html`、`demo/icon-demo.html`、`docs/screenshot-*.png` 都是从它生成的，文档是照着它反写的。冻结的 A–E 五版 demo 保留历史像素，其中 E 的 `--shadow` 仍写 40px —— 那是刻意例外，`PLAN.md` §3.2 / `src/theme.css` 才是准。
2. **同步命令跑在主线程**：任何 `#[tauri::command]` 里都**不要**直接 `WebviewWindowBuilder::build()`——它会跳主线程并等待，结果就是「窗口出现但一片空白、关不掉」。`open_login` / `close_login` 都已交给 `tauri::async_runtime::spawn`。
3. **reload 与 rebuild 是两条路**：`rebuild` 会等页面加载再调 `show_panel`（所以有 `panel-show`）；`reload` 不会，才需要在 `main.ts` 里按窗口可见性补首帧。以后再动是恢复逻辑，两条路都要想一遍。
4. **评审页的样式顺序是契约**：`demo/build_ui_demo.py` 把 `#root` 换成 `.root`（`body_of()` 去重复 id、`read().replace("#root", ".root")`），所以舞台覆盖必须写成 **`.win-skills .root`**，与 scoped 版同特异性、靠「排在最后」取胜；写成 `#root` 会一条也匹配不到（这个坑已经踩过一次）。产品 CSS 先注入、舞台规则最后注入，挪回前面评审页就又不能滚、浅色底又丢。
5. **设置窗高度是「上限 90% + pane 内滚动、标题固定」**：`#root` 是 flex 列（`max-height: calc(100vh - 56px)`），只有 `.pane` 滚动，滚动条 4px 内缩细线、从标题下方才开始；上报「标题栏 + `pane.scrollHeight` + 2px 边框 + 56 + 1」——报内容高，报被夹过的 `offsetHeight` 会让窗口跟着缩小，多出的 1px 是物理像素取整的余量（125% 下视口可能比内容短 0.4px）。
6. **阴影必须收在 28px 留白内**：`--shadow: 0 8px 18px`；更大的模糊会被窗口边缘裁成硬边。`PLAN.md` 里那张表已删掉旧的 40px 行。
7. **发版只发便携 exe**：`bundle.targets = []` + `--no-bundle`，资产三件；`make_release_zip.py` 的 `binaries()` 只有一个 exe。别再往回收安装包。
8. 原有几条仍然有效：图标是生成物、托盘嵌 48px、Kimi 数字是本机口径、扫描节奏、`ui-demo.html` 是生成物、登录窗没有 IPC 面。
9. **README 截图有护栏**：`make_readme_shots.py` 的 `CROP` 是按 DOM 实测的固定框，脚本会先断言「裁切外圈是单一背景色」再出图。改舞台 padding、改窗宽、改演示页排版后，它要么自己过、要么直接报错要求重测——不要手工裁图。
10. **两个应用共用账号、不共用记忆**（2026-11-19）：`shared_dir()` =
    `%APPDATA%\QuotaTray\shared` 放 DeepSeek 凭证、两个网络缓存（endpoints / models）与扫描索引，`config_dir()` 放
    `settings.json` / `webview.log` / `deepseek-cache.json`；spike 线
    （`../quota-tray-slint`）必须实现同一条绝对规则，并用自己的互斥名、自启值名和
    WebView2 数据目录。拆分前的 `config_dir()/deepseek-credentials.json` 在首次
    `load()` 时被原样复制到 shared 并保留；`Clear` 两处都写空。

## 环境现状（2026-11-20 00:10）

- **Kimi**：本机 CLI token 当前缺失/过期（2026-11-21 19:28 `--test-fetch` 报 `error: no-token`，面板显示 `Expired — sign in with the Kimi CLI`）；11-19 23:57 曾通过。这是环境状态，不是缺陷。
- **DeepSeek**：API key 与 usage token 都已配置（`--test-login` 报 `credentialSource=file`、`apiKeyConfigured=true`、`verify=ok`）；余额 ¥34.64。
- `%APPDATA%\QuotaTray`：credentials / endpoints / models / cache / kimi-usage / `settings.json`（`Theme=system`、`RefreshMinutes=5`、`AutoStart=false`、`ActiveTab=kimi`）/ `webview.log`。
- 仓库根留三件本地构建的产物（gitignored）：`QuotaTray.exe`（1.0.0）、`QuotaTray-v1.0.0.zip`、`SHA256SUMS.txt`；哈希与 Release 里 runner 构建的那份不同（正常，两台机器/两次构建）。
- 本机已无常驻托盘进程：为验证关掉了 `trae_projects\kimi\quota-tray.exe`（旧副本，会抢 `QuotaTray.SingleInstance`）。要用就双击 `src-tauri/target/release/quota-tray.exe`（1.0.3 本地构建）或下载 Release 里的 `QuotaTray.exe`；那个旧副本建议删掉，否则还会抢单实例。
- git：`main` 干净并与 `origin/main` 同步（1.0.4 的发布提交是 `5a51f09`，其后只有 docs 提交）；tag `v0.1.0` / `v1.0.0` / `v1.0.1` / `v1.0.2` / `v1.0.3` / `v1.0.4`；**v1.0.4 已发布并标记 Latest**（2026-11-21 15:19:10 UTC）。

## 新对话开场建议

> 接手 Quota Tray（`https://github.com/shawn-0106t/quota-tray`，本地目录同名仓库，工作区干净）。按顺序读 `HANDOFF.md` → `AGENTS.md` → `PLAN.md`；UI 看 `demo/ui-demo.html`（生成物，别手改），README 截图由 `demo/make_readme_shots.py` 生成。
>
> 状态：**v1.0.3 已定版并合进 `main`（`4150e19`），tag 未推**，所以 Latest 仍是 v1.0.2（2026-11-19 16:07 UTC）。远端 0 个 open PR；两个 Dependabot PR 已合。发版前对 `v1.0.2..main` 的 delta 做了独立只读审查，4 条真问题已修并补了「去掉修复就变红」的测试；CHANGELOG 漏报的两条用户可见修复（`--ink-3`、毫秒 `expires_at`）已补。Slint 线按用户决定走**测试版**通道，不接 v2.0.0 发布线（`spike/HANDOFF.md` §9.2）。`main` 现为 PR-only（管理员也不能直推）。
>
> 用户已拍板：只发便携 exe（无安装包）；托盘图标保持纯紫双条；设置窗维持「工作区 90% 上限 + 标题固定、只有 pane 内滚动」；`main` 只接受 PR；**Slint 只作为测试版**。


## 2026-12-19 → 2026-12-20 交接快照（月额度迁移前）

> 以下原文自 `HANDOFF.md` 搬入（2026-12-25），只作历史；相对链接已从仓库根改为 `docs/` 内解析。

## 2026-12-20 颜色回退（本地分支 `feat/kimi-blue-accent`）

- 按用户要求把 UI 与图标改回静紫，撤销 2026-12-19 的 Kimi App 蓝改版（`664dd5d`）。`src/theme.css` 恢复浅色 `--accent #8c74b1`、`--accent-bar #7d61a6`、`--accent-ink #6c5293`、`--tint #8c74b12e`、`--seg-ring #7d61a6`；深色 `--accent #9d88bc`、`--accent-bar #9d88bc`、`--accent-ink #b5abc4`、`--tint #9d88bc26`、`--seg-ring #9d88bc`（18% / 15%）。布局、颜色语义与其余 token 不变。
- 托盘 / exe 图标恢复固定静紫 `#8c74b1`：`demo/make_icon.py` 的 PNG / ICO / 48px 托盘图标与 `src-tauri/src/tray.rs` 的 Rust fallback 同值；`demo/icon-demo.html`、`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png` 由生成器重新生成，release exe 已重建。
- `PLAN.md`、`AGENTS.md`、设计案例与 `CHANGELOG.md` 回到静紫契约（`CHANGELOG.md` 的 `[Unreleased]` 不再包含蓝改版条目）。原“深色主题蓝色改 `#00A1FF`”的待办随蓝改版一并取消。
- 验证：`python demo/check_contrast.py` 20/20；`npx tsc --noEmit`、`npx tsc -p tsconfig.test.json`、`npx tsc -p tsconfig.node.json`、`npm run build`、`npm run test:frontend`（30 passed）；`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings`、`cargo test --locked`（120 passed）；`check_versions.py`、`check_command_acl.py`、`check_docs.py`、`runtime_smoke.py` 与 `npx tauri build --no-bundle` 全部通过（2026-12-20）。亮 / 暗主题 demo 截图已目视对比为静紫；这些改动随后由 PR #63 的干净分支接替并随 v1.0.10 发布。

## 2026-12-20 全量 review（重新发起，完成）

- 审查对象：HEAD `242be79`，全仓库；相对 `main` 的净差异仅 3 个文档。独立只读审查员 `full-reviewer-r2`（DeepSeek V4.1 Flash / max）**Approve**（0 Critical / 0 High / 0 Medium，4 Low），主审逐条复核同意；**用户 2026-12-20 决定不修 4 条 Low，接受为已知遗留（accepted / won't fix）**；证据、验证与残余见 [docs/reviews/2026-12-20-full-review/README.md](reviews/2026-12-20-full-review/README.md)。
- **IR-01（Low，新发现，已接受不修）**：同时粘贴 API key + usage token 时，在验证中点 Clear 只会让在途的第一项返回 `cleared`；`src/settings.ts:330-337` 的循环仍发第二项，第二个 `save_credential` 读到 Clear 后的新 `clears` 代际并保存 usage token，违反 Clear-wins。
- **IR-02（Low，已接受不修）**：`cargo audit` 4 个 RustSec 中只有 `h2 0.4.15` 可达（reqwest 默认 http2 + ALPN，仅恶意/异常受信对端的 DoS）；`rustls-webpki 0.103.15`（Windows 走 rustls-platform-verifier → WinCrypt 链校验，不走 `WebPkiServerVerifier`）、`url 2.5.8`（本仓没有 Rust `Url::origin()` 调用）、`webpki-root-certs 1.0.9`（不在 Windows 依赖树）按当前调用图不可达。临时 lock 副本验证过四包升级后 `cargo audit` exit 0，但 lockfile 未改。
- **IR-03（Low，= 上轮 F1，已接受不修）**：静紫小尺寸 ICO / tray.png 的 LANCZOS 通道 overshoot；主审复测 16px 1/30（最小 2.860）、20px 4/51（2.847）、24px 7/80（2.909）、32px 1/180（2.985）、48px 6/465（2.976）的实心像素低于 3:1。显式预乘 `RGBa` 复测同值，故不是“非预乘”导致。
- **IR-04（Low，新发现，已接受不修）**：`demo/icon-demo.html` 的尺寸样本是 `render(256).resize(s)` 再缩放，不是交付的原生 ICO 帧（16px 实心 30→19、24px 低于 3:1 的 7→2、48px 465→418），与页面“never resampled / actual pixels”自述矛盾。
- 本轮未改源码/lockfile；4 条 Low 与旧 L1–L4 均接受为已知遗留，不再作为待办。

## 本轮改动（2026-12-19，PR #61）

- **M2（登录 hook 捕获范围，已修）**：`HOOK_JS` 只把 console 同源请求的 `Authorization: Bearer …` 当候选 token；支持 fetch 的字符串/`URL`/`Request` 输入与 `Headers`/pairs/普通对象三种 HeadersInit 形状，XHR 在 `open` 记录 URL 后过滤，仍保留 `localStorage.userToken` 兜底。新增 `tests/frontend/login-hook.test.ts` 7 条行为测试，直接执行 `login.rs` 的真实注入源码。`SECURITY.md`/README/AGENTS/PLAN 已同步。
- **M3（Tauri 兼容门禁，已修）**：`scripts/release/check_versions.py` 现在还要求 Rust `tauri` 与 `@tauri-apps/api`、`@tauri-apps/cli` 的 major.minor 一致（gates/CI/release 均已调用）；`.github/dependabot.yml` hold 住 cargo `tauri` 的 minor/major。当前版本 `tauri 2.12.7 / api 2.12.5 / cli 2.12.6` 通过；临时副本将任一方改到 2.13 均按预期失败。
- **M1（登录窗临时会话，已修）**：登录窗 builder 启用 `.incognito(true)`，关闭窗口或 `Clear` 丢弃 console 会话；`login::clear_legacy_profile_once` 在升级后首次启动 3s 后经 `ICoreWebView2Profile2::ClearBrowsingDataAll` 的完成回调清理旧默认 profile，成功才写本地 `login-profile-cleanup.v1` marker，失败/超时不写并在下次重试。Clear 成功提示已更新；README/PLAN 注明 InPrivate 需要 WebView2 Runtime ≥ 101.0.1210.39。
- **文档整理**：新增 [docs/README.md](README.md) 文档导航；新增 [docs/reviews/README.md](reviews/README.md) 审查归档索引；本轮报告与原始审查消息移入 [docs/reviews/2026-12-19-tauri/](reviews/2026-12-19-tauri/README.md)；旧 `REVIEW-REPORT.md` 移入 [docs/reviews/2026-12-03-six-domain-review.md](reviews/2026-12-03-six-domain-review.md)；AGENTS/CONTRIBUTING/README 文档地图同步。
- **实机验收（2026-12-19 晚，通过）**：在真实 Windows 桌面 / 真实 DeepSeek 账号上确认了 InPrivate 登录窗、关闭后重开为登录页、Clear 后重开为登录页、`ClearBrowsingDataAll` 完成回调与 `login-profile-cleanup.v1` marker 落盘；`--test-login` 在重新登录后输出 `verify=ok`，正常刷新恢复 usage（`monthTokens=1445089805`）。证据、时间戳与观察（已复现：连续快开快关后微信二维码 iframe 延迟 28–37 s、重启后 1.35 s 恢复；2026-11-15 嵌套旧 profile 残留）见 [本轮 README 的实机验收记录](reviews/2026-12-19-tauri/README.md#实机验收记录2026-12-19-晚)。Clear 也清掉了已存 API key，验收时 `balanceError=no-api-key`，需要时在设置里重新粘贴 API key。

## 验证状态（2026-12-19，本机）

- 前端：`npx tsc --noEmit`、`npx tsc -p tsconfig.test.json`、`npx tsc -p tsconfig.node.json`、`npm run build`、`npm run test:frontend`（**30 passed**）通过。
- Rust：`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings`、`cargo build --locked`、`cargo test --locked --lib`（**120 passed**）通过。
- Python/运行时：`check_versions.py`（正例与临时副本反例）、`check_contrast.py`（20/20）、`check_command_acl.py`、`check_docs.py`、`runtime_smoke.py`（最终 release exe 的 `--test-fetch`/`--test-deepseek`/`--test-usage`）通过。
- 最终源码 `npx tauri build --no-bundle` 通过。
- 实机：M1 的人工验收清单 1–4 通过（详见 [本轮 README 的实机验收记录](reviews/2026-12-19-tauri/README.md#实机验收记录2026-12-19-晚)）。环境备注：本机沙箱曾给工作区根目录打 Low Mandatory Level，从工作区路径直接启动 exe 时 WebView2 初始化失败（旧 v1.0.9 也复现）；已把根目录完整性标签改回 Windows 默认 Medium，工作区 release exe 正常启动，此现象与仓库代码无关。
- 独立只读审查员 `tauri-fix-reviewer` 两轮复核最终 Verdict **Approve**；首轮 3 条 Low 中 L1 已修、L3 已补文档、L2 接受为低风险残余；原始消息在 [docs/reviews/2026-12-19-tauri/](reviews/2026-12-19-tauri/README.md)。
- 注意：受限系统 `%TEMP%` 下，Rust 测试中的临时目录用例可能报 PermissionDenied/NotFound（本会话复现，独立审查员也遇到）；把 `TMP`/`TEMP` 指到工作区可写目录后 120/120 通过，属环境限制，不是断言回归。

## 上一轮全量 review 的记录（2026-12-19，已由 2026-12-20 复审接替）

- 旧对象是整个仓库 + 当时的 Kimi App 蓝改版（基线 `954cab1`，蓝改版已回退）。旧 `full-reviewer` 的 Approve 与 F1/F2、cargo audit 线索已被本轮重新审查：**F1 并入 IR-03、F2 已闭环；其余 3 个 advisories 当前路径不可达，仅 h2 可达（IR-02）**；证据与结论以 [2026-12-20 全量 review](reviews/2026-12-20-full-review/README.md) 为准，旧报告原文未归档。
- 2026-12-19 的正式归档（Tauri v1.0.9 / M1–M3、L1–L4）在 [docs/reviews/2026-12-19-tauri/README.md](reviews/2026-12-19-tauri/README.md)。

## 下一步可以做什么（新对话按需选一项）

> 2026-12-20：颜色回退（`242be79`）、重新发起的全量 review、**v1.0.10 发版**与 P4 文档拆分均已完成；4 条 Low 经用户决定不修，接受为已知遗留。无其它必做项；下方旧 P1–P5 记录保留为历史。

### P1（优先）：实机验收 M1，并收口当前修复

- **状态：已完成（2026-12-19 晚）** — 实机验收通过，记录见 [本轮 README 的实机验收记录](reviews/2026-12-19-tauri/README.md#实机验收记录2026-12-19-晚)；P2 已合并（PR #61）。
- 目标：确认 InPrivate、旧 profile 一次性清理与 Clear 行为在真实 Windows / DeepSeek 账号上成立。
- 步骤：
  1. 用当前工作区源码构建（`npx tauri build --no-bundle`），运行 release exe；首次启动等 5 秒以上。
  2. 检查 `%LOCALAPPDATA%\com.shawnqi.quotatray\login-profile-cleanup.v1` 存在；`%APPDATA%\QuotaTray\webview.log` 有 `login: cleared the legacy WebView2 profile once`。若 marker 不存在，看同一日志的 `login: legacy WebView2 profile cleanup ...` 失败/超时/deferred 行。
  3. 登录 DeepSeek → 关闭 `Sign in…` → 重开应回到登录页；点 `Clear` 后重开同样应是干净登录页。
  4. 运行 `--test-login`（访问真实 console，按 AGENTS 说明应输出 `LoginWindow OK` / `LoginWindow capture channel OK`），再做一次正常额度刷新，确认 `Clear` 文案为重新授权。
- 验收：以上通过后把实机结果记一行到本轮 README 或本文件；失败时保留 `webview.log` 相关行再定位，不进入发版。
- P1 已通过；P2 已合并（PR #61）。

### P2（已合并）：整理待提交内容并提 PR — [#61](https://github.com/shawn-0106t/quota-tray/pull/61)

- **状态（2026-12-19 晚）**：PR [#61](https://github.com/shawn-0106t/quota-tray/pull/61) 已 squash merge（merge commit `cb7538f`），分支已删；本地 `bash scripts/gates.sh` 与 GitHub checks 全绿（Build & test windows-latest、gitleaks、CodeQL），工作区在 `main` 且干净。
- 原始审查文本按用户决定**脱敏后入库**：仅把本机工作区前缀改为仓库相对链接，正文未改，入口 README 注明。
- PR 描述已链接本轮审查归档，写明 M1 实机结果、独立审查 Approve，并注明 Low L1–L4 未修。不要在本 PR 顺手改 Low。
- 下一步：P5（发版）。

### P3（已搁置）：修 Low 与 deferred polish

- **状态（2026-12-20）**：用户决定不修 Low；L1–L4 与 IR-01..IR-04 均接受为已知遗留。以下仅留作历史参考，不再作为待办。

- **L4（最小）**：`src/main.ts` 在恢复持久化 tab 后补一次 `renderStamp()`；若加测试，优先抽纯函数验证初始 tab 的 stamp 来源。
- **L1**：CLI 更新状态写入加 generation 或单飞；`LatestCache` 记录抓取开始时间，晚到的旧抓取不覆盖新答案；用可控延迟/时钟测并发乱序。
- **L2**：`repair_auto_start` 写回前重读当前 `settings.auto_start`，或与 `apply_auto_start` 共用锁并在锁内重判；补「自愈探测中用户关闭自启」用例。
- **L3**：让 `settings::save` 返回 bool；`save_settings` 失败时回传错误、设置窗显示一行失败提示且不关闭；补只读目录/被占文件测试；`set_active_tab` 失败回滚并记日志。
- **deferred**：修 `range_shape` 混合文档边界（建议任一行缺 `buckets` 数组即失败并补 fixture 测试）；补 `biz_data` 多币种限制记录；补 tray tooltip 128 wchar 上限断言。
- 验收：每项要有“去掉修复会红”的测试，或写明只能手工验证的原因；不要动“明确不修”和已接受的 L2 残余。

### P4（已完成 2026-12-20）：拆分过长的 PLAN / AGENTS

- **状态**：已按[提案](proposals/2026-12-19-plan-agents-split.md)的默认值完成 Phase 1–4：PLAN 顶部「怎么读」+ 目录、[docs/traps/README.md](traps/README.md) 六领域承接 41 条 trap 原文（AGENTS 只留粗体标题 + 一句话底线 + T 编号链接，约 65 KB → 39 KB）、PLAN §8 流水与 §9 已决条目在 [docs/history/](history/)、[docs/adr/README.md](adr/README.md) 与模板启用（PLAN §2 指向新决定走 ADR）；编号不变。
- 验证：41/41 trap 正文逐字迁出，PLAN 11 个 `##` 标题不变、`PLAN §` 引用数不减，`check_docs.py` 覆盖 `docs/` 下全部 Markdown 链接；四个阶段逐项 PR 合并（#67–#69 与本轮 Phase 4 PR）。

### P5（已完成 2026-12-20）：发版 v1.0.10

- **状态（2026-12-20）**：v1.0.10 已 Published 为 Latest（维护者人工 Publish；三资产与 `SHA256SUMS.txt` 发布前已核对）。以下为发版流程的留档。

- 当前 `[Unreleased]` 包含 M1/M2/M3 + 文档整理；先决定版本号（安全/行为修复可走下一个 patch，如 1.0.10；若视为 minor 则 1.1.0），把 CHANGELOG 段定版写日期。
- 按五个版本载体 bump：`package.json`、`src-tauri/tauri.conf.json`、`src-tauri/Cargo.toml`，再用 `npm install --package-lock-only` 与 `cargo build`（或 `cargo update -p quota-tray --precise`）更新两个 lockfile；`python scripts/release/check_versions.py` 必须通过（同时校验 Tauri 2.12 对齐）。
- 跑完整本地门禁、`npx tauri build --no-bundle` 与 release exe 的 `scripts/runtime_smoke.py`；推送 `vX.Y.Z` tag 触发 draft release，按 AGENTS/README 核对三资产与 `SHA256SUMS.txt` 后人工 Publish（不要手建 release）。
- `REVIEW-PACK.md` 只在需要外部 reviewer 时生成，不提交。

### 跨项注意与可直接发起的对话

- 自动化/沙箱测试只能用 `QUOTA_TRAY_APP_DATA_DIR` 临时根；不要在真实 `%APPDATA%`/HKCU 上做破坏性实验，也不要提交密钥或本机路径。P1 的人工运行是正常应用行为，会清理一次旧默认 WebView2 profile（预期）。
- 旧 `REVIEW-REPORT` 文本里的 “REVIEW-PACK” 是历史名；新归档入口是 `docs/reviews/README.md`。
- 新对话开场可直接说：
  - “读 `HANDOFF.md`，只做 P1：完成 M1 实机验收，把结果记回 `HANDOFF.md`。”
  - “读 `HANDOFF.md`，做 P2：收口当前工作区改动，处理 raw 审查原文并提 PR。”
  - “读 `HANDOFF.md`，做 P3：先修 L4+L1，各自带测试，独立提交/PR。”
  - “读 `HANDOFF.md`，做 P4：先给 PLAN/AGENTS 拆分方案，不直接改文件。”
  - “读 `HANDOFF.md`，做 P5：M1/M2/M3 已合并，准备发版。”
- Slint 分支：H2 与它无关，仍落后当前 `main` 40+ 提交，v2.0.0 的七条切点未动；today 的 UTC 缺陷那边同样存在（同一份解析逻辑），移植时一起带上。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
