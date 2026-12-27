## Re-review: updated working tree

### Verdict: **Approve**

All seven findings are fixed in the working tree, and I found no regression that blocks. I re-ran the relevant checks against the updated code (details below).

### Fix verification

| # | Fix | Verified in code | Result |
|---|---|---|---|
| 1 | `--test-cleanup` isolation | `cleanup.rs:688-811` (`TEST_ROOT_ENV`, `canonicalize_lenient`, `path_is_within`, `test_fixture_is_isolated`, refusal JSON `{ok:false,error:"isolation-required"}` exiting 1 **before** `run_deletion_steps`); `scripts/runtime_smoke.py:225-355` (refusal against a populated victim, then normal/portable inside one fixture root); unit test `cleanup.rs:1880-1938`. Docs updated (`AGENTS.md:143,154`, `PLAN.md:259-262`, `README.md:170,369`, `SECURITY.md:70-73`, `CONTRIBUTING.md:47-52`, `CHANGELOG.md:28-34,65-68`, ADR and implementation plan). | Fixed. Plain invocation now removes nothing. I ran the actual smoke on the fresh `target/debug/quota-tray.exe` (built 17:21, after the edits): `PASS --test-cleanup: refused without an isolated fixture root, deleted nothing` → normal → portable → `runtime smoke passed`. |
| 2 | Relative Run values | `cleanup.rs:344-368`: only absolute candidates are judged; all-relative → `None` → `SkipUnparseable`. Tests at `:1825-1829`, `:1854-1860` cover `QuotaTray.exe`, `.\QuotaTray.exe`, quoted relative, `.\Tools\QuotaTray.exe`. | Fixed. |
| 3 | `cleanup_close` while running | `cleanup.rs:1119-1128` returns `Err("busy")` when `running`; `cleanup.ts:142-169,171-196` disables all result buttons synchronously on retry/open and re-enables on failure/timeout. | Fixed. (One non-blocking note below.) |
| 4 | Helper logging | `panel.rs:27-78`: `query_work_area` + logging `work_area_phys()` + log-free `work_area_phys_silent()`; `cleanup.rs:1076-1080` uses the silent one; no other `recovery::log` reachable from the helper (grep: only comments + silent call). `cleanup.rs:1362-1371` now writes the build-error log and returns **before** the temp-removal loop. | Fixed. |
| 5 | Directory guard | `cleanup.rs:221-253`: rejects relative, `.`/`..`, no real component; case-insensitive lexical prefix check, then canonicalized containment when both exist (fail-open only when canonicalize fails, after lexical check). | Fixed. |
| 6 | ARIA | `cleanup.ts:103-107`: `aria-valuemin=0`, `aria-valuemax=100`, `aria-valuenow=round(percent)` matching the width. | Fixed. |
| 7 | `io-error` / comment / counts | `cleanup-view.ts:144-145` → `Failed — I/O error`; test `tests/frontend/cleanup-view.test.ts:98`; `check_command_acl.py:51` reworded. | Fixed. |

### Checks I re-ran (all green on the updated tree)
- `cargo test --locked --lib` → **150 passed** (cleanup module now has 13 `#[test]`s).
- `cargo fmt --check`, `cargo clippy --locked --all-targets -- -D warnings`.
- `npx tsc --noEmit`, `npx tsc -p tsconfig.test.json`, `npm run test:frontend` → 41 passed.
- `python scripts/check_command_acl.py`, `python scripts/check_docs.py`, `python demo/check_contrast.py` (20/20), `git diff --check`.
- `python scripts/runtime_smoke.py --exe src-tauri/target/debug/quota-tray.exe`: all PASS, including refusal + normal + portable `--test-cleanup`.

### Non-blocking notes (not grounds to block)
- `HANDOFF.md:34` still says "cleanup 新增 12" and omits the new fixture-isolation test and the refusal step in its smoke description; actual is 13 (`docs/plans/2026-12-27-cleanup-local-data.md:33` is already correct). `PLAN.md:260` / `HANDOFF.md:33` also do not mention the newly tightened guard details (`.`/`..`, case-insensitive/canonical comparison) — code is stricter than the prose, not contradictory. Worth a one-line polish when the HANDOFF review record is finalized.
- `src/cleanup.ts:142-158` (`retryCleanup`): if `invoke('cleanup_run')` ever rejected while the snapshot stays `done`, `render()` returns early on the unchanged key and the buttons disabled by `setResultButtonsDisabled(true)` would stay disabled. Not reachable through normal operation (the Rust command returns `()` and the ACL grants it), so only a robustness nit.
- Residual (by design of the approved guard): `QUOTA_TRAY_CLEANUP_TEST_ROOT` is an explicit authorisation root, not proof the root is throwaway — pointing it at a broad real directory (e.g. `…\AppData`) would still authorise deleting the real targets inside it. The env name, docs, refusal default and smoke test make accidental use unlikely; no further change requested.

I still did not run the real desktop GUI/helper window or touch real HKCU/profile.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
