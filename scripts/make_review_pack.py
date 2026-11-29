#!/usr/bin/env python3
"""Package the reviewable surface into one markdown file for an external reviewer.

The output is a single self-contained document: a one-page header (baseline,
rules, what is already fixed) followed by every reviewable file verbatim in a
fenced block. It is generated, never hand-edited, and gitignored — the reviewer
uploads it; the repository does not track it.

Excluded on purpose: lockfiles, vendored/generated trees (`node_modules`,
`dist`, `src-tauri/target`, `src-tauri/gen`), screenshots and the frozen design
demos. They are not reviewable line by line and would multiply the size.

Run: PYTHONUTF8=1 python scripts/make_review_pack.py [--out PATH]
"""
import argparse
import datetime as dt
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent

# Ordered sections: (heading, [repo-relative paths]).
SECTIONS: list[tuple[str, list[str]]] = [
    (
        "Contracts (read first)",
        ["AGENTS.md", "PLAN.md", "docs/SPEC.md", "STATUS.md"],
    ),
    (
        "Rust backend",
        [
            "src-tauri/src/main.rs",
            "src-tauri/src/lib.rs",
            "src-tauri/src/panel.rs",
            "src-tauri/src/polling.rs",
            "src-tauri/src/state.rs",
            "src-tauri/src/settings.rs",
            "src-tauri/src/tray.rs",
            "src-tauri/src/skills.rs",
            "src-tauri/src/theme_watch.rs",
            "src-tauri/src/recovery.rs",
            "src-tauri/src/login.rs",
            "src-tauri/src/quota.rs",
            "src-tauri/src/credentials.rs",
            "src-tauri/src/kimi_usage.rs",
            "src-tauri/src/update.rs",
            "src-tauri/src/selfupdate.rs",
            "src-tauri/src/deepseek/mod.rs",
            "src-tauri/src/deepseek/client.rs",
            "src-tauri/src/deepseek/credentials.rs",
            "src-tauri/src/deepseek/parse.rs",
        ],
    ),
    (
        "Frontend",
        [
            "src/main.ts",
            "src/settings.ts",
            "src/skills.ts",
            "src/menu.ts",
            "src/common.ts",
            "src/vite-env.d.ts",
            "src/theme.css",
            "src/main.css",
            "src/settings.css",
            "src/skills.css",
            "src/menu.css",
            "index.html",
            "settings.html",
            "skills.html",
            "menu.html",
        ],
    ),
    (
        "Tauri permissions and configuration",
        [
            "src-tauri/permissions/app.toml",
            "src-tauri/capabilities/main.json",
            "src-tauri/capabilities/menu.json",
            "src-tauri/capabilities/settings.json",
            "src-tauri/capabilities/skills.json",
            "src-tauri/tauri.conf.json",
            "src-tauri/Cargo.toml",
        ],
    ),
    (
        "Scripts and CI",
        [
            "scripts/check_command_acl.py",
            "scripts/gates.sh",
            "scripts/release/check_versions.py",
            "scripts/release/make_release_zip.py",
            ".github/workflows/ci.yml",
            ".github/workflows/release.yml",
            ".github/dependabot.yml",
        ],
    ),
    (
        "Build configuration",
        ["package.json", "tsconfig.json", "vite.config.ts"],
    ),
    (
        "Test fixtures",
        [
            "src-tauri/tests/fixtures/amount_ok.json",
            "src-tauri/tests/fixtures/amount_sparse.json",
            "src-tauri/tests/fixtures/cost_ok.json",
            "src-tauri/tests/fixtures/balance_ok.json",
            "src-tauri/tests/fixtures/gh-release.json",
        ],
    ),
]

LANG = {
    ".rs": "rust",
    ".ts": "ts",
    ".css": "css",
    ".html": "html",
    ".json": "json",
    ".toml": "toml",
    ".py": "python",
    ".sh": "bash",
    ".yml": "yaml",
    ".yaml": "yaml",
    ".md": "markdown",
}


def git(*args: str) -> str:
    try:
        return subprocess.run(
            ["git", *args],
            cwd=ROOT,
            capture_output=True,
            check=True,
            text=True,
            encoding="utf-8",
        ).stdout.strip()
    except (OSError, subprocess.CalledProcessError):
        return "unknown"


def fence_for(text: str) -> str:
    """A fence longer than any backtick run in the content, so nothing opens it."""
    longest = 0
    run = 0
    for ch in text:
        if ch == "`":
            run += 1
            longest = max(longest, run)
        else:
            run = 0
    return "`" * max(3, longest + 1)


