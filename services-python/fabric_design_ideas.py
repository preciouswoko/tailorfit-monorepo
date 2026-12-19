"""Fabric photo to design ideas (T38): fabric analysis, concept prompts and the job runner.

Pure Python so it is unit-testable without Pillow, PyTorch or Modal. The Modal app in
`modal_design_ideas.py` plugs in the real image decoder, FLUX.1 [schnell] generator,
uploader and callback sender.

The backend decides what is asked (garment and answers as prompt phrases) and where
each concept image goes (pre-signed upload URLs). This module only describes the
fabric, writes the prompts and reports back. Generated images are concepts, never a
promise of the finished garment; the backend labels them so.
"""
from __future__ import annotations

import io
import re
from dataclasses import dataclass, field
from typing import Callable, Optional, Sequence

IDEA_ID_PATTERN = re.compile(r"^[A-Za-z0-9_-]{1,64}$")
MAX_CONCEPTS = 4
MAX_DETAILS = 5
MAX_PHRASE_LENGTH = 120
MAX_COLOURS = 5
MIN_COLOUR_SHARE = 0.06
ANALYSIS_SIZE = 64
CONCEPT_MODEL = "FLUX.1-schnell"

# Neighbouring pixels differing by more than this (0-255 luminance) count as an edge.
EDGE_STEP = 28
# A fabric with more edges than this share of neighbour pairs, or several strong colours, is patterned.
PATTERN_EDGE_SHARE = 0.12
PATTERN_STRONG_COLOURS = 3
STRONG_COLOUR_SHARE = 0.12

Pixel = tuple[int, int, int]

# Each concept is drawn from a different angle so four images give four distinct ideas.
CONCEPT_STYLES = (
    "classic and elegant interpretation",
    "modern contemporary interpretation with clean lines",
    "bold statement interpretation with dramatic details",
    "minimal understated interpretation",
)

# A small palette for naming colours in prompts; nearest by RGB distance.
NAMED_COLOURS: tuple[tuple[str, Pixel], ...] = (
    ("black", (20, 20, 20)),
    ("charcoal grey", (64, 64, 64)),
    ("grey", (128, 128, 128)),
    ("silver", (192, 192, 192)),
    ("white", (245, 245, 245)),
    ("ivory", (246, 239, 228)),
    ("cream", (240, 225, 190)),
    ("beige", (215, 195, 160)),
    ("brown", (110, 70, 40)),
    ("tan", (180, 140, 95)),
    ("gold", (212, 175, 55)),
    ("champagne", (217, 188, 130)),
    ("yellow", (240, 210, 40)),
    ("orange", (235, 125, 35)),
    ("coral", (240, 128, 110)),
    ("red", (200, 30, 40)),
    ("oxblood", (74, 20, 36)),
    ("burgundy", (128, 20, 50)),
    ("pink", (240, 150, 180)),
    ("magenta", (200, 40, 150)),
    ("purple", (110, 50, 150)),
    ("lavender", (180, 160, 220)),
    ("navy blue", (20, 35, 90)),
    ("royal blue", (40, 70, 200)),
    ("sky blue", (120, 180, 230)),
    ("teal", (0, 120, 120)),
    ("turquoise", (50, 200, 200)),
    ("emerald green", (20, 130, 70)),
    ("olive green", (110, 120, 40)),
    ("lime green", (150, 210, 60)),
    ("dark green", (20, 70, 40)),
)


class FabricImageError(ValueError):
    """The fabric photo could not be read."""


@dataclass(frozen=True)
class FabricAnalysis:
    colours: list[str]
    pattern: str  # "Solid" or "Patterned"


@dataclass
class ConceptUpload:
    slot: int
    upload_url: str


@dataclass
class DesignIdeaJob:
    idea_id: str
    fabric_image_url: str
    garment: str
    callback_url: str
    details: list[str] = field(default_factory=list)
    concept_uploads: list[ConceptUpload] = field(default_factory=list)


