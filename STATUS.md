# STATUS — Quota Tray

> 快照：2026-11-21 23:20（**v1.0.4 已 publish 并标记 Latest**，发布提交 `5a51f09`，其后只有 docs 提交；三件资产下载后 `sha256sum -c` 两条 OK、exe `FileVersion=1.0.4`、zip 93 项且关键文件与 tag 逐字节一致）。1.0.4 是审查里的那条 major：两个 provider 的抓取改为**单飞、不排队**（抓取进行中到达的调用返回 last-good），规则写进 `PLAN.md` §5.3。
> 2026-11-19 更新：1.0.2 原本只含「验证后保存」一条；因为一直没打 tag，未发布的改动都并进了这一版——除了 DeepSeek
> 的「验证后保存」，还包括设置窗标题固定、共享账号目录（`%APPDATA%\QuotaTray\shared`）、
> Kimi 报文解析修复（`booster_wallet` / 周窗口百分比）以及一批审查 Minor；`[Unreleased]` 已折进
> `[1.0.2] — 2026-11-19`，`check_versions.py` 六项仍 ok。
> 「验证后保存」这一条在五轮独立只读审查里被磨了五遍（表格见下）：
> `verify_user_token` 不再把 200 + `{"code":40003}` 的错误信封当成通过（PR #4 → squash `5d95f1f`）；临时性失败对同一个候选重试一次；被拒的 token 优先于其他 base 的错误；epoch 只在真正的窗口边界（`new_session`：建窗 / 关窗 / Clear）移动；重试循环的闸门排在一切副作用之前（被取代的 future 不写标题、不偷队列、不清别人的 `verifying`）。
> 五载体 1.0.2、`CHANGELOG` 的 `[1.0.2] — 2026-11-19`、`check_versions.py` 六项 ok；`tsc` / `vite build` / `cargo fmt+clippy+test --locked`（31 passed）全绿；`--test-login` 在真机跑过（`verify=ok` + 四窗 OK + 两项捕获 OK）；`main` 的 CI 在 `2d06418`（2m3s）与 `35308af`（2m14s）上 success，CodeQL 仍在结算。
> **下一步**：① ~~v1.0.3 / v1.0.4 的草稿 Release 点 Publish~~ —— **都已完成**（13:33:33 / 15:19:10 UTC，各自标记 Latest）；② Slint 壳按用户决定**记为实验性、暂不发版**：两个 shell 缺陷（终端窗口、黑底）已在分支 `7d73b37` 修掉并验证，但发布撤回；下一次实验版先按 `PARITY.md` §12 的验收单走一遍（七条真机缺口，数据层镜像与登录钩子 origin 门已完成）。`main` 上没有已知未修项（12 条缺口里第 1 条已随 1.0.4 修掉，其余 11 条见下）；Clear 与捕获之间有一个已知的很窄窗口（见 2026-11-21 段）。
> **本轮收尾（2026-11-20）**：`demo/heights.py` 默认量产品页（`--demos` 保留 A–E 历史表，读 `ui-demo.html` 的 `#m-product` 读数）；`demo/check_contrast.py` 改成解析 `theme.css`——当场抓出 `--ink-3` 只有 2.11/2.34（已提到 3.21/3.35，`PLAN.md` §3.2 同步），把 `--seg-ring` 改坏会真的 FAIL；`expires_at` 秒/毫秒归一；`limits[0]` 被当作 5h 写进 PLAN 并有测试钉住；`MODELS_REFETCHED` 每进程一次仍是 PLAN 的设计，不是缺陷。
> 本文件是**进度快照**，不是契约。契约在 `PLAN.md`，代理规则在 `AGENTS.md`。
> 用途：换新对话 / 换 agent 时，读这一份就能接手，不需要历史对话。

## 2026-11-29 全仓六域审查：修了什么、还剩什么

六个只读 `code-reviewer` 分域审了一遍（Kimi 数据层 / DeepSeek 数据层 / 运行时与命令 / recovery+自更新 / 前端 / 发布链路与文档契约），约 30 条。按「有问题先让用户确定」的原则先定了三件事：**Kimi token 不自己刷新**（用户手动跑 CLI）、**捕获通道加 nonce**、**命令 ACL 分两步做**。

**已修（本分支，门禁全绿 63 tests）**

| 域 | 修复 |
|---|---|
| 自更新 | 未检查态不再渲染成 `Up to date.`（新增 `checked`）；失败的检查清时间戳；`force` 有 30 s 地板（`app_update_tried`） |
| DeepSeek | usage 缺 `data.biz_data` 信封判为 `parse-error`（空对象/空数组合法）；两条 base 走查都改成「任何失败都继续」，transient 优先于 refusal |
| recovery | `dead` 只在 `reload()` 成功后清；失败或窗口已消失立即升级重建（这同时是 #3 的真修，之前那版 `rebuild_queue` 是死代码，已回退） |
| 运行时 | 间隔归一到 1/5/10/30（读与写两处）；`work_area_phys` 失败回退整屏 |
| 发布 | notes 门禁要求章节有实体条目且 `[Unreleased]` 为空；打包全部先 `.part`，按 exe→zip→sums 落位、失败删 sums |
| 工具/文档 | `check_contrast` 加 bar-vs-track（20/20）；`heights` 给菜单 48px；删 `build_ui_demo` 死代码；AGENTS 测试数→63 + fixtures + gates、PLAN §4 高度行 756/921、ci.yml 版本载体注释 |

