import json
import logging
import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
import modal_body_scan as worker
from body_measurement_estimator import BodyScanDetectionError
from scan_logging import JsonLogFormatter


class _ListHandler(logging.Handler):
    def __init__(self) -> None:
        super().__init__()
        self.lines: list[str] = []
        self.setFormatter(JsonLogFormatter())

    def emit(self, record: logging.LogRecord) -> None:
        self.lines.append(self.format(record))


class TestScanLogging(unittest.TestCase):
    def _make_logger(self) -> tuple[logging.Logger, _ListHandler]:
        logger = logging.getLogger(f"tailorfit.test.scan.{id(self)}.{self._testMethodName}")
        logger.handlers.clear()
        logger.setLevel(logging.INFO)
        logger.propagate = False
        handler = _ListHandler()
        logger.addHandler(handler)
        return logger, handler

    def test_scan_logs_are_json_with_trace_and_never_contain_urls_signatures_or_measurements(self):
        logger, handler = self._make_logger()
        front_url = "https://r2.tailorfit.ng/uploads/u1/front.jpg?X-Amz-Signature=frontsecret999"
        side_url = "https://r2.tailorfit.ng/uploads/u1/side.jpg?X-Amz-Signature=sidesecret888"
        callback_url = "https://api.tailorfit.ng/api/scans/SCN-LOG-01/complete"
        hmac_secret = "super-secret-webhook-signing-key"
        traceparent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"

        req = worker.ScanDispatchRequest(
            scan_id="SCN-LOG-01",
            user_id="usr-123",
            height_cm=174.5,
            front_image_url=front_url,
            side_image_url=side_url,
            callback_url=callback_url,
        )

        captured_headers: dict[str, str] = {}

        def fake_post(url: str, body: str, headers: dict) -> int:
            captured_headers.update(headers)
            return 200

        def fake_estimator(r: worker.ScanDispatchRequest) -> dict:
            return worker.build_estimate_payload(
                r,
                measurements={
                    "chestCm": 96.4,
                    "waistCm": 82.7,
                    "hipsCm": 99.3,
                    "shoulderCm": 44.2,
                    "sleeveCm": 61.8,
                    "neckCm": 38.6,
                    "inseamCm": 79.1,
                },
            )

        worker._execute_scan_request(
            req,
            hmac_secret,
            post_fn=fake_post,
            estimator_fn=fake_estimator,
            traceparent=traceparent,
            logger=logger,
        )

        self.assertEqual(captured_headers.get("traceparent"), traceparent)
        self.assertGreaterEqual(len(handler.lines), 2)

        parsed = [json.loads(line) for line in handler.lines]
        for entry in parsed:
            self.assertEqual(entry["scanId"], "SCN-LOG-01")
            self.assertEqual(entry["traceparent"], traceparent)
            self.assertEqual(entry["service"], "tailorfit-body-scan")

        finished = parsed[-1]
        self.assertEqual(finished["outcome"], "completed")
        self.assertEqual(finished["method"], worker.METHOD_MEDIAPIPE_SILHOUETTE)
        self.assertIsInstance(finished["durationMs"], (int, float))

        all_logs = "\n".join(handler.lines)
        signature = captured_headers["X-TailorFit-Signature"]
        for forbidden in (
            front_url,
            side_url,
            callback_url,
            "frontsecret999",
            "sidesecret888",
            "X-Amz-Signature",
            hmac_secret,
            signature,
            "96.4",
            "82.7",
            "99.3",
            "174.5",
        ):
            self.assertNotIn(forbidden, all_logs)

    def test_failed_scan_logs_failed_outcome_and_redacts_urls_in_error_messages(self):
        logger, handler = self._make_logger()
        req = worker.ScanDispatchRequest(
            scan_id="SCN-LOG-02",
            user_id="usr-456",
            height_cm=168.0,
            front_image_url="https://r2.tailorfit.ng/uploads/u2/f.jpg?X-Amz-Signature=leakme123",
            side_image_url="https://r2.tailorfit.ng/uploads/u2/s.jpg?X-Amz-Signature=leakme456",
            callback_url="https://api.tailorfit.ng/api/scans/SCN-LOG-02/complete",
        )

        def failing_estimator(_r: worker.ScanDispatchRequest) -> dict:
            raise BodyScanDetectionError("No person detected in front photo")

        worker._execute_scan_request(
            req,
            "secret-key",
            post_fn=lambda *_: 200,
            estimator_fn=failing_estimator,
            logger=logger,
        )

        finished = json.loads(handler.lines[-1])
        self.assertEqual(finished["scanId"], "SCN-LOG-02")
        self.assertEqual(finished["outcome"], "failed")
        self.assertEqual(finished["errorType"], "BodyScanDetectionError")
        self.assertNotIn("leakme123", "\n".join(handler.lines))
        self.assertNotIn("secret-key", "\n".join(handler.lines))


if __name__ == "__main__":
    unittest.main()
