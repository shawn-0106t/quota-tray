#!/usr/bin/env python3
"""Check that every command a page calls is granted to that page's window.

The ACL denies an un-granted command as a *silent promise rejection* in the
webview: nothing fails to build, `--test-ui` still prints OK, and the user just
sees a control that does nothing. This script is the static half of the guard —
it reads the permission sets, every capability (in every shape Tauri accepts),
and the `invoke('…')` calls in each page, and fails on any gap.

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
}
# Every page calls `initTheme()` from common.ts, which invokes this.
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


def invoked(paths: list[pathlib.Path]) -> set[str]:
    names: set[str] = set()
    for path in paths:
        text = path.read_text(encoding="utf-8")
        names.update(re.findall(r"invoke(?:<[^>]*>)?\('([a-z_]+)'", text))
    return names


def main() -> int:
    sets = permission_commands()
    problems: list[str] = []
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
        used = invoked([ROOT / page, SHARED])
        for command in sorted(used - allowed):
            problems.append(f"{window}: calls `{command}` but it is not granted")
        unused = sorted(allowed - used)
        if unused:
            print(f"note {window}: granted but unused here: {', '.join(unused)}")

    for problem in problems:
        print(f"FAIL {problem}")
    if problems:
        return 1
    print("OK: every invoke() in each page is granted to its window")
    return 0


if __name__ == "__main__":
    sys.exit(main())
