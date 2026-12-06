# HANDOFF — Quota Tray

> 快照：**2026-12-06**，**v1.0.9 已发布**（Latest）。测试：`cargo test` **120**、前端 `npm run test:frontend` **23**。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> **不在这里维护 `main` 的 SHA 或分支指针**：那类值提交一次就过期，查 `git log --oneline -1`。`scripts/check_docs.py` 拒绝 40 位 SHA。
> 历史（v1.0.5–v1.0.8 的逐轮 review 流水账）在 `docs/HANDOFF-archive.md`；本文件只保留当前快照、剩余项和下一步。

## 现在的位置

- 最新发布 **v1.0.9**（2026-12-06，Latest）；上一个版本 v1.0.8（2026-12-06）。版本载体 1.0.9，`CHANGELOG.md` 已有 `## [1.0.9] — 2026-12-06` 定稿段，`## [Unreleased]` 为空。
- 无 open PR；v1.0.8 的发版收尾 docs 提交（#53）已合并。
- `REVIEW-PACK.md` 是 gitignored 的生成物（`scripts/make_review_pack.py`），给外部 reviewer 用；下一次按 `--diff-from v1.0.9` 重生成。

## v1.0.9 做了什么（2026-12-06）

- **登录窗 Clear 竞态**：`clears` 代际在 verify await 之前取样，写前拒绝、写后擦除，碰 `accepted`/标题前再复查 `epoch`（第二轮全量 review M1）。
- **数学与 IO**：DeepSeek 负数 token/金额在 month 与 today 两条路径夹 0；`deepseek-endpoints.json` 的两个 writer 加进程内锁；autostart 写/删失败记 `webview.log`，值不存在不算失败。
- **门禁**：前端 `node:test` 23 个、`tsconfig.test.json` + `tsconfig.node.json`、`check_docs.py`（SHA/版本/测试数/链接/跨语言常量）、`runtime_smoke.py`（无凭证 `--test-fetch`/`--test-deepseek`/`--test-usage`），接入 gates.sh、CI 与 release；`TZ=Asia/Shanghai` 固定时区。
- **改名**：`STATUS.md` → `HANDOFF.md`，`docs/STATUS-archive.md` → `docs/HANDOFF-archive.md`。

## v1.0.8 做了什么（2026-12-06）

三个功能/修复 PR，均带测试与同提交文档（PLAN/AGENTS/CHANGELOG/README）：

- **autostart 修复式自愈**：启动后的阻塞任务核对 HKCU Run 值；`AutoStart` 为真且值缺失 / 读不出 / 确定指向不存在的文件时重写为当前 exe；健康值不动（`%VAR%` 与卷根不可达按未知处理）；`AutoStart: false` 启动不删除。
- **空闲日 "today" 修复**：`range_shape` 接受「行带 `buckets` 数组且全为空」的零用量文档；`buckets` 键缺失 / 改名、或桶里是另一个接口的键仍判漂移。修复前完全空闲的一天会让整轮 usage `Fetch failed` 并整天 30 s 重试。
- **更新提示**：已知新版本时托盘 tooltip 加第四行、面板 wordmark 旁出现 `Update` 徽标（点开 `open_latest_release`，地址是后端常量）；`get_state` 携带 `appUpdate`；仍然只检查不下载。

**审查与发布**：证伪轮（code-reviewer 全量）发现 1 major + 2 minor，全部修复；中性轮 **approve**，0 critical/high。版本五载体 1.0.8 + CHANGELOG 定稿后首次 tag 触发的构建**失败**——`@tauri-apps/api` 2.13.0 与 Rust `tauri` 2.12.7 失配，而 CI 不跑 `tauri build`；修复 PR 把 `@tauri-apps/*` hold 回 `~2.12.x`、加 dependabot ignore 与 AGENTS 说明；tag 重打后 workflow 绿，draft 三资产与 GitHub digest 逐字一致，人工 Publish。

## 验证状态（本机实测，2026-12-06）

