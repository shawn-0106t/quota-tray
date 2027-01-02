"""Segmented-control label ink centring checks for the S12 settings screenshots.

Geometry comes from the XAML layout in DIPs, converted with the 225% scale:

* Window 404 DIP wide; card margin 28 DIP, 1 DIP border, pane margin 14 DIP
  -> the seg track starts at 43 DIP with a width of 318 DIP.
* ``Border.seg-track`` padding 3 DIP; two tracks: Theme has 3 equal columns,
  Refresh interval 4; ``ColumnSpacing=2`` DIP; each ``Border.seg-cell`` is
  30 DIP high, corner radius 8 DIP, 1 DIP border.

The track top is detected from pixels (SegTrackBrush band), then cell
rectangles are computed analytically. The active cell's purple ring is detected
in each cell's border band and its bounding box must match the computed cell
(guards against layout drift). Label ink is every interior pixel darker/lighter
than the cell background by >= 40 luma; for the active cell the interior is the
cell's rounded rectangle eroded by 4 px, which excludes the 1 DIP ring and its
antialiasing without clipping centred text.

Panel provider tabs (``TextBlock.seg-item`` with explicit
HorizontalAlignment/VerticalAlignment=Center) are measured from the same panel
screenshots and supply the in-product reference for dx/dy/topOffset/bottomOffset,
separating labels with descenders ("DeepSeek", "System", "Light") from those
without.
"""

from __future__ import annotations

from statistics import mean

from PIL import Image

SETTINGS_WINDOW_DIP = 404.0
PANEL_WINDOW_DIP = 424.0
SETTINGS_TRACK_LEFT_DIP = 28.0 + 1.0 + 14.0       # card margin + border + pane margin
SETTINGS_TRACK_WIDTH_DIP = 318.0                  # 404 - 2*28 - 2*1 - 2*14
PANEL_TRACK_LEFT_DIP = 28.0 + 1.0 + 14.0          # card is centred: (424-368)/2 = 28
PANEL_TRACK_WIDTH_DIP = 338.0                     # 368 - 2*1 - 2*14
TRACK_PAD_DIP = 3.0
COL_GAP_DIP = 2.0
CELL_HEIGHT_DIP = 30.0
CELL_RADIUS_DIP = 8.0

TRACK_RGB = {"light": (241, 240, 236), "dark": (38, 38, 36)}
RING_RGB = {"light": (125, 97, 166), "dark": (157, 136, 188)}

LABELS_THEME = [
    {"label": "System", "descender": True},
    {"label": "Light", "descender": True},
    {"label": "Dark", "descender": False},
]
LABELS_INTERVAL = [
    {"label": "1 min", "descender": False},
    {"label": "5 min", "descender": False},
    {"label": "10 min", "descender": False},
    {"label": "30 min", "descender": False},
]
PANEL_TABS = [
    {"label": "Kimi", "descender": False},
    {"label": "DeepSeek", "descender": True},
]

TOLERANCE = {
    "dxMaxPx": 2.5,            # |ink bbox centre x - cell centre x|
    "dyFromReferenceMaxPx": 2.0,  # |dy - expected dy for this descender class|
    "topOffsetFromReferenceMaxPx": 2.0,
    "ringCenterMaxPx": 2.5,    # active ring bbox centre vs computed cell centre
    "ringSizeMaxPx": 3.0,
}


def near(c, t, tol=8) -> bool:
    return all(abs(c[i] - t[i]) <= tol for i in range(3))


def find_track_bands(im: Image.Image, theme: str, min_cols: int = 100, min_rows: int = 20) -> list[dict]:
    w, h = im.size
    px = im.load()
    target = TRACK_RGB[theme]
    rows = []
    for y in range(h):
        count = 0
        for x in range(w):
            if near(px[x, y], target, 7):
                count += 1
        if count >= min_cols:
            rows.append(y)
    bands: list[dict] = []
    for y in rows:
        if bands and y == bands[-1]["y1"] + 1:
            bands[-1]["y1"] = y
            bands[-1]["rows"] += 1
        else:
            bands.append({"y0": y, "y1": y, "rows": 1})
    return [b for b in bands if b["rows"] >= min_rows]


