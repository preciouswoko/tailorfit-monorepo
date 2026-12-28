# Self-hosted body-scan worker (scan_server.py) for the single free staging server (T44b).
# Multi-arch: builds on the Oracle Ampere (arm64) server and on x86_64. Not published to the host;
# the API reaches it on the compose network at http://scan:8000/process_scan.
FROM python:3.11-slim

RUN apt-get update \
    && apt-get install -y --no-install-recommends libgl1 libegl1 libgles2 libglib2.0-0 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY requirements-worker.txt ./
RUN pip install --no-cache-dir -r requirements-worker.txt

COPY body_measurement_estimator.py tailoring_measurements.py weight_based_girths.py scan_logging.py modal_body_scan.py scan_server.py ./
RUN mkdir -p /models \
    && python -c "import urllib.request, body_measurement_estimator as b; urllib.request.urlretrieve(b.POSE_MODEL_URL, b.DEFAULT_POSE_MODEL_PATH)"

RUN useradd --system --uid 10001 scan
USER scan

EXPOSE 8000
HEALTHCHECK --interval=30s --timeout=5s --retries=3 \
    CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8000/health', timeout=4)"
CMD ["uvicorn", "scan_server:app", "--host", "0.0.0.0", "--port", "8000", "--workers", "1"]