- `cargo test --locked`：**120 passed / 0 failed**；`cargo fmt --check`、`cargo clippy --all-targets --locked -- -D warnings` 均过。
- `npx tsc --noEmit`、`npm run build`、`npm run test:frontend`（**23 passed**）通过。
- `check_versions.py`（五载体 1.0.8）、`check_contrast.py`（20/20）、`check_command_acl.py`、`runtime_smoke.py`（无凭证）通过。
- `npx tauri build` + `--test-ui`（四窗口 OK）+ `--test-app-update`（发布后 latest=1.0.8）+ `--test-deepseek`（正常）通过；`--test-fetch` 返回 `token-expired`（本机 Kimi OAuth 过期，运行时状态）。
- CI（`ci.yml`）在 `windows-latest` 跑同一组门禁，并含前端测试与无凭证 runtime smoke；gitleaks 与 CodeQL 是 CI-only。

## 剩余项

### REVIEW-REPORT（`main` 上未做）

| ID | 位置 | 问题 |
|---|---|---|
| L6 | `polling.rs` / `client.rs` | `token-expired` 按失败每 30 s 重试；报告标 `DISCUSS`，**明确不改** |

其余 H2、M1–M5、L1–L5、L7、L8 均已修复（逐条明细见 `docs/HANDOFF-archive.md`）。

### v1.0.8 中性审查的 deferred polish（下一轮 cleanup PR 候选）

- `range_shape` 混合文档边界：一行 `buckets: []` + 一行改名 `buckets`（有内容）当前会被当成空闲日放行；建议「任一行缺 `buckets` 数组即失败」。
- PLAN §7 补一句：`AutoStart: true` 时缺失的 Run 值也会在启动时被补写（与任务管理器写入 `StartupApproved` 的禁用情形不同）。
- `biz_data` 多币种：只读 `data[0]`（账号币种）的已知限制记录。
- tray tooltip 的 128 wchar 上限断言。

~~前端 `renderAppUpdate` / `renderVersion` 无自动化测试~~ —— 2026-12-06 已由 `tests/frontend/view.test.ts` 覆盖（`npm run test:frontend`）。

### 旧 backlog（沿用）

`usageBase` 单字段（review-m4）、skills reload、env-note priority、unreadable-root prune、dead `close_login`；`release.yml` 的 `timeout-minutes: 90`、PLAN today 措辞、range 整体失效与 `token-expired` 无退避、窗口描述符尾部追加风险、四份文档共用 base；#34 独立审查遗留（today 失败拖垮月合计的改法、`verify_user_token` 探 range、cost 的 `data[0].currency` 校验等）。

## 明确不修的（沿用，别再翻）

- `menu.css` 24px 阴影留白（差 2px，牵动 `panel.rs` 的菜单定位数学）。
- `menu_height` 上报后不重排（只在冷启动极短窗口期露半截）。
- 设置文件解析失败会把 `auto_start` 一起重置（启动对账 HKCU 已做，见 v1.0.8）。
- 「tag 读不出」与「网络失败」仍共用一个 `check_failed`（要新字段和文案，属设计决策）。
- 两处 6 h 缓存（CLI latest、app 自更新）都用 `Instant`，Windows 上不随睡眠推进（改墙钟要动 state 类型）。
- gitleaks 的 full history 只靠 `fetch-depth: 0`，未显式 `--all`。
- `apply_panel_size` 每个 tick 仍无条件 `set_size`/`set_position`（低风险）。
- login 的 `pending`/`verifying` 微时序（修法要 CAS 双检，窗口微秒级）。
- recovery：generation 先 bump 后 destroy（前提未经证实）、协调器 panic（release 是 `panic = "abort"`）。

## 下一步

1. 重生成 `REVIEW-PACK.md`（`--diff-from v1.0.9`）。
2. 下一轮 cleanup PR：deferred polish 中仍有效的条目（`range_shape` 混合边界、PLAN §7 补句、多币种限制、tooltip 上限断言）。
3. 旧 backlog 与「明确不修」清单按需处理，不要顺手改。
4. Slint 分支：H2 与它无关，仍落后 `main` 40+ 提交，v2.0.0 的七条切点未动；today 的 UTC 缺陷那边同样存在（同一份解析逻辑），移植时要一起带上。
