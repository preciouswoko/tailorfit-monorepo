import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from modal_body_scan import (
    ScanDispatchRequest,
    build_estimate_payload,
    build_failure_payload,
    deliver_callback,
    sign_payload,
    validate_callback_url,
    verify_bearer_token,
)


class TestModalBodyScan(unittest.TestCase):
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

    def test_build_estimate_payload_honest_labels(self):
        req = ScanDispatchRequest(
            scan_id="SCN-123",
            user_id="USR-1",
            height_cm=175.0,
            front_image_url="https://example.com/front.jpg",
            side_image_url="https://example.com/side.jpg",
            callback_url="https://api.tailorfit.app/api/scans/SCN-123/complete",
        )
        res = build_estimate_payload(req)
        self.assertTrue(res["isEstimate"])
        self.assertIsNone(res["avatarGlbUrl"])
        self.assertEqual(res["method"], "height_ratio_estimate")
        self.assertEqual(res["scanId"], "SCN-123")

    def test_build_failure_payload(self):
        req = ScanDispatchRequest(
            scan_id="SCN-123",
            user_id="USR-1",
            height_cm=175.0,
            front_image_url="https://example.com/front.jpg",
            side_image_url="https://example.com/side.jpg",
            callback_url="https://api.tailorfit.app/api/scans/SCN-123/complete",
        )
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
