#!/usr/bin/env python3
"""Pixel-level checks on the real-window captures (spike/avalonia/evidence/s1/*.png).

    $env:PYTHONUTF8 = '1'
    python spike/avalonia/evidence/s1/tools/analyze_pixels.py

Uses the geometry in geometry/window-facts.json + each state's report JSON to
locate the card inside the physical-pixel screen capture (225% scale), then
measures:
  - the modal card fill against the paper token (exact RGB),
  - exact/near pixel counts for composited token colours (ink-1/2, hair,
    hair-soft, accent-bar, seg-track/on/ring, tint, danger),
  - the four rounded-corner diagonals (12 DIP = 27 px radius at 225%),
  - the 1px hair border rows/columns,
  - accent bar bands and their exact-colour run lengths vs the expected
    percentage of the track width,
  - the segmented control's track / active-cell fill bounding boxes.

Writes geometry/pixel-analysis.json. It is a measurement report, not a test
runner: every number is recorded so NOTES.md can cite it.
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import verify_tokens  # noqa: E402

S1 = HERE.parent
GEOM = S1 / "geometry"

# Track widths in physical pixels at 225%: a two-column field is 157 DIP
# (338 - 24 gap) / 2 -> 353.25 px; a full-width bar is 338 DIP -> 760.5 px.
COL_TRACK = 157 * 2.25  # 353.25
FULL_TRACK = 338 * 2.25  # 760.5

# Expected accent bar fills per captured state, in top-to-bottom order and,
# within a band, left-to-right: (column, percent, trackWidthPx).
MODEL_TOKENS = [665_797_039, 184_200_311, 41_203_311, 9_033_112]
DS_MAX = max(MODEL_TOKENS)
EXPECTED_BARS = {
    "kimi-managed": [("left", 31, COL_TRACK), ("right", 12, COL_TRACK),
                     ("left", 99.5, COL_TRACK), ("right", 99.7, COL_TRACK)],
    "kimi-wallet": [("left", 31, COL_TRACK), ("right", 12, COL_TRACK),
                    ("left", 99.5, COL_TRACK), ("right", 99.7, COL_TRACK),
                    ("full", 12, FULL_TRACK)],
    "kimi-legacy": [("left", 12, COL_TRACK), ("right", 31, COL_TRACK),
                    ("left", 99.5, COL_TRACK), ("right", 99.7, COL_TRACK)],
    "kimi-empty": [],
    "deepseek-four": [("full", 100 * t / DS_MAX, FULL_TRACK) for t in MODEL_TOKENS],
    "deepseek-no-key": [],
    "deepseek-error": [],
}
TOKENS_SPELLED = {
    # token -> (resource, how it is painted over the paper)
    "paper": ("PaperBrush", "opaque"),
    "ink-1": ("Ink1Brush", "composite"),
    "ink-2": ("Ink2Brush", "composite"),
    "hair": ("HairBrush", "composite"),
    "hair-soft": ("HairSoftBrush", "composite"),
    "accent-bar": ("AccentBarBrush", "opaque"),
    "seg-track": ("SegTrackBrush", "opaque"),
    "seg-on": ("SegOnBrush", "opaque"),
    "seg-ring": ("SegRingBrush", "opaque"),
    "tint": ("TintBrush", "composite"),
    "danger": ("DangerBrush", "opaque"),
    "ink-3": ("Ink3Brush", "composite"),
}


def parse_css(v: str):
    h = v.lstrip("#").upper()
    if len(h) == 6:
        r, g, b = int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)
        return (r, g, b, 255)
    if len(h) == 8:
        r, g, b, a = int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), int(h[6:8], 16)
        return (r, g, b, a)
    raise ValueError(v)


def composite(fg, bg):
    r, g, b, a = fg
    af = a / 255.0
    return tuple(int(round(c * af + bc * (1.0 - af))) for c, bc in zip((r, g, b), bg))


def color_table(theme: str, css: dict) -> dict:
    paper = parse_css(css[theme]["paper"])[:3]
    table = {}
    for token, (resource, mode) in TOKENS_SPELLED.items():
        rgba = parse_css(css[theme][token])
        rgb = rgba[:3] if mode == "opaque" else composite(rgba, paper)
        table[token] = {"resource": resource, "rgba": rgba, "expectedRgb": list(rgb)}
    return paper, table


def color_histogram(image: Image.Image, box: tuple[int, int, int, int]) -> dict:
    crop = image.crop(box)
    colors = crop.getcolors(maxcolors=1 << 24)
    return {tuple(rgb): count for count, rgb in colors}


def near_count(hist: dict, rgb, tol: int) -> int:
    return sum(n for c, n in hist.items() if max(abs(c[i] - rgb[i]) for i in range(3)) <= tol)


def accent_bands(image: Image.Image, card_rect: dict, accent_rgb, scale: float) -> list[dict]:
    x0, y0, w, h = card_rect["x"], card_rect["y"], card_rect["w"], card_rect["h"]
    px = image.load()
    runs = []
    for y in range(y0, y0 + h):
        x = x0
        while x < x0 + w:
            if px[x, y] == accent_rgb:
                xs = x
                while x < x0 + w and px[x, y] == accent_rgb:
                    x += 1
                if x - xs >= 3:
                    runs.append((y, xs, x - 1, x - xs))
            else:
                x += 1
    bands: list[dict] = []
    for y, xs, xe, length in runs:
        if bands and y <= bands[-1]["y1"] + 1:
            bands[-1]["y1"] = y
            bands[-1]["runs"].append((y, xs, xe, length))
        else:
            bands.append({"y0": y, "y1": y, "runs": [(y, xs, xe, length)]})
    out = []
    for band in bands:
        height = band["y1"] - band["y0"] + 1
        # The 1px seg ring paints 2px-high horizontal exact-colour edges in the
        # header; actual meter bars are 3px / 4px tall (7 or 9 physical px).
        if height < 6:
            continue
        # Split runs into column clusters (gap > 20 px starts a new bar).
        clusters: list[dict] = []
        for y, xs, xe, length in sorted(band["runs"], key=lambda r: (r[1], r[0])):
            if clusters and xs - clusters[-1]["x1"] <= 20:
                c = clusters[-1]
                c["x1"] = max(c["x1"], xe)
                c["x0"] = min(c["x0"], xs)
                c["maxRun"] = max(c["maxRun"], length)
            else:
                clusters.append({"x0": xs, "x1": xe, "maxRun": length})
        out.append(
            {
                "y0": band["y0"],
                "y1": band["y1"],
                "heightPx": height,
                "heightDip": round(height / scale, 2),
                "bars": clusters,
            }
        )
    return out


def analyze_capture(name: str, facts: dict, report: dict, css: dict) -> dict:
    theme = report["themeVariants"]["actual"].lower()
    paper_rgb, table = color_table(theme, css)
    image = Image.open(S1 / facts["png"]).convert("RGB")
    scale = report["screen"]["scaling"]
    ox, oy = facts["capture"]["offsetX"], facts["capture"]["offsetY"]
    wx, wy = facts["win32"]["windowRectPx"]["left"], facts["win32"]["windowRectPx"]["top"]
    card = report["card"]
    card_rect = {
        "x": int(round((wx - ox) + card["x"] * scale)),
        "y": int(round((wy - oy) + card["y"] * scale)),
        "w": int(round(card["width"] * scale)),
        "h": int(round(card["height"] * scale)),
        "dipWidth": card["width"],
        "dipHeight": round(card["height"], 4),
        "pxHeightFromReport": round(card["height"] * scale, 3),
    }
    x0, y0, w, h = card_rect["x"], card_rect["y"], card_rect["w"], card_rect["h"]
    inset = 6
    hist = color_histogram(image, (x0 + inset, y0 + inset, x0 + w - inset, y0 + h - inset))
    total = sum(hist.values())
    mode_rgb, mode_count = max(hist.items(), key=lambda kv: kv[1])

    token_counts = {}
    for token, info in table.items():
        rgb = info["expectedRgb"]
        token_counts[token] = {
            "expectedRgb": rgb,
            "exact": hist.get(tuple(rgb), 0),
            "within2": near_count(hist, rgb, 2),
            "within6": near_count(hist, rgb, 6),
        }

    px = image.load()
    corners = {}
    for corner, dx, dy in (
        ("topLeft", 1, 1),
        ("topRight", -1, 1),
        ("bottomLeft", 1, -1),
        ("bottomRight", -1, -1),
    ):
        start_x = x0 if dx > 0 else x0 + w - 1
        start_y = y0 if dy > 0 else y0 + h - 1
        first_paper = None
        for d in range(0, 30):
            c = px[start_x + dx * d, start_y + dy * d]
            if c == paper_rgb:
                first_paper = d
                break
        outside = px[start_x + dx * 2, start_y + dy * 2]
        corners[corner] = {
            "firstPaperOffsetPx": first_paper,
            "offset2PxRgb": list(outside),
            "offset2IsPaper": outside == paper_rgb,
        }
    radius_px = 12 * scale
    # Distance from the corner to the arc along the diagonal: r * (1 - 1/sqrt(2)).
    arc_offset = radius_px * (1 - 2 ** -0.5)

    hair_rgb = tuple(table["hair"]["expectedRgb"])
    edge = {}
    cx = x0 + w // 2
    cy = y0 + h // 2
    edge["topCenterRows"] = [
        {"rowOffset": d, "rgb": list(px[cx, y0 + d])} for d in range(0, 5)
    ]
    edge["leftCenterCols"] = [
        {"colOffset": d, "rgb": list(px[x0 + d, cy])} for d in range(0, 5)
    ]
    edge["hairExpectedRgb"] = list(hair_rgb)
    edge["hairExactAtTopCenterOffset1"] = px[cx, y0 + 1] == hair_rgb
    edge["hairExactAtLeftCenterOffset1"] = px[x0 + 1, cy] == hair_rgb

    accent_rgb = tuple(table["accent-bar"]["expectedRgb"])
    bands = accent_bands(image, card_rect, accent_rgb, scale)

    state_key = name.split("-", 1)[1]  # strip the theme prefix
    expected = EXPECTED_BARS[state_key]
    measured_bars = []
    for bi, band in enumerate(bands):
        for ci, bar in enumerate(band["bars"]):
            measured_bars.append(
                {
                    "band": bi,
                    "cluster": ci,
                    "y0": band["y0"],
                    "y1": band["y1"],
                    "heightPx": band["heightPx"],
                    "heightDip": band["heightDip"],
                    "x0": bar["x0"],
                    "x1": bar["x1"],
                    "exactRunPx": bar["maxRun"],
                }
            )
    bar_comparison = []
    for i, (col, pct, track) in enumerate(expected):
        exp_px = pct / 100.0 * track
        got = measured_bars[i] if i < len(measured_bars) else None
        bar_comparison.append(
            {
                "column": col,
                "percent": round(pct, 4),
                "trackPx": track,
                "expectedFillPx": round(exp_px, 2),
                "measuredExactRunPx": got["exactRunPx"] if got else None,
                "deltaPx": round(got["exactRunPx"] - exp_px, 2) if got else None,
                "bandHeightPx": got["heightPx"] if got else None,
                "bandHeightDip": got["heightDip"] if got else None,
                "y0": got["y0"] if got else None,
            }
        )

    # Segmented control: exact seg-track bbox, exact seg-on bbox inside header.
    header_hist = {}
    seg_boxes = {}
    for token in ("seg-track", "seg-on", "seg-ring"):
        rgb = tuple(table[token]["expectedRgb"])
        xs = []
        ys = []
        for y in range(y0, min(y0 + int(300 * scale / 2.25), y0 + h)):
            for x in range(x0, x0 + w):
                if px[x, y] == rgb:
                    xs.append(x)
                    ys.append(y)
        seg_boxes[token] = {
            "count": len(xs),
            "bbox": [min(xs), min(ys), max(xs), max(ys)] if xs else None,
        }
    track_box = seg_boxes["seg-track"]["bbox"]
    on_box = seg_boxes["seg-on"]["bbox"]
    active_cell = None
    if track_box and on_box:
        track_center = (track_box[0] + track_box[2]) / 2.0
        on_center = (on_box[0] + on_box[2]) / 2.0
        active_cell = "kimi" if on_center < track_center else "deepseek"
    tab = report["state"]["tab"]

    return {
        "theme": theme,
        "png": facts["png"],
        "scale": scale,
        "paper": {
            "expectedRgb": list(paper_rgb),
            "modalRgb": list(mode_rgb),
            "modalCount": mode_count,
            "interiorPixels": total,
            "modalFraction": round(mode_count / total, 5),
            "match": list(mode_rgb) == list(paper_rgb),
        },
        "tokenPixelCounts": token_counts,
        "corners": {
            "radiusDip": 12,
            "radiusPx": radius_px,
            "diagonalArcOffsetPx": round(arc_offset, 2),
            **corners,
        },
        "hairEdge": edge,
        "accentBars": {
            "accentRgb": list(accent_rgb),
            "bands": bands,
            "comparison": bar_comparison,
        },
        "segmented": {
            "boxes": seg_boxes,
            "activeCell": active_cell,
            "tabFromReport": tab,
            "activeMatchesTab": active_cell == tab,
        },
    }


def main() -> int:
    css = verify_tokens.css_colors()
    facts = {x["name"]: x for x in json.loads((GEOM / "window-facts.json").read_text(encoding="utf-8"))}
    results = {}
    for name, item in facts.items():
        report = json.loads((S1 / item["report"]).read_text(encoding="utf-8"))
        results[name] = analyze_capture(name, item, report, css)
        r = results[name]
        bars = r["accentBars"]["comparison"]
        max_delta = max((abs(b["deltaPx"]) for b in bars if b["deltaPx"] is not None), default=0)
        corner_offsets = [c["firstPaperOffsetPx"] for c in r["corners"].values() if isinstance(c, dict)]
        print(
            f"{name:<24} paper={'OK' if r['paper']['match'] else 'MISMATCH'} "
            f"corner≈{corner_offsets} bars={len(bars)} maxBarDelta={max_delta}px "
            f"segActive={r['segmented']['activeCell']} tab={r['segmented']['tabFromReport']} "
            f"segOk={r['segmented']['activeMatchesTab']}"
        )
    out = GEOM / "pixel-analysis.json"
    out.write_text(json.dumps(results, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"wrote {out.relative_to(verify_tokens.ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
