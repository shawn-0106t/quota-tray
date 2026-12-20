#!/usr/bin/env python3
"""Documentation drift gate.

The repository treats PLAN/AGENTS/HANDOFF as contracts, and the cheapest way to
lose that value is a hand-maintained fact that quietly goes stale. This script
fails on the patterns that have already bitten:

  1. a 40-char git SHA in the docs (a pointer that is wrong the next commit);
  2. a release claim that disagrees with the build (CHANGELOG's newest dated
     section, or HANDOFF's "最新发布", naming a different version);
  3. HANDOFF.md growing past its snapshot budget (history belongs in
     docs/HANDOFF-archive.md, not in the handoff file);
  4. a relative link to a `.md` file that no longer exists;
  5. a cross-language constant one side moved without the other
     (`SHADOW_ROOM` vs `PANEL_MARGIN`, the DeepSeek "not configured" wire codes);
  6. a test count quoted in HANDOFF/AGENTS that no longer matches cargo.

A forward-looking `v2.0.0` in a plan is legitimate, so this does not reject
version strings by magnitude; it compares the two places that claim what is
released today.

It also pins every Rust test count quoted in HANDOFF.md and AGENTS.md to
`cargo test --lib -- --list`; the count belongs in exactly those two documents,
and a second copy that drifts is a failure, not a footnote.

Run it from the repository root (gates.sh does):

    python scripts/check_docs.py

Exit code 0 = no drift. `--no-test-count` skips the cargo probe (documentation
edits on a machine without the Rust toolchain).
"""

import argparse
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Documents that carry current-state claims. CHANGELOG is a historical record
# (old SHAs and versions are legitimate there), so it is deliberately absent.
DOCS = ["HANDOFF.md", "AGENTS.md", "PLAN.md", "README.md", "CONTRIBUTING.md"]

# HANDOFF is a handoff snapshot, not an archive. The v1.0.5 block was moved to
# docs/HANDOFF-archive.md when it crossed this line once before.
HANDOFF_MAX_LINES = 170

SHA40 = re.compile(r"\b[0-9a-fA-F]{40}\b")
# CHANGELOG: the newest dated section (skip `## [Unreleased]`).
CHANGELOG_HEADING = re.compile(r"^## \[(\d+\.\d+\.\d+)\]", re.MULTILINE)
# HANDOFF: "最新发布 **v1.0.8**（…）".
HANDOFF_RELEASE = re.compile(r"最新发布 \*\*v(\d+\.\d+\.\d+)\*\*")
MD_LINK = re.compile(r"\]\(([^)\s]+)\)")
# Every quoted count: HANDOFF writes both "`cargo test` **N**" and
# "`cargo test --locked`：**N passed / 0 failed**", AGENTS writes "N tests".
# All of them must agree with the probe; matching only the first copy is how a
# second one drifted once already.
HANDOFF_COUNT = re.compile(r"`cargo test[^`]*`[^\d\n]{0,30}(\d+)")
AGENTS_COUNT = re.compile(r"\b(\d+) tests\b")
# Cross-language constants: one Python gate instead of a test that only
# restates its own constant.
SHADOW_ROOM_TS = re.compile(r"export const SHADOW_ROOM\s*=\s*(\d+)")
PANEL_MARGIN_RS = re.compile(r"PANEL_MARGIN\s*:\s*f64\s*=\s*([0-9.]+)")
WIRE_CODE_RS = re.compile(r'pub\(crate\) const (NO_API_KEY|NO_USER_TOKEN): &str = "([^"]+)"')
# The archive is history: its old versions and SHAs are legitimate, so it is
# only checked for links (the file most likely to keep a stale path).
LINK_DOCS = DOCS + ["docs/HANDOFF-archive.md"]


def read(name: str) -> str:
    try:
        return (ROOT / name).read_text(encoding="utf-8")
    except OSError as error:
        raise SystemExit(f"cannot read {name}: {error}")


def check_no_sha(errors: list[str]) -> None:
    for name in DOCS:
        for match in SHA40.finditer(read(name)):
            errors.append(
                f"{name}: 40-char git SHA '{match.group()[:8]}...' — "
                "point at `git log --oneline -1` instead of a value that dies on the next commit"
            )


