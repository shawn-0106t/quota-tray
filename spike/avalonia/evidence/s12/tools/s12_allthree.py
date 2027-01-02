"""FIX2 `--kimi all-three` checks: Weekly secondary card below the primary pair.

Three things are verified from the pixels of a full-window all-three capture:

1. Row separation (review H-2): the primary row's notes/bars end well above the
   secondary card's top hairline and WEEKLY label (a StackPanel stacks the two
   rows; the old Grid put both rows in row 0).
2. Compact 16 DIP Weekly value (review H-1): the round-bottom digit '3' of the
   inline "73" keeps an antialiased bottom edge (same size-independent
   hard-cut test as the mcost controls), and its ink bottom sits clear above
   the secondary progress bar. The layout probe reports value-box-bottom ->
   bar-top = 7.111 DIP; the ink bottom is above the box bottom by the glyph's
   descent space, so the expected ink-bottom -> bar-top clear gap is larger
   (about 9.3 DIP, measured). The '7' is a flat-footed/diagonal digit whose
   dark-theme natural bottom solidity is 0.80, so the clip criterion is applied
   to the round '3' only and the '7' metrics are reported for reference.
3. Secondary card geometry: window height 608.0 DIP (954x1368 px), secondary
   block height 50.222 DIP + 10 DIP QuotaHost bottom margin = 60.222 DIP
   between the secondary top hairline and the next (cache) hairline, and the
   Weekly bar is 4 DIP high with a 73 % accent fill.

All anchors (hairlines, accent bar bands, text components) are detected from
pixels; no fixed y coordinates are hardcoded.
"""

from __future__ import annotations

from PIL import Image

import s12_glyph as glyph

EXPECTED = {
    "windowHeightDip": 608.0,
    "secondaryCardHeightDip": 50.222,
    "quotaHostBottomMarginDip": 10.0,
    "weeklyValueBoxToBarGapDip": 7.111,
    "weeklyBarFillFraction": 0.73,
    "weeklyBarHeightDip": 4.0,
}

THRESHOLDS = {
    "windowHeightToleranceDip": 1.0,
    "secondaryCardHeightToleranceDip": 1.0,
    "primaryNotesToSecondaryMinGapDip": 4.0,
    "weeklyValueInkToBarMinClearGapDip": 6.0,
    "weeklyBarFillTolerance": 0.03,
    "weeklyBarHeightToleranceDip": 0.5,
}

CONTENT_LEFT_DIP = 43.0
CONTENT_WIDTH_DIP = 338.0


def _luma(rgb) -> float:
    return 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2]