def parse_job(data: dict) -> DesignIdeaJob:
    """Builds and checks a job from the backend's request body. Raises ValueError on bad input."""
    idea_id = str(data.get("idea_id") or "")
    if not IDEA_ID_PATTERN.match(idea_id):
        raise ValueError("Invalid idea_id.")
    garment = str(data.get("garment") or "").strip()
    if not garment or len(garment) > MAX_PHRASE_LENGTH:
        raise ValueError("garment is required.")
    details = [str(d).strip() for d in (data.get("details") or []) if str(d).strip()]
    if len(details) > MAX_DETAILS or any(len(d) > MAX_PHRASE_LENGTH for d in details):
        raise ValueError(f"At most {MAX_DETAILS} short details.")

    uploads = []
    for raw in data.get("concept_uploads") or []:
        slot = int(raw.get("slot"))
        if slot < 1 or slot > MAX_CONCEPTS:
            raise ValueError("Concept slot out of range.")
        uploads.append(ConceptUpload(slot=slot, upload_url=str(raw.get("upload_url") or "")))
    if len({u.slot for u in uploads}) != len(uploads):
        raise ValueError("Concept slots must be unique.")

    return DesignIdeaJob(
        idea_id=idea_id,
        fabric_image_url=str(data.get("fabric_image_url") or ""),
        garment=garment,
        callback_url=str(data.get("callback_url") or ""),
        details=details,
        concept_uploads=uploads,
    )


def to_hex(pixel: Pixel) -> str:
    r, g, b = (max(0, min(255, int(round(c)))) for c in pixel)
    return f"#{r:02X}{g:02X}{b:02X}"


def _luminance(pixel: Pixel) -> float:
    r, g, b = pixel
    return 0.299 * r + 0.587 * g + 0.114 * b


def _bucket(pixel: Pixel) -> tuple[int, int, int]:
    # 8 levels per channel: close shades of one dye fall together.
    return (pixel[0] >> 5, pixel[1] >> 5, pixel[2] >> 5)


def analyse_fabric_pixels(pixels: Sequence[Pixel], width: int, height: int) -> FabricAnalysis:
    """Main colours (most dominant first, each at least MIN_COLOUR_SHARE) and whether the fabric is patterned."""
    if width <= 0 or height <= 0 or len(pixels) != width * height:
        raise FabricImageError("Fabric photo has no readable pixels.")

    buckets: dict[tuple[int, int, int], list[int]] = {}
    for p in pixels:
        acc = buckets.setdefault(_bucket(p), [0, 0, 0, 0])
        acc[0] += p[0]
        acc[1] += p[1]
        acc[2] += p[2]
        acc[3] += 1

    total = len(pixels)
    ranked = sorted(buckets.values(), key=lambda a: a[3], reverse=True)
    colours = []
    strong = 0
    for r, g, b, n in ranked:
        share = n / total
        if share >= STRONG_COLOUR_SHARE:
            strong += 1
        if share < MIN_COLOUR_SHARE or len(colours) >= MAX_COLOURS:
            continue
        colours.append(to_hex((r / n, g / n, b / n)))
    if not colours:
        r, g, b, n = ranked[0]
        colours.append(to_hex((r / n, g / n, b / n)))

    edges = 0
    pairs = 0
    for y in range(height):
        row = y * width
        for x in range(width):
            here = _luminance(pixels[row + x])
            if x + 1 < width:
                pairs += 1
                edges += abs(here - _luminance(pixels[row + x + 1])) > EDGE_STEP
            if y + 1 < height:
                pairs += 1
                edges += abs(here - _luminance(pixels[row + width + x])) > EDGE_STEP

    edge_share = edges / pairs if pairs else 0.0
    patterned = edge_share > PATTERN_EDGE_SHARE or strong >= PATTERN_STRONG_COLOURS
    return FabricAnalysis(colours=colours, pattern="Patterned" if patterned else "Solid")


def decode_image_pixels(data: bytes, size: int = ANALYSIS_SIZE) -> tuple[list[Pixel], int, int]:
    """Decodes a photo in memory (never to disk) and shrinks it to size x size for analysis."""
    try:
        from PIL import Image  # Pillow is only installed in the worker image
    except ImportError as exc:  # pragma: no cover - environment guard
        raise FabricImageError("Pillow is not installed.") from exc
    try:
        with Image.open(io.BytesIO(data)) as img:
            small = img.convert("RGB").resize((size, size))
            return list(small.getdata()), size, size
    except Exception as exc:  # Pillow raises many types for bad input
        raise FabricImageError("Fabric photo could not be read. Please take another photo.") from exc


