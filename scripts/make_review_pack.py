#!/usr/bin/env python3
"""Package the reviewable surface into one markdown file for an external reviewer.

The output is a single self-contained document: a one-page header (baseline,
rules, what is already fixed), an optional "Review target" section (the commits,
stat and diff between a base revision and HEAD), followed by every reviewable
file verbatim in a fenced block. It is generated, never hand-edited, and
gitignored — the reviewer uploads it; the repository does not track it.

Excluded on purpose: lockfiles, vendored/generated trees (`node_modules`,
`dist`, `src-tauri/target`, `src-tauri/gen`), screenshots and the frozen design
demos. They are not reviewable line by line and would multiply the size.

Generation refuses to write the pack when a tracked source, test, script or
config file under the primary review roots is missing from `SECTIONS`: an
omitted file would otherwise read as nonexistent to a pack-only reviewer.

Run: PYTHONUTF8=1 python scripts/make_review_pack.py [--out PATH]
                                                   [--diff-from REV]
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
        [
            "AGENTS.md",
            "PLAN.md",
            "docs/SPEC.md",
            "HANDOFF.md",
            "SECURITY.md",
            "NOTICE",
            "docs/README.md",
        ],
    ),
    (
        "Behavioural traps",
        [
            "docs/traps/README.md",
            "docs/traps/credentials-login.md",
            "docs/traps/deepseek-data.md",
            "docs/traps/kimi-quota.md",
            "docs/traps/runtime-storage.md",
            "docs/traps/updates.md",
            "docs/traps/window-ui.md",
        ],
    ),
    ("Release history", ["CHANGELOG.md"]),
    (
        "Rust backend",
        [
            "src-tauri/build.rs",
            "src-tauri/src/main.rs",
            "src-tauri/src/lib.rs",
            "src-tauri/src/cleanup.rs",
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
            "src/cleanup.ts",
            "src/common.ts",
            "src/format.ts",
            "src/view.ts",
            "src/cleanup-view.ts",
            "src/vite-env.d.ts",
            "src/theme.css",
            "src/main.css",
            "src/settings.css",
            "src/skills.css",
            "src/menu.css",
            "src/cleanup.css",
            "index.html",
            "settings.html",
            "skills.html",
            "menu.html",
            "cleanup.html",
        ],
    ),
    (
        "Frontend tests",
        [
            "tests/frontend/run.ts",
            "tests/frontend/format.test.ts",
            "tests/frontend/login-hook.test.ts",
            "tests/frontend/view.test.ts",
            "tests/frontend/quota-layout.test.ts",
            "tests/frontend/cleanup-view.test.ts",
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
            "src-tauri/capabilities/cleanup.json",
            "src-tauri/tauri.conf.json",
            "src-tauri/Cargo.toml",
        ],
    ),
    (
        "Scripts and CI",
        [
            "scripts/check_command_acl.py",
            "scripts/check_docs.py",
            "scripts/gates.sh",
            "scripts/make_review_pack.py",
            "scripts/runtime_smoke.py",
            "scripts/release/check_versions.py",
            "scripts/release/make_release_zip.py",
            ".github/workflows/ci.yml",
            ".github/workflows/codeql.yml",
            ".github/workflows/release.yml",
            ".github/dependabot.yml",
        ],
    ),
    (
        "Build configuration",
        [
            "package.json",
            "tsconfig.json",
            "tsconfig.test.json",
            "tsconfig.node.json",
            "vite.config.ts",
        ],
    ),
    (
        "Test fixtures",
        [
            "src-tauri/tests/fixtures/amount_ok.json",
            "src-tauri/tests/fixtures/amount_sparse.json",
            "src-tauri/tests/fixtures/amount_today.json",
            "src-tauri/tests/fixtures/cost_ok.json",
            "src-tauri/tests/fixtures/cost_today.json",
            "src-tauri/tests/fixtures/balance_ok.json",
            "src-tauri/tests/fixtures/gh-release.json",
            "src-tauri/tests/fixtures/kimi_usages_managed_mixed.json",
        ],
    ),
]

# Tracked files under these roots / listed here are the pack's review surface.
# `uncovered_tracked_files` refuses to write a pack when SECTIONS misses one:
# an omitted file reads as "not in the repository" to a pack-only reviewer.
COVERED_ROOTS = (
    "src-tauri/src/",
    "src-tauri/capabilities/",
    "src-tauri/permissions/",
    "src-tauri/tests/fixtures/",
    "src/",
    "tests/frontend/",
    "scripts/",
    "docs/traps/",
    ".github/workflows/",
)
COVERED_FILES = (
    "src-tauri/build.rs",
    "src-tauri/Cargo.toml",
    "src-tauri/tauri.conf.json",
    "package.json",
    "tsconfig.json",
    "tsconfig.test.json",
    "tsconfig.node.json",
    "vite.config.ts",
    ".github/dependabot.yml",
    "index.html",
    "settings.html",
    "skills.html",
    "menu.html",
    "cleanup.html",
)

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


def uncovered_tracked_files() -> list[str]:
    """Tracked review-surface files that SECTIONS does not list."""
    listing = git("ls-files")
    if listing == "unknown":
        return []
    listed = {rel for _, paths in SECTIONS for rel in paths}
    uncovered: list[str] = []
    for rel in (line.strip() for line in listing.splitlines()):
        if not rel:
            continue
        covered = rel in COVERED_FILES or rel.startswith(COVERED_ROOTS)
        if covered and rel not in listed:
            uncovered.append(rel)
    return uncovered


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


def review_target(rev: str) -> str:
    """The change under review: its commits, stat and full diff."""
    log = git("log", "--format=- %h %s%n%n%b", f"{rev}..HEAD")
    stat = git("diff", "--stat", f"{rev}..HEAD")
    diff = git("diff", f"{rev}..HEAD")
    if diff == "unknown":
        raise SystemExit(f"cannot diff {rev}..HEAD - is {rev} a revision here?")
    log_fence = fence_for(log)
    diff_fence = fence_for(diff)
    parts = [
        "## Review target\n",
        f"This pack was generated to review `{rev}..HEAD`. The commits, the "
        "stat and the full diff follow; the files under Contents are already "
        "the tree at HEAD, so the change is applied there.\n",
        "### Commits\n",
        f"{log_fence}text\n{log or '(no commits)'}\n{log_fence}\n",
        "### `git diff --stat`\n",
        f"```text\n{stat or '(empty)'}\n```\n",
        "### Diff\n",
        f"{diff_fence}diff\n{diff}\n{diff_fence}\n",
    ]
    return "\n".join(parts) + "\n"


HEADER = """# Quota Tray — review pack

