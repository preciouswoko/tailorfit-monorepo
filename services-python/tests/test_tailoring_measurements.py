"""The measurements tailors use beyond the basic ones: stomach, underbust, calf, armhole, agbada length and the rest."""

import os
import sys
from dataclasses import replace

import pytest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from body_measurement_estimator import (
    AnalyzedView,
    SilhouetteMask,
    estimate_from_views,
    ramanujan_ellipse_circumference,
)
from realistic_body import AVERAGE, HEIGHT_CM, LARGE, PX_PER_CM, make_person
from tailoring_measurements import BodyBasis, follow_weight, work_out


def _measure(build, weight_kg=None, **pose):
    return estimate_from_views(*make_person(build, **pose), HEIGHT_CM, weight_kg).measurements


def _widen_side(view, from_torso, to_torso, extra_cm):
    """The side view with the body `extra_cm` deeper between two levels, given as shares of shoulders to hips."""
    lm = view.landmarks
    torso = lm.left_hip.y - lm.left_shoulder.y
    top, bottom = (int(lm.left_shoulder.y + torso * level) for level in (from_torso, to_torso))
    rows = [list(view.mask._row(y)) for y in range(view.mask.height)]
    for y in range(top, bottom):
        edge = max(x for x, filled in enumerate(rows[y]) if filled)
        for x in range(edge, edge + int(extra_cm * PX_PER_CM)):
            rows[y][x] = True
    return AnalyzedView(lm, SilhouetteMask.from_rows(rows))


BROAD = replace(AVERAGE, chest=(40.0, 27.0))


@pytest.mark.parametrize(
    ("build", "weight_kg"),
    [(AVERAGE, None), (AVERAGE, 62.0), (BROAD, None), (BROAD, 70.0), (LARGE, None)],
    ids=["average", "average-with-weight", "broad", "broad-with-weight", "large"],
)
def test_measurements_agree_with_each_other(build, weight_kg):
    m = _measure(build, weight_kg)

    assert m["stomachCm"] >= m["waistCm"]
    assert m["underbustCm"] <= m["chestCm"]
    assert m["highHipCm"] <= max(m["hipsCm"], m["stomachCm"]) * 1.02
    assert m["calfCm"] > m["ankleCm"]
    assert m["shoulderToBustCm"] < m["shoulderToUnderbustCm"] < m["halfLengthCm"]
    assert m["elbowLengthCm"] < m["sleeveCm"]
    assert m["crotchDepthCm"] < m["kneeLengthCm"] < m["outseamCm"]
    assert m["jacketLengthCm"] < m["agbadaLengthCm"] < m["gownLengthCm"] < HEIGHT_CM


def test_a_round_stomach_is_measured_apart_from_the_waist():
    front, side = make_person(AVERAGE)
    flat = estimate_from_views(front, side, HEIGHT_CM).measurements
    round_ = estimate_from_views(front, _widen_side(side, 0.75, 0.92, 7), HEIGHT_CM).measurements

    assert round_["stomachCm"] > flat["stomachCm"] + 6
    assert round_["waistCm"] == pytest.approx(flat["waistCm"], abs=0.5)


def test_bust_below_the_armpits_is_measured_at_its_fullest():
    front, side = make_person(AVERAGE)
    flat = estimate_from_views(front, side, HEIGHT_CM).measurements
    full = estimate_from_views(front, _widen_side(side, 0.30, 0.38, 7), HEIGHT_CM).measurements

    assert full["chestCm"] > flat["chestCm"] + 5
    assert full["underbustCm"] == pytest.approx(flat["underbustCm"], abs=0.5)


def test_elbow_and_forearm_follow_the_arm():
    m = _measure(AVERAGE)
    assert m["elbowCm"] == pytest.approx(ramanujan_ellipse_circumference(9.0, 8.1), abs=2)
    assert m["forearmCm"] == pytest.approx(ramanujan_ellipse_circumference(6.3, 5.7), abs=2)


def test_knee_length_runs_from_waist_to_knee():
    m = _measure(AVERAGE)
    assert m["kneeLengthCm"] == pytest.approx((0.72 - 0.185 - 0.295 * 0.62) * HEIGHT_CM, abs=3)


def test_worked_out_measurements_match_the_average_adults_of_the_survey():
    """Mean man of ANSUR II (US Army, 2012), whose own averages the lines must give back."""
    man = BodyBasis(
        height=175.6, chest=105.9, hips=102.0, shoulder=46.6, sleeve=59.3, wrist=17.6, ankle=22.9, back_length=47.0,
        waist_to_crotch=21.1, waist_to_knee=56.8, nape_to_floor=151.7, hip_depth=24.6,
    )
    worked_out = work_out(man)
    assert worked_out["headCm"] == pytest.approx(57.4, abs=1)
    assert worked_out["acrossBackCm"] == pytest.approx(45.0, abs=1)
    assert worked_out["crotchLengthCm"] == pytest.approx(62.2, abs=1.5)
    assert worked_out["agbadaWidthCm"] == pytest.approx(142.8, abs=1.5)


def test_dependent_girths_move_as_much_as_the_girth_they_belong_to():
    before = {"waistCm": 80.0, "stomachCm": 90.0, "headCm": 57.0}
    after = follow_weight(before, {**before, "waistCm": 88.0})
    assert after == {"waistCm": 88.0, "stomachCm": pytest.approx(99.0), "headCm": 57.0}
