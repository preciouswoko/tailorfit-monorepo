"""Photo-based body measurement estimator using MediaPipe Pose Landmarker + Segmentation.

Takes a front photo, a side photo, and the user's height in centimetres, calibrates
each view independently from the subject's segmented stature, extracts torso widths
and side depths around key anatomical landmarks, and estimates circumferences using
Ramanujan's ellipse perimeter formula. When the customer gives their weight, girths are blended with what is typical for
their height and weight (`weight_based_girths.py`). Photos in loose or long clothing are refused.

Privacy (NDPA): photos are processed strictly in memory and never persisted to disk
or logged. Outputs are always labeled as estimates (`isEstimate=True`).
"""

from __future__ import annotations

import io
import math
import os
import statistics
from dataclasses import dataclass
from typing import Callable, Optional, Sequence

from weight_based_girths import blend, expected_girths_cm, looks_loosely_clothed

# The method names how a scan was measured. The backend only compares scans made with the same method, so change the
# name whenever the numbers change.
METHOD_MEDIAPIPE_SILHOUETTE = "mediapipe_pose_silhouette_v3"
METHOD_MEDIAPIPE_SILHOUETTE_WEIGHT = "mediapipe_pose_silhouette_weight_v3"

DEFAULT_POSE_MODEL_PATH = "/models/pose_landmarker_full.task"
POSE_MODEL_URL = (
    "https://storage.googleapis.com/mediapipe-models/pose_landmarker/"
    "pose_landmarker_full/float16/1/pose_landmarker_full.task"
)

MIN_VISIBILITY = 0.35
MIN_SUBJECT_HEIGHT_FRACTION = 0.25
MASK_THRESHOLD = 0.5
# Shin centres at least this far apart leave a visible gap between bare or trousered legs.
MIN_SHIN_SEPARATION_CM = 18.0

# MediaPipe Pose 33-landmark indices
_LM_NOSE = 0
_LM_LEFT_EYE = 2
_LM_RIGHT_EYE = 5
_LM_LEFT_EAR = 7
_LM_RIGHT_EAR = 8
_LM_LEFT_SHOULDER = 11
_LM_RIGHT_SHOULDER = 12
_LM_LEFT_ELBOW = 13
_LM_RIGHT_ELBOW = 14
_LM_LEFT_WRIST = 15
_LM_RIGHT_WRIST = 16
_LM_LEFT_HIP = 23
_LM_RIGHT_HIP = 24
_LM_LEFT_KNEE = 25
_LM_RIGHT_KNEE = 26
_LM_LEFT_ANKLE = 27
_LM_RIGHT_ANKLE = 28
_LM_LEFT_HEEL = 29
_LM_RIGHT_HEEL = 30
_LM_LEFT_FOOT_INDEX = 31
_LM_RIGHT_FOOT_INDEX = 32


# The 15 measurements every successful scan returns, named as in the TailorFit API (height comes from the customer).
MEASUREMENT_FIELDS = (
    "chestCm",
    "waistCm",
    "hipsCm",
    "shoulderCm",
    "sleeveCm",
    "neckCm",
    "inseamCm",
    "bicepCm",
    "wristCm",
    "backLengthCm",
    "topLengthCm",
    "outseamCm",
    "thighCm",
    "kneeCm",
    "ankleCm",
)


class BodyScanDetectionError(ValueError):
    """Raised when a front or side photo cannot be reliably measured."""


@dataclass(frozen=True)
class ScanEstimate:
    measurements: dict[str, float]
    method: str


@dataclass(frozen=True)
class Point2D:
    x: float
    y: float
    visibility: float = 1.0


@dataclass(frozen=True)
class BodyLandmarks:
    nose: Point2D
    left_ear: Point2D
    right_ear: Point2D
    left_shoulder: Point2D
    right_shoulder: Point2D
    left_elbow: Point2D
    right_elbow: Point2D
    left_wrist: Point2D
    right_wrist: Point2D
    left_hip: Point2D
    right_hip: Point2D
    left_knee: Point2D
    right_knee: Point2D
    left_ankle: Point2D
    right_ankle: Point2D
    left_heel: Point2D
    right_heel: Point2D
    left_foot_index: Point2D
    right_foot_index: Point2D

    @staticmethod
    def from_mediapipe(landmarks: Sequence, image_width: int, image_height: int) -> "BodyLandmarks":
        if len(landmarks) < 33:
            raise BodyScanDetectionError("Incomplete pose landmarks detected in photo.")

        def pt(idx: int) -> Point2D:
            lm = landmarks[idx]
            vis = getattr(lm, "visibility", 1.0)
            if vis is None:
                vis = 1.0
            return Point2D(
                x=float(lm.x) * image_width,
                y=float(lm.y) * image_height,
                visibility=float(vis),
            )

        return BodyLandmarks(
            nose=pt(_LM_NOSE),
            left_ear=pt(_LM_LEFT_EAR),
            right_ear=pt(_LM_RIGHT_EAR),
            left_shoulder=pt(_LM_LEFT_SHOULDER),
            right_shoulder=pt(_LM_RIGHT_SHOULDER),
            left_elbow=pt(_LM_LEFT_ELBOW),
            right_elbow=pt(_LM_RIGHT_ELBOW),
            left_wrist=pt(_LM_LEFT_WRIST),
            right_wrist=pt(_LM_RIGHT_WRIST),
            left_hip=pt(_LM_LEFT_HIP),
            right_hip=pt(_LM_RIGHT_HIP),
            left_knee=pt(_LM_LEFT_KNEE),
            right_knee=pt(_LM_RIGHT_KNEE),
            left_ankle=pt(_LM_LEFT_ANKLE),
            right_ankle=pt(_LM_RIGHT_ANKLE),
            left_heel=pt(_LM_LEFT_HEEL),
            right_heel=pt(_LM_RIGHT_HEEL),
            left_foot_index=pt(_LM_LEFT_FOOT_INDEX),
            right_foot_index=pt(_LM_RIGHT_FOOT_INDEX),
        )