Single-file snapshot of the reviewable surface, generated from the working tree.
Every file follows verbatim in its own fenced block; nothing is hand-edited.

- Repository: Windows-only Tauri 2 tray app (Rust backend + vanilla TypeScript
  frontend, no framework). Branch `{branch}`, HEAD `{head}`, {dirty} tracked
  file(s) modified and {untracked} untracked file(s) in the working tree.
- Generated: {generated}.
- Read the contract documents first (`AGENTS.md`, `PLAN.md`, `docs/SPEC.md`,
  `HANDOFF.md`, `SECURITY.md`, `NOTICE`). Where code and PLAN disagree, PLAN wins;
  where code and a documented trap in AGENTS disagree, the trap wins.

## How to review

- Falsification first: assume each area contains at least one real defect.
- Severity: **critical** = normal use is broken (data, crash, security, core
  feature); **high** = visible wrong behaviour on a realistic path, or a
  documented trap regressed; **medium** = narrower trigger or a real guardrail /
  robustness gap; **low** = cosmetic, docs, or only hand-edited/malformed input.
- Each finding: severity, title, `path:line`, evidence (<= 10 lines), why it is
  wrong (which contract or which real trigger path), impact, suggested fix. Merge
  one root cause into one finding; mark speculation as an assumption.
- Fixed before this review target (do not re-report, but check it still holds):
  {fixed}.
- Known and deliberately not fixed: {deferred}.
- The project's gates are `scripts/gates.sh` (version carriers, tsc, vite build,
  contrast, command-ACL, `cargo fmt --check`, clippy `-D warnings`, tests) plus
  CI. A finding is most useful when it is something those cannot see.

{target}## Contents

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
    parser.add_argument(
        "--diff-from",
        default="",
        metavar="REV",
        help="embed the commits, stat and diff of REV..HEAD as the review target",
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
    uncovered = uncovered_tracked_files()
    if uncovered:
        print(
            "SECTIONS misses tracked reviewable file(s): " + ", ".join(uncovered),
            file=sys.stderr,
        )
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
        "the fixes from earlier rounds are recorded in `CHANGELOG.md` (including "
        "the `[Unreleased]` section) and `HANDOFF.md`; read those two before "
        "reporting a fixed-sounding topic as new"
    )
    deferred = (
        "menu shadow room 24px vs the 26px the shadow needs; menu_height is not "
        "re-laid-out after the report; a failed settings parse resets auto_start "
        "and startup does not reconcile HKCU (AGENTS says not to); an unreadable "
        "release tag shares `check_failed` with a network failure; the 6 h cache "
        "uses `Instant` (does not advance across sleep); gitleaks does not pin "
        "`--all`; `apply_panel_size` re-applies every tick; one login pending/"
        "verifying micro-race; the DeepSeek cache gate proves an account exists, "
        "not that it is the same one (an account switch keeps the in-flight "
        "payload until the refresh those paths wait for overwrites it); "
        "`save_cache`'s `credentials::load()` wiring has no injection point, so "
        "the gate and the writer are tested and the one-line composition is not; "
        "a hard kill can leave a per-process `.tmp` that nothing sweeps except "
        "`clear_cache` for its own file"
    )

    header = HEADER.format(
        branch=branch,
        head=head,
        dirty=dirty,
        untracked=untracked,
        generated=generated,
        fixed=fixed,
        deferred=deferred,
        target=review_target(args.diff_from) if args.diff_from else "",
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
