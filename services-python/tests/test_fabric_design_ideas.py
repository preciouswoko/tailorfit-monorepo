import os
import sys
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
from fabric_design_ideas import (  # noqa: E402
    FabricAnalysis,
    FabricImageError,
    analyse_fabric_pixels,
    build_concept_prompt,
    describe_fabric,
    name_colour,
    parse_job,
    run_design_idea_job,
)
from modal_design_ideas import validate_job_urls  # noqa: E402

OXBLOOD = (74, 20, 36)
GOLD = (212, 175, 55)
SIZE = 16


def solid(colour):
    return [colour] * (SIZE * SIZE), SIZE, SIZE


def stripes(a, b, width=2):
    return [a if (x // width) % 2 == 0 else b for _ in range(SIZE) for x in range(SIZE)], SIZE, SIZE


def job_data(**overrides):
    data = {
        "idea_id": "DID-1234567890AB",
        "fabric_image_url": "https://storage.example.com/get/fabric.jpg",
        "garment": "an elegant gown",
        "details": ["for a wedding", "with long sleeves"],
        "concept_uploads": [
            {"slot": 1, "upload_url": "https://storage.example.com/put/1.jpg"},
            {"slot": 2, "upload_url": "https://storage.example.com/put/2.jpg"},
        ],
        "callback_url": "https://api.tailorfit.example/api/design-ideas/DID-1234567890AB/complete",
    }
    data.update(overrides)
    return data


class FabricAnalysisTests(unittest.TestCase):
    def test_a_solid_fabric_has_one_colour_and_is_solid(self):
        result = analyse_fabric_pixels(*solid(OXBLOOD))
        self.assertEqual(result.colours, ["#4A1424"])
        self.assertEqual(result.pattern, "Solid")

    def test_stripes_are_patterned_with_both_colours_most_dominant_first(self):
        pixels, w, h = stripes(OXBLOOD, GOLD)
        result = analyse_fabric_pixels(pixels, w, h)
        self.assertEqual(result.pattern, "Patterned")
        self.assertEqual(sorted(result.colours), ["#4A1424", "#D4AF37"])

    def test_tiny_specks_are_not_listed_as_colours(self):
        pixels, w, h = solid(OXBLOOD)
        pixels = list(pixels)
        pixels[0] = (255, 255, 255)
        self.assertEqual(analyse_fabric_pixels(pixels, w, h).colours, ["#4A1424"])

    def test_bad_dimensions_are_refused(self):
        with self.assertRaises(FabricImageError):
            analyse_fabric_pixels([OXBLOOD], 2, 2)

    def test_colours_get_plain_names_for_prompts(self):
        self.assertEqual(name_colour("#4A1424"), "oxblood")
        self.assertEqual(describe_fabric(FabricAnalysis(["#4A1424", "#D4AF37"], "Patterned")), "oxblood and gold patterned fabric")


class PromptTests(unittest.TestCase):
    def test_each_slot_gets_a_different_style_with_the_answers_and_fabric(self):
        analysis = FabricAnalysis(["#4A1424"], "Solid")
        first = build_concept_prompt("an elegant gown", ["for a wedding"], analysis, 1)
        second = build_concept_prompt("an elegant gown", ["for a wedding"], analysis, 2)
        self.assertIn("an elegant gown made from oxblood solid fabric", first)
        self.assertIn("for a wedding", first)
        self.assertNotEqual(first, second)


class ParseJobTests(unittest.TestCase):
    def test_a_valid_job_parses(self):
        job = parse_job(job_data())
        self.assertEqual(job.idea_id, "DID-1234567890AB")
        self.assertEqual([u.slot for u in job.concept_uploads], [1, 2])

    def test_bad_input_is_refused(self):
        for bad in (
            job_data(idea_id="../etc"),
            job_data(garment=""),
            job_data(details=["x"] * 6),
            job_data(concept_uploads=[{"slot": 5, "upload_url": "https://a.example/x"}]),
            job_data(concept_uploads=[{"slot": 1, "upload_url": "https://a"}, {"slot": 1, "upload_url": "https://b"}]),
        ):
            with self.assertRaises(ValueError):
                parse_job(bad)

    def test_callback_must_be_this_ideas_route_and_urls_must_be_public_https(self):
        origin = "https://api.tailorfit.example"
        validate_job_urls(parse_job(job_data()), origin, None)
        other_idea = job_data(callback_url="https://api.tailorfit.example/api/design-ideas/DID-OTHER/complete")
        with self.assertRaises(ValueError):
            validate_job_urls(parse_job(other_idea), origin, None)
        private_upload = job_data(concept_uploads=[{"slot": 1, "upload_url": "https://127.0.0.1/put"}])
        with self.assertRaises(ValueError):
            validate_job_urls(parse_job(private_upload), origin, None)
        with self.assertRaises(ValueError):
            validate_job_urls(parse_job(job_data()), origin, {"r2.cloudflarestorage.com"})


class RunJobTests(unittest.TestCase):
    def setUp(self):
        self.uploaded = {}

    def run_job(self, data=None, generate=None, upload=None, decode=None):
        return run_design_idea_job(
            parse_job(data or job_data()),
            fetch_fn=lambda url: b"photo",
            decode_fn=decode or (lambda _: stripes(OXBLOOD, GOLD)),
            generate_fn=generate,
            upload_fn=upload or (lambda url, data: self.uploaded.__setitem__(url, data)),
        )

    def test_analysis_and_concepts_are_reported_with_their_prompts(self):
        payload = self.run_job(generate=lambda prompts: {slot: b"jpeg" for slot, _ in prompts})
        self.assertEqual(payload["status"], "Completed")
        self.assertEqual(payload["fabricPattern"], "Patterned")
        self.assertEqual([c["slot"] for c in payload["concepts"]], [1, 2])
        self.assertIn("for a wedding", payload["concepts"][0]["prompt"])
        self.assertEqual(payload["model"], "FLUX.1-schnell")
        self.assertEqual(len(self.uploaded), 2)

    def test_no_slots_means_analysis_only_and_no_gpu_call(self):
        def generate(_):
            raise AssertionError("generator must not run")

        payload = self.run_job(data=job_data(concept_uploads=[]), generate=generate)
        self.assertEqual(payload["concepts"], [])
        self.assertIsNone(payload["model"])
        self.assertEqual(len(payload["fabricColours"]), 2)

    def test_a_generator_failure_keeps_the_analysis(self):
        def generate(_):
            raise RuntimeError("GPU unavailable")

        payload = self.run_job(generate=generate)
        self.assertEqual(payload["status"], "Completed")
        self.assertEqual(payload["concepts"], [])
        self.assertIn("could not be generated", payload["errorMessage"])

    def test_a_failed_upload_is_left_out_and_reported(self):
        def upload(url, data):
            if url.endswith("2.jpg"):
                raise RuntimeError("403")
            self.uploaded[url] = data

        payload = self.run_job(generate=lambda prompts: {slot: b"jpeg" for slot, _ in prompts}, upload=upload)
        self.assertEqual([c["slot"] for c in payload["concepts"]], [1])
        self.assertIn("1 concept image", payload["errorMessage"])

    def test_an_unreadable_photo_fails_the_job(self):
        def decode(_):
            raise FabricImageError("Fabric photo could not be read. Please take another photo.")

        payload = self.run_job(decode=decode)
        self.assertEqual(payload["status"], "Failed")
        self.assertIn("could not be read", payload["errorMessage"])


if __name__ == "__main__":
    unittest.main()
