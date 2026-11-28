# H10 · seated pelvis and bilateral weight transfer

## Physical embodiment

H10 attaches two native thigh, shin and foot chains to the same pelvis, torso, neck, head and right arm that operate the household Ball. The arm predictor and simulated depth sensor follow this body as it moves. The engineered seated fit uses seed-specific limb proportions and reshapes collision proxies for hip flexion. It reuses the C-series sagittal solver, inertia-aware torque drive and joint conventions. C-series stepping remains a separate test and its recovery failures remain recorded. [C.1.4 results](LOWER_BODY_C14.md)

| Support and segment | Implementation |
| --- | --- |
| Fixed seat and floor | Native colliders carry measured forces. No separate backrest in this fixture. |
| Pelvis | 2.4 kg colliding body with geometry-derived inertia. The anchored comparison fixes it. Other modes permit three translations and three rotations within a joint limit. The unpowered safety envelope limits translation to about 105 mm and has 22° pitch, 18° yaw and 20° roll limits. Record actual guard force and torque whenever they act. |
| Torso/head | Bounded lumbar reaction acts equally and oppositely on the movable pelvis. The neck and upper arm keep transmitting loads through the same dynamic assembly. H9 reference retains its original body geometry and command. |
| Lower body | Two pitch/roll hips, two pitch knees and two pitch/roll ankles. Seed-scaled thigh, shin and foot dimensions and fitted resting angles. Per-leg masses are 1.15, 0.65 and 0.45 kg. The foot is a single collider. Independent toe joints remain open. |
| Passive, reactive and anticipatory | Passive maintains intrinsic neutral joint impedance. Reactive changes sagittal leg lengths and lateral bias from the preceding sampled seat and foot forces. Anticipatory adds bounded expected-load and body-estimate corrections. Both powered conditions change pelvic/leg posture via joint torques. The trajectory can hit the guard, slip, lose seat contact or fail the manipulation. |

Adjacent links use native joint collision exclusions. The thighs, shin/hand, opposite legs, seat, floor and table remain eligible for collision. The prototype approximates muscle action through limited torque, impedance and measured mechanical work. Agonist–antagonist channels, fatigue and retained coordination remain separate requirements. Passive motion, active response and instability use the same bodies.

Seat and left/right sole readings use native contact impulses, a normal/tangential split, load-weighted contact point, duration and tangential contact-point speed. The result measures forces and slip, with distributed skin, local pressure calibration, temperature, texture and vibration still open. The researcher COM is a mass-weighted sum of the physical body segments and the Ball while physically grasped during loaded movement. The controller uses a registered pelvis-relative estimate, filtered load, and an expected lever. It does not receive the actual COM. The captured view and proprioception use H9's moving-head path. The H10 bench begins seated and supplies no standing transition.

## Experimental protocol

Use the separate six-case development cohort to assess reach, seating fit, disturbances and directional transfer. Freeze the matched held-out fixtures with [the audit harness](../tools/unity/PelvicTransferStudy.cs) and use the guarded Unity project with `-Study Pelvis`. Verify source and configuration hashes before launching scoring. Preserve early physical failures and original logs as well as the final protocol.

The eleven held-out manipulation cases run H9 Reactive, H10 Anchored with the same new lower-body geometry, H10 Passive, H10 Reactive and H10 Anticipatory in rotating order. They vary distance and cross-body reach, shelf height, elbow configuration, Ball mass, downward loads, a pelvic impulse, seat height, staggered feet, initial pelvic offset, resting joint tone and a second learner's dimensions. The torso and neck policies vary with numerical support mode. H9 remains the earlier bench architecture, and H10 Anchored controls for the added legs and seated fit. The manipulation scorer keeps the original five releases under the 18 mm window, subsequent settlement, total drift and horizontal goal error. Count reach, grasp, loaded lift and final placement separately. Record every unsuccessful or unsettled termination. The limit is 700 shared ticks.

