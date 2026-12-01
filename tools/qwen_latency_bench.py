# Latency outline for local Ollama. Do not run this from CI.
# qwen2.5:3b is treated as research-license for this non-distributed proof of concept.
# Confirm that model card before any distribution. This script does not download weights.

"""Time one short prompt on qwen2.5 0.5b, 1.5b, 3b, and 7b.

Usage, on a machine that already has the models:
    ollama pull qwen2.5:0.5b
    ollama pull qwen2.5:1.5b
    ollama pull qwen2.5:3b
    ollama pull qwen2.5:7b
    python tools/qwen_latency_bench.py
"""

MODELS = ("qwen2.5:0.5b", "qwen2.5:1.5b", "qwen2.5:3b", "qwen2.5:7b")


def main():
    raise SystemExit("outline only: not run in the cloud")


if __name__ == "__main__":
    main()
