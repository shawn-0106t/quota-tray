"""Glyph bottom-edge (ink contour) measurements for the S12 panel checks.

The defect: Avalonia's ``TextBlock.num`` set ``LineHeight=31.5`` (FontSize=30),
which clipped the bottom of round digits to a flat horizontal chord. A healthy
round glyph ends in a narrow, anti-aliased arc: the bottom row carries little
coverage, contains almost no fully opaque pixels, and has no long opaque run.

Everything here is measured from the pixels of the captured PNGs; nothing is
tied to fixed pixel coordinates. Thresholds and their calibration evidence are
documented in ``evidence/s12/README.md``.

Definitions (all per connected glyph component, itself segmented at 40% ink
coverage so sub-pixel antialiasing cannot bridge adjacent digits):

* coverage alpha: per-pixel projection of luminance between the card paper and
  the observed full-ink luminance (1.0 = full ink, 0.0 = paper);
* bottom row: lowest row whose summed coverage is at least 0.10;
* ``bottomMassRatio``  = bottom-row coverage mass / peak-row coverage mass;
* ``opaqueRunRatio``   = longest contiguous run of pixels with alpha >= 0.85
  in the bottom row, divided by the glyph ink height;
* ``bottomSolidity``   = pixels with alpha >= 0.85 in the bottom row / pixels
  with alpha > 0.08 in the bottom row.

A round-bottom digit passes when all three are within the thresholds. A digit
whose bottom was cut flat fails at least two of them by a wide margin.
"""

from __future__ import annotations

import os
import statistics
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

SEG_ALPHA = 0.40          # connected-component segmentation threshold
ROW_ALPHA = 0.08          # "row has ink" / bottom-span support threshold
SOLID_ALPHA = 0.85        # "opaque pixel" threshold for the bottom row
MIN_AREA = 10
ROW_MASS_FLOOR = 0.10

ROUND_DIGITS = frozenset("035689")
FLAT_DIGITS = frozenset("1247")

# Thresholds. "roundDigit" is calibrated for 30 DIP `num` glyphs; "smallControl"
# is the size-independent hard-cut test also used for 15 DIP mcost/% controls
# (their natural bottom-mass ratio can reach ~0.68 at 24 px height, so the
# ratio criterion is only applied to the 30 DIP targets).
THRESHOLDS = {
    "roundDigit": {
        "bottomMassRatioMax": 0.68,
        "opaqueRunPerHeightMax": 0.32,
        "bottomSolidityMax": 0.80,
    },
    "smallControl": {
        "opaqueRunPerHeightMax": 0.32,
        "bottomSolidityMax": 0.80,
    },
}

KIMI_TARGETS = [
    {"key": "five_hour", "label": "5-HOUR", "text": "31"},
    {"key": "monthly", "label": "MONTHLY", "text": "12"},
    {"key": "cache_7d", "label": "CACHE 7D", "text": "99.5"},
    {"key": "cache_today", "label": "CACHE TODAY", "text": "99.7"},
]

DEEPSEEK_TARGETS = [
    {"key": "balance", "label": "BALANCE", "text": "¥45.44"},
]

MCOST_TEXTS = ["¥28.50", "¥12.88", "¥2.13", "¥0.88"]

REF_STRINGS_NUM = ["31", "12", "99.5", "99.7", "¥45.44"]
REF_STRINGS_MCOST = ["¥28.50", "¥12.88", "¥2.13", "¥0.88"]


def luma(r: float, g: float, b: float) -> float:
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def alpha_map(im: Image.Image, box: tuple[int, int, int, int], dark_ink: bool) -> dict:
    """Coverage alpha over ``box`` of ``im`` (RGB), normalised per image crop."""
    crop = im.crop(box).convert("RGB")
    w, h = crop.size
    px = crop.load()
    grid = [
        [luma(px[x, y][0], px[x, y][1], px[x, y][2]) for x in range(w)]
        for y in range(h)
    ]
    flat = sorted(v for row in grid for v in row)
    n = len(flat)
    if dark_ink:
        bg = flat[int(n * 0.95)]
        ink = flat[int(n * 0.002)]
        span = bg - ink
    else:
        bg = flat[int(n * 0.05)]
        ink = flat[int(n * 0.998)]
        span = ink - bg
    if span <= 1.0:
        raise ValueError(f"no ink/paper contrast in box {box}: bg={bg:.1f} ink={ink:.1f}")
    alpha = [[0.0] * w for _ in range(h)]
    for y in range(h):
        row = grid[y]
        arow = alpha[y]
        for x in range(w):
            a = (bg - row[x]) / span if dark_ink else (row[x] - bg) / span
            arow[x] = 0.0 if a < 0.0 else (1.0 if a > 1.0 else a)
    return {"alpha": alpha, "width": w, "height": h, "box": box, "bgLuma": round(bg, 2), "inkLuma": round(ink, 2)}


