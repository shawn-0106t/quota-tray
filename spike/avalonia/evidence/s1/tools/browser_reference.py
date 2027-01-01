#!/usr/bin/env python3
"""Measure the S1 sample states in headless Edge against the shipped CSS.

Usage (from the worktree root):

    $env:PYTHONUTF8 = '1'
    python spike/avalonia/evidence/s1/tools/browser_reference.py

Probes Chrome -> Edge -> other Chromium at runtime (no hard-coded browser path
inside the repo), loads tools/browser_reference.html through --dump-dom, and
writes geometry/browser-reference.json. The HTML links the real
src/theme.css + src/main.css, so the numbers are the browser's layout of the
shipped styles for the same sample states the Avalonia views render.
"""

from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
S1 = HERE.parent
GEOM = S1 / "geometry"
PAGE = HERE / "browser_reference.html"

CANDIDATES = [
    Path(os.environ.get("LOCALAPPDATA", "")) / "Google/Chrome/Application/chrome.exe",
    Path("C:/Program Files/Google/Chrome/Application/chrome.exe"),
    Path("C:/Program Files (x86)/Google/Chrome/Application/chrome.exe"),
    Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft/Edge/Application/msedge.exe",
    Path("C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"),
    Path("C:/Program Files/Microsoft/Edge/Application/msedge.exe"),
]

STATES = [
    ("kimi-managed", "tab=kimi&kimi=managed"),
    ("kimi-wallet", "tab=kimi&kimi=wallet"),
    ("kimi-legacy", "tab=kimi&kimi=legacy"),
    ("kimi-empty", "tab=kimi&kimi=empty"),
    ("deepseek-four", "tab=deepseek&deepseek=four"),
    ("deepseek-no-key", "tab=kimi&deepseek=no-key"),  # tab fixed below
    ("deepseek-error", "tab=kimi&deepseek=error"),
]


def find_browser() -> Path:
    for candidate in CANDIDATES:
        if candidate.is_file():
            return candidate
    raise SystemExit("no Chromium browser found (probed Chrome -> Edge)")


def query_url(query: str) -> str:
    return PAGE.resolve().as_uri() + "?" + query


def dump_dom(browser: Path, query: str) -> str:
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
        args = [
            str(browser),
            "--headless=new",
            "--disable-gpu",
            "--no-first-run",
            "--virtual-time-budget=2500",
            f"--user-data-dir={profile}",
            "--window-size=424,900",
            "--force-device-scale-factor=1",
            "--dump-dom",
            query_url(query),
        ]
        done = subprocess.run(
            args, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=90
        )
        if done.returncode != 0 and not done.stdout:
            raise RuntimeError(f"browser failed ({done.returncode}): {done.stderr[-400:]}")
        return done.stdout


def main() -> int:
    GEOM.mkdir(parents=True, exist_ok=True)
    browser = find_browser()
    version = ""
    try:
        version = subprocess.run(
            [str(browser), "--version"], capture_output=True, text=True, timeout=20
        ).stdout.strip()
    except Exception:  # noqa: BLE001 - version is informational only
        pass
    # Do not commit a machine path: record the browser family and version only.
    browser_label = "msedge" if "msedge" in browser.name.lower() else "chrome"
    results = {}
    for name, query in STATES:
        if name.startswith("deepseek-"):
            query = "tab=deepseek&deepseek=" + name.split("-", 1)[1]
        out = dump_dom(browser, f"theme=dark&{query}")
        match = re.search(r'<script id="m-ref"[^>]*>(.*?)</script>', out, re.S)
        if not match:
            print(f"FAIL {name}: no #m-ref readout", file=sys.stderr)
            return 1
        data = json.loads(match.group(1))
        data["name"] = name
        results[name] = data
        print(
            f"{name:<18} browser card={data['cardOffsetHeight']}px "
            f"scroll={data['cardScrollHeight']}px window={data['reportedWindowHeight']}px "
            f"viewport={data['viewport']['width']}x{data['viewport']['height']}"
        )
    payload = {
        "source": "tools/browser_reference.html (shipped src/theme.css + src/main.css, same DOM shape as index.html)",
        "browser": browser_label,
        "browserVersion": version,
        "note": "card height is root.offsetHeight (includes the 1px card border); window height is reportHeight() = scrollHeight + 2 + 56",
        "states": results,
    }
    (GEOM / "browser-reference.json").write_text(
        json.dumps(payload, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
