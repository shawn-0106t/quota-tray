#!/usr/bin/env python3
"""Check that every command a page calls is granted to that page's window.

The ACL denies an un-granted command as a *silent promise rejection* in the
webview: nothing fails to build, `--test-ui` still prints OK, and the user just
sees a control that does nothing. This script is the static half of the guard —
it reads the permission sets, every capability (in every shape Tauri accepts),
and the `invoke('…')` calls in each page, and fails on any gap in either
direction — a call without a grant, and a grant the page never calls.

It also enforces the two security invariants that must never regress:
  * the sign-in window (`login`) carries no IPC surface at all;
  * no capability declares a `remote` origin.

Capability documents are flattened first: a single object, an array of objects,
and `{"capabilities": [...]}` are all legal, and `app.security.capabilities` in
`tauri.conf.json` may inline one. Window patterns are globs and are expanded
against the known labels (`windows` *and* `webviews`), so a pattern that matches
nothing is a failure rather than a silent pass.

It does not see `@tauri-apps/api/{window,webview,app}` wrapper calls
(`getCurrentWindow().isVisible()` is one), so a new wrapper call still needs the
matching `core:*` grant checked by hand or by Tauri's own build-time validation.

The `invoke(...)` reader is a small parser rather than a regex, so nested generic
arguments (`invoke<Array<X>>('cmd')`) are seen, and a call it cannot reduce to a
string literal fails the gate instead of disappearing from the scan.

Run: PYTHONUTF8=1 python scripts/check_command_acl.py
"""
import fnmatch
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
PERMISSIONS = ROOT / "src-tauri" / "permissions" / "app.toml"
CAPABILITIES = ROOT / "src-tauri" / "capabilities"
TAURI_CONF = ROOT / "src-tauri" / "tauri.conf.json"
PAGES = {
    "main": "src/main.ts",
    "settings": "src/settings.ts",
    "skills": "src/skills.ts",
    "menu": "src/menu.ts",
    "cleanup": "src/cleanup.ts",
}
# The four app pages call `initTheme()` from common.ts, which invokes this.
# The cleanup helper page does not import common.ts (it runs in a separate
# helper process with its own command set), so SHARED only counts for pages
# that actually import it — see the `uses_shared` check in main().
SHARED = ROOT / "src" / "common.ts"
# Labels a capability may name. `login` is here so the check can *reject* it: the
# sign-in window loads third-party content and must stay IPC-free.
KNOWN_LABELS = set(PAGES) | {"login"}


def permission_commands() -> dict[str, set[str]]:
    """identifier -> allowed commands, from the [[permission]] blocks."""
    text = PERMISSIONS.read_text(encoding="utf-8")
    sets: dict[str, set[str]] = {}
    for block in text.split("[[permission]]")[1:]:
        identifier = re.search(r'identifier\s*=\s*"([^"]+)"', block)
        allow = re.search(r"commands\.allow\s*=\s*\[(.*?)\]", block, re.S)
        if not identifier or not allow:
            continue
        sets[identifier.group(1)] = set(re.findall(r'"([^"]+)"', allow.group(1)))
    return sets


def capability_elements(problems: list[str]) -> list[tuple[str, dict]]:
    """(source, capability) for every document shape Tauri accepts."""
    elements: list[tuple[str, dict]] = []
    for path in sorted(CAPABILITIES.glob("*.json")):
        raw = json.loads(path.read_text(encoding="utf-8"))
        if isinstance(raw, list):
            batch = raw
        elif isinstance(raw, dict) and "capabilities" in raw:
            batch = raw["capabilities"]
        elif isinstance(raw, dict):
            batch = [raw]
        else:
            problems.append(f"{path.name}: unsupported capability document shape")
            continue
        for element in batch:
            if not isinstance(element, dict):
                problems.append(f"{path.name}: capability element is not an object")
                continue
            elements.append((path.name, element))
    # Inline capabilities are legal in tauri.conf.json; strings there reference
    # the files already globbed above.
    conf = json.loads(TAURI_CONF.read_text(encoding="utf-8"))
    inline = conf.get("app", {}).get("security", {}).get("capabilities") or []
    for element in inline:
        if isinstance(element, dict):
            elements.append(("tauri.conf.json", element))
    return elements