Five additional matched posture probes use the same Ball fixture and a held wrist request without grasping. They compare neutral, forward, backward, left and right inputs with ±1 normalized demand. Sample baseline ticks 20–29, the late pulse at ticks 51–66, and return at ticks 89–104. Demand starts after tick 30 and ends at tick 67. These probes measure the direction and size of changes in bilateral floor share, left-foot share and seat force. Test whether forward demand raises the share at the feet and lowers seat force, backward demand reverses the share, and lateral demands move loading toward the intended foot. Report deviations from both the probe's own baseline and the matched neutral case. Treat peak guard load, unintended collisions and foot slip as separate evidence of physical dependence. Report these effects without counting posture probes as Ball placements.

Preserve [H9 evidence](DYNAMIC_SEATED_SUPPORT_H9.md), the original higher-shelf failure and the earlier 7/11 reference totals. H10 uses a new matched cohort. Do not reinterpret a change in tilt alone as manipulation or locomotion competence.

## Physical results

The initial development run exposed thigh–torso and hand–shin overlap. Its largest measured penetration was 78.1 mm, with a cumulative collision impulse above 1.1 million N·s in the worst run. The final fit shortened the seated collision geometry, moved the hip seam, and cleared the resting hand from the shin. Maximum measured penetration across all 30 final development attempts was 1.48 mm. The 80 held-out attempts used frozen commit `461f904167f49bdf1710089ea8a51b6a43df73e9`. The guarded launch checked 291 input-file digests in both scored cohorts against the working tree and against the files loaded by Unity. [Rejected development summary](evidence/phase-h10-initial-rejected-summary.csv) · [Rejected source audit](evidence/phase-h10-initial-rejected-source.txt) · [Final development summary](evidence/phase-h10-development-summary.csv) · [Development events](evidence/phase-h10-development-milestones.csv) · [Development source audit](evidence/phase-h10-development-source.txt)

### Directional transfer with the wrist held

Entries show baseline → late pulse → return. Feet share is `(left + right) / (seat + left + right)`. Left share is `left / (left + right)`. These use measured contact-normal forces. H10 Anchored loads its rigid joint and has zero seat load in this fit. H9 has no feet telemetry. Every isolated H10 posture probe registered zero guard load.

| Policy / demand | Feet share of seat and feet (%) | Left share of feet (%) | Seat force (N) |
| --- | ---: | ---: | ---: |
| Passive, all demands | 62.34 → 62.47 → 62.47 | 40.07 → 40.05 → 40.05 | 46.68 → 46.53 → 46.53 |
| Reactive, neutral | 46.94 → 46.83 → 46.83 | 49.68 → 49.69 → 49.69 | 65.84 → 65.97 → 65.98 |
| Reactive, forward | 46.94 → 43.51 → 46.80 | 49.68 → 54.41 → 49.73 | 65.84 → 70.14 → 66.01 |
| Reactive, backward | 46.94 → 48.34 → 35.46 | 49.68 → 49.36 → 51.39 | 65.84 → 81.29 → 80.17 |
| Reactive, left | 46.94 → 45.81 → 46.85 | 49.68 → 60.53 → 49.70 | 65.84 → 67.23 → 65.95 |
| Reactive, right | 46.94 → 47.25 → 46.85 | 49.68 → 39.25 → 49.71 | 65.84 → 65.46 → 65.96 |
| Anticipatory, neutral | 45.12 → 45.03 → 45.03 | 49.73 → 49.73 → 49.73 | 68.10 → 68.20 → 68.21 |
| Anticipatory, forward | 45.12 → 61.09 → 44.90 | 49.73 → 54.93 → 49.75 | 68.10 → 48.28 → 68.36 |
| Anticipatory, backward | 45.12 → 57.55 → 38.45 | 49.73 → 47.53 → 56.08 | 68.10 → 59.39 → 76.44 |
| Anticipatory, left | 45.12 → 44.40 → 45.00 | 49.73 → 75.48 → 49.73 | 68.10 → 68.97 → 68.25 |
| Anticipatory, right | 45.12 → 45.37 → 45.00 | 49.73 → 24.47 → 49.73 | 68.10 → 67.77 → 68.25 |

Anticipatory forward demand moved 16.06 percentage points more total contact load onto both feet than the matched neutral pulse and lowered seat force by 19.92 N. Left and right anticipation shifted the left share by +25.75 and −25.26 points relative to neutral. Both active policies raised foot share during the backward pulse, contrary to the expected direction, and returned with higher seat loads. Directional transfer was tested on one matched physical configuration.