def components(roi: dict, thr: float = SEG_ALPHA, min_area: int = MIN_AREA) -> list[dict]:
    alpha = roi["alpha"]
    w, h = roi["width"], roi["height"]
    mask = [[alpha[y][x] > thr for x in range(w)] for y in range(h)]
    seen = [[False] * w for _ in range(h)]
    found = []
    for y in range(h):
        for x in range(w):
            if mask[y][x] and not seen[y][x]:
                stack = [(x, y)]
                seen[y][x] = True
                pts = []
                while stack:
                    cx, cy = stack.pop()
                    pts.append((cx, cy))
                    for dx in (-1, 0, 1):
                        for dy in (-1, 0, 1):
                            nx, ny = cx + dx, cy + dy
                            if 0 <= nx < w and 0 <= ny < h and not seen[ny][nx] and mask[ny][nx]:
                                seen[ny][nx] = True
                                stack.append((nx, ny))
                if len(pts) >= min_area:
                    xs = [p[0] for p in pts]
                    ys = [p[1] for p in pts]
                    found.append({
                        "x0": min(xs), "y0": min(ys), "x1": max(xs), "y1": max(ys),
                        "area": len(pts), "synthetic": False,
                    })
    found.sort(key=lambda c: (c["y0"], c["x0"]))
    return found


def normalize_components(comps: list[dict], roi: dict) -> list[dict]:
    """Split a component that merges two adjacent digits at a column valley.

    In the dark theme the AA bridge between the two final '4's of the balance
    can survive even the 40% mask; widths are then ~2x the median digit width.
    """
    alpha = roi["alpha"]
    if len(comps) < 3:
        return list(comps)
    widths = sorted(c["x1"] - c["x0"] + 1 for c in comps)
    median = statistics.median(widths)
    out: list[dict] = []
    for c in comps:
        w = c["x1"] - c["x0"] + 1
        if w > 1.55 * median:
            k = max(2, int(round(w / median)))
            col_sum = {
                x: sum(alpha[y][x] for y in range(c["y0"], c["y1"] + 1))
                for x in range(c["x0"], c["x1"] + 1)
            }
            bounds = [c["x0"]]
            start = c["x0"]
            part = w / k
            for i in range(1, k):
                target = c["x0"] + int(round(part * i))
                lo = max(start + 4, target - max(3, int(round(part * 0.25))))
                hi = min(c["x1"] - 4, target + max(3, int(round(part * 0.25))))
                cut = min(range(lo, hi + 1), key=lambda x: (col_sum[x], abs(x - target)))
                bounds.extend([cut, cut + 1])
                start = cut + 1
            bounds.append(c["x1"])
            for i in range(0, len(bounds), 2):
                out.append({
                    "x0": bounds[i], "x1": bounds[i + 1], "y0": c["y0"], "y1": c["y1"],
                    "area": c["area"], "synthetic": True,
                })
        else:
            out.append(c)
    return out


