#!/usr/bin/env python3
"""Check that every command a page calls is granted to that page's window.

The ACL denies an un-granted command as a *silent promise rejection* in the
webview: nothing fails to build, `--test-ui` still prints OK, and the user just
sees a control that does nothing. This script is the static half of the guard —
it reads the four permission sets, the four capabilities and the `invoke('…')`
calls in each page, and fails on any gap.

Run: PYTHONUTF8=1 python scripts/check_command_acl.py
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
PERMISSIONS = ROOT / "src-tauri" / "permissions" / "app.toml"
CAPABILITIES = ROOT / "src-tauri" / "capabilities"
PAGES = {
    "main": "src/main.ts",
    "settings": "src/settings.ts",
    "skills": "src/skills.ts",
    "menu": "src/menu.ts",
}
# Every page calls `initTheme()` from common.ts, which invokes this.
SHARED = ROOT / "src" / "common.ts"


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


def capability_permissions() -> dict[str, set[str]]:
    """window label -> permission identifiers, from capabilities/*.json."""
    grants: dict[str, set[str]] = {}
    for path in sorted(CAPABILITIES.glob("*.json")):
        cap = json.loads(path.read_text(encoding="utf-8"))
        for window in cap.get("windows", []):
            grants.setdefault(window, set()).update(cap.get("permissions", []))
    return grants


def invoked(paths: list[pathlib.Path]) -> set[str]:
    names: set[str] = set()
    for path in paths:
        text = path.read_text(encoding="utf-8")
        names.update(re.findall(r"invoke(?:<[^>]*>)?\('([a-z_]+)'", text))
    return names


def main() -> int:
    sets = permission_commands()
    grants = capability_permissions()
    problems: list[str] = []

    for window, page in PAGES.items():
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
