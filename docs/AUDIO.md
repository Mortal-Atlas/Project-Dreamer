# AUDIO.md — Voice, Synth, Soundscapes, Song Culture

Owner: Music And Sound Maker. Code lives on `feature/voice` (and `feature/town-world` for ambience).
Proof-of-concept, not for distribution. Welfare rules in `AGENTS.md` apply to everything here.

## 1. Core idea: one body, one sound engine
Every agent has a single source -> filter path:

    [Source]  ->  [Mouth tract filter]  ->  [Radiation / lips]  ->  out
     glottis (voice)            44-segment tube (Pink Trombone style)
     oscillator (music)
     blend of both

- Voice = glottal pulse source through the tract.
- Music = small synth oscillator through the SAME tract (talkbox principle),
  so an agent's singing and humming sound like they come from its own body.
- `blend` 0..1 crossfades glottis <-> oscillator.

## 2. Two layers (keeps 1000x sim speed)
| Layer | Runs for | Does |
|---|---|---|
| Sim layer | every agent | passes `MouthState` + sound events only; no audio samples |
| Render layer | nearest 8 agents to the listener | real DSP in Unity `OnAudioFilterRead` |

Agents beyond 8 send events only. Render layer never feeds back into the sim
except through the hearing sense (which consumes events + position, not raw audio).

## 3. MouthState (shared with `feature/senses`)
Coder 1 owns the struct. Audio treats these as inputs, all normalized 0..1 unless noted:
- `TonguePosition`, `TongueDiameter` — tongue position and height
- `LipOpening`, `Jaw`, `Velum` (soft palate / nasal)
- Contact pressures (there is no `constrictions[]` array): `LipPressure`, `TongueTipPressure`, `TongueBodyPressure`, `TeethRidgePressure`, `HardPalatePressure`, `SoftPalatePressure`, `JawPressure`
- `Segments` — `float[44]` (`SegmentCount`), the tube openings derived from the controls. These drive both sound and mouth touch. They are openings, not diameters.
- Glottal tension and pitch are not fields on `MouthState`. They are `TractShape.GlottalTension` and `TractShape.PitchHz`. Loudness is `SourceFilterEvent.Loudness` and `UtteranceEvent.Loudness`. There is no breathiness field.
- The source mix is `ExcitationMix`: `Glottal`, `Oscillator`, `Noise`, and `PitchHz`. There is no `oscWave`, `oscPitchHz`, or `blend` field yet.

Rule: the agent changes these ONLY through its own muscle commands.

## 4. Voice by body size
Derived from the procedural rig's growth curve each sim day:
- Tract length scales with head size (baby short tract -> adult long tract), which
  shifts formants up for babies and down for adults.
- Base pitch range: baby high, child mid, adult lower; adults vary by individual.
- Glottis grows steadier with age; baby voice gets more jitter and breathiness.

## 5. Synth (per agent, tiny)
- 2 oscillators (sine / triangle / saw / noise), 1 ADSR envelope, 1 low-pass.
- Output routed into the tract input (blend) so it's shaped by the mouth.
- Instruments in the world (toy xylophone, drum, piano) are separate simple
  voices on the same render budget.

## 6. Mouth feeling loop (babble learning)
1. Brain sends muscle command -> MouthState changes.
2. Senses: tube closure/pressure at each segment writes touch to mouth patches
   (lips, tongue tip, tongue body, palate, ridge, jaw) + jaw/tongue position sense.
3. Hearing: the agent hears its own voice (event + its own render params).
4. Compare feel + sound to the target (a parent's sound) and adjust. (DIVA-style.)
Welfare: mouth signals capped and fading, same as body pain. Talking never hurts.
A sore mouth must never be the reason an agent goes quiet.

## 7. Face
`MouthState` -> VRoid A/I/U/E/O blend shapes + jaw bone (Coder 1's mapper).
Smooth over a few frames; update only on-screen, near-camera faces.

## 8. Song culture test
- Each agent carries a `Song`: list of pitch steps (intervals) + rhythm pattern, ~4–16 notes.
- Hearing a song from a bonded adult -> copy it with small random mutations.
- Holidays: each holiday has a family song sung yearly; birthdays get a personal song.
- Visitors each have a short signature arrival tune (our own, original).
- Metrics: within-family song similarity vs between-group similarity over generations,
  and how far a tune spreads (Coder 1's spread counter).
- Pass: songs converge within families AND drift apart between separated groups.
  Fail -> drop or rework. No result is assumed in advance.

### 8a. Lineage song test (Master Addendum: generational reproduction)
Runs alongside `feature/lineage`, using the same three groups as Coder 1's test:
- **Teaching only:** newborn starts with no songs and learns everything by ear.
- **Sparse inheritance:** newborn inherits 2–3 short motifs (2–4 notes each) from the
  consolidated parent's song set, stored as faint, dormant fragments that come up in
  babble and dreams. It doesn't know it has them, and it still learns everything else by ear.
- **Full copy (single parent):** newborn starts with the parent's complete songs.
Same scoring for all three: song diversity within the lineage, similarity to ancestors,
new-motif rate (innovation), and how fast a child learns its family's songs.
Inherited song data counts toward the ~1 MB ancestral slice of the newborn's budget.
Every outcome is a valid result. None of the groups is built to win.

## 9. Soundscapes (per location, render layer only)
Home, stroller route/town street, store, mall, school, woods, beach, parties.
Each = looping ambient bed + a few positional one-shots. Seasonal/holiday layers
swap on top (wind/snow, Halloween, winter holiday music) like the art decoration sets.
Two-ear hearing uses these for "where am I" cues.

## 10. Sources and licenses (log every file in `docs/THIRD_PARTY.md`)
- Pink Trombone (Neil Thapen) — MIT. Keep the copyright notice with the C# port.
- Freesound — use CC0 clips only (or CC BY with credit); log each clip's license.
- Kenney audio packs — CC0.
- Sonniss GameAudioGDC bundles — royalty-free license; keep raw files git-ignored.
- Mozilla Common Voice (CC0), LibriSpeech (CC BY 4.0) — hearing/speech exposure.
- Musopen — public-domain classical recordings; check each recording's license.
- Steamboat Willie (1928) audio — public domain in the US; no Mickey branding.
- Public-domain melodies only (e.g. Jingle Bells, Silent Night, Happy Birthday),
  rendered by our own voices. No commercial recordings, no modern hits,
  no Mister Rogers / Blue's Clues songs.

## 11. Build order (small, cheap steps)
1. C# Pink Trombone port in `OnAudioFilterRead`, driven by MouthState. Test: vowels A/I/U/E/O are audibly distinct; no clicks when params change.
2. Oscillator source + blend. Test: blend 0 = voice, 1 = synth through tract.
3. Size scaling from rig. Test: newborn formants/pitch higher than adult.
4. 8-voice cap + event-only fallback. Test: 50 agents talking, only 8 render.
5. Song genome + copy/mutate + metrics. Test: deterministic seed reproduces results.
6. Location ambience + seasonal layers (after `feature/town-world`).
