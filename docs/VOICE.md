# Voice scaffold

Parameter-only babble, a shared utterance event, and a motif counter. No samples are generated. H14, the movement scaffold, and the senses scaffold were not edited.

## What exists

- `TractShape` holds tongue position, tongue diameter, lips, velum, glottal tension, and pitch. `TractClassifier` maps that pose onto rest, vowel, nasal, stop, or fricative with fixed thresholds. This is not a copied waveguide.
- `TractScale.FromBodySize` takes 0 as newborn and 1 as adult. Length goes from 0.07 m to 0.17 m. Rest pitch goes from 420 Hz to 140 Hz. Those are placeholders, not a growth curve from the rig.
- `ExcitationMix` is the shared source: glottal amount, oscillator amount, and noise, each clamped to 0..1, plus pitch. `SourceFilterEvent` carries the mix, the tract, the scale, and loudness. Voice and a simple tone use that same struct. The kernel stores the mix and does not render it.
- `UtteranceEvent` is speaker id, tick, phoneme class, pitch, and loudness. `IUtteranceSink.Offer` is the handoff. `BabbleLearner` starts on a stop-like pose, then `NudgeToward` takes only a heard class byte and a heard pitch. Each call moves the child's own articulators by at most 0.08 and pitch by at most 8 Hz. A second learner is left alone.
- `MotifEvent` holds up to four pitches and tick gaps. `IMotifEmitter` lets an NPC emit one. `MotifSpread.Note` counts distinct agent ids per motif in fixed tables.

## Stubbed

| Piece | Status |
| --- | --- |
| `IHumanVoiceRender` | Unity `HumanVoiceStub.Render` is empty. No `AudioSource` and no samples. |
| `IPiperPlayback` | `HumanVoiceStub.Speak` is empty. No Piper process, voice file, or network call. |
| Babble | Class and pitch only. No spectrum match and no saved vocal habit. |
| Motif | Id, pitches, gaps, and a spread count. No melody learning and no household director. |

## Seam with `feature/senses`

That branch's `PhonemeStream` stores tick, one phoneme byte, and level in a ring of 32. It does not store speaker id or pitch. A later adapter can project `UtteranceEvent.Tick`, `Phoneme`, and `Loudness` into `PhonemeStream.Push` without giving the child a tract or a parent object. Speaker and pitch still need a home before the rings match. This branch does not reference those types.

## Piper license split

Piper is not linked. The older engine at [rhasspy/piper `73c04d81`](https://github.com/rhasspy/piper/blob/73c04d81d5590ecc46e522de3601ce7fb29fc2be/LICENSE.md) has an MIT `LICENSE.md`. Its README points at [OHF-Voice/piper1-gpl `a95d40da`](https://github.com/OHF-Voice/piper1-gpl/blob/a95d40da48580e4052988dd1cdc87e6873ec6c8c/COPYING), whose `COPYING` is GPL-3.0. `VOICES.md` on the MIT commit lists ONNX files and states no license, so voice models stay unverified. Details are in [THIRD_PARTY.md](THIRD_PARTY.md) on `feature/senses`.

## Gaps

1. Nothing in `WorldSimulation` builds a tract, an utterance, or a motif.
2. The class thresholds do not use the excitation mix, so a tone and a vowel can share a frame without changing the phoneme byte.
3. Tract length does not retune the class. Body size is not read from `HumanoidAnatomy`.
4. Babble has no memory. Twelve nudges were enough for the vowel smoke check. Other classes are not covered.
5. `MotifSpread` holds eight motifs and eight agents each. A full table refuses new ids and returns 0 or the current count.
6. `HumanVoiceStub` is not in the scene and was not opened in the editor.

## Verification

`VoiceSmokeTests` (two tests): a newborn tract is shorter and higher than the adult placeholder, a stop pose becomes a vowel from a heard class and pitch while a second learner stays put, and the source mix clamps. A motif emitted by one speaker and repeated by another spreads to two agents, and the first speaker does not count twice. The full suite and the benchmark were not run.
