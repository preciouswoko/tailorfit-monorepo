"""TailorFit design ideas worker (T38) on Modal.

- `start_design_ideas` (CPU, FastAPI web endpoint): checks the bearer token, the callback
  URL and the photo and upload URLs, then queues the job and answers 202.
- `run_design_idea_job` (CPU): downloads the fabric photo into memory, finds its main
  colours and whether it is patterned, asks the GPU class for concept images when slots
  were requested, uploads them to the backend's pre-signed URLs, and sends one signed
  callback to /api/design-ideas/{ideaId}/complete.
- `FluxConcepts` (GPU): FLUX.1 [schnell] (Apache 2.0, free for commercial use) through
  diffusers, 4 steps per image. Weights are cached in a Modal volume. The backend only asks
  for concepts when DESIGN_CONCEPTS_ENABLED is on, so no GPU time is spent otherwise.

Privacy: the fabric photo stays in memory and is never written to disk or logged. No
customer details are sent to the worker.
"""
import io
import os
from typing import Optional

from fabric_design_ideas import (
    DesignIdeaJob,
    build_failure_payload,
    parse_job,
    run_design_idea_job as run_job,
)
from modal_body_scan import (
    deliver_callback,
    download_image_bytes,
    parse_allowed_image_hosts,
    validate_callback_target,
    validate_image_url,
    verify_bearer_token,
)

FLUX_MODEL_ID = os.environ.get("FLUX_MODEL_ID", "black-forest-labs/FLUX.1-schnell")
FLUX_STEPS = 4
FLUX_WIDTH = 768
FLUX_HEIGHT = 1024
MAX_UPLOAD_BYTES = 8 * 1024 * 1024


def validate_job_urls(job: DesignIdeaJob, allowed_origin: str, allowed_hosts: Optional[set[str]]) -> None:
    """Raises ValueError unless the callback is this idea's route on the API and every photo or upload URL is a safe public https URL."""
    validate_callback_target(job.callback_url, f"/api/design-ideas/{job.idea_id}/complete", allowed_origin)
    validate_image_url(job.fabric_image_url, allowed_hosts=allowed_hosts)
    for upload in job.concept_uploads:
        validate_image_url(upload.upload_url, allowed_hosts=allowed_hosts)


def upload_jpeg(url: str, data: bytes) -> None:
    """PUTs one concept image to its pre-signed URL (re-checked against SSRF on every call)."""
    if len(data) > MAX_UPLOAD_BYTES:
        raise ValueError("Concept image is too large.")
    allowed_hosts = parse_allowed_image_hosts(os.environ.get("ALLOWED_IMAGE_HOSTS"))
    safe_url = validate_image_url(url, allowed_hosts=allowed_hosts, resolve_host=True)
    import httpx

    with httpx.Client(timeout=60.0, follow_redirects=False) as client:
        resp = client.put(safe_url, content=data, headers={"Content-Type": "image/jpeg"})
        if resp.status_code // 100 != 2:
            raise RuntimeError(f"Upload failed with HTTP {resp.status_code}")


try:
    import modal
except ImportError:  # Allows running unit tests locally without modal installed
    modal = None