### Reaching and loaded manipulation

Counts are out of 11 per policy. A settled object can be outside its destination. Pose and effort values below are medians across all manipulation attempts, including failures.

| Policy | Reach / grasp | Loaded hold | Target support / release passed | Complete placement | Settled anywhere |
| --- | ---: | ---: | ---: | ---: | ---: |
| H9 reactive | 9 / 9 | 7 | 7 / 7 | 7 | 11 |
| H10 anchored | 11 / 11 | 0 | 0 / 0 | 0 | 11 |
| H10 passive | 11 / 11 | 2 | 1 / 0 | 0 | 10 |
| H10 reactive | 11 / 11 | 4 | 4 / 4 | 2 | 11 |
| H10 anticipatory | 11 / 11 | 6 | 6 / 6 | 4 | 11 |

| Measurement | H9 | Anchored | Passive | Reactive | Anticipatory |
| --- | ---: | ---: | ---: | ---: | ---: |
| Peak pelvis displacement (mm) / angle (°) | 0 / 0 | 0 / 0 | 105.13 / 25.69 | 105.35 / 19.19 | 105.05 / 23.07 |
| Peak torso angle (°) / head displacement (mm) | 8.26 / 33.10 | 19.15 / 104.36 | 44.40 / 326.13 | 35.51 / 280.69 | 35.87 / 250.70 |
| Peak physical COM displacement / estimated COM RMSE (mm) | — | 40.29 / 110.83 | 137.13 / 115.64 | 138.27 / 97.35 | 133.23 / 93.82 |
| Mean seat / left / right contact load (N) | — | 0 / 16.34 / 16.34 | 38.86 / 44.60 / 52.36 | 35.88 / 44.87 / 46.15 | 44.11 / 43.58 / 42.51 |
| Cumulative seat / left / right contact (s) | — | 0 / 13.04 / 13.04 | 9.37 / 11.47 / 10.96 | 9.89 / 11.19 / 11.18 | 11.11 / 12.29 / 12.29 |
| Seat loss after tick 18 (50 ms samples) / peak slip (m/s) | — | 243 / 0.00 | 29 / 1.28 | 1 / 1.94 | 2 / 1.93 |
| Mean guard force / peak guard force (N) / mean guard torque (N·m) | — | — | 26.76 / 220.40 / 0.106 | 4.49 / 243.14 / 0.000 | 3.61 / 71.07 / 0.075 |
| Arm / postural / leg work (J) | 17.29 / 2.21 / — | 13.63 / 6.65 / 0.03 | 29.51 / 20.13 / 2438.13 | 30.02 / 34.62 / 1274.83 | 34.63 / 42.44 / 1551.73 |
| Leg effort (N·m·s) | — | 9.75 | 463.81 | 447.05 | 470.78 |
| Collision duration (s) / accumulated impulse (N·s) / peak penetration (mm) | 0 / 0 / 0 | 0 / 0 / 0.01 | 10.43 / 514.35 / 0.97 | 1.57 / 43.66 / 1.05 | 0.57 / 27.31 / 1.15 |
| Ball / joint-chain wrist estimation RMSE (mm) | 6.94 / 0.060 | 11.48 / 0.015 | 18.80 / 0.122 | 13.50 / 0.075 | 10.71 / 0.069 |

H10 Reactive completed the raised-seat and staggered-foot cases. Anticipatory also completed home-neutral and looser-tone. The higher shelf failed in all five conditions. Among completed placements, release-window drift, drift through settlement and final horizontal error were 1.76–3.51, 6.17–13.35 and 36.67–42.16 mm for H9, 2.46–5.19, 15.25–22.88 and 36.67–47.38 mm for H10 Reactive, and 1.90–4.36, 9.28–20.15 and 32.73–60.85 mm for H10 Anticipatory. Both active H10 conditions also had one penetration failure and one settlement outside the destination. One passive attempt was still waiting for rest at the limit.