**第二批（同日，接着修）**

| 域 | 修复 |
|---|---|
| DeepSeek | 共享目录写改走 temp+rename（`credentials::write_text` 复用）；`migrate_to_shared` 与 `clear`/`save` 共用一把锁，且拒绝把空文件写回；`seal` 不再降级为明文（失败即写入失败）；undecryptable 改成**逐字段**（新增 `apiKeyUnreadable` / `userTokenUnreadable`）；金额越界按缺失；`verifying` 交接改为「先取 pending、有后继就不放锁」；`x-app-version` 返回 sanitize 后的值；`reset()` 注释纠正 |
| Kimi | `kimi_usage` 用「续读点前 32 字节指纹」识别「增长式重写」，索引 `v` 升到 2（旧索引一次性重扫）；`day_key` 把 10 位时间戳按秒处理 |
| 测试 | 新增 3 条：增长式重写（**验证过去掉修复即变红**：2 vs 3）、秒级时间戳、usage 信封形状。`cargo test` 65 passed |

**第三批（同日，前端 + recovery + 零碎）**

| 域 | 修复 |
|---|---|
| 前端 | CLI 行改成 `<button>`（可键盘聚焦，`#version-row:focus-visible` 用强调色描边）；「Not configured」正文改中性；Check 按钮只在**点击发起的**检查期间禁用，并用调用序号防止旧回答覆盖新回答；settings 的两个 `listen` 改 `Promise.all`；skills 失败清空列表 + 扫描期间禁用 Refresh |
| recovery | 轮次中到达的 show 请求：`do_rebuild` 只清它真正服务过的 `pending_show`，尾部的重新入队不再按 `labels` 过滤（这是 #2 的真身） |
| 零碎 | 托盘菜单按**光标所在显示器**的工作区夹取（`GetMonitorInfoW`），不再用主屏；`--test-login` 的凭证校验改用一次性单线程 runtime，`set_var` 不再发生在全局 runtime 起线程之后 |

**第四批（同日，安全项）**

| 项 | 内容 |
|---|---|
| 捕获通道 nonce | 宿主每次建登录窗生成一个 nonce，注入 hook；`windows.__quotaTrayCapture` 自己校验 origin（原来任何 frame 都能直接调用它）并把 nonce 拼进 URL；`on_navigation` 先比对 nonce 再处理，不符只记日志并取消。`--test-login` 的 probe 走同一个发送函数，所以通道证明仍然成立 |
| ACL 第一步 | 新增 `src-tauri/permissions/app.toml`（`app-default`，列出 `invoke_handlers()` 全部 27 个命令），`capabilities/default.json` 引用它。**行为不变**，为第二步按窗口收窄做准备 |

**第五批（同日，收尾）**

| 项 | 内容 |
|---|---|
| Kimi 四条 | 缓存块显示扫描时间（新增 `fmtScanTime`）；`update.rs` 加 6 h 缓存（失败不缓存）+ 2 条测试；`limits[i].window` 有描述符时按 300 分钟选窗口 + 测试；`Bucket` 统一 camelCase（索引 `v` → 3） |
| ACL 第二步 | `permissions/app.toml` 拆成 `app-panel` / `app-settings` / `app-skills` / `app-menu`，capabilities 按窗口各一份（`default.json` 删除）。新增 `scripts/check_command_acl.py`：比对权限、capability 与每页 `invoke()`，**在 CI 里也跑** |
| 文档精简 | STATUS 历史搬进 `docs/STATUS-archive.md`（250 → 58 行）；删 `docs/SPEC_EN.md`（与中文原版 720 行互为镜像，只会互相漂）；门禁清单收敛到 `scripts/gates.sh`，AGENTS/CONTRIBUTING 只引用；README 的目录表改为指向 AGENTS |

**仍未修**

1. ACL 的**人工验证**：静态校验已覆盖每页的 `invoke()`，但「真的能点」仍需一次真机点检——ACL 拒绝是前端静默 reject
2. `scanned_at` 之外，面板上还没有别的地方要日期


1. ACL 第二步：按窗口拆 `app-default`（**要人工验证一次 IPC**——ACL 被拒是前端静默 reject，headless 看不见）
2. Kimi：`scanned_at` 不显示（要改面板文案 → 重出截图）、`limits[0]` 假定（需要一份脱敏的真实报文）、`update.rs` 无缓存无测试、`Bucket` 字段命名
3. recovery 两条已判定不修（见上一段）
