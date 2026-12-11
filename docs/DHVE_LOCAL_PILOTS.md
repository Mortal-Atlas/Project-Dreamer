# Local vocal and grasping pilots

## Mentor speech rendering

The two CPU engines each rendered the same three held sentences at reference speed and 85% tempo. Each engine ran in its own process with a 250 MiB available-memory floor. Kokoro used an INT8 ONNX export with two CPU threads and `af_heart`. Piper used the LJ Speech medium voice and the default ONNX Runtime CPU configuration. The voices and quantization differ. This is a local configuration comparison, with no population-level claim about intelligibility or preference.

| Engine | Cold model load | Median synthesis per line | Median real-time factor | Peak process working set | Offline recognition |
|---|---:|---:|---:|---:|---:|
| Kokoro-82M INT8 via kokoro-onnx 0.6.1 | 1.060 s | 0.747 s | 0.304 | 280.8 MiB | 1 edit in 48 words |
| Piper 1.9.0 with LJ Speech medium | 0.681 s | 0.051 s | 0.020 | 205.5 MiB | 1 edit in 48 words |

Both reference-rate conditions had zero edits in 24 words. The 85% conditions each had one substitution. Kokoro produced zero clipped samples and Piper six across the pilot. Vosk small English supplied the recognition proxy. Tempo was the only expressive control tested. Human listening, affect recognition, and body-driven respiratory, fatigue and soreness controls remain open. Decoding a WAV by an external recognizer measures intelligibility under that recognizer. Dreamer's encoded phoneme delivery, recognition, semantic comprehension and independent Squire speech production are separate experimental outcomes. [Kokoro model card](https://huggingface.co/hexgrad/Kokoro-82M/tree/f3ff3571791e39611d31c381e3a41a3af07b4987) · [INT8 export](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.0) · [Piper](https://github.com/OHF-Voice/piper1-gpl) · [LJ Speech voice card](https://huggingface.co/rhasspy/piper-voices/blob/main/en/en_US/ljspeech/medium/MODEL_CARD) · [Vosk models](https://alphacephei.com/vosk/models)

Unity 6000.3.19f1 also ran the existing production `PiperLocalOpenSource` renderer with Piper 1.9.0 and the same test voice for both adult seats. The supervisor and watchdog passed `A_MentorSpeech` in 8.50 seconds with two completed playbacks, two hearing events, zero synthesis failures and final RMS 0.118. The later readout still showed zero comprehension events. This branch improves Piper's process timeout and includes model and configuration file identities in its cache key. The installed GPL-3.0-or-later distribution can be labeled via `DREAMER_PIPER_LICENSE`. Kokoro ran in the isolated pilot. Local Unity evidence is under `Logs/dhve-piper-live`.

Metadata and JSON verification passed, along with 417 Release .NET tests on the protected-main-based branch. The four-agent 16×16 headless benchmark measured 7,675.6 ticks/s.

The WAVs and trial rows are in the local `Logs/dhve-cpu-pilot` directory. To repeat, install `kokoro-onnx==0.6.1`, `piper-tts==1.9.0`, `vosk==0.3.45` and `psutil==7.2.2` in a Python 3.11 environment. Place the matching assets in a directory. Use names `kokoro-v1.0.int8.onnx`, `voices-v1.0.bin`, `ljspeech-en_US-ljspeech-medium.onnx`, its adjacent `.onnx.json`, and the extracted `vosk-model-small-en-us-0.15` directory. Run `python tools/vocal_pilot.py MODE ASSETS OUTPUT` sequentially with `kokoro`, `piper` and `recognize`.

## Bounded language realization

The smaller installed `qwen3.5:4b` model received one fixed simulated observation and a preselected communicative intent. The request used a 512-token context and a 32-token output cap, disabled thinking, unloaded the runner after the request, and used GPU offload because the host had about 1.1 GiB available RAM. The cold request took 21.13 seconds, including 20.59 seconds of loading. It preserved the supplied rain fact but narrated Marie's intention in third person instead of speaking as Marie. This counts as a failed realization under the requested one-sentence dialogue contract. No generated text was passed to the household. [Ollama model card](https://ollama.com/library/qwen3.5:4b)

## Isolated robotic grasp reference

The MuJoCo 4.1.0 CPU pilot applied opposing pad forces to a free 120 g block for one simulated second. With coefficient 0.9 and 4 N commanded per pad, the block remained 0.215 m above the floor. Lowering the coefficient to 0.05 or the force to 0.25 N led to a drop in both controls, even though the pads contacted the block. The retained trial measured a 1.49 N peak normal on an individual contact point and 2.72 mm maximum pad penetration. Contact force, joint motor force and retention are distinct observations. This scripted simulation provides a reference experiment for a later Unity contact comparison. Run `python tools/mujoco_grip_pilot.py OUTPUT.json` with `mujoco==4.1.0`. [MuJoCo source](https://github.com/google-deepmind/mujoco)
