# Contributing

English | [中文](#贡献指南)

Thanks for looking at Quota Tray. It is a small, single-purpose app — the fastest way to
get a change merged is to keep it that way.

## Ground rules

- **Scope**: Windows 10/11 only, one tray icon, two providers (Kimi Code plan quota and
  DeepSeek balance/usage). Features that turn it into a general dashboard, add a third
  provider, or need a background service are out of scope.
- **No telemetry, no third-party frontend framework, no web fonts, no CDN assets.** The
  frontend is vanilla TS + CSS variables; the backend is Rust on Tauri 2.
- **Read [`AGENTS.md`](AGENTS.md) and [`PLAN.md`](PLAN.md) first.** `PLAN.md` is the design
  and behaviour contract; where code and plan disagree, the plan wins until it is amended
  in the same change.
- **Security issues never go to public issues.** Use the private channel in
  [SECURITY.md](SECURITY.md).
- **Be excellent to each other.** All community spaces follow the
  [Code of Conduct](CODE_OF_CONDUCT.md).

## Getting started

Prerequisites: Windows 10/11 with the WebView2 runtime, Node 22.18+, a stable MSVC Rust
toolchain, and the Kimi Code CLI signed in if you want live Kimi data.

```sh
npm install
npx tauri dev            # full app
npx tauri build          # release exe in src-tauri/target/release/quota-tray.exe
```

Runtime self-checks are command-line flags and work next to a live instance:

```sh
./src-tauri/target/release/quota-tray.exe --test-fetch
./src-tauri/target/release/quota-tray.exe --test-deepseek --verbose
./src-tauri/target/release/quota-tray.exe --test-usage
./src-tauri/target/release/quota-tray.exe --test-update
./src-tauri/target/release/quota-tray.exe --test-app-update
./src-tauri/target/release/quota-tray.exe --test-ui
./src-tauri/target/release/quota-tray.exe --test-login
./src-tauri/target/release/quota-tray.exe --test-cleanup
```

`--test-cleanup` is the exception to "reads your local data": it only deletes
inside the fixture root named by `QUOTA_TRAY_CLEANUP_TEST_ROOT` (normal mode
under `QUOTA_TRAY_APP_DATA_DIR`, or a copied exe beside `portable.dat` inside
the same root with a fixture-local `LOCALAPPDATA`) and never touches HKCU. With
no fixture root — or one that does not cover every target — it refuses with
`isolation-required` and deletes nothing. The other flags read *your* local
credentials. `--test-deepseek --verbose` prints a credential
*source*, never a value — keep it that way. Most flags need network (`--test-fetch`,
`--test-deepseek`, `--test-update`, `--test-app-update`, `--test-login`); only
`--test-usage`, `--test-ui` and `--test-cleanup` run offline. The two update flags ask GitHub (and the Kimi
Code changelog) for the latest version and never download anything; offline they report
`checkFailed`, which is expected.

## Required checks

CI (`.github/workflows/ci.yml`) must be green; branch protection requires the build job.
Run every gate at once:

```sh
bash scripts/gates.sh
```

It runs the version-carrier check, the three frontend type-check projects
(`tsc --noEmit`, `tsc -p tsconfig.test.json`, `tsc -p tsconfig.node.json`),
`npm run build` (which does no type checking of its own), the frontend tests
(`npm run test:frontend`), the design-contrast pairs, the command-ACL check,
`cargo fmt --check` / `clippy -D warnings` / `build --locked` / `test --locked`,
then `scripts/check_docs.py` (documentation drift) and the no-credential runtime
smoke (`scripts/runtime_smoke.py`: `--test-fetch`, `--test-deepseek`,
`--test-usage` against a generated session tree, and `--test-cleanup` against
isolated normal/portable fixtures). The docs gate runs after the
Rust build because its test-count probe compiles the lib.
CI runs the same steps as separate jobs, so a failure is attributed to a step;
`release.yml` repeats the code gates because a tag push does not trigger
`ci.yml`. Two things are CI-only: gitleaks over the full history, and the
CodeQL workflow (`.github/workflows/codeql.yml`) — it runs only on pushes to
`main` that touch code, HTML, YAML or workflow files, a weekly schedule and
manual dispatch; PRs and docs-only changes do not trigger it.
Dependency/version-only commits are deliberately left to the weekly schedule
(CodeQL still reads `package.json` / `Cargo.toml` as inputs).
- **Landing a change:** branch → pull request → the gates above run on the
  PR → squash merge; `main` is PR-only and admins cannot bypass it since
  2026-11-19.

GitHub's secret-scanning **push protection** is enabled: a push whose diff contains a
detected credential is rejected before it lands. If it is a genuine false positive, allow
it from the push dialog; otherwise rotate the credential and rewrite the commit.

Never commit secrets, tokens or credentials; CI scans the entire history as well.

## UI changes

The design surface is reviewed, not eyeballed. After any visual change, regenerate the
derived artifacts and keep them in the same PR:

```sh
PYTHONUTF8=1 python demo/build_ui_demo.py     # all windows on one page
PYTHONUTF8=1 python demo/make_readme_shots.py # docs/screenshot-*.png
PYTHONUTF8=1 python demo/check_contrast.py    # parses theme.css; every pair must pass
```

`demo/ui-demo.html` and `docs/screenshot-*.png` are generated — never hand-edit them. The
frozen demos (`demo/panel-demo-{a,b,c,d,e}.html`) are history and are not evolved.

## Documentation

This project keeps both languages in one file rather than a `.zh-CN` companion:

- `README.md` — English first, then 中文. The English half is authoritative.
- `CHANGELOG.md` — one section per release, English notes then the 中文 mirror.
- `PLAN.md` / `HANDOFF.md` are in Chinese; `AGENTS.md` is in English; `docs/SPEC.md` is the
  inherited Chinese spec (the English mirror was dropped; one copy keeps the
  chapter numbers honest).
- `docs/README.md` is the documentation map (current state, contracts, guides and
  archive); `docs/reviews/` holds historical review snapshots — never a contract, and
  each review directory's `README.md` is its status entry point.

A behaviour change updates `PLAN.md` (the contract), `AGENTS.md` (the traps worth
remembering) and `CHANGELOG.md` in the same PR.

`scripts/check_docs.py` enforces the maintenance rules that kept drifting: no
40-character SHA in a hand-written doc (point at `git log -1` instead), the
CHANGELOG's newest dated section and HANDOFF's "latest release" must name the build
version, HANDOFF stays under 170 lines (move finished history into
`docs/HANDOFF-archive.md`), and the Rust test count quoted in HANDOFF/AGENTS must
match `cargo test --lib -- --list`. The point is to delete hand-maintained facts,
not to document more of them.

`npm run test:frontend` pins Asia/Shanghai local time; when running it by hand,
set `TZ=Asia/Shanghai` (PowerShell: `$env:TZ='Asia/Shanghai'`). `gates.sh` and
CI set it already.

## Submitting changes

1. Fork the repo and create a topic branch.
2. Use [conventional commits](https://www.conventionalcommits.org) with short subjects:
   `feat:`, `fix:`, `docs:`, `chore(deps):`.
3. Open a pull request using the template and fill in every section that applies. Do not
   bypass required checks — fix the cause.
4. Dependency and CI-action updates are managed by Dependabot; please do not open
   competing upgrade PRs.

---

# 贡献指南

[English](#contributing) | 中文

谢谢你愿意看 Quota Tray。它是个小而单一用途的程序——让改动合进来最快的办法，就是保持
这一点。

## 基本规则

- **范围**：仅 Windows 10/11，一个托盘图标、两个 provider（Kimi Code 套餐额度、
  DeepSeek 余额与用量）。把它做成通用仪表盘、加第三个 provider、或需要常驻服务的特性
  都不在本项目范围内。
- **不做遥测、不引第三方前端框架、不用 web 字体、不用 CDN 资源。** 前端是 vanilla
  TS + CSS 变量，后端是 Tauri 2 上的 Rust。
- **先读 [`AGENTS.md`](AGENTS.md) 与 [`PLAN.md`](PLAN.md)。** `PLAN.md` 是设计与行为的
  契约；代码与它不一致时，在同一次改动里先改契约。
- **安全问题绝不进公开 issue。** 走 [SECURITY.md](SECURITY.md) 的私密渠道。
- **互相尊重。** 所有社区空间遵循[行为准则](CODE_OF_CONDUCT.md)。

## 上手

前提：Windows 10/11 + WebView2 运行时、Node 22.18+、stable MSVC Rust 工具链；想要真实的
Kimi 数据还需要本机已登录 Kimi Code CLI。

```sh
npm install
npx tauri dev            # 完整程序
npx tauri build          # 产物在 src-tauri/target/release/quota-tray.exe
```

运行期自检是命令行开关，可与正在运行的实例并存：

```sh
./src-tauri/target/release/quota-tray.exe --test-fetch
./src-tauri/target/release/quota-tray.exe --test-deepseek --verbose
./src-tauri/target/release/quota-tray.exe --test-usage
./src-tauri/target/release/quota-tray.exe --test-update
./src-tauri/target/release/quota-tray.exe --test-app-update
./src-tauri/target/release/quota-tray.exe --test-ui
./src-tauri/target/release/quota-tray.exe --test-login
./src-tauri/target/release/quota-tray.exe --test-cleanup
```

`--test-cleanup` 是例外：它只删除 `QUOTA_TRAY_CLEANUP_TEST_ROOT` 指定的夹具根内的路径（普通模式走 `QUOTA_TRAY_APP_DATA_DIR`，或复制到同一根内、旁有 `portable.dat` 的 exe 并使用夹具内 `LOCALAPPDATA`），永不触碰 HKCU；没有夹具根或夹具根未覆盖全部删除目标时会以 `isolation-required` 拒绝且不删任何东西。其余参数读的是**你自己的**本地凭证。`--test-deepseek --verbose` 只打印凭证**来源**，从不打
印值——这条别破。多数参数需要联网（`--test-fetch`、`--test-deepseek`、`--test-update`、
`--test-app-update`、`--test-login`），只有 `--test-usage`、`--test-ui` 和 `--test-cleanup` 可离线运行。
两个版本检查参数会问 GitHub（以及 Kimi Code changelog）最新版本，从不下载任何东西；
离线时报 `checkFailed`，属预期。

## 必过检查

CI（`.github/workflows/ci.yml`）必须全绿，branch protection 要求构建 job 通过。开 PR
前把门禁一次跑完：

```sh
bash scripts/gates.sh
```

它依次跑：版本载体、三个前端 type-check（`tsc --noEmit`、`tsc -p tsconfig.test.json`、
`tsc -p tsconfig.node.json`）、`npm run build`、前端测试（`npm run test:frontend`）、
设计对比度、命令 ACL 校验、`cargo fmt --check` / `clippy -D warnings` / `build --locked` /
`test --locked`，最后是 `scripts/check_docs.py`（它的测试数探针要编译 lib，所以排在
`cargo test` 之后）与无凭证 runtime smoke（`scripts/runtime_smoke.py`：`--test-fetch`、
`--test-deepseek`、`--test-usage` 与两种隔离夹具上的 `--test-cleanup`，用现场生成的会话树）。CI 把这些拆成独立
job（失败能归到具体一步），`release.yml` 会重复代码门禁（打 tag 不触发
`ci.yml`）。只有两项是 CI 独占：全历史 gitleaks 与 CodeQL workflow
（`.github/workflows/codeql.yml`）——只在推送到 `main` 且改动涉及代码、HTML、
YAML 或 workflow 文件时触发，另保留每周定时与手动触发；PR 与纯文档改动不会触发，
纯依赖/版本号改动则有意交由每周定时覆盖（CodeQL 仍会读取 `package.json` /
`Cargo.toml` 等 manifest）。
- **合入方式**：建分支 → 开 PR → 上面的门禁在 PR 上跑 → squash 合并；`main` 自
  2026-11-19 起只接受 PR，管理员也不能绕过。

GitHub 的 secret scanning **push protection** 是开着的：diff 里带被识别出的凭证时，推送
在落地前就被拒。确认是误报可以从推送对话框里放行；否则请轮换凭证并改写那次提交。

绝不提交密钥、token 或凭证；CI 还会扫描整个提交历史。

## UI 改动

设计面是评审出来的，不是眼睛估的。任何视觉改动都要重新生成派生产物，并与代码同一个 PR：

```sh
PYTHONUTF8=1 python demo/build_ui_demo.py     # 所有窗口一页
PYTHONUTF8=1 python demo/make_readme_shots.py # docs/screenshot-*.png
PYTHONUTF8=1 python demo/check_contrast.py    # 读 theme.css；所有对必须通过
```

`demo/ui-demo.html` 与 `docs/screenshot-*.png` 是生成物，**不要手改**。冻结的 demo
（`demo/panel-demo-{a,b,c,d,e}.html`）是设计史，不再演进。

## 文档

本项目把双语放在同一个文件里，而不是配 `.zh-CN` 副本：

- `README.md` —— 英文在前、中文在后，英文为权威版本。
- `CHANGELOG.md` —— 每个 release 一节，英文在前、中文镜像在后。
- `PLAN.md` / `HANDOFF.md` 为中文，`AGENTS.md` 为英文；`docs/SPEC.md` 是继承来的中文
  规格（英文镜像已删除：两份 720 行的副本只会互相漂）。
- `docs/README.md` 是文档导航（当前状态、契约、指南与归档的统一入口）；
  `docs/reviews/` 只存历史审查快照（不是契约），每轮审查以该目录的 `README.md` 为状态入口。

行为变更要在同一个 PR 里同时更新 `PLAN.md`（契约）、`AGENTS.md`（值得记的坑）与
`CHANGELOG.md`。

`scripts/check_docs.py` 把这些一直漂的维护规则变成门禁：手写文档里不出现 40 位 SHA
（改指 `git log -1`）；`CHANGELOG.md` 最新带日期的小节与 HANDOFF 的「最新发布」必须
等于构建版本；HANDOFF 不超过 170 行（收尾的历史搬进 `docs/HANDOFF-archive.md`）；
HANDOFF/AGENTS 引用的 Rust 测试数必须等于 `cargo test --lib -- --list`。目标是删掉
手写事实，而不是写更多文档。

`npm run test:frontend` 钉的是 Asia/Shanghai 本地时间；手工跑时先设
`TZ=Asia/Shanghai`（PowerShell：`$env:TZ='Asia/Shanghai'`）。`gates.sh` 与 CI 已代设。

## 提交变更

1. Fork 本仓库并创建 topic branch。
2. 使用 [conventional commits](https://www.conventionalcommits.org)，subject 保持简短：
   `feat:`、`fix:`、`docs:`、`chore(deps):`。
3. 用模板开 pull request，填齐每个适用小节。不要绕过 required checks——修根因。
4. 依赖与 CI action 的升级由 Dependabot 管理，请不要开竞争的升级 PR。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
