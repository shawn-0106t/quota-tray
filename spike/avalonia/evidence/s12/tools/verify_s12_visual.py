#!/usr/bin/env python3
"""S12 visual regression: big-number bottom ink contour + seg label centring.

Usage (from the worktree root, PYTHONUTF8=1):

    # pre-fix baseline: reads the committed evidence at the recorded commit
    python spike/avalonia/evidence/s12/tools/verify_s12_visual.py \
        --manifest spike/avalonia/evidence/s12/manifests/baseline.json \
        --out spike/avalonia/evidence/s12/baseline.json \
        --crops spike/avalonia/evidence/s12/baseline --expect fail

    # post-fix: reads regenerated working-tree evidence
    python spike/avalonia/evidence/s12/tools/verify_s12_visual.py \
        --manifest spike/avalonia/evidence/s12/manifests/final.json \
        --out spike/avalonia/evidence/s12/final.json \
        --crops spike/avalonia/evidence/s12/final --expect pass

The script is offline: it only reads PNG evidence named by the manifest and
writes the JSON result plus annotated crops. Exit code 0 means the verdict
matched --expect; 1 means it did not; 2 means a script/manifest error.
"""

from __future__ import annotations

import argparse
import os
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import s12_common as common  # noqa: E402
import s12_allthree as allthree  # noqa: E402
import s12_glyph as glyph  # noqa: E402
import s12_seg as seg  # noqa: E402

RED = (220, 40, 50)
GREEN = (0, 150, 70)
BLUE = (30, 100, 220)
GREY = (120, 120, 120)
ORANGE = (210, 110, 20)


def _font(size: int = 16):
    path = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts" / "segoeui.ttf"
    try:
        if path.exists():
            return ImageFont.truetype(str(path), size)
    except OSError:
        pass
    try:
        return ImageFont.load_default(size=size)
    except TypeError:
        return ImageFont.load_default()


def _ascii(text: str) -> str:
    return text.replace("¥", "CNY ").replace("\u00a5", "CNY ")


class Annotated:
    def __init__(self, image: Image.Image, box: tuple[int, int, int, int], scale: int):
        self.box = box
        self.scale = scale
        x0, y0, x1, y1 = box
        base = image.crop(box).convert("RGB")
        self.img = base.resize((base.width * scale, base.height * scale), Image.Resampling.NEAREST)
        self.draw = ImageDraw.Draw(self.img)

    def tx(self, x: float) -> int:
        return int(round((x - self.box[0]) * self.scale))

    def ty(self, y: float) -> int:
        return int(round((y - self.box[1]) * self.scale))

    def rect(self, bbox, color, width: int = 2) -> None:
        x0, y0, x1, y1 = bbox
        self.draw.rectangle([self.tx(x0), self.ty(y0), self.tx(x1), self.ty(y1)], outline=color, width=width)

    def dot(self, x: float, y: float, color, r: int = 3) -> None:
        self.draw.ellipse([self.tx(x) - r, self.ty(y) - r, self.tx(x) + r, self.ty(y) + r], fill=color)

    def vline(self, x: float, y0: float, y1: float, color, width: int = 1) -> None:
        self.draw.line([self.tx(x), self.ty(y0), self.tx(x), self.ty(y1)], fill=color, width=width)

    def caption(self, lines: list[str], font) -> Image.Image:
        line_h = font.size + 6 if hasattr(font, "size") else 18
        pad = 8
        widths = []
        probe = ImageDraw.Draw(Image.new("RGB", (4, 4)))
        for line in lines:
            try:
                widths.append(int(probe.textlength(line, font=font)))
            except Exception:
                widths.append(len(line) * 9)
        width = max(self.img.width, (max(widths) if widths else 0) + pad * 2)
        height = self.img.height + pad + line_h * len(lines) + pad
        canvas = Image.new("RGB", (width, height), (20, 20, 20))
        canvas.paste(self.img, (0, 0))
        draw = ImageDraw.Draw(canvas)
        for i, line in enumerate(lines):
            draw.text((pad, self.img.height + pad + i * line_h), line, fill=(240, 240, 240), font=font)
        return canvas


