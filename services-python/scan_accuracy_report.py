"""Scan accuracy report: compares body-scan estimates with tape measurements taken on volunteers (T39).

The study protocol and the pass criteria are in docs/adr/0002-body-measurement-model.md. In short: at least 20
volunteers are tape-measured by a trained tailor and scanned at least twice each; every scan is compared with the
tape, and each measurement passes when enough scans land within its tolerance without a systematic bias.

Inputs (centimetres, one decimal, header row required, blank cells allowed):
  tape CSV   volunteer_id,heightCm,weightKg,chestCm,...     one row per volunteer (weightKg only matters with --photos)
  scans CSV  volunteer_id,chestCm,waistCm,...               one row per scan (repeat a volunteer for retakes)
or, instead of a scans CSV, --photos DIR runs the same MediaPipe estimator the worker uses on
  DIR/<volunteer_id>/front.jpg + side.jpg, and on each DIR/<volunteer_id>/<scan>/front.jpg + side.jpg.

Privacy (NDPA): volunteer files stay on the operator's machine and never go into the repo. The report holds only
aggregates per measurement, never a volunteer's own numbers. Delete the inputs when the study ends.

Empty templates with the right headers: services-python/accuracy-study/*-template.csv (copy them outside the repo).

Usage:
  python services-python/scan_accuracy_report.py --tape tape.csv --scans scans.csv [--out report.md] [--json out.json]
"""

from __future__ import annotations

import argparse
import csv
import json
import math
import statistics
import sys
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Iterable, Mapping, Optional

from body_measurement_estimator import MEASUREMENT_FIELDS

MIN_VOLUNTEERS = 20
MIN_WITHIN_TOLERANCE = 0.80

# Largest acceptable difference from the tape, in cm, per measurement. Keep in step with the ADR. Garment sizes such as
# agbada length are left out: they are a choice, so a tape has nothing to compare them with.
TOLERANCE_CM: Mapping[str, float] = {
    "chestCm": 3.0,
    "waistCm": 3.0,
    "hipsCm": 3.0,
    "shoulderCm": 2.0,
    "sleeveCm": 2.5,
    "neckCm": 1.5,
    "inseamCm": 2.5,
    "bicepCm": 2.0,
    "wristCm": 1.0,
    "backLengthCm": 2.0,
    "topLengthCm": 2.5,
    "outseamCm": 2.5,
    "thighCm": 2.5,
    "kneeCm": 2.0,
    "ankleCm": 1.5,
    "stomachCm": 3.0,
    "lowerWaistCm": 3.0,
    "highHipCm": 3.0,
    "underbustCm": 3.0,
    "halfLengthCm": 2.0,
    "shoulderToBustCm": 2.0,
    "shoulderToUnderbustCm": 2.0,
    "bustSpanCm": 1.5,
    "acrossChestCm": 2.0,
    "acrossBackCm": 2.0,
    "armholeCm": 2.5,
    "headCm": 1.5,
    "elbowCm": 1.5,
    "forearmCm": 1.5,
    "elbowLengthCm": 2.0,
    "crotchDepthCm": 2.0,
    "crotchLengthCm": 3.0,
    "kneeLengthCm": 2.5,
    "calfCm": 2.0,
}

Row = dict[str, float]


@dataclass(frozen=True)
class FieldAccuracy:
    field: str
    tolerance_cm: float
    volunteers: int
    scans: int
    mean_abs_error_cm: Optional[float]
    mean_bias_cm: Optional[float]
    mean_abs_pct_error: Optional[float]
    within_tolerance: Optional[float]
    repeatability_sd_cm: Optional[float]
    passed: bool
    reason: str


@dataclass(frozen=True)
class AccuracyReport:
    volunteers: int
    scans: int
    fields: list[FieldAccuracy]

    @property
    def passed(self) -> bool:
        return self.volunteers >= MIN_VOLUNTEERS and all(f.passed for f in self.fields)


def _parse_number(raw: Optional[str]) -> Optional[float]:
    if raw is None or not raw.strip():
        return None
    value = float(raw)
    if math.isnan(value) or not (1.0 <= value <= 300.0):
        raise ValueError(f"{raw!r} is not a measurement between 1 and 300 cm.")
    return value


