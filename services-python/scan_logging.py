"""Structured JSON logging for the TailorFit body-scan worker (stdlib only, NDPA-safe).

Every log line is a single compact JSON object carrying `scanId` and incoming `traceparent`
when present. URLs, HMAC signatures, bearer tokens, and numeric measurements are never logged.
"""
from __future__ import annotations

import datetime as _dt
import json
import logging
import re
import sys
from typing import Any, Optional

SERVICE_NAME = "tailorfit-body-scan"

_URL_RE = re.compile(r"https?://\S+", re.IGNORECASE)
_BEARER_RE = re.compile(r"\bBearer\s+[A-Za-z0-9._~+/=-]{6,}", re.IGNORECASE)
_HEX_SIG_RE = re.compile(r"\b[0-9a-fA-F]{64}\b")

_ALLOWED_EXTRA_FIELDS = (
    "scanId",
    "traceparent",
    "method",
    "durationMs",
    "outcome",
    "errorType",
)


def redact_text(text: str) -> str:
    """Defensive safeguard ensuring URLs, bearer tokens, or 64-char hex signatures never leak into logs."""
    if not text:
        return text
    masked = _URL_RE.sub("[redacted]", text)
    masked = _BEARER_RE.sub("[redacted]", masked)
    masked = _HEX_SIG_RE.sub("[redacted]", masked)
    return masked


class JsonLogFormatter(logging.Formatter):
    """Formats log records as single-line compact JSON with NDPA-safe structured fields."""

    def format(self, record: logging.LogRecord) -> str:
        payload: dict[str, Any] = {
            "timestamp": _dt.datetime.fromtimestamp(record.created, tz=_dt.timezone.utc)
            .isoformat()
            .replace("+00:00", "Z"),
            "level": record.levelname,
            "service": SERVICE_NAME,
            "logger": record.name,
            "message": redact_text(record.getMessage()),
        }

        for field in _ALLOWED_EXTRA_FIELDS:
            value = getattr(record, field, None)
            if value is not None:
                payload[field] = redact_text(value) if isinstance(value, str) else value

        return json.dumps(payload, separators=(",", ":"), ensure_ascii=False)


def get_scan_logger(name: str = "tailorfit.body_scan") -> logging.Logger:
    """Returns a logger configured with a compact JSON stdout handler (idempotent)."""
    logger = logging.getLogger(name)
    if not any(isinstance(getattr(h, "formatter", None), JsonLogFormatter) for h in logger.handlers):
        handler = logging.StreamHandler(sys.stdout)
        handler.setFormatter(JsonLogFormatter())
        logger.addHandler(handler)
    if logger.level == logging.NOTSET:
        logger.setLevel(logging.INFO)
    logger.propagate = False
    return logger


def log_scan_event(
    logger: logging.Logger,
    level: int,
    message: str,
    *,
    scan_id: str,
    traceparent: Optional[str] = None,
    method: Optional[str] = None,
    duration_ms: Optional[float] = None,
    outcome: Optional[str] = None,
    error_type: Optional[str] = None,
) -> None:
    extra: dict[str, Any] = {"scanId": scan_id}
    if traceparent and traceparent.strip():
        extra["traceparent"] = traceparent.strip()
    if method:
        extra["method"] = method
    if duration_ms is not None:
        extra["durationMs"] = round(max(0.0, duration_ms), 2)
    if outcome:
        extra["outcome"] = outcome
    if error_type:
        extra["errorType"] = error_type
    logger.log(level, message, extra=extra)
