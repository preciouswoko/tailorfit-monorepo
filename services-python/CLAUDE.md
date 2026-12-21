# services-python (Modal Body Scan Worker)
- Exposed as a real Modal FastAPI web endpoint (`@modal.fastapi_endpoint(method="POST")`).
- Runs on CPU (`cpu=2.0`, zero GPU spend) using MediaPipe Pose Landmarker + Segmentation (Apache 2.0) baked into `/models/pose_landmarker_full.task` to estimate measurements from front & side photos calibrated to `height_cm` (`isEstimate=True`, `method="mediapipe_pose_silhouette_v1"`).
- Photos are downloaded strictly into memory with SSRF guards (`validate_image_url`, optional `ALLOWED_IMAGE_HOSTS`) and never written to disk or logged (NDPA).
- Always sign callbacks with `X-TailorFit-Timestamp` and `X-TailorFit-Signature` (`HMAC-SHA256(secret, f"{ts}.{raw_body}")`).
- Returns 15 measurements (`MEASUREMENT_FIELDS`: the 7 torso/neck/sleeve/inseam ones plus bicep, wrist, back length, top length, outseam, thigh, knee, ankle, T39). Limb girths come from one limb's front width, tilt-corrected, so the corridor for a leg stops at the body midline.
- Accuracy study (T39): `python services-python/scan_accuracy_report.py --tape tape.csv --scans scans.csv` (or `--photos DIR`) compares scans with tape measurements against the criteria in `docs/adr/0002-body-measurement-model.md`. Volunteer CSVs never go in the repo; the report holds only aggregates.
- Self-hosted worker (T44b, free-tier staging): `scan_server.py` serves the same `process_scan` contract and checks with FastAPI, runs jobs on a bounded thread pool (`SCAN_WORKER_CONCURRENCY`, `SCAN_WORKER_MAX_PENDING`, 503 when full) and is built by `services-python/Dockerfile` (arm64 and x86_64, `requirements-worker.txt`). It runs only inside the compose network (`docker-compose.staging.yml`). Keep its checks in step with the Modal endpoint.
- Run tests: `pytest services-python/tests`.

# Design ideas worker (T38, `modal_design_ideas.py`)
- `start_design_ideas` (CPU web endpoint, bearer token) checks the callback URL (`/api/design-ideas/{ideaId}/complete` on the API origin) and every photo and upload URL, then spawns `run_design_idea_job`.
- The job reads the fabric photo in memory (Pillow, never to disk or logs), finds up to 5 main colours and Solid or Patterned (`fabric_design_ideas.py`, pure Python, unit-tested), and when the backend sent concept slots, asks `FluxConcepts` (FLUX.1 [schnell], Apache 2.0, L40S GPU, weights in the `tailorfit-flux-weights` volume) for one JPEG per slot and PUTs each to its pre-signed URL. One signed callback reports analysis and uploaded concepts; generation or upload failures keep the analysis.
- The backend sends slots only when `DESIGN_CONCEPTS_ENABLED=true`, so no GPU time is spent otherwise. See `docs/adr/0001-design-idea-images.md`.
- Deploy: `modal deploy services-python/modal_design_ideas.py`, then set `MODAL_DESIGN_IDEAS_ENDPOINT` on the API to the `start_design_ideas` URL.
