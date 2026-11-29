# STATUS — Quota Tray

> 快照：**2026-11-29 17:35**，分支 `fix/six-domain-review`，HEAD `b35cddd` + **未提交的第二轮修复**，未 push、未开 PR。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时读这一份就能接手。全量 review 已做完并修完，**下一步是提交 + 开 PR**。

## 现在的位置

- `main` = `842aeb0`（v1.0.4 + 设置窗 App 分区 + 固定底栏，PR #26 squash）。最新已发布 release 仍是 **v1.0.4**。
- 工作分支 `fix/six-domain-review` 比 main 多 **1 个提交** `b35cddd`：六域审查的全部修复 + 两个安全项 + 文档精简，46 文件 / +1646 −1153。
- **该提交没有 push、没有 PR**；工作区里还有第二轮（全量 review 的修复）未提交。`main` 是 PR-only（`enforce_admins` 开着），所以下一步是提交、`git push -u origin fix/six-domain-review` + `gh pr create`。
- 版本载体**未动**（仍 1.0.4）：`CHANGELOG.md` 的 `[Unreleased]` 已积了一整轮 Added/Changed/Fixed，发版时再 bump 五载体并把 `[Unreleased]` 定版——新加的 notes 门禁会拒绝「章节没条目」或「Unreleased 非空」的 tag。

## 这一轮做了什么（`b35cddd`）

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
| 文档 | STATUS 历史搬进 `docs/STATUS-archive.md`（250→58 行）；删 `docs/SPEC_EN.md`（保留中文原版 `docs/SPEC.md`）；门禁清单收敛到 `scripts/gates.sh`；README 目录表指向 AGENTS；`demo/ui-demo.html` 支持 `?focus=<id>` |

## 第二轮：全量 review 的修复（工作区未提交）

基线是 `fix/six-domain-review` 的全量（Rust 后端 + 前端 + ACL/发布配置），5 个 code-reviewer 分区审出
1 Critical / 4 High / 7 Medium / 24 Low。已修 1C + 4H + 7M + 16 条机械性 Low。

修完后按 `docs/REVIEW-BRIEF.md` 又做了一轮 5 分区独立复审（A 运行时 / B 数据 / C 前端 / D 安全 /
E 发布），又报 3 High / 8 Medium / 15 Low。**3 个 High 全部是本轮修法自身引入的**：recovery 的
`show_healed` 没消费 `pending_show`、CLI tag 正则误杀 `@scope/name@x.y.z`、last-good 回填让
「未配置 / token 过期」文案不可达。均已在同一工作区修掉（3H + 8M + 14L），只剩 1 条 Low 未修
（login 的 `pending`/`verifying` 微时序，见文末）。

| 级别 | 内容 |
|---|---|
| Critical | `kimi_usage` 索引读写版本不一致（写 `v:3`、读 `v:1`）→ 每两分钟全量重扫、另一分钟报全零；改成共用 `INDEX_V` + round-trip 测试 |
| High | recovery `Class::Missing` 先复查存活（不再重建刚被 reload 救活的窗）；自更新 force 语义（地板只约束后台、force 等闸门、`app-update-status` 事件、前端世代号）；`release.yml` 补 contrast/ACL；半个 env 的 `source`/`env` 修正 |
| Medium | usage base 先验形状再记；`/models` 回到每进程一次；钱包 snake_case fail-closed；设置窗 `allSettled`；用量金额跟随 `currency`；托盘创建失败重试；ACL 脚本补 login/remote/别名三项 |
| Low（已修） | Theme 归一化、`parse_semver` 四段拒绝、CLI 预发布 tag、skills 失败不缓存空表、快照不覆盖新事件、扫描中 Refresh 补跑、空输入中性、最后一行 10px、CSP connect-src、日志清洗、zip 顺序文档、`gates.sh --locked` |

## 明确「不修」的两条（已判定，别再翻）

1. **recovery：generation 先 bump 后 destroy**——前提（`destroy()` 失败且旧 webview 仍报事件）未经证实，而「失败后标 dead」会留下一个再也无法重建的死结。
2. **recovery：协调器 panic 静默关掉 auto-recovery**——release profile 是 `panic = "abort"`，panic 直接退出进程，guard 不会执行。

## 验证状态

- `bash scripts/gates.sh` 全绿（两轮修复后重跑）：**71 tests**、`clippy -D warnings`、`tsc --noEmit`、`npm run build`、contrast 20/20、command-ACL、版本载体一致。
- 运行时自检（debug exe，17:49-17:50）：`--test-usage` = scan1/scan2 均为 `2834/1634`（C1 的实证，scan2 约 40ms）；`--test-app-update` = `current=1.0.4 latest=1.0.4`；`--test-deepseek` = balance + usage 正常；`--test-login` = 四窗 + `LoginWindow OK` + `capture channel OK` + `fetch capture OK`；`--test-ui` 四窗 OK。
- 视觉产物已重新生成：`demo/ui-demo.html`、`docs/screenshot-{light,dark}.png`（第二轮 CSS 改动之后）。
- release exe 仍是 16:44 那份（含 C1 之前的行为），**发版前必须用 `npx tauri build --no-bundle` 重建**。
- 第一轮人工点检已完成（用户 2026-11-29 确认）；第二轮改动后的界面点检待做（面板 tab/Refresh/Settings、设置窗 Check/Save、登录窗）。

## 剩余（明确未修，下一轮别再重复报）

- `menu.css` 的 24px 阴影留白（`--shadow: 0 8px 18px` 需要 26px，差 2px；改动牵动 `panel.rs` 的菜单定位数学）。
- `menu_height` 上报后不重排（只在冷启动极短窗口期内可能露半截）。
- 设置文件解析失败会把 `auto_start` 一起重置、启动时不对账 HKCU —— AGENTS 明确「不做后台修复」，故意保留。
- 「tag 读不出」与「网络失败」仍共用一个 `check_failed`（需要新字段和文案，属设计决策）。
- 6h 缓存用 `Instant`，Windows 上不随睡眠推进（改墙钟时间要动 state 类型）。
- gitleaks 的 "full history" 只靠 `fetch-depth: 0`，未显式 `--all`（v3 action 行为未实测）。
- `apply_panel_size` 每个 tick 仍无条件 `set_size`/`set_position`（低风险）。
- login：`pending` 在 `verifying=false` 之前到达的微时序仍会把它留到下一次捕获（D 区复审 Low；
  修法需要 CAS 双检，窗口是微秒级）。
- 上一轮遗留、仍无条件验的三条：`limits[i].window` 描述符无真实报文；ACL 运行时只人工点检过；`kimi_usage` 的 tail 指纹只识别变长重写。

## 下一步

1. 提交这一轮（一个提交，信息写清 Critical/High 两组），`git push -u origin fix/six-domain-review`。
2. `gh pr create`（`main` 是 PR-only；`Build & test (windows-latest)` 必须过）。
3. 合并前做一次第二轮改动的界面点检；发版前重建 release exe 并跑 `--test-*`。
