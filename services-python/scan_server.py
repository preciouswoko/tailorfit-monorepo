"""Self-hosted body-scan worker for a single server (T44b, free-tier staging).

Same contract as the Modal endpoint in `modal_body_scan.py`: the API POSTs a scan job with
`Authorization: Bearer <MODAL_API_TOKEN>`, this service answers 202 at once, runs the MediaPipe estimate
in a background thread and posts the HMAC-signed result to `/api/scans/{scanId}/complete`.

It runs inside the docker compose network only (no published port), so the API reaches it at
`http://scan:8000/process_scan` and the callback goes to `http://api:8080`. Concurrency is bounded
(`SCAN_WORKER_CONCURRENCY`, default 1) because the free server has only 2 CPU cores; when
`SCAN_WORKER_MAX_PENDING` jobs are already queued it answers 503 and the app asks the customer to try again.

Privacy (NDPA): photos are read into memory by `estimate_from_photos`, never written to disk or logged.
"""
from __future__ import annotations

import logging
import os
import threading
from concurrent.futures import ThreadPoolExecutor
from typing import Callable, Mapping, Optional

from modal_body_scan import (
    ScanDispatchRequest,
    _execute_scan_request,
    parse_allowed_image_hosts,
    validate_callback_url,
    validate_image_url,
    verify_bearer_token,
)
from scan_logging import get_scan_logger, log_scan_event

LOGGER = get_scan_logger()


def check_scan_request(
    req: ScanDispatchRequest, authorization: Optional[str], env: Mapping[str, str]
) -> tuple[int, dict]:
    """Runs the same checks as the Modal endpoint. Returns (status code, response body)."""
    if not verify_bearer_token(authorization, env.get("MODAL_API_TOKEN", "")):
        return 401, {"detail": "Unauthorized worker request"}

    if not env.get("MODAL_WEBHOOK_HMAC_SECRET", ""):
        return 503, {"detail": "MODAL_WEBHOOK_HMAC_SECRET not set"}

    allowed_origin = env.get("ALLOWED_CALLBACK_ORIGIN") or env.get("API_PUBLIC_URL", "")
    if not allowed_origin.strip():
        return 503, {"detail": "ALLOWED_CALLBACK_ORIGIN not set"}

    try:
        validate_callback_url(req.callback_url, req.scan_id, allowed_origin)
        allowed_hosts = parse_allowed_image_hosts(env.get("ALLOWED_IMAGE_HOSTS"))
        validate_image_url(req.front_image_url, allowed_hosts=allowed_hosts)
        validate_image_url(req.side_image_url, allowed_hosts=allowed_hosts)
    except ValueError as exc:
        return 400, {"detail": str(exc)}

    return 202, {"scanId": req.scan_id, "status": "Accepted"}


class ScanJobRunner:
    """Runs scan jobs on a small thread pool and refuses new ones when the queue is full."""

    def __init__(
        self,
        hmac_secret: Callable[[], str],
        *,
        max_workers: int = 1,
        max_pending: int = 8,
        execute: Callable[..., dict] = _execute_scan_request,
        logger: Optional[logging.Logger] = None,
    ) -> None:
        self._hmac_secret = hmac_secret
        self._execute = execute
        self._log = logger or LOGGER
        self._executor = ThreadPoolExecutor(max_workers=max(1, max_workers), thread_name_prefix="scan")
        self._slots = threading.BoundedSemaphore(max(1, max_pending))

    def submit(self, req: ScanDispatchRequest, traceparent: Optional[str] = None) -> bool:
        if not self._slots.acquire(blocking=False):
            return False
        try:
            self._executor.submit(self._run, req, traceparent)
        except RuntimeError:
            self._slots.release()
            return False
        return True

    def _run(self, req: ScanDispatchRequest, traceparent: Optional[str]) -> None:
        try:
            self._execute(req, self._hmac_secret(), traceparent=traceparent)
        except Exception as exc:  # the callback failed after its retries; the API's stuck-scan sweep takes over
            log_scan_event(
                self._log,
                logging.ERROR,
                "Scan job could not deliver its result",
                scan_id=req.scan_id,
                traceparent=traceparent,
                error_type=type(exc).__name__,
            )
        finally:
            self._slots.release()

    def shutdown(self, wait: bool = True) -> None:
        self._executor.shutdown(wait=wait)


def _int_env(env: Mapping[str, str], name: str, default: int) -> int:
    try:
        return int(env.get(name, "") or default)
    except ValueError:
        return default


def create_app(env: Mapping[str, str] = os.environ, runner: Optional[ScanJobRunner] = None):
    """Builds the FastAPI app. FastAPI is only installed in the worker image, not in CI's test run."""
    from fastapi import FastAPI, Header
    from fastapi.responses import JSONResponse

    jobs = runner or ScanJobRunner(
        lambda: env.get("MODAL_WEBHOOK_HMAC_SECRET", ""),
        max_workers=_int_env(env, "SCAN_WORKER_CONCURRENCY", 1),
        max_pending=_int_env(env, "SCAN_WORKER_MAX_PENDING", 8),
    )
    app = FastAPI(docs_url=None, redoc_url=None, openapi_url=None)

    @app.get("/health")
    def health():
        return {"status": "ok"}

    @app.post("/process_scan")
    def process_scan(
        req: ScanDispatchRequest,
        authorization: Optional[str] = Header(None),
        traceparent: Optional[str] = Header(None),
    ):
        status, body = check_scan_request(req, authorization, env)
        if status == 202 and not jobs.submit(req, traceparent):
            status, body = 503, {"detail": "Scan worker is busy. Try again shortly."}
        return JSONResponse(status_code=status, content=body)

    return app


try:  # `uvicorn scan_server:app` in the worker image
    import fastapi  # noqa: F401

    app = create_app()
except ImportError:
    app = None