HEADER = """# Quota Tray — review pack

Single-file snapshot of the reviewable surface, generated from the working tree
(including the uncommitted fixes described below). Every file follows verbatim in
its own fenced block; nothing is hand-edited.

- Repository: Windows-only Tauri 2 tray app (Rust backend + vanilla TypeScript
  frontend, no framework). Branch `{branch}`, HEAD `{head}`, {dirty} tracked files
  modified and {untracked} untracked file(s) in the working tree.
- Generated: {generated}.
- Read the four contract documents first (`AGENTS.md`, `PLAN.md`, `docs/SPEC.md`,
  `STATUS.md`). Where code and PLAN disagree, PLAN wins; where code and a
  documented trap in AGENTS disagree, the trap wins.

## How to review

- Falsification first: assume each area contains at least one real defect.
- Severity: **critical** = normal use is broken (data, crash, security, core
  feature); **high** = visible wrong behaviour on a realistic path, or a
  documented trap regressed; **medium** = narrower trigger or a real guardrail /
  robustness gap; **low** = cosmetic, docs, or only hand-edited/malformed input.
- Each finding: severity, title, `path:line`, evidence (<= 10 lines), why it is
  wrong (which contract or which real trigger path), impact, suggested fix. Merge
  one root cause into one finding; mark speculation as an assumption.
- Already fixed in this working tree (do not re-report, but check the fixes):
  {fixed}.
- Known and deliberately not fixed: {deferred}.
- The repository's own gates are green (`scripts/gates.sh`: 71 tests, clippy
  `-D warnings`, tsc, vite build, contrast, command-ACL, version carriers), so a
  finding here is something the gates cannot see.

## Contents

{contents}

---
"""


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--out",
        default=str(ROOT / "REVIEW-PACK.md"),
        help="output path (default: REVIEW-PACK.md at the repo root)",
    )
    args = parser.parse_args()

    missing = [
        rel
        for _, paths in SECTIONS
        for rel in paths
        if not (ROOT / rel).is_file()
    ]
    if missing:
        print("missing files:", ", ".join(missing), file=sys.stderr)
        return 1

    branch = git("branch", "--show-current") or "detached"
    head = git("rev-parse", "--short", "HEAD")
    dirty = len([l for l in git("diff", "--name-only").splitlines() if l.strip()])
    untracked = len(
        [l for l in git("ls-files", "--others", "--exclude-standard").splitlines() if l.strip()]
    )
    generated = dt.datetime.now().astimezone().strftime("%Y-%m-%d %H:%M %z")

    contents: list[str] = []
    body: list[str] = []
    for title, paths in SECTIONS:
        body.append(f"## {title}\n")
        for rel in paths:
            path = ROOT / rel
            text = path.read_text(encoding="utf-8")
            lines = text.count("\n") + (0 if text.endswith("\n") else 1)
            contents.append(f"- `{rel}` ({lines} lines)")
            lang = LANG.get(path.suffix, "text")
            fence = fence_for(text)
            body.append(f"### `{rel}` ({lines} lines)\n")
            body.append(f"{fence}{lang}\n{text.rstrip(chr(10))}\n{fence}\n")

    fixed = (
        "the Kimi usage index now shares one schema version (C1); recovery "
        "re-checks liveness before rebuilding and consumes its pending show; the "
        "self-update force path waits for the gate and reuses a fresh answer; "
        "release.yml runs the contrast and command-ACL gates; a half-configured "
        "environment reports `env`; the usage base is shape-checked before it is "
        "remembered and host-checked before use; `/models` is one attempt per "
        "process; both providers refill last-good only on a real failure; the "
        "wallet gate is read by value; the ACL script understands every "
        "capability shape; the CLI tag parser keeps the scoped form; the tray "
        "retry is bounded"
    )
    deferred = (
        "menu shadow room 24px vs the 26px the shadow needs; menu_height is not "
        "re-laid-out after the report; a failed settings parse resets auto_start "
        "and startup does not reconcile HKCU (AGENTS says not to); an unreadable "
        "release tag shares `check_failed` with a network failure; the 6 h cache "
        "uses `Instant` (does not advance across sleep); gitleaks does not pin "
        "`--all`; `apply_panel_size` re-applies every tick; one login pending/"
        "verifying micro-race"
    )

    header = HEADER.format(
        branch=branch,
        head=head,
        dirty=dirty,
        untracked=untracked,
        generated=generated,
        fixed=fixed,
        deferred=deferred,
        contents="\n".join(contents),
    )
    out = pathlib.Path(args.out)
    out.write_text(header + "\n" + "\n".join(body), encoding="utf-8", newline="\n")
    size = out.stat().st_size
    total_lines = sum(
        1 for _ in out.open(encoding="utf-8")
    )
    print(f"wrote {out} ({size / 1024:.0f} KB, {total_lines} lines)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
