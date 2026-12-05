#!/usr/bin/env python3
"""Build the release assets for a Quota Tray release.

Outputs, all at the repository root (gitignored):

    QuotaTray.exe                      the portable exe under its asset name
    QuotaTray-v<version>.zip           the source tree + the portable exe at the root
    SHA256SUMS.txt                     sha256sum format, covering the two above

The zip is the whole source tree as `git ls-files` sees it (tracked plus
untracked-but-not-ignored), so it can never drift out of sync with
.gitignore; a filtered walk is the fallback when git metadata is unavailable
or when `git ls-files` answered for some other enclosing repository.

The version comes from `src-tauri/tauri.conf.json` - one source of truth, so
a tag and the thing it names cannot disagree.

The big outputs are staged as `<name>.part` and renamed only once complete:
the exes, then the zip, then the checksum file last, so a failure during the
renames removes the checksum file instead of leaving a pair that fails
`sha256sum -c`. A failed run therefore never advertises a checksum for a file
that is not there.
"""
import hashlib
import json
import os
import subprocess
import sys
import zipfile
from fnmatch import fnmatchcase

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))

# Never shipped even when present, matched case-folded like the rules below
# (all are gitignored as well; belt and braces for the non-git walk).
EXCLUDE_FILES = {"sha256sums.txt", "sha256sums.txt.part", "portable.dat",
                 "review-pack.md"}
# Release-asset names; keeps a binary dropped at the repo root for
# `sha256sum -c` out of the snapshot on either OS.
EXCLUDE_PATTERNS = ("quotatray*.exe",)
# Archives, the .part intermediates, and bytecode are never snapshot material
EXCLUDE_SUFFIXES = (".zip", ".part", ".pyc")
# When `git ls-files` resolves to a different enclosing repository (e.g. this
# tree unpacked inside someone else's checkout) the answer is not ours.
REPO_SENTINELS = ("AGENTS.md", "scripts/release/make_release_zip.py")
# Fallback walk exclusions, only used when git is unavailable. The walk cannot
# read .gitignore, so every ignored build-output directory is named here.
EXCLUDE_DIRS = {"node_modules", "target", "dist", "gen", ".git", ".vs",
                "__pycache__", ".shots"}


def version():
    with open(os.path.join(ROOT, "src-tauri", "tauri.conf.json"), encoding="utf-8") as f:
        return json.load(f)["version"]


def binaries():
    """(repo-relative source, asset name, goes into the zip) for every exe."""
    return [
        ("src-tauri/target/release/quota-tray.exe", "QuotaTray.exe", True),
    ]


def source_files():
    """Repo-relative paths of every file belonging in the source snapshot."""
    files = None
    try:
        out = subprocess.run(
            ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
            cwd=ROOT, capture_output=True, check=True,
        )
        files = [n for n in out.stdout.decode("utf-8", errors="replace").split("\0") if n]
    except (OSError, subprocess.CalledProcessError):
        pass
    if files is not None and not set(REPO_SENTINELS).issubset(files):
        files = None
    if files is None:
        files = []
        for dirpath, dirnames, filenames in os.walk(ROOT):
            dirnames[:] = [d for d in dirnames if d not in EXCLUDE_DIRS]
            for name in filenames:
                rel = os.path.relpath(os.path.join(dirpath, name), ROOT)
                files.append(rel.replace(os.sep, "/"))
    return [f for f in files
            if os.path.basename(f).lower() not in EXCLUDE_FILES
            and not any(fnmatchcase(os.path.basename(f).lower(), p) for p in EXCLUDE_PATTERNS)
            and not f.lower().endswith(EXCLUDE_SUFFIXES)
            # --cached can list a path whose worktree file was deleted but not
            # yet staged; skip it instead of aborting mid-zip.
            and os.path.isfile(os.path.join(ROOT, f))]


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def stage_copy(src, dst):
    """Copy through `<dst>.part` and return that path; the caller renames it.

    Nothing is renamed until every asset is staged. Renaming the exe immediately
    (which is what this used to do) meant a failure while zipping left a new exe
    next to the previous zip and checksum file — a triple that fails
    `sha256sum -c`, which is the one thing the staging exists to prevent.
    """
    part = dst + ".part"
    with open(src, "rb") as fin, open(part, "wb") as fout:
        for chunk in iter(lambda: fin.read(1 << 20), b""):
            fout.write(chunk)
    return part