def _save(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path)


def crop_record(crops_dir: Path, filename: str) -> str:
    """Record a crop path relative to evidence/s12 (or repo root) and assert it exists."""
    path = (crops_dir / filename).resolve()
    if not path.is_file():
        raise RuntimeError(f"annotated crop was not written: {path}")
    for base in (common.S12.resolve(), common.ROOT.resolve()):
        try:
            return path.relative_to(base).as_posix()
        except ValueError:
            continue
    raise RuntimeError(f"annotated crop is outside the evidence/repo tree: {path}")


def annotate_panel(image: Image.Image, analysis: dict, crops_dir: Path, profile: str) -> list[str]:
    saved: list[str] = []
    font = _font(15)
    W, H = image.size
    checks_by_readout: dict[str, list[dict]] = {}
    for check in analysis["checks"]:
        checks_by_readout.setdefault(check["readout"], []).append(check)
    units_by_readout: dict[str, list[dict]] = {}
    for unit in analysis["units"]:
        units_by_readout.setdefault(unit["readout"], []).append(unit)
    groups = {g["key"]: g for g in analysis.get("groups", [])}

    for key, group in groups.items():
        checks = checks_by_readout.get(key, [])
        units = units_by_readout.get(key, [])
        if not checks and not units:
            continue
        gx0, gy0, gx1, gy1 = group["bbox"]
        extra_right = 82 if units else 26
        box = (
            max(0, gx0 - 26), max(0, gy0 - 22),
            min(W, gx1 + extra_right), min(H, gy1 + 46),
        )
        if box[2] - box[0] < 80 or box[3] - box[1] < 40:
            continue
        ann = Annotated(image, box, 3)
        for glyph_info in group["glyphs"]:
            if glyph_info["class"] != "round-digit":
                ann.rect(glyph_info["bbox"], GREY, 1)
        for check in checks:
            color = GREEN if check["pass"] else RED
            ann.rect(check["bbox"], color, 2)
            m = check["metrics"]
            ann.vline(check["bbox"][0], check["bbox"][3], check["bbox"][3] + 5, color, 2)
            ann.vline(check["bbox"][2], check["bbox"][3], check["bbox"][3] + 5, color, 2)
        for unit in units:
            ann.rect(unit["bbox"], GREEN if unit["pass"] else RED, 2)
        lines = [
            _ascii(
                f"{profile} | {analysis['role']} | {group['label']} \"{group['text']}\" | "
                f"ink box {gx0},{gy0}-{gx1},{gy1} | green=pass red=fail grey=flat-base glyph"
            )
        ]
        parts = []
        for check in checks:
            m = check["metrics"]
            parts.append(
                f"'{check['char']}': ratio={m['bottomMassRatio']} run/h={m['opaqueRunRatio']} "
                f"solidity={m['bottomSolidity']} h={m['height']} -> {'PASS' if check['pass'] else 'FAIL'}"
            )
        for unit in units:
            m = unit["metrics"]
            parts.append(
                f"% unit: ratio={m['bottomMassRatio']} run/h={m['opaqueRunRatio']} "
                f"solidity={m['bottomSolidity']} h={m['height']} -> {'PASS' if unit['pass'] else 'FAIL'}"
            )
        if parts:
            lines.append(" ; ".join(parts))
        canvas = ann.caption(lines, font)
        filename = f"{analysis['role']}__{key}.png"
        _save(canvas, crops_dir / filename)
        saved.append(crop_record(crops_dir, filename))

    controls = analysis.get("controls", [])
    if controls:
        x0 = min(c["bbox"][0] for c in controls) - 22
        y0 = min(c["bbox"][1] for c in controls) - 16
        x1 = max(c["bbox"][2] for c in controls) + 22
        y1 = max(c["bbox"][3] for c in controls) + 16
        box = (max(0, x0), max(0, y0), min(W, x1), min(H, y1))
        ann = Annotated(image, box, 2)
        for check in controls:
            ann.rect(check["bbox"], GREEN if check["pass"] else RED, 2)
        passed = sum(1 for c in controls if c["pass"])
        lines = [
            f"{profile} | {analysis['role']} | model-cost controls (mcost, 15 DIP) | {passed}/{len(controls)} round digits PASS",
            "green=pass red=fail; these are unclipped healthy controls in the baseline (bottom row is AA, no long opaque run)",
        ]
        for check in controls:
            m = check["metrics"]
            lines.append(
                f"'{check['char']}' in {_ascii(check['text'])}: ratio={m['bottomMassRatio']} run/h={m['opaqueRunRatio']} "
                f"solidity={m['bottomSolidity']} h={m['height']} -> {'PASS' if check['pass'] else 'FAIL'}"
            )
        canvas = ann.caption(lines, font)
        filename = f"{analysis['role']}__mcost-controls.png"
        _save(canvas, crops_dir / filename)
        saved.append(crop_record(crops_dir, filename))
    return saved


