# AGENTS.md — Quota Tray

Guidance for AI coding agents working in this repository. Read this first; then read `PLAN.md` for the design contract.

## Project overview

**Quota Tray** is a Windows-only system tray app that shows two providers' quota in one panel, switched by tabs:

- **Kimi** — Kimi Code plan quota: the windows the account actually returns (current plan: `5-hour` + `Monthly`; a legacy response may still add `Weekly`) with reset countdowns, plus the Extra Usage wallet. Read from the local Kimi Code CLI OAuth token and `GET https://api.kimi.com/coding/v1/usages`.
- **DeepSeek** — account balance (official API) and per-model token/cost usage (the platform's internal usage endpoint, with a WebView2 sign-in window to capture the user token).

This repository is the merge of two earlier first-party projects: `kimi-planbar-tray` (Tauri/rust edition) and `deepseek-planbar` (WPF edition). See `NOTICE` for lineage.

**Current state: P5 is complete (2026-11-14).** P1 (baseline import), P2 (all four windows on the E tokens/layout, content-sized heights, the Kimi/DeepSeek segmented tab and the DeepSeek pane), P3 (DeepSeek credentials, balance, usage, display names, dual pollers, `--test-deepseek`, fixture tests), P4 (settings sections, the DeepSeek sign-in window, the merged tray tooltip, `--test-login`) and P5 (the release packaging — a portable exe only, no installer —, the CI/draft-release workflows, the bilingual README, `scripts/release/make_release_zip.py`) are done. The panel renders both providers for real: Kimi from `get_state`/`quota-updated`, DeepSeek from `get_deepseek`/`deepseek-updated`, with the provider tab persisted as `ActiveTab`. Fifteen releases are out: `v0.1.0` (2026-11-14 12:35 UTC), `v1.0.0` (13:02 UTC), `v1.0.1` (2026-11-15 07:30 UTC — the tab switch rebuilt on Windows' own motion values plus the five-carrier version gate `scripts/release/check_versions.py`), `v1.0.2` (2026-11-19 — "verify before save" actually verifies), `v1.0.3` (2026-11-21 — the six-domain review's fixes), `v1.0.4` (2026-11-21 — single-flight fetches), `v1.0.5` (2026-11-29 — the settings `App` section and its check-only self-update) and `v1.0.6` (2026-12-03 — the release-gate review's two majors and the three review rounds that followed) and `v1.0.7` (2026-12-05 — the seven-round review's fixes: scheduling retry, cache and quota guards, the credential clear marker, and the format-drift hint) and `v1.0.8` (2026-12-06 — the autostart repair-style self-heal, the passive update hint (tray-tooltip fourth line + panel `Update` badge), and the idle-day "today" shape-guard fix; the first tag attempt failed on a Tauri JS/crate version mismatch and was re-tagged after holding `@tauri-apps/*` at `~2.12.x`) and `v1.0.9` (2026-12-06 — the second full review's fixes: the login-window Clear race, negative-value clamping, the endpoints write lock, the frontend test suite, the docs/runtime gates and the `STATUS.md` → `HANDOFF.md` rename) and `v1.0.10` (2026-12-20 — the DeepSeek sign-in window in an InPrivate WebView2 session, same-origin Bearer capture, the Tauri JS/Rust minor-version gate, and the docs/review consolidation; four Low findings accepted) and `v1.0.11` (2026-12-25 — Kimi quota follows the managed plan windows the API actually returns, with 5-hour + Monthly cards, a compact fallback Weekly layout, whole-snapshot last-good replay and stricter managed parsing; user-verified release candidate) and `v1.0.12` (2026-12-27 — the one-click local-data cleanup helper with its isolated self-check, the removal of the legacy Planbar credential import and the env-first credential read fix; full-review findings closed) and `v1.0.13` (2027-01-01 — the CLI version check publishes its local and network lanes independently with a 60 s Job-Object-bounded probe that no longer interrupts Kimi's native staged swap; `Checking…` on the CLI row and 30 s-throttled passive rechecks; the four Low/Nit full-review findings remain a follow-up), each produced by the tag-triggered workflow and published by hand. After P5 the maintainer tested the build and three real defects were fixed — the sign-in window built on the main thread (blank, unclosable), `Clear` being undone by the sign-in window's own capture, and the settings sheet clipping its bottom — see `CHANGELOG.md` and the traps below. Follow `PLAN.md` §8.

## Source of truth

| Question | Answer |
|---|---|
| 当前进度 / 交接给新 agent | `HANDOFF.md` |
| 文档导航 / 历史审查 | `docs/README.md` is the map; `docs/reviews/README.md` indexes historical review snapshots (not a contract) |
| What should the UI look like? | `demo/ui-demo.html` — every window on one page, generated from the shipped HTML/CSS by `demo/build_ui_demo.py`; regenerate after a UI change, never hand-edit. `demo/panel-demo-e.html` stays the frozen design origin (structure, type, the violet accent and every other token **except** `--shadow`, which was tightened to `0 8px 18px` after E because 40px is clipped by the 28px margin — `PLAN.md` §3.2 / `src/theme.css` win there, do not restore E's value); `panel-demo-d.html` is the previous one and `panel-demo-a/b/c.html` the rejected alternatives — comparison only, do not evolve them. |
| Layout numbers, tokens, colours | `PLAN.md` §3 |
| Behaviour (polling, credentials, failure semantics, traps) | `PLAN.md` §5, §7 |
| Inherited Kimi behaviour (credential chain, parsing, tray/window lifecycle, WebView2 recovery) | `docs/SPEC.md` — read the scope table at the top first; `PLAN.md` wins where they differ |
| Phases and their acceptance criteria | `PLAN.md` §8 |

If code and plan disagree, the plan wins until it is deliberately amended — change `PLAN.md` in the same commit as the behaviour change.

## 按任务读哪里

| 要做的事 | 先读 | 再查 |
|---|---|---|
| 接手进度 / 看还剩什么 | `HANDOFF.md` | `docs/README.md`、`git log` |
| 改 UI、设计或颜色 | `PLAN.md` §3、`demo/ui-demo.html` | `src/theme.css`、`demo/check_contrast.py` |
| 改行为、数据口径或平台约定 | `PLAN.md` §4–§7 | `Source of truth`、下方一句话底线；按领域查 [docs/traps/README.md](docs/traps/README.md) |
| 查历史决定、审查与已接受的遗留 | `HANDOFF.md` | `docs/reviews/README.md`、`CHANGELOG.md` |
| 跑测试、门禁或发版 | `CONTRIBUTING.md`、`PLAN.md` §8 | `scripts/gates.sh`、`.github/workflows/release.yml` |

## Repository layout

```
index.html            # main panel window  (src/main.ts + main.css)
settings.html         # settings window    (src/settings.ts + settings.css)
skills.html           # Kimi skills window (src/skills.ts + skills.css)
menu.html             # tray menu window   (src/menu.ts + menu.css)
cleanup.html          # local-data helper window, only in the --cleanup-helper process (src/cleanup.ts + cleanup.css)
src/                  # vanilla TS frontend (Vite multi-page build)
  main.ts / settings.ts / skills.ts / menu.ts / cleanup.ts   # per-window logic
  common.ts           # shared DTO types + theme wiring; re-exports format/view
  format.ts           # pure formatters/thresholds (tests/frontend/format.test.ts)
  view.ts             # pure version-row labels (tests/frontend/view.test.ts)
  cleanup-view.ts     # pure cleanup outcome/step labels for the helper (tests/frontend/cleanup-view.test.ts)
  theme.css           # E tokens + shared primitives (PLAN §3.2, §3.4)
  main.css / settings.css / skills.css / menu.css / cleanup.css   # layout only
  vite-env.d.ts
vite.config.ts        # 5-page rollup input; 100 KB asset inlining budget
tsconfig.json / package.json / package-lock.json
tests/frontend/       # node:test suites for the pure TS modules (no DOM, no build)
src-tauri/            # Rust backend (Tauri 2)
  Cargo.toml          # crate quota-tray, lib quota_tray_lib
  tauri.conf.json     # 4 config windows: main 424x520, settings 404x360, skills 404x520, menu 188x160; bundle.targets = [] (portable exe only)
                      # the `cleanup` helper window is created dynamically by the --cleanup-helper process (cleanup.rs)
  capabilities/{main,settings,skills,menu,cleanup}.json   # per-window app-command sets
  permissions/app.toml                            # the command sets those grant
  icons/              # generated double-bar mark, see demo/make_icon.py (PLAN.md §9)
  src/                # main/lib/credentials/quota/deepseek/kimi_usage/login/polling/tray/panel/settings/skills/update/selfupdate/theme_watch/recovery/state
                      # + cleanup.rs: local-data plan/whitelist/helper window and its commands
    deepseek/         # mod (types, fetch, cache) + credentials (DPAPI) + client (HTTP) + parse (pure, tested)
  tests/fixtures/     # inert JSON: four ported from deepseek-planbar (read by include_str! in
                      # parse.rs tests), amount_today.json + cost_today.json (the live range
                      # shape behind "today", 2026-12-03) plus gh-release.json, a trimmed
                      # GitHub /releases/latest body for selfupdate.rs
  build.rs / Cargo.lock
docs/SPEC.md          # inherited Kimi behaviour spec (Chinese; the English mirror was dropped 2026-11-29 — one copy to keep in step)
docs/README.md        # documentation map: current state, contracts, guides, archive
docs/reviews/         # archived review snapshots (historical, NOT a contract); index at docs/reviews/README.md
docs/case-quota-tray-panel.md  # design-case draft for the rationalism-design skill (not a product doc)
docs/screenshot-*.png # README screenshots - generated by demo/make_readme_shots.py
.github/workflows/    # ci.yml (gitleaks + build/test), release.yml (tag -> draft release) and codeql.yml (CodeQL)
scripts/release/      # check_versions.py: the five-carrier version gate + --tag
                      # make_release_zip.py: source zip + staged exes + SHA256SUMS.txt
demo/                 # frozen design demos + review tooling (self-contained, zero deps)
  panel-demo-e.html   # THE design reference (D structure + A type + quiet violet accent)
  panel-demo-d.html   # previous reference (same as E but Kimi blue, neutral tab ring, pill chip)
  panel-demo-a/b/c.html
  compare.html        # side-by-side viewer, theme/provider/state switchers
  seg-ring-problem.html  # diagnostic: why the settings control needs E's ring too (PLAN §9)
  shot.sh             # headless screenshot with ?query presets; probes Chrome -> Edge
  crop_panel.py       # crop to the 424px window, trim backdrop
  heights.py          # measured card/window height (shipped windows; --demos for the frozen A-E x tab x state table)
  check_contrast.py   # WCAG ratios, parsed from src/theme.css (must stay all-pass)
  make_icon.py        # generates src-tauri/icons/{icon.png,icon.ico,tray.png} + demo/icon-demo.html
  icon-demo.html      # generated icon review page - do not hand-edit
  ui-demo.html        # ALL windows on one page - generated by build_ui_demo.py, do not hand-edit;
                      # `?theme=dark` switches tokens, `?focus=<id>` paints :focus-visible on one element
                      # (the only way to review a keyboard-only state like the CLI row's ring)
  build_ui_demo.py    # builds ui-demo.html from the real HTML + CSS (scoped per window)
  settings-save-demo.html  # FROZEN (2026-11-29): where `Save settings` goes, A/B/C/D at the real capped window height; C shipped, see PLAN.md §4 - comparison only, do not evolve
  make_readme_shots.py  # crops docs/screenshot-{light,dark}.png out of ui-demo.html
README.md             # bilingual: English half, then 中文
PLAN.md               # design + behaviour contract
HANDOFF.md             # progress snapshot / handoff — read this first when resuming work
CHANGELOG.md          # Keep a Changelog, English + Chinese per release
AGENTS.md             # this file
CONTRIBUTING.md       # bilingual: how to build, the gates, the docs contract
CODE_OF_CONDUCT.md    # Contributor Covenant 2.1, bilingual
SECURITY.md           # threat model, private reporting route, scope
LICENSE / NOTICE      # MIT + upstream attribution
.github/              # ci.yml + codeql.yml + release.yml, dependabot.yml, issue + PR templates
```

`src-tauri/gen/` is generated by `tauri build` and is gitignored; `node_modules/`, `dist/` and `src-tauri/target/` are build output.

## Build and run

```bash
npm install
npm run dev            # vite only (frontend)
npx tauri dev           # full app
npx tauri build         # release exe in src-tauri/target/release/quota-tray.exe
                        #   (no bundles: tauri.conf.json sets bundle.targets = [])
npx tauri build --no-bundle   # same thing; kept for the explicit form
```

Caveats inherited from the parent project:

- A plain `cargo build` debug exe does **not** embed the frontend (it points at the Vite devUrl). Only the release build (or `npx tauri dev`) renders the UI; headless `--test-*` args work anyway.
- `npm run build` is Vite/esbuild only and does no type checking — run `npx tsc --noEmit`.
- `npm run test:frontend` needs Node 22.18+ (type stripping); it runs the `.ts` suites directly and needs no build. `scripts/check_docs.py` does not need Node at all.

## Testing / self-checks

Runtime checks are command-line flags, dispatched **before** the single-instance mutex so they work next to a live instance:

```bash
quota-tray.exe --test-fetch        # Kimi quota once, JSON to stdout
quota-tray.exe --test-deepseek     # DeepSeek balance + usage once, JSON to stdout
quota-tray.exe --test-deepseek --verbose   # ... plus PLAN §6.1 diagnostics on stderr
quota-tray.exe --test-update       # CLI version check once, one line: local=… latest=… updateAvailable=… checkFailed=…
quota-tray.exe --test-app-update   # Quota Tray's own version once, one line: current=… latest=… updateAvailable=… checkFailed=…
quota-tray.exe --test-ui           # construct the four app windows, print "… OK" lines
quota-tray.exe --test-cleanup      # remove a fixture inside QUOTA_TRAY_CLEANUP_TEST_ROOT only; refuses (isolation-required) otherwise; never touches HKCU
```

`--test-deepseek --verbose` prints `credential source`, the endpoint and response shape it used, the per-model aggregation and the `/models` hit, all on **stderr** so stdout stays valid JSON. It runs on the real config dir; a first invocation with no environment credentials and no Quota Tray credential file reports `env | file | undecryptable | none` and starts unconfigured — it never reads `~/.deepseek-planbar/credentials.json`. `scripts/runtime_smoke.py` also seeds a fake legacy Planbar file in its temp profile and pins that it stays ignored.

`--test-login` is two checks in one run: it prints the credential source and verifies the stored browser token with a real `amount` request (`verify=ok`; the walk can cost two requests when the remembered base is dead), then builds the sign-in window and fires the injected hook's own sender (`kind=probe`). `LoginWindow OK` + `LoginWindow capture channel OK` is the proof that injection, the cancelled-navigation channel and the host parser all work without a human signing in. `--verbose` adds the remembered usage base. It needs network (it loads the real console page).

`--test-usage` scans the local Kimi session logs twice and prints the aggregated JSON: `scan1` walks the tree, `scan2` only re-stats known files, and the two request counts must be identical (that pair is the incremental-proof). Its numbers are checked against an independent calculation over the same logs.

`npm run test:frontend` runs the `.ts` suites in `tests/frontend/` through Node's built-in test runner (Node 22.18+ strips the types; no bundler, no DOM, no build step). Set `TZ=Asia/Shanghai` when running it by hand (PowerShell: `$env:TZ`); `gates.sh` and the workflows do. It pins the formatters' real traps — the `fmtTokens` 999,950 boundary, two-decimal money, the threshold constants — and the version-row labels in `view.ts` (`renderVersion` / `renderAppUpdate` used to hold those decisions inline). `tests/frontend/run.ts` is the single entry point, so the suite also runs where child-process fan-out is denied.

`python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe` runs the four no-credential self-checks (`--test-fetch`, `--test-deepseek`, `--test-usage`, `--test-cleanup`) in an isolated temp root against a generated session tree whose timestamps are relative to now — a checked-in fixture would fall out of the 7-day window. `--test-cleanup` requires `QUOTA_TRAY_CLEANUP_TEST_ROOT` (an existing absolute directory that must contain every deletion target) and refuses with `isolation-required`, removing nothing, when it is missing or does not cover the targets; the smoke first asserts that refusal against a populated would-be victim, then runs normal mode under `QUOTA_TRAY_APP_DATA_DIR` (= the fixture root), then portable mode from a copied exe beside `portable.dat` inside a fixture root that also holds the fake `LOCALAPPDATA`/`APPDATA`, asserting the whitelist only, kept exe/`portable.dat`/unrelated files and the untouched `%APPDATA%\QuotaTray`; the registry step is skipped by the self-check. It is the CI-safe half of the `--test-*` set: `--test-ui` and `--test-login` need a desktop and the real console, so they stay local.

`cargo test` covers pure logic only: 164 tests — `cleanup` (the normal and portable plans, the strict portable whitelist and `<name>.tmp-<digits>` leftovers, the conditional Run-value rule for normal vs portable — including relative values being unprovable, the exe-containing directory guard both lexically and on canonical paths, the fixture-root containment guard for `--test-cleanup`, the helper-ready wait (flag/timeout/early exit), the sweep's pid-liveness rule (live or unknown owners skipped, ready flags included), injected delete-failure reporting that still runs the remaining steps, and the portable-marker rule), `quota` (the managed `windows` contract: the mixed live-shape fixture yields only five-hour + Monthly with no Weekly; the managed ratios' 0..=1 bounds and the bad-value whole-parse failure (a bad legacy `usages.limit_7d` included); `limit_month_code` never replaces the monthly total; missing `reset_time` only drops the countdown; the old descriptor unit spellings (`UNIT_*` / `TIME_UNIT_*`); the legacy descriptor fallback and `limits[0]` rules (a managed fallback skips a 5h descriptor with unreadable detail and uses the next valid one); whole-snapshot last-good and no stale Weekly after a success; plus the wallet's two not-activated shapes and the 1e-8 conversion), the DeepSeek `parse`/`credentials`/`client` suite (plus the cache gate on both the write and the read side, env-first skipping migration and private-copy reads, the refilled-half split, the all-zero-month drift detector, the month/range document split, the unconfigured-half refill, the two-copy clear check, the clear marker and corrupt-file guard, old-format migration dropping `importedFrom`, negative token and money clamping on both the month and today paths, and the wire-code pin), `update` (the two-lane state machine: independent local/network publication, last-good retention, non-queueing single-flight gates, the 60 s probe budget with Job-Object process-tree cleanup, and the 30 s passive throttle), six `selfupdate` tests (tag parsing, the `>` verdict, an unreadable tag as a failed check, the release-JSON fixture, the not-checked-yet state), `kimi_usage` (turn-scope filtering, speed/hit-rate as ratios of sums, per-day buckets, the index round-trip and a write that lands in its target directory even when that directory does not exist, the zero-length-file state, the digest tail (schema v4), the no-usage fast path, local day keys), the recovery classifier/backoff/log-tail trio, the skills frontmatter parser, the login-window URL/version sanitisers (`usage_base_from`, `sanitize_version`) plus the clear-generation comparison, the `settings` suite (the `ActiveTab` contract, the interval snap — a legacy file loads as `kimi`, a saved tab round-trips, unknown names normalise, 2 min becomes 5 — the one atomic writer's success and failure cleanup, and the autostart entry reader plus its stale verdict — `%`-style values and unknown filesystem answers are not stale, an unquoted command line is judged by its first token, and a path's volume root is probed so an unplugged drive is unknown rather than gone), `tray`'s tooltip composition (actual windows only in `5h → week → month` order, empty/failure placeholders, and the update line appears only for a known newer release), and `state`'s two-generation counter plus a restart invalidating an in-flight retime. The DeepSeek numbers are asserted against the six fixtures in `src-tauri/tests/fixtures/` (four ported from `deepseek-planbar/tests/fixtures/`, plus the two range-response fixtures behind "today", pulled in with `include_str!`, so `tests/` holds data only). `FixtureTests.cs` in the parent repo asserts the same **month** values; `today` deliberately diverges, because the WPF parent still reads `days[]` (the UTC defect fixed here), so running the old exe with `--test-fixtures <abs path>` alongside the Rust suite proves month-parse equivalence only — the live account moves every minute, so a numeric diff between two live fetches proves nothing.

Design review is part of the deliverable: after any visual change, regenerate the all-windows demo and the screenshots, and compare in both themes:

```bash
PYTHONUTF8=1 python demo/build_ui_demo.py
bash demo/shot.sh demo/ui-demo.html .shots/ui.png "theme=dark" 1480 1400 1
bash demo/shot.sh demo/panel-demo-e.html .shots/x.png "bare=1&theme=dark&tab=ds" 560 900 2
PYTHONUTF8=1 python demo/crop_panel.py .shots/x.png .shots/x-crop.png 424 2
PYTHONUTF8=1 python demo/heights.py
PYTHONUTF8=1 python demo/check_contrast.py   # reads theme.css; --demos for the frozen table
```

`.shots/` is gitignored; delete screenshots after reviewing.

The README's two screenshots (`docs/screenshot-{light,dark}.png`) are generated too — `PYTHONUTF8=1 python demo/make_readme_shots.py` re-crops them out of `demo/ui-demo.html` after a UI change. Never hand-edit or hand-crop them.

## Code style and conventions

- Code, comments and commit messages in English; conversation with the user in Chinese. Docs: `PLAN.md` / `HANDOFF.md` in Chinese, `AGENTS.md` / `CHANGELOG.md` in English, README bilingual.
- Comments cite `PLAN.md` sections (e.g. `PLAN §3.2`) the way the parent project cited its SPEC — keep citations accurate when behaviour changes.
- **Error handling baseline**: all IO, registry, process and HTTP failures are swallowed and surfaced only as UI text or state fields. Never pop up an error dialog.
- Frontend renders external data (skill names, model names) with `textContent` only, never `innerHTML`.
- Tauri IPC goes through the `#[tauri::command]`s registered in `lib.rs`, plus events. Windows are singletons — hidden, never destroyed; open paths re-pin the logical size (DPI guard) before showing.
- No third-party frontend framework, no web fonts, no CDN assets. Vanilla TS + CSS variables.
- Python helper scripts: `PYTHONUTF8=1` prefix, explicit `encoding='utf-8'`, no emoji in stdout.

## Critical behavioural traps (do not regress)

每条只留粗体标题 + 一句话底线 + 详情链接；完整证据、边界与改动提示在 [docs/traps/README.md](docs/traps/README.md) 的领域文件里。**一句话底线仍是强制规则**；改相关行为前先读对应领域文件。

Inherited from `kimi-planbar-tray`:

- **Extra Usage units** — `booster_wallet.balance.amountLeft` is 1e-8 yuan → cents via `(raw + 500000) / 1000000`; tolerate string numbers and both wallet key shapes. ([T01](docs/traps/kimi-quota.md#t01))
- **`isEnabled=false`** — The wallet balance is an estimate, not real — the whole card shows `Not activated` when `isEnabled=false` or the live `status != STATUS_ACTIVE`. ([T02](docs/traps/kimi-quota.md#t02))
- **Credential chain** — Kimi credential chain: `~/.kimi-code/credentials/kimi-code.json` `access_token` (only if `expires_at` > now + 30 s) → `api_key` in `~/.kimi-code/config.toml` whose provider `base_url` contains `api.kimi.com/coding`; `KIMI_CODE_HOME` overrides the home dir. ([T03](docs/traps/kimi-quota.md#t03))
- **Failure semantics** — Keep last-good values, show "Fetch failed", retry after 30 s, return to the configured interval on success. ([T04](docs/traps/runtime-storage.md#t04))
- **Single instance** — The single-instance mutex is `QuotaTray.SingleInstance` — do not rename it. ([T05](docs/traps/runtime-storage.md#t05))
- **DPI** — Size windows with `LogicalSize` and position them with `PhysicalPosition`. ([T06](docs/traps/runtime-storage.md#t06))
- **Portable mode** — `portable.dat` next to the exe pins `config_dir()` (and `shared_dir()`) to the exe directory; never route the WebView2 user-data folder there. ([T07](docs/traps/runtime-storage.md#t07))
- **Win11 corners** — Every window opts out of DWM auto-rounding; the CSS paints the corners. ([T08](docs/traps/window-ui.md#t08))
- **WebView2 recovery** — Rebuild windows in place on `ProcessFailed`, never restart the process; `prevent_exit` on implicit exit; 1/2/5 s backoff, cap 3 in 30 s; log to `webview.log`, never tokens. ([T09](docs/traps/runtime-storage.md#t09))
- **Tray** — Left click toggles the panel, right click opens the menu window at the cursor, 300 ms guard after an auto-hide, 10 s throttled hover prefetch. ([T10](docs/traps/window-ui.md#t10))

New in this project:

- **Panel height** — Content-driven and bottom-anchored: report the content height (`scrollHeight + 2 + 56`), pre-size on a tab switch, and set `.clamped` when content exceeds the live viewport. ([T11](docs/traps/window-ui.md#t11))
- **Provider tab** — The provider tab is the shared `.seg` component with `--seg-ring` (no second selected-state treatment): one pane in flow, the outgoing pane lifted out, the window pre-sized to the taller tab. ([T12](docs/traps/window-ui.md#t12))
- **Header stamp belongs to the active provider** — The header stamp belongs to the active provider (flip it with the panes in `playTabSwitch`); `Not configured` only when both halves are configuration states, and a real failure outranks it. ([T13](docs/traps/window-ui.md#t13))
- **Two provider pollers** — Both provider pollers share the interval/failure semantics but each owns its own last-good state and `Schedule` — never let one overwrite the other. ([T14](docs/traps/runtime-storage.md#t14))
- **A credential change is the one refresh that waits** — The one refresh that waits on `deepseek_gate`; periodic, manual Refresh and hover prefetch callers stay single-flight. ([T15](docs/traps/runtime-storage.md#t15))
- **DeepSeek parsing** — Tolerate both amount/cost `biz_data` shapes and new token types; never "fix" the month shape compatibility by dropping it. ([T16](docs/traps/deepseek-data.md#t16))
- **An all-zero month is checked against the raw body** — `usage_looks_unparsed` flags an all-zero month that still carries a positive `total` row (`usageSuspect`); show the format-drift hint and log once — no silent zero, no auto-retry. ([T17](docs/traps/deepseek-data.md#t17))
- **"Today" never comes from the month payload's `days[]`** — "today" never comes from the month payload's UTC `days[]`: it is a separate local-midnight range request pair, summed per model, with a per-document shape guard. ([T18](docs/traps/deepseek-data.md#t18))
- **DeepSeek list is pre-filtered at the fetch boundary** — DeepSeek rows are pre-filtered at the fetch boundary (`visible_models`); render `byModel` as-is — a second frontend filter makes the copies disagree. ([T19](docs/traps/deepseek-data.md#t19))
- **DeepSeek money is yuan, not cents** — DeepSeek money is yuan, never cents: use `fmtMoney`, always two decimals; the share bar is token share, not cost share. ([T20](docs/traps/deepseek-data.md#t20))
- **DeepSeek money** — DeepSeek token counts round ties-to-even (`round_ties_even`) and money aggregates snap to 1e-8 yuan — don't let f64 drift change printed digits. ([T21](docs/traps/deepseek-data.md#t21))
- **DeepSeek endpoints** — Use constants, candidate fallback and endpoint learning; model names are data — never hardcode a model list. ([T22](docs/traps/deepseek-data.md#t22))
- **Model names are metadata, not constants** — Model display names prefer official `/models` names; never drop models missing from `/models` or put the static table first. ([T23](docs/traps/deepseek-data.md#t23))
- **DeepSeek sign-in window is the one temporary window** — The DeepSeek sign-in window is the one temporary window: InPrivate, always-on-top, destroyed on close, never in the recovery set or `tauri.conf.json`. ([T24](docs/traps/credentials-login.md#t24))
- **Never build a window on the command's own thread** — Never build a window on a command's own thread (`open_login` / `close_login` spawn). ([T25](docs/traps/credentials-login.md#t25))
- **A windowed app has no console, so panics are invisible** — A windowed app has no console: `install_panic_log()` appends panics to `webview.log` — keep it. ([T26](docs/traps/runtime-storage.md#t26))
- **The capture channel is a cancelled navigation, not IPC** — The capture channel is a cancelled navigation to `quotatray://`, not remote-origin IPC; only same-origin console `Authorization: Bearer …` headers are candidates. ([T27](docs/traps/credentials-login.md#t27))
- **Verify before save** — Only a 2xx `amount` response with a clean envelope may replace the stored token; transient retry once, Clear must win. ([T28](docs/traps/credentials-login.md#t28))
- **Credential statusing never carries a value** — Credential status carries presence and source only — never a value. ([T29](docs/traps/credentials-login.md#t29))
- **One base's refusal is not proof the token is dead** — Walk all candidate bases and report `token-expired` only when none accepts. ([T30](docs/traps/credentials-login.md#t30))
- **Two builds, one account** — Only `deepseek-credentials.json` / `deepseek-endpoints.json` / `deepseek-models.json` are shared in `shared_dir()`; settings, caches, the usage index and app identities stay per build. ([T31](docs/traps/credentials-login.md#t31))
- **Clearing writes an empty credential file instead of deleting it** — Clearing writes an empty credential file (not delete), bumps `LoginState.epoch`/`clears` before the wipe, and Clear must win. ([T32](docs/traps/credentials-login.md#t32))
- **Tray tooltip is three lines by default, one per provider** — Tray tooltip is three lines by default plus the `Update <version> available` line; both pollers feed the same tooltip without dropping each other's line. ([T33](docs/traps/window-ui.md#t33))
- **The tray / exe icon is generated, not drawn by hand** — The tray/exe icon is generated, not hand-drawn: keep `tray.rs::fallback_icon()` geometry and violet colour in step with `demo/make_icon.py`. ([T34](docs/traps/window-ui.md#t34))
- **Kimi cache numbers are local, not account-wide** — Kimi cache numbers are local, from `usage.record` turn-scope rows only; hit rate and decode speed are ratios of sums and the scan never retains message content. ([T35](docs/traps/kimi-quota.md#t35))
- **Colour semantics** — The accent means usage or selection only (never switches, buttons or headlines); red means failure only. ([T36](docs/traps/window-ui.md#t36))
- **Two unrelated version checks share a vocabulary, not a mechanism** — The CLI version check and the app self-update check share vocabulary only — never mechanism or answers; cache the network answer by published version and probe `kimi --version` on every check, publishing the local and network halves independently (last-good local kept on probe failure) with no overlapping lane allowed to overwrite a newer result. ([T37](docs/traps/updates.md#t37))
- **The self-update check only checks** — Never download or run a replacement exe; adopting `tauri-plugin-updater` waits for an installer product decision. ([T38](docs/traps/updates.md#t38))
- **`open_latest_release` takes no URL** — `open_latest_release` takes no URL — the release address is a backend constant. ([T39](docs/traps/updates.md#t39))
- **A failed version check is not a fault** — Neutral text (never `--danger`), no badge or tooltip line, retry on the next settings open. ([T40](docs/traps/updates.md#t40))
- **The card shadow has to fit the 28px shadow margin** — The card shadow must fit the 28px margin (`0 8px 18px`); enlarging it means enlarging both the `tauri.conf.json` margin and `SHADOW_ROOM` together. ([T41](docs/traps/window-ui.md#t41))
- **Managed quota windows come only from `usages`** — When `usages.limit_5h` or `usages.limit_month_total` exists the response is managed: never turn the still-present top-level `usage` into Weekly, never let `limit_month_code` stand in for Monthly, and fail the whole parse on a present supported `used_ratio` outside 0..=1 (including a legacy `usages.limit_7d`). ([T42](docs/traps/kimi-quota.md#t42))
- **The cleanup helper is the second writer only after the lock is handed over** — It may delete app data only after the main process exits and it holds `QuotaTray.SingleInstance`; the main process waits (8 s) for the helper page's one-shot ready flag (`--ready-file`) before hiding its windows, and a helper that exits early or never becomes ready is killed and reported as `helper-start-failed` with the app still running; its own WebView2 profile lives under `%TEMP%`, portable mode deletes only the fixed whitelist (plus `.tmp-<pid>` leftovers) and the Run value only when it provably points at this exe (relative/`%VAR%` values are skipped), `--test-cleanup` refuses without `QUOTA_TRAY_CLEANUP_TEST_ROOT` covering every target, `QuotaTray.exe`, `portable.dat` and `~/.kimi-code` are never touched, and the temp sweep removes only profiles/stray ready flags older than 10 minutes whose owner provably exited (unknown liveness counts as alive). ([T43](docs/traps/runtime-storage.md#t43))
- **The CLI version probe is not purely observational** — `kimi --version` runs Kimi's native staged swap before parsing arguments, so wait 60 s and kill the whole Job-Object process tree (never the old 5 s `kill_on_drop` that leaves `.swap-` claims and orphaned re-exec/smoke children); keep the last-known local version on failure, publish it before the network answer, and recheck passively on panel/settings show or tab switch at most once per 30 s. ([T44](docs/traps/updates.md#t44))

## Security considerations

- The Kimi OAuth token / API key is read-only and goes **only** to `https://api.kimi.com/coding/v1/usages` as a Bearer token. Never log, persist elsewhere, or send to any other endpoint.
- DeepSeek credentials live in `shared_dir()/deepseek-credentials.json` — `%APPDATA%\QuotaTray\shared` (portable mode: next to the exe) — not in the parent app's `~/.deepseek-planbar/` directory. Values are DPAPI-protected with a `dpapi:` prefix; key names stay readable. The old DeepSeek Planbar plaintext file `~/.deepseek-planbar/credentials.json` is **never read, imported or written back**; a new install or an upgrade with no environment credentials and no Quota Tray credential files starts unconfigured and the user signs in or pastes a credential. The app talks only to `api.deepseek.com` and `platform.deepseek.com`. The sign-in window captures the user token from the user's own session and verifies it with a real `amount` request before saving.
- The sign-in window loads third-party content in a temporary **InPrivate** WebView2 session and is given **no** Tauri IPC surface: only the console's own same-origin `Authorization: Bearer …` values are candidates; the cancelled capture navigation also carries the sanitized `usage` request URL shape and `x-app-version` for endpoint learning, never the raw `Authorization` header. Closing the window or `Clear` discards the console session, and the legacy default profile is cleared once after upgrading from a pre-InPrivate build. Never add a `remote` capability for `platform.deepseek.com`.
- Never log, print or transmit the API key or user token — `--test-deepseek --verbose` may print `credential source: env | file | none | undecryptable`, never a value; `--test-login` prints presence flags and a verification verdict only. A field without the `dpapi:` prefix is accepted as plaintext (debug escape hatch); decryption failure means "not configured", never an error dialog.
- Portable mode is user-bound on purpose: a DPAPI blob copied to another Windows account does not decrypt, and re-entry is the expected fix. The HKCU autostart value keeps the exe path it was written from, and a moved folder leaves a stale entry that Windows skips silently at logon — so the app repairs it on the next start (`repair_auto_start`, PLAN §7): a missing, unreadable or dead-target entry is rewritten to the running exe, a healthy entry is left alone (running a copy from elsewhere must not repoint autostart), an entry on an unavailable volume (unplugged drive, offline share — `try_exists` answers `Ok(false)` under it) counts as unknown rather than dead because the volume root is probed first, and `AutoStart: false` never deletes outside an explicit save.
- Autostart writes HKCU only — never HKLM, never elevation. Keep the non-affiliation notice and `LICENSE` / `NOTICE` intact.
- Repo hygiene: no absolute local paths, no secrets, no real personal or customer data in tracked files; `*.example` templates only.
- GitHub-side gates exist too: secret-scanning push protection rejects a push carrying a detected credential (rotate it, do not bypass), and the CodeQL workflow (`.github/workflows/codeql.yml`) scans pushes to `main` that touch code, HTML, YAML or workflow files, a weekly schedule and manual dispatches — pull requests and docs-only changes are skipped, while dependency/version-only commits are deliberately left to the weekly schedule (CodeQL still reads `package.json` / `Cargo.toml` as inputs). An alert is a real finding until proven otherwise (`py/bad-tag-filter` in `demo/build_ui_demo.py` was one).

## Release process

Ported from the parent project's tag-triggered draft pipeline (2026-11-14).

**Tauri JS packages and the `tauri` crate ride one version line.** `@tauri-apps/api` / `@tauri-apps/cli` and the Rust `tauri` crate are held at major.minor **2.12** (currently api 2.12.5, cli 2.12.6, crate 2.12.7): `npx tauri build` refuses a mismatch between the JS API and the crate, and CI does **not** run `tauri build`, so a standalone Dependabot bump on either side could pass every gate and only fail the tag-triggered release (2026-12-06, the first v1.0.8 attempt). `scripts/release/check_versions.py` now fails on any major.minor mismatch among the three (gates.sh, CI and release all run it), and `dependabot.yml` holds cargo `tauri` minor/major plus npm `@tauri-apps/*` ≥2.13. Upgrade the crate and the JS packages together, then lift the ignore entries that hold them.

**Cutting a release**

1. Bump the version in **five** carriers — `package.json`, `src-tauri/tauri.conf.json`, `Cargo.toml`, then `npm install --package-lock-only` (both version fields) and a `cargo build` (or `cargo update -p quota-tray --precise <version>`) for `src-tauri/Cargo.lock` — and add the P5 row to `PLAN.md` §8 if the phase plan moves. `python scripts/release/check_versions.py` is the checklist: it fails until all five agree.
2. Finalize `CHANGELOG.md`: move the section out of `Unreleased` and date it (`## [1.0.0] — 2026-11-14`). `.github/workflows/release.yml` refuses to compose notes for a section that still says `Unreleased`, so this is a hard gate, not a habit.
3. Run the local gates: `npx tsc --noEmit`, `npx tsc -p tsconfig.test.json`, `npm run build`, `npm run test:frontend`, `python scripts/check_docs.py --release` (refuses a non-empty `[Unreleased]`), `cargo fmt --check` + `cargo clippy --all-targets -- -D warnings` + `cargo test` in `src-tauri`, then `npx tauri build` and the `--test-*` self-checks against the release exe.
4. Push the `v<x.y.z>` tag. The tag and all five carriers must agree — `scripts/release/check_versions.py` is the one place that knows the list; CI runs it on every push to `main` and every pull request, and the release workflow runs it with `--tag` before building.
5. `release.yml` runs gitleaks over the full history, builds the portable exe (`--no-bundle`), packs the source zip and checksums, and **opens a draft Release** with three assets: `QuotaTray.exe` (portable), `QuotaTray-v<version>.zip` (source + portable exe at its root) and `SHA256SUMS.txt`. There is no installer: the app ships as a single portable exe. The body is generated from the matching CHANGELOG section (English half plus the 中文 half, which that file keeps in the same section).
6. Review the draft: assets present, `SHA256SUMS.txt` matches, notes read correctly. Publishing stays manual.
   **A draft's assets live under its own `untagged-<hash>` URL**, which is the link `gh release create` prints (`https://github.com/<owner>/<repo>/releases/tag/untagged-…`). Querying the tag before publishing — `releases/tag/v1.0.6`, `expanded_assets/v1.0.6` — returns only the auto-generated source archives, which reads exactly like "the assets were never uploaded"; open the draft from the Releases list (or that untagged URL) to count them, and confirm `SHA256SUMS.txt` against the `sha256:` values GitHub shows per asset. The tag URL carries all five entries once the release is published.

**CI** (`.github/workflows/ci.yml`) runs on every PR and on pushes to `main` (a tag push does **not** trigger it, so `release.yml` repeats the same code gates between `npm ci` and the build): gitleaks over the full history, then on `windows-latest` the steps `scripts/gates.sh` runs locally — version carriers, the three `tsc` projects (`--noEmit`, `-p tsconfig.test.json`, `-p tsconfig.node.json`), `npm run build`, `npm run test:frontend`, `demo/check_contrast.py`, `scripts/check_command_acl.py`, `cargo fmt --check`, `clippy -D warnings`, `cargo build --locked`, `cargo test --locked`, `scripts/check_docs.py` (after the Rust build: its count probe compiles the lib), `scripts/runtime_smoke.py` — plus the separate CodeQL workflow (`.github/workflows/codeql.yml`), which runs on pushes to `main` that change code, HTML, YAML or workflow files, a weekly schedule and manual dispatch (PRs and docs-only changes do not trigger it; dependency/version-only commits are deliberately covered by the weekly schedule only). The no-credential runtime smoke does run on the hosted runner; `--test-ui` / `--test-login` do not, they need an interactive desktop and the real console.

**Packaging** (`scripts/release/make_release_zip.py`): the version comes from `tauri.conf.json` only; the source file set is `git ls-files --cached --others --exclude-standard`, i.e. tracked files **plus anything not gitignored** — on a clean CI checkout that is exactly the tracked set, but a local run will pick up a scratch file you forgot to ignore, so run it on a clean tree. The zip and the checksum file are staged as `.part` and renamed when complete (exes, then the zip, then the checksum file — checksums last): a failure *before* the renames leaves the previous pair intact, and a failure *during* them removes the checksum file rather than leave a pair that fails `sha256sum -c`. Asset names at the repo root are gitignored (`*.exe`, `QuotaTray-*.zip*`, `SHA256SUMS.txt`).

**State (2026-11-21)**: the repository is public at `shawn-0106t/quota-tray`. `main` is **PR-only** (since 2026-11-19: a pull request is required, `enforce_admins` is on so an admin can no longer push past the rule, self-merge needs 0 approvals, the `Build & test (windows-latest)` check must pass, and force-push/deletion stay off), secret-scanning **push protection** is on, **CodeQL advanced setup** (`.github/workflows/codeql.yml`, since 2027-01-01) scans pushes to `main` that change code, HTML, YAML or workflow files, a weekly schedule and manual dispatch (PRs and docs-only changes do not trigger it; dependency/version-only commits wait for the weekly schedule because CodeQL still reads `package.json` / `Cargo.toml`), Dependabot runs weekly (cargo `/src-tauri`, npm, github-actions) with security updates enabled, merged PRs auto-delete their head branch (`delete_branch_on_merge` on since 2026-11-14, so the Dependabot branches a squash merge used to strand no longer accumulate), and private vulnerability reporting is the route in `SECURITY.md`. The wiki is enabled but unused — docs live in this repository. Every `v*` tag is cut and published the same way, the list living in `CHANGELOG.md` rather than here so it cannot go stale; the workflow stops at a draft, so publishing by hand stays a manual decision.

## Environment notes (this machine)

- Windows 10/11, Chinese locale (code page 936). Shell is Git Bash: POSIX syntax, forward slashes, single quotes.
- Python 3.13 (`PYTHONUTF8=1`), Node 24, Rust 1.97 (MSVC), WebView2 runtime present, .NET 8 SDK present.
- Chrome is **not** installed; Edge is. Always probe at runtime (Chrome → Edge → other Chromium) — never hardcode a browser path.
- Windows binaries cannot write to MSYS paths (`/tmp`): convert with `cygpath` (the demo scripts already do).
- **Code-review delegation is degraded on this machine** (2026-11-14): the session `Agent` tool registers only `plan` / `coder` / `explore` — there is no `code-reviewer` type — and `~/.kimi-code/bin/kimi-review.cmd` is pinned to `kimi-code/k3.1-pro`, which this subscription cannot access (`provider.auth_error`). Use a read-only `explore` subagent pointed at `~/.agents/skills/code-review/SKILL.md`, and re-run the CI gates yourself afterwards: that reviewer found 8 real defects but missed a `cargo clippy -D warnings` error.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
