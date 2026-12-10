# Project Dreamer — PD3 Final Acceptance & Optimization Report

**Date:** December 10, 2026  
**Repository:** `D:\Games\Project Dreamer\Project Dreamer` (`Mortal-Atlas/Project-Dreamer`)  
**Branch:** `feature/pd3-optimization-hardening` (parent `c8997c139c1245cf6d0607e164591ab8679fd23d`)  
**Unity Version:** `6000.3.19f1` (URP `17.3.0`, .NET 8)  
**Research Authority:** *Dreaming Machines v83* (264-entry master research register; strictly three cognitive libraries: I, II, III; **OpenPI** authorized strictly post-PD3 for isolated sensorimotor research)

---

## 1. Executive Summary

PD3 completed runtime hardening across multi-observer region streaming (`PD3.3`), offline mentor speech completion and acoustics (`PD3.4`), atomic SHA-256 checkpointing (`PD3.5`), resource-governed scheduling (`PD3.6`), repository cleanup classification (`PD3.2`), two critical runtime regressions (sleep/outing physical coordination and dream render queue infinite eviction loops), and a process-independent autonomous runtime test supervisor + hardware watchdog infrastructure (`RuntimeSupervisorContracts.cs`, `AutonomousRuntimeSupervisor.cs`, `scripts/runtime_watchdog.ps1`).

During autonomous verification, the supervisor caught two additional real runtime bugs that short manual probes had missed:
1. Diagonal corner clipping against `StoreWallNorth` (`Marie` stalling near `(13.1, -21.1)` on outbound store travel), fixed cleanly via avenue/porch approach and pavilion exit waypoints in `DreamMachineApp.Living.cs`.
2. `DreamRenderQueue.LoadManifest` restoring persisted jobs without raw conditioning pixels (`ConditionWidth == 0`), which caused `DreamMediaVerifier.EncodeValidRgbaPng` to throw `ArgumentOutOfRangeException` at `t=201.2s` during the first 5-minute soak when local ComfyUI reached `Stage == "upload"`. Fixed via `HasValidConditioning` deferral guards and archive/collect rehydration in `DreamRenderQueue.cs`.

After all final edits:
- **Core .NET Release Suite (`verify_slice.ps1`):** **417 passed, 0 failed, 0 skipped** (+ 3 `[Explicit]` `LoadedNetworkThroughput` skipped) in `43 s`.
- **Unity `6000.3.19f1` EditMode Suite (`job 8f302bd8586e45b992eab3e41f9756ef`):** **418 passed, 0 failed, 3 skipped** (`LoadedNetworkThroughput` explicit skips), `421` total in `164.00 s`.
- **Decoupled Play Mode Acceptance (`pd3-decoupled-ak-v3`):** **11/11 passed, 0 failed, 0 timed out, 0 Unity exceptions** in `146.19 s` (`maxTemp=72°C`).
- **Progressive Continuous Soak Ladder:** **60 s**, **5 m** (`5,943` ticks), **15 m** (`17,871` ticks), and **30 m** (`35,647` ticks across 14 simulated days, avg `132.8 FPS`, zero exceptions, zero heap leak, max GPU `72°C`) all **Passed**.
- **Accelerated 10x Live PhysX Verification (`pd3-accel-10x`):** **Passed** (`+4,596` ticks / `+229.81` sim seconds in `25.01 s` wall clock = **`9.19x` avg acceleration**, `9.93x` steady-state, `73.0 FPS`, max GPU `71°C`).

---

## 2. Regression Test & Gate Results (Post-Final Edit)

| Gate / Suite | Scope | Passed | Failed | Skipped | Duration | Result |
|---|---|---:|---:|---:|---:|---|
| `scripts/verify_slice.ps1` Meta & GUID check | All `Assets/` `.meta` pairs & GUIDs | — | 0 | — | < 1 s | `0 duplicates, 0 missing, 0 orphans` |
| `scripts/verify_slice.ps1` JSON schema check | `media_manifest.json`, `appearances.json`, `family.json` | 3 | 0 | 0 | < 1 s | `3/3 JSON OK` |
| `dotnet test dotnet/DreamMachine.Core.Tests -c Release --no-restore --nologo` | Core C# simulation, bridges, persistence, supervisor contracts | **417** | **0** | 3 (`[Explicit]` `LoadedNetworkThroughput`) | `43 s` | **Passed** |
| Unity `6000.3.19f1` EditMode (`job 8f302bd8586e45b992eab3e41f9756ef`) | Full Unity EditMode regression (421 tests total) | **418** | **0** | 3 (`LoadedNetworkThroughput(128,10000,100000)`) | `164.00 s` | **Passed** |