def annotate_settings(image: Image.Image, analysis: dict, checks: list[dict], ref_summary: dict,
                      crops_dir: Path, profile: str) -> list[str]:
    tracks = analysis.get("tracks", [])
    if not tracks:
        return []
    scale = analysis["scale"]
    left = (seg.SETTINGS_TRACK_LEFT_DIP - 8) * scale
    right = (seg.SETTINGS_TRACK_LEFT_DIP + seg.SETTINGS_TRACK_WIDTH_DIP + 8) * scale
    top = tracks[0]["trackY0"] - 16
    bottom = tracks[-1]["trackY1"] + 16
    W, H = image.size
    box = (max(0, int(left)), max(0, int(top)), min(W, int(right)), min(H, int(bottom)))
    zoom = 2
    ann = Annotated(image, box, zoom)
    labels = [label for track in tracks for label in track["labels"]]
    by_label = {
        (c["group"], c["label"]): c for c in checks if c.get("role") == analysis["role"]
    }
    for track in tracks:
        for label in track["labels"]:
            cell = label["cellRect"]
            check = by_label.get((track_group(track), label["label"]))
            color = GREEN if (check and check["pass"]) else RED
            ann.rect([cell[0], cell[1], cell[0] + cell[2], cell[1] + cell[3]], BLUE, 1)
            ann.dot(label["cellCenter"][0], label["cellCenter"][1], BLUE, 3)
            ann.vline(label["cellCenter"][0], cell[1], cell[1] + cell[3], BLUE, 1)
            ann.rect(label["inkBBox"], color, 2)
            ann.dot(label["inkCenter"][0], label["inkCenter"][1], color, 2)
    lines = [
        f"{profile} | {analysis['role']} ({analysis['theme']}) | seg cells (blue) vs label ink bbox (green=pass red=fail) at {scale}x",
    ]
    for track in tracks:
        parts = []
        for label in track["labels"]:
            check = by_label.get((track_group(track), label["label"]))
            if check:
                parts.append(
                    f"{label['label']}: dx={check['dxPx']:+.2f} dy={check['dyPx']:+.2f} "
                    f"(ref-adj {check['dyAdjustedPx'] if check['dyAdjustedPx'] is not None else 0:+.2f}) "
                    f"{'PASS' if check['pass'] else 'FAIL'}"
                )
        lines.append(" ; ".join(parts))
    canvas = ann.caption(lines, _font(15))
    filename = f"{analysis['role']}__labels.png"
    _save(canvas, crops_dir / filename)
    return [crop_record(crops_dir, filename)]