def _row_stats(alpha: list[list[float]], x0: int, x1: int, y0: int, y1: int) -> dict:
    """Row coverage statistics over the column span [x0..x1] around [y0..y1]."""
    h = len(alpha)
    w = len(alpha[0])
    lo = max(0, y0 - 2)
    hi = min(h - 1, y1 + 4)
    rows = {}
    for y in range(lo, hi + 1):
        vals = alpha[y][x0:x1 + 1]
        mass = sum(vals)
        if mass >= ROW_MASS_FLOOR:
            rows[y] = {
                "mass": mass,
                "span": sum(1 for v in vals if v > ROW_ALPHA),
                "solid": sum(1 for v in vals if v >= SOLID_ALPHA),
                "cov50": sum(1 for v in vals if v >= 0.5),
            }
    if not rows:
        raise ValueError("no ink rows in glyph span")
    ys = sorted(rows)
    ytop, ybot = ys[0], ys[-1]
    peak = max(rows[y]["mass"] for y in ys)
    peak_span = max(rows[y]["span"] for y in ys)
    bottom = rows[ybot]
    # longest contiguous run of opaque pixels in the bottom row
    run = best = 0
    for x in range(x0, x1 + 1):
        if alpha[ybot][x] >= SOLID_ALPHA:
            run += 1
            best = max(best, run)
        else:
            run = 0
    k90 = None
    for k in range(len(ys)):
        if rows[ys[-1 - k]]["mass"] >= 0.90 * peak:
            k90 = k
            break
    height = ybot - ytop + 1
    return {
        "x0": x0, "x1": x1, "y0": ytop, "y1": ybot,
        "width": x1 - x0 + 1, "height": height,
        "peakRowMass": round(peak, 3),
        "bottomRowMass": round(bottom["mass"], 3),
        "bottomMassRatio": round(bottom["mass"] / peak, 3) if peak else None,
        "bottomSpan": bottom["span"],
        "bottomSpanRatio": round(bottom["span"] / peak_span, 3) if peak_span else None,
        "bottomSolid": bottom["solid"],
        "bottomSolidity": round(bottom["solid"] / bottom["span"], 3) if bottom["span"] else 0.0,
        "opaqueRun": best,
        "opaqueRunRatio": round(best / height, 3),
        "rowsTo90PercentPeak": k90,
        "bottomRows": [
            {"y": y, "mass": round(rows[y]["mass"], 2), "solid": rows[y]["solid"]}
            for y in ys[-6:]
        ],
    }


def glyph_metrics(alpha: list[list[float]], comp: dict) -> dict:
    return _row_stats(alpha, comp["x0"], comp["x1"], comp["y0"], comp["y1"])


def span_metrics(alpha: list[list[float]], x0: int, y0: int, x1: int, y1: int) -> dict:
    """Metrics over a merged column/row span (used for the % unit, 3 pieces)."""
    return _row_stats(alpha, x0, x1, y0, y1)


def evaluate_round_digit(metrics: dict) -> tuple[bool, list[str]]:
    t = THRESHOLDS["roundDigit"]
    reasons = []
    if metrics["bottomMassRatio"] is not None and metrics["bottomMassRatio"] > t["bottomMassRatioMax"]:
        reasons.append(
            f"bottomMassRatio {metrics['bottomMassRatio']} > {t['bottomMassRatioMax']} (cut chord instead of tapered arc)"
        )
    if metrics["opaqueRunRatio"] > t["opaqueRunPerHeightMax"]:
        reasons.append(
            f"opaqueRunRatio {metrics['opaqueRunRatio']} > {t['opaqueRunPerHeightMax']} (wide opaque bottom edge)"
        )
    if metrics["bottomSolidity"] > t["bottomSolidityMax"]:
        reasons.append(
            f"bottomSolidity {metrics['bottomSolidity']} > {t['bottomSolidityMax']} (bottom edge is solid ink)"
        )
    return len(reasons) == 0, reasons


def evaluate_hard_cut(metrics: dict) -> tuple[bool, list[str]]:
    """Size-independent hard-cut test for smaller healthy controls."""
    t = THRESHOLDS["smallControl"]
    reasons = []
    if metrics["opaqueRunRatio"] > t["opaqueRunPerHeightMax"]:
        reasons.append(
            f"opaqueRunRatio {metrics['opaqueRunRatio']} > {t['opaqueRunPerHeightMax']}"
        )
    if metrics["bottomSolidity"] > t["bottomSolidityMax"]:
        reasons.append(f"bottomSolidity {metrics['bottomSolidity']} > {t['bottomSolidityMax']}")
    return len(reasons) == 0, reasons


def cluster_rows(comps: list[dict], tol_ratio: float = 0.35) -> list[list[dict]]:
    rows: list[dict] = []
    for c in sorted(comps, key=lambda c: (c["y0"] + c["y1"]) / 2):
        cy = (c["y0"] + c["y1"]) / 2
        ch = c["y1"] - c["y0"] + 1
        placed = False
        for row in rows:
            if abs(cy - row["cy"]) <= tol_ratio * min(ch, row["h"]):
                row["comps"].append(c)
                row["cy"] = statistics.mean((x["y0"] + x["y1"]) / 2 for x in row["comps"])
                placed = True
                break
        if not placed:
            rows.append({"cy": cy, "h": ch, "comps": [c]})
    rows.sort(key=lambda r: r["cy"])
    return [sorted(r["comps"], key=lambda c: c["x0"]) for r in rows]


