#!/usr/bin/env bash
# Every gate this repository expects before a PR, in one place.
#
# The list used to live in three documents (AGENTS.md, CONTRIBUTING.md in both
# halves, release.yml), which is how the contrast check ended up missing from all
# three. Run this locally; CI runs the same steps as separate jobs so a failure is
# attributed to a step, and release.yml repeats the code gates for tag pushes.
#
# Usage: bash scripts/gates.sh
set -euo pipefail
cd "$(dirname "$0")/.."

# The Python helpers print card/currency text; without this a Chinese Windows
# code page can turn their output into mojibake or raise UnicodeEncodeError.
export PYTHONUTF8=1
# The frontend timezone tests assert Asia/Shanghai local time. A UTC runner
# would make `getHours` and `getUTCHours` indistinguishable and the assertions
# tautological (tests/frontend/format.test.ts).
export TZ=Asia/Shanghai

step() { printf '\n=== %s ===\n' "$1"; }

step "version carriers agree"
python scripts/release/check_versions.py

step "frontend type-check"
npx tsc --noEmit
# The test files live outside `tsconfig.json`'s include; type-check them too, or
# a signature change in `view.ts` only shows up at runtime. `vite.config.ts` has
# its own Node-typed project for the same reason.
npx tsc -p tsconfig.test.json
npx tsc -p tsconfig.node.json

step "frontend build"
npm run build

step "frontend tests"
npm run test:frontend

step "design contrast"
python demo/check_contrast.py

step "command ACL vs each page"
python scripts/check_command_acl.py

step "rust format"
(cd src-tauri && cargo fmt --check)

step "rust lint"
(cd src-tauri && cargo clippy --all-targets --locked -- -D warnings)

step "rust build"
(cd src-tauri && cargo build --locked)

step "rust tests"
(cd src-tauri && cargo test --locked)

# After the Rust build on purpose: the test-count probe compiles the lib (cold
# on a fresh clone), and the other checks in this script are cheap.
step "documentation drift"
python scripts/check_docs.py

# No credentials, no desktop: the three checks that work on a hosted runner.
# `--test-ui` / `--test-login` stay local (they need a window and the console).
step "runtime smoke (no credentials)"
python scripts/runtime_smoke.py \
  --exe src-tauri/target/debug/quota-tray.exe \
  --workdir src-tauri/target/smoke

printf '\nall gates passed\n'