def annotate_all_three(image: Image.Image, at: dict, crops_dir: Path, profile: str) -> list[str]:
    geo = at.get("geometry") or {}
    if not geo:
        return []
    W, H = image.size
    cx0, cx1 = geo["contentLeftPx"], geo["contentRightPx"]
    y0 = max(0, geo["primaryNotesTopRow"] - 16)
    y1 = min(H, geo["weeklyBarBottomRow"] + 18)
    box = (max(0, cx0 - 12), y0, min(W, cx1 + 12), y1)
    ann = Annotated(image, box, 2)
    # guides
    ann.draw.line([ann.tx(cx0), ann.ty(geo["primaryNotesBottomRow"]), ann.tx(cx1), ann.ty(geo["primaryNotesBottomRow"])], fill=BLUE, width=1)
    ann.draw.line([ann.tx(cx0), ann.ty(geo["secondaryTopHairlineRow"]), ann.tx(cx1), ann.ty(geo["secondaryTopHairlineRow"])], fill=(0, 150, 220), width=1)
    ann.rect([geo["weeklyBarFillX0"], geo["weeklyBarTopRow"], geo["weeklyBarFillX1"], geo["weeklyBarBottomRow"]], BLUE, 1)
    for entry in at.get("referenceValueGlyphs", []):
        if entry.get("pass") is None:
            ann.rect(entry["bbox"], GREY, 1)
        else:
            ann.rect(entry["bbox"], GREEN if entry["pass"] else RED, 2)
    checks = {c["check"]: c for c in at.get("checks", [])}
    row_ok = checks.get("primarySecondaryRowSeparation", {}).get("pass")
    gap_ok = checks.get("weeklyValueToBarGap", {}).get("pass")
    ann.draw.line([ann.tx(geo["weeklyBarFillX0"]), ann.ty(geo["weeklyBarTopRow"]), ann.tx(geo["weeklyBarFillX1"]), ann.ty(geo["weeklyBarTopRow"])], fill=GREEN if gap_ok else RED, width=2)
    lines = [
        f"{profile} | {at['role']} ({at['theme']}) | all-three Weekly secondary row | blue=primary notes bottom / secondary top hairline / Weekly bar fill; green=pass red=fail grey=flat '7'",
        f"row separation: primary notes bottom y={geo['primaryNotesBottomRow']} -> secondary top hairline y={geo['secondaryTopHairlineRow']} = {geo['primaryNotesToSecondaryHairlineClearGapPx']} px clear ({geo['primaryNotesToSecondaryHairlineClearGapDip']} DIP); WEEKLY label top y={geo['weeklyLabelTopRow']} -> {'PASS' if row_ok else 'FAIL'}",
        f"16 DIP '73': ink bottom y={geo['weeklyValueInkBottomRow']} -> Weekly bar top y={geo['weeklyBarTopRow']} = {geo['weeklyValueInkToBarTopClearGapPx']} px clear ({geo['weeklyValueInkToBarTopClearGapDip']} DIP; edge {geo['weeklyValueInkToBarTopEdgeGapDip']} DIP; value-box->bar probe 7.111 DIP) -> {'PASS' if gap_ok else 'FAIL'}",
        f"bar {geo['weeklyBarHeightPx']} px = {geo['weeklyBarHeightDip']} DIP high, fill {geo['weeklyBarFillPx']}/{geo['contentWidthPx']} px = {geo['weeklyBarFillFraction']:.4f}; secondary block span {geo['secondaryBlockSpanDip']} DIP -> derived card height {geo['secondaryCardHeightDip']} DIP; window {geo['windowHeightDip']} DIP",
    ]
    canvas = ann.caption(lines, _font(15))
    filename = f"{at['role']}__weekly-secondary.png"
    _save(canvas, crops_dir / filename)
    return [crop_record(crops_dir, filename)]