def cell_rects(track_y0: float, n: int, scale: float, track_left_dip: float, track_width_dip: float) -> list[dict]:
    inner_left = (track_left_dip + TRACK_PAD_DIP) * scale
    inner_w = (track_width_dip - 2 * TRACK_PAD_DIP) * scale
    gap = COL_GAP_DIP * scale
    cw = (inner_w - gap * (n - 1)) / n
    top = track_y0 + TRACK_PAD_DIP * scale
    h = CELL_HEIGHT_DIP * scale
    return [
        {"index": i, "x": inner_left + i * (cw + gap), "y": top, "w": cw, "h": h,
         "cx": inner_left + i * (cw + gap) + cw / 2.0, "cy": top + h / 2.0}
        for i in range(n)
    ]


def inside_eroded_round_rect(px: float, py: float, x: float, y: float, w: float, h: float,
                             radius: float, erosion: float) -> bool:
    """True when pixel centre (px+0.5, py+0.5) lies inside the rounded rect eroded by ``erosion``."""
    cx = px + 0.5
    cy = py + 0.5
    dx = min(cx - x, x + w - cx)
    dy = min(cy - y, y + h - cy)
    if dx <= erosion or dy <= erosion:
        return False
    if dx < radius and dy < radius:
        ox = radius - dx
        oy = radius - dy
        return ox * ox + oy * oy <= (radius - erosion) ** 2
    return True


def _ring_like(rgb, theme: str) -> bool:
    r, g, b = rgb[:3]
    tr, tg, tb = RING_RGB[theme]
    dist2 = (r - tr) ** 2 + (g - tg) ** 2 + (b - tb) ** 2
    return dist2 <= 80 ** 2 and (b - r) >= 12 and (r - g) >= 4


def _text_purple_fringe(rgb) -> bool:
    """Exclude leftover ring-coloured antialias fringes from the ink mask."""
    r, g, b = rgb[:3]
    return (r - g) >= 5 and (b - r) >= 9


def active_ring_for_cells(im: Image.Image, cells: list[dict], scale: float, theme: str) -> dict:
    """Locate the purple active-cell ring and decide which computed cell it belongs to.

    Returns {"cellIndex": int|None, "ringBBox": ..., "counts": [...], "delta": ...}.
    """
    w, h = im.size
    px = im.load()
    radius = CELL_RADIUS_DIP * scale
    counts = []
    boxes = []
    for cell in cells:
        x0 = int(cell["x"]) - 3
        y0 = int(cell["y"]) - 3
        x1 = int(cell["x"] + cell["w"]) + 3
        y1 = int(cell["y"] + cell["h"]) + 3
        xs, ys = [], []
        for y in range(max(0, y0), min(h - 1, y1) + 1):
            for x in range(max(0, x0), min(w - 1, x1) + 1):
                if inside_eroded_round_rect(x, y, cell["x"], cell["y"], cell["w"], cell["h"], radius, 2.5):
                    continue  # interior, not the border band
                if _ring_like(px[x, y], theme):
                    xs.append(x)
                    ys.append(y)
        counts.append(len(xs))
        boxes.append({
            "count": len(xs),
            "bbox": [min(xs), min(ys), max(xs), max(ys)] if xs else None,
        })
    best_index = max(range(len(cells)), key=lambda i: counts[i]) if counts else None
    if best_index is None or counts[best_index] < 60:
        return {"cellIndex": None, "counts": counts, "boxes": boxes}
    box = boxes[best_index]["bbox"]
    ring_cx = (box[0] + box[2]) / 2.0
    ring_cy = (box[1] + box[3]) / 2.0
    cell = cells[best_index]
    return {
        "cellIndex": best_index,
        "ringBBox": box,
        "ringCenter": [round(ring_cx, 2), round(ring_cy, 2)],
        "ringSize": [box[2] - box[0] + 1, box[3] - box[1] + 1],
        "counts": counts,
        "boxes": boxes,
        "centerDeltaPx": [round(ring_cx - cell["cx"], 2), round(ring_cy - cell["cy"], 2)],
        "sizeDeltaPx": [round((box[2] - box[0] + 1) - cell["w"], 2), round((box[3] - box[1] + 1) - cell["h"], 2)],
    }