def cluster_in_row(comps: list[dict], gap_px: int) -> list[list[dict]]:
    comps = sorted(comps, key=lambda c: c["x0"])
    clusters: list[list[dict]] = [[comps[0]]]
    for c in comps[1:]:
        if c["x0"] - clusters[-1][-1]["x1"] > gap_px:
            clusters.append([c])
        else:
            clusters[-1].append(c)
    return clusters


def mcost_glyph_clusters(roi: dict, min_abs_x: float) -> list[list[dict]]:
    """15 DIP model-cost glyphs: right-aligned amounts, grouped per amount."""
    alpha = roi["alpha"]
    w = roi["width"]
    bx = roi["box"][0]
    comps = [
        c for c in components(roi)
        # mcost digits are 24 px tall at 225%; the 20-21 px glyphs elsewhere on
        # the right (header stamp, total row) are excluded by this band.
        if 22 <= (c["y1"] - c["y0"] + 1) <= 27
        and (bx + c["x1"]) >= min_abs_x
        and (c["x1"] - c["x0"] + 1) <= 30
    ]
    comps = normalize_components(comps, roi)
    clusters: list[list[dict]] = []
    for row in cluster_rows(comps):
        clusters.extend(cluster_in_row(row, gap_px=32))
    return clusters


def _abs_bbox(comp: dict, box: tuple[int, int, int, int]) -> list[int]:
    return [box[0] + comp["x0"], box[1] + comp["y0"], box[0] + comp["x1"], box[1] + comp["y1"]]


def _chars_of(text: str) -> list[str]:
    return [ch for ch in text if ch != "."]


def _classify_char(ch: str) -> str:
    if ch in ROUND_DIGITS:
        return "round-digit"
    if ch in FLAT_DIGITS:
        return "flat-base-digit"
    if ch == "¥":
        return "currency-prefix"
    return "other"


def select_panel_comps(roi: dict, expected_count: int | None = None) -> list[dict]:
    comps = [
        c for c in components(roi)
        if 38 <= (c["y1"] - c["y0"] + 1) <= 60
        and (c["x1"] - c["x0"] + 1) >= 6
        and c["area"] >= 120
    ]
    return normalize_components(comps, roi)