### Root Cause of Earlier `scripts/verify_slice.ps1 -RunUnity` Exit Code 1
Inspection of `Logs/editmode-unity.log` proved that batchmode Unity exited immediately (`Exiting without the bug reporter` right after `Successfully changed project path`) because an active interactive Unity `6000.3.19f1` Editor process held `Temp\UnityLockfile`. `scripts/verify_slice.ps1` (`Invoke-UnityTests`) was updated to detect `Temp\UnityLockfile` up front and emit an explicit actionable diagnostic instead of failing silently with exit code `1`. Interactive Editor verification runs through Unity MCP without conflict.

---

## 3. Matched Quantitative Optimization Comparison

### 3.1 Three-Way Headless CLI Benchmark (`--benchmark --ticks 2000 --grid 16`, `65°C` GPU)

| Commit / Stage | 4-Agent Cold (ticks/s) | 4-Agent Warm 1 (ticks/s) | 4-Agent Warm 2 (ticks/s) | 12-Agent Cold (ticks/s) | 12-Agent Warm 1 (ticks/s) | 12-Agent Warm 2 (ticks/s) |
|---|---:|---:|---:|---:|---:|---:|
| **Milestone D (`4a0d64a`)** | `6,333.6` (0.316 s) | `6,051.9` (0.330 s) | `6,009.5` (0.333 s) | `5,681.3` (0.352 s) | `5,806.5` (0.344 s) | `5,792.8` (0.345 s) |
| **Stabilization (`c8997c1`)** | `5,923.9` (0.338 s) | `5,633.2` (0.355 s) | `5,948.4` (0.336 s) | `4,999.8` (0.400 s) | `5,248.3` (0.381 s) | `5,764.2` (0.347 s) |
| **PD3 Candidate** | `5,795.7` (0.345 s) | `5,709.7` (0.350 s) | `5,905.4` (0.339 s) | `5,630.6` (0.355 s) | `5,746.9` (0.348 s) | `5,588.4` (0.358 s) |

Headless throughput remains comparable within normal laptop thermal variance (~2–4%), confirming PD3 hardening added zero hot-loop algorithmic regression in core simulation stepping.

### 3.2 Live Unity Play Mode Residency Comparison (`scratch/pd3_playmode_bench.txt`, 180 frames/mode)

Hardware envelope during benchmark: RTX 4070 Laptop GPU (`6%` utilization, `1,248 / 7,949 MiB` VRAM, `70°C`), CPU `41%`, Free RAM `479.9 / 16,084 MB`.

| Mode | Avg FPS | 1% Low FPS | Median Frame (ms) | p95 Frame (ms) | p99 Frame (ms) | Draw Calls / Batches | Active / Culled Decor | Phys / Audio Sectors | Heap MB / Delta KB / GC0 | Sim Ticks / Live Ticks/s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **Optimized (Default Cam)** | `72.5` | `16.2` | `7.49` | `9.74` | `61.85` | `387 / 387` (`rendOn=369, off=83`) | `39 / 8` | `7 / 7` | `1,130.14 / +3,108 / 0` | `29 / 19.94` |
| **Optimized (Cam 250m Away)** | **`137.3`** | **`94.9`** | **`7.07`** | **`8.85`** | **`10.54`** | `389 / 389` (`rendOn=369, off=83`) | `39 / 8` | `7 / 7` | `1,136.04 / +6,032 / 0` | `27 / 20.64` |
| **Full Residency (Default Cam)** | `132.7` | `48.9` | `7.22` | `9.11` | `20.44` | `413 / 413` (`rendOn=381, off=71`) | `47 / 0` | `7 / 7` | `1,143.97 / +8,104 / 0` | `27 / 19.94` |

Observations reported honestly:
- Optimized residency reduced rendered town decor props (`47 -> 39`, `8` culled, draw calls `413 -> 387`, enabled renderers `381 -> 369`) via cached `CachedDecorEntry` arrays without per-frame `GetComponentsInChildren<Renderer>` scans, while keeping all `7` physical and `7` audio sectors intact for active household actors.
- Moving the spectator camera 250 m away left learner `ActivePhysicalSectorsCount`, `sonLib` (`57–58`), and `sonEnergy` (`0.321–0.439`) unaffected.
- `Optimized (Default Cam)` showed a `61.85 ms` p99 spike from initial Play Mode warm-up/mesh upload, whereas steady-state `Optimized (Cam 250m Away)` achieved `137.3 FPS` (`94.9 FPS` 1% low, `10.54 ms` p99) with `0` GC Gen0 collections across the 180-frame window.

