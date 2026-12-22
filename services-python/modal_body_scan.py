"""TailorFit Serverless Body-Scan Worker (Modal Web Endpoint).

Runs on CPU (zero GPU spend) using MediaPipe Pose Landmarker + Segmentation
(Apache 2.0) to estimate body measurements from front and side photos calibrated
to the user's height (`isEstimate=True`, `avatarGlbUrl=None`).

Privacy (NDPA): photos are downloaded strictly into memory, processed, and
discarded without ever being written to disk or logged.
"""
import hashlib
import hmac
import ipaddress
import json
import logging
import os
import re
import socket
import time
from typing import Callable, Optional
from urllib.parse import urlparse

from body_measurement_estimator import (
    DEFAULT_POSE_MODEL_PATH,
    METHOD_MEDIAPIPE_SILHOUETTE,
    POSE_MODEL_URL,
    BodyScanDetectionError,
    MediaPipeBodyAnalyzer,
)
from scan_logging import get_scan_logger, log_scan_event

LOGGER = get_scan_logger()

SCAN_ID_PATTERN = re.compile(r"^[A-Za-z0-9_-]{1,64}$")
MAX_IMAGE_BYTES = 15 * 1024 * 1024  # 15 MB per photo

try:
    from pydantic import BaseModel, Field

    class ScanDispatchRequest(BaseModel):
        scan_id: str
        user_id: str
        height_cm: float = Field(..., ge=60, le=250)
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
    if not scan_id or not SCAN_ID_PATTERN.match(scan_id):
        raise ValueError("Invalid scan_id.")
    return validate_callback_target(callback_url, f"/api/scans/{scan_id}/complete", allowed_origin)


def validate_callback_target(callback_url: str, route: str, allowed_origin: str) -> str:
    """Validates callback_url is exactly `route` under the configured API origin (same scheme, host and port)."""
    if not allowed_origin or not allowed_origin.strip():
        raise ValueError("ALLOWED_CALLBACK_ORIGIN (or API_PUBLIC_URL) is not configured.")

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

    expected_path = f"{origin.path.rstrip('/')}{route}"
    if target.path != expected_path:
        raise ValueError("callback_url path does not match expected completion route.")

    return callback_url


def parse_allowed_image_hosts(raw: Optional[str]) -> Optional[set[str]]:
    if not raw or not raw.strip():
        return None
    hosts = {part.strip().lower().lstrip(".") for part in raw.split(",") if part.strip()}
    return hosts or None


def _is_forbidden_ip(ip_str: str) -> bool:
    try:
        ip = ipaddress.ip_address(ip_str)
    except ValueError:
        return False
    return (
        ip.is_private
        or ip.is_loopback
        or ip.is_link_local
        or ip.is_multicast
        or ip.is_reserved
        or ip.is_unspecified
    )


def _host_matches_allowlist(hostname: str, allowed_hosts: set[str]) -> bool:
    host = hostname.lower().rstrip(".")
    for allowed in allowed_hosts:
        if host == allowed or host.endswith(f".{allowed}"):
            return True
    return False


def validate_image_url(
    url: str,
    *,
    allowed_hosts: Optional[set[str]] = None,
    resolve_host: bool = False,
) -> str:
    """Validates a signed photo URL against SSRF (HTTPS only, public hosts, optional allowlist)."""
    if not url or not url.strip():
        raise ValueError("Image URL is required.")
    parsed = urlparse(url.strip())
    if parsed.scheme != "https" or not parsed.hostname:
        raise ValueError("Image URL must be an absolute https URL.")
    if parsed.username or parsed.password:
        raise ValueError("Image URL must not contain credentials.")

    host = parsed.hostname.lower().rstrip(".")
    if host in ("localhost", "localhost.localdomain") or host.endswith(".local") or host.endswith(".internal"):
        raise ValueError("Image URL host is not permitted.")
    if _is_forbidden_ip(host):
        raise ValueError("Image URL must not target a private or loopback IP.")

    if allowed_hosts is not None and not _host_matches_allowlist(host, allowed_hosts):
        raise ValueError("Image URL host is not in ALLOWED_IMAGE_HOSTS.")

    if resolve_host:
        try:
            infos = socket.getaddrinfo(host, parsed.port or 443, type=socket.SOCK_STREAM)
        except OSError as exc:
            raise ValueError("Image URL host could not be resolved.") from exc
        for info in infos:
            addr = info[4][0]
            if _is_forbidden_ip(addr):
                raise ValueError("Image URL resolved to a forbidden private or loopback IP.")

    return url.strip()


