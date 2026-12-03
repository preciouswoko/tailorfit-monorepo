import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from modal_body_scan import ScanDispatchRequest, build_estimate_payload, sign_payload


class TestModalBodyScan(unittest.TestCase):
    def test_sign_payload_deterministic(self):
        sig1 = sign_payload("1700000000", '{"a":1}', "secret-key")
        sig2 = sign_payload("1700000000", '{"a":1}', "secret-key")
        self.assertEqual(sig1, sig2)
        self.assertEqual(len(sig1), 64)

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


if __name__ == "__main__":
    unittest.main()
