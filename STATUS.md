# STATUS — Quota Tray

> 快照：**2026-11-29 17:02**，分支 `fix/six-domain-review`，提交 `b35cddd`，**未 push、未开 PR**。
> 本文件是进度快照，不是契约；契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时读这一份就能接手。**下一件事是在新对话里发起全量 review**——见文末的交接说明。

## 现在的位置

- `main` = `842aeb0`（v1.0.4 + 设置窗 App 分区 + 固定底栏，PR #26 squash）。最新已发布 release 仍是 **v1.0.4**。
- 工作分支 `fix/six-domain-review` 比 main 多 **1 个提交** `b35cddd`：六域审查的全部修复 + 两个安全项 + 文档精简，46 文件 / +1646 −1153。
- **该提交没有 push、没有 PR**。`main` 是 PR-only（`enforce_admins` 开着），所以下一步是 `git push -u origin fix/six-domain-review` + `gh pr create`。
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

## 明确「不修」的两条（已判定，别再翻）

1. **recovery：generation 先 bump 后 destroy**——前提（`destroy()` 失败且旧 webview 仍报事件）未经证实，而「失败后标 dead」会留下一个再也无法重建的死结。
2. **recovery：协调器 panic 静默关掉 auto-recovery**——release profile 是 `panic = "abort"`，panic 直接退出进程，guard 不会执行。

## 验证状态

- `bash scripts/gates.sh` 全绿：68 tests、`clippy -D warnings`、`tsc --noEmit`、`npm run build`、contrast 20/20、command-ACL、版本载体 6/6。
- release exe 已重建（16:44）：`--test-app-update` = `current=1.0.4 latest=1.0.4 updateAvailable=False checkFailed=False`；`--test-ui` 四窗 OK；`--test-login` = `verify=ok` + `LoginWindow OK` + `capture channel OK` + `fetch capture OK`（**这一条同时证明 nonce 通道是通的**）。
- **人工点检已完成**（用户 2026-11-29 确认）：面板切 tab / Refresh / Settings / Exit，设置窗 Check for updates / 保存 / 拖动标题栏 / 关闭，skills 刷新，托盘菜单各项。

## 下一轮全量 review 的交接说明

- **基线取 `fix/six-domain-review`**，不是 `main`——`b35cddd` 里的改动是这轮的核心。
- 上一轮（2026-11-29）已经按六域查过一轮：Kimi 数据 / DeepSeek 数据 / 运行时与命令 / recovery+自更新 / 前端 / 发布链路与文档契约。查出的约 30 条除上文两条外都已修，**重复劳动的价值很低**。
- 值得重点看的（本轮新增或大改）：
  - `src-tauri/src/recovery.rs`：`dead` 的清除时机、`pending_show` 的清理与重新入队、`next_round` 已删除（那版是死代码）；
  - `src-tauri/src/login.rs`：nonce 的生成/注入/校验，以及 `verifying` 的新交接顺序；
  - `src-tauri/permissions/app.toml` + `capabilities/*.json`：命令与窗口的对应关系（静态校验脚本覆盖了 `invoke()`，但覆盖不了「运行时 capability 没加载」）；
  - `src-tauri/src/kimi_usage.rs`：`tail` 指纹、`day_key` 的量纲归一、索引 `v3`；
  - `src-tauri/src/deepseek/client.rs`：两条 base 走查的新失败语义（transient > refused > last_error）；
  - `src-tauri/src/selfupdate.rs` + `lib.rs::run_app_update_check`：`checked` / 时间戳 / 地板三者的组合；
  - `src/settings.ts`：`appUpdateCall` / `appUpdateForced` 的并发语义。
- 已知残余（不是缺陷，是没条件验）：
  - `limits[i].window` 的描述符形态是按公开 proto 推的，**仓库里没有一份真实报文**；代码对「有描述符」和「没有」都成立，但只有前者需要真实数据才能确认字段名；
  - ACL 的运行时行为只经过**一次**人工点检（静态校验在 CI 里每次跑）；
  - `kimi_usage` 的指纹只识别「变长」，等长重写仍靠 `len <= state.len` 那条旧规则。