if modal is not None:
    try:
        from fastapi import Header
    except ImportError:  # fastapi only exists inside the Modal container
        def Header(default=None):
            return default

    app = modal.App("tailorfit-design-ideas")
    secrets = [modal.Secret.from_name("tailorfit-secrets")]

    # Both images carry the local modules: Modal imports this whole file in every
    # container, including the GPU one, so its top-level imports must resolve there too.
    local_sources = ("fabric_design_ideas", "modal_body_scan", "body_measurement_estimator", "weight_based_girths")

    cpu_image = (
        modal.Image.debian_slim(python_version="3.11")
        .pip_install("fastapi[standard]>=0.115.0", "httpx>=0.27.0", "pydantic>=2.7.0", "Pillow>=10.4.0")
        .add_local_python_source(*local_sources)
    )

    gpu_image = (
        modal.Image.debian_slim(python_version="3.11")
        .pip_install(
            "torch==2.5.1",
            "diffusers==0.31.0",
            "transformers==4.46.3",
            "accelerate==1.1.1",
            "sentencepiece==0.2.0",
            "protobuf==5.28.3",
            "Pillow>=10.4.0",
            "hf-transfer==0.1.8",
        )
        # hf-transfer makes the first ~24 GB weight download fit well inside the timeout.
        .env({"HF_HOME": "/cache/huggingface", "HF_HUB_ENABLE_HF_TRANSFER": "1"})
        .add_local_python_source(*local_sources)
    )
    weights = modal.Volume.from_name("tailorfit-flux-weights", create_if_missing=True)

    @app.cls(image=gpu_image, gpu="L40S", timeout=600, scaledown_window=120, volumes={"/cache": weights}, secrets=secrets)
    class FluxConcepts:
        @modal.enter()
        def load(self):
            import torch
            from diffusers import FluxPipeline

            self.pipe = FluxPipeline.from_pretrained(FLUX_MODEL_ID, torch_dtype=torch.bfloat16).to("cuda")
            # Persist the downloaded weights now, so a later failure or timeout in this
            # container doesn't force the next cold start to download them again.
            weights.commit()
            # Decode the VAE in slices for memory headroom on the 48 GB L40S.
            self.pipe.vae.enable_slicing()

        @modal.method()
        def generate(self, prompts: list) -> dict:
            """Draws one JPEG per (slot, prompt), with a fixed seed per slot so results are repeatable."""
            import torch

            images = {}
            for slot, prompt in prompts:
                with torch.inference_mode():
                    image = self.pipe(
                        prompt,
                        num_inference_steps=FLUX_STEPS,
                        guidance_scale=0.0,
                        max_sequence_length=256,
                        width=FLUX_WIDTH,
                        height=FLUX_HEIGHT,
                        generator=torch.Generator("cuda").manual_seed(1000 + int(slot)),
                    ).images[0]
                buffer = io.BytesIO()
                image.save(buffer, format="JPEG", quality=88)
                images[int(slot)] = buffer.getvalue()
            return images

    @app.function(image=cpu_image, cpu=1.0, memory=1024, timeout=900, secrets=secrets)
    def run_design_idea_job(job_data: dict) -> dict:
        hmac_secret = os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", "")
        if not hmac_secret:
            raise RuntimeError("MODAL_WEBHOOK_HMAC_SECRET not set")
        job = parse_job(job_data)
        allowed_hosts = parse_allowed_image_hosts(os.environ.get("ALLOWED_IMAGE_HOSTS"))

        def generate(prompts):
            return FluxConcepts().generate.remote(prompts)

        try:
            payload = run_job(
                job,
                fetch_fn=lambda url: download_image_bytes(url, allowed_hosts=allowed_hosts),
                generate_fn=generate,
                upload_fn=upload_jpeg,
            )
        except Exception:
            payload = build_failure_payload(job, "Design idea processing failed.")
        deliver_callback(job.callback_url, payload, hmac_secret)
        return {"ideaId": job.idea_id, "status": payload["status"], "concepts": len(payload["concepts"])}

    @app.function(image=cpu_image, cpu=1.0, timeout=60, secrets=secrets)
    @modal.fastapi_endpoint(method="POST")
    def start_design_ideas(body: dict, authorization: Optional[str] = Header(None)):
        from fastapi import HTTPException
        from fastapi.responses import JSONResponse

        if not verify_bearer_token(authorization, os.environ.get("MODAL_API_TOKEN", "")):
            raise HTTPException(status_code=401, detail="Unauthorized worker request")
        if not os.environ.get("MODAL_WEBHOOK_HMAC_SECRET", ""):
            raise HTTPException(status_code=503, detail="MODAL_WEBHOOK_HMAC_SECRET not set")
        allowed_origin = os.environ.get("ALLOWED_CALLBACK_ORIGIN") or os.environ.get("API_PUBLIC_URL", "")
        if not allowed_origin.strip():
            raise HTTPException(status_code=503, detail="ALLOWED_CALLBACK_ORIGIN not set")

        try:
            job = parse_job(body)
            validate_job_urls(job, allowed_origin, parse_allowed_image_hosts(os.environ.get("ALLOWED_IMAGE_HOSTS")))
        except (ValueError, TypeError) as exc:
            raise HTTPException(status_code=400, detail=str(exc))

        run_design_idea_job.spawn(body)
        return JSONResponse(status_code=202, content={"ideaId": job.idea_id, "status": "Accepted"})