The pelvic disturbance applied about 0.78 N·s to the three movable conditions. The active controls first registered a correction at the next 50 ms sample. Passive failed before the first planned Ball load and the active conditions received one and two load ticks. H9 received all five Ball load ticks and completed without the pelvic impulse, which its fixed reference cannot accept. All three movable conditions failed loaded hold. Sampled peak guard forces across all manipulation trials reached 393, 722 and 773 N for Passive, Reactive and Anticipatory. Peak manipulation penetration across the cohort was 2.57 mm. The constraint and contacts can carry substantial impulse even when the mean guard force falls. The work metric integrates absolute torque × angular speed, including corrective effort during slipping and unstable contacts. It does not measure physiological energy. These data support isolated directional control and some physically completed placements. They leave guard dependence, high displacements, posterior redistribution, sensory calibration and whole-body balance unresolved. [All 80 outcomes](evidence/phase-h10-heldout-summary.csv) · [Sampled events](evidence/phase-h10-heldout-milestones.csv) · [Verified held-out sources](evidence/phase-h10-heldout-source.txt)

## Household demonstration and restoration

Open `Assets/Scenes/DreamMachine.unity` in Unity 6000.3.19f1 and press Play. Choose **Physical development → Ball / switch learner → H10 options**. Choose **H10 anchored**, **H10 passive**, **H10 reactive** or **H10 anticipatory** to begin a real Ball attempt. Read seat and foot loads, torso and head angles, guard force, mass center and leg work in the tray. Use **Simulation** to run, pause or single-step. After settlement, use **Earlier attempt**, **Play / pause** and **Next frame** to inspect the measured lower body and object. **H9 options** restores the earlier comparison row. H5–H8 remain on their existing controls. The physical collision proxy is visible beside the learner's household avatar. Whole-body skinned retargeting and garment clearance remain open.

In the isolated Unity household, Arthur (seed 303) displaced the real Ball and failed Reactive loaded hold at tick 306. His open and camera-off runs produced the same evidence and world bytes. Alice (seed 404) completed a Reactive loaded lift, hold, placement and release in her separate run at tick 263. Arthur completed under Anticipatory at tick 254. Anchored recorded zero pelvis travel and Passive reached 105.05 mm. Both failed loaded hold. Fresh Unity processes restored Arthur's Reactive failure and Alice's Reactive success, including individual identity, saved object position, spatial belief, and replayable body poses and contacts. The two checkpoint digests were `d23ed5ea917212271bfb88238ff725eef49e5217fa10e424ec2f20d97fb85b54` and `f26fd30fa7c1d70d347ae1cb534ca2b42a19f5a2d7a77484d046cc2751f8071f` respectively. Private screenshots and full timestep trajectories stay in the isolated product's local data directory.

