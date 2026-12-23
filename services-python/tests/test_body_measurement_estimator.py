import math
import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from body_measurement_estimator import (
    AnalyzedView,
    BodyLandmarks,
    BodyScanDetectionError,
    MEASUREMENT_FIELDS,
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
    bicep_w_cm: float = 10.0,
    wrist_w_cm: float = 5.5,
    thigh_w_cm: float = 17.0,
    knee_w_cm: float = 12.0,
    ankle_w_cm: float = 7.5,
    thigh_centre_cm: float = 9.5,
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

        # Two legs, tapering from thigh to knee to ankle, with a 1 cm gap at the midline
        legs_top_y = sh_y + torso_px * 1.22
        leg_levels = (
            (legs_top_y, (thigh_centre_cm if is_front else 0.0), (thigh_w_cm if is_front else thigh_w_cm * 0.95)),
            (knee_y, (11.0 if is_front else 0.0), (knee_w_cm if is_front else knee_w_cm * 0.95)),
            (ankle_y, (11.0 if is_front else 0.0), (ankle_w_cm if is_front else ankle_w_cm * 0.85)),
            (bot_y, (11.0 if is_front else 0.0), (9.0 if is_front else 24.0)),
        )
        for (y0, c0, w0), (y1, c1, w1) in zip(leg_levels, leg_levels[1:]):
            for y in range(int(round(y0)), int(round(y1))):
                t = (y - y0) / max(1.0, y1 - y0)
                centre_cm = c0 + (c1 - c0) * t
                half_w = (w0 + (w1 - w0) * t) * px_per_cm / 2.0
                sides = (-1, 1) if is_front else (0,)
                for side_sign in sides:
                    centre = cx + side_sign * centre_cm * px_per_cm
                    _draw_rect(grid, centre - half_w, centre + half_w, y, y + 1)

        sh_half = (18.5 * px_per_cm) if is_front else 1.0
        hp_half = (11.0 * px_per_cm) if is_front else 1.0
        arm_upper = 29.5 * px_per_cm
        arm_lower = 26.5 * px_per_cm
        # A-pose: arms slant out ~34 degrees, clear of the torso
        elbow_dx = 17.5 * px_per_cm
        elbow_dy = math.sqrt(arm_upper**2 - elbow_dx**2)
        wrist_dx = elbow_dx * arm_lower / arm_upper
        wrist_dy = elbow_dy * arm_lower / arm_upper

        if is_front and include_detached_arms:
            for side_sign in (-1, 1):
                shoulder_x = cx + side_sign * sh_half
                elbow_x = shoulder_x + side_sign * elbow_dx
                wrist_x = elbow_x + side_sign * wrist_dx
                segments = (
                    (sh_y, shoulder_x, sh_y + elbow_dy, elbow_x, bicep_w_cm),
                    (sh_y + elbow_dy, elbow_x, sh_y + elbow_dy + wrist_dy, wrist_x, wrist_w_cm),
                )
                for y0, x0, y1, x1, width_cm in segments:
                    # A horizontal row cuts a slanted limb, so its run is wider than the limb by 1 / cos(tilt).
                    tilt = math.atan2(abs(x1 - x0), y1 - y0)
                    half_run = width_cm * px_per_cm / math.cos(tilt) / 2.0
                    # The arm joins the body at the armpit, 6 cm below the shoulder line.
                    for y in range(int(round(max(y0, sh_y + 6 * px_per_cm))), int(round(y1))):
                        t = (y - y0) / max(1.0, y1 - y0)
                        centre = x0 + (x1 - x0) * t
                        _draw_rect(grid, centre - half_run, centre + half_run, y, y + 1)

        lm = BodyLandmarks(
            nose=Point2D(cx, nose_y),
            left_ear=Point2D(cx - (6 if is_front else 0), ear_y),
            right_ear=Point2D(cx + (6 if is_front else 0), ear_y),
            left_shoulder=Point2D(cx - sh_half, sh_y),
            right_shoulder=Point2D(cx + sh_half, sh_y),
            left_elbow=Point2D(cx - sh_half - elbow_dx, sh_y + elbow_dy),
            right_elbow=Point2D(cx + sh_half + elbow_dx, sh_y + elbow_dy),
            left_wrist=Point2D(cx - sh_half - elbow_dx - wrist_dx, sh_y + elbow_dy + wrist_dy),
            right_wrist=Point2D(cx + sh_half + elbow_dx + wrist_dx, sh_y + elbow_dy + wrist_dy),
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

    def test_seated_or_adaptive_photo_without_feet_estimates_upper_body(self):
        front, side = _make_synthetic_person(height_cm=175.0)
        hidden = Point2D(0.0, 0.0, visibility=0.05)
        seated_lm = BodyLandmarks(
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
            left_knee=hidden,
            right_knee=hidden,
            left_ankle=hidden,
            right_ankle=hidden,
            left_heel=hidden,
            right_heel=hidden,
            left_foot_index=hidden,
            right_foot_index=hidden,
        )
        res = estimate_measurements_from_views(
            AnalyzedView(landmarks=seated_lm, mask=front.mask),
            side,
            height_cm=175.0,
        )
        self.assertEqual(set(res), set(MEASUREMENT_FIELDS))
        self.assertGreater(res["chestCm"], 70.0)
        self.assertGreater(res["waistCm"], 55.0)
        self.assertGreater(res["hipsCm"], 75.0)

    def _without_feet(self, view, photo_height=None):
        """The same person with no feet detected, in a photo cut off at photo_height."""
        hidden = Point2D(0.0, 0.0, visibility=0.05)
        feet = {f"{side}_{part}": hidden for side in ("left", "right") for part in ("ankle", "heel", "foot_index")}
        height = photo_height or view.mask.height
        return AnalyzedView(
            landmarks=BodyLandmarks(**{**view.landmarks.__dict__, **feet}),
            mask=SilhouetteMask(width=view.mask.width, height=height, row_accessor=view.mask._row),
        )

    def test_standing_photo_cut_off_below_the_knees_is_rejected(self):
        front, side = _make_synthetic_person(height_cm=175.0)
        cropped = self._without_feet(front, photo_height=int(front.landmarks.left_knee.y) + 30)
        with self.assertRaises(BodyScanDetectionError) as ctx:
            estimate_measurements_from_views(cropped, side, height_cm=175.0)
        self.assertIn("step back", str(ctx.exception).lower())

    def test_person_without_lower_legs_who_is_fully_in_the_photo_is_accepted(self):
        front, side = _make_synthetic_person(height_cm=175.0)
        res = estimate_measurements_from_views(self._without_feet(front), side, height_cm=175.0)
        self.assertEqual(set(res), set(MEASUREMENT_FIELDS))

    def test_rejects_photo_without_upper_body(self):
        front, side = _make_synthetic_person()
        hidden = Point2D(0.0, 0.0, visibility=0.05)
        missing_upper = BodyLandmarks(
            **{
                **front.landmarks.__dict__,
                "left_hip": hidden,
                "right_hip": hidden,
            }
        )
        with self.assertRaises(BodyScanDetectionError) as ctx:
            estimate_measurements_from_views(
                AnalyzedView(landmarks=missing_upper, mask=front.mask),
                side,
                height_cm=175.0,
            )
        self.assertIn("upper body", str(ctx.exception).lower())

    def test_rejects_subject_too_small_in_frame(self):
        front, side = _make_synthetic_person(front_px_per_cm=0.35)
        with self.assertRaises(BodyScanDetectionError) as ctx:
            estimate_measurements_from_views(front, side, height_cm=175.0)
        self.assertIn("too small", str(ctx.exception).lower())

    def test_returns_all_fifteen_measurements(self):
        front, side = _make_synthetic_person()
        res = estimate_measurements_from_views(front, side, height_cm=175.0)

        self.assertEqual(len(MEASUREMENT_FIELDS), 15)
        self.assertEqual(set(res), set(MEASUREMENT_FIELDS))
        for name in MEASUREMENT_FIELDS:
            self.assertGreaterEqual(res[name], 1.0, name)
            self.assertLessEqual(res[name], 300.0, name)

    def test_limb_girths_match_ground_truth_on_slanted_arms(self):
        front, side = _make_synthetic_person(bicep_w_cm=10.0, wrist_w_cm=5.5, thigh_w_cm=17.0, knee_w_cm=12.0)
        res = estimate_measurements_from_views(front, side, height_cm=175.0)

        self.assertAlmostEqual(res["bicepCm"], ramanujan_ellipse_circumference(10.0, 9.5), delta=2.0)
        self.assertAlmostEqual(res["wristCm"], ramanujan_ellipse_circumference(5.5, 5.5 * 0.70), delta=2.0)
        self.assertAlmostEqual(res["thighCm"], ramanujan_ellipse_circumference(17.0, 17.0 * 0.95), delta=2.0)
        self.assertAlmostEqual(res["kneeCm"], ramanujan_ellipse_circumference(12.0, 12.0 * 0.95), delta=2.0)
        # Measured a little above the ankle bone, where the leg is already widening
        self.assertAlmostEqual(res["ankleCm"], ramanujan_ellipse_circumference(7.5, 7.5 * 0.85), delta=2.5)

    def test_limb_girths_follow_the_silhouette(self):
        slim_f, slim_s = _make_synthetic_person(bicep_w_cm=8.5, thigh_w_cm=15.0, knee_w_cm=11.0)
        full_f, full_s = _make_synthetic_person(bicep_w_cm=12.0, thigh_w_cm=20.0, knee_w_cm=13.5)

        slim = estimate_measurements_from_views(slim_f, slim_s, height_cm=175.0)
        full = estimate_measurements_from_views(full_f, full_s, height_cm=175.0)

        self.assertGreater(full["bicepCm"] - slim["bicepCm"], 8.0)
        self.assertGreater(full["thighCm"] - slim["thighCm"], 12.0)
        self.assertGreater(full["kneeCm"] - slim["kneeCm"], 5.0)

    def test_thighs_touching_at_the_midline_are_measured_one_leg_at_a_time(self):
        # 19 cm thighs centred 9.5 cm from the midline meet there, as they often do just below the crotch.
        # At 1 px/cm a run that crosses the midline by even a pixel picks up the other leg (+4.6 cm before the fix).
        front, side = _make_synthetic_person(
            thigh_w_cm=19.0, thigh_centre_cm=9.5, front_px_per_cm=1.0, side_px_per_cm=1.0
        )
        res = estimate_measurements_from_views(front, side, height_cm=175.0)

        self.assertAlmostEqual(res["thighCm"], ramanujan_ellipse_circumference(19.0, 19.0 * 0.95), delta=2.0)

    def test_lengths_are_consistent_with_each_other(self):
        front, side = _make_synthetic_person()
        res = estimate_measurements_from_views(front, side, height_cm=175.0)

        self.assertGreater(res["outseamCm"], res["inseamCm"])
        self.assertGreater(res["topLengthCm"], res["backLengthCm"])
        self.assertGreater(res["backLengthCm"], 30.0)
        self.assertLess(res["backLengthCm"], 52.0)
        self.assertGreater(res["outseamCm"], 95.0)
        self.assertLess(res["outseamCm"], 120.0)

    def test_hidden_arms_fall_back_to_typical_proportions(self):
        front, side = _make_synthetic_person(include_detached_arms=False)
        hidden = Point2D(0.0, 0.0, visibility=0.05)
        lm = front.landmarks
        no_arms = BodyLandmarks(
            **{
                **lm.__dict__,
                "left_elbow": hidden,
                "right_elbow": hidden,
                "left_wrist": hidden,
                "right_wrist": hidden,
            }
        )
        res = estimate_measurements_from_views(AnalyzedView(landmarks=no_arms, mask=front.mask), side, height_cm=175.0)

        self.assertAlmostEqual(res["bicepCm"], 175.0 * 0.17, delta=0.1)
        self.assertAlmostEqual(res["wristCm"], 175.0 * 0.095, delta=0.1)
        self.assertAlmostEqual(res["sleeveCm"], 175.0 * 0.345, delta=0.1)


if __name__ == "__main__":
    unittest.main()
