"""Local CPU synthesis and offline intelligibility pilot for Dreamer Mentor renderers."""
import argparse
import json
from pathlib import Path
import re
import threading
import time
import wave

import numpy as np
import psutil


UTTERANCES = (
    "The blue cup is on the kitchen table.",
    "Please hold the rail while I move the chair.",
    "I heard the rain outside before breakfast.",
)
MIN_AVAILABLE_BYTES = 250 * 1024 * 1024


def guard_memory(stop):
    while not stop.is_set():
        if psutil.virtual_memory().available < MIN_AVAILABLE_BYTES:
            import os
            print("Aborting vocal pilot: available memory fell below 250 MiB.", flush=True)
            os._exit(2)
        stop.wait(.2)


def render(engine, root, out, speaker=None):
    started = time.perf_counter()
    if engine == "kokoro":
        import onnxruntime as ort
        import espeakng_loader
        from kokoro_onnx import Kokoro
        from kokoro_onnx.config import EspeakConfig

        options = ort.SessionOptions()
        options.intra_op_num_threads = 2
        options.inter_op_num_threads = 1
        session = ort.InferenceSession(
            str(root / "kokoro-v1.0.int8.onnx"), options, providers=["CPUExecutionProvider"]
        )
        voice = Kokoro.from_session(session, str(root / "voices-v1.0.bin"),
            espeak_config=EspeakConfig(lib_path=espeakng_loader.get_library_path(),
                                       data_path=espeakng_loader.get_data_path()))

        def synthesize(text, tempo, path):
            samples, rate = voice.create(text, voice="am_michael" if speaker == "merlin" else "af_heart",
                                         speed=tempo)
            save_pcm(path, np.clip(samples * 32767, -32768, 32767).astype("<i2"), rate)
    else:
        from piper_tts import PiperVoice, SynthesisConfig
        model = root / ("en_US-ryan-medium.onnx" if speaker == "merlin" else
                        "en_US-ljspeech-medium.onnx" if speaker == "marie" else
                        "ljspeech-en_US-ljspeech-medium.onnx")
        voice = PiperVoice.load(model, use_cuda=False)

        def synthesize(text, tempo, path):
            with wave.open(str(path), "wb") as file:
                voice.synthesize_wav(text, file, syn_config=SynthesisConfig(length_scale=1 / tempo))

    load_seconds = time.perf_counter() - started
    stem = f"{engine}-{speaker}" if speaker else engine
    rows = []
    for label, tempo in (("reference", 1.0), ("slower", .85)):
        for i, text in enumerate(UTTERANCES):
            path = out / f"{stem}-{label}-{i}.wav"
            started = time.perf_counter()
            synthesize(text, tempo, path)
            elapsed = time.perf_counter() - started
            with wave.open(str(path), "rb") as file:
                audio_seconds = file.getnframes() / file.getframerate()
                pcm = np.frombuffer(file.readframes(file.getnframes()), dtype="<i2")
            rms = np.sqrt(np.mean((pcm.astype(np.float64) / 32768) ** 2))
            rows.append(dict(text=text, file=path.name, condition=label, elapsed_s=elapsed,
                             audio_s=audio_seconds, real_time_factor=elapsed / audio_seconds,
                             rms=float(rms), clipped_samples=int(np.count_nonzero(
                                 (pcm == -32768) | (pcm == 32767)))))
    memory = psutil.Process().memory_info()
    (out / f"{stem}.json").write_text(json.dumps(dict(
        load_seconds=load_seconds, peak_rss_mib=memory.peak_wset / 1024**2,
        samples=rows), indent=2), encoding="utf-8")


def save_pcm(path, samples, rate):
    with wave.open(str(path), "wb") as file:
        file.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        file.writeframes(samples.tobytes())


def words(text):
    return re.findall(r"[a-z]+", text.lower())


def edit_distance(reference, hypothesis):
    row = list(range(len(hypothesis) + 1))
    for i, left in enumerate(reference, 1):
        next_row = [i]
        for j, right in enumerate(hypothesis, 1):
            next_row.append(min(next_row[-1] + 1, row[j] + 1, row[j - 1] + (left != right)))
        row = next_row
    return row[-1]


def recognize(root, out):
    from vosk import KaldiRecognizer, Model, SetLogLevel

    SetLogLevel(-1)
    model = Model(str(root / "vosk-model-small-en-us-0.15"))
    results = []
    for name in ("kokoro", "piper"):
        for sample in json.loads((out / f"{name}.json").read_text(encoding="utf-8"))["samples"]:
            with wave.open(str(out / sample["file"]), "rb") as file:
                recognizer = KaldiRecognizer(model, file.getframerate())
                pcm = file.readframes(file.getnframes())
            segments = []
            for start in range(0, len(pcm), 8000):
                if recognizer.AcceptWaveform(pcm[start:start + 8000]):
                    segments.append(json.loads(recognizer.Result())["text"])
            segments.append(json.loads(recognizer.FinalResult())["text"])
            heard = " ".join(words(" ".join(segments)))
            reference = words(sample["text"])
            results.append(dict(file=sample["file"], heard=heard,
                                errors=edit_distance(reference, words(heard)), words=len(reference)))
    (out / "recognition.json").write_text(json.dumps(results, indent=2), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("kokoro", "piper", "recognize"))
    parser.add_argument("assets", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--speaker", choices=("merlin", "marie"))
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    stop = threading.Event()
    if psutil.virtual_memory().available < MIN_AVAILABLE_BYTES:
        parser.error("available memory is below 250 MiB")
    threading.Thread(target=guard_memory, args=(stop,), daemon=True).start()
    try:
        if args.mode == "recognize":
            recognize(args.assets, args.output)
        else:
            render(args.mode, args.assets, args.output, args.speaker)
    finally:
        stop.set()
