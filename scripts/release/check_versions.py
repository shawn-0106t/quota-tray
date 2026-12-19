#!/usr/bin/env python3
"""Assert that every version carrier in this repository agrees, and that the
Tauri Rust/JavaScript stacks stay on the same major.minor line.

A release is one version written in five places, and only `tauri.conf.json` is
read by the build:

    package.json                 npm package version
    package-lock.json            ... and both of its own fields (root entry)
    src-tauri/tauri.conf.json    the canonical one: the exe's file properties,
                                 the asset names and make_release_zip.py all
                                 read this
    src-tauri/Cargo.toml         the crate version
    src-tauri/Cargo.lock         follows Cargo.toml, but is committed

Tauri additionally requires the Rust `tauri` crate and the JavaScript packages
`@tauri-apps/api` and `@tauri-apps/cli` to share one major.minor line. CI and
`gates.sh` do not run `npx tauri build`, so without this check a green
dependency PR can still leave a tag-triggered release unable to build.

The 1.0.1 bump left `package-lock.json` stale until a review caught it: `npm ci`
does not care, the build does not read it, and only the source zip kept the
discrepancy. Run with `--tag vX.Y.Z` (the release workflow does) to also assert
the pushed tag equals the carriers.

Needs Python 3.11+ for `tomllib` (the runners and this machine have it).
Exit code is 1 on any mismatch, 0 otherwise.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
import tomllib
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
TAG_RE = re.compile(r"^v\d+\.\d+\.\d+$")


def text(rel: str) -> str:
    return (ROOT / rel).read_text(encoding="utf-8")


def cargo_toml_version(rel: str) -> str | None:
    # `version.workspace = true` (and the like) parses to no string here and
    # reports the file as missing the key rather than guessing from a
    # dependency's own `version =` line.
    package = tomllib.loads(text(rel)).get("package", {})
    version = package.get("version")
    return version if isinstance(version, str) else None


def cargo_lock_version(rel: str) -> str | None:
    for package in tomllib.loads(text(rel)).get("package", []):
        if package.get("name") == "quota-tray":
            version = package.get("version")
            return version if isinstance(version, str) else None
    return None


def major_minor(version: str | None) -> str | None:
    """Return a comparable major.minor string, or None for a malformed value."""
    if not isinstance(version, str):
        return None
    parts = version.strip().split(".")
    if len(parts) < 2 or not all(part.isdigit() for part in parts[:2]):
        return None
    return f"{int(parts[0])}.{int(parts[1])}"


def tauri_js_versions() -> dict[str, str | None]:
    lock = json.loads(text("package-lock.json"))
    packages = lock.get("packages")
    if not isinstance(packages, dict):
        return {"@tauri-apps/api": None, "@tauri-apps/cli": None}
    versions: dict[str, str | None] = {}
    for name in ("@tauri-apps/api", "@tauri-apps/cli"):
        entry = packages.get(f"node_modules/{name}")
        versions[name] = entry.get("version") if isinstance(entry, dict) else None
    return versions


def tauri_crate_versions() -> list[str]:
    packages = tomllib.loads(text("src-tauri/Cargo.lock")).get("package", [])
    return [
        package["version"]
        for package in packages
        if isinstance(package, dict)
        and package.get("name") == "tauri"
        and isinstance(package.get("version"), str)
    ]


def tauri_compat_verdict(
    crate_versions: list[str], js_versions: dict[str, str | None]
) -> tuple[bool, str]:
    """One major.minor for `tauri`, `@tauri-apps/api` and `@tauri-apps/cli`."""
    label = "Tauri JS/Rust compatibility"
    if not crate_versions:
        return False, f"{label}: src-tauri/Cargo.lock has no `tauri` package version"
    crate_minors = {major_minor(version) for version in crate_versions}
    if None in crate_minors or len(crate_minors) != 1:
        return False, (
            f"{label}: cannot determine one Rust `tauri` major.minor from {crate_versions}"
        )
    expected = next(iter(crate_minors))
    assert expected is not None
    js_parts: list[str] = []
    mismatched: list[str] = []
    for name, version in js_versions.items():
        js_parts.append(f"{name}={version or '(missing)'}")
        if major_minor(version) != expected:
            mismatched.append(name)
    detail = f"Rust tauri={','.join(crate_versions)}; " + ", ".join(js_parts)
    if mismatched:
        return False, (
            f"{label}: major.minor mismatch ({detail}); expected {expected} for "
            f"{', '.join(mismatched)}; upgrade the Rust `tauri` crate and "
            "@tauri-apps/api + @tauri-apps/cli together (or keep them held together in "
            ".github/dependabot.yml)"
        )
    return True, f"{label}: {detail}  ok (major.minor {expected})"


def check_tauri_compat() -> tuple[bool, str]:
    try:
        return tauri_compat_verdict(tauri_crate_versions(), tauri_js_versions())
    except (OSError, ValueError, tomllib.TOMLDecodeError) as exc:
        return False, f"Tauri JS/Rust compatibility: could not read lockfiles: {exc}"


def carriers() -> list[tuple[str, str | None]]:
    package = json.loads(text("package.json"))
    lock = json.loads(text("package-lock.json"))
    tauri = json.loads(text("src-tauri/tauri.conf.json"))
    root_entry = lock.get("packages", {}).get("", {})
    return [
        ("package.json", package.get("version")),
        ("package-lock.json", lock.get("version")),
        ('package-lock.json (packages[""])', root_entry.get("version")),
        ("src-tauri/tauri.conf.json", tauri.get("version")),
        ("src-tauri/Cargo.toml", cargo_toml_version("src-tauri/Cargo.toml")),
        ("src-tauri/Cargo.lock", cargo_lock_version("src-tauri/Cargo.lock")),
    ]


def main() -> int:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--tag", help="also require this tag (vX.Y.Z) to equal the carriers")
    args = parser.parse_args()

    try:
        found = carriers()
    except (OSError, ValueError) as exc:
        print(f"could not read the version carriers: {exc}", file=sys.stderr)
        return 1

    canonical = dict(found).get("src-tauri/tauri.conf.json")
    if not canonical:
        print("src-tauri/tauri.conf.json carries no version", file=sys.stderr)
        return 1

    width = max(len(name) for name, _ in found)
    mismatched = []
    for name, version in found:
        ok = version == canonical
        print(f"{name:<{width}}  {version or '(missing)'}  {'ok' if ok else 'MISMATCH'}", flush=True)
        if not ok:
            mismatched.append(name)

    if mismatched:
        print(
            f"\ncanonical version is {canonical} (src-tauri/tauri.conf.json); "
            f"mismatched: {', '.join(mismatched)}\n"
            "the npm lockfile follows `npm install --package-lock-only`, "
            "Cargo.lock follows a `cargo` build.",
            file=sys.stderr,
        )
        return 1

    compat_ok, compat_message = check_tauri_compat()
    if not compat_ok:
        print(f"\n{compat_message}", file=sys.stderr)
        return 1
    print(compat_message, flush=True)

    if args.tag is not None:
        if not TAG_RE.match(args.tag):
            print(f"\n--tag {args.tag!r} is not vX.Y.Z", file=sys.stderr)
            return 1
        expected = f"v{canonical}"
        if args.tag != expected:
            print(f"\ntag {args.tag} does not match {expected}", file=sys.stderr)
            return 1
        print(f"{'tag':<{width}}  {args.tag}  ok", flush=True)

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
