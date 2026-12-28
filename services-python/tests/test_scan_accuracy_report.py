import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from body_measurement_estimator import MEASUREMENT_FIELDS
from scan_accuracy_report import (
    MIN_VOLUNTEERS,
    TOLERANCE_CM,
    build_report,
    main,
    read_rows,
    render_markdown,
)

GARMENT_SIZES = {
    "sleeveHemCm", "trouserBottomCm", "jacketLengthCm", "skirtLengthCm", "gownLengthCm", "agbadaLengthCm", "agbadaWidthCm",
}

TRUTH = {
    "chestCm": 96.0, "waistCm": 82.0, "hipsCm": 100.0, "shoulderCm": 44.0, "sleeveCm": 61.0,
    "neckCm": 38.0, "inseamCm": 78.0, "bicepCm": 31.0, "wristCm": 17.0, "backLengthCm": 43.0,
    "topLengthCm": 72.0, "outseamCm": 106.0, "thighCm": 55.0, "kneeCm": 38.0, "ankleCm": 23.0,
    "stomachCm": 88.0, "lowerWaistCm": 86.0, "highHipCm": 93.0, "underbustCm": 86.0, "halfLengthCm": 45.0,
    "shoulderToBustCm": 28.0, "shoulderToUnderbustCm": 36.0, "bustSpanCm": 19.0, "acrossChestCm": 38.0,
    "acrossBackCm": 40.0, "armholeCm": 43.0, "headCm": 57.0, "elbowCm": 27.0, "forearmCm": 27.0, "elbowLengthCm": 35.0,
    "crotchDepthCm": 27.0, "crotchLengthCm": 70.0, "kneeLengthCm": 60.0, "calfCm": 37.0,
}


def _volunteers(count, offset_by_field=None):
    offset_by_field = offset_by_field or {}
    tape, scans = [], []
    for i in range(count):
        vid = f"V{i:02d}"
        tape.append((vid, {**TRUTH, "heightCm": 175.0}))
        for retake in (-0.2, 0.2):
            scans.append((vid, {k: v + retake + offset_by_field.get(k, 0.0) for k, v in TRUTH.items()}))
    return tape, scans


class TestScanAccuracyReport(unittest.TestCase):
    def test_every_body_measurement_has_a_tolerance(self):
        self.assertEqual(set(TOLERANCE_CM), set(MEASUREMENT_FIELDS) - GARMENT_SIZES)

    def test_passes_with_enough_accurate_volunteers(self):
        tape, scans = _volunteers(MIN_VOLUNTEERS)
        report = build_report(tape, scans)

        self.assertTrue(report.passed)
        self.assertEqual(report.volunteers, MIN_VOLUNTEERS)
        self.assertEqual(report.scans, MIN_VOLUNTEERS * 2)
        chest = next(f for f in report.fields if f.field == "chestCm")
        self.assertAlmostEqual(chest.mean_abs_error_cm, 0.2)
        self.assertAlmostEqual(chest.within_tolerance, 1.0)
        self.assertIsNotNone(chest.repeatability_sd_cm)

    def test_fails_with_too_few_volunteers(self):
        tape, scans = _volunteers(MIN_VOLUNTEERS - 1)
        report = build_report(tape, scans)

        self.assertFalse(report.passed)
        self.assertIn("19 of 20", report.fields[0].reason)

    def test_fails_a_measurement_outside_tolerance(self):
        tape, scans = _volunteers(MIN_VOLUNTEERS, {"waistCm": 5.0})
        report = build_report(tape, scans)

        waist = next(f for f in report.fields if f.field == "waistCm")
        self.assertFalse(waist.passed)
        self.assertFalse(report.passed)
        self.assertIn("within", waist.reason)

    def test_fails_a_measurement_with_a_systematic_bias(self):
        # +1.7 cm on every scan stays inside the ±3 cm tolerance but leans one way by more than half of it
        tape, scans = _volunteers(MIN_VOLUNTEERS, {"hipsCm": 1.7})
        hips = next(f for f in build_report(tape, scans).fields if f.field == "hipsCm")

        self.assertFalse(hips.passed)
        self.assertIn("bias", hips.reason)

    def test_markdown_holds_only_aggregates(self):
        tape, scans = _volunteers(MIN_VOLUNTEERS)
        markdown = render_markdown(build_report(tape, scans))

        self.assertIn("PASSED", markdown)
        self.assertNotIn("V00", markdown)

    def test_reads_csv_and_returns_exit_code(self):
        tape, scans = _volunteers(MIN_VOLUNTEERS)
        with tempfile.TemporaryDirectory() as tmp:
            tape_csv, scans_csv, out = Path(tmp, "tape.csv"), Path(tmp, "scans.csv"), Path(tmp, "report.md")
            header = ["volunteer_id", "heightCm", *MEASUREMENT_FIELDS]
            for path, rows in ((tape_csv, tape), (scans_csv, scans)):
                with path.open("w", encoding="utf-8") as handle:
                    handle.write(",".join(header) + "\n")
                    for vid, values in rows:
                        handle.write(",".join([vid, *[str(values.get(h, "")) for h in header[1:]]]) + "\n")

            self.assertEqual(len(read_rows(scans_csv)), MIN_VOLUNTEERS * 2)
            self.assertEqual(main(["--tape", str(tape_csv), "--scans", str(scans_csv), "--out", str(out)]), 0)
            self.assertIn("PASSED", out.read_text(encoding="utf-8"))

    def test_rejects_impossible_values(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp, "tape.csv")
            path.write_text("volunteer_id,chestCm\nV01,900\n", encoding="utf-8")
            with self.assertRaises(ValueError):
                read_rows(path)


if __name__ == "__main__":
    unittest.main()
