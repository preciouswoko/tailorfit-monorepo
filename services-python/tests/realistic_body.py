"""Simulated standing people whose joints sit inside the flesh, for photos taken in ordinary poses.

Unlike the simple figure in test_body_measurement_estimator.py, arms here can touch or overlap the torso, as they do when
someone stands naturally. Coordinates are centimetres, with x from the body's centre line and y down from the crown.
"""

import math
from dataclasses import dataclass

from body_measurement_estimator import AnalyzedView, BodyLandmarks, Point2D, SilhouetteMask

HEIGHT_CM = 165.0
PX_PER_CM = 2.0
_MARGIN_PX = 20
_HALF_WIDTH_CM = 75.0
_SHOULDER_Y, _HIP_Y, _KNEE_Y, _ANKLE_Y = 0.185, 0.48, 0.72, 0.955


@dataclass(frozen=True)
class Build:
    chest: tuple[float, float]
    waist: tuple[float, float]
    hips: tuple[float, float]
    neck: tuple[float, float]
    arm_radius: float


AVERAGE = Build(chest=(32.0, 22.3), waist=(27.2, 20.4), hips=(35.0, 24.3), neck=(11.6, 11.2), arm_radius=4.5)
LARGE = Build(chest=(45.6, 35.0), waist=(46.6, 38.8), hips=(49.5, 38.8), neck=(14.6, 14.1), arm_radius=5.8)


class _Canvas:
    def __init__(self) -> None:
        self.width = int(2 * _HALF_WIDTH_CM * PX_PER_CM)
        self.height = int(HEIGHT_CM * PX_PER_CM) + 2 * _MARGIN_PX
        self.rows = [[False] * self.width for _ in range(self.height)]

    def point(self, x: float, y: float) -> Point2D:
        return Point2D((x + _HALF_WIDTH_CM) * PX_PER_CM, y * PX_PER_CM + _MARGIN_PX)

    def span(self, y_px: int, left: float, right: float) -> None:
        for x in range(round(self.point(left, 0).x), round(self.point(right, 0).x)):
            self.rows[y_px][x] = True

    def column(self, levels: list[tuple[float, float, float]]) -> None:
        """Fills a shape given as (height fraction, centre, width) levels, joined by straight lines."""
        for (y0, c0, w0), (y1, c1, w1) in zip(levels, levels[1:]):
            top, bottom = (round(self.point(0, y * HEIGHT_CM).y) for y in (y0, y1))
            for y in range(top, bottom):
                t = (y - top) / (bottom - top)
                centre, half = c0 + (c1 - c0) * t, (w0 + (w1 - w0) * t) / 2
                self.span(y, centre - half, centre + half)

    def limb(self, start: tuple[float, float], end: tuple[float, float], radius: float) -> None:
        a, b, r = self.point(*start), self.point(*end), radius * PX_PER_CM
        dx, dy = b.x - a.x, b.y - a.y
        for y in range(int(min(a.y, b.y) - r), int(max(a.y, b.y) + r) + 1):
            for x in range(int(min(a.x, b.x) - r), int(max(a.x, b.x) + r) + 1):
                t = max(0.0, min(1.0, ((x - a.x) * dx + (y - a.y) * dy) / (dx * dx + dy * dy)))
                if math.hypot(x - a.x - t * dx, y - a.y - t * dy) <= r:
                    self.rows[y][x] = True


def _torso_levels(build: Build, axis: int, shoulder_width: float) -> list[tuple[float, float, float]]:
    def down(fraction: float) -> float:
        return _SHOULDER_Y + (_HIP_Y - _SHOULDER_Y) * fraction

    return [
        (0.0, 0, 8), (0.04, 0, 15), (0.10, 0, 14), (0.125, 0, build.neck[axis]), (0.16, 0, build.neck[axis]),
        (_SHOULDER_Y, 0, shoulder_width), (down(0.20), 0, build.chest[axis]), (down(0.28), 0, build.chest[axis]),
        (down(0.62), 0, build.waist[axis]), (down(0.72), 0, build.waist[axis]),
        (down(1.0), 0, build.hips[axis]), (down(1.2), 0, build.hips[axis]),
    ]


def make_person(
    build: Build,
    *,
    arm_angles: tuple[float, float] = (20.0, 20.0),
    left_hand_on_hip: bool = False,
    hair_over_neck: tuple[bool, bool] = (False, False),
    shoulders_off_centre_cm: float = 0.0,
) -> tuple[AnalyzedView, AnalyzedView]:
    front, side = _Canvas(), _Canvas()
    joint_x = 0.085 * HEIGHT_CM
    front.column(_torso_levels(build, 0, 2 * joint_x + 6))
    side.column([*_torso_levels(build, 1, build.chest[1] * 0.7), (_KNEE_Y, 0, 12), (_ANKLE_Y, 0, 8), (1.0, 0, 24)])
    thigh = build.hips[0] * 0.48
    leg_x = 0.05 * HEIGHT_CM + 1
    points: dict[str, Point2D] = {"nose": front.point(0, 0.08 * HEIGHT_CM)}

    for name, sign, angle, hair in zip(("left", "right"), (-1, 1), arm_angles, hair_over_neck):
        front.column([
            (0.53, sign * (build.hips[0] - thigh) / 2, thigh), (_KNEE_Y, sign * leg_x, 12),
            (_ANKLE_Y, sign * leg_x, 7.5), (1.0, sign * leg_x, 9),
        ])
        shoulder = (sign * joint_x, _SHOULDER_Y * HEIGHT_CM)
        on_hip = left_hand_on_hip and name == "left"
        tilt = 0.75 if on_hip else math.radians(angle)
        upper, lower, hand = 0.172 * HEIGHT_CM, 0.150 * HEIGHT_CM, 0.09 * HEIGHT_CM
        direction = (sign * math.sin(tilt), math.cos(tilt))
        elbow = (shoulder[0] + upper * direction[0], shoulder[1] + upper * direction[1])
        wrist = (
            (sign * build.hips[0] / 2, (_HIP_Y - 0.02) * HEIGHT_CM)
            if on_hip
            else (elbow[0] + lower * direction[0], elbow[1] + lower * direction[1])
        )
        front.limb(shoulder, elbow, build.arm_radius)
        front.limb(elbow, wrist, build.arm_radius * 0.7)
        if not on_hip:
            front.limb(wrist, (wrist[0] + hand * direction[0], wrist[1] + hand * direction[1]), 4)
        if hair:
            front.column([(0.04, sign * 4.5, 9), (0.26, sign * 4.5, 9)])
        points[f"{name}_shoulder"] = front.point(shoulder[0] + shoulders_off_centre_cm, shoulder[1])
        points[f"{name}_elbow"], points[f"{name}_wrist"] = front.point(*elbow), front.point(*wrist)
        for part, x, y in (
            ("ear", 7, 0.075), ("hip", 0.05 * HEIGHT_CM, _HIP_Y), ("knee", leg_x, _KNEE_Y), ("ankle", leg_x, _ANKLE_Y),
            ("heel", leg_x, 0.99), ("foot_index", leg_x, 0.995),
        ):
            points[f"{name}_{part}"] = front.point(sign * x, y * HEIGHT_CM)

    centre = front.point(0, 0).x
    side_points = {name: Point2D(centre, point.y) for name, point in points.items()}
    return (
        AnalyzedView(BodyLandmarks(**points), SilhouetteMask.from_rows(front.rows)),
        AnalyzedView(BodyLandmarks(**side_points), SilhouetteMask.from_rows(side.rows)),
    )
