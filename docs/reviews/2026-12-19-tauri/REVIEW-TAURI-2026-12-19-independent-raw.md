## 收敛结论

**Verdict：Approve**（未发现 Critical / High / Medium 新缺陷；3 条 Low 均为窄时序/失败路径问题，不阻塞合并，建议进下一轮 cleanup）。全程只读，`git status` 保持干净；未运行会写真实配置/凭据的 `--test-*` 自检。

---

### 发现（3 条 Low）

#### L-A｜两条并发 CLI 版本检查可乱序写入，回退已修好的 H2 症状
- **位置**：[lib.rs:674-678](<../../../src-tauri/src/lib.rs#L674-L678>)（`check_and_emit` 无代际地覆盖 `state.update` 并 emit）；入口 [lib.rs:1005-1006](<../../../src-tauri/src/lib.rs#L1005-L1006>)（启动检查）与 [lib.rs:243-245](<../../../src-tauri/src/lib.rs#L243-L245>)（`refresh_now` 再 spawn 一条）；网络缓存 [update.rs:97-123](<../../../src-tauri/src/update.rs#L97-L123>) 释放锁后才 await，返回后无条件按 `Instant::now()` 覆盖。
- **触发场景**：冷启动的 A 检查在 `tokio::join!` 里已探到旧的 `kimi --version`（如 2.8.0），网络段因 changelog 慢/回退 GitHub 最长约 20 s；用户随即升级 CLI（2.9.0）并点 Refresh，B 检查先返回并写入「2.9.0，无更新」；A 的慢响应后到，用旧的 local 结果重算并覆盖成 `{localVersion:"2.8.0", updateAvailable:true}`、发 `update-status`。
- **后果**：面板与设置窗的 CLI 行/`Update` badge 回到旧版本与假「有更新」，直到下一次手动 Refresh（蜂鸣悬停不跑 CLI 检查）。`LatestCache` 同样可能让较旧发起、较晚返回的抓取覆盖较新答案。这正是 H2「缓存整个 status」被修掉的那类症状，只是换成乱序写。
- **为何测试未捕获**：[update.rs:335-369](<../../../src-tauri/src/update.rs#L335-L369>) 只串行调 `check_cached_with`；`check_and_emit` 无测试，也没有并发/乱序用例。
- **最小修复**：给 `update` 状态加单调 generation（调用前取号，只有最新号才许写 `state.update` 并 emit）；`LatestCache.get_or_fetch` 记录 fetch 开始时间，写缓存时若已有更新的 `at` 则不覆盖（或直接单飞/串行化 CLI 检查）。

#### L-B｜启动 autostart 自愈用旧快照，可把用户刚关闭的自启重新写回
- **位置**：[lib.rs:1025-1029](<../../../src-tauri/src/lib.rs#L1025-L1029>) 的 `spawn_blocking` 在闭包里克隆一份 settings 后交 [settings.rs:214-237](<../../../src-tauri/src/settings.rs#L214-L237>)；`repair_auto_start` 只按传入的旧 `data.auto_start` 判断，探测后 [settings.rs:230](<../../../src-tauri/src/settings.rs#L230>) 直接 `write_run_value`。对照 `save_settings` [lib.rs:557-567](<../../../src-tauri/src/lib.rs#L557-L567>) → `apply_auto_start` [settings.rs:357-393](<../../../src-tauri/src/settings.rs#L357-L393>) 删 Run 值。
- **触发场景**：启动时 `AutoStart:true`；自愈任务已读完旧快照（改前）并进入 `read_run_value`/`entry_is_stale` 的注册表与文件探测；用户此时打开设置、取消开机自启并保存 → `apply_auto_start` 删除 HKCU `Run\QuotaTray`；自愈随后按旧快照（`auto_start` 仍为 true，Run 值为缺失或确定失效）把 `"<当前 exe>"` 写回。
- **后果**：`settings.json` 是 `AutoStart:false`、界面也显示关闭，但注册表 Run 值仍在，下次登录仍自启；之后每次启动的 `repair_auto_start` 都因 `auto_start==false` 提前返回，除非用户再显式保存一次，否则一直残留。
- **为何测试未捕获**：[settings.rs:528-578](<../../../src-tauri/src/settings.rs#L528-L578>) 只测纯函数 `entry_is_stale`/`run_value_path`/`volume_root`；`repair_auto_start`、`apply_auto_start` 与启动接线无测试，也无并发用例。
- **说明**：普通机器上探测很快（毫秒级），窗口很窄；代码注释自己承认探测可能卡在离线 SMB 超时、且任务走 `spawn_blocking` 排队，可拉长窗口。按 Low 记。**最小修复**：探测结束后重读当前 `AppState.settings.auto_start`（为 false 就放弃写入），或让自愈与 `apply_auto_start` 共用一把锁并在锁内重新判定；最直接把写回放进持有 settings 读锁后重新检查真实值的临界区。

#### L-C｜设置/自启持久化失败完全无声，内存状态却已「保存成功」
- **位置**：[settings.rs:128-134](<../../../src-tauri/src/settings.rs#L128-L134>)（`save()` 返回 `()`，`write_atomic` 的 bool 被丢弃）；[lib.rs:564-566](<../../../src-tauri/src/lib.rs#L564-L566>) 先改内存再调 `save`/`apply_auto_start`；[lib.rs:272-281](<../../../src-tauri/src/lib.rs#L272-L281>) 的 `set_active_tab` 同型。
- **触发场景**：只读的便携目录、磁盘满、杀软占住 `settings.json` 使 rename 失败、注册表 Run 键拒绝写。用户改 theme/interval/AutoStart 后点 Save：字体、轮询调度、窗口行为立刻按新值生效，窗口照常关闭，无任何错误文字；`AutoStart` 的注册表写入失败只写日志，界面仍显示已开。
- **后果**：用户以为已保存；重启后设置静默回退（`AutoStart` 甚至出现「界面是开、实际没写进注册表」的偏差）。这与 PLAN §7「失败只通过界面文字与状态字段暴露、不弹对话框」的基线不符——目前既无 UI 文字也无状态字段，部分路径连日志都没有。
- **为何测试未捕获**：[settings.rs:459-484](<../../../src-tauri/src/settings.rs#L459-L484>) 只验证 `write_atomic` 自身返回 bool；没有任何测试验证 `save_settings`/`set_active_tab` 在写失败时把失败暴露出来。
- **最小修复**：让 `settings::save` 返回 `bool`；失败时不改内存并让 `save_settings` 向前端回传错误（设置窗显示一行失败提示、不关闭），或至少新增持久化失败的状态字段并入 `get_state`；`set_active_tab` 失败同样回滚并记日志。

---

### Rust 侧测试漏掉的关键真实路径（不计为缺陷）
- [deepseek/client.rs:814-972](<../../../src-tauri/src/deepseek/client.rs#L814-L972>)：只测纯函数（`usage_base_from`、`sanitize_version`、`token_accepted`、`today_window`）。**`fetch_usage_body` 的候选 base 走查、200 非 JSON、错误信封、transient 优先于 refusal、只在接受后记住 base，以及 `verify_user_token`/`verify_and_save` 的重试路径，全部零测试**——这些正是历史上多次出 Critical/High 的地方。
- [login.rs:564-596](<../../../src-tauri/src/login.rs#L564-L596>)：只测 `transient` 与 `clear_won` 两个纯比较；`verify_and_save` 的 epoch/clears 交织、pending 交接、写后擦除均靠注释保证。
- [polling.rs:252-298](<../../../src-tauri/src/polling.rs#L252-L298>)：只测 gate 策略；`run_loop` 的 retime/reschedule/跳过 tick、`safe_refresh*` 的 fill/cache/emit 编排无测试（同一类编排 bug 曾连续多轮出现）。
- [recovery.rs:1067-1116](<../../../src-tauri/src/recovery.rs#L1067-L1116>)：只测 `classify`/`backoff_after`/`tail_from_line_boundary`；`gate_show`、`handle_batch`、`do_rebuild` 的 whole-window 状态机没有测试。
- `lib.rs` 所有同步命令与自更新状态机（`save_credential`、`clear_credentials`、`save_settings`、`run_app_update_check`、`check_and_emit`）无测试；`update.rs::LatestCache` 的并发覆盖、`repair_auto_start` 的真实写回也只有纯函数级覆盖。

---

### 已核对、未发现新问题（附证据）
- **ACL/命令边界**：四个 capability 仅各自窗口、无 `remote`；27 个注册命令逐一与 `permissions/app.toml`、各页 `invoke` 对齐（`scripts/check_command_acl.py` → OK）。我核了 tauri 2.12.7 的 `webview/mod.rs:2053-2092` 与 `tauri-build` 的 `has_app_manifest`：`permissions/*.toml` 让 `has_app_acl=true`，所以**本地页命令也真实经过 ACL**，而 login 无 capability → 远程与本地 IPC 均被拒。`quit_app` 仅面板、`open_latest_release` 不收 URL、`menu_action` 白名单。
- **登录窗安全边界**：`on_navigation` 只处理 `quotatray://`；hook 的 `location.origin` 门 + per-window 闭包 nonce；`learn_request` 只接受 `https://platform.deepseek.com` 且 `/usage` 为整段，`appVersion` 白名单 ≤24 字符；probe 标记不学习端点；无 token 进日志/诊断。
- **凭据**：Kimi 只读链（`expires_at > now+30` → config.toml 匹配 provider）、DPAPI `seal` 失败即整次保存失败不降级明文、FILE_LOCK 串行化 migration/save/clear、Clear 空文件标记与双副本判定、fail-closed 判案在 `load_cache` 两侧都问「现在有没有账号」。
- **解析/防漂移**：`parse_balance` 形状门、`has_month_usage_shape` 排除 range 文档、range 逐文档形状门、负数夹 0、`money_units`/`tokens` 饱和与溢出守卫、`usage_looks_unparsed` 只看 month 且跳过 `days[]`、`visible_models` 在 fetch 边界一次过滤。`quota_from_root` 无可读内容即 `parse-error`；`limits[0]` 回退仅在无任何描述符时发生。
- **自更新**：只查不换；6 h 缓存仅成功盖戳、30 s 仅约束后台、forced 等闸门并复用等待期间的成功答案、`checked` 区分未答。
- **调度**：[state.rs:50-101](<../../../src-tauri/src/state.rs#L50-L101>) 的 generation × retime_delay 锁与 `run_loop` 的 `select!` / 通知许可语义逐场景推演（保存设置、hover、gate 忙、重复 retime、重启代际）未发现可证的饿死或丢 retime；`PanelHide` 的代际 watchdog 同样自洽。

---

### 验证限制（如实）
- 已通读 `src-tauri/src/` 全部 20 个 `.rs`、`tauri.conf.json`、`capabilities/*.json`、`permissions/app.toml`、`build.rs`、`Cargo.toml`，以及 `src/*.ts` 的调用点与 `common/format/view.ts`。
- `cargo test --locked --offline`：**109 passed / 11 failed**；11 个失败全部是测试建临时目录时 `Os code 5 PermissionDenied`（settings/kimi_usage/skills/deepseek credentials、cache 的 temp 用例），在把 TEMP/TMP 指向新建目录后同样如此——是本会话沙箱不允许子进程写 TEMP，**不是断言失败**。所以 120 全绿的声明我无法在本环境独立复验。`scripts/check_command_acl.py` 为 OK。
- **未覆盖**：未运行 GUI/网络 `--test-*`、未做真机 DPI/崩溃/登录动态复现；`.github/workflows`、`scripts/release`、`demo/` 未深审（超出本次后端+安全边界）；两条 Low 竞态是代码路径推演，未做运行时复现。

### 明确排除（已知/已接受，不计入）
`token-expired` 30 s 重试（明确不改）；login `pending/verifying` 微时序；recovery generation 先 bump 后 destroy；settings 解析失败重置 `auto_start`；`clear_cache`/`save_cache` 微秒级残留与换号缓存门、month amount/cost 共享形状、range 混合行、`usageBase` 单字段、tooltip 128 wchar、app-update 6 h `Instant` 缓存等 PLAN/HANDOFF 已记残余；`skills` 窗口 reload 后停在 Loading 属旧 backlog（未升级为高影响，仅关闭/重开即可恢复）；不弹对话框的「静默吞错」基线与纯风格问题。

- from dsh

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
