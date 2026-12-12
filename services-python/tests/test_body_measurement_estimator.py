import math
import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from body_measurement_estimator import (
    AnalyzedView,
    BodyLandmarks,
    BodyScanDetectionError,
    Point2D,
    SilhouetteMask,
    estimate_measurements_from_views,
    ramanujan_ellipse_circumference,
)


def _draw_rect(grid: list[list[bool]], x0: float, x1: float, y0: float, y1: float) -> None:
    h = len(grid)
    w = len(grid[0])
    for y in range(max(0, int(round(y0))), min(h, int(round(y1)))):
        row = grid[y]
        for x in range(max(0, int(round(x0))), min(w, int(round(x1)))):
            row[x] = True


def _make_synthetic_person(
    *,
    height_cm: float = 175.0,
    chest_w_cm: float = 34.0,
    chest_d_cm: float = 24.0,
    waist_w_cm: float = 28.0,
    waist_d_cm: float = 21.0,
    hip_w_cm: float = 36.0,
    hip_d_cm: float = 25.0,
    neck_w_cm: float = 12.0,
    neck_d_cm: float = 11.5,
    front_px_per_cm: float = 2.0,
    side_px_per_cm: float = 2.0,
    include_detached_arms: bool = True,
) -> tuple[AnalyzedView, AnalyzedView]:
    """Builds exact synthetic front & side silhouettes + landmarks at known cm dimensions."""
    img_w, img_h = 300, 440

    def build_view(px_per_cm: float, is_front: bool) -> AnalyzedView:
        grid = [[False] * img_w for _ in range(img_h)]
        cx = img_w / 2.0
        top_y = 40.0
        bot_y = top_y + height_cm * px_per_cm

        # Anatomical vertical levels (fraction of stature from crown)
        ear_y = top_y + height_cm * 0.075 * px_per_cm
        nose_y = top_y + height_cm * 0.080 * px_per_cm
        neck_top_y = top_y + height_cm * 0.115 * px_per_cm
        sh_y = top_y + height_cm * 0.185 * px_per_cm
        hp_y = top_y + height_cm * 0.485 * px_per_cm
        torso_px = hp_y - sh_y
        knee_y = top_y + height_cm * 0.725 * px_per_cm
        ankle_y = top_y + height_cm * 0.955 * px_per_cm

        # Head
        head_half = (8.0 if is_front else 10.0) * px_per_cm
        _draw_rect(grid, cx - head_half, cx + head_half, top_y, neck_top_y)

        # Neck
        nw = (neck_w_cm if is_front else neck_d_cm) * px_per_cm / 2.0
        _draw_rect(grid, cx - nw, cx + nw, neck_top_y, sh_y)

        # Chest band (0..45% of torso)
        cw = (chest_w_cm if is_front else chest_d_cm) * px_per_cm / 2.0
        _draw_rect(grid, cx - cw, cx + cw, sh_y, sh_y + torso_px * 0.46)

        # Tapered natural waist band (46..85% of torso)
        ww = (waist_w_cm if is_front else waist_d_cm) * px_per_cm / 2.0
        _draw_rect(grid, cx - ww, cx + ww, sh_y + torso_px * 0.46, sh_y + torso_px * 0.86)

        # Hips band (86..120% of torso)
        hw = (hip_w_cm if is_front else hip_d_cm) * px_per_cm / 2.0
        _draw_rect(grid, cx - hw, cx + hw, sh_y + torso_px * 0.86, sh_y + torso_px * 1.22)

        # Legs down to soles
        leg_half = (12.0 if is_front else 8.0) * px_per_cm
        _draw_rect(grid, cx - leg_half, cx + leg_half, sh_y + torso_px * 1.22, bot_y)

        # Detached arms in A-pose (separated by a 6 cm gap from torso)
        if is_front and include_detached_arms:
            gap = 6.0 * px_per_cm
            arm_w = 7.0 * px_per_cm
            _draw_rect(grid, cx - cw - gap - arm_w, cx - cw - gap, sh_y + 8, hp_y + 15)
            _draw_rect(grid, cx + cw + gap, cx + cw + gap + arm_w, sh_y + 8, hp_y + 15)

        sh_half = (18.5 * px_per_cm) if is_front else 1.0
        hp_half = (11.0 * px_per_cm) if is_front else 1.0
        arm_upper = 29.5 * px_per_cm
        arm_lower = 26.5 * px_per_cm

        lm = BodyLandmarks(
            nose=Point2D(cx, nose_y),
            left_ear=Point2D(cx - (6 if is_front else 0), ear_y),
            right_ear=Point2D(cx + (6 if is_front else 0), ear_y),
            left_shoulder=Point2D(cx - sh_half, sh_y),
            right_shoulder=Point2D(cx + sh_half, sh_y),
            left_elbow=Point2D(cx - sh_half - 10, sh_y + arm_upper),
            right_elbow=Point2D(cx + sh_half + 10, sh_y + arm_upper),
            left_wrist=Point2D(cx - sh_half - 14, sh_y + arm_upper + arm_lower),
            right_wrist=Point2D(cx + sh_half + 14, sh_y + arm_upper + arm_lower),
            left_hip=Point2D(cx - hp_half, hp_y),
            right_hip=Point2D(cx + hp_half, hp_y),
            left_knee=Point2D(cx - hp_half, knee_y),
            right_knee=Point2D(cx + hp_half, knee_y),
            left_ankle=Point2D(cx - hp_half, ankle_y),
            right_ankle=Point2D(cx + hp_half, ankle_y),
            left_heel=Point2D(cx - hp_half, bot_y),
            right_heel=Point2D(cx + hp_half, bot_y),
            left_foot_index=Point2D(cx - hp_half, bot_y),
            right_foot_index=Point2D(cx + hp_half, bot_y),
        )
        return AnalyzedView(landmarks=lm, mask=SilhouetteMask.from_rows(grid))

    return (
        build_view(front_px_per_cm, is_front=True),
        build_view(side_px_per_cm, is_front=False),
    )