class SilhouetteMask:
    """Lightweight 2D binary foreground mask backed by either a NumPy array or Python rows."""

    def __init__(self, width: int, height: int, row_accessor: Callable[[int], Sequence[bool]]):
        if width <= 0 or height <= 0:
            raise BodyScanDetectionError("Invalid image dimensions.")
        self.width = width
        self.height = height
        self._row = row_accessor

    @classmethod
    def from_rows(cls, rows: Sequence[Sequence[bool]]) -> "SilhouetteMask":
        height = len(rows)
        width = len(rows[0]) if height > 0 else 0
        return cls(width=width, height=height, row_accessor=lambda y: rows[y])

    @classmethod
    def from_numpy(cls, mask_array, threshold: float = MASK_THRESHOLD) -> "SilhouetteMask":
        import numpy as np

        arr = np.asarray(mask_array)
        if arr.ndim == 3:
            arr = arr[:, :, 0]
        binary = arr >= threshold
        height, width = int(binary.shape[0]), int(binary.shape[1])
        return cls(width=width, height=height, row_accessor=lambda y: binary[y])

    def vertical_bounds(self, x_min: int, x_max: int) -> Optional[tuple[int, int]]:
        """Returns (top_y, bottom_y) of foreground pixels within [x_min, x_max]."""
        lo = max(0, x_min)
        hi = min(self.width - 1, x_max)
        if lo > hi:
            return None

        top_y: Optional[int] = None
        bottom_y: Optional[int] = None
        for y in range(self.height):
            row = self._row(y)
            has_fg = False
            for x in range(lo, hi + 1):
                if row[x]:
                    has_fg = True
                    break
            if has_fg:
                if top_y is None:
                    top_y = y
                bottom_y = y
        if top_y is None or bottom_y is None:
            return None
        return (top_y, bottom_y)

    def contiguous_span_around(
        self,
        y: int,
        center_x: float,
        x_min: int,
        x_max: int,
        gap_tolerance: int = 2,
    ) -> Optional[float]:
        """Measures the contiguous foreground run crossing `center_x` on row `y`.

        Walking outward from the torso center stops at background gaps (such as the
        space between torso and arms in an A-pose), preventing arm pixels from
        inflating chest, waist, or hip widths.
        """
        if y < 0 or y >= self.height:
            return None
        lo = max(0, x_min)
        hi = min(self.width - 1, x_max)
        if lo > hi:
            return None

        row = self._row(y)
        cx = int(round(center_x))
        cx = max(lo, min(hi, cx))

        # If exact center pixel is a tiny segmentation hole, search nearby for torso interior.
        if not row[cx]:
            found = None
            for delta in range(1, min(16, (hi - lo) // 2 + 1)):
                if cx - delta >= lo and row[cx - delta]:
                    found = cx - delta
                    break
                if cx + delta <= hi and row[cx + delta]:
                    found = cx + delta
                    break
            if found is None:
                return None
            cx = found

        left = cx
        gaps = 0
        x = cx - 1
        while x >= lo:
            if row[x]:
                left = x
                gaps = 0
            else:
                gaps += 1
                if gaps > gap_tolerance:
                    break
            x -= 1

        right = cx
        gaps = 0
        x = cx + 1
        while x <= hi:
            if row[x]:
                right = x
                gaps = 0
            else:
                gaps += 1
                if gaps > gap_tolerance:
                    break
            x += 1

        span = float(right - left + 1)
        return span if span >= 2.0 else None

    def half_spans_around(
        self,
        y: int,
        center_x: float,
        x_min: int,
        x_max: int,
        gap_tolerance: int = 2,
    ) -> Optional[tuple[float, float]]:
        """Returns (left_half_px, right_half_px) from `center_x` across the contiguous foreground run on row `y`."""
        if y < 0 or y >= self.height:
            return None
        lo = max(0, x_min)
        hi = min(self.width - 1, x_max)
        if lo > hi:
            return None
        row = self._row(y)
        cx = max(lo, min(hi, int(round(center_x))))
        if not row[cx]:
            return None
        left = cx
        gaps = 0
        x = cx - 1
        while x >= lo:
            if row[x]:
                left = x
                gaps = 0
            else:
                gaps += 1
                if gaps > gap_tolerance:
                    break
            x -= 1
        right = cx
        gaps = 0
        x = cx + 1
        while x <= hi:
            if row[x]:
                right = x
                gaps = 0
            else:
                gaps += 1
                if gaps > gap_tolerance:
                    break
            x += 1
        left_half = max(0.5, center_x - float(left))
        right_half = max(0.5, float(right + 1) - center_x)
        return (left_half, right_half) if (left_half + right_half) >= 2.0 else None

    def is_filled(self, y: float, x_from: float, x_to: float) -> bool:
        """True when row `y` is foreground all the way from `x_from` to `x_to`."""
        row_index = int(round(y))
        lo, hi = sorted((int(round(x_from)), int(round(x_to))))
        if not (0 <= row_index < self.height and 0 <= lo and hi < self.width):
            return False
        row = self._row(row_index)
        return all(row[x] for x in range(lo, hi + 1))

    def band_span_around(
        self,
        center_y: float,
        center_x: float,
        x_min: int,
        x_max: int,
        half_band_px: int = 2,
    ) -> Optional[float]:
        """Median contiguous foreground span across [center_y - half_band_px, center_y + half_band_px]."""
        cy = int(round(center_y))
        spans: list[float] = []
        for y in range(max(0, cy - half_band_px), min(self.height, cy + half_band_px + 1)):
            span = self.contiguous_span_around(y, center_x, x_min, x_max)
            if span is not None:
                spans.append(span)
        if not spans:
            return None
        return float(statistics.median(spans))


@dataclass(frozen=True)
class AnalyzedView:
    landmarks: BodyLandmarks
    mask: SilhouetteMask


def ramanujan_ellipse_circumference(width_cm: float, depth_cm: float) -> float:
    """Computes ellipse circumference from front width and side depth using Ramanujan's formula."""
    if width_cm <= 0 or depth_cm <= 0:
        raise BodyScanDetectionError("Measured cross-section dimensions must be positive.")
    a = width_cm / 2.0
    b = depth_cm / 2.0
    return math.pi * (3.0 * (a + b) - math.sqrt((3.0 * a + b) * (a + 3.0 * b)))


def _dist(p1: Point2D, p2: Point2D) -> float:
    return math.hypot(p1.x - p2.x, p1.y - p2.y)


def _mid(p1: Point2D, p2: Point2D) -> Point2D:
    return Point2D(
        x=(p1.x + p2.x) / 2.0,
        y=(p1.y + p2.y) / 2.0,
        visibility=min(p1.visibility, p2.visibility),
    )


def _clamp(value: float, lo: float, hi: float) -> float:
    return max(lo, min(hi, value))


def _has_visible_feet(lm: BodyLandmarks) -> bool:
    return max(
        lm.left_ankle.visibility,
        lm.right_ankle.visibility,
        lm.left_heel.visibility,
        lm.right_heel.visibility,
        lm.left_foot_index.visibility,
        lm.right_foot_index.visibility,
    ) >= MIN_VISIBILITY


def _standing_but_cropped(
    view: AnalyzedView,
    shoulder_mid: Point2D,
    hip_mid: Point2D,
    bounds: Optional[tuple[int, int]],
) -> bool:
    """True when a standing person's legs run out of the bottom of the photo.

    Without this check they would be measured as seated, with estimated legs. A seated person's thighs are
    foreshortened, and someone without lower legs ends above the photo's edge, so both still pass.
    """
    lm = view.landmarks
    knee = _mid(lm.left_knee, lm.right_knee)
    if knee.visibility < MIN_VISIBILITY or bounds is None:
        return False
    torso_span = max(10.0, hip_mid.y - shoulder_mid.y)
    thighs_hang_straight = knee.y - hip_mid.y >= torso_span * 0.6
    reaches_bottom_edge = bounds[1] >= view.mask.height * 0.98
    return thighs_hang_straight and reaches_bottom_edge


def _validate_upper_body(view: AnalyzedView, label: str) -> bool:
    """Validates head, shoulders, and hips are visible; returns whether feet are also visible.

    Supporting upper-body-only detection enables seated scans, wheelchair users,
    and bilateral lower-limb amputees instead of rejecting missing feet.
    """
    lm = view.landmarks
    has_head = max(lm.nose.visibility, lm.left_ear.visibility, lm.right_ear.visibility) >= MIN_VISIBILITY
    has_shoulders = max(lm.left_shoulder.visibility, lm.right_shoulder.visibility) >= MIN_VISIBILITY
    has_hips = max(lm.left_hip.visibility, lm.right_hip.visibility) >= MIN_VISIBILITY

    if not (has_head and has_shoulders and has_hips):
        raise BodyScanDetectionError(
            f"Could not detect your upper body clearly in the {label} photo. "
            "Make sure your head, shoulders, and hips are fully visible in good lighting."
        )
    return _has_visible_feet(lm)


def _calibrate_view(view: AnalyzedView, height_cm: float, label: str) -> tuple[float, float, float, bool]:
    """Returns (cm_per_px, top_y, bottom_y, is_seated_or_upper_only) for one view."""
    has_feet = _validate_upper_body(view, label)
    lm = view.landmarks

    xs = [
        lm.nose.x,
        lm.left_shoulder.x,
        lm.right_shoulder.x,
        lm.left_hip.x,
        lm.right_hip.x,
    ]
    if has_feet:
        xs.extend([lm.left_ankle.x, lm.right_ankle.x, lm.left_heel.x, lm.right_heel.x])

    pad_x = max(20, int(view.mask.width * 0.12))
    x_min = max(0, int(min(xs)) - pad_x)
    x_max = min(view.mask.width - 1, int(max(xs)) + pad_x)

    bounds = view.mask.vertical_bounds(x_min, x_max)
    shoulder_mid = _mid(lm.left_shoulder, lm.right_shoulder)
    hip_mid = _mid(lm.left_hip, lm.right_hip)
    head_span_est = max(12.0, abs(shoulder_mid.y - lm.nose.y) * 0.95)
    landmark_top_y = max(0.0, lm.nose.y - head_span_est)

    if has_feet:
        foot_y = max(
            lm.left_heel.y,
            lm.right_heel.y,
            lm.left_foot_index.y,
            lm.right_foot_index.y,
            lm.left_ankle.y,
            lm.right_ankle.y,
        )
        # Detect seated posture even if feet are visible (hips-to-feet vertical drop is compressed).
        torso_span = max(10.0, hip_mid.y - shoulder_mid.y)
        lower_span = max(0.0, foot_y - hip_mid.y)
        likely_seated = lower_span < torso_span * 0.72
    else:
        if _standing_but_cropped(view, shoulder_mid, hip_mid, bounds):
            raise BodyScanDetectionError(
                f"Your feet are outside the {label} photo. Step back so you are visible from head to toe."
            )
        foot_y = hip_mid.y
        likely_seated = True

    if not likely_seated and has_feet:
        landmark_bottom_y = min(float(view.mask.height - 1), foot_y)
        if bounds is not None:
            mask_top, mask_bottom = float(bounds[0]), float(bounds[1])
            top_y = mask_top if abs(mask_top - landmark_top_y) <= view.mask.height * 0.15 else landmark_top_y
            bottom_y = mask_bottom if abs(mask_bottom - landmark_bottom_y) <= view.mask.height * 0.15 else landmark_bottom_y
        else:
            top_y = landmark_top_y
            bottom_y = landmark_bottom_y

        px_height = (bottom_y - top_y) + 1.0
        if px_height < view.mask.height * MIN_SUBJECT_HEIGHT_FRACTION or px_height <= 10.0:
            raise BodyScanDetectionError(
                f"You appear too small or cropped in the {label} photo. "
                "Stand closer so you fill most of the frame from head to toe."
            )
        return (height_cm / px_height, top_y, bottom_y, False)

    # Seated / wheelchair / adaptive upper-body calibration using standard sitting-height ratio (0.52 * stature).
    torso_span = max(10.0, abs(hip_mid.y - shoulder_mid.y))
    seat_y = min(float(view.mask.height - 1), hip_mid.y + torso_span * 0.18)
    if bounds is not None:
        mask_top = float(bounds[0])
        top_y = mask_top if abs(mask_top - landmark_top_y) <= view.mask.height * 0.15 else landmark_top_y
    else:
        top_y = landmark_top_y

    seated_px = (seat_y - top_y) + 1.0
    if seated_px < view.mask.height * 0.18 or seated_px <= 10.0:
        raise BodyScanDetectionError(
            f"You appear too small or cropped in the {label} photo. "
            "Move closer so your head, shoulders, and hips fill most of the frame."
        )
    return ((height_cm * 0.52) / seated_px, top_y, seat_y, True)


def _side_torso_depth_cm(
    side: AnalyzedView,
    cm_per_px_side: float,
    torso_fraction: float,
    band_half_px: int = 2,
) -> Optional[float]:
    lm = side.landmarks
    sh = _mid(lm.left_shoulder, lm.right_shoulder)
    hp = _mid(lm.left_hip, lm.right_hip)
    y = sh.y + (hp.y - sh.y) * torso_fraction
    cx = sh.x + (hp.x - sh.x) * torso_fraction
    torso_len = max(10.0, abs(hp.y - sh.y))
    half_win = int(round(torso_len * 0.85))
    span_px = side.mask.band_span_around(
        y,
        cx,
        int(round(cx)) - half_win,
        int(round(cx)) + half_win,
        half_band_px=band_half_px,
    )
    if span_px is None:
        return None
    return span_px * cm_per_px_side


def _arm_x_at(shoulder: Point2D, elbow: Point2D, wrist: Point2D, y: float) -> Optional[float]:
    """Where an arm's centre line crosses row `y`, or None when the arm is hidden or above the row."""
    if min(shoulder.visibility, elbow.visibility, wrist.visibility) < MIN_VISIBILITY or y < shoulder.y:
        return None
    for start, end in ((shoulder, elbow), (elbow, wrist)):
        if end.y > start.y and y <= end.y:
            return start.x + (end.x - start.x) * (y - start.y) / (end.y - start.y)
    return wrist.x


def _torso_corridor(front: AnalyzedView, y: float, center_x: float, min_half_px: float) -> tuple[int, int]:
    """How far left and right the torso may reach on row `y`.

    When an arm is clearly visible at row `y`, stops at the inner edge of the arm so an arm tucked close to the waist
    stays out of the torso span while an A-pose still gives wide builds full room. Falls back to `min_half_px` when
    the arm on that side is not visible.
    """
    lm = front.landmarks
    shoulder_px = _dist(lm.left_shoulder, lm.right_shoulder)
    arm_half_px = shoulder_px * 0.17
    floor_half_px = shoulder_px * 0.34
    reach = {-1: min_half_px, 1: min_half_px}
    for shoulder, elbow, wrist in (
        (lm.left_shoulder, lm.left_elbow, lm.left_wrist),
        (lm.right_shoulder, lm.right_elbow, lm.right_wrist),
    ):
        arm_x = _arm_x_at(shoulder, elbow, wrist, y)
        if arm_x is None:
            continue
        side = -1 if shoulder.x < center_x else 1
        arm_inner = (arm_x - center_x) * side - arm_half_px
        reach[side] = max(floor_half_px, arm_inner)
    return int(round(center_x - reach[-1])), int(round(center_x + reach[1]))


def _hands_on_hip_sides(front: AnalyzedView) -> set[int]:
    """Sides (-1 left, +1 right) where a visible hand rests on or against the hip/waist."""
    lm = front.landmarks
    shoulder_px = _dist(lm.left_shoulder, lm.right_shoulder)
    if shoulder_px < 5.0:
        return set()
    center_x = (lm.left_shoulder.x + lm.right_shoulder.x) / 2.0
    sides: set[int] = set()
    for shoulder, elbow, wrist, hip in (
        (lm.left_shoulder, lm.left_elbow, lm.left_wrist, lm.left_hip),
        (lm.right_shoulder, lm.right_elbow, lm.right_wrist, lm.right_hip),
    ):
        if min(shoulder.visibility, elbow.visibility, wrist.visibility, hip.visibility) < MIN_VISIBILITY:
            continue
        side = -1 if shoulder.x < center_x else 1
        wrist_near_hip = _dist(wrist, hip) <= shoulder_px * 0.35
        elbow_outward = (elbow.x - wrist.x) * side >= shoulder_px * 0.16
        if wrist_near_hip and elbow_outward:
            sides.add(side)
    return sides


def _front_torso_width_cm(
    front: AnalyzedView,
    cm_per_px_front: float,
    torso_fraction: float,
    min_half_px: int,
    band_half_px: int = 2,
) -> Optional[float]:
    lm = front.landmarks
    sh = _mid(lm.left_shoulder, lm.right_shoulder)
    hp = _mid(lm.left_hip, lm.right_hip)
    y = sh.y + (hp.y - sh.y) * torso_fraction
    cx = sh.x + (hp.x - sh.x) * torso_fraction
    x_min, x_max = _torso_corridor(front, y, cx, min_half_px)

    # Handle casual hand-on-hip poses silently instead of asking the customer to retake.
    if torso_fraction >= 0.45:
        hip_hands = _hands_on_hip_sides(front)
        if len(hip_hands) == 1:
            clean_side = -next(iter(hip_hands))
            cy = int(round(y))
            mirrored_spans: list[float] = []
            for row_y in range(max(0, cy - band_half_px), min(front.mask.height, cy + band_half_px + 1)):
                halves = front.mask.half_spans_around(row_y, cx, x_min, x_max)
                if halves is not None:
                    clean_half = halves[0] if clean_side == -1 else halves[1]
                    mirrored_spans.append(clean_half * 2.0)
            if mirrored_spans:
                return float(statistics.median(mirrored_spans)) * cm_per_px_front
        elif len(hip_hands) == 2:
            shoulder_px = _dist(lm.left_shoulder, lm.right_shoulder)
            hip_px = _dist(lm.left_hip, lm.right_hip)
            cap = int(round(max(shoulder_px * 0.48, hip_px * 0.72)))
            x_min = max(x_min, int(round(cx)) - cap)
            x_max = min(x_max, int(round(cx)) + cap)

    span_px = front.mask.band_span_around(y, cx, x_min, x_max, half_band_px=band_half_px)
    if span_px is None:
        return None
    return span_px * cm_per_px_front


def _safe_depth_cm(width_cm: float, raw_depth_cm: Optional[float], default_ratio: float) -> float:
    """Clamps measured side depth to anatomically plausible depth/width ratios."""
    if raw_depth_cm is None or raw_depth_cm <= 0:
        return width_cm * default_ratio
    return _clamp(raw_depth_cm, width_cm * 0.45, width_cm * 1.15)


def _limb_circumference_cm(
    view: AnalyzedView,
    cm_per_px: float,
    y: float,
    center_x: float,
    x_min: float,
    x_max: float,
    depth_ratio: float,
    axis: tuple[float, float] = (0.0, 1.0),
) -> Optional[float]:
    """Estimates a limb's girth from its silhouette width on one row band, assuming an elliptical cross-section.

    The search corridor [x_min, x_max] keeps the run to one limb: for legs it stops at the body midline, for arms it
    stays clear of the torso. `axis` is the limb's direction (dx, dy) in the photo: a row cuts a slanted limb at an
    angle, so the horizontal run is foreshortened back to the limb's true width.
    """
    span_px = view.mask.band_span_around(
        y,
        center_x,
        int(math.floor(x_min)),
        int(math.ceil(x_max)),
        half_band_px=1,
    )
    if span_px is None:
        return None
    length = math.hypot(axis[0], axis[1])
    cos_tilt = abs(axis[1]) / length if length > 0 else 1.0
    width_cm = span_px * cm_per_px * max(0.5, cos_tilt)
    return ramanujan_ellipse_circumference(width_cm, width_cm * depth_ratio)


def _mean_or(values: list[float], fallback: float) -> float:
    return statistics.mean(values) if values else fallback


def _arm_girths_cm(front: AnalyzedView, cm_front: float, shoulder_joint_px: float) -> tuple[list[float], list[float]]:
    """Bicep and wrist girths for each clearly visible arm in the front photo."""
    lm = front.landmarks
    biceps: list[float] = []
    wrists: list[float] = []
    for shoulder, elbow, wrist in (
        (lm.left_shoulder, lm.left_elbow, lm.left_wrist),
        (lm.right_shoulder, lm.right_elbow, lm.right_wrist),
    ):
        if min(shoulder.visibility, elbow.visibility) >= MIN_VISIBILITY:
            # Fullest part of the upper arm, ~40% of the way from shoulder to elbow.
            px = shoulder.x + (elbow.x - shoulder.x) * 0.40
            py = shoulder.y + (elbow.y - shoulder.y) * 0.40
            half = shoulder_joint_px * 0.20
            girth = _limb_circumference_cm(
                front, cm_front, py, px, px - half, px + half, depth_ratio=0.95,
                axis=(elbow.x - shoulder.x, elbow.y - shoulder.y),
            )
            if girth is not None:
                biceps.append(girth)
        if min(elbow.visibility, wrist.visibility) >= MIN_VISIBILITY:
            # Just above the wrist bone, clear of the hand.
            px = wrist.x + (elbow.x - wrist.x) * 0.08
            py = wrist.y + (elbow.y - wrist.y) * 0.08
            half = shoulder_joint_px * 0.10
            girth = _limb_circumference_cm(
                front, cm_front, py, px, px - half, px + half, depth_ratio=0.70,
                axis=(wrist.x - elbow.x, wrist.y - elbow.y),
            )
            if girth is not None:
                wrists.append(girth)
    return biceps, wrists


def _leg_girths_cm(
    front: AnalyzedView,
    cm_front: float,
    crotch_y: float,
    hip_joint_px: float,
) -> tuple[list[float], list[float], list[float]]:
    """Thigh, knee and ankle girths for each clearly visible leg, measured on its own side of the body midline."""
    lm = front.landmarks
    mid_x = (lm.left_hip.x + lm.right_hip.x) / 2.0
    shoulder_px = _dist(lm.left_shoulder, lm.right_shoulder)
    hand_half_px = max(4.0, shoulder_px * 0.14)
    reach = max(10.0, hip_joint_px * 0.95)
    thighs: list[float] = []
    knees: list[float] = []
    ankles: list[float] = []
    for hip, knee, ankle, wrist in (
        (lm.left_hip, lm.left_knee, lm.left_ankle, lm.left_wrist),
        (lm.right_hip, lm.right_knee, lm.right_ankle, lm.right_wrist),
    ):
        if min(hip.visibility, knee.visibility) < MIN_VISIBILITY:
            continue
        outward = -1.0 if hip.x < mid_x else 1.0

        def corridor(x: float, y: Optional[float] = None) -> tuple[float, float]:
            inner = mid_x + outward  # one pixel short of the midline, so the other leg never joins the run
            outer_reach = reach
            # Exclude a hanging hand or phone resting right next to the outer thigh.
            if y is not None and wrist.visibility >= MIN_VISIBILITY and abs(wrist.y - y) <= hip_joint_px * 0.95:
                hand_inner = (wrist.x - x) * outward - hand_half_px
                if hand_inner > 4.0:
                    outer_reach = min(outer_reach, hand_inner)
            outer = x + outward * outer_reach
            return (min(inner, outer), max(inner, outer))

        # Upper thigh, cleanly below the gluteal fold / hip band.
        ty = max(
            crotch_y + (knee.y - crotch_y) * 0.18,
            hip.y + (knee.y - hip.y) * 0.31,
        )
        tx = hip.x + (knee.x - hip.x) * ((ty - hip.y) / max(1.0, knee.y - hip.y))
        thigh_axis = (knee.x - hip.x, knee.y - hip.y)
        girth = _limb_circumference_cm(front, cm_front, ty, tx, *corridor(tx, ty), depth_ratio=0.95, axis=thigh_axis)
        if girth is not None:
            thighs.append(girth)

        girth = _limb_circumference_cm(
            front, cm_front, knee.y, knee.x, *corridor(knee.x), depth_ratio=0.95, axis=thigh_axis
        )
        if girth is not None:
            knees.append(girth)

        if ankle.visibility >= MIN_VISIBILITY:
            # Narrowest part above the ankle bone.
            ay = ankle.y - (ankle.y - knee.y) * 0.08
            ax = ankle.x + (knee.x - ankle.x) * 0.08
            girth = _limb_circumference_cm(
                front, cm_front, ay, ax, *corridor(ax), depth_ratio=0.85,
                axis=(ankle.x - knee.x, ankle.y - knee.y),
            )
            if girth is not None:
                ankles.append(girth)
    return thighs, knees, ankles


def _wears_long_garment(front: AnalyzedView, cm_front: float) -> bool:
    """True when cloth fills the space between standing legs that are far enough apart to show a gap."""
    lm = front.landmarks
    joints = (lm.left_knee, lm.right_knee, lm.left_ankle, lm.right_ankle)
    if min(p.visibility for p in joints) < MIN_VISIBILITY:
        return False
    for down in (0.4, 0.5, 0.6):  # along the shins, where legs are thinnest
        left_x = lm.left_knee.x + (lm.left_ankle.x - lm.left_knee.x) * down
        right_x = lm.right_knee.x + (lm.right_ankle.x - lm.right_knee.x) * down
        knee_y = (lm.left_knee.y + lm.right_knee.y) / 2.0
        ankle_y = (lm.left_ankle.y + lm.right_ankle.y) / 2.0
        if abs(left_x - right_x) * cm_front < MIN_SHIN_SEPARATION_CM:
            return False
        if not front.mask.is_filled(knee_y + (ankle_y - knee_y) * down, left_x, right_x):
            return False
    return True


def estimate_from_views(
    front: AnalyzedView,
    side: AnalyzedView,
    height_cm: float,
    weight_kg: Optional[float] = None,
) -> ScanEstimate:
    """Measures the body from both views, using the customer's weight when they gave one.

    The expected girths come from standing adults, so a seated scan uses the photos alone.
    """
    if not (60.0 <= height_cm <= 250.0):
        raise BodyScanDetectionError("Height must be between 60 and 250 cm.")
    cm_front, _top, _bottom, seated = _calibrate_view(front, height_cm, "front")
    if not seated and _wears_long_garment(front, cm_front):
        raise BodyScanDetectionError(
            "Your clothes hide your legs, so we can't measure you. Retake both photos in fitted clothes, such as "
            "leggings or shorts, with your feet hip-width apart, or enter your measurements yourself."
        )

    photo = _measure_views(front, side, height_cm)
    expected = None if seated else expected_girths_cm(height_cm, weight_kg)
    if expected is None:
        return ScanEstimate(photo, METHOD_MEDIAPIPE_SILHOUETTE)
    if looks_loosely_clothed(photo, expected):
        raise BodyScanDetectionError(
            "Your clothes look loose, so your measurements would come out too big. Check your height and weight, then "
            "retake both photos in fitted clothes, or enter your measurements yourself."
        )
    blended = {field: round(value, 1) for field, value in blend(photo, expected).items()}
    return ScanEstimate(blended, METHOD_MEDIAPIPE_SILHOUETTE_WEIGHT)


def _measure_views(
    front: AnalyzedView,
    side: AnalyzedView,
    height_cm: float,
) -> dict[str, float]:
    """Computes the 15 TailorFit body measurement estimates (in cm) from front & side views.

    Height is the customer's own input, so with it the result covers all 16 fields of a measurement set.
    """
    cm_front, _top_f, _bot_f, front_seated = _calibrate_view(front, height_cm, "front")
    cm_side, _top_s, _bot_s, _side_seated = _calibrate_view(side, height_cm, "side")

    flm = front.landmarks
    f_sh = _mid(flm.left_shoulder, flm.right_shoulder)
    f_hp = _mid(flm.left_hip, flm.right_hip)
    torso_px = abs(f_hp.y - f_sh.y)
    if torso_px < 10.0:
        raise BodyScanDetectionError("Could not locate shoulders and hips reliably in the front photo.")

    shoulder_joint_px = _dist(flm.left_shoulder, flm.right_shoulder)
    hip_joint_px = _dist(flm.left_hip, flm.right_hip)
    if shoulder_joint_px < 5.0:
        raise BodyScanDetectionError("Please face the camera squarely in the front photo.")

    # Narrowest corridors for the torso span search; _torso_corridor widens them up to the arms.
    chest_half_px = int(round(shoulder_joint_px * 0.62))
    waist_half_px = int(round(max(shoulder_joint_px, hip_joint_px) * 0.62))
    hip_half_px = int(round(max(shoulder_joint_px * 0.68, hip_joint_px * 0.95)))
    neck_half_px = int(round(shoulder_joint_px * 0.34))

    # 1. Chest (~24% down torso from shoulders to hips)
    chest_w = _front_torso_width_cm(front, cm_front, 0.24, chest_half_px)
    if chest_w is None:
        raise BodyScanDetectionError("Could not measure torso silhouette in the front photo.")
    chest_d = _safe_depth_cm(chest_w, _side_torso_depth_cm(side, cm_side, 0.24), default_ratio=0.72)
    chest_cm = ramanujan_ellipse_circumference(chest_w, chest_d)

    # 2. Natural waist: narrowest torso width between 55% and 78% of shoulder-to-hip span
    waist_candidates: list[tuple[float, float]] = []
    for frac in (0.56, 0.61, 0.66, 0.71, 0.76):
        w = _front_torso_width_cm(front, cm_front, frac, waist_half_px)
        if w is not None:
            waist_candidates.append((w, frac))
    if not waist_candidates:
        raise BodyScanDetectionError("Could not measure waist silhouette in the front photo.")
    waist_w, waist_frac = min(waist_candidates, key=lambda item: item[0])
    waist_d = _safe_depth_cm(waist_w, _side_torso_depth_cm(side, cm_side, waist_frac), default_ratio=0.76)
    waist_cm = ramanujan_ellipse_circumference(waist_w, waist_d)

    # 3. Hips: widest point around hip joint down to +14% of torso length (fullest seat)
    hip_widths: list[float] = []
    hip_depths: list[float] = []
    for frac in (0.98, 1.04, 1.10, 1.15):
        w = _front_torso_width_cm(front, cm_front, frac, hip_half_px)
        if w is not None:
            hip_widths.append(w)
        d = _side_torso_depth_cm(side, cm_side, frac)
        if d is not None:
            hip_depths.append(d)
    if not hip_widths:
        raise BodyScanDetectionError("Could not measure hip silhouette in the front photo.")
    hip_w = max(hip_widths)
    hip_d = _safe_depth_cm(hip_w, max(hip_depths) if hip_depths else None, default_ratio=0.70)
    hips_cm = ramanujan_ellipse_circumference(hip_w, hip_d)

    # 4. Neck: narrowest span between shoulders and ears, guarding against high collars and hair draped over one side.
    ear_mid = _mid(flm.left_ear, flm.right_ear)
    neck_span_y = max(8.0, abs(f_sh.y - ear_mid.y))
    neck_front_candidates: list[float] = []
    for frac in (0.35, 0.45, 0.55, 0.65):
        ny = int(round(f_sh.y - neck_span_y * frac))
        halves = front.mask.half_spans_around(
            ny, f_sh.x, int(round(f_sh.x)) - neck_half_px, int(round(f_sh.x)) + neck_half_px
        )
        if halves is not None:
            lo_half, hi_half = sorted(halves)
            # Hair draped over one side of the neck inflates one half-span; mirror the clean side instead.
            width_px = lo_half * 2.0 if hi_half > lo_half * 1.35 else (lo_half + hi_half)
            neck_front_candidates.append(width_px * cm_front)
        else:
            span = front.mask.band_span_around(
                ny, f_sh.x, int(round(f_sh.x)) - neck_half_px, int(round(f_sh.x)) + neck_half_px, half_band_px=1
            )
            if span is not None:
                neck_front_candidates.append(span * cm_front)

    max_neck_w_cm = (shoulder_joint_px * cm_front) * 0.42
    raw_neck_w = min(neck_front_candidates) if neck_front_candidates else height_cm * 0.068
    neck_w = _clamp(raw_neck_w, height_cm * 0.048, max(height_cm * 0.068, max_neck_w_cm))

    s_sh = _mid(side.landmarks.left_shoulder, side.landmarks.right_shoulder)
    s_ear = _mid(side.landmarks.left_ear, side.landmarks.right_ear)
    s_neck_span_y = max(8.0, abs(s_sh.y - s_ear.y))
    neck_side_half = int(round(torso_px * 0.25))
    neck_side_candidates: list[float] = []
    for frac in (0.35, 0.45, 0.55, 0.65):
        ny = s_sh.y - s_neck_span_y * frac
        span = side.mask.band_span_around(
            ny, s_sh.x, int(round(s_sh.x)) - neck_side_half, int(round(s_sh.x)) + neck_side_half, half_band_px=1
        )
        if span is not None:
            neck_side_candidates.append(span * cm_side)
    raw_neck_d = min(neck_side_candidates) if neck_side_candidates else None
    neck_d = _clamp(raw_neck_d, neck_w * 0.78, neck_w * 1.00) if raw_neck_d is not None and raw_neck_d > 0 else neck_w * 0.94
    neck_cm = ramanujan_ellipse_circumference(neck_w, neck_d)

    # 5. Shoulder width (biacromial joint span + deltoid outer adjustment)
    shoulder_joint_cm = shoulder_joint_px * cm_front * 1.12
    shoulder_sil_w = _front_torso_width_cm(
        front,
        cm_front,
        0.02,
        int(round(shoulder_joint_px * 0.85)),
    )
    if shoulder_sil_w is not None and 0.85 * shoulder_joint_cm <= shoulder_sil_w <= 1.25 * shoulder_joint_cm:
        shoulder_cm = 0.55 * shoulder_joint_cm + 0.45 * shoulder_sil_w
    else:
        shoulder_cm = shoulder_joint_cm

    # 6. Sleeve length (shoulder -> elbow -> wrist, averaged over visible arms)
    sleeve_lengths: list[float] = []
    if min(flm.left_shoulder.visibility, flm.left_elbow.visibility, flm.left_wrist.visibility) >= MIN_VISIBILITY:
        arm_px = _dist(flm.left_shoulder, flm.left_elbow) + _dist(flm.left_elbow, flm.left_wrist)
        sleeve_lengths.append(arm_px * cm_front * 1.04)
    if min(flm.right_shoulder.visibility, flm.right_elbow.visibility, flm.right_wrist.visibility) >= MIN_VISIBILITY:
        arm_px = _dist(flm.right_shoulder, flm.right_elbow) + _dist(flm.right_elbow, flm.right_wrist)
        sleeve_lengths.append(arm_px * cm_front * 1.04)
    sleeve_cm = statistics.mean(sleeve_lengths) if sleeve_lengths else height_cm * 0.345

    # 7. Inseam (crotch level to trouser hem / heel break; falls back cleanly for seated/adaptive scans)
    ankle_mid = _mid(flm.left_ankle, flm.right_ankle)
    visible_feet = [
        p.y
        for p in (flm.left_heel, flm.right_heel, flm.left_foot_index, flm.right_foot_index)
        if p.visibility >= MIN_VISIBILITY
    ]
    floor_y = max([*visible_feet, ankle_mid.y])
    if front_seated or max(flm.left_ankle.visibility, flm.right_ankle.visibility) < MIN_VISIBILITY:
        crotch_y = f_hp.y + torso_px * 0.18
        inseam_cm = height_cm * 0.45
    else:
        # Trouser inseam runs from the crotch (~8% of hip-to-hem below MediaPipe's greater-trochanter hip landmark)
        # down to just below the ankle bone (shoe/heel break, ~55% from ankle to floor).
        hem_y = ankle_mid.y + max(0.0, floor_y - ankle_mid.y) * 0.55
        hip_to_hem_px = max(10.0, hem_y - f_hp.y)
        crotch_y = f_hp.y + hip_to_hem_px * 0.08
        inseam_cm = (hem_y - crotch_y) * cm_front

    # 8. Back length (nape to natural waist) and top length (nape to crotch level)
    # The nape (7th cervical vertebra) sits about a third of the way from the shoulder joints up to the ears.
    nape_y = f_sh.y - abs(f_sh.y - ear_mid.y) * 0.35
    waist_y = f_sh.y + torso_px * waist_frac
    back_length_cm = (waist_y - nape_y) * cm_front
    top_length_cm = (crotch_y - nape_y) * cm_front

    # 9. Outseam (natural waist to the floor at the side of the leg; proportional fallback if seated)
    if front_seated:
        outseam_cm = height_cm * 0.60
    else:
        outseam_cm = (floor_y - waist_y) * cm_front

    # 10. Limb girths from the front silhouette, averaged over the limbs that are visible
    biceps, wrists = _arm_girths_cm(front, cm_front, shoulder_joint_px)
    thighs, knees, ankles = (
        ([], [], [])
        if front_seated
        else _leg_girths_cm(front, cm_front, crotch_y, hip_joint_px)
    )
    bicep_cm = _mean_or(biceps, height_cm * 0.17)
    wrist_cm = _mean_or(wrists, height_cm * 0.095)
    thigh_cm = _mean_or(thighs, height_cm * 0.32)
    knee_cm = _mean_or(knees, height_cm * 0.215)
    ankle_cm = _mean_or(ankles, height_cm * 0.13)

    # Inclusive anatomical bounds supporting petite, normal, athletic, extended plus-size, maternity, and seated builds
    def bounded(value: float, lo: float, hi: float) -> float:
        return round(_clamp(value, height_cm * lo, height_cm * hi), 1)

    return {
        "chestCm": bounded(chest_cm, 0.34, 1.18),
        "waistCm": bounded(waist_cm, 0.26, 1.18),
        "hipsCm": bounded(hips_cm, 0.36, 1.18),
        "shoulderCm": bounded(shoulder_cm, 0.17, 0.42),
        "sleeveCm": bounded(sleeve_cm, 0.24, 0.46),
        "neckCm": bounded(neck_cm, 0.14, 0.28),
        "inseamCm": bounded(inseam_cm, 0.34, 0.56),
        "bicepCm": bounded(bicep_cm, 0.11, 0.34),
        "wristCm": bounded(wrist_cm, 0.075, 0.14),
        "backLengthCm": bounded(back_length_cm, 0.20, 0.32),
        "topLengthCm": bounded(top_length_cm, 0.33, 0.50),
        "outseamCm": bounded(outseam_cm, 0.52, 0.68),
        "thighCm": bounded(thigh_cm, 0.24, 0.52),
        "kneeCm": bounded(knee_cm, 0.18, 0.30),
        "ankleCm": bounded(ankle_cm, 0.11, 0.20),
    }


def _decode_rgb_image(image_bytes: bytes):
    """Decodes image bytes into an EXIF-oriented RGB NumPy array in memory."""
    import numpy as np
    from PIL import Image, ImageOps

    try:
        with Image.open(io.BytesIO(image_bytes)) as img:
            oriented = ImageOps.exif_transpose(img)
            rgb = oriented.convert("RGB")
            return np.asarray(rgb, dtype=np.uint8)
    except Exception as exc:
        raise BodyScanDetectionError("Uploaded photo could not be decoded as a valid image.") from exc


class MediaPipeBodyAnalyzer:
    """Runs MediaPipe PoseLandmarker (with segmentation mask) on CPU."""

    def __init__(self, model_path: Optional[str] = None):
        self.model_path = model_path or os.environ.get("MEDIAPIPE_POSE_MODEL_PATH", DEFAULT_POSE_MODEL_PATH)

    def analyze_image(self, image_bytes: bytes, label: str) -> AnalyzedView:
        import mediapipe as mp
        from mediapipe.tasks import python as mp_python
        from mediapipe.tasks.python import vision

        if not os.path.isfile(self.model_path):
            raise RuntimeError(f"MediaPipe pose model file not found at {self.model_path}")

        rgb = _decode_rgb_image(image_bytes)
        height, width = int(rgb.shape[0]), int(rgb.shape[1])
        mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)

        options = vision.PoseLandmarkerOptions(
            base_options=mp_python.BaseOptions(model_asset_path=self.model_path),
            running_mode=vision.RunningMode.IMAGE,
            num_poses=1,
            min_pose_detection_confidence=0.45,
            min_pose_presence_confidence=0.45,
            output_segmentation_masks=True,
        )

        with vision.PoseLandmarker.create_from_options(options) as landmarker:
            result = landmarker.detect(mp_image)

        if not result.pose_landmarks or not result.pose_landmarks[0]:
            raise BodyScanDetectionError(
                f"No person detected in the {label} photo. "
                "Ensure your full body is clearly visible against a plain background."
            )
        if not result.segmentation_masks or not result.segmentation_masks[0]:
            raise BodyScanDetectionError(f"Could not separate silhouette from background in the {label} photo.")

        landmarks = BodyLandmarks.from_mediapipe(result.pose_landmarks[0], width, height)
        mask = SilhouetteMask.from_numpy(result.segmentation_masks[0].numpy_view())
        return AnalyzedView(landmarks=landmarks, mask=mask)

    def estimate(
        self, front_bytes: bytes, side_bytes: bytes, height_cm: float, weight_kg: Optional[float] = None
    ) -> ScanEstimate:
        front_view = self.analyze_image(front_bytes, "front")
        side_view = self.analyze_image(side_bytes, "side")
        return estimate_from_views(front_view, side_view, height_cm, weight_kg)