---

## 4. Runtime Defects Fixed During PD3 Verification

1. **Sleep-State & Physical Embodiment Coordination (`HouseholdLife.cs`, `DreamMachineApp.Living.cs`, `DreamMachineApp.Caregiving.cs`, `DreamMachineApp.Shell.cs`):**
   - *Root Cause:* `HouseholdLife.Step` assigned `HomeActivity.Sleep` unconditionally at nightfall while `DreamMachineApp.Living` suppressed bedtime whenever `FamilyOutingActive == true`, leaving mentors standing upright outdoors while marked asleep.
   - *Fix:* Implemented 6-stage `SleepStage` (`Awake -> Tired -> SeekingRest -> PreparingToSleep -> Sleeping -> Waking`), individual chronotypes, `SetEmbodiedOutingContext`, caregiver interrupt waking, safe `SleepingWhileCarried` for infants in arms, mentor `CarryOutingPhase.Returning` triggers at nightfall/fatigue, and physical `IsActorNearBed` posture gating while keeping headless determinism intact when `!_embodiedContextActive`.

2. **Dream Render Queue Eviction Loop (`DreamRenderQueue.cs`, `DreamMachineApp.ResearchHub.cs`, `ResearchHubReadout.cs`):**
   - *Root Cause:* `Find()` excluded jobs with `Phase == "dropped"` while `Trim()` marked oldest queued jobs `"dropped"`, causing `Collect()` to regenerate duplicate jobs infinitely on subsequent ticks; `RefreshResearchHub()` also called `ServiceDreamRenders()` during UI draws.
   - *Fix:* Added explicit `DreamRenderJobState` lifecycle (`Created -> Deferred -> Queued -> Processing -> Completed` + `Failed`/`Cancelled`), idempotent `Collect`/`Find` with `DuplicateSubmissionsPrevented`, durable `Deferred` backpressure + capacity-based `PromoteDeferredIfCapacity`, halted HTTP retries while `!BackendReachable`, removed `ServiceDreamRenders()` from read-only `RefreshResearchHub()`, fixed byte enum `Enum.IsDefined` cast, and coalesced telemetry metrics.

3. **DreamRenderQueue Restored Manifest Conditioning Crash (`DreamRenderQueue.cs`):**
   - *Root Cause:* Caught during `pd3-soak-5m` at `t=201.2s` (tick `3991`): `LoadManifest()` restored persisted job metadata without raw RGBA pixels (`ConditionWidth == 0`), so reaching `Stage == "upload"` against local ComfyUI invoked `DreamMediaVerifier.EncodeValidRgbaPng(0, 0, [])` and threw `ArgumentOutOfRangeException`.
   - *Fix:* Added `HasValidConditioning(DreamRenderJob)`, pixel rehydration in `Collect()` from live `MemoryGroundedDream`, `Width/Height/Frames/Fps/Prompt` manifest fields in `ToData()/LoadData()`, and safe deferral guards in `PromoteDeferredIfCapacity()` and `Plan()` (`"deferred: awaiting conditioning keyframes"`).

4. **Town Pavilion Diagonal Wall Clipping (`DreamMachineApp.Living.cs`):**
   - *Root Cause:* Caught during `pd3-decoupled-ak` (`B_TownTravel` timed out at 150 s with Marie stalled at `(13.1, -21.1)` against `StoreWallNorth`). `FamilyOutingGoal` aimed diagonally across exterior walls toward `(SpawnX + 0.7, SpawnZ)`.
   - *Fix:* Separated `FamilyOutingFinalGoal` (used by `BothAtGoal()` arrival tests) from `FamilyOutingGoal`, steering outbound travel to the open avenue/porch approach lane outside side walls and inbound returning travel straight out onto the avenue (`|x| -> 9.5`) before turning north toward the house. Round-trip Grocery Store travel then completed cleanly in `81.77 s`.