def analyze_panel(im: Image.Image, kind: str, theme: str, role: str, scale: float = 2.25) -> dict:
    """Analyse one panel screenshot (Kimi managed or DeepSeek four)."""
    W, H = im.size
    box = (round(39 * scale), round(H * 0.09), round(393 * scale), round(H * 0.93))
    dark_ink = theme == "light"  # dark ink on light paper in the light theme
    roi = alpha_map(im, box, dark_ink)
    alpha = roi["alpha"]
    bx, by = box[0], box[1]
    result: dict = {
        "role": role, "kind": kind, "theme": theme, "size": [W, H],
        "analysisBox": list(box), "paperLuma": roi["bgLuma"], "inkLuma": roi["inkLuma"],
        "checks": [], "controls": [], "otherGlyphs": [], "units": [], "smallTextControls": [],
        "errors": [],
    }

    all_big = select_panel_comps(roi)
    clusters: list[list[dict]] = []
    for row in cluster_rows(all_big):
        clusters.extend(cluster_in_row(row, gap_px=32))

    if kind == "kimi-managed":
        targets = KIMI_TARGETS
    elif kind == "kimi-all-three":
        targets = KIMI_TARGETS
    elif kind == "deepseek-four":
        targets = DEEPSEEK_TARGETS
    else:
        raise ValueError(f"unknown panel kind: {kind}")

    if len(clusters) != len(targets):
        result["errors"].append(
            f"expected {len(targets)} big-number readouts, found {len(clusters)}"
        )
        return result

    for target, cluster in zip(targets, clusters):
        text = target["text"]
        chars = _chars_of(text)
        if len(cluster) != len(chars):
            result["errors"].append(
                f"readout {target['key']}: {len(cluster)} big glyph components for {text!r} ({len(chars)} non-dot glyphs)"
            )
            continue
        group_info = {
            "key": target["key"], "label": target["label"], "text": text,
            "bbox": [
                bx + min(c["x0"] for c in cluster), by + min(c["y0"] for c in cluster),
                bx + max(c["x1"] for c in cluster), by + max(c["y1"] for c in cluster),
            ],
            "glyphs": [],
        }
        for idx, (ch, comp) in enumerate(zip(chars, cluster)):
            metrics = glyph_metrics(alpha, comp)
            cls = _classify_char(ch)
            entry = {
                "id": f"{role}:{target['key']}:{idx}:{ch}",
                "role": role, "theme": theme, "readout": target["key"], "label": target["label"],
                "text": text, "char": ch, "charIndex": idx, "charClass": cls,
                "bbox": _abs_bbox(comp, box), "metrics": metrics,
            }
            group_info["glyphs"].append({"char": ch, "class": cls, "bbox": entry["bbox"]})
            if cls == "round-digit":
                passed, reasons = evaluate_round_digit(metrics)
                entry.update({"criterion": "roundDigit", "pass": passed, "reasons": reasons})
                result["checks"].append(entry)
            else:
                entry.update({
                    "criterion": "none",
                    "pass": None,
                    "note": "flat foot / 2 base / 7 diagonal / currency stem: flat bottom by design, not a clipping target",
                })
                result["otherGlyphs"].append(entry)
        result.setdefault("groups", []).append(group_info)

    # ---- num-unit "%" controls for the Kimi readouts ----
    if kind in ("kimi-managed", "kimi-all-three") and not result["errors"]:
        big_cluster_x1 = {
            target["key"]: bx + max(c["x1"] for c in cluster)
            for target, cluster in zip(targets, clusters)
        }
        big_cluster_y = {
            target["key"]: (by + min(c["y0"] for c in cluster), by + max(c["y1"] for c in cluster))
            for target, cluster in zip(targets, clusters)
        }
        for target in targets:
            key = target["key"]
            after_x = big_cluster_x1[key]
            y0a, y1a = big_cluster_y[key]
            unit_comps = []
            for c in components(roi):
                ax0, ay0 = bx + c["x0"], by + c["y0"]
                ax1, ay1 = bx + c["x1"], by + c["y1"]
                if ax0 >= after_x + 3 and ax1 <= after_x + 80 and ay0 >= y0a - 4 and ay1 <= y1a + 6:
                    unit_comps.append(c)
            if not unit_comps:
                result["errors"].append(f"num-unit '%' for {key} not found right of the digits")
                continue
            ux0 = min(c["x0"] for c in unit_comps)
            ux1 = max(c["x1"] for c in unit_comps)
            uy0 = min(c["y0"] for c in unit_comps)
            uy1 = max(c["y1"] for c in unit_comps)
            m = span_metrics(alpha, ux0, uy0, ux1, uy1)
            passed, reasons = evaluate_hard_cut(m)
            result["units"].append({
                "id": f"{role}:{key}:unit-percent",
                "role": role, "theme": theme, "annotation": "% unit (num-unit, 15 DIP Medium)",
                "readout": key, "label": target["label"], "text": "%",
                "bbox": [bx + ux0, by + uy0, bx + ux1, by + uy1],
                "pieces": len(unit_comps), "metrics": m,
                "criterion": "smallControl(hardCut)", "pass": passed, "reasons": reasons,
            })
        # ---- small text scan controls (row-value / stamp / extra-usage value) ----
        for c in components(roi):
            h = c["y1"] - c["y0"] + 1
            ax0 = bx + c["x0"]
            if 19 <= h <= 23 and ax0 >= 600:
                m = glyph_metrics(alpha, c)
                passed, reasons = evaluate_hard_cut(m)
                result["smallTextControls"].append({
                    "id": f"{role}:small:x{ax0}:y{by + c['y0']}",
                    "role": role, "theme": theme,
                    "bbox": _abs_bbox(c, box), "metrics": m,
                    "criterion": "smallControl(hardCut)", "pass": passed, "reasons": reasons,
                })

    # ---- mcost controls for DeepSeek four ----
    if kind == "deepseek-four" and not result["errors"]:
        mc = mcost_glyph_clusters(roi, min_abs_x=round(W * 0.68))
        if len(mc) != len(MCOST_TEXTS):
            result["errors"].append(f"expected {len(MCOST_TEXTS)} model-cost amounts, found {len(mc)}")
        else:
            for text, cluster in zip(MCOST_TEXTS, mc):
                chars = _chars_of(text)
                if len(cluster) != len(chars):
                    result["errors"].append(
                        f"model cost {text!r}: {len(cluster)} components, expected {len(chars)}"
                    )
                    continue
                for idx, (ch, comp) in enumerate(zip(chars, cluster)):
                    cls = _classify_char(ch)
                    if cls != "round-digit":
                        continue
                    m = glyph_metrics(alpha, comp)
                    passed, reasons = evaluate_hard_cut(m)
                    result["controls"].append({
                        "id": f"{role}:mcost:{text}:{idx}:{ch}",
                        "role": role, "theme": theme, "annotation": f"model cost {text} (mcost, 15 DIP SemiBold)",
                        "text": text, "char": ch, "charIndex": idx, "charClass": cls,
                        "bbox": _abs_bbox(comp, box), "metrics": m,
                        "criterion": "smallControl(hardCut)", "pass": passed, "reasons": reasons,
                    })

    return result