def measure_label(im: Image.Image, cell: dict, active: bool, scale: float, theme: str,
                  descender: bool) -> dict:
    w, h = im.size
    px = im.load()
    radius = CELL_RADIUS_DIP * scale
    erosion = 4.0 if active else 2.0
    samples: list[tuple[int, int, int]] = []
    interior: list[tuple[int, int, int, tuple[int, int, int]]] = []
    x_lo = max(0, int(cell["x"]) - 1)
    x_hi = min(w - 1, int(cell["x"] + cell["w"]) + 1)
    y_lo = max(0, int(cell["y"]) - 1)
    y_hi = min(h - 1, int(cell["y"] + cell["h"]) + 1)
    for y in range(y_lo, y_hi + 1):
        for x in range(x_lo, x_hi + 1):
            if inside_eroded_round_rect(x, y, cell["x"], cell["y"], cell["w"], cell["h"], radius, erosion):
                rgb = px[x, y][:3]
                samples.append(rgb)
                interior.append((x, y, rgb))
    if not samples:
        raise ValueError("empty cell interior")
    bg = max(set(samples), key=samples.count)
    bg_luma = 0.2126 * bg[0] + 0.7152 * bg[1] + 0.0722 * bg[2]
    dark_ink = bg_luma > 128
    ink = []
    for x, y, rgb in interior:
        if _text_purple_fringe(rgb):
            continue
        luma = 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2]
        contrast = (bg_luma - luma) if dark_ink else (luma - bg_luma)
        if contrast >= 40.0:
            ink.append((x, y))
    if not ink:
        raise ValueError("no ink pixels found in cell")
    xs = [p[0] for p in ink]
    ys = [p[1] for p in ink]
    bbox = [min(xs), min(ys), max(xs), max(ys)]
    center = [round((bbox[0] + bbox[2]) / 2.0, 2), round((bbox[1] + bbox[3]) / 2.0, 2)]
    return {
        "cellRect": [round(cell["x"], 2), round(cell["y"], 2), round(cell["w"], 2), round(cell["h"], 2)],
        "cellCenter": [round(cell["cx"], 2), round(cell["cy"], 2)],
        "selected": active,
        "descender": descender,
        "inkBBox": bbox,
        "inkCenter": center,
        "inkPixels": len(ink),
        "dxPx": round(center[0] - cell["cx"], 2),
        "dyPx": round(center[1] - cell["cy"], 2),
        "topOffsetPx": round(bbox[1] - cell["cy"], 2),
        "bottomOffsetPx": round(bbox[3] - cell["cy"], 2),
        "bg": list(bg),
        "darkInk": dark_ink,
        "erosionPx": erosion,
    }


def measure_track(im: Image.Image, theme: str, scale: float, track: dict, n: int,
                  label_defs: list[dict], track_left_dip: float, track_width_dip: float,
                  role: str) -> dict:
    cells = cell_rects(track["y0"], n, scale, track_left_dip, track_width_dip)
    ring = active_ring_for_cells(im, cells, scale, theme)
    active_index = ring.get("cellIndex")
    errors: list[str] = []
    if active_index is None:
        errors.append(f"{role}: no active ring found in track starting at y={track['y0']}")
        # fall back to background-based selection
        for cell in cells:
            try:
                probe = measure_label(im, cell, False, scale, theme, False)
                if probe["bg"] == [255, 255, 255] or probe["bg"] == [58, 58, 55]:
                    active_index = cell["index"]
                    break
            except ValueError:
                pass
    if active_index is None:
        errors.append(f"{role}: could not infer active cell for track y={track['y0']}")
    elif ring.get("ringBBox"):
        if abs(ring["centerDeltaPx"][0]) > TOLERANCE["ringCenterMaxPx"] or abs(ring["centerDeltaPx"][1]) > TOLERANCE["ringCenterMaxPx"]:
            errors.append(
                f"{role}: active ring centre off computed cell by {ring['centerDeltaPx']} px at track y={track['y0']}"
            )
        if abs(ring["sizeDeltaPx"][0]) > TOLERANCE["ringSizeMaxPx"] or abs(ring["sizeDeltaPx"][1]) > TOLERANCE["ringSizeMaxPx"]:
            errors.append(
                f"{role}: active ring size differs from computed cell by {ring['sizeDeltaPx']} px at track y={track['y0']}"
            )
    labels = []
    for cell, label_def in zip(cells, label_defs):
        active = cell["index"] == active_index
        measured = measure_label(im, cell, active, scale, theme, label_def["descender"])
        labels.append({"label": label_def["label"], **measured})
    return {
        "trackY0": track["y0"], "trackY1": track["y1"], "columns": n,
        "activeCellIndex": active_index, "ring": ring, "labels": labels, "errors": errors,
    }