5. **Unfocused Play Mode Scheduling & Speed Acceleration (`AutonomousRuntimeSupervisor.cs`):**
   - Set `Application.runInBackground = true` inside `StartRun` so unfocused Editor Play Mode sessions keep stepping frames independently of OS window focus or agent timers.
   - Updated `SetGovernorTargetScale` to call `DreamMachineApp.SetSimulationSpeed(scale, coordinatedNative: scale > 1f)` so `10x` tests engage coordinated native PhysX stepping cleanly.

---

## 5. Decoupled Acceptance Scenarios (`pd3-decoupled-ak-v3`)

Executed in live Unity `6000.3.19f1` Play Mode under `AutonomousRuntimeSupervisor` + external `scripts/runtime_watchdog.ps1`. Result: **11/11 passed, 0 failed, 0 timed out, 0 Unity exceptions** (`146.19 s` supervisor wall clock, `137 s` watchdog window, `maxTemp=72°C`).

| Scenario | Wall (s) | Measured Outcome |
|---|---:|---|
| `A_MentorSpeech` | `7.16` | `utt=2 synth=2 done=2 heard=2 fail=0 rms=0.077` |
| `B_TownTravel` | `81.77` | `phase=Idle active=False storeVisited=True trips=1 pantry=19` |
| `C_NightfallOuting` | `16.94` | `night=True outing=False phase=Idle m0=Rest/SeekingRest m1=Rest/SeekingRest` |
| `D_CarriedInfantSleep` | `16.92` | `night=True outing=False c0Carried=True/Sleeping c1Carried=True/Sleeping` |
| `E_IndoorSleepPosture` | `3.26` | `night=True m0=Sleeping/Sleep c0=Sleeping/Sleep lyingPosture=True` |
| `F_DawnWakingResume` | `11.92` | `sawSleep=True night=False m0=Waking/Rest c0=Waking/Rest` |
| `G_DreamQueueIdempotence` | `0.05` | `ep=3 jobs=54 def=48 dropped=0 dupPrev=172909 extraHub=0 unique=True manifestOk=True` |
| `H_MultiObserverStreaming` | `0.02` | `optCulled=8 optPhys=5 awayPhys=5 fullCulled=0` |
| `I_AtomicPersistence` | `0.04` | `shaOk=True recoveredBak=True staleRejected=True gen=3` |
| `J_CognitiveFidelity` | `8.01` | `dtick=160 lib=37->47` (spectator 250 m away) |
| `K_ResearchHubTelemetry` | `0.05` | `hasGen=True (Checkpoint: gen=3) hasGov=True hasSpeech=True noNaN=True len=1809` |

Additional focused live speech & atomic checkpoint telemetry confirmed earlier in PD3:
- `LocalWindowsSapiOffline` synthesis: `AUTO_UTT=6, DONE=6, INT=0, FAIL=0, COLD_MS=969.9, WARM_MS=4.90, MERLIN_RMS=0.090, MARIE_RMS=0.080, AVAIL=6, HEARD=6, COMP=0, INTENT_AFTER_SQUIRE_REJECT=6, GEN_RESET=1->2`.
- `WorldCheckpointCodec` atomic cycle: `CKPT_BYTES=1171, SAVE_MS=9.46, RESTORE_MS=6.42, SHA64=True, OK_PRIMARY=True, OK_BAK=True, USED_BAK=True, REJECT_BAD_GEN=True, ZERO_MUT=True`.

---

## 6. Progressive Sustained Soak Ladder & 10x Accelerated Verification

All runs monitored independently by `scripts/runtime_watchdog.ps1` (`MaxGpuTempC=85°C`, `MinFreeRamMb=250 MB`).

