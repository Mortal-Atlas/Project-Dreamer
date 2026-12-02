# Voice scaffold

Parameter-only babble, a shared utterance event, and a motif counter. No samples are generated. H14, the movement scaffold, and the senses scaffold were not edited.

## What exists

- `TractShape` holds tongue position, tongue diameter, lips, velum, glottal tension, and pitch. `TractClassifier` maps that pose onto rest, vowel, nasal, stop, or fricative with fixed thresholds. This is not a copied waveguide.
- `TractScale.FromBodySize` takes 0 as newborn and 1 as adult. Length goes from 0.07 m to 0.17 m. Rest pitch goes from 420 Hz to 140 Hz. Those are placeholders, not a growth curve from the rig.
- `ExcitationMix` is the shared source: glottal amount, oscillator amount, and noise, each clamped to 0..1, plus pitch. `SourceFilterEvent` carries the mix, the tract, the scale, and loudness. Voice and a simple tone use that same struct. The kernel stores the mix and does not render it.
- `UtteranceEvent` is speaker id, tick, phoneme class, pitch, and loudness. `IUtteranceSink.Offer` is the handoff. `BabbleLearner` starts on a stop-like pose, then `NudgeToward` takes only a heard class byte and a heard pitch. Each call moves the child's own articulators by at most 0.08 and pitch by at most 8 Hz. A second learner is left alone.
- `MotifEvent` holds up to four pitches and tick gaps. `IMotifEmitter` lets an NPC emit one. `MotifSpread.Note` counts distinct agent ids per motif in fixed tables.
- `MouthState` is the shared mouth. It holds a 44-slot tube, tongue position and diameter, lip opening, jaw, and velum, plus contact pressure for the lips, tongue tip, tongue body, teeth ridge, hard palate, soft palate, and jaw. `Refresh` writes segment openness from those controls and sets each patch from the most closed segment in its range. No mesh. `Create` allocates the tube once. `CopyProprioception` writes the five felt controls into a caller buffer.
- Mouth patch ids are 32 through 39 (upper lip, lower lip, tongue tip, tongue body, teeth ridge, hard palate, soft palate, jaw). Both lip ids read the same lip pressure. Body-segment skin ids are 0 through 19. At merge, `feature/senses` should import `MouthState.cs` and route ids 32..39. Do not add a second mouth struct.
- Mouth pain uses cap 1, onset above pressure 0.4, and decay 0.5 per simulated second inside `Tick`. A tick cannot raise pain past the cap and has no training-rate argument. `BabbleLearner.CommandFromFelt` moves the child's command from the felt controls toward the heard class. `ApplyCommand` is the only writer of the mouth pose. Jaw follows the commanded lip opening until jaw has its own control.
- `MouthState.BlendVowels` returns A, I, U, E, O weights for a later VRoid face. `VoiceRenderGate.MarkNearest` keeps sample playback to the nearest 8 speakers. `HumanVoiceStub.NearestCap` defaults to that 8. Farther speakers stay events. The stub now fills `OnAudioFilterRead` from the Pink Trombone tract. Piper playback is still empty.

## Stubbed

| Piece | Status |
| --- | --- |
| `IHumanVoiceRender` | `HumanVoiceStub` publishes a mouth snapshot and renders it on an `AudioSource`. The kernel still does not synthesize during a tick. |
| `IPiperPlayback` | `HumanVoiceStub.Speak` is empty. No Piper process, voice file, or network call. |
| Babble | Heard class, pitch, and felt mouth controls. No spectrum match and no saved vocal habit. |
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
6. `HumanVoiceStub` is created at play by `DreamAudioRig`, not saved in the scene. Its nearest-8 gate was not opened in the editor.
7. `SkinPainMap` does not yet accept mouth ids. Mouth pain already caps and decays on `MouthState` so the welfare rule holds before that wire.
8. Upper and lower lips share one aperture. The 44 tube ranges are a scaffold, not a measured vocal tract.

## Verification

`VoiceSmokeTests` (three tests): a newborn tract is shorter and higher than the adult placeholder, a stop pose becomes a vowel from a heard class and pitch while a second learner stays put, the source mix clamps, and an open jaw with open lips weights vowel A above I. Closed lips raise lip contact and open lips clear it. A motif emitted by one speaker and repeated by another spreads to two agents, and the first speaker does not count twice. The full suite and the benchmark were not run.