def analyze_settings(im: Image.Image, theme: str, role: str, scale: float = 2.25,
                     expected_selected: dict | None = None) -> dict:
    W, H = im.size
    out: dict = {"role": role, "kind": "settings", "theme": theme, "size": [W, H], "scale": scale,
                 "tracks": [], "errors": []}
    if expected_selected:
        out["expectedSelected"] = expected_selected
    expected_w = SETTINGS_WINDOW_DIP * scale
    if abs(W - expected_w) > 1.5:
        out["errors"].append(f"{role}: width {W} px does not match 404 DIP at {scale}x ({expected_w:.1f} px)")
        return out
    bands = find_track_bands(im, theme)
    if len(bands) != 2:
        out["errors"].append(f"{role}: expected 2 seg-track bands, found {len(bands)}")
        return out
    specs = [(3, LABELS_THEME), (4, LABELS_INTERVAL)]
    for band, (n, defs) in zip(bands, specs):
        band_px = band["y1"] - band["y0"] + 1
        if not (0.80 * 36 * scale <= band_px <= 1.25 * 36 * scale):
            out["errors"].append(f"{role}: unexpected track band height {band_px} px")
            continue
        track = measure_track(im, theme, scale, band, n, defs, SETTINGS_TRACK_LEFT_DIP,
                              SETTINGS_TRACK_WIDTH_DIP, role)
        for label in track["labels"]:
            label["group"] = "theme" if n == 3 else "refresh-interval"
        out["tracks"].append(track)
        out["errors"].extend(track["errors"])
    if expected_selected:
        for track in out["tracks"]:
            group = "theme" if track["columns"] == 3 else "refresh-interval"
            expected = expected_selected.get(group)
            if not expected:
                continue
            index = track.get("activeCellIndex")
            actual = track["labels"][index]["label"] if index is not None else None
            if actual != expected:
                out["errors"].append(
                    f"{role}: active ring for {group} is on '{actual}' but manifest expects '{expected}'"
                )
    return out


def analyze_panel_tabs(im: Image.Image, theme: str, role: str, scale: float = 2.25) -> dict:
    W, H = im.size
    out: dict = {"role": role, "kind": "panel-tabs-reference", "theme": theme, "size": [W, H],
                 "scale": scale, "labels": [], "errors": []}
    bands = find_track_bands(im, theme)
    if len(bands) != 1:
        out["errors"].append(f"{role}: expected 1 provider-tab track band, found {len(bands)}")
        return out
    band = bands[0]
    band_px = band["y1"] - band["y0"] + 1
    if not (0.80 * 36 * scale <= band_px <= 1.25 * 36 * scale):
        out["errors"].append(f"{role}: unexpected provider-tab band height {band_px} px")
        return out
    track = measure_track(im, theme, scale, band, 2, PANEL_TABS, PANEL_TRACK_LEFT_DIP,
                          PANEL_TRACK_WIDTH_DIP, role)
    out["trackY0"] = band["y0"]
    out["trackY1"] = band["y1"]
    out["activeCellIndex"] = track["activeCellIndex"]
    out["ring"] = track["ring"]
    out["labels"] = track["labels"]
    out["errors"].extend(track["errors"])
    return out