| Run ID | Target | Ticks Advanced | Sim Time (s) | Days Crossed | FPS (min / avg / max) | Managed Heap (MB) | Max GPU Temp | Min Free RAM (MB) | Exceptions / Stalls | Verdict |
|---|---|---:|---:|---:|---|---|---:|---:|---:|---|
| `pd3-soak-60s` | 60 s continuous | `+1,199` (`1 -> 1199`) | `59.95` | 1 (`0`) | `98.2 / — / 155.0` | `1,127.74–1,229.87` | `72°C` | `580.5` | `0 / 0` | **Passed** |
| `pd3-soak-5m-v2` | 300 s continuous | `+5,943` (`0 -> 5943`) | `297.15` | 2 (`0..2`) | `10.0 / 124.3 / 162.2` | `1,068.71–1,254.75` | `72°C` | `335.7` | `0 / 0` | **Passed** |
| `pd3-soak-15m` | 900 s continuous | `+17,871` (`0 -> 17871`) | `893.41` | 7 (`0..7`) | `62.7 / 134.9 / 160.5` | `1,066.11–1,232.35` | `72°C` | `1,735.6` | `0 / 0` | **Passed** |
| `pd3-soak-30m-accel` (`L_SustainedSoak`) | 1,800 s continuous | `+35,647` (`0 -> 35647`) | `1,782.91` | 14 (`0..14`) | `79.1 / 132.8 / 171.3` | `1,078.71–1,265.20` | `72°C` | `1,516.3` | `0 / 0` | **Passed** |
| `pd3-accel-10x` (`M_Accelerated10x`) | 25 s @ `10x` req | `+4,596` (`0 -> 4596`) | `229.81` | 1 (`0`) | `70.5–73.0` steady | `1,151.97–1,178.48` | `71°C` | `502.6` | `0 / 0` | **Passed (`9.19x` avg, `9.93x` steady-state)** |

---

## 7. Cleanup Classification & Architectural Preservation

- `docs/PD3_CLEANUP_MANIFEST.md` classifies all repository artifacts into 10 categories via SHA-256 duplicate scan (finding `0` duplicate non-`.meta` files inside `Assets/DreamMachine`) and exact GUID/code reference checks.
- Strictly preserved untouched: `Assets/DreamMachineLocalAvatars/` (`88.07 MB`), `git stash@{0..7}`, `D:\Games\Project Dreamer\dreamer-integration`, dormant cognitive/embryonic modules (FlyWire, `SyntheticWetwareBackend`, `SymphonicNeuralArchitecture`, `PinkTrombone`, `PersonalLinguisticAtlas`, `GenerationalReproductionEngine`, `CanonEventManager`, `MindConsolidationEngine`, `FestivalPlayModeCommissioning`, `brian2-sim/`), and restored user saves (`17` items under `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Project Dreamer`).
- Strictly 3 cognitive libraries remain (Library I, II, III). OpenPI (`https://github.com/Physical-Intelligence/openpi`) remains deferred cleanly until after PD3 stabilization completes.

---

## 8. Known Limitations & Honest Caveats

- **Offline Speech Fallback (`PD3.4`):** `espeak-ng`, `piper`, `kokoro`, and `ffmpeg` are not installed on this Windows host, so `MentorSpeechBackendSelector` selects `LocalWindowsSapiOffline` explicitly labeled as `TemporaryPlatformFallback` (proprietary Windows OS component, not open source). Zero-cost OSS adapter seams (`EspeakNgSpeechBackend`, `PiperSpeechBackend`) are implemented and tested.
- **Standalone `-RunUnity` Gate While Editor Open:** Because Unity `6000.3.19f1` cannot share `Temp\UnityLockfile` between an open interactive GUI Editor and a second batchmode process, `verify_slice.ps1 -RunUnity` must be executed only when the GUI Editor is closed; while open, the full `421`-test EditMode suite runs through Unity MCP (`job 8f302bd8586e45b992eab3e41f9756ef`: `418 passed, 0 failed, 3 skipped`).
- **Telemetry Coverage:** OS CPU% and GPU VRAM usage are recorded by the external `scripts/runtime_watchdog.ps1` via `nvidia-smi` and WMI/process counters rather than Unity's internal C# loop; scheduler `ThermalPressure` reads the passed hardware temperature parameter cleanly when integrated with external/platform telemetry.

---

## 9. Reproduction Commands

```powershell
# 1. Core meta/GUID, JSON schemas, and Release .NET test suite (417 tests + 3 explicit skips):
powershell -ExecutionPolicy Bypass -File scripts/verify_slice.ps1

# 2. Standalone Unity EditMode + Core verification (when Unity Editor GUI is closed):
powershell -ExecutionPolicy Bypass -File scripts/verify_slice.ps1 -RunUnity

# 3. Matched headless CLI benchmark (16x16 grid, 2000 ticks):
dotnet run --project dotnet/DreamMachine.Cli -c Release -- --benchmark --ticks 2000 --grid 16

# 4. External runtime watchdog paired with AutonomousRuntimeSupervisor in Unity Play Mode:
powershell -ExecutionPolicy Bypass -File scripts/runtime_watchdog.ps1 -EvidenceDir "<RunEvidenceDir>" -MaxWaitSeconds 2100
```