def read_rows(path: Path) -> list[tuple[str, Row]]:
    """Reads (volunteer_id, {field: cm}) rows, keeping only known fields that have a value."""
    rows: list[tuple[str, Row]] = []
    with path.open(newline="", encoding="utf-8-sig") as handle:
        reader = csv.DictReader(handle)
        if not reader.fieldnames or "volunteer_id" not in reader.fieldnames:
            raise ValueError(f"{path} needs a volunteer_id column.")
        for line, record in enumerate(reader, start=2):
            volunteer = (record.get("volunteer_id") or "").strip()
            if not volunteer:
                raise ValueError(f"{path} line {line}: volunteer_id is empty.")
            values: Row = {}
            for name in (*MEASUREMENT_FIELDS, "heightCm", "weightKg"):
                try:
                    value = _parse_number(record.get(name))
                except ValueError as exc:
                    raise ValueError(f"{path} line {line}, {name}: {exc}") from exc
                if value is not None:
                    values[name] = value
            rows.append((volunteer, values))
    return rows


def _within_volunteer_sd(scans_by_volunteer: Mapping[str, list[float]]) -> Optional[float]:
    """Pooled test-retest standard deviation over volunteers scanned more than once."""
    squares = 0.0
    dof = 0
    for values in scans_by_volunteer.values():
        if len(values) < 2:
            continue
        mean = statistics.fmean(values)
        squares += sum((v - mean) ** 2 for v in values)
        dof += len(values) - 1
    return round(math.sqrt(squares / dof), 2) if dof else None


def _field_accuracy(field: str, tape: Mapping[str, Row], scans: Iterable[tuple[str, Row]]) -> FieldAccuracy:
    tolerance = TOLERANCE_CM[field]
    errors: list[float] = []
    pct_errors: list[float] = []
    by_volunteer: dict[str, list[float]] = {}
    for volunteer, scan in scans:
        truth = tape.get(volunteer, {}).get(field)
        estimate = scan.get(field)
        if truth is None or estimate is None:
            continue
        errors.append(estimate - truth)
        pct_errors.append(abs(estimate - truth) / truth)
        by_volunteer.setdefault(volunteer, []).append(estimate)

    volunteers = len(by_volunteer)
    if not errors:
        return FieldAccuracy(field, tolerance, 0, 0, None, None, None, None, None, False, "No paired measurements.")

    mae = statistics.fmean(abs(e) for e in errors)
    bias = statistics.fmean(errors)
    within = sum(1 for e in errors if abs(e) <= tolerance) / len(errors)

    if volunteers < MIN_VOLUNTEERS:
        passed, reason = False, f"Only {volunteers} of {MIN_VOLUNTEERS} volunteers."
    elif within < MIN_WITHIN_TOLERANCE:
        passed, reason = False, f"{within:.0%} of scans within ±{tolerance} cm (needs {MIN_WITHIN_TOLERANCE:.0%})."
    elif abs(bias) > tolerance / 2:
        passed, reason = False, f"Scans read {bias:+.1f} cm on average (bias limit ±{tolerance / 2} cm)."
    else:
        passed, reason = True, "Meets the criteria."

    return FieldAccuracy(
        field=field,
        tolerance_cm=tolerance,
        volunteers=volunteers,
        scans=len(errors),
        mean_abs_error_cm=round(mae, 2),
        mean_bias_cm=round(bias, 2),
        mean_abs_pct_error=round(statistics.fmean(pct_errors), 4),
        within_tolerance=round(within, 4),
        repeatability_sd_cm=_within_volunteer_sd(by_volunteer),
        passed=passed,
        reason=reason,
    )


def build_report(tape_rows: list[tuple[str, Row]], scan_rows: list[tuple[str, Row]]) -> AccuracyReport:
    tape: dict[str, Row] = {}
    for volunteer, values in tape_rows:
        if volunteer in tape:
            raise ValueError(f"Volunteer {volunteer} has more than one tape row.")
        tape[volunteer] = values

    paired = [(v, scan) for v, scan in scan_rows if v in tape]
    return AccuracyReport(
        volunteers=len({v for v, _ in paired}),
        scans=len(paired),
        fields=[_field_accuracy(field, tape, paired) for field in TOLERANCE_CM],
    )


