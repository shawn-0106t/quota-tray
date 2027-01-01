#!/usr/bin/env python3
"""Check Avalonia token parity against the CSS source of truth (PLAN §3.2).

    $env:PYTHONUTF8 = '1'
    python spike/avalonia/evidence/s1/tools/verify_tokens.py

Parses src/theme.css (light/dark custom properties) and
avalonia/Themes/Tokens.axaml, converts each CSS colour to Avalonia's
#AARRGGBB notation, compares every token and the shadow, and also checks that
no view/style XAML hard-codes a colour literal. Writes
geometry/token-parity.json.
"""

from __future__ import annotations

import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[5]
S1 = Path(__file__).resolve().parents[1]
CSS = ROOT / "src" / "theme.css"
TOKENS = ROOT / "avalonia" / "Themes" / "Tokens.axaml"
STYLES = ROOT / "avalonia" / "Themes" / "Styles.axaml"
VIEWS = ROOT / "avalonia" / "Views"

TOKEN_MAP = {
    "paper": "PaperBrush",
    "ink-1": "Ink1Brush",
    "ink-2": "Ink2Brush",
    "ink-3": "Ink3Brush",
    "hair": "HairBrush",
    "hair-soft": "HairSoftBrush",
    "accent": "AccentBrush",
    "accent-bar": "AccentBarBrush",
    "accent-ink": "AccentInkBrush",
    "tint": "TintBrush",
    "danger": "DangerBrush",
    "scrim": "ScrimBrush",
    "seg-track": "SegTrackBrush",
    "seg-on": "SegOnBrush",
    "seg-ring": "SegRingBrush",
}


def css_to_argb(value: str) -> str:
    """#RRGGBBAA / #RRGGBB -> #AARRGGBB (Avalonia)."""
    v = value.strip().upper()
    if not v.startswith("#"):
        raise ValueError(value)
    if len(v) == 9:
        return "#" + v[7:9] + v[1:7]
    if len(v) == 7:
        return "#FF" + v[1:7]
    raise ValueError(value)


def css_colors() -> dict:
    text = CSS.read_text(encoding="utf-8")
    themes = {}
    for theme in ("light", "dark"):
        block = re.search(r":root\[data-theme='%s'\]\s*\{(.*?)\n\}" % theme, text, re.S)
        if not block:
            raise RuntimeError(f"missing CSS block for {theme}")
        tokens = {}
        for name, raw in re.findall(r"--([a-z0-9-]+):\s*([^;]+);", block.group(1)):
            tokens[name] = raw.strip()
        themes[theme] = tokens
    return themes


def axaml_colors() -> dict:
    tree = ET.parse(TOKENS)
    root = tree.getroot()
    ns = ""
    themes = {}
    for elem in root.iter():
        tag = elem.tag.split("}")[-1]
        if tag == "ResourceDictionary.ThemeDictionaries":
            for key in elem:
                name = key.attrib.get("{http://schemas.microsoft.com/winfx/2006/xaml}Key")
                values = {}
                for res in key:
                    rtag = res.tag.split("}")[-1]
                    rkey = res.attrib.get("{http://schemas.microsoft.com/winfx/2006/xaml}Key")
                    if rtag == "SolidColorBrush":
                        values[rkey] = res.attrib.get("Color", "").upper()
                    elif rtag == "BoxShadows":
                        values[rkey] = (res.text or "").strip()
                themes[name.lower()] = values
    return themes


def main() -> int:
    css = css_colors()
    ax = axaml_colors()
    report = {"source": "src/theme.css -> avalonia/Themes/Tokens.axaml", "themes": {}}
    ok = True
    for theme in ("light", "dark"):
        rows = []
        for token, resource in TOKEN_MAP.items():
            raw = css[theme].get(token)
            if raw is None:
                rows.append({"token": token, "resource": resource, "error": "token missing in CSS"})
                ok = False
                continue
            expected = css_to_argb(raw)
            actual = ax.get(theme, {}).get(resource)
            match = expected == actual
            ok = ok and match
            rows.append(
                {
                    "token": f"--{token}",
                    "resource": resource,
                    "css": raw,
                    "expectedAvalonia": expected,
                    "actualAvalonia": actual,
                    "match": match,
                }
            )
        shadow_raw = css[theme].get("shadow", "")
        m = re.match(r"(\d+)(?:px)?\s+(\d+)px\s+(\d+)px\s+(#[0-9a-fA-F]+)", shadow_raw)
        if not m:
            ok = False
            rows.append({"token": "--shadow", "error": f"unparsed CSS shadow: {shadow_raw}"})
        else:
            expected = f"{m.group(1)} {m.group(2)} {m.group(3)} 0 {css_to_argb(m.group(4))}"
            actual = ax.get(theme, {}).get("CardShadow")
            match = actual == expected
            ok = ok and match
            rows.append(
                {
                    "token": "--shadow",
                    "resource": "CardShadow",
                    "css": shadow_raw,
                    "expectedAvalonia": expected,
                    "actualAvalonia": actual,
                    "match": match,
                }
            )
        report["themes"][theme] = rows

    # Views and styles must not hard-code colour literals: token colours live
    # only in Tokens.axaml (the CSS side is the source of truth).
    hardcoded = []
    hex_re = re.compile(r"#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?\b")
    for path in [STYLES, *sorted(VIEWS.glob("*.axaml"))]:
        text = path.read_text(encoding="utf-8")
        # Ignore XML comments: comments may name the CSS token hex for context.
        text = re.sub(r"<!--.*?-->", "", text, flags=re.S)
        for m in hex_re.finditer(text):
            hardcoded.append({"file": str(path.relative_to(ROOT)).replace("\\", "/"), "literal": m.group(0)})
    report["hardcodedColorsInViewsOrStyles"] = hardcoded
    ok = ok and not hardcoded
    report["ok"] = ok

    out = S1 / "geometry" / "token-parity.json"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    for theme in ("light", "dark"):
        mismatches = [r for r in report["themes"][theme] if not r.get("match", False)]
        print(f"{theme}: {len(report['themes'][theme]) - len(mismatches)}/{len(report['themes'][theme])} tokens match")
        for row in mismatches:
            print("  MISMATCH", row)
    print(f"hard-coded colour literals in views/styles: {len(hardcoded)}")
    print("token parity:", "PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
