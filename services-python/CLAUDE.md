# services-python (Modal Body Scan Worker)
- Exposed as a real Modal FastAPI web endpoint (`@modal.fastapi_endpoint(method="POST")`).
- Runs on CPU (`cpu=1.0`) while using height-calibrated estimates; switch to `gpu="T4"` only when SMPL-X / PyTorch3D inference weights are mounted.
- Always sign callbacks with `X-TailorFit-Timestamp` and `X-TailorFit-Signature` (`HMAC-SHA256(secret, f"{ts}.{raw_body}")`).
- Run tests: `pytest services-python/tests`.
