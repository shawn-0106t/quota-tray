# 0001 — Local-data cleanup ships as a one-click helper that exits the app first

- **Status:** Accepted
- **Date:** 2026-12-27
- **Links:** [PLAN.md](../../PLAN.md) §5.5, §7; [HANDOFF.md](../../HANDOFF.md); [cleanup prototype](../plans/2026-12-27-cleanup-data-flow-demo.html)

## Context

Users who want to remove Quota Tray's own state (settings, sign-ins, caches,
startup entry) had no in-app path: the only options were manual deletion or
uninstalling a portable exe. Deleting while the app runs is unreliable —
WebView2 holds the profile open, the log and cache files are live, and a new
poll tick can write data back. The 2026-12-27 review compared three options:
manual steps, one-click helper (chosen as A), and an in-app in-place reset
(kept in the prototype only as comparison). The maintainer also confirmed the
scope for normal and portable mode, including the shared `%APPDATA%\QuotaTray\shared`
credentials and the account-shared WebView2 profile.

## Decision

`Settings → App → Local data → Clear local data…` opens an in-page confirmation
listing what is removed and kept. Confirming spawns the same exe with
`--cleanup-helper --wait-pid <pid> --theme … --ready-file <flag>`, waits (8 s
bound) for the helper page to write that ready flag, and only then closes every
window and exits; a helper that exits early or never becomes ready is killed and
reported as `helper-start-failed`, leaving the app running.
The helper waits (15 s bound) for that pid to exit and the
`QuotaTray.SingleInstance` mutex to be free, holds that mutex for its whole run,
and deletes only the confirmed scope. Its own WebView2 profile is a throwaway
directory under `%TEMP%`; it never writes `config_dir()` logs. Normal mode
removes `%APPDATA%\QuotaTray` (shared included), `%LOCALAPPDATA%\com.shawnqi.quotatray`
and the HKCU Run value `QuotaTray`. Portable mode removes only a fixed whitelist
of app files beside the exe (plus `<name>.tmp-<digits>` atomic-write leftovers),
the same WebView2 profile, and the Run value only when its absolute path
provably points at the current exe (relative or `%VAR%` values are skipped).
`QuotaTray.exe`, `portable.dat`, unrelated files, `%APPDATA%\QuotaTray` in
portable mode and `%USERPROFILE%\.kimi-code` are never touched. The helper
reports each target's real outcome and offers `Try again`; the app is not
uninstalled and there is no uninstaller.

## Consequences

- One-click cleanup is trustworthy on Windows: the main process is gone before
  deletion (single writer), the helper's own browser profile cannot recreate the
  deleted profile, and locked files are reported as failures instead of being
  dressed up as success.
- The helper owns a fifth, narrowly granted command surface (`app-cleanup`);
  the deletion plan stays in Rust, so the page cannot pass paths.
- Normal-mode cleanup also removes shared DeepSeek credentials and the shared
  WebView2 profile, so other Quota Tray builds under the same account need to
  sign in again / rebuild their cache — the confirmation says so explicitly.
- Portable cleanup keeps `portable.dat` (deleting it would silently switch the
  next launch back to `%APPDATA%\QuotaTray`) and never removes the exe.
- `--test-cleanup` exists so CI can exercise both scopes on throwaway fixtures
  without touching the real registry or profile. It may delete only inside the
  existing directory named by `QUOTA_TRAY_CLEANUP_TEST_ROOT` and refuses with
  `isolation-required`, removing nothing, when that root is missing or does not
  cover every target (the flag runs before the single-instance mutex, so it
  cannot trust its caller); the helper UI itself remains a local,
  desktop-verified path.
- Residual: the helper's temp `%TEMP%\quota-tray-cleanup-<pid>` profile is
  removed best-effort on exit; the next helper start sweeps it (and stray ready
  flags) only when the embedded pid provably exited and the entry is older than
  10 minutes (unknown liveness counts as alive; a live helper's profile is
  never swept); a hard-killed helper can therefore leave a small temp folder
  until a later helper start after that age.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