def capability_permissions(
    elements: list[tuple[str, dict]], problems: list[str]
) -> dict[str, set[str]]:
    """window label -> permission identifiers, patterns expanded first."""
    grants: dict[str, set[str]] = {}
    for source, element in elements:
        if element.get("remote"):
            problems.append(f"{source}: `remote` capability is forbidden")
        patterns = list(element.get("windows", [])) + list(element.get("webviews", []))
        if not patterns:
            problems.append(f"{source}: capability names no window or webview")
            continue
        for pattern in patterns:
            matched = {
                label for label in KNOWN_LABELS if fnmatch.fnmatchcase(label, pattern)
            }
            if not matched:
                # A glob that matches nothing would let a renamed label (or a
                # typo) pass silently, which is the failure mode this file exists
                # to catch.
                problems.append(f"{source}: pattern {pattern!r} matches no known window")
                continue
            for label in matched:
                grants.setdefault(label, set()).update(element.get("permissions", []))
    return grants


INVOKE = re.compile(r"\binvoke\b")


def invoked(paths: list[pathlib.Path], problems: list[str]) -> set[str]:
    names: set[str] = set()
    for path in paths:
        text = path.read_text(encoding="utf-8")
        found, unreadable = parse_invokes(text)
        names.update(found)
        problems.extend(f"{path.name}: {line}" for line in unreadable)
    return names


def parse_invokes(text: str) -> tuple[set[str], list[str]]:
    """Every `invoke('literal')` in `text`, nested generic arguments included.

    The old `invoke(?:<[^>]*>)?\\('name'` regex stopped at the first `>` of a
    generic argument — `invoke<Array<X>>('cmd')` never matched — so a call it
    could not parse simply vanished from the scan and this gate stayed green
    (REVIEW-REPORT L8). A call that cannot be reduced to a literal is a problem
    now, not a silent miss.
    """
    names: set[str] = set()
    problems: list[str] = []
    for match in INVOKE.finditer(text):
        start = _skip_space(text, match.end())
        if text[start : start + 1] not in ("<", "("):
            # The import binding (`import { invoke }`) or a plain identifier.
            continue
        name = _command_of_call(text, start)
        if name is None:
            problems.append(f"cannot read the invoke() call at character {match.start()}")
            continue
        names.add(name)
    return names, problems


def _skip_space(text: str, index: int) -> int:
    while index < len(text) and text[index].isspace():
        index += 1
    return index


def _command_of_call(text: str, start: int) -> str | None:
    """The command of a call whose `(` is at `start`, given the `('name'` form."""
    index = start
    if text[index] == "<":
        after = _skip_angle_group(text, index)
        if after is None:
            return None
        index = _skip_space(text, after)
    if text[index : index + 1] != "(":
        return None
    index = _skip_space(text, index + 1)
    quote = text[index : index + 1]
    if quote not in ("'", '"'):
        return None
    end = text.find(quote, index + 1)
    if end < 0:
        return None
    return text[index + 1 : end] or None


def _skip_angle_group(text: str, start: int) -> int | None:
    """Index just past the `>` that closes the `<` at `start`, nesting included."""
    depth = 0
    index = start
    while index < len(text):
        char = text[index]
        if char in "'\"":
            # A string constant inside a type argument: its `>` must not count.
            end = text.find(char, index + 1)
            if end < 0:
                return None
            index = end + 1
            continue
        if char == "<":
            depth += 1
        elif char == ">":
            # `=>` in a function type closes nothing.
            if text[index - 1 : index] == "=":
                index += 1
                continue
            depth -= 1
            if depth == 0:
                return index + 1
        index += 1
    return None