class TestBodyMeasurementEstimator(unittest.TestCase):
    def test_ramanujan_ellipse_circumference_exact_for_circle_and_ellipse(self):
        # Circle of diameter 20 cm -> circumference = 20 * pi
        self.assertAlmostEqual(
            ramanujan_ellipse_circumference(20.0, 20.0),
            20.0 * math.pi,
            places=5,
        )
        # Known 34 x 24 cm chest ellipse (~91.9 cm)
        chest = ramanujan_ellipse_circumference(34.0, 24.0)
        self.assertGreater(chest, 91.0)
        self.assertLess(chest, 93.0)

        with self.assertRaises(BodyScanDetectionError):
            ramanujan_ellipse_circumference(0.0, 24.0)

    def test_synthetic_person_measurements_match_ground_truth_and_ignore_arms(self):
        front, side = _make_synthetic_person(
            height_cm=175.0,
            chest_w_cm=34.0,
            chest_d_cm=24.0,
            waist_w_cm=28.0,
            waist_d_cm=21.0,
            hip_w_cm=36.0,
            hip_d_cm=25.0,
            neck_w_cm=12.0,
            neck_d_cm=11.5,
            include_detached_arms=True,
        )
        res = estimate_measurements_from_views(front, side, height_cm=175.0)

        expected_chest = ramanujan_ellipse_circumference(34.0, 24.0)
        expected_waist = ramanujan_ellipse_circumference(28.0, 21.0)
        expected_hips = ramanujan_ellipse_circumference(36.0, 25.0)
        expected_neck = ramanujan_ellipse_circumference(12.0, 11.5)

        self.assertAlmostEqual(res["chestCm"], expected_chest, delta=1.5)
        self.assertAlmostEqual(res["waistCm"], expected_waist, delta=1.5)
        self.assertAlmostEqual(res["hipsCm"], expected_hips, delta=1.5)
        self.assertAlmostEqual(res["neckCm"], expected_neck, delta=1.5)
        self.assertGreater(res["shoulderCm"], 35.0)
        self.assertLess(res["shoulderCm"], 50.0)
        self.assertGreater(res["sleeveCm"], 54.0)
        self.assertLess(res["sleeveCm"], 66.0)
        self.assertGreater(res["inseamCm"], 68.0)
        self.assertLess(res["inseamCm"], 82.0)

    def test_independent_scale_calibration_between_front_and_side_photos(self):
        # Side photo taken further away (1.5 px/cm vs 2.0 px/cm front)
        front_a, side_a = _make_synthetic_person(front_px_per_cm=2.0, side_px_per_cm=2.0)
        front_b, side_b = _make_synthetic_person(front_px_per_cm=2.0, side_px_per_cm=1.5)

        res_a = estimate_measurements_from_views(front_a, side_a, height_cm=175.0)
        res_b = estimate_measurements_from_views(front_b, side_b, height_cm=175.0)

        self.assertAlmostEqual(res_a["chestCm"], res_b["chestCm"], delta=1.5)
        self.assertAlmostEqual(res_a["waistCm"], res_b["waistCm"], delta=1.5)
        self.assertAlmostEqual(res_a["hipsCm"], res_b["hipsCm"], delta=1.5)

    def test_distinguishes_slender_vs_broad_build_at_same_height(self):
        slender_f, slender_s = _make_synthetic_person(
            height_cm=175.0,
            chest_w_cm=30.0,
            chest_d_cm=20.0,
            waist_w_cm=24.0,
            waist_d_cm=18.0,
            hip_w_cm=32.0,
            hip_d_cm=21.0,
        )
        broad_f, broad_s = _make_synthetic_person(
            height_cm=175.0,
            chest_w_cm=42.0,
            chest_d_cm=30.0,
            waist_w_cm=38.0,
            waist_d_cm=28.0,
            hip_w_cm=43.0,
            hip_d_cm=30.0,
        )

        slender = estimate_measurements_from_views(slender_f, slender_s, height_cm=175.0)
        broad = estimate_measurements_from_views(broad_f, broad_s, height_cm=175.0)

        self.assertGreater(broad["chestCm"] - slender["chestCm"], 25.0)
        self.assertGreater(broad["waistCm"] - slender["waistCm"], 25.0)
        self.assertGreater(broad["hipsCm"] - slender["hipsCm"], 20.0)

    def test_rejects_photo_with_cropped_feet(self):
        front, side = _make_synthetic_person()
        hidden = Point2D(0.0, 0.0, visibility=0.05)
        cropped_lm = BodyLandmarks(
            nose=front.landmarks.nose,
            left_ear=front.landmarks.left_ear,
            right_ear=front.landmarks.right_ear,
            left_shoulder=front.landmarks.left_shoulder,
            right_shoulder=front.landmarks.right_shoulder,
            left_elbow=front.landmarks.left_elbow,
            right_elbow=front.landmarks.right_elbow,
            left_wrist=front.landmarks.left_wrist,
            right_wrist=front.landmarks.right_wrist,
            left_hip=front.landmarks.left_hip,
            right_hip=front.landmarks.right_hip,
            left_knee=front.landmarks.left_knee,
            right_knee=front.landmarks.right_knee,
            left_ankle=hidden,
            right_ankle=hidden,
            left_heel=hidden,
            right_heel=hidden,
            left_foot_index=hidden,
            right_foot_index=hidden,
        )
        with self.assertRaises(BodyScanDetectionError) as ctx:
            estimate_measurements_from_views(
                AnalyzedView(landmarks=cropped_lm, mask=front.mask),
                side,
                height_cm=175.0,
            )
        self.assertIn("full body", str(ctx.exception).lower())

    def test_rejects_subject_too_small_in_frame(self):
        front, side = _make_synthetic_person(front_px_per_cm=0.35)
        with self.assertRaises(BodyScanDetectionError) as ctx:
            estimate_measurements_from_views(front, side, height_cm=175.0)
        self.assertIn("too small", str(ctx.exception).lower())


if __name__ == "__main__":
    unittest.main()
