import json
import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from body_measurement_estimator import (
    METHOD_MEDIAPIPE_SILHOUETTE,
    METHOD_MEDIAPIPE_SILHOUETTE_WEIGHT,
    BodyScanDetectionError,
    ScanEstimate,
)
from modal_body_scan import (
    ScanDispatchRequest,
    _execute_scan_request,
    build_estimate_payload,
    build_failure_payload,
    deliver_callback,
    estimate_from_photos,
    parse_allowed_image_hosts,
    sign_payload,
    validate_callback_url,
    validate_image_url,
    verify_bearer_token,
)


def _sample_req() -> ScanDispatchRequest:
    return ScanDispatchRequest(
        scan_id="SCN-123",
        height_cm=175.0,
        front_image_url="https://pub.r2.cloudflarestorage.com/scans/front.jpg?sig=abc",
        side_image_url="https://pub.r2.cloudflarestorage.com/scans/side.jpg?sig=def",
        callback_url="https://api.tailorfit.app/api/scans/SCN-123/complete",
    )


class TestModalBodyScan(unittest.TestCase):
    def test_callback_payloads_never_carry_a_user_id(self):
        self.assertNotIn("userId", build_estimate_payload(_sample_req()))
        self.assertNotIn("userId", build_failure_payload(_sample_req(), "No person found"))

    def test_sign_payload_deterministic(self):
        sig1 = sign_payload("1700000000", '{"a":1}', "secret-key")
        sig2 = sign_payload("1700000000", '{"a":1}', "secret-key")
        self.assertEqual(sig1, sig2)
        self.assertEqual(len(sig1), 64)

    def test_verify_bearer_token(self):
        self.assertTrue(verify_bearer_token("Bearer secret123", "secret123"))
        self.assertFalse(verify_bearer_token("Bearer wrong", "secret123"))
        self.assertFalse(verify_bearer_token("secret123", "secret123"))
        self.assertFalse(verify_bearer_token(None, "secret123"))
        self.assertFalse(verify_bearer_token("Bearer secret123", ""))

    def test_validate_callback_url_accepts_matching_origin_and_path(self):
        url = "https://api.tailorfit.app/api/scans/SCN-123/complete"
        self.assertEqual(validate_callback_url(url, "SCN-123", "https://api.tailorfit.app"), url)

    def test_validate_callback_url_rejects_ssrf_and_invalid_paths(self):
        with self.assertRaises(ValueError):
            validate_callback_url("https://evil.example/api/scans/SCN-123/complete", "SCN-123", "https://api.tailorfit.app")
        with self.assertRaises(ValueError):
            validate_callback_url("http://api.tailorfit.app/api/scans/SCN-123/complete", "SCN-123", "https://api.tailorfit.app")
        with self.assertRaises(ValueError):
            validate_callback_url("https://api.tailorfit.app/api/scans/OTHER/complete", "SCN-123", "https://api.tailorfit.app")
        with self.assertRaises(ValueError):
            validate_callback_url("https://api.tailorfit.app/api/scans/SCN-123/complete?foo=1", "SCN-123", "https://api.tailorfit.app")
        with self.assertRaises(ValueError):
            validate_callback_url("https://api.tailorfit.app/api/scans/SCN-123/complete", "../admin", "https://api.tailorfit.app")
        with self.assertRaises(ValueError):
            validate_callback_url("https://api.tailorfit.app/api/scans/SCN-123/complete", "SCN-123", "")

    def test_validate_image_url_rejects_ssrf_and_enforces_allowlist(self):
        url = "https://bucket.r2.cloudflarestorage.com/scans/front.jpg?X-Amz-Signature=123"
        allowed = parse_allowed_image_hosts("r2.cloudflarestorage.com, cdn.tailorfit.app")
        self.assertEqual(validate_image_url(url, allowed_hosts=allowed), url)

        for bad in (
            "http://bucket.r2.cloudflarestorage.com/front.jpg",
            "file:///etc/passwd",
            "https://localhost/front.jpg",
            "https://127.0.0.1/front.jpg",
            "https://169.254.169.254/latest/meta-data/",
            "https://10.0.0.5/front.jpg",
            "https://[::1]/front.jpg",
            "https://user:pass@bucket.r2.cloudflarestorage.com/front.jpg",
        ):
            with self.assertRaises(ValueError, msg=f"Should reject {bad}"):
                validate_image_url(bad)

        with self.assertRaises(ValueError):
            validate_image_url("https://evil.example/front.jpg", allowed_hosts=allowed)

    def test_build_estimate_payload_honest_labels(self):
        req = _sample_req()
        res = build_estimate_payload(req)
        self.assertTrue(res["isEstimate"])
        self.assertIsNone(res["avatarGlbUrl"])
        self.assertEqual(res["method"], "height_ratio_estimate")
        self.assertEqual(res["scanId"], "SCN-123")

        photo_res = build_estimate_payload(
            req,
            measurements={"chestCm": 98.4, "waistCm": 83.2},
            method=METHOD_MEDIAPIPE_SILHOUETTE,
        )
        self.assertTrue(photo_res["isEstimate"])
        self.assertIsNone(photo_res["avatarGlbUrl"])
        self.assertEqual(photo_res["method"], METHOD_MEDIAPIPE_SILHOUETTE)
        self.assertEqual(photo_res["measurements"]["chestCm"], 98.4)

    def test_estimate_from_photos_wires_fetcher_and_analyzer(self):
        req = _sample_req()
        fetched_urls = []

        def fake_fetch(url: str) -> bytes:
            fetched_urls.append(url)
            return b"fake-jpeg-bytes"

        class _FakeAnalyzer:
            def estimate(self, front_bytes: bytes, side_bytes: bytes, height_cm: float, weight_kg=None):
                self.weight_kg = weight_kg
                return ScanEstimate({
                    "chestCm": 96.5,
                    "waistCm": 81.2,
                    "hipsCm": 99.8,
                    "shoulderCm": 44.5,
                    "sleeveCm": 61.0,
                    "neckCm": 38.4,
                    "inseamCm": 78.9,
                }, METHOD_MEDIAPIPE_SILHOUETTE_WEIGHT)

        analyzer = _FakeAnalyzer()
        req.weight_kg = 72.5
        payload = estimate_from_photos(req, fetch_fn=fake_fetch, analyzer=analyzer)
        self.assertEqual(fetched_urls, [req.front_image_url, req.side_image_url])
        self.assertEqual(payload["status"], "Completed")
        self.assertTrue(payload["isEstimate"])
        self.assertIsNone(payload["avatarGlbUrl"])
        self.assertEqual(analyzer.weight_kg, 72.5)
        self.assertEqual(payload["method"], METHOD_MEDIAPIPE_SILHOUETTE_WEIGHT)
        self.assertEqual(payload["measurements"]["chestCm"], 96.5)

    def test_execute_scan_request_sends_user_friendly_failure_on_detection_error(self):
        req = _sample_req()
        posted = []

        def fake_post(url, raw_body, headers):
            posted.append((url, json.loads(raw_body), headers))
            return 200

        def failing_detector(_req):
            raise BodyScanDetectionError("Could not detect your full body in the front photo.")

        payload = _execute_scan_request(
            req,
            "secret-key",
            post_fn=fake_post,
            estimator_fn=failing_detector,
        )
        self.assertEqual(payload["status"], "Failed")
        self.assertTrue(payload["isEstimate"])
        self.assertIsNone(payload["measurements"])
        self.assertIn("full body", payload["errorMessage"])
        self.assertEqual(len(posted), 1)
        self.assertEqual(posted[0][1]["status"], "Failed")

    def test_execute_scan_request_hides_internal_exception_details(self):
        req = _sample_req()

        def crashing_estimator(_req):
            raise RuntimeError("secret-signed-url=https://r2.internal/leak")

        payload = _execute_scan_request(
            req,
            "secret-key",
            post_fn=lambda _u, _b, _h: 200,
            estimator_fn=crashing_estimator,
        )
        self.assertEqual(payload["status"], "Failed")
        self.assertNotIn("secret-signed-url", payload["errorMessage"])
        self.assertIn("retake", payload["errorMessage"].lower())

    def test_build_failure_payload(self):
        req = _sample_req()
        res = build_failure_payload(req, "Worker crashed")
        self.assertEqual(res["status"], "Failed")
        self.assertIsNone(res["measurements"])
        self.assertEqual(res["errorMessage"], "Worker crashed")

    def test_deliver_callback_retries_transient_errors_and_accepts_409(self):
        attempts = []

        def flaky_post(url, body, headers):
            attempts.append((url, headers["X-TailorFit-Signature"]))
            if len(attempts) == 1:
                raise ConnectionError("network blip")
            if len(attempts) == 2:
                return 503
            return 200

        status = deliver_callback(
            "https://api.tailorfit.app/api/scans/SCN-123/complete",
            {"scanId": "SCN-123"},
            "secret",
            post_fn=flaky_post,
            sleep_fn=lambda _: None,
        )
        self.assertEqual(status, 200)
        self.assertEqual(len(attempts), 3)

        replay_status = deliver_callback(
            "https://api.tailorfit.app/api/scans/SCN-123/complete",
            {"scanId": "SCN-123"},
            "secret",
            post_fn=lambda _u, _b, _h: 409,
            sleep_fn=lambda _: None,
        )
        self.assertEqual(replay_status, 409)

    def test_deliver_callback_does_not_retry_400(self):
        calls = 0

        def bad_request(_u, _b, _h):
            nonlocal calls
            calls += 1
            return 400

        with self.assertRaises(RuntimeError):
            deliver_callback(
                "https://api.tailorfit.app/api/scans/SCN-123/complete",
                {"scanId": "SCN-123"},
                "secret",
                post_fn=bad_request,
                sleep_fn=lambda _: None,
            )
        self.assertEqual(calls, 1)


if __name__ == "__main__":
    unittest.main()
