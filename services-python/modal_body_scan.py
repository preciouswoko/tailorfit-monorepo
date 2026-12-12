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
import re
import time
from typing import Callable, Optional
from urllib.parse import urlparse

SCAN_ID_PATTERN = re.compile(r"^[A-Za-z0-9_-]{1,64}$")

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


def verify_bearer_token(authorization: Optional[str], expected_token: str) -> bool:
    if not expected_token or not authorization:
        return False
    expected = f"Bearer {expected_token}"
    return hmac.compare_digest(authorization, expected)


def _normalized_port(parsed) -> Optional[int]:
    if parsed.port is not None:
        return parsed.port
    if parsed.scheme == "https":
        return 443
    if parsed.scheme == "http":
        return 80
    return None


def validate_callback_url(callback_url: str, scan_id: str, allowed_origin: str) -> str:
    """Validates callback_url against the configured API origin and exact scan callback path."""
    if not allowed_origin or not allowed_origin.strip():
        raise ValueError("ALLOWED_CALLBACK_ORIGIN (or API_PUBLIC_URL) is not configured.")
    if not scan_id or not SCAN_ID_PATTERN.match(scan_id):
        raise ValueError("Invalid scan_id.")

    origin = urlparse(allowed_origin.strip())
    if origin.scheme not in ("https", "http") or not origin.hostname:
        raise ValueError("Invalid allowed callback origin configuration.")

    target = urlparse(callback_url)
    if target.scheme not in ("https", "http") or not target.hostname:
        raise ValueError("callback_url must be an absolute http(s) URL.")
    if target.username or target.password:
        raise ValueError("callback_url must not contain credentials.")
    if target.query or target.fragment:
        raise ValueError("callback_url must not contain query parameters or fragments.")
    if target.scheme != origin.scheme:
        raise ValueError("callback_url scheme does not match allowed origin.")
    if target.hostname.lower() != origin.hostname.lower():
        raise ValueError("callback_url host does not match allowed origin.")
    if _normalized_port(target) != _normalized_port(origin):
        raise ValueError("callback_url port does not match allowed origin.")

    base_path = origin.path.rstrip("/")
    expected_path = f"{base_path}/api/scans/{scan_id}/complete"
    if target.path != expected_path:
        raise ValueError("callback_url path does not match expected scan completion route.")

    return callback_url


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


def build_failure_payload(req: ScanDispatchRequest, error_message: str) -> dict:
    return {
        "scanId": req.scan_id,
        "userId": req.user_id,
        "status": "Failed",
        "isEstimate": True,
        "method": "height_ratio_estimate",
        "avatarGlbUrl": None,
        "measurements": None,
        "errorMessage": (error_message or "Body scan processing failed.")[:500],
    }


def deliver_callback(
    callback_url: str,
    payload: dict,
    hmac_secret: str,
    *,
    post_fn: Optional[Callable[[str, str, dict], int]] = None,
    max_attempts: int = 3,
    sleep_fn: Callable[[float], None] = time.sleep,
) -> int:
    """Signs and POSTs a scan callback with retries on transient 5xx/network errors."""
    raw_body = json.dumps(payload, separators=(",", ":"))
    last_error: Optional[Exception] = None
    last_status = 0

    for attempt in range(max_attempts):
        ts = str(int(time.time()))
        headers = {
            "Content-Type": "application/json",
            "X-TailorFit-Timestamp": ts,
            "X-TailorFit-Signature": sign_payload(ts, raw_body, hmac_secret),
        }
        try:
            if post_fn is not None:
                status = post_fn(callback_url, raw_body, headers)
            else:
                import httpx

                with httpx.Client(timeout=30.0, follow_redirects=False) as client:
                    resp = client.post(callback_url, content=raw_body, headers=headers)
                    status = resp.status_code
            last_status = status
            # 2xx = accepted; 409 = already finalized replay (idempotent).
            if 200 <= status < 300 or status == 409:
                return status
            if 400 <= status < 500:
                raise RuntimeError(f"Callback rejected with HTTP {status}")
        except RuntimeError:
            raise
        except Exception as exc:
            last_error = exc

        if attempt + 1 < max_attempts:
            sleep_fn(float(2**attempt))

    if last_error is not None:
        raise last_error
    raise RuntimeError(f"Callback failed after {max_attempts} attempts (last HTTP {last_status})")


def _execute_scan_request(req: ScanDispatchRequest, hmac_secret: str, post_fn=None) -> dict:
    try:
        payload = build_estimate_payload(req)
    except Exception as exc:
        payload = build_failure_payload(req, f"Worker error: {exc}")
    deliver_callback(req.callback_url, payload, hmac_secret, post_fn=post_fn)
    return payload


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
    def run_scan_job(req_data: dict) -> dict:
        hmac_secret = os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", "")
        if not hmac_secret:
            raise RuntimeError("MODAL_WEBHOOK_HMAC_SECRET not set")
        req = ScanDispatchRequest(**req_data)
        return _execute_scan_request(req, hmac_secret)

    @app.function(
        image=image,
        cpu=1.0,
        timeout=60,
        secrets=[modal.Secret.from_name("tailorfit-secrets")],
    )
    @modal.fastapi_endpoint(method="POST")
    def process_scan(req: ScanDispatchRequest, authorization: Optional[str] = Header(None)):
        from fastapi import HTTPException
        from fastapi.responses import JSONResponse

        expected_token = os.environ.get("MODAL_API_TOKEN", "")
        if not verify_bearer_token(authorization, expected_token):
            raise HTTPException(status_code=401, detail="Unauthorized worker request")

        hmac_secret = os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", "")
        if not hmac_secret:
            raise HTTPException(status_code=503, detail="MODAL_WEBHOOK_HMAC_SECRET not set")

        allowed_origin = os.environ.get("ALLOWED_CALLBACK_ORIGIN") or os.environ.get("API_PUBLIC_URL", "")
        if not allowed_origin.strip():
            raise HTTPException(status_code=503, detail="ALLOWED_CALLBACK_ORIGIN not set")

        try:
            validate_callback_url(req.callback_url, req.scan_id, allowed_origin)
        except ValueError as exc:
            raise HTTPException(status_code=400, detail=str(exc))

        req_data = req.model_dump() if hasattr(req, "model_dump") else req.__dict__
        run_scan_job.spawn(req_data)
        return JSONResponse(status_code=202, content={"scanId": req.scan_id, "status": "Accepted"})
