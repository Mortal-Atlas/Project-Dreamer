# Third-party dependencies and data sources

Checked 2026-11-30 from the file or record named below. "Confirmed" means that file's own text was opened at the revision in the link. "Unverified" means that file was not opened, or the manifest pin differs from the revision that was opened. Nothing in this list was added to the project by the senses scaffold.

The repo has no top-level license of its own. Local VRM character files are not in git. Their embedded terms stay in [ASSET_AND_LICENSE_REGISTRY.md](ASSET_AND_LICENSE_REGISTRY.md) and were not re-read here.

## Planned or sidecar sources

| Source | Role here | License as stated | Status |
| --- | --- | --- | --- |
| [FlyWire connectivity v783](https://zenodo.org/records/10676866) | Planned connectome data. Not imported. | Zenodo record `10676866` metadata `license.id` is `cc-by-4.0`. | Confirmed for that record. Other FlyWire images and code repos were not opened: unverified. |
| [Brian2 `81804b1`](https://github.com/brian-team/brian2/blob/81804b18cc2cf0d8159f972f8f6585c906ce4bdc/LICENSE) | Offline sidecar. `brian2-sim/requirements.txt` asks for `brian2>=2.5.0`. | `LICENSE` says CeCILL 2.1. | Confirmed at that commit. The installed wheel was not opened. |
| [NumPy `v1.26.4`](https://github.com/numpy/numpy/blob/v1.26.4/LICENSE.txt) | Sidecar requirement `numpy>=1.24`. | `LICENSE.txt` is the 3-clause BSD text. | Confirmed for v1.26.4 only. The unpinned requirement's other versions were not opened. |
| [Pink Trombone `dd2e944`](https://github.com/IMAGINARY/pink-trombone/blob/dd2e9447e1e101139aa37a949dd1e6f2ba0842b6/README.md) | Planned articulatory voice. Not vendored. | No `LICENSE` file in that tree. The README "License" section is the MIT permission text. | README text confirmed. Files under `vendor/` were not opened: unverified. |
| [rhasspy/piper `73c04d81`](https://github.com/rhasspy/piper/blob/73c04d81d5590ecc46e522de3601ce7fb29fc2be/LICENSE.md) | Older Piper engine. Not vendored. README says development moved. | `LICENSE.md` is the MIT text. | Confirmed at that commit. |
| [OHF-Voice/piper1-gpl `a95d40da`](https://github.com/OHF-Voice/piper1-gpl/blob/a95d40da48580e4052988dd1cdc87e6873ec6c8c/COPYING) | Current Piper engine named by the rhasspy README. Not vendored. | `COPYING` is GNU GPL 3.0. | Confirmed at that commit. |
| [Piper voices `v1.0.0` list](https://github.com/rhasspy/piper/blob/73c04d81d5590ecc46e522de3601ce7fb29fc2be/VOICES.md) | Planned voice models. Not downloaded. | `VOICES.md` links ONNX files and states no license. | Unverified. Each voice needs its own card before use. |
| [MediaPipe `v0.10.21`](https://github.com/google-ai-edge/mediapipe/blob/v0.10.21/LICENSE) | Planned pose teacher. Not in the manifest. | `LICENSE` is Apache 2.0. | Confirmed at that tag. No project pin exists. |
| [Quaternius Universal Animation Library](https://quaternius.com/) | Adult mentor visual presentation candidate only (Merlin/Marie). Never used for learner training or weight copying. | CC0 1.0 Universal (Public Domain). | Verified 2026-12-02; local downloads stay excluded under `/Assets/ThirdParty/`. |
| [CMU Graphics Lab Motion Capture Database](http://mocap.cs.cmu.edu/) | Adult mentor visual reference candidate only. Never used for learner training. | Free for academic, research, and commercial use with attribution to Carnegie Mellon University Graphics Lab. | Verified 2026-12-02; local downloads stay excluded under `/TrainingClips/`. |

## Packages in `Packages/manifest.json`

| Package | Manifest version | License file opened | Status |
| --- | --- | --- | --- |
| [com.coplaydev.unity-mcp](https://github.com/CoplayDev/unity-mcp/blob/81542a7e86292b5c4c21b1782c5af23b567f45ce/LICENSE) | git `#main`, lock `81542a7e` | `LICENSE` is MIT. | Confirmed at the lock revision. `#main` can move. |
| [com.unity.inputsystem](https://github.com/Unity-Technologies/InputSystem/blob/1.19.0/LICENSE.md) | 1.19.0 | `LICENSE.md` is the Unity Companion License. | Confirmed at that tag. |
| [com.vrmc.gltf and com.vrmc.vrm](https://github.com/vrm-c/UniVRM/blob/v0.131.4/LICENSE.txt) | UniVRM `v0.131.4` | Root `LICENSE.txt` is MIT. | Confirmed at that tag. |
| [com.unity.ugui](https://github.com/Unity-Technologies/uGUI/blob/main/com.unity.ugui/LICENSE.md) | 2.0.0 | Default-branch `LICENSE.md` is the Unity Companion License. | Pin not opened: unverified for 2.0.0. |
| [com.unity.cinemachine](https://github.com/Unity-Technologies/com.unity.cinemachine/blob/main/com.unity.cinemachine/LICENSE.md) | 3.1.8 | Default-branch `LICENSE.md` is the Unity Companion License. | Pin not opened: unverified for 3.1.8. |
| [com.unity.probuilder](https://github.com/Unity-Technologies/com.unity.probuilder/blob/master/LICENSE.md) | 6.1.4 | Default-branch `LICENSE.md` is the Unity Companion License. | Pin not opened: unverified for 6.1.4. |
| [Unity Graphics repo](https://github.com/Unity-Technologies/Graphics/blob/master/LICENSE.md) (URP 17.3.0 and Visual Effect Graph 17.3.0) | 17.3.0 | Default-branch `LICENSE.md` is the Unity Companion License. | Pin not opened: unverified for 17.3.0. |
| [com.unity.cloud.gltfast](https://github.com/Unity-Technologies/com.unity.cloud.gltfast/blob/main/LICENSE.md) | 6.21.0 | Default-branch `LICENSE.md` is Apache 2.0. Tag `v6.21.0` was not found. | Pin not opened: unverified for 6.21.0. |
| com.unity.ai.assistant | 2.22.0-pre.1 | Not opened. | Unverified. |
| com.unity.ai.inference | 2.6.1 | Not opened. | Unverified. |
| com.unity.ai.navigation | 2.0.13 | Not opened. | Unverified. |
| com.unity.collab-proxy | 2.12.4 | Not opened. | Unverified. |
| com.unity.ide.rider | 3.0.40 | Not opened. | Unverified. |
| com.unity.ide.visualstudio | 2.0.26 | Not opened. | Unverified. |
| com.unity.multiplayer.center | 1.0.1 | Not opened. | Unverified. |
| com.unity.timeline | 1.8.12 | Not opened. | Unverified. |
| com.unity.test-framework | 1.6.0 | Not opened. | Unverified. |
| com.unity.visualscripting | 1.9.11 | Not opened. | Unverified. |
| `com.unity.modules.*` | 1.0.0 | Built-in editor modules. No separate `LICENSE` file in this repo. | Unverified. |

`Packages/packages-lock.json` also resolves transitive Unity packages (Burst, Collections, Mathematics, Newtonsoft JSON, Splines, and others). Their `LICENSE` files were not opened: unverified.

## Test packages and toolchain

| Source | Where | License statement found | Status |
| --- | --- | --- | --- |
| [NUnit 3.14.0](https://github.com/nunit/nunit/blob/v3.14.0/LICENSE.txt) | `DreamMachine.Core.Tests.csproj` | `LICENSE.txt` is the MIT permission text. | Confirmed at that tag. |
| [NUnit3TestAdapter 4.6.0](https://api.nuget.org/v3-flatcontainer/nunit3testadapter/4.6.0/nunit3testadapter.nuspec) | same csproj | Nuspec `<license>` is `MIT`. | License file inside the package not opened: unverified. |
| [Microsoft.NET.Test.Sdk 17.11.1](https://api.nuget.org/v3-flatcontainer/microsoft.net.test.sdk/17.11.1/microsoft.net.test.sdk.nuspec) | same csproj | Nuspec `<license>` is `MIT`. | License file inside the package not opened: unverified. |
| .NET SDK 8.0.428 | Local test host | Not opened. | Unverified. |
| [actions/checkout@v4](https://github.com/actions/checkout), [game-ci/unity-builder@v4](https://github.com/game-ci/unity-builder), [actions/upload-artifact@v4](https://github.com/actions/upload-artifact) | `.github/workflows/android-apk.yml` | Not opened. | Unverified. |

## Already recorded elsewhere

Speech and audition candidates (Kokoro, Bark, Brian2Hears, and others) are reviewed in [PHASE_II_DEPENDENCIES.md](PHASE_II_DEPENDENCIES.md). Research-only stacks are in [RESEARCH_INTEGRATION.md](RESEARCH_INTEGRATION.md). Those reviews were not repeated here.

# Third-party note for brain templates

This branch does not vendor a connectome. A longer package list lives on `feature/senses` and was not copied here.

## FlyWire

Do not bundle FlyWire data in this repository or in a shipped build. `IConnectomeFile` is only a description hook for an optional file kept outside the build. `NoConnectomeFile` is the default. The mushroom-body and central-complex templates are hand-specified sizes and index rules. They are not an extract.

The owner constraint for this scaffold is that FlyWire-derived data is non-commercial and stays out of the repo. The v783 connectivity deposit's Zenodo metadata previously reported license id `cc-by-4.0` ([record 10676866](https://zenodo.org/records/10676866)). That record was not re-opened for this commit, so the non-commercial constraint is the project rule here and the deposit's own license text is unverified on this branch. Read the file's license before any external load. Codex and image terms were not opened.

## Brian2

The existing sidecar is `brian2-sim/` and `ReplayFileWetware`. This scaffold does not copy it and does not add a package. Upstream Brian2 `LICENSE` at commit `81804b1` states CeCILL 2.1 ([source](https://github.com/brian-team/brian2/blob/81804b18cc2cf0d8159f972f8f6585c906ce4bdc/LICENSE)). That file was not re-opened for this commit.

# Third-party note for the town

`Assets/ThirdParty/` is gitignored. Asset Store packages and Mixamo files stay on the machine that downloaded them. They are not pushed.

Mixamo clips are not learner training data. A child does not read those curves, weights, or files. Mentors may later play a licensed clip as a visible performance. That playback is not copied into a learner.

Holiday `SongMotifId` values are ids for public-domain melodies rendered by our own voices. No recording is in this commit. Visitor `SignatureMotifId` is the same kind of id. The voice branch's motif type is not referenced here.

Location sound beds are ids only. No audio files were added.

# Third-Party Assets and Training Data (Asset Finder section)

Checked Nov 30, 2026 against each source page.
Project scope: non-distributed proof-of-concept simulator. The repo is public, so any file marked
**git-ignore** lives in `Assets/ThirdParty/` (git-ignored) and is never pushed.

Columns: License | Proof | AI training OK? | In repo?

## Characters
| Asset | License | Proof | AI training | In repo |
|---|---|---|---|---|
| VRoid Studio exports (family models) | VRoid Studio Terms; commercial use OK unless an item shows a special clause | https://vroid.com/en/studio/guidelines | Yes (our output) | Yes, but log each model: preset or custom, plus any item with special terms |
| Rule: do not build an in-app generator that mixes or deforms VRoid meshes/textures into new avatars without a pixiv license | | https://vroid.com/en/studio/guidelines | | |

## Environments and props
| Asset | Use | License | Proof | In repo |
|---|---|---|---|---|
| Kenney City Kit (Suburban), 40 models | town, stroller route | CC0 | https://kenney.nl/assets/city-kit-suburban | Yes |
| Kenney Holiday Kit, 100 models | winter holidays | CC0 | https://kenney.nl/assets/holiday-kit | Yes |
| Quaternius Ultimate Nature Pack, 150 models (incl. autumn and snow variants) | woods, beach palms, seasons | CC0 | https://quaternius.itch.io/150-lowpoly-nature-models | Yes |
| Quaternius Ultimate House Interior Pack, 123 models | home interiors | CC0 per Quaternius (verify License.txt in download) | https://quaternius.com/packs/ultimatehomeinterior.html | Yes |
| Quaternius Ultimate Furniture Pack, 20 models | school desks/chairs, home | CC0 | https://poly.pizza/bundle/Furniture-Pack-pgvx8Zkq8v | Yes |
| tevy Baby Stroller (use LOD2, 4,976 tris, 151 KB; wheels and canopy movable) | stroller walks | CC0 | https://tevy.dev/models/baby-stroller | Yes |
| Poly Haven / ambientCG textures, HDRIs (1Kâ€“2K only) | ground, roads, walls, skies | CC0 | https://polyhaven.com, https://ambientcg.com | Yes |
| STILL TO SOURCE | store shelves, mall, party props, Halloween, birthday | | | |

## Animations
| Asset | License | Proof | AI training | In repo |
|---|---|---|---|---|
| Quaternius Universal Animation Library 1 & 2 (free Standard tiers, 43 clips each) | CC0 | https://quaternius.com/packs/universalanimationlibrary.html | Yes | Yes |
| CMU Graphics Lab Motion Capture | "Free for all uses"; can't resell the data itself | https://mocap.cs.cmu.edu/ | Yes | Yes (credit line requested for publications) |
| hhtools Parkour Mocap (98 clips, packaged GLB) | Apache 2.0 | https://huggingface.co/datasets/rxr1/parkour-mocap-glb | Yes | Yes, keep license + NOTICE |
| KinemIQ mocap: ACCAD martial arts (CC BY 3.0), 100STYLE walks (CC BY 4.0) | CC BY | https://kinemiq.app/free-motion-capture-data/ | Yes, with credit | Yes, credit required |
| Mixamo | Adobe terms: royalty-free in games, but NO raw-file redistribution and NO use to train or improve AI | https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html | **NO** | **git-ignore**; never on anything squires learn from |
| Unity Asset Store (standard EULA) | Use inside built product only; no raw-file redistribution | https://unity.com/legal/as-terms | Check each pack | **git-ignore** |

## Video for pose learning (converted offline to joint data with MediaPipe; raw video never in repo)
| Dataset | License | Proof | AI training | In repo |
|---|---|---|---|---|
| Walking Tours (10 first-person 4K city walks, 1â€“3 h each) | CC BY | https://shashankvkt.github.io/dora | Yes, with credit | Pose files only |
| Eidon tracker-pov (1,274 h first-person household work + arm IMU) | CC BY 4.0 | https://huggingface.co/eidon-ai | Yes, with credit | Pose files only |
| Steamboat Willie (1928 short only) | US public domain since Jan 2024; "Mickey" still a Disney trademark | | Style only, not physics | Never use Mickey's name or likeness |
| Jacob's own GoPro walk footage | Owned by Jacob | | Yes | Pose files only |
| NOT ALLOWED: YouTube parkour/fail clips (owner copyright + YouTube terms bar downloading) | | | No | |

## Location sets copied into this branch

These files are the only new art bytes. Each Kenney model is one GLB from that pack's zip, and that zip's `License.txt` was opened (CC0). The playground file is the pack's starter GLB. Its page states CC0 1.0; the geometry is AI-generated. Props are drawn with the shared toon material, so the original textures are not shown. Nothing here is 4K. The Quaternius bus was not copied. Balloons, banners, party hats, alley trash bags, and a mall atrium are empty slots, not models.

| File | Pack | License | Proof |
|---|---|---|---|
| `Assets/StreamingAssets/Sets/street/road-straight.glb`, `road-intersection.glb`, `light-curved.glb` | Kenney City Kit Roads 2.2 | CC0 | https://kenney.nl/assets/city-kit-roads and the zip `License.txt` |
| `Assets/StreamingAssets/Sets/street/building-a.glb`, `building-b.glb` | Kenney City Kit Commercial 2.1 | CC0 | https://kenney.nl/assets/city-kit-commercial and the zip `License.txt` |
| `Assets/StreamingAssets/Sets/street/sedan.glb` | Kenney Car Kit 3.1 | CC0 | https://kenney.nl/assets/car-kit and the zip `License.txt` |
| `Assets/StreamingAssets/Sets/store/shelf-boxes.glb`, `cash-register.glb`, `freezer.glb`, `shopping-cart.glb` | Kenney Mini Shop 2.1 | CC0 | https://kenney.nl/assets/mini-shop and the zip `License.txt` |
| `Assets/StreamingAssets/Sets/playground/playground.glb` | 3DAssets.dev City Park and Playground | CC0 1.0, AI-generated | https://3dassets.dev/packs/city-park-and-playground |

## Voice and ambience

| Source | Role here | License | Status |
| --- | --- | --- | --- |
| Pink Trombone, Neil Thapen, 2017. [IMAGINARY mirror README](https://github.com/IMAGINARY/pink-trombone/blob/dd2e9447e1e101139aa37a949dd1e6f2ba0842b6/README.md) | Glottis and 44-section tract ported to `Assets/DreamMachine/Core/Audio/PinkTrombone.cs`. The MIT notice is in that file. UI, simplex noise, and the JavaScript source are not vendored. | README "License" section is the MIT text. Copyright 2017 Neil Thapen. | README text was already confirmed. This commit ports the model. The original JavaScript file was read for the port and is not copied into the repo. |
| Freesound 641306, House Room Tone, aleclubin | Manifest id `amb.home.room_tone`. Not downloaded. Indoor beds use procedural noise until a clip is cached. | Sound page links `creativecommons.org/publicdomain/zero/1.0/`. | Page license line checked. Bytes and checksum not verified. |
| Freesound 776132, distant traffic hum, soundandmelodies | Manifest id `amb.town.traffic`. Not downloaded. | Same CC0 page link. | Page license line checked. Bytes and checksum not verified. |
| Freesound 481964, quiet neighborhood ambience, ahriik | Manifest id `amb.outdoor.wind`. Not downloaded. | Same CC0 page link. | Page license line checked. Bytes and checksum not verified. |
| [Kenney Impact Sounds](https://kenney.nl/assets/impact-sounds) | Manifest id `amb.kenney.impacts`. Not downloaded. One-shot stand-in only. | Page says CC0. | Page checked. Bytes and checksum not verified. |

Holiday song 31 is the traditional tune Auld Lang Syne, public domain, stored as our own note list. No recording is in the repo. Other holiday song ids are still silent.
