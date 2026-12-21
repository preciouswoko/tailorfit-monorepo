import os
import sys
import threading
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from modal_body_scan import ScanDispatchRequest
from scan_server import ScanJobRunner, check_scan_request

ENV = {
    "MODAL_API_TOKEN": "worker-token",
    "MODAL_WEBHOOK_HMAC_SECRET": "hmac-secret",
    "API_PUBLIC_URL": "http://api:8080",
}


def _req(scan_id: str = "SCN-1", callback_url: str = "http://api:8080/api/scans/SCN-1/complete") -> ScanDispatchRequest:
    return ScanDispatchRequest(
        scan_id=scan_id,
        user_id="USR-1",
        height_cm=170.0,
        front_image_url="https://acct.r2.cloudflarestorage.com/scans/front.jpg?sig=a",
        side_image_url="https://acct.r2.cloudflarestorage.com/scans/side.jpg?sig=b",
        callback_url=callback_url,
    )


class TestCheckScanRequest(unittest.TestCase):
    def test_accepts_a_valid_job_for_the_internal_api_origin(self):
        status, body = check_scan_request(_req(), "Bearer worker-token", ENV)
        self.assertEqual(status, 202)
        self.assertEqual(body, {"scanId": "SCN-1", "status": "Accepted"})

    def test_rejects_a_missing_or_wrong_token(self):
        self.assertEqual(check_scan_request(_req(), None, ENV)[0], 401)
        self.assertEqual(check_scan_request(_req(), "Bearer nope", ENV)[0], 401)
        self.assertEqual(check_scan_request(_req(), "Bearer worker-token", {**ENV, "MODAL_API_TOKEN": ""})[0], 401)

    def test_fails_closed_without_the_hmac_secret_or_callback_origin(self):
        self.assertEqual(check_scan_request(_req(), "Bearer worker-token", {**ENV, "MODAL_WEBHOOK_HMAC_SECRET": ""})[0], 503)
        self.assertEqual(check_scan_request(_req(), "Bearer worker-token", {**ENV, "API_PUBLIC_URL": ""})[0], 503)

    def test_rejects_a_callback_to_another_host_or_scan(self):
        evil = _req(callback_url="http://evil.example/api/scans/SCN-1/complete")
        self.assertEqual(check_scan_request(evil, "Bearer worker-token", ENV)[0], 400)
        other = _req(callback_url="http://api:8080/api/scans/SCN-2/complete")
        self.assertEqual(check_scan_request(other, "Bearer worker-token", ENV)[0], 400)

    def test_rejects_private_image_hosts(self):
        req = _req()
        req.front_image_url = "https://169.254.169.254/latest/meta-data"
        self.assertEqual(check_scan_request(req, "Bearer worker-token", ENV)[0], 400)


class TestScanJobRunner(unittest.TestCase):
    def test_runs_the_job_with_the_hmac_secret(self):
        done = threading.Event()
        seen = {}

        def execute(req, secret, traceparent=None):
            seen.update(scan_id=req.scan_id, secret=secret, traceparent=traceparent)
            done.set()
            return {}

        runner = ScanJobRunner(lambda: "hmac-secret", execute=execute)
        self.assertTrue(runner.submit(_req(), "00-trace"))
        self.assertTrue(done.wait(5))
        runner.shutdown()
        self.assertEqual(seen, {"scan_id": "SCN-1", "secret": "hmac-secret", "traceparent": "00-trace"})

    def test_refuses_jobs_when_the_queue_is_full_and_frees_slots_after(self):
        release = threading.Event()

        def execute(req, secret, traceparent=None):
            release.wait(5)
            return {}

        runner = ScanJobRunner(lambda: "s", max_workers=1, max_pending=2, execute=execute)
        self.assertTrue(runner.submit(_req("A")))
        self.assertTrue(runner.submit(_req("B")))
        self.assertFalse(runner.submit(_req("C")))
        release.set()
        runner.shutdown()
        self.assertTrue(runner._slots.acquire(blocking=False))

    def test_a_failing_callback_does_not_leak_a_slot(self):
        def execute(req, secret, traceparent=None):
            raise RuntimeError("callback failed")

        runner = ScanJobRunner(lambda: "s", max_pending=1, execute=execute)
        self.assertTrue(runner.submit(_req()))
        runner.shutdown()
        self.assertTrue(runner._slots.acquire(blocking=False))


if __name__ == "__main__":
    unittest.main()