def download_image_bytes(
    url: str,
    *,
    allowed_hosts: Optional[set[str]] = None,
    max_bytes: int = MAX_IMAGE_BYTES,
    timeout: float = 20.0,
    resolve_host: bool = True,
) -> bytes:
    """Downloads a scan photo strictly into memory with SSRF and byte-size guards."""
    safe_url = validate_image_url(url, allowed_hosts=allowed_hosts, resolve_host=resolve_host)
    import httpx

    chunks: list[bytes] = []
    total = 0
    with httpx.Client(timeout=timeout, follow_redirects=False) as client:
        with client.stream("GET", safe_url) as resp:
            if resp.status_code != 200:
                raise BodyScanDetectionError(
                    f"Could not download scan photo (HTTP {resp.status_code})."
                )
            for chunk in resp.iter_bytes():
                total += len(chunk)
                if total > max_bytes:
                    raise BodyScanDetectionError("Uploaded scan photo exceeds maximum allowed size.")
                chunks.append(chunk)

    data = b"".join(chunks)
    if not data:
        raise BodyScanDetectionError("Uploaded scan photo was empty.")
    return data


def build_estimate_payload(
    req: ScanDispatchRequest,
    *,
    measurements: Optional[dict[str, float]] = None,
    method: Optional[str] = None,
) -> dict:
    if measurements is None:
        h = req.height_cm
        measurements = {
            "chestCm": round(h * 0.555, 1),
            "waistCm": round(h * 0.455, 1),
            "hipsCm": round(h * 0.565, 1),
            "shoulderCm": round(h * 0.258, 1),
            "sleeveCm": round(h * 0.355, 1),
            "neckCm": round(h * 0.222, 1),
            "inseamCm": round(h * 0.452, 1),
        }
        used_method = method or "height_ratio_estimate"
    else:
        used_method = method or METHOD_MEDIAPIPE_SILHOUETTE

    return {
        "scanId": req.scan_id,
        "userId": req.user_id,
        "status": "Completed",
        "isEstimate": True,
        "method": used_method,
        "avatarGlbUrl": None,
        "measurements": measurements,
        "errorMessage": None,
    }


def build_failure_payload(
    req: ScanDispatchRequest,
    error_message: str,
    *,
    method: str = METHOD_MEDIAPIPE_SILHOUETTE,
) -> dict:
    return {
        "scanId": req.scan_id,
        "userId": req.user_id,
        "status": "Failed",
        "isEstimate": True,
        "method": method,
        "avatarGlbUrl": None,
        "measurements": None,
        "errorMessage": (error_message or "Body scan processing failed.")[:500],
    }


def estimate_from_photos(
    req: ScanDispatchRequest,
    *,
    fetch_fn: Optional[Callable[[str], bytes]] = None,
    analyzer: Optional[MediaPipeBodyAnalyzer] = None,
) -> dict:
    """Downloads front & side photos in memory and runs MediaPipe photo estimation."""
    allowed_hosts = parse_allowed_image_hosts(os.environ.get("ALLOWED_IMAGE_HOSTS"))
    fetcher = fetch_fn or (lambda u: download_image_bytes(u, allowed_hosts=allowed_hosts))

    front_bytes = fetcher(req.front_image_url)
    side_bytes = fetcher(req.side_image_url)

    engine = analyzer or MediaPipeBodyAnalyzer()
    measurements = engine.estimate(front_bytes, side_bytes, req.height_cm)
    return build_estimate_payload(
        req,
        measurements=measurements,
        method=METHOD_MEDIAPIPE_SILHOUETTE,
    )


