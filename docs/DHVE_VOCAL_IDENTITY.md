# Individual Mentor and Squire voices

| Individual | Kokoro voice | Piper model | Source terms |
| --- | --- | --- | --- |
| Merlin | `am_michael` | `en_US-ryan-medium` | Kokoro's model card lists Apache 2.0. The Piper Ryan card at `ae9d835` identifies CC BY-NC-SA 4.0 training data. The Ryan pilot and workstation configuration are local and noncommercial. |
| Marie | `af_heart` | `en_US-ljspeech-medium` | Kokoro's model card lists Apache 2.0. The Piper LJ Speech card identifies the public-domain LJ Speech dataset. |

[Kokoro model and license](https://huggingface.co/hexgrad/Kokoro-82M) · [Kokoro voice list](https://huggingface.co/hexgrad/Kokoro-82M/blob/3354499842599bdc250728ef7ddda928977e3705/VOICES.md) · [Ryan voice card](https://huggingface.co/rhasspy/piper-voices/blob/ae9d835/en/en_US/ryan/medium/MODEL_CARD) · [LJ Speech voice card](https://huggingface.co/rhasspy/piper-voices/blob/main/en/en_US/ljspeech/medium/MODEL_CARD)

The Windows Unity player looks for `kokoro-v1.0.int8.onnx`, `voices-v1.0.bin`, and `kokoro_render.py` in `Application.persistentDataPath/DHVE`. Install the Python 3.11 environment with `kokoro-onnx==0.6.1` and `piper-tts==1.9.0` in `%LOCALAPPDATA%/Dreamer/DHVE/runtime`. Keeping executables outside Windows' LocalLow folder lets the eSpeak phonemizer use the normal temporary directory. Piper expects each named ONNX model and adjacent JSON configuration in `Application.persistentDataPath/DHVE`, or paths via the existing `DREAMER_PIPER_*_MODEL` variables. Set `DREAMER_MENTOR_TTS=piper` to prefer Piper when both renderers are installed. Piper 1.9.0 uses GPL-3.0-or-later. [Piper engine](https://github.com/OHF-Voice/piper1-gpl) · [Kokoro ONNX assets](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.0)

The named voice bindings use the existing gender and voice-profile fields. Piper validates the expected model name and configuration for the requested speaker. Cache identity includes the speaker profile, backend, model source and quantized render cadence. The read model derives the person's vocal traits from saved biological sex, birth seed and current anatomy. The household checkpoint saves vocal condition and the learner's current articulatory command. Earlier checkpoints load with the baseline vocal condition. Respiration comes from saved physiology for Squires and the initialized adult baseline for Mentors. The articulated renderer uses the resulting pitch range, tract size, vocal effort and expressive contour. Neural rendering uses the assigned voice and cadence. Squires retain their articulatory development path, including cries and babbling.

## Matched CPU samples

Median process synthesis latency and median voiced fundamental frequency across three matched reference-tempo sentences are below. The pitch column uses an autocorrelation estimate on voiced frames. These are acoustic measurements. Perceived voice quality and affect require listening trials.

| Renderer and speaker | Median synthesis | Peak working set | Median fundamental frequency |
| --- | ---: | ---: | ---: |
| Kokoro Merlin | 1.012 s | 298.5 MiB | 117 Hz |
| Kokoro Marie | 0.770 s | 282.5 MiB | 194 Hz |
| Piper Merlin | 0.046 s | 206.3 MiB | 145 Hz |
| Piper Marie | 0.063 s | 205.7 MiB | 187 Hz |

The individual WAVs and measurements are under local `Logs/dhve-individual`. Use `tools/vocal_pilot.py` with `--speaker merlin` or `--speaker marie` against the local assets to reproduce the matched sentences.

## December 11 recovery verification

All 24 matched WAVs decoded completely in the recovery backup. The preserved cold Kokoro run attributed `am_michael` to Merlin and `af_heart` to Marie on distinct cache paths. After recovery the persistent supervisor and watchdog passed again in 5.54 seconds with two completed playbacks, two hearing events and two cache hits. A fresh in-memory checkpoint from that Unity run restored all four speakers' sex, reference pitch, fatigue and articulatory pitch. Evidence is in `Logs/dhve-recovery-kokoro`. The earlier failed direct renderer launch traced to the executable running from Windows LocalLow and is retained in `Logs/dhve-kokoro-identities`.

Ryan's training-data terms restrict commercial use and impose conditions on redistribution. The recovered samples are evidence from the interrupted work. Live Ryan playback and release clearance remain pending under the owner directive. [CC BY-NC-SA 4.0 terms](https://creativecommons.org/licenses/by-nc-sa/4.0/)