# ---------------------------------------------------------------------------
# Independent FreeType reference rendering (font self-test / calibration)
# ---------------------------------------------------------------------------

def _font_dir() -> Path:
    return Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"


def render_font_reference(text: str, size_px: float, font_file: str = "seguisb.ttf", supersample: int = 4):
    path = _font_dir() / font_file
    if not path.exists():
        return None
    big = ImageFont.truetype(str(path), size=int(round(size_px * supersample)))
    canvas = Image.new(
        "L",
        (int(big.getlength(text)) + 40 * supersample, int(size_px * supersample * 1.8)),
        255,
    )
    ImageDraw.Draw(canvas).text((10 * supersample, 10 * supersample), text, font=big, fill=0)
    small = canvas.resize((canvas.width // supersample, canvas.height // supersample), Image.Resampling.LANCZOS)
    return small.convert("RGB")


def analyze_font_reference() -> dict:
    """Render the same Segoe UI Semibold strings through FreeType (Pillow).

    This is an independent, unclipped rendering used to show that the criteria
    accept natural typography. It is a self-test, not the pass/fail evidence for
    the app (which always comes from the screenshots).
    """
    font_file = "seguisb.ttf"
    if not (_font_dir() / font_file).exists():
        alt = "segoeuib.ttf"
        if not (_font_dir() / alt).exists():
            return {"available": False, "note": "Segoe UI Semibold/Bold font file not found in WINDIR\\Fonts"}
        font_file = alt
    out = {
        "available": True, "fontFile": font_file,
        "renderer": "Pillow/FreeType, 4x supersample then Lanczos downscale",
        "sizes": [
            {"label": "num 30 DIP at 225%", "sizePx": 67.5, "strings": REF_STRINGS_NUM},
            {"label": "mcost 15 DIP at 225%", "sizePx": 33.75, "strings": REF_STRINGS_MCOST},
            {"label": "secondary 16 DIP at 225%", "sizePx": 36.0, "strings": ["73"]},
        ],
        "checks": [],
    }
    for spec in out["sizes"]:
        for text in spec["strings"]:
            im = render_font_reference(text, spec["sizePx"], font_file)
            if im is None:
                continue
            roi = alpha_map(im, (0, 0, im.width, im.height), True)
            comps = select_panel_comps(roi) if spec["sizePx"] > 50 else [
                c for c in components(roi) if 20 <= (c["y1"] - c["y0"] + 1) <= 40
            ]
            comps = normalize_components(comps, roi)
            clusters = cluster_in_row(comps, gap_px=40) if comps else []
            chars = _chars_of(text)
            if len(clusters) != 1 or len(clusters[0]) != len(chars):
                out["checks"].append({
                    "text": text, "sizePx": spec["sizePx"], "error":
                        f"reference segmentation produced {sum(len(c) for c in clusters)} components for {len(chars)} glyphs"
                })
                continue
            for idx, (ch, comp) in enumerate(zip(chars, clusters[0])):
                if ch not in ROUND_DIGITS:
                    continue
                m = glyph_metrics(roi["alpha"], comp)
                if spec["sizePx"] > 50:
                    passed, reasons = evaluate_round_digit(m)
                    criterion = "roundDigit"
                else:
                    passed, reasons = evaluate_hard_cut(m)
                    criterion = "smallControl(hardCut)"
                out["checks"].append({
                    "text": text, "sizePx": spec["sizePx"], "char": ch, "charIndex": idx,
                    "bbox": [comp["x0"], comp["y0"], comp["x1"], comp["y1"]],
                    "metrics": m, "criterion": criterion, "pass": passed, "reasons": reasons,
                })
    out["roundDigits"] = len(out["checks"])
    out["allPass"] = all(c.get("pass") for c in out["checks"]) and len(out["checks"]) > 0
    return out