def check_release_claims(errors: list[str]) -> None:
    current = json.loads(read("package.json"))["version"]
    changelog = CHANGELOG_HEADING.search(read("CHANGELOG.md"))
    if changelog is None:
        errors.append("CHANGELOG.md: no dated '## [x.y.z]' section found")
    elif changelog.group(1) != current:
        errors.append(
            f"CHANGELOG.md: newest dated section is {changelog.group(1)}, "
            f"the build is {current} — finalize the section before tagging"
        )
    released = HANDOFF_RELEASE.search(read("HANDOFF.md"))
    if released is None:
        errors.append('HANDOFF.md: no "最新发布 **vX.Y.Z**" line found')
    elif released.group(1) != current:
        errors.append(
            f"HANDOFF.md: says the latest release is {released.group(1)}, "
            f"the build is {current}"
        )


def check_status_length(errors: list[str]) -> None:
    lines = read("HANDOFF.md").splitlines()
    if len(lines) > HANDOFF_MAX_LINES:
        errors.append(
            f"HANDOFF.md: {len(lines)} lines (limit {HANDOFF_MAX_LINES}); move finished history "
            "to docs/HANDOFF-archive.md"
        )


def check_links(errors: list[str]) -> None:
    # The split docs (docs/traps/, docs/history/, docs/adr/, ...) must not drift
    # out of the link gate just because they are new. Check every Markdown file
    # under docs/ in addition to the fixed entry points; archived files are fine
    # as long as their relative links still resolve.
    names = list(LINK_DOCS) + sorted(
        {path.relative_to(ROOT).as_posix() for path in (ROOT / "docs").rglob("*.md")}
    )
    for name in names:
        base = (ROOT / name).parent
        for match in MD_LINK.finditer(read(name)):
            target = match.group(1)
            if target.startswith(("http://", "https://", "#", "mailto:")):
                continue
            target = target.split("#", 1)[0].split("?", 1)[0]
            if not target.endswith(".md"):
                continue
            if not (base / target).is_file():
                errors.append(f"{name}: relative link target does not exist: {target}")


def check_shadow_room(errors: list[str]) -> None:
    """`SHADOW_ROOM` must be twice `PANEL_MARGIN`: the card shadow is clipped by
    the window edge when either side moves alone (PLAN §3.2 / §4). Both sides are
    plain text, so the cross-check belongs here rather than in a test that only
    restates the TypeScript constant."""
    ts = SHADOW_ROOM_TS.search(read("src/format.ts"))
    rs = PANEL_MARGIN_RS.search(read("src-tauri/src/panel.rs"))
    if ts is None:
        errors.append("src/format.ts: no `export const SHADOW_ROOM = <n>` found")
        return
    if rs is None:
        errors.append("src-tauri/src/panel.rs: no `PANEL_MARGIN: f64 = <n>` found")
        return
    shadow = int(ts.group(1))
    margin = float(rs.group(1))
    if shadow != round(margin * 2):
        errors.append(
            f"SHADOW_ROOM is {shadow} but PANEL_MARGIN {margin} implies {round(margin * 2)} "
            "— the card shadow no longer fits its margin (PLAN §3.2 / §4)"
        )


def check_wire_codes(errors: list[str]) -> None:
    """The DeepSeek "not configured" wire codes are matched by `src/main.ts`.
    A rename on one side silently reclassifies the state as a failure and starts
    the 30 s retry loop, so the two copies are checked together."""
    rust = read("src-tauri/src/deepseek/mod.rs")
    frontend = read("src/main.ts")
    found = dict(WIRE_CODE_RS.findall(rust))
    for name in ("NO_API_KEY", "NO_USER_TOKEN"):
        if name not in found:
            errors.append(f"src-tauri/src/deepseek/mod.rs: missing {name} constant")
            continue
        value = found[name]
        # An assignment, not a mention: the frontend has a `const NO_API_KEY =
        # 'no-api-key'` line, and a string sitting in a comment must not satisfy
        # this cross-language pin.
        assignment = re.search(
            rf"const\s+{name}\s*(?::[^=]+)?=\s*['\"]{re.escape(value)}['\"]", frontend
        )
        if assignment is None:
            errors.append(
                f"src/main.ts: no `const {name} = {value!r}`; the frontend would "
                "stop treating it as a configuration state"
            )
        # The constant has to be *used*, and the literal has to live only in its
        # definition: a comment or a second bare `case 'no-user-token':` would
        # let a rename pass this gate while the two branches disagree.
        used = re.search(rf"(?:===|!==|==|!=)\s*{name}\b|case\s+{name}\s*:", frontend)
        if used is None:
            errors.append(f"src/main.ts: {name} is never compared against")
        literals = len(re.findall(rf"['\"]{re.escape(value)}['\"]", frontend))
        if literals != 1:
            errors.append(
                f"src/main.ts: the literal {value!r} appears {literals} time(s); "
                "only the constant definition may carry it"
            )


