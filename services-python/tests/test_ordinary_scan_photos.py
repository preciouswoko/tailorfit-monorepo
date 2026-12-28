"""Scans of people who stand naturally: arms against the body, a hand on the hip, hair on the neck, a tilted camera."""

import os
import sys

import pytest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from body_measurement_estimator import (
    AnalyzedView,
    BodyLandmarks,
    Point2D,
    estimate_from_views,
    ramanujan_ellipse_circumference,
)
from realistic_body import AVERAGE, HEIGHT_CM, LARGE, PX_PER_CM, make_person


def _measure(front, side):
    return estimate_from_views(front, side, HEIGHT_CM).measurements


@pytest.mark.parametrize("build", [AVERAGE, LARGE], ids=["average", "large"])
@pytest.mark.parametrize(
    "pose",
    [
        {"arm_angles": (30, 30)},
        {"arm_angles": (15, 15)},
        {"arm_angles": (10, 10)},
        {"arm_angles": (3, 3)},
        {"arm_angles": (3, 25)},
        {"left_hand_on_hip": True},
    ],
    ids=["arms-out", "arms-15", "arms-10", "arms-down", "one-arm-down", "hand-on-hip"],
)
def test_arm_position_barely_changes_the_torso(build, pose):
    measured = _measure(*make_person(build, **pose))

    for field, size in (("chestCm", build.chest), ("waistCm", build.waist), ("hipsCm", build.hips)):
        assert measured[field] == pytest.approx(ramanujan_ellipse_circumference(*size), rel=0.08), field


@pytest.mark.parametrize("hair", [(True, False), (False, True), (True, True)])
def test_hair_over_the_neck_is_not_measured_as_neck(hair):
    measured = _measure(*make_person(AVERAGE, hair_over_neck=hair))
    assert measured["neckCm"] == pytest.approx(ramanujan_ellipse_circumference(*AVERAGE.neck), abs=4)


@pytest.mark.parametrize("shift_cm", [-1.5, 1.0, 1.5])
def test_shoulders_slightly_off_centre_do_not_shrink_the_neck(shift_cm):
    measured = _measure(*make_person(AVERAGE, shoulders_off_centre_cm=shift_cm))
    assert measured["neckCm"] == pytest.approx(ramanujan_ellipse_circumference(*AVERAGE.neck), abs=1.5)


def test_inseam_runs_from_crotch_to_ankle_bone_even_when_the_camera_looks_down():
    front, side = make_person(AVERAGE)
    level = _measure(front, side)["inseamCm"]
    raised = {
        name: Point2D(point.x, point.y - 6 * PX_PER_CM) if "ankle" in name else point
        for name, point in front.landmarks.__dict__.items()
    }
    looking_down = _measure(AnalyzedView(BodyLandmarks(**raised), front.mask), side)["inseamCm"]

    assert level == pytest.approx((0.955 - 0.537) * HEIGHT_CM, abs=1.5)
    assert looking_down == pytest.approx(level, abs=1.5)


def test_seated_person_with_hands_in_their_lap_is_measured():
    front, side = make_person(AVERAGE)
    lm = front.landmarks
    hidden = Point2D(0.0, 0.0, visibility=0.05)
    legs = {f"{s}_{part}": hidden for s in ("left", "right") for part in ("knee", "ankle", "heel", "foot_index")}
    arms = {
        "left_elbow": Point2D(lm.left_hip.x - 30, lm.left_hip.y - 25),
        "right_elbow": Point2D(lm.right_hip.x + 30, lm.right_hip.y - 25),
        "left_wrist": Point2D(lm.left_hip.x - 4, lm.left_hip.y),
        "right_wrist": Point2D(lm.right_hip.x + 4, lm.right_hip.y),
    }
    seated = AnalyzedView(BodyLandmarks(**{**lm.__dict__, **legs, **arms}), front.mask)

    assert _measure(seated, side)["chestCm"] > 70


def test_someone_leaning_far_to_one_side_is_still_measured():
    front, side = make_person(AVERAGE)
    leaning = {
        name: Point2D(point.x + 35, point.y) if name.split("_")[-1] in ("shoulder", "elbow", "wrist") else point
        for name, point in front.landmarks.__dict__.items()
    }
    assert _measure(AnalyzedView(BodyLandmarks(**leaning), front.mask), side)["hipsCm"] > 60