def track_group(track: dict) -> str:
    return "theme" if track["columns"] == 3 else "refresh-interval"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--manifest", default=str(common.S12 / "manifests" / "baseline.json"))
    parser.add_argument("--out", default=None, help="result JSON (default: evidence/s12/<profile>.json)")
    parser.add_argument("--crops", default=None, help="annotated crop directory (default: evidence/s12/<profile>)")
    parser.add_argument("--expect", choices=["pass", "fail", "any"], default=None)
    parser.add_argument("--no-crops", action="store_true")
    args = parser.parse_args(argv)

    manifest_path = Path(args.manifest)
    if not manifest_path.is_absolute():
        manifest_path = Path.cwd() / manifest_path
    manifest = common.load_manifest(manifest_path)
    profile = manifest.get("profile", "baseline")
    out_path = Path(args.out) if args.out else common.S12 / f"{profile}.json"
    if not out_path.is_absolute():
        out_path = Path.cwd() / out_path
    crops_dir = Path(args.crops) if args.crops else common.S12 / profile
    if not crops_dir.is_absolute():
        crops_dir = Path.cwd() / crops_dir
    expect = args.expect or ("fail" if profile == "baseline" else "pass")

    images_record = []
    panes = []
    panel_saved = []
    settings_analyses = []
    settings_images: dict[str, Image.Image] = {}
    settings_saved = []
    allthree_results = []
    allthree_saved = []

    for entry in manifest["images"]:
        info = common.resolve_image(entry, profile)
        path = info["resolvedPath"]
        im = Image.open(path)
        im.load()
        scale = info.get("scale", common.DEFAULT_SCALE)
        rec = {
            "role": info["role"], "kind": info["kind"], "theme": info["theme"],
            "path": info["path"], "source": info["source"], "sha256": info["sha256"],
            "size": [im.width, im.height], "scale": scale,
        }
        if info.get("note"):
            rec["note"] = info["note"]
        images_record.append(rec)
        if info["kind"] in ("kimi-managed", "kimi-all-three", "deepseek-four"):
            analysis = glyph.analyze_panel(im, info["kind"], info["theme"], info["role"], scale)
            analysis["image"] = rec
            panes.append(analysis)
            tabs = seg.analyze_panel_tabs(im, info["theme"], info["role"], scale)
            tabs["image"] = rec
            analysis["panelTabs"] = tabs
            if not args.no_crops:
                panel_saved.extend(annotate_panel(im, analysis, crops_dir, profile))
            if info["kind"] == "kimi-all-three":
                at = allthree.analyze_all_three(im, info["role"], info["theme"], scale)
                at["image"] = rec
                allthree_results.append(at)
                if not args.no_crops:
                    allthree_saved.extend(annotate_all_three(im, at, crops_dir, profile))
        elif info["kind"] == "settings":
            analysis = seg.analyze_settings(im, info["theme"], info["role"], scale,
                                            expected_selected=entry.get("expectedSelected"))
            analysis["image"] = rec
            settings_analyses.append(analysis)
            settings_images[info["role"]] = im
        else:
            raise ValueError(f"unknown image kind in manifest: {info['kind']}")

    tab_refs = [p["panelTabs"] for p in panes]
    ref_summary = seg.aggregate_reference(tab_refs)
    ref_self_test = []
    for theme, classes in ref_summary.items():
        if "no-descender" not in classes or "descender" not in classes:
            continue
        ref_top = round((classes["no-descender"]["topOffsetPx"] + classes["descender"]["topOffsetPx"]) / 2.0, 2)
        for cls, values in classes.items():
            reasons = []
            if abs(values["dxPx"]) > seg.TOLERANCE["dxMaxPx"]:
                reasons.append(f"dx {values['dxPx']:+.2f} px")
            if abs(values["topOffsetPx"] - ref_top) > seg.TOLERANCE["topOffsetFromReferenceMaxPx"]:
                reasons.append(f"top offset {values['topOffsetPx']:+.2f} px vs {ref_top:+.2f} px")
            ref_self_test.append({
                "theme": theme, "descenderClass": cls, "dxPx": values["dxPx"],
                "dyPx": values["dyPx"], "topOffsetPx": values["topOffsetPx"],
                "pass": len(reasons) == 0, "reasons": reasons,
            })
    seg_checks = seg.evaluate_settings_labels(settings_analyses, ref_summary)
    label_order = ["System", "Light", "Dark", "1 min", "5 min", "10 min", "30 min"]
    coverage = {label: {"selected": 0, "unselected": 0} for label in label_order}
    for check in seg_checks:
        coverage[check["label"]]["selected" if check["selected"] else "unselected"] += 1
    missing_coverage = [
        f"{label} (selected={values['selected']}, unselected={values['unselected']})"
        for label, values in coverage.items() if values["selected"] == 0 or values["unselected"] == 0
    ]
    coverage_complete = not missing_coverage
    require_coverage = bool(manifest.get("requireFullSelectionCoverage"))
    for analysis in settings_analyses:
        if not args.no_crops:
            settings_saved.extend(annotate_settings(
                settings_images[analysis["role"]], analysis, seg_checks, ref_summary, crops_dir, profile,
            ))

    font_reference = glyph.analyze_font_reference()

    panel_checks = [c for p in panes for c in p["checks"]]
    panel_controls = [c for p in panes for c in p["controls"]]
    panel_units = [c for p in panes for c in p["units"]]
    panel_small = [c for p in panes for c in p["smallTextControls"]]
    other_glyphs = [c for p in panes for c in p["otherGlyphs"]]
    panel_errors = [f"{p['role']}: {e}" for p in panes for e in p["errors"]]
    panel_errors += [f"{t['role']}: {e}" for t in tab_refs for e in t["errors"]]
    settings_errors = [f"{s['role']}: {e}" for s in settings_analyses for e in s["errors"]]
    if require_coverage and not coverage_complete:
        settings_errors.append("selection coverage incomplete: " + ", ".join(missing_coverage))
    allthree_checks = [c for a in allthree_results for c in a["checks"]]
    allthree_errors = [f"{a['role']}: {e}" for a in allthree_results for e in a["errors"]]
    allthree_ok = (not allthree_results) or (
        all(c["pass"] for c in allthree_checks) and len(allthree_checks) > 0 and not allthree_errors
    )
    allthree_verdict = "N/A" if not allthree_results else ("PASS" if allthree_ok else "FAIL")

    target_ok = all(c["pass"] for c in panel_checks) and len(panel_checks) > 0 and not panel_errors
    controls_ok = (
        all(c["pass"] for c in panel_controls)
        and all(c["pass"] for c in panel_units)
        and all(c["pass"] for c in panel_small)
        and not panel_errors
        and len(panel_controls) > 0
    )
    font_ok = (not font_reference.get("available")) or font_reference.get("allPass", False)
    glyph_verdict = "PASS" if (target_ok and controls_ok and font_ok) else "FAIL"
    seg_ok = all(c["pass"] for c in seg_checks) and len(seg_checks) > 0 and not settings_errors
    seg_verdict = "PASS" if seg_ok else "FAIL"
    verdict = "PASS" if (
        glyph_verdict == "PASS" and seg_verdict == "PASS" and allthree_verdict in ("PASS", "N/A")
    ) else "FAIL"

    def count_pass(items: list[dict]) -> tuple[int, int]:
        passed = sum(1 for c in items if c["pass"])
        return passed, len(items) - passed

    target_pass, target_fail = count_pass(panel_checks)
    control_pass, control_fail = count_pass(panel_controls)
    unit_pass, unit_fail = count_pass(panel_units)
    small_pass, small_fail = count_pass(panel_small)
    seg_pass, seg_fail = count_pass(seg_checks)
    at_pass, at_fail = count_pass(allthree_checks)

    crops = sorted(panel_saved + settings_saved + allthree_saved)
    for rel in crops:
        resolved = common.S12 / rel
        if not resolved.is_file():
            resolved = common.ROOT / rel
        if not resolved.is_file():
            raise RuntimeError(f"annotatedCrops entry does not exist on disk: {rel}")

    result = {
        "schema": "s12-visual-regression/1",
        "profile": profile,
        "description": manifest.get("description"),
        "generatedAtUtc": common.utc_now(),
        "baselineCommit": manifest.get("baselineCommit"),
        "worktreeHeadAtRun": common.git_head(),
        "expectedVerdict": expect.upper() if expect != "any" else "ANY",
        "verdict": verdict,
        "criteria": {
            "glyph": {
                "thresholds": glyph.THRESHOLDS,
                "roundDigitClasses": sorted(glyph.ROUND_DIGITS),
                "flatGlyphClassesNotEvaluated": sorted(glyph.FLAT_DIGITS),
                "segmentationAlpha": glyph.SEG_ALPHA,
                "rowAlpha": glyph.ROW_ALPHA,
                "solidAlpha": glyph.SOLID_ALPHA,
                "notes": [
                    "coverage alpha projects luma between the card paper (95th/5th percentile) and observed full ink (0.2/99.8th percentile) of each image crop",
                    "bottom row = lowest row with coverage mass >= 0.10 within the glyph column span",
                    "roundDigit adds bottomMassRatio <= 0.68; natural FreeType reference values: 30 DIP 0.004-0.005 (7 round digits), 15 DIP 0.138-0.186 (9 round digits), 16 DIP '3' 0.484 (1 round digit)",
                    "smallControl (15 DIP mcost and % unit, 13 DIP row values) uses the two size-independent hard-cut tests only; natural 15 DIP bottomMassRatio can reach ~0.68",
                ],
            },
            "segLabels": dict(seg.TOLERANCE),
            "segTolerancesExplain": {
                "dxMaxPx": "2.5 px at 225% (~1.1 DIP); centred panel tabs measure |dx| <= ~0.5 px",
                "dyFromReferenceMaxPx": "2.0 px against the in-product centred tab of the same descender class (no-descender Kimi, descender DeepSeek)",
                "topOffsetFromReferenceMaxPx": "2.0 px cap-top offset against the mean of the two centred reference classes",
                "ringCenterMaxPx": "2.5 px active-ring bbox centre vs analytically derived seg-cell centre",
                "ringSizeMaxPx": "3.0 px active-ring bbox size vs analytic cell size",
            },
            "layoutDip": {
                "settingsWindowWidth": seg.SETTINGS_WINDOW_DIP,
                "settingsTrackLeft": seg.SETTINGS_TRACK_LEFT_DIP,
                "settingsTrackWidth": seg.SETTINGS_TRACK_WIDTH_DIP,
                "panelTrackLeft": seg.PANEL_TRACK_LEFT_DIP,
                "panelTrackWidth": seg.PANEL_TRACK_WIDTH_DIP,
                "trackPadding": seg.TRACK_PAD_DIP,
                "columnGap": seg.COL_GAP_DIP,
                "cellHeight": seg.CELL_HEIGHT_DIP,
                "cellCornerRadius": seg.CELL_RADIUS_DIP,
            },
            "allThree": {
                "expected": allthree.EXPECTED,
                "thresholds": allthree.THRESHOLDS,
                "layoutConstantsDip": {
                    "contentLeft": allthree.CONTENT_LEFT_DIP,
                    "contentWidth": allthree.CONTENT_WIDTH_DIP,
                },
                "notes": [
                    "all-three rows: primary 5-hour/Monthly pair above, compact 16 DIP Weekly secondary card below (StackPanel, H-2 fix)",
                    "ink-bottom -> bar-top is expected to be larger than the layout probe's value-box-bottom -> bar-top (7.111 DIP) by the 16 DIP digits' descent space inside the 19.556 DIP value box; FIX2 measures 21 px clear / 9.333 DIP",
                    "weeklyValueClip is evaluated on the round-bottom '3' with the size-independent hardCut test; the diagonal '7' is flat-footed by design (dark-theme natural bottom solidity 0.80) and is reported only",
                    "secondary card height is derived from the secondary-top -> cache-top hairline span minus QuotaHost's 10 DIP bottom margin (layout probe card height 50.222 DIP)",
                    "old-style H-1 simulation (legacy .num margin, measured): value box y 13.778..33.333 DIP, bar top 32.000 DIP, digit ink bottom about 30.667 DIP -> ink-to-bar clear gap about 0.889 DIP (positive, but below the 6.0 DIP threshold), so weeklyValueToBarGap fails; that old layout also gives window height about 603.1 DIP (< 608 +/- 1) and secondary card height 45.333 DIP (< 50.222 +/- 1), so windowHeight and secondaryCardHeight fail too",
                ],
            },
        },
        "images": images_record,
        "fontReference": font_reference,
        "panelGlyphs": {
            "verdict": glyph_verdict,
            "summary": {
                "targetChecks": len(panel_checks), "targetsPassed": target_pass, "targetsFailed": target_fail,
                "mcostControls": len(panel_controls), "mcostControlsPassed": control_pass, "mcostControlsFailed": control_fail,
                "unitControls": len(panel_units), "unitControlsPassed": unit_pass, "unitControlsFailed": unit_fail,
                "smallTextControls": len(panel_small), "smallTextControlsPassed": small_pass, "smallTextControlsFailed": small_fail,
                "nonTargetFlatGlyphs": len(other_glyphs),
            },
            "checks": panel_checks,
            "controls": panel_controls,
            "unitControls": panel_units,
            "smallTextControls": panel_small,
            "nonTargetFlatGlyphs": other_glyphs,
            "errors": panel_errors,
        },
        "allThree": {
            "verdict": allthree_verdict,
            "present": len(allthree_results) > 0,
            "summary": {
                "images": len(allthree_results), "checks": len(allthree_checks),
                "passed": at_pass, "failed": at_fail,
            },
            "checks": allthree_checks,
            "images": [
                {
                    "role": a["role"], "theme": a["theme"], "size": a["size"], "scale": a["scale"],
                    "image": a["image"], "geometry": a["geometry"],
                    "referenceValueGlyphs": a["referenceValueGlyphs"], "errors": a["errors"],
                }
                for a in allthree_results
            ],
            "errors": allthree_errors,
        },
        "segLabels": {
            "verdict": seg_verdict,
            "summary": {
                "labels": len(seg_checks), "passed": seg_pass, "failed": seg_fail,
                "reference": ref_summary,
            },
            "checks": seg_checks,
            "referenceToleranceSelfTest": {
                "note": "centred panel tabs measured with the same ink extraction must satisfy the tolerances used for the settings labels",
                "allPass": all(r["pass"] for r in ref_self_test) and len(ref_self_test) > 0,
                "items": ref_self_test,
            },
            "tracks": [
                {
                    "role": s["role"], "theme": s["theme"],
                    "trackY0": t["trackY0"], "trackY1": t["trackY1"], "columns": t["columns"],
                    "activeCellIndex": t["activeCellIndex"], "ring": t["ring"], "errors": t["errors"],
                }
                for s in settings_analyses for t in s.get("tracks", [])
            ],
            "selectionCoverage": {
                "required": require_coverage, "complete": coverage_complete,
                "byLabel": coverage, "missing": missing_coverage,
            },
            "panelReferenceMeasurements": tab_refs,
            "errors": settings_errors,
        },
        "annotatedCropsBase": "spike/avalonia/evidence/s12",
        "annotatedCrops": crops,
    }

    common.write_json(out_path, result)

    print(f"profile={profile} expect={expect.upper()} verdict={verdict}")
    print(f"panel glyph targets: {len(panel_checks)} checks, {target_pass} PASS, {target_fail} FAIL")
    print(f"panel controls: mcost round digits {control_pass}/{len(panel_controls)} PASS; "
          f"% units {unit_pass}/{len(panel_units)} PASS; small-text scan {small_pass}/{len(panel_small)} PASS")
    print(f"font reference self-test: available={font_reference.get('available')} "
          f"roundDigits={font_reference.get('roundDigits')} allPass={font_reference.get('allPass')}")
    print(f"seg labels: {len(seg_checks)} checks, {seg_pass} PASS, {seg_fail} FAIL")
    print(f"seg reference self-test: allPass={all(r['pass'] for r in ref_self_test) and len(ref_self_test) > 0}")
    print(f"seg selection coverage: required={require_coverage} complete={coverage_complete} missing={missing_coverage}")
    print(f"all-three: {allthree_verdict} images={len(allthree_results)} checks={len(allthree_checks)} "
          f"PASS={at_pass} FAIL={at_fail}")
    if panel_errors:
        print("panel errors:", panel_errors)
    if settings_errors:
        print("settings errors:", settings_errors)
    if allthree_errors:
        print("all-three errors:", allthree_errors)
    print("json:", out_path.relative_to(common.ROOT) if out_path.is_relative_to(common.ROOT) else out_path)
    print(f"annotated crops: {len(crops)} under "
          f"{(crops_dir.relative_to(common.ROOT) if crops_dir.is_relative_to(common.ROOT) else crops_dir)}")

    if expect == "any":
        return 0
    wanted = "PASS" if expect == "pass" else "FAIL"
    return 0 if verdict == wanted else 1


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except SystemExit:
        raise
    except Exception as exc:  # noqa: BLE001
        print(f"ERROR: {type(exc).__name__}: {exc}", file=sys.stderr)
        raise SystemExit(2)
