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

step() { printf '\n=== %s ===\n' "$1"; }

step "version carriers agree"
python scripts/release/check_versions.py

step "frontend type-check"
npx tsc --noEmit

step "frontend build"
npm run build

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

printf '\nall gates passed\n'