def write_checksums(sums_part, zip_part, zip_name, exe_parts):
    """Stage SHA256SUMS.txt.part for exactly the uploaded assets.

    Hashes the `.part` files, which already hold exactly the bytes the renamed
    ones will hold.
    """
    lines = [f"{sha256_of(part)}  {asset}" for part, asset in exe_parts]
    lines.append(f"{sha256_of(zip_part)}  {zip_name}")
    with open(sums_part, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def ensure_replaceable(paths):
    """Fail before building anything if a destination is obviously unusable."""
    for p in paths:
        if os.path.isdir(p):
            raise SystemExit(f"cannot replace {p}: is a directory")
        if os.path.exists(p) and not os.access(p, os.W_OK):
            raise SystemExit(f"cannot replace {p}: not writable")


def main():
    ver = version()
    assets = binaries()
    zip_name = f"QuotaTray-v{ver}.zip"
    out = os.path.join(ROOT, zip_name)
    part = out + ".part"
    sums = os.path.join(ROOT, "SHA256SUMS.txt")
    sums_part = sums + ".part"
    staged = [os.path.join(ROOT, asset) for _, asset, _ in assets]
    try:
        # Inside the try on purpose: a stale .part left by an earlier crash is
        # swept by the cleanup below even when this run fails its pre-flight.
        for src, _, _ in assets:
            if not os.path.isfile(os.path.join(ROOT, src)):
                raise SystemExit(f"missing binary: {src} (run `npx tauri build` first)")
        ensure_replaceable([out, sums, part, sums_part] + staged)
        # (staged .part path, final name) per binary; renamed in the tail.
        exe_parts = [
            (stage_copy(os.path.join(ROOT, src), os.path.join(ROOT, asset)), asset)
            for src, asset, _ in assets
        ]
        rels = source_files()
        if not rels:
            raise SystemExit("no source files found (wrong repo root, or .gitignore too broad)")
        with zipfile.ZipFile(part, "w", zipfile.ZIP_DEFLATED) as zf:
            for rel in rels:
                zf.write(os.path.join(ROOT, rel), rel)
            for (part_path, asset), (_, _, in_zip) in zip(exe_parts, assets):
                if in_zip:
                    # The staged bytes, under the name the asset ships as.
                    zf.write(part_path, asset)
        write_checksums(sums_part, part, zip_name, exe_parts)
        # Data files first, checksum file last: until the final rename a failure
        # here drops SHA256SUMS.txt instead of leaving it describing a binary
        # that no longer exists.
        try:
            for staged_exe, dst in exe_parts:
                os.replace(staged_exe, dst)
            os.replace(part, out)
            os.replace(sums_part, sums)
        except OSError:
            try:
                os.remove(sums)
            except OSError:
                pass  # surface the rename error rather than the cleanup one
            raise
    except BaseException:  # incl. KeyboardInterrupt: never leave a half-product behind
        for tmp in [part, sums_part] + [p + ".part" for p in staged]:
            try:
                os.remove(tmp)
            except OSError:
                pass  # keep the original failure as the surfaced error
        raise
    size_mb = os.path.getsize(out) / 1024 / 1024
    print(f"version: {ver}")
    print(f"written: {zip_name} ({size_mb:.1f} MB, {len(rels)} files)")
    for _, asset, _ in assets:
        print(f"written: {asset}")
    print("written: SHA256SUMS.txt")


if __name__ == "__main__":
    sys.exit(main())