The world checkpoint records the real settled Ball and links append-only personal experiences to the physical tape. Tape version 8 adds 476 bytes per record to the version 7 layout and can read earlier Ball tapes. The replay stores native body poses and forces. Settled restore does not rebuild a live constraint graph. The support policies are engineered and have no H10 acquisition, calibration retention, transfer or inheritance results. Evidence-linked Library I generalization, Library II construction, and exact mid-contact continuation remain open. [Shared developmental requirements](MASTER_WORKSTREAM_TRACEABILITY.md#h10-shared-developmental-requirements)

## Native performance

The table shows median milliseconds per shared tick from the 55 physical manipulation attempts, including failures.

| Policy | PhysX | Lower-body command | Posture command | Sensor and contact processing | Depth | Fusion |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| H9 reactive | 1.108 | — | 0.016 | 0.029 | 0.203 | 0.003 |
| H10 anchored | 1.339 | 0.118 | 0.020 | 0.067 | 0.197 | 0.003 |
| H10 passive | 1.617 | 0.120 | 0.025 | 0.125 | 0.215 | 0.003 |
| H10 reactive | 1.496 | 0.126 | 0.026 | 0.105 | 0.201 | 0.003 |
| H10 anticipatory | 1.461 | 0.123 | 0.028 | 0.103 | 0.200 | 0.003 |

Unity uses 200 Hz physics, 20 Hz manipulation/force samples, and 10 Hz depth. Commands and perception use bounded arithmetic and prior readings. No language model runs in this loop. One native household station is active at a time. Simultaneous multi-learner native stepping and incremental per-body memory remain unmeasured.

The camera-off household run with trace instrumentation took 2.867 ms per 50 ms shared tick. PhysX accounted for 1.547 ms, lower-body commands for 0.129 ms, posture for 0.033 ms, sensor/contact processing for 0.116 ms, depth for 0.200 ms, and fusion for 0.007 ms. The observed run took 4.898 ms per tick while making explicit captures. Open and closed peak whole-editor working sets were 3.48 and 3.47 GB. The working set covers the entire loaded project. DX12 render submission measured 1.54 ms live and 1.46 ms during replay. Restore publication and validation took 64.56 ms for Arthur and 60.98 ms for Alice. Their respective settled checkpoints were 23,488 and 23,422 bytes, with 426,431 and 366,704 byte evidence tapes.

The paired Release kernel benchmark ran after the isolated Unity process exited. It used the 16 × 16 Laptop grid, seed 11, 30 warm-up ticks and 2,000 timed ticks per process. Sixteen alternating four-person Living pairs measured median throughput of 33,460 ticks/s for H9 and 33,495 for H10, with ranges of 32,029–34,440 and 32,291–35,092. Eight alternating 12-person kernel pairs measured 20,620 and 20,659 ticks/s, with ranges of 20,129–20,996 and 20,369–21,031. The four-person cases each allocated 390,120 current-thread bytes and produced 27,575-byte checkpoints on both revisions. Both populations' paired ranges overlapped. These kernel measurements exclude the native station. [Paired Release samples](evidence/phase-h10-kernel-paired.csv)

## Automated verification and reproduction

Release .NET passed 138/138. Unity 6000.3.19f1 Edit Mode passed 139/139 with zero failures, skips or inconclusive tests. Eight separate DX12 household processes passed the H10 mode, learner, observation and restore assertions. The rendered live, replay, anchored and passive scenes were inspected at 1280 × 720. MCP reported the owner editor in the `DreamMachine` scene with compilation idle. The native experiment and renders ran in a separate product and data directory.

The C.1.4 native regression reproduced the existing recovery counts across 32 attempts at 5 ms. Both active controls recovered 8/8 with no body contact, the combined reference recovered 5/8, and early cancellation alone recovered 0/8. No condition completed a step. [C.1.4 rerun](evidence/phase-h10-c14-regression.csv)

The prior H9 successful transfer and failed return and the H8 successful transfer restored in separate Unity processes with their original checkpoint bytes. The H5–H9 tracked evidence remained unchanged. The isolated H10 suite and native checks reported no `QuaternionToEuler` error or native crash.

Run the Release .NET suite with `dotnet test dotnet/DreamMachine.Core.Tests -c Release --no-restore --nologo`. For the native experiment, use a separate Unity project copy with `productName: Dreamer Audit Isolated Smoke`. Run the commands below from the pinned protocol revision to reproduce its audited physical sources and package files.

```powershell
.\tools\unity\Run-VisualPlacementAudit.ps1 -ProjectPath $scratch -Study Pelvis -Phase Development -LogFile "$env:TEMP\dreamer-h10-dev.log"
.\tools\unity\Run-VisualPlacementAudit.ps1 -ProjectPath $scratch -Study Pelvis -Phase HeldOut -LogFile "$env:TEMP\dreamer-h10-heldout.log"
```

For household verification, copy `tools/unity/HouseholdArmSmoke.cs` to the scratch project's `Assets/Editor`. Run `HouseholdArmSmoke.H10Run`, `H10ObserverClosed`, `H10Alice`, `H10Restart`, `H10RestartAlice`, `H10Anchored`, `H10Passive` and `H10Anticipatory` via Unity `-batchmode -force-d3d12 -executeMethod`, each in its own process. Run the first three in that order so the comparison and restore checks have their input artifacts. [Unity harness index](../tools/unity/README.md)

## Next dependency

Freeze a repeatable, unladen partial seat-unloading test with both feet planted. Score sustained reduction of seat force, foot slip, pelvis momentum, guard impulse, and controlled return after removing the demand. Tune against the backward-direction error and require zero measured guard load on fresh seat heights, foot stances and learner anatomies before adding a supported sit-to-stand transition. Keep the rigid and failed H10 attempts as controls. Independently measure a controlled loss of balance before developing native household gait. Active gaze, skinned alignment, protective responses, assistance from learned coordination and exact active-contact restoration remain open.
