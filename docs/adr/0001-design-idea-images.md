# 0001: Design suggestions and concept images (T38)

**Status:** Accepted (Precious, 3 December 2026, build planner decision 6)

## Context
T38 turns a customer's fabric photo and a few answers into at least four design options. We need suggestions that a tailor can make and price, and optional pictures of new ideas, without per-image licence fees or sending customer data to a third-party AI service.

## Decision
- **Catalogue matching first.** Options start with real designs from verified tailors, chosen in the backend by garment category, then by keywords from the answers, then by best sellers. Catalogue matching is always on and is the fallback whenever concept images are off or fail.
- **Concept images from FLUX.1 [schnell].** Apache 2.0 licence, free for commercial use. It runs on our existing Modal account (`services-python/modal_design_ideas.py`, one L40S GPU, 4 steps per image), so we pay only for GPU seconds. Weights are cached in a Modal volume.
- **Feature flag.** The backend asks for concepts only when `DESIGN_CONCEPTS_ENABLED=true` (and `MODAL_DESIGN_IDEAS_ENDPOINT` is set), `DESIGN_CONCEPTS_PER_IDEA` of them (default and maximum 4). Off by default.
- **Fabric analysis on CPU.** The worker reads the photo in memory, finds up to five main colours and whether the fabric is solid or patterned (Pillow, no model), and uses that in the prompts.
- **Labelled as concepts.** Generated pictures are always marked as concepts. A concept can't be ordered directly: it goes into a custom request so matched tailors quote for it (T30, T31). AI output never authorises an order or a price (standard 04).

## Consequences
- With the flag off, T38 costs nothing beyond CPU seconds for fabric analysis.
- FLUX is text-to-image: concepts follow the fabric's colours and pattern type, not its exact print. Tailors see the fabric photo next to the concept.
- Switching models later means changing only the GPU class in the worker; the API contract stays the same.