def deliver_callback(
    callback_url: str,
    payload: dict,
    hmac_secret: str,
    *,
    post_fn: Optional[Callable[[str, str, dict], int]] = None,
    max_attempts: int = 3,
    sleep_fn: Callable[[float], None] = time.sleep,
    traceparent: Optional[str] = None,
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
        if traceparent and traceparent.strip():
            headers["traceparent"] = traceparent.strip()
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


def _execute_scan_request(
    req: ScanDispatchRequest,
    hmac_secret: str,
    *,
    post_fn: Optional[Callable[[str, str, dict], int]] = None,
    estimator_fn: Optional[Callable[[ScanDispatchRequest], dict]] = None,
    traceparent: Optional[str] = None,
    logger: Optional[logging.Logger] = None,
) -> dict:
    log = logger or LOGGER
    started = time.monotonic()
    log_scan_event(log, logging.INFO, "Scan job started", scan_id=req.scan_id, traceparent=traceparent)

    run_estimator = estimator_fn or estimate_from_photos
    error_type: Optional[str] = None
    try:
        payload = run_estimator(req)
    except BodyScanDetectionError as exc:
        error_type = type(exc).__name__
        payload = build_failure_payload(req, str(exc))
    except Exception as exc:
        error_type = type(exc).__name__
        payload = build_failure_payload(
            req,
            "Body scan processing failed. Please retake your photos and try again.",
        )

    deliver_callback(
        req.callback_url,
        payload,
        hmac_secret,
        post_fn=post_fn,
        traceparent=traceparent,
    )

    duration_ms = (time.monotonic() - started) * 1000.0
    if payload.get("status") == "Failed":
        outcome = "failed"
    elif payload.get("retakeRecommended") is True:
        outcome = "retake_suggested"
    else:
        outcome = "completed"

    log_scan_event(
        log,
        logging.WARNING if outcome == "failed" else logging.INFO,
        "Scan job finished",
        scan_id=req.scan_id,
        traceparent=traceparent,
        method=payload.get("method"),
        duration_ms=duration_ms,
        outcome=outcome,
        error_type=error_type,
    )
    return payload


if modal is not None:
    try:
        from fastapi import Header  # read the token from the Authorization header
    except ImportError:  # fastapi only exists inside the Modal container
        def Header(default=None):
            return default

    app = modal.App("tailorfit-body-scan")
    image = (
        modal.Image.debian_slim(python_version="3.11")
        .apt_install("libgl1", "libegl1", "libgles2", "libglib2.0-0", "curl")
        .pip_install(
            "fastapi[standard]>=0.115.0",
            "httpx>=0.27.0",
            "pydantic>=2.7.0",
            "mediapipe>=0.10.14",
            "numpy>=1.26.0",
            "Pillow>=10.4.0",
        )
        .run_commands(
            f"mkdir -p /models && curl -fsSL '{POSE_MODEL_URL}' -o '{DEFAULT_POSE_MODEL_PATH}'"
        )
        .add_local_python_source("body_measurement_estimator", "scan_logging")
    )

    @app.function(
        image=image,
        cpu=2.0,
        memory=2048,
        timeout=300,
        secrets=[modal.Secret.from_name("tailorfit-secrets")],
    )
    def run_scan_job(req_data: dict, traceparent: Optional[str] = None) -> dict:
        hmac_secret = os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", "")
        if not hmac_secret:
            raise RuntimeError("MODAL_WEBHOOK_HMAC_SECRET not set")
        req = ScanDispatchRequest(**req_data)
        return _execute_scan_request(req, hmac_secret, traceparent=traceparent)

    @app.function(
        image=image,
        cpu=1.0,
        timeout=60,
        secrets=[modal.Secret.from_name("tailorfit-secrets")],
    )
    @modal.fastapi_endpoint(method="POST")
    def process_scan(
        req: ScanDispatchRequest,
        authorization: Optional[str] = Header(None),
        traceparent: Optional[str] = Header(None),
    ):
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
            allowed_image_hosts = parse_allowed_image_hosts(os.environ.get("ALLOWED_IMAGE_HOSTS"))
            validate_image_url(req.front_image_url, allowed_hosts=allowed_image_hosts)
            validate_image_url(req.side_image_url, allowed_hosts=allowed_image_hosts)
        except ValueError as exc:
            raise HTTPException(status_code=400, detail=str(exc))

        req_data = req.model_dump() if hasattr(req, "model_dump") else req.__dict__
        run_scan_job.spawn(req_data, traceparent)
        return JSONResponse(status_code=202, content={"scanId": req.scan_id, "status": "Accepted"})