def check_unreleased(errors: list[str]) -> None:
    """release.yml refuses to compose notes while `[Unreleased]` has entries.
    This is the same rule for a local pre-tag run (`--release`); it is not part
    of the default gate, because an in-progress tree is supposed to have them."""
    inside = False
    for line in read("CHANGELOG.md").splitlines():
        if line.startswith("## ["):
            if inside:
                break
            inside = line.startswith("## [Unreleased]")
            continue
        if inside and line.strip():
            errors.append(
                "CHANGELOG.md: [Unreleased] still has entries; fold them into the "
                "release section before tagging (release.yml also refuses)"
            )
            return


def cargo_test_count() -> tuple[int | None, str]:
    """The library suite's count, plus the reason when the probe could not run."""
    try:
        proc = subprocess.run(
            ["cargo", "test", "--lib", "--locked", "--", "--list"],
            cwd=ROOT / "src-tauri",
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=600,
        )
    except FileNotFoundError:
        return None, "cargo is not installed"
    except subprocess.TimeoutExpired:
        return None, "cargo test --list timed out"
    except OSError as error:
        return None, f"cargo probe could not start: {error}"
    if proc.returncode != 0:
        return None, f"cargo test --list exited {proc.returncode}"
    match = re.search(r"(\d+) tests?, 0 benchmarks", proc.stdout)
    if not match:
        return None, "cargo output had no test count"
    return int(match.group(1)), ""


def check_test_count(errors: list[str]) -> None:
    actual, reason = cargo_test_count()
    if actual is None:
        # Only a missing toolchain may skip: a timeout, a compile error or an
        # unparseable output is a broken gate, not "no cargo".
        if reason == "cargo is not installed":
            print("skip: cargo is not installed, test-count check not performed")
            return
        errors.append(f"test-count probe failed: {reason}")
        return
    handoff = list(HANDOFF_COUNT.finditer(read("HANDOFF.md")))
    if not handoff:
        errors.append("HANDOFF.md: no parseable `cargo test` count")
    for match in handoff:
        if int(match.group(1)) != actual:
            errors.append(
                f"HANDOFF.md: quotes {match.group(1)} Rust tests, cargo reports {actual} "
                f"(offset {match.start()})"
            )
    agents = list(AGENTS_COUNT.finditer(read("AGENTS.md")))
    if not agents:
        errors.append("AGENTS.md: no parseable `N tests` count")
    for match in agents:
        if int(match.group(1)) != actual:
            errors.append(
                f"AGENTS.md: says {match.group(1)} tests, cargo reports {actual} "
                f"(offset {match.start()})"
            )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--no-test-count",
        action="store_true",
        help="skip the cargo test --list probe (no Rust toolchain needed)",
    )
    parser.add_argument(
        "--release",
        action="store_true",
        help="also require CHANGELOG [Unreleased] to be empty (pre-tag check)",
    )
    args = parser.parse_args()

    errors: list[str] = []
    check_no_sha(errors)
    check_release_claims(errors)
    check_status_length(errors)
    check_links(errors)
    check_shadow_room(errors)
    check_wire_codes(errors)
    if args.release:
        check_unreleased(errors)
    if not args.no_test_count:
        check_test_count(errors)

    if errors:
        print("FAIL: documentation drift detected")
        for error in errors:
            print(f"  - {error}")
        return 1

    print("OK: docs are consistent (no stale SHA, release claims match, links resolve)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
