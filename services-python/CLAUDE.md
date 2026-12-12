# services-python (Modal Body Scan Worker)
- Exposed as a real Modal FastAPI web endpoint (`@modal.fastapi_endpoint(method="POST")`).
- Runs on CPU (`cpu=2.0`, zero GPU spend) using MediaPipe Pose Landmarker + Segmentation (Apache 2.0) baked into `/models/pose_landmarker_full.task` to estimate measurements from front & side photos calibrated to `height_cm` (`isEstimate=True`, `method="mediapipe_pose_silhouette_v1"`).
- Photos are downloaded strictly into memory with SSRF guards (`validate_image_url`, optional `ALLOWED_IMAGE_HOSTS`) and never written to disk or logged (NDPA).
- Always sign callbacks with `X-TailorFit-Timestamp` and `X-TailorFit-Signature` (`HMAC-SHA256(secret, f"{ts}.{raw_body}")`).
- Run tests: `pytest services-python/tests`.
