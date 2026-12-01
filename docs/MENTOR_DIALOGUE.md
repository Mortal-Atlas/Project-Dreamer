# Mentor dialogue

Mentors and visitors can ask a local Ollama server for a line. The sim tick does not wait. If the reply is late or fails the fidelity check, the mentor says a scripted line instead. No model is downloaded by this commit.

## Setup

Install Ollama, then pull the models you intend to load. Keep one model loaded at a time.

```bash
ollama pull qwen2.5:7b
ollama pull qwen2.5:1.5b
```

The default endpoint is `http://localhost:11434` and the default model is `qwen2.5:7b`. Both are fields on `MentorDialogue`. When the last frame time is above 20 ms, the next request asks for `qwen2.5:1.5b` instead. Optional timing models:

```bash
ollama pull qwen2.5:0.5b
ollama pull qwen2.5:3b
```

`qwen2.5:3b` is treated as research-license for this non-distributed proof of concept. The model card was not re-opened for this commit. Confirm it before any distribution. `tools/qwen_latency_bench.py` only names the four sizes. It was not run.

## What the tick does

`Ask` either escalates or calls `BeginChat` and returns. `Poll` reads a finished reply. `OllamaHttpClient` posts `/api/generate` on a background task. Tests use `ScriptedOllama` and do not open a socket.

A line must be short and in character. It must not claim the listener is a simulation, a human, or an NPC, and it must not use Sword Art Online terms. A reply that fails that check, or that says it is not sure, does not know, or is off topic, becomes "I'm not sure how to answer that...". A timeout, and a scripted line while the director is already comforting, stays "I'm right here with you." The choice is fixed. Nothing is picked at random.

These questions escalate before any model call: own nature, death and loss, wanting out, being hurt, fear of being left, the outside world, bodies and babies, and big beliefs. So do unsettled distress, a question asked three times, and withdrawal after comfort. The mentor comforts and says "That's a big question, let's find out together." The question waits for Jacob: his own text, the scripted line, or Say Nothing. The director is not paused.

`TryLine` still returns the scripted line id from the town `IDialogueBrain` interface. That path does not call Ollama.

## Gaps

The household tick does not call `Ask` or `Poll`. The HTTP client is not covered by the smoke tests. Frame time is a number the caller sets, not a measured Unity frame. Escalation matching is a short phrase list. Jacob's choice is stored and not spoken by a character controller. The queue holds eight questions and then reuses the first slot.
