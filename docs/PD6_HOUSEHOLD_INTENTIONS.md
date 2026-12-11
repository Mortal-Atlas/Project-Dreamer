# Household intentions and audible turns

This increment replaces the rotating Mentor dialogue table with authored wording selected from each adult's current household intention. The next adult waits for the current audio interval to finish. Sleep preparation and measured separation beyond four metres suppress conversation. The checkpoint's existing reply field retains the last topic cue so the same intention can give way to silence after restore. Learners still receive the emitted phonemes through the existing acoustic path.

Unity 6000.3.19f1 passed the standalone `A_MentorSpeech` runtime supervisor stage in 7.02 wall seconds. The stage measured two synthesized utterances, two completed playbacks, two learner-hearing events, zero synthesis failures and final RMS of 0.089. Local evidence is under `Logs/pd6-context-speech`. This measures the existing playback and hearing path. General conversational memory, individual language development, independent daily interests and an ARK intent adapter remain open.

The final metadata and JSON gate passed with 422 Release .NET tests. The four-agent, 16×16 headless benchmark measured 7,298.0 ticks/s. This run captures throughput on the current workstation.

The host has `qwen3.5:4b` (3.3 GB on disk, Q4_K_M) and `qwen2.5-coder:7b` (4.7 GB on disk). The smaller model is the first local candidate for realizing an already selected intent under a bounded CPU evaluation. Neither model ran in this increment. Speaker selection, intentions and memories belong to the simulation.

The earlier Phase II DHVE directive is available. Kokoro-82M is a CPU-first Mentor rendering candidate alongside the existing Piper adapter. Its weights and voice assets need a measured local synthesis run. The existing articulatory and learner acoustic-feedback path is the reference for body-owned speech. The workstation's 8,188 MiB GPU is below the published OpenPI inference requirement of more than 8 GB, so no checkpoint inference ran. [Kokoro model card](https://huggingface.co/hexgrad/Kokoro-82M/tree/f3ff3571791e39611d31c381e3a41a3af07b4987) · [OpenPI requirements](https://github.com/Physical-Intelligence/openpi)