def selftest() -> list[str]:
    """The parser's own cases, run on every pass of this gate.

    There is no Python test runner in this repository, and a parser that silently
    misses calls is exactly the false green the script exists to prevent, so the
    cases ride in the gate itself (REVIEW-REPORT L8).
    """
    cases: list[tuple[str, set[str], int]] = [
        ("invoke('open_console')", {"open_console"}, 0),
        ("invoke<AppStateDto>('get_state')", {"get_state"}, 0),
        ("invoke<Array<X>>('nested')", {"nested"}, 0),
        ("invoke<Map<string, Array<X>>>('deeper')", {"deeper"}, 0),
        ("invoke<KimiUsage | null>('get_kimi_usage')", {"get_kimi_usage"}, 0),
        ("invoke<<T>(x: T) => T>('identity')", {"identity"}, 0),
        ("invoke('a'); invoke<B<C>>('b')", {"a", "b"}, 0),
        ("import { invoke } from '@tauri-apps/api/core';", set(), 0),
        ("invoke(command)", set(), 1),
        ("invoke<Unclosed('x')", set(), 1),
    ]
    problems: list[str] = []
    for source, expected, expected_problems in cases:
        seen, unreadable = parse_invokes(source)
        if seen != expected or len(unreadable) != expected_problems:
            problems.append(
                f"selftest: {source!r} -> {sorted(seen)}, {len(unreadable)} problem(s)"
            )
    return problems


def main() -> int:
    sets = permission_commands()
    problems: list[str] = selftest()
    elements = capability_elements(problems)
    grants = capability_permissions(elements, problems)

    # A capability naming a window this script does not know is a hole in the
    # model, not a page to skip: `login` loads third-party content and must never
    # carry an app command (AGENTS: no IPC surface for the sign-in window).
    for window in sorted(set(grants) - set(PAGES)):
        problems.append(
            f"{window}: capability for a window outside PAGES (the sign-in window must stay IPC-free)"
        )

    for window, page in PAGES.items():
        page_text = (ROOT / page).read_text(encoding="utf-8")
        # The call scan below only sees `invoke('literal')`. An aliased import
        # would hide every call in that page (or the shared helper) from this
        # gate, so refuse it explicitly instead of reporting a false "all
        # granted".
        for path in (ROOT / page, SHARED):
            if re.search(r"\binvoke\s+as\s+\w+", path.read_text(encoding="utf-8")):
                problems.append(
                    f"{window}: aliased `invoke` import in {path.name} is not statically checkable"
                )
        owned = {p for p in grants.get(window, set()) if not p.startswith("core:")}
        if not owned:
            problems.append(f"{window}: no app permission granted (capability missing?)")
            continue
        missing_sets = owned - sets.keys()
        if missing_sets:
            problems.append(f"{window}: capability names unknown permission(s) {sorted(missing_sets)}")
            continue
        allowed = set().union(*(sets[name] for name in owned))
        uses_shared = re.search(r"from\s+['\"]\./common['\"]", page_text) is not None
        used = invoked([ROOT / page] + ([SHARED] if uses_shared else []), problems)
        for command in sorted(used - allowed):
            problems.append(f"{window}: calls `{command}` but it is not granted")
        # Least privilege is an invariant here, not a style choice: a grant the
        # page never uses is a command surface waiting for one careless edit.
        # Fail both directions of the gap.
        unused = sorted(allowed - used)
        if unused:
            problems.append(
                f"{window}: grants command(s) it never calls: {', '.join(unused)}"
            )

    for problem in problems:
        print(f"FAIL {problem}")
    if problems:
        return 1
    print("OK: every invoke() in each page is granted to its window, and no window is granted an unused command")
    return 0


if __name__ == "__main__":
    sys.exit(main())