def name_colour(hex_colour: str) -> str:
    value = hex_colour.lstrip("#")
    rgb = (int(value[0:2], 16), int(value[2:4], 16), int(value[4:6], 16))
    return min(NAMED_COLOURS, key=lambda nc: sum((a - b) ** 2 for a, b in zip(nc[1], rgb)))[0]


def describe_fabric(analysis: FabricAnalysis) -> str:
    names = list(dict.fromkeys(name_colour(c) for c in analysis.colours))[:3]
    if not names:
        colour_text = "the customer's"
    elif len(names) == 1:
        colour_text = names[0]
    else:
        colour_text = ", ".join(names[:-1]) + f" and {names[-1]}"
    kind = "patterned" if analysis.pattern == "Patterned" else "solid"
    return f"{colour_text} {kind} fabric"


def build_concept_prompt(garment: str, details: Sequence[str], analysis: FabricAnalysis, slot: int) -> str:
    style = CONCEPT_STYLES[(slot - 1) % len(CONCEPT_STYLES)]
    parts = [f"Fashion design concept: {garment} made from {describe_fabric(analysis)}"]
    if details:
        parts.append(", ".join(details))
    parts.append(style)
    parts.append(
        "African fashion editorial, full-length view of the garment on a mannequin, plain studio "
        "background, soft lighting, high detail, no text"
    )
    return ". ".join(parts) + "."


def build_result_payload(
    job: DesignIdeaJob,
    analysis: Optional[FabricAnalysis],
    concepts: list[dict],
    error: Optional[str] = None,
) -> dict:
    return {
        "ideaId": job.idea_id,
        "status": "Completed",
        "fabricColours": analysis.colours if analysis else [],
        "fabricPattern": analysis.pattern if analysis else None,
        "concepts": concepts,
        "model": CONCEPT_MODEL if concepts else None,
        "errorMessage": (error or None) and error[:300],
    }


def build_failure_payload(job: DesignIdeaJob, error: str) -> dict:
    return {
        "ideaId": job.idea_id,
        "status": "Failed",
        "fabricColours": [],
        "fabricPattern": None,
        "concepts": [],
        "model": None,
        "errorMessage": (error or "Design idea processing failed.")[:300],
    }


GenerateFn = Callable[[list[tuple[int, str]]], dict[int, bytes]]


def run_design_idea_job(
    job: DesignIdeaJob,
    *,
    fetch_fn: Callable[[str], bytes],
    decode_fn: Callable[[bytes], tuple[list[Pixel], int, int]] = decode_image_pixels,
    generate_fn: Optional[GenerateFn] = None,
    upload_fn: Callable[[str, bytes], None],
) -> dict:
    """
    Analyses the fabric, then draws and uploads one concept per requested slot. A fabric
    that can't be read fails the job; a generator or upload failure keeps the analysis and
    whatever concepts were uploaded, so the customer still gets catalogue options.
    """
    try:
        pixels, width, height = decode_fn(fetch_fn(job.fabric_image_url))
        analysis = analyse_fabric_pixels(pixels, width, height)
    except FabricImageError as exc:
        return build_failure_payload(job, str(exc))
    except Exception:
        return build_failure_payload(job, "Fabric photo could not be analysed.")

    if not job.concept_uploads or generate_fn is None:
        return build_result_payload(job, analysis, [])

    prompts = [(u.slot, build_concept_prompt(job.garment, job.details, analysis, u.slot)) for u in job.concept_uploads]
    try:
        images = generate_fn(prompts)
    except Exception:
        return build_result_payload(job, analysis, [], "Concept images could not be generated.")

    concepts = []
    failed_uploads = 0
    urls = {u.slot: u.upload_url for u in job.concept_uploads}
    for slot, prompt in prompts:
        image = images.get(slot)
        if not image:
            continue
        try:
            upload_fn(urls[slot], image)
            concepts.append({"slot": slot, "prompt": prompt})
        except Exception:
            failed_uploads += 1

    error = f"{failed_uploads} concept image(s) could not be uploaded." if failed_uploads else None
    return build_result_payload(job, analysis, concepts, error)

