# PLAN §8 历史：阶段计划与验收

> 2026-12-20 从 [PLAN.md](../../PLAN.md) §8 原文迁出（正文未改）。已完成的阶段验收与 P5 之后的操作记录留在这里；现行验收口径以 PLAN §3–§7 与 `scripts/gates.sh` 为准。

| 阶段 | 内容 | 验收 |
|---|---|---|
| **P0（已完成）** | 四版静态 demo + 设计定稿 + 本文件 | `demo/compare.html` 可切主题/provider/状态；`heights.py` 出高度表；`check_contrast.py` 全通过 |
| **P1（已完成）** | 仓库化、拷入 `kimi-planbar-tray/rust/` 基线、改名 Quota Tray、拷入 SPEC/LICENSE | `cargo build` + `npm run build` + `tsc --noEmit` 通过；`--test-fetch` / `--test-ui` 通过；旧 UI 能跑 |
| **P2（已完成 2026-11-14）** | 面板 UI 重写（E 版 token）+ tab + 自适应高度。**已完成**：四个窗口统一字体/结构与 D 的骨架、强调色换成静紫（E 版）、面板与设置窗内容自适应、kimi-cu 端到端验过；分段 tab（E 的紫 ring）+ DeepSeek 面板（真实数据、阈值、错误文案、`ActiveTab` 持久化） | 连点 tab 30 次不跳位、底部贴边不变；`--test-ui` 通过；截图与 `panel-demo-e.html` 对照一致 |
| **P3（已完成 2026-11-14）** | DeepSeek 后端移植 + 双 poller + fixtures 解析测试 | ✅ `cargo test` 18 passed；✅ 同机对比旧版 `--test-fetch` 逐字段一致（仅展示名按 §6.1 取官方名）；✅ `--test-deepseek` 通过；旧版 `--test-fixtures` ALL PASS |
| **P4** | 设置窗（通用 / Kimi 只读 / DeepSeek 凭证）+ 托盘合并 tooltip + 登录捕获窗 | ✅ 设置落盘后重启生效（`ActiveTab` 之外的字段未改动）；✅ 设置窗三个分区渲染真实状态；✅ 登录窗捕获 → 验证 → DPAPI 落盘 → 事件 → 刷新；✅ `--test-login` 打印凭证来源 + `verify=ok` + `LoginWindow OK` + `LoginWindow capture channel OK`；✅ 托盘 tooltip 三行合并（见 §5.3） |
| **P5（已完成 2026-11-14）** | 打包、发布线、README、独立 code review | ✅ `npx tauri build` 只出便携 exe（`bundle.targets = []`；2026-11-14 决定不再提供 NSIS 安装包）；✅ `--test-fetch` / `--test-deepseek` / `--test-update` / `--test-usage` / `--test-ui` / `--test-login` 全绿；✅ 中英双语 `README.md` + 生成的 `docs/screenshot-{light,dark}.png`；✅ `.github/workflows/{ci,release}.yml` + `scripts/release/make_release_zip.py`（tag → 草稿 Release，gitleaks 前置，正文取自 CHANGELOG，`sha256sum -c` 通过）；✅ 独立 code review 报 2 Blocker / 3 Major / 3 Minor，全部修复并复验（明细见 `HANDOFF.md`）。**未做**：建 remote、打 tag、真人在登录窗里输账号（需要人）。 |

**顺序调整（2026-11-14 决定）**：P2 剩余的分段 tab 移到 P3 之后。理由是先让 DeepSeek 有真实数据，tab 一次做对，不做空态占位面板。tab 于同日随后落地，验收仍是「连点 30 次不跳位、底边与右边缘不动」。

**P5 之后（2026-11-15）**：tab 切换动效按 Windows 原生 motion 重做（§3.6），并新增发版门禁 `scripts/release/check_versions.py`（五个版本载体必须一致，CI 对 `main` 的推送与每个 PR 都跑、release 带 `--tag` 跑）。两者都在 `CHANGELOG.md` 的 `## [1.0.1]` 段，并作为 **v1.0.1 发布**（2026-11-15 07:30 UTC）；此后是 v1.0.2（2026-11-19）、v1.0.3（2026-11-21，全量审查的修复）、v1.0.4（2026-11-21，抓取单飞）、v1.0.5（2026-11-29，设置窗 `App` 分区与只查不换的自更新检查）与 v1.0.6（2026-12-03，发版前审查的两个 major：索引原子写与缓存凭证门）。

**P5 之后（2026-11-29）**：设置窗新增 `App` 分区——本应用版本 + 自更新检查（**只查不换**，§5.4）。新增 `src-tauri/src/selfupdate.rs`、`check_app_update` / `open_latest_release` 两个命令、`--test-app-update` 自检与 `tests/fixtures/gh-release.json`；`update.rs`（Kimi CLI 版本）只把 `http_client` / `parse_semver` 提为 `pub(crate)` 供复用，语义不变。版本载体不升（仍是 1.0.4），随下一次发版一起出。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
