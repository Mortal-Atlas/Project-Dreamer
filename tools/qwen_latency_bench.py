# Optional latency check for a local Ollama. Exits quietly when nothing is listening.
# qwen2.5:3b is research-license for a non-distributed proof of concept.
# This script does not download weights.

"""Time one short /api/chat prompt. Prints nothing and exits 0 if Ollama is down.

Usage, on a machine that already has the model:
    python tools/qwen_latency_bench.py
"""

import json
import time
import urllib.error
import urllib.request

ENDPOINT = "http://127.0.0.1:11434/api/chat"
MODEL = "qwen2.5:7b"


def main():
    body = json.dumps({
        "model": MODEL,
        "messages": [{"role": "user", "content": "Say hello in one short sentence."}],
        "stream": False,
    }).encode("utf-8")
    request = urllib.request.Request(ENDPOINT, data=body, headers={"Content-Type": "application/json"})
    started = time.perf_counter()
    try:
        with urllib.request.urlopen(request, timeout=3) as response:
            payload = response.read()
    except (urllib.error.URLError, TimeoutError, OSError):
        print("ollama not running")
        return
    elapsed = (time.perf_counter() - started) * 1000.0
    text = payload.decode("utf-8", errors="replace")
    print("model %s  %.1f ms  %d bytes" % (MODEL, elapsed, len(text)))


if __name__ == "__main__":
    main()
