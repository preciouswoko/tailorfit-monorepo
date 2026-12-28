"""Girths expected for an adult's height and weight, blended with the photo estimate and used to spot loose clothing.

A body of fixed density has girths that grow with sqrt(weight / height), so each girth is a straight line in that and in
height. The lines were fitted to 507 tape-measured adults (247 men, 260 women) published by Heinz, Peterson, Johnson and
Kerk, "Exploring Relationships in Body Dimensions", Journal of Statistics Education 11(2), 2003. They were mostly active
young adults in the USA. How the lines were checked, and their limits, is in docs/adr/0002-body-measurement-model.md.
"""

from __future__ import annotations

import math
import statistics
from typing import Mapping, Optional

# The heights and body mass indexes the 507 people covered (from about 147 cm), rounded out slightly. Outside them the
# lines are guesses, and most people shorter than this are children, whose shape the lines get wrong.
MIN_HEIGHT_CM = 145.0
MAX_HEIGHT_CM = 200.0
MIN_BMI = 16.5
MAX_BMI = 40.0

# field: (constant, per sqrt(kg / cm), per cm of height)
_GIRTH_LINES: Mapping[str, tuple[float, float, float]] = {
    "chestCm": (-42.4623, 155.7477, 0.2181),
    "waistCm": (-61.6794, 189.3971, 0.1105),
    "hipsCm": (37.9975, 119.1340, -0.0972),
    "thighCm": (36.7103, 72.7659, -0.1511),
    "kneeCm": (5.6525, 37.4824, 0.0400),
    "ankleCm": (-0.4693, 22.3131, 0.0498),
    "wristCm": (-3.5088, 15.2915, 0.0581),
    # This line comes from the 6,068 adults of ANSUR II (US Army, 2012).
    "calfCm": (7.8530, 45.9072, -0.0017),
}

# Equal say until the accuracy study measures how far off the photo estimate really is.
_WEIGHT_SHARE = 0.5

_TORSO_FIELDS = ("chestCm", "waistCm", "hipsCm")
# In the 507 people the middle one of these three ratios never went above 1.13.
_LOOSE_CLOTHING_RATIO = 1.18


def expected_girths_cm(height_cm: float, weight_kg: Optional[float]) -> Optional[dict[str, float]]:
    """Typical girths for this height and weight, or None when there is no weight or it is outside the fitted range."""
    if weight_kg is None or not (MIN_HEIGHT_CM <= height_cm <= MAX_HEIGHT_CM):
        return None
    bmi = weight_kg / (height_cm / 100.0) ** 2
    if not (MIN_BMI <= bmi <= MAX_BMI):
        return None
    size = math.sqrt(weight_kg / height_cm)
    return {field: c + s * size + h * height_cm for field, (c, s, h) in _GIRTH_LINES.items()}


def blend(photo: Mapping[str, float], expected: Mapping[str, float]) -> dict[str, float]:
    """The photo estimate with each girth that has an expected value moved towards it."""
    return {
        field: value if field not in expected else (1 - _WEIGHT_SHARE) * value + _WEIGHT_SHARE * expected[field]
        for field, value in photo.items()
    }


def looks_loosely_clothed(photo: Mapping[str, float], expected: Mapping[str, float]) -> bool:
    """True when most of the torso reads far bigger than this height and weight allow.

    The middle ratio is used, so one unusual girth (a pregnancy, a broad chest) is never enough.
    """
    return statistics.median(photo[f] / expected[f] for f in _TORSO_FIELDS) > _LOOSE_CLOTHING_RATIO
