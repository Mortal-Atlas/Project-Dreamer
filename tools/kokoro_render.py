"""Render one local Mentor utterance from UTF-8 stdin for Dreamer's speech queue."""
import argparse
import sys
import wave

import espeakng_loader
import numpy as np
import onnxruntime as ort
from kokoro_onnx import Kokoro
from kokoro_onnx.config import EspeakConfig


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model")
    parser.add_argument("voices")
    parser.add_argument("voice", choices=("am_michael", "af_heart"))
    parser.add_argument("cadence", type=float)
    parser.add_argument("output")
    args = parser.parse_args()

    options = ort.SessionOptions()
    options.intra_op_num_threads = 2
    options.inter_op_num_threads = 1
    session = ort.InferenceSession(args.model, options, providers=["CPUExecutionProvider"])
    renderer = Kokoro.from_session(session, args.voices, espeak_config=EspeakConfig(
        lib_path=espeakng_loader.get_library_path(), data_path=espeakng_loader.get_data_path()))
    text = sys.stdin.buffer.read().decode("utf-8").strip()
    pcm, rate = renderer.create(text, voice=args.voice, speed=args.cadence)
    with wave.open(args.output, "wb") as output:
        output.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        output.writeframes(np.clip(pcm * 32767, -32768, 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    main()