def aggregate_reference(panel_analyses: list[dict]) -> dict:
    """Average the centred panel-tab measurements per theme and descender class."""
    agg: dict = {}
    for panel in panel_analyses:
        theme = panel["theme"]
        for label in panel.get("labels", []):
            cls = "descender" if label["descender"] else "no-descender"
            bucket = agg.setdefault(theme, {}).setdefault(cls, []).append({
                "role": panel["role"], "label": label["label"],
                "dxPx": label["dxPx"], "dyPx": label["dyPx"],
                "topOffsetPx": label["topOffsetPx"], "bottomOffsetPx": label["bottomOffsetPx"],
            })
    summary: dict = {}
    for theme, classes in agg.items():
        tsummary = {}
        for cls, rows in classes.items():
            tsummary[cls] = {
                "n": len(rows),
                "dxPx": round(mean(r["dxPx"] for r in rows), 2),
                "dyPx": round(mean(r["dyPx"] for r in rows), 2),
                "topOffsetPx": round(mean(r["topOffsetPx"] for r in rows), 2),
                "bottomOffsetPx": round(mean(r["bottomOffsetPx"] for r in rows), 2),
                "samples": rows,
            }
        summary[theme] = tsummary
    return summary


def evaluate_settings_labels(settings_analyses: list[dict], ref_summary: dict) -> list[dict]:
    checks: list[dict] = []
    for analysis in settings_analyses:
        theme = analysis["theme"]
        role = analysis["role"]
        ref_theme = ref_summary.get(theme, {})
        ref_no = ref_theme.get("no-descender")
        ref_desc = ref_theme.get("descender")
        for track in analysis.get("tracks", []):
            for label in track["labels"]:
                reasons: list[str] = []
                if ref_no is None or ref_desc is None:
                    reasons.append(f"missing panel-tab reference for theme {theme}")
                    expected_dy = None
                    expected_top = None
                else:
                    expected_dy = (ref_desc if label["descender"] else ref_no)["dyPx"]
                    expected_top = round((ref_no["topOffsetPx"] + ref_desc["topOffsetPx"]) / 2.0, 2)
                dx = label["dxPx"]
                dy = label["dyPx"]
                top = label["topOffsetPx"]
                if abs(dx) > TOLERANCE["dxMaxPx"]:
                    reasons.append(f"horizontal offset {dx:+.2f} px exceeds +/-{TOLERANCE['dxMaxPx']} px")
                if expected_dy is not None:
                    dy_adj = round(dy - expected_dy, 2)
                    if abs(dy_adj) > TOLERANCE["dyFromReferenceMaxPx"]:
                        reasons.append(
                            f"vertical offset {dy:+.2f} px differs from the centred-reference value {expected_dy:+.2f} px by {dy_adj:+.2f} px (> {TOLERANCE['dyFromReferenceMaxPx']} px)"
                        )
                    if abs(top - expected_top) > TOLERANCE["topOffsetFromReferenceMaxPx"]:
                        reasons.append(
                            f"ink cap top offset {top:+.2f} px differs from reference {expected_top:+.2f} px (> {TOLERANCE['topOffsetFromReferenceMaxPx']} px)"
                        )
                checks.append({
                    "id": f"{role}:{label['group']}:{label['label']}",
                    "role": role, "theme": theme, "group": label["group"], "label": label["label"],
                    "selected": label["selected"], "descender": label["descender"],
                    "cellRect": label["cellRect"], "cellCenter": label["cellCenter"],
                    "inkBBox": label["inkBBox"], "inkCenter": label["inkCenter"],
                    "dxPx": dx, "dyPx": dy,
                    "topOffsetPx": top, "bottomOffsetPx": label["bottomOffsetPx"],
                    "expectedDyPx": expected_dy, "expectedTopOffsetPx": expected_top,
                    "dyAdjustedPx": round(dy - expected_dy, 2) if expected_dy is not None else None,
                    "pass": len(reasons) == 0, "reasons": reasons,
                })
    return checks
