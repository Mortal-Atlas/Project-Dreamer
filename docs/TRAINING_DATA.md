# Training data manifest

A license gate and a pose-clip stub. No video, audio, or motion file is in this commit. The pose pipeline was not run.

## What exists

- `docs/training-sources.json` is the manifest. `docs/training-sources.schema.json` lists the fields. `TrainingManifest.Parse` reads it with the existing `MiniJson`.
- Each entry has url, title, author, license, proof link, date checked, content type, and `allowedForLearnerTraining`. `needsVerification` and `professorSignedOff` are also required. Content types include POV walking, falls, parkour, mocap, cartoon, speech, music, and egocentric video.
- `TrainingGate.Allows` accepts only `PublicDomain`, `CC0`, `CC-BY`, `ExplicitAITrainingPermission`, `OwnFootage`, and `Apache2`, and only after verification is cleared, a psychology professor has signed off, and the entry's own allowed flag is true. It always rejects `Other`, `NonCommercial`, YouTube downloads, Mixamo, and Asset Store animation.
- `ClipPoseTeacher` implements the existing `IPoseTeacher`. `DemonstrationFeed.ShowForPhysics` calls `ProceduralMotor.AcceptTeacher` and nothing else. Cartoon and `NonPhysical` sources never take that path.
- `tools/pose_clip_outline.py` names the offline MediaPipe Pose steps. It exits before reading a file. MediaPipe is Apache-2.0. `TrainingClips/` is gitignored.

## Seeded sources

All seven are `needsVerification: true`, `professorSignedOff: false`, and `allowedForLearnerTraining: false`.

| Id | Cited license | Checked 2026-12-01 |
| --- | --- | --- |
| `cmu-mocap` | Custom grant on [mocap.cs.cmu.edu](http://mocap.cs.cmu.edu/): free for all uses, commercial products allowed, no direct resale. FAQ says copy, modify, and redistribute without permission. Not mapped to CC or public domain, so the gate keeps it closed. | Homepage and FAQ text read. |
| `walking-tours-dora` | Cited CC BY. [Project page](https://shashankvkt.github.io/dora) returned no license sentence. | Unverified. |
| `rxr1-parkour-mocap-glb` | Hugging Face API tag `license:apache-2.0`. The dataset LICENSE file was not opened. | Tag read. |
| `kinemiq-free-mocap` | [Page](https://kinemiq.app/free-motion-capture-data/) text includes CC BY, free for commercial use. CC0 subsets were not separated. | Partial. |
| `mozilla-common-voice` | Cited CC0. The datasets page HTML did not show a clear license sentence. | Unverified. |
| `librispeech` | [OpenSLR 12](https://www.openslr.org/12/) states CC BY 4.0. | Page license line read. |
| `steamboat-willie-1928` | Public domain for the 1928 film after the 2024 US term expiry. Cartoon, non-physical. `brandingForbidden`. No Mickey name, character, or branding. No film file. | Term not re-litigated here. |

Empty rows for POV walking, falls, and music are left for Asset Finder. Do not add them without the same fields.

## Stubbed

The Python file does not call MediaPipe. Clips are not generated. Speech and music entries have no player. Own footage has no recorder.

## Gaps

1. The household never loads the manifest.
2. A signed-off `Other` license still fails the gate. CMU stays closed until a person maps that custom grant onto an allowed class.
3. Joint order in a future clip file is not checked against `JointNames`.
4. The schema is not enforced by a JSON Schema library. The loader reads the fields it knows.
5. Professor sign-off is a boolean, not a name, date, or signature.

## Verification

`TrainingSourceTests` (two tests): blocked origins, non-commercial terms, unsigned Apache/own-footage, the seeded CMU row, and Steamboat Willie's non-physical flag. A cartoon clip does not move a motor target. A signed CC-BY mocap clip is copied only through `AcceptTeacher`. The full suite was not run. The pose script was not run.
