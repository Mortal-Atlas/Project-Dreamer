# Senses scaffold

Kernel-only hearing, skin pain, and id-color vision. Nothing here is stepped by `WorldSimulation`. H14 files were not edited. The household still uses `ImpactHearing.Hear` and `ActiveGaze` on their own.

## What exists

- `BinauralHearing.TryHear` asks `ImpactHearing.Hear` for the midline cue. Level, bearing, uncertainty, brightness, decay, and the 0.016 threshold stay in that H14 function. This scaffold adds an ear half-span of 0.065 m, an interaural time difference at 343 m/s, and a level difference from a second and third `Hear` call at the ear positions. Positive ITD and ILD mean the left ear is closer or louder.
- `ISoundOcclusion` is the wall hook. `null` is open air. `GridOcclusion` walks at most eight `ElementGrid` cells between source and head. Wood, stone, and ice return transmission 0.15. That value is passed through `Hear`'s existing transmission argument.
- `PhonemeStream` stores phoneme id, level, and tick in a fixed ring of 32. A push is one event per simulated tick. The time dial only changes how many 0.05 s ticks run, so the stream is not dropped or turned into audio at 1000x. `IHumanPlayback` / `NoHumanPlayback` are the human speaker stub. Learner code does not call them.
- `SkinPainMap` uses `BodySegment` values below `Environment` as skin patch ids. Pressure above 0.4 raises pain. Pain is hard-capped at 1 and falls by 0.5 per simulated second inside `Tick`. There is no training-rate argument. This follows AGENTS.md Welfare and Death rule 1. It is not wired to `PhysiologyState.Pain`.
- `IRubberHandProbe` / `RubberHandStub` report whether a seen patch and a felt patch are the same id on the same tick. They do not change pain and do not decide that an illusion happened.
- `IIdColorSource` copies object id and RGB into a caller buffer. `CpuIdColorTable` is the only implementation. `IdColorBuffer` holds eight rows. There is no camera and no GPU readback.

## Overlap with H14

`AuditoryCue` from an impact is still the gaze input. `ActiveGaze` is unchanged. Binaural hearing does not replace it and does not search, confirm, or turn the head. A muffled path is only a lower transmission into the same `Hear` function.

## Stubbed

| Piece | Status |
| --- | --- |
| Human audio playback | Interface only. No clip, mixer, or Unity `AudioSource`. |
| Rubber-hand trial | Equality of patch id and tick. No view, no limb-sense binding, no illusion score. |
| Id-color vision | CPU table copy. No semantic-mask camera. |
| Grid occlusion | Scalar muffle from material bytes. No frequency, no smoke, no diffraction. |

## Gaps

1. The family tick does not emit binaural events, phonemes, skin pressure, or id colors.
2. Ear span is a constant, not the growing head. Yaw sign follows `ImpactHearing` and is not checked in the Unity view.
3. Occlusion samples the fire/water grid, not a wall mesh. Eight steps can miss a thin cell.
4. Pain on this map is not saved, not copied into physiology, and not shown. A contact that calls `SetPressure` again can raise the signal back to the cap. It still cannot pass the cap, and `Tick` never multiplies it.
5. Phonemes have no articulatory source. The ring drops the oldest event after 32.
6. Id colors are not read from a render or from `family.json`.
7. The Unity editor was not run.

## Verification

`SensesSmokeTests` (two tests): one contact is capped at 1 and then fades to 0 across ordinary 0.05 s ticks; ears flip ITD/ILD with the source side, a closed hook suppresses the cue, wood on the grid lowers the existing cue's level, and a phoneme plus an id color survive in their buffers. The full suite and the benchmark were not run.
