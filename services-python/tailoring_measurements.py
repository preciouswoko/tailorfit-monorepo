"""Measurements a tailor needs that a front and a side photo cannot show directly, worked out from ones they do show.

An armhole is hidden by the arm, a cap size by hair, and the length of a garment is a style. Each is worked out here from
measurements of the same person, with proportions used in pattern drafting. They are starting points for the tailor's
tape, not measurements. Their basis and limits are in docs/adr/0002-body-measurement-model.md.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Mapping

# Height of the middle of the calf, as a share of stature: halfway between knee and ankle, as in the backend's GarmentLengths.
_MID_CALF_HEIGHT = (0.285 + 0.039) / 2.0


@dataclass(frozen=True)
class BodyBasis:
    """What the photos gave, in centimetres, that the other measurements are worked out from."""

    height: float
    chest: float
    shoulder: float
    sleeve: float
    wrist: float
    ankle: float
    back_length: float
    waist_to_crotch: float
    waist_to_knee: float
    nape_to_floor: float
    hip_depth: float


def work_out(body: BodyBasis) -> dict[str, float]:
    """The measurements that are worked out rather than seen."""
    # From the shoulder beside the neck, over the chest, is slightly longer than straight down the back.
    half_length = body.back_length * 1.06
    return {
        "halfLengthCm": half_length,
        "shoulderToBustCm": half_length * 0.62,
        "shoulderToUnderbustCm": half_length * 0.80,
        "bustSpanCm": body.chest * 0.20,
        "acrossChestCm": body.shoulder * 0.86,
        "acrossBackCm": body.shoulder * 0.90,
        "armholeCm": body.chest * 0.44,
        # Heads grow far less than bodies: about 50 cm around at 1 m tall and 57 cm at 1.75 m.
        "headCm": 40.5 + 0.094 * body.height,
        # Down the front, under the body and up the back.
        "crotchLengthCm": body.waist_to_crotch * 2.0 + body.hip_depth * 0.6,
        # Garment sizes. The customer or tailor changes these to taste.
        "sleeveHemCm": body.wrist * 1.4,
        "trouserBottomCm": body.ankle * 1.5,
        "jacketLengthCm": body.nape_to_floor * 0.5,
        "skirtLengthCm": body.waist_to_knee,
        "gownLengthCm": body.nape_to_floor,
        "agbadaLengthCm": body.nape_to_floor - body.height * _MID_CALF_HEIGHT,
        "agbadaWidthCm": body.shoulder + body.sleeve * 2.0,
    }


# When a girth moves because of the customer's weight, these move with it, so a stomach never ends up below its waist.
_MOVES_WITH: Mapping[str, str] = {
    "stomachCm": "waistCm",
    "lowerWaistCm": "waistCm",
    "highHipCm": "hipsCm",
    "underbustCm": "chestCm",
    "bustSpanCm": "chestCm",
    "armholeCm": "chestCm",
    "calfCm": "kneeCm",
    "sleeveHemCm": "wristCm",
    "trouserBottomCm": "ankleCm",
}


def follow_weight(before: Mapping[str, float], after: Mapping[str, float]) -> dict[str, float]:
    """`after` with each dependent measurement scaled as much as the girth it belongs to was."""
    return {
        field: value * after[_MOVES_WITH[field]] / before[_MOVES_WITH[field]] if field in _MOVES_WITH else value
        for field, value in after.items()
    }
