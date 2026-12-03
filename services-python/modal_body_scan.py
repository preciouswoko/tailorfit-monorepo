"""TailorFit Serverless Body-Scan Worker (Modal Web Endpoint).

Currently runs on CPU (zero GPU spend) and returns clearly labeled height-calibrated
measurement ESTIMATES (`isEstimate=True`, `avatarGlbUrl=None`).
When SMPL-X / PyTorch3D weights are added, switch `cpu=1.0` to `gpu="T4"`, download
`front_image_url` & `side_image_url`, generate `avatar.glb`, and set `isEstimate=False`.
"""
import hashlib
import hmac
import json
import os
import time
from typing import Optional

try:
    from pydantic import BaseModel, Field

    class ScanDispatchRequest(BaseModel):
        scan_id: str
        user_id: str
        height_cm: float = Field(..., ge=100, le=250)
        front_image_url: str
        side_image_url: str
        callback_url: str
        weight_kg: Optional[float] = None
except ImportError:  # Allows running stdlib unit tests without pydantic installed
    from dataclasses import dataclass

    @dataclass
    class ScanDispatchRequest:
        scan_id: str
        user_id: str
        height_cm: float
        front_image_url: str
        side_image_url: str
        callback_url: str
        weight_kg: Optional[float] = None

try:
    import modal
except ImportError:  # Allows running unit tests locally without modal installed
    modal = None


def sign_payload(timestamp: str, raw_body: str, secret: str) -> str:
    canonical = f"{timestamp}.{raw_body}".encode("utf-8")
    return hmac.new(secret.encode("utf-8"), canonical, hashlib.sha256).hexdigest()


def build_estimate_payload(req: ScanDispatchRequest) -> dict:
    h = req.height_cm
    return {
        "scanId": req.scan_id,
        "userId": req.user_id,
        "status": "Completed",
        "isEstimate": True,
        "method": "height_ratio_estimate",
        "avatarGlbUrl": None,
        "measurements": {
            "chestCm": round(h * 0.555, 1),
            "waistCm": round(h * 0.455, 1),
            "hipsCm": round(h * 0.565, 1),
            "shoulderCm": round(h * 0.258, 1),
            "sleeveCm": round(h * 0.355, 1),
            "neckCm": round(h * 0.222, 1),
            "inseamCm": round(h * 0.452, 1),
        },
        "errorMessage": None,
    }


if modal is not None:
    try:
        from fastapi import Header  # read the token from the Authorization header
    except ImportError:  # fastapi only exists inside the Modal container
        def Header(default=None):
            return default

    app = modal.App("tailorfit-body-scan")
    image = modal.Image.debian_slim(python_version="3.11").pip_install(
        "fastapi[standard]>=0.115.0",
        "httpx>=0.27.0",
        "pydantic>=2.7.0",
    )

    @app.function(
        image=image,
        cpu=1.0,  # Change to gpu="T4" when SMPL-X / PyTorch model inference is enabled
        timeout=300,
        secrets=[modal.Secret.from_name("tailorfit-secrets")],
    )
    @modal.fastapi_endpoint(method="POST")
    def process_scan(req: ScanDispatchRequest, authorization: Optional[str] = Header(None)) -> dict:
        import httpx
        from fastapi import HTTPException

        expected_token = os.environ.get("MODAL_API_TOKEN", "")
        if not expected_token or authorization != f"Bearer {expected_token}":
            raise HTTPException(status_code=401, detail="Unauthorized worker request")

        hmac_secret = os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", "")
        if not hmac_secret:
            raise HTTPException(status_code=503, detail="MODAL_WEBHOOK_HMAC_SECRET not set")

        payload = build_estimate_payload(req)
        raw_body = json.dumps(payload, separators=(",", ":"))
        ts = str(int(time.time()))
        headers = {
            "Content-Type": "application/json",
            "X-TailorFit-Timestamp": ts,
            "X-TailorFit-Signature": sign_payload(ts, raw_body, hmac_secret),
        }

        with httpx.Client(timeout=30.0) as client:
            resp = client.post(req.callback_url, content=raw_body, headers=headers)
            resp.raise_for_status()

        return payload
