# services-python (Modal Body Scan Worker)
- Exposed as a real Modal FastAPI web endpoint (`@modal.fastapi_endpoint(method="POST")`).
- Runs on CPU (`cpu=2.0`, zero GPU spend) using MediaPipe Pose Landmarker + Segmentation (Apache 2.0) baked into `/models/pose_landmarker_full.task` to estimate measurements from front & side photos calibrated to `height_cm` (`isEstimate=True`, `method="mediapipe_pose_silhouette_v1"`).
- Photos are downloaded strictly into memory with SSRF guards (`validate_image_url`, optional `ALLOWED_IMAGE_HOSTS`) and never written to disk or logged (NDPA).
- Always sign callbacks with `X-TailorFit-Timestamp` and `X-TailorFit-Signature` (`HMAC-SHA256(secret, f"{ts}.{raw_body}")`).
- Run tests: `pytest services-python/tests`.

# Design ideas worker (T38, `modal_design_ideas.py`)
- `start_design_ideas` (CPU web endpoint, bearer token) checks the callback URL (`/api/design-ideas/{ideaId}/complete` on the API origin) and every photo and upload URL, then spawns `run_design_idea_job`.
- The job reads the fabric photo in memory (Pillow, never to disk or logs), finds up to 5 main colours and Solid or Patterned (`fabric_design_ideas.py`, pure Python, unit-tested), and when the backend sent concept slots, asks `FluxConcepts` (FLUX.1 [schnell], Apache 2.0, L40S GPU, weights in the `tailorfit-flux-weights` volume) for one JPEG per slot and PUTs each to its pre-signed URL. One signed callback reports analysis and uploaded concepts; generation or upload failures keep the analysis.
- The backend sends slots only when `DESIGN_CONCEPTS_ENABLED=true`, so no GPU time is spent otherwise. See `docs/adr/0001-design-idea-images.md`.
- Deploy: `modal deploy services-python/modal_design_ideas.py`, then set `MODAL_DESIGN_IDEAS_ENDPOINT` on the API to the `start_design_ideas` URL.