def find_hairline_bands(im: Image.Image, theme: str, scale: float) -> list[dict]:
    """Rows that are mostly the neutral HairBrush hairline colour across the content width."""
    W, H = im.size
    px = im.load()
    cx0 = int(round(CONTENT_LEFT_DIP * scale))
    cx1 = int(round((CONTENT_LEFT_DIP + CONTENT_WIDTH_DIP) * scale)) - 1
    paper = _luma(px[(cx0 + cx1) // 2, int(round(H * 0.09)) + 8][:3])
    if theme == "dark":
        lo, hi = paper + 18.0, paper + 45.0
    else:
        lo, hi = paper - 45.0, paper - 18.0
    rows = []
    for y in range(H):
        count = 0
        for x in range(cx0, cx1 + 1):
            r, g, b = px[x, y][:3]
            if max(r, g, b) - min(r, g, b) <= 6 and lo <= _luma((r, g, b)) <= hi:
                count += 1
        if count >= 500:
            rows.append(y)
    bands: list[dict] = []
    for y in rows:
        if bands and y == bands[-1]["y1"] + 1:
            bands[-1]["y1"] = y
        else:
            bands.append({"y0": y, "y1": y})
    return bands


def find_accent_bar_bands(im: Image.Image) -> list[dict]:
    """Horizontal rows containing accent-coloured (purple) runs; grouped into bands."""
    W, H = im.size
    px = im.load()
    rows = []
    for y in range(H):
        runs = []
        start = None
        for x in range(W):
            r, g, b = px[x, y][:3]
            purple = (r - g) >= 12 and (b - r) >= 15
            if purple and start is None:
                start = x
            elif not purple and start is not None:
                if x - start >= 6:
                    runs.append([start, x - 1])
                start = None
        if start is not None and W - start >= 6:
            runs.append([start, W - 1])
        if runs:
            rows.append((y, runs))
    bands: list[dict] = []
    for y, runs in rows:
        if bands and y == bands[-1]["y1"] + 1:
            bands[-1]["y1"] = y
            bands[-1]["rows"].append(runs)
        else:
            bands.append({"y0": y, "y1": y, "rows": [runs]})
    for band in bands:
        band["midRuns"] = band["rows"][len(band["rows"]) // 2]
    return bands


def analyze_all_three(im: Image.Image, role: str, theme: str, scale: float = 2.25) -> dict:
    W, H = im.size
    result = {
        "role": role, "theme": theme, "size": [W, H], "scale": scale,
        "expected": EXPECTED, "thresholds": THRESHOLDS,
        "geometry": {}, "checks": [], "referenceValueGlyphs": [], "errors": [],
    }
    cx0 = int(round(CONTENT_LEFT_DIP * scale))
    cx1 = int(round((CONTENT_LEFT_DIP + CONTENT_WIDTH_DIP) * scale)) - 1
    content_px = CONTENT_WIDTH_DIP * scale
    try:
        roi = glyph.alpha_map(im, (round(39 * scale), round(H * 0.09), round(393 * scale), round(H * 0.93)),
                              theme == "light")
        alpha = roi["alpha"]
        bx0, by0 = roi["box"][0], roi["box"][1]

        def abs_rows_mass(y_abs_lo: int, y_abs_hi: int) -> list[int]:
            x0 = cx0 - bx0
            x1 = cx1 - bx0
            rows = []
            for y_abs in range(y_abs_lo, y_abs_hi + 1):
                y = y_abs - by0
                if 0 <= y < roi["height"]:
                    if sum(alpha[y][x0:x1 + 1]) >= 0.5:
                        rows.append(y_abs)
            return rows

        # --- big-digit clusters to anchor the primary row ---
        comps = glyph.components(roi)
        big = glyph.normalize_components(
            [c for c in comps if 38 <= (c["y1"] - c["y0"] + 1) <= 60 and (c["x1"] - c["x0"] + 1) >= 6 and c["area"] >= 120],
            roi,
        )
        big_clusters = []
        for row in glyph.cluster_rows(big):
            big_clusters.extend(glyph.cluster_in_row(row, gap_px=32))
        if len(big_clusters) != 4:
            raise ValueError(f"expected 4 big-number readouts (31/12/99.5/99.7), found {len(big_clusters)}")
        primary_digits = big_clusters[0] + big_clusters[1]
        primary_digits_bottom = by0 + max(c["y1"] for c in primary_digits)
        primary_digits_top = by0 + min(c["y0"] for c in primary_digits)

        # --- hairlines and accent bars ---
        hairlines = find_hairline_bands(im, theme, scale)
        bars = find_accent_bar_bands(im)
        primary_bars = [
            b for b in bars
            if b["y0"] > primary_digits_top and b["y1"] < primary_digits_bottom + int(round(70 * scale))
        ]
        if len(primary_bars) != 1:
            raise ValueError(f"expected one primary meter-bar band below the 30 DIP digits, found {len(primary_bars)}")
        primary_bar = primary_bars[0]
        if primary_bar["y0"] <= primary_digits_bottom:
            raise ValueError("primary bar starts above the primary digits' ink bottom")
        after_primary = [h for h in hairlines if h["y0"] > primary_bar["y1"] + 2]
        if len(after_primary) < 2:
            raise ValueError("secondary/cache top hairlines not found")
        secondary_top = after_primary[0]
        cache_top = after_primary[1]
        if not (secondary_top["y0"] < cache_top["y0"]):
            raise ValueError("secondary top hairline is not above the cache top hairline")
        weekly_bars = [b for b in bars if b["y0"] > secondary_top["y1"] and b["y1"] < cache_top["y0"]]
        if len(weekly_bars) != 1:
            raise ValueError(f"expected one Weekly bar band inside the secondary card, found {len(weekly_bars)}")
        weekly_bar = weekly_bars[0]

        # --- primary row notes (lowest primary ink before the secondary hairline) ---
        notes_rows = abs_rows_mass(primary_bar["y1"] + 1, secondary_top["y0"] - 1)
        if not notes_rows:
            raise ValueError("primary row notes ink not found between primary bar and secondary hairline")
        notes_top, notes_bottom = notes_rows[0], notes_rows[-1]

        # --- components inside the secondary card above its bar ---
        band_lo, band_hi = secondary_top["y1"] + 1, weekly_bar["y0"] - 1
        band = []
        for c in comps:
            ax0, ay0, ax1, ay1 = bx0 + c["x0"], by0 + c["y0"], bx0 + c["x1"], by0 + c["y1"]
            if ay0 >= band_lo and ay1 <= band_hi:
                band.append((ax0, ay0, ax1, ay1, c))
        label_comps = [b for b in band if b[0] >= cx0 - 4 and b[2] <= cx0 + 95 and 12 <= (b[3] - b[1] + 1) <= 20]
        value_comps = [b for b in band if b[0] >= cx0 + 90 and b[2] <= cx0 + 200 and 20 <= (b[3] - b[1] + 1) <= 32]
        if len(label_comps) < 4:
            raise ValueError(f"WEEKLY label glyphs not found (found {len(label_comps)})")
        if len(value_comps) != 2:
            raise ValueError(f"expected two 16 DIP digits for the Weekly value, found {len(value_comps)}")
        value_comps.sort(key=lambda b: b[0])
        label_top = min(b[1] for b in label_comps)
        label_bottom = max(b[3] for b in label_comps)

        value_entries = []
        for ch, (_, _, _, _, comp) in zip("73", value_comps):
            m = glyph.glyph_metrics(alpha, comp)
            abs_bbox = [bx0 + comp["x0"], by0 + comp["y0"], bx0 + comp["x1"], by0 + comp["y1"]]
            ink_bottom = by0 + m["y1"]
            entry = {"char": ch, "bbox": abs_bbox, "metrics": m, "inkBottomRow": ink_bottom}
            if ch in glyph.ROUND_DIGITS:
                passed, reasons = glyph.evaluate_hard_cut(m)
                entry.update({"criterion": "smallControl(hardCut)", "pass": passed, "reasons": reasons})
            else:
                entry.update({"criterion": "none", "pass": None,
                              "note": "flat-footed/diagonal digit: bottom is solid by design (dark natural solidity 0.80), not a clipping target"})
            value_entries.append(entry)
        round_entry = next(e for e in value_entries if e["char"] in glyph.ROUND_DIGITS)
        value_ink_bottom = max(e["inkBottomRow"] for e in value_entries)
        weekly_bar_runs = weekly_bar["midRuns"]
        if len(weekly_bar_runs) != 1:
            raise ValueError(f"expected one accent fill run in the Weekly bar, found {len(weekly_bar_runs)}")
        fill_x0, fill_x1 = weekly_bar_runs[0]
        fill_px = fill_x1 - fill_x0 + 1
        fill_fraction = fill_px / content_px
        bar_height_px = weekly_bar["y1"] - weekly_bar["y0"] + 1
        bar_height_dip = bar_height_px / scale
        bar_top = weekly_bar["y0"]

        notes_gap_px = secondary_top["y0"] - notes_bottom - 1
        notes_gap_dip = notes_gap_px / scale
        label_gap_px = label_top - notes_bottom - 1
        label_gap_dip = label_gap_px / scale
        value_bar_clear_px = bar_top - value_ink_bottom - 1
        value_bar_edge_px = bar_top - value_ink_bottom
        value_bar_clear_dip = value_bar_clear_px / scale
        value_bar_edge_dip = value_bar_edge_px / scale
        block_span_px = cache_top["y0"] - secondary_top["y0"]
        block_span_dip = block_span_px / scale
        card_height_dip = block_span_dip - EXPECTED["quotaHostBottomMarginDip"]
        window_h_dip = H / scale

        geo = {
            "windowHeightDip": round(window_h_dip, 3),
            "contentLeftPx": cx0, "contentRightPx": cx1,
            "contentWidthPx": round(content_px, 2),
            "primaryDigitsTopRow": primary_digits_top, "primaryDigitsBottomRow": primary_digits_bottom,
            "primaryBarTopRow": primary_bar["y0"], "primaryBarBottomRow": primary_bar["y1"],
            "primaryNotesTopRow": notes_top, "primaryNotesBottomRow": notes_bottom,
            "secondaryTopHairlineRow": secondary_top["y0"], "secondaryTopHairlineBottomRow": secondary_top["y1"],
            "cacheTopHairlineRow": cache_top["y0"],
            "weeklyLabelTopRow": label_top, "weeklyLabelBottomRow": label_bottom,
            "weeklyLabelGlyphCount": len(label_comps),
            "weeklyValueInkBottomRow": value_ink_bottom,
            "weeklyBarTopRow": bar_top, "weeklyBarBottomRow": weekly_bar["y1"],
            "weeklyBarHeightPx": bar_height_px, "weeklyBarHeightDip": round(bar_height_dip, 3),
            "weeklyBarFillX0": fill_x0, "weeklyBarFillX1": fill_x1, "weeklyBarFillPx": fill_px,
            "weeklyBarFillFraction": round(fill_fraction, 4),
            "primaryNotesToSecondaryHairlineClearGapPx": notes_gap_px,
            "primaryNotesToSecondaryHairlineClearGapDip": round(notes_gap_dip, 3),
            "primaryNotesToWeeklyLabelClearGapPx": label_gap_px,
            "primaryNotesToWeeklyLabelClearGapDip": round(label_gap_dip, 3),
            "weeklyValueInkToBarTopClearGapPx": value_bar_clear_px,
            "weeklyValueInkToBarTopClearGapDip": round(value_bar_clear_dip, 3),
            "weeklyValueInkToBarTopEdgeGapPx": value_bar_edge_px,
            "weeklyValueInkToBarTopEdgeGapDip": round(value_bar_edge_dip, 3),
            "secondaryBlockSpanPx": block_span_px, "secondaryBlockSpanDip": round(block_span_dip, 3),
            "secondaryCardHeightDip": round(card_height_dip, 3),
            "expectedValueBoxToBarTopGapDip": EXPECTED["weeklyValueBoxToBarGapDip"],
            "inkVsBoxNote": "ink-bottom -> bar-top is larger than the value-box-bottom -> bar-top probe (7.111 DIP) by the 16 DIP digits' descent space inside the 19.556 DIP value box",
        }
        result["geometry"] = geo

        def add(name: str, passed: bool, reasons: list[str], **metrics):
            result["checks"].append({
                "id": f"{role}:allthree:{name}", "role": role, "theme": theme, "check": name,
                "pass": passed, "reasons": reasons, "metrics": metrics,
            })

        # 1) window height
        ok = abs(window_h_dip - EXPECTED["windowHeightDip"]) <= THRESHOLDS["windowHeightToleranceDip"]
        add("windowHeight", ok,
            [] if ok else [f"window height {window_h_dip:.3f} DIP differs from 608.0 DIP by more than 1.0 DIP"],
            heightDip=round(window_h_dip, 3), expectedDip=EXPECTED["windowHeightDip"], px=H)

        # 2) primary row vs Weekly secondary row separation
        reasons = []
        if notes_gap_px <= 0:
            reasons.append(f"primary notes ink (bottom row {notes_bottom}) reaches or passes the secondary top hairline (row {secondary_top['y0']})")
        if notes_gap_dip < THRESHOLDS["primaryNotesToSecondaryMinGapDip"]:
            reasons.append(f"clear gap {notes_gap_dip:.3f} DIP < {THRESHOLDS['primaryNotesToSecondaryMinGapDip']} DIP")
        if label_top <= notes_bottom:
            reasons.append("WEEKLY label is not below the primary notes ink")
        add("primarySecondaryRowSeparation", len(reasons) == 0, reasons,
            primaryNotesBottomRow=notes_bottom, secondaryTopHairlineRow=secondary_top["y0"],
            clearGapPx=notes_gap_px, clearGapDip=round(notes_gap_dip, 3),
            weeklyLabelTopRow=label_top, notesToWeeklyLabelClearGapPx=label_gap_px,
            notesToWeeklyLabelClearGapDip=round(label_gap_dip, 3), minRequiredDip=THRESHOLDS["primaryNotesToSecondaryMinGapDip"])

        # 3) 16 DIP value not clipped (round-bottom '3'; '7' is reported only)
        reasons = list(round_entry["reasons"])
        add("weeklyValueClipRoundDigit3", round_entry["pass"], reasons,
            char=round_entry["char"], bbox=round_entry["bbox"],
            bottomMassRatio=round_entry["metrics"]["bottomMassRatio"],
            opaqueRunRatio=round_entry["metrics"]["opaqueRunRatio"],
            bottomSolidity=round_entry["metrics"]["bottomSolidity"],
            height=round_entry["metrics"]["height"])

        # 4) 16 DIP value ink clear of the secondary bar
        reasons = []
        if value_bar_clear_px <= 0:
            reasons.append(f"Weekly value ink bottom (row {value_ink_bottom}) touches/overlaps the bar top (row {bar_top})")
        if value_bar_clear_dip < THRESHOLDS["weeklyValueInkToBarMinClearGapDip"]:
            reasons.append(
                f"ink-bottom -> bar-top clear gap {value_bar_clear_dip:.3f} DIP < {THRESHOLDS['weeklyValueInkToBarMinClearGapDip']} DIP"
            )
        add("weeklyValueToBarGap", len(reasons) == 0, reasons,
            valueInkBottomRow=value_ink_bottom, barTopRow=bar_top,
            clearGapPx=value_bar_clear_px, clearGapDip=round(value_bar_clear_dip, 3),
            edgeGapPx=value_bar_edge_px, edgeGapDip=round(value_bar_edge_dip, 3),
            minRequiredClearGapDip=THRESHOLDS["weeklyValueInkToBarMinClearGapDip"],
            layoutProbeValueBoxToBarGapDip=EXPECTED["weeklyValueBoxToBarGapDip"])

        # 5) Weekly bar geometry: 4 DIP high, 73 % accent fill starting at content left
        reasons = []
        if abs(bar_height_dip - EXPECTED["weeklyBarHeightDip"]) > THRESHOLDS["weeklyBarHeightToleranceDip"]:
            reasons.append(f"bar height {bar_height_dip:.3f} DIP != 4.0 +/- 0.5 DIP")
        if abs(fill_fraction - EXPECTED["weeklyBarFillFraction"]) > THRESHOLDS["weeklyBarFillTolerance"]:
            reasons.append(f"fill fraction {fill_fraction:.4f} != 0.73 +/- 0.03")
        if abs(fill_x0 - cx0) > 2:
            reasons.append(f"fill starts at x={fill_x0}, expected content left {cx0} +/- 2 px")
        add("weeklyBarFill", len(reasons) == 0, reasons,
            barTopRow=bar_top, barBottomRow=weekly_bar["y1"], heightPx=bar_height_px,
            heightDip=round(bar_height_dip, 3), fillX0=fill_x0, fillX1=fill_x1, fillPx=fill_px,
            contentWidthPx=round(content_px, 2), fillFraction=round(fill_fraction, 4),
            expectedFill=EXPECTED["weeklyBarFillFraction"])

        # 6) secondary card height (block span minus QuotaHost's 10 DIP bottom margin)
        reasons = []
        if abs(card_height_dip - EXPECTED["secondaryCardHeightDip"]) > THRESHOLDS["secondaryCardHeightToleranceDip"]:
            reasons.append(
                f"derived secondary card height {card_height_dip:.3f} DIP != {EXPECTED['secondaryCardHeightDip']} +/- {THRESHOLDS['secondaryCardHeightToleranceDip']} DIP"
            )
        add("secondaryCardHeight", len(reasons) == 0, reasons,
            secondaryTopHairlineRow=secondary_top["y0"], cacheTopHairlineRow=cache_top["y0"],
            blockSpanPx=block_span_px, blockSpanDip=round(block_span_dip, 3),
            quotaHostBottomMarginDip=EXPECTED["quotaHostBottomMarginDip"],
            derivedCardHeightDip=round(card_height_dip, 3),
            expectedCardHeightDip=EXPECTED["secondaryCardHeightDip"])

        result["referenceValueGlyphs"] = value_entries
    except Exception as exc:  # noqa: BLE001 - recorded as an evidence failure, not hidden
        result["errors"].append(f"{type(exc).__name__}: {exc}")
    return result
