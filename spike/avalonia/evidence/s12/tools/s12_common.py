"""Shared helpers for the S12 visual regression evidence scripts.

All paths are resolved from this file (no machine-specific absolute paths) and
only the Python standard library plus Pillow are used. Run with PYTHONUTF8=1.

The scripts analyse already-captured PNG evidence; they never launch the app.
Images named by a manifest entry with a ``rev`` are read with
``git show <rev>:<path>`` and cached under ``.shots/s12-verify/`` so a baseline
run cannot be altered by concurrent working-tree edits or rebuilds.
"""

from __future__ import annotations

import hashlib
import json
import os
import subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[5]          # worktree root
S12 = Path(__file__).resolve().parents[1]           # spike/avalonia/evidence/s12
TOOLS = Path(__file__).resolve().parent
SCRATCH = ROOT / ".shots" / "s12-verify"
DEFAULT_SCALE = 2.25                                # 225% display used for all S1-S4 evidence


def utc_now() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def git_head() -> str:
    return subprocess.check_output(
        ["git", "-C", str(ROOT), "rev-parse", "HEAD"], text=True
    ).strip()


def git_is_ancestor(rev: str) -> bool:
    try:
        subprocess.check_output(
            ["git", "-C", str(ROOT), "cat-file", "-e", f"{rev}^{{commit}}"],
            stderr=subprocess.DEVNULL,
        )
        return True
    except (subprocess.CalledProcessError, FileNotFoundError):
        return False


def git_show(rev: str, rel_path: str) -> bytes:
    return subprocess.check_output(
        ["git", "-C", str(ROOT), "show", f"{rev}:{rel_path}"]
    )


def load_manifest(path: Path) -> dict:
    data = json.loads(path.read_text(encoding="utf-8"))
    roles = [entry["role"] for entry in data["images"]]
    if len(set(roles)) != len(roles):
        raise ValueError(f"duplicate image role in manifest {path}")
    return data


def resolve_image(entry: dict, profile: str) -> dict:
    """Resolve one manifest image entry to a readable local path.

    With ``rev`` the (immutable) blob at that commit is extracted below
    ``.shots/s12-verify/<profile>-git/``; without it the worktree path is used.
    """
    rel_path = entry["path"]
    info = {"role": entry["role"], "kind": entry["kind"], "theme": entry["theme"], "path": rel_path}
    if entry.get("rev"):
        rev = entry["rev"]
        if not git_is_ancestor(rev):
            raise RuntimeError(f"baseline commit {rev} is not available in this clone")
        data = git_show(rev, rel_path)
        cache = SCRATCH / f"{profile}-git" / entry["role"] / Path(rel_path).name
        cache.parent.mkdir(parents=True, exist_ok=True)
        cache.write_bytes(data)
        info["source"] = f"git {rev[:12]}:{rel_path}"
        info["resolvedPath"] = cache
        info["sha256"] = sha256_bytes(data)
    else:
        path = ROOT / rel_path
        if not path.exists():
            raise FileNotFoundError(f"image for role '{entry['role']}' not found: {rel_path}")
        info["source"] = "worktree"
        info["resolvedPath"] = path
        info["sha256"] = sha256_file(path)
    if entry.get("scale"):
        info["scale"] = float(entry["scale"])
    if entry.get("note"):
        info["note"] = entry["note"]
    return info


def write_json(path: Path, data: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def resolve_cli_path(value: str | None, default: Path) -> Path:
    if not value:
        return default
    path = Path(value)
    return path if path.is_absolute() else (Path.cwd() / path)