def _fmt(value: Optional[float], pattern: str) -> str:
    return "–" if value is None else format(value, pattern)


def render_markdown(report: AccuracyReport) -> str:
    verdict = "PASSED" if report.passed else "NOT PASSED"
    lines = [
        "# TailorFit scan accuracy report",
        "",
        f"**{verdict}**: {report.volunteers} volunteers (target {MIN_VOLUNTEERS}), {report.scans} scans compared "
        "with tape measurements.",
        "",
        f"A measurement passes when at least {MIN_VOLUNTEERS} volunteers took part, at least "
        f"{MIN_WITHIN_TOLERANCE:.0%} of scans are within its tolerance of the tape, and the average error leans "
        "neither way by more than half the tolerance. Scan results stay labelled as estimates either way.",
        "",
        "| Measurement | Tolerance | Volunteers | Scans | Mean error | Bias | Within tolerance | Retest SD | Result |",
        "|---|---|---|---|---|---|---|---|---|",
    ]
    for f in report.fields:
        within = "–" if f.within_tolerance is None else f"{f.within_tolerance:.0%}"
        lines.append(
            f"| {f.field} | ±{f.tolerance_cm} cm | {f.volunteers} | {f.scans} | "
            f"{_fmt(f.mean_abs_error_cm, '.1f')} cm | {_fmt(f.mean_bias_cm, '+.1f')} cm | {within} | "
            f"{_fmt(f.repeatability_sd_cm, '.1f')} cm | {'Pass' if f.passed else 'Fail: ' + f.reason} |"
        )
    lines.append("")
    return "\n".join(lines)


def scans_from_photos(photos_dir: Path, tape_rows: list[tuple[str, Row]]) -> list[tuple[str, Row]]:
    """Runs the worker's MediaPipe estimator over each volunteer's photo pairs (needs mediapipe and the pose model)."""
    from body_measurement_estimator import MediaPipeBodyAnalyzer

    analyzer = MediaPipeBodyAnalyzer()
    rows: list[tuple[str, Row]] = []
    for volunteer, tape in tape_rows:
        height = tape.get("heightCm")
        if height is None:
            raise ValueError(f"Volunteer {volunteer} needs heightCm in the tape CSV to run photos.")
        base = photos_dir / volunteer
        for folder in [base, *sorted(p for p in base.glob("*") if p.is_dir())]:
            front, side = folder / "front.jpg", folder / "side.jpg"
            if front.is_file() and side.is_file():
                estimate = analyzer.estimate(front.read_bytes(), side.read_bytes(), height, tape.get("weightKg"))
                rows.append((volunteer, estimate.measurements))
    return rows


def main(argv: Optional[list[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--tape", type=Path, required=True, help="Tape-measure CSV, one row per volunteer.")
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--scans", type=Path, help="Scan results CSV, one row per scan.")
    source.add_argument("--photos", type=Path, help="Folder of volunteer photo pairs to run through the estimator.")
    parser.add_argument("--out", type=Path, help="Write the Markdown report here instead of printing it.")
    parser.add_argument("--json", type=Path, help="Also write the report as JSON.")
    args = parser.parse_args(argv)

    tape_rows = read_rows(args.tape)
    scan_rows = read_rows(args.scans) if args.scans else scans_from_photos(args.photos, tape_rows)
    report = build_report(tape_rows, scan_rows)

    markdown = render_markdown(report)
    if args.out:
        args.out.write_text(markdown, encoding="utf-8")
    else:
        sys.stdout.write(markdown)
    if args.json:
        payload = {"passed": report.passed, "volunteers": report.volunteers, "scans": report.scans,
                   "fields": [asdict(f) for f in report.fields]}
        args.json.write_text(json.dumps(payload, indent=2), encoding="utf-8")
    return 0 if report.passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
