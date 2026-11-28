# H11 · foundational integration and partial seat unloading

H11 resumes from [H10](DYNAMIC_PELVIS_H10.md) at `1499759c464af9ddeca6ad3ff3a2e67b745e9f41`. In H10 the isolated anticipatory forward probe raised the measured foot share from 45.0% to 61.1% and reduced seat force by 19.9 N with zero measured guard load. Lateral transfer followed demand and backward transfer went in the opposite direction. Anticipatory manipulation completed 4/11 compared with 7/11 for the H9 reference. All higher-shelf lifts failed and mobile manipulation could load the guard substantially. These stay as the prior results.

## Preregistered native protocol

The existing seated torso, leg, head and arm assembly runs on the fixed 50 ms world tick with ten 5 ms native substeps. The wrist holds the same engineered request throughout. The Ball remains physically present on the floor, 0.72 m right and 0.55 m forward of its original position. It receives no test force and any measured Ball–body interaction fails stability. The fixed floor and fixed seat supply physical support. The unpowered pelvis travel limit remains present and its measured impulse is scored. There is no backrest, harness drive, collision disable, positional correction or active manipulation. The initial posture and shape are set before stepping.

The frozen [experiment](../tools/unity/SeatUnloadingStudy.cs) evaluates eight fresh fitted configurations across Arthur and Alice, with four settings per learner. The protocol varies anatomy by identity and developmental age, fixed seat height (−10 to +11 mm from nominal) and surface depth (200–268 mm), foot stagger (−24 to +21 mm), initial pelvic offset and initial torso pitch (−2.5° to +2°). Each fit pairs passive, reactive and anticipatory with neutral and forward demand, for 48 trials with alternated condition order. Neutral repeats are same-fixture controls. The first 66 ticks include a baseline at ticks 47–66. Forward demand ramps to 0.8 of the H10 command over 12 ticks, holds through tick 114, then ramps back over 12 ticks. The late return window is ticks 147–166. The separate development cohort contains twelve matching neutral/forward pilots and twenty-four diagnostic trials, with H10's geometry, Ball position, phase windows and ±1 sagittal demands. Each diagnostic varies whether the perturbation reaches leg geometry, torso lean, both or neither. Neutral feedback and the wrist request stay available throughout. Diagnostic rows cannot count toward the primary gate.

All gates below must pass in a forward trial. A failed gate cannot be compensated by a high score in another.

| Gate | Acceptance criterion |
| --- | --- |
| Controlled partial unloading | Mean baseline seat force at least 20 N. For at least 15 consecutive samples (0.75 simulated seconds) at plateau, seat force stays between 5 N and 85% of baseline. Plateau foot share rises by at least 8 percentage points of measured seat and foot contact-normal load. |
| Planted feet | Each foot registers at least 5 N normal force and at least 44 ms of contact per 50 ms sample from onset through return. The 5 ms substep quantization permits one missed substep. Worst contact-point slip at most 0.035 m/s and horizontal foot proxy drift at most 12 mm per foot from onset. |
| Zero measured guard load | Over the entire attempt, integrated guard force magnitude at most 0.001 N·s and integrated guard torque magnitude at most 0.001 N·m·s. The limits are analytical tolerances at a 5 ms sampling interval. Hardware sensor calibration is outside this simulation. |
| Bounded instability and support inventory | From onset seat force stays at least 5 N, pelvis travels at most 60 mm, pelvis and torso excursion from upright stay within 18°, and pelvis speed stays within 0.16 m/s. Monitored non-support contact impulse at most 0.25 N·s and maximum overlap at most 2 mm. Any Ball body contact in the attempt fails this gate, with a 0.02 N window threshold for pads. |
| Controlled return | Mean seat force within the larger of 5 N and 10% of its baseline. Feet share within 5 percentage points of baseline. Peak pelvis speed at most 0.025 m/s in the return window. |

The initial preregistration at `ded7d147aa91db5d9e05656b5e1c021d545b98c0` left the Ball in its historical position. All 48 scored trials, including all 24 neutral controls, were rejected by the pre-existing contact gate. The amendment removes that experimental interference, locks eight new configurations, and records pad load, other contacts and Ball displacement independently. It keeps every numeric acceptance threshold, controller and time window. The original cohort remains part of the evidence.

Run both cohorts from an isolated Unity 6000.3.19f1 project named `Dreamer Audit Isolated Smoke`. The audited launcher inventories source and configuration and validates the hashes inside Unity. It requires a committed protocol before starting held-out execution. The full timestep trace remains local.

```powershell
.\tools\unity\Run-VisualPlacementAudit.ps1 -ProjectPath $scratch -Study Unloading -Phase Development -LogFile "$env:TEMP\dreamer-h11-dev.log"
.\tools\unity\Run-VisualPlacementAudit.ps1 -ProjectPath $scratch -Study Unloading -Phase HeldOut -LogFile "$env:TEMP\dreamer-h11-heldout.log"
```

## Seat-unloading results

The amended study at `673ed1c0e4dfce9977ce778b7354e6275361a7d8` verified 291 source and configuration digests in each cohort. It completed 36 development trials and 48 held-out trials. No unladen development or held-out trial registered pad load, other Ball contact or horizontal Ball movement at the reported resolution. The historical diagnostic kept the H10 geometry and showed 0.79–0.85 N of early Ball pad force. The original 48 fitted trials remain rejected by design. All subsequent acceptance results below use the fresh cohort.

| Forward policy | Sustained unloading | Planted feet | Guard | Stability | Return | All gates |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Passive | 0/8 | 5/8 | 4/8 | 0/8 | 5/8 | 0/8 |
| Reactive | 2/8 | 5/8 | 7/8 | 2/8 | 4/8 | 0/8 |
| Anticipatory | 0/8 | 2/8 | 7/8 | 6/8 | 4/8 | 0/8 |

Reactive unloaded the seat by 20.63 N in Arthur's short-seat fit and 27.61 N in Alice's high-seat fit. Both held the reduction for all 36 measured plateau ticks and raised the feet's share by 16.69 and 21.90 percentage points. Arthur's feet stayed in contact but slipped at up to 0.086 m/s, exceeding the 0.035 m/s gate. The guard registered 6.66 N·m·s of angular impulse. His seat returned to just 29.85 N from 78.49 N at baseline. Alice satisfied planted-foot and guard criteria, but registered 18.31 N·s of monitored non-support contact and returned to 42.01 N from 88.70 N. Her run qualifies neither as a stable unload nor a completed return. Anticipatory reduced seat load by 16.13 N in Arthur's short-seat fit, but sustained the required reduction for just 12 ticks. The matched neutral controls also expose fit dependence. Five Reactive and six Anticipatory neutral trials passed planted, stability and return together. No Passive neutral trial passed the stability gate. Passive non-support contact was substantial even in the nominally quiet conditions. The seated support envelope therefore still needs work before an unsupported transition.

The support forces are computed from the measured normal component of native contact impulse. The unchanged quiet controls, recorded foot contact points, impulse totals, and distinct guard angular/linear channels expose otherwise hidden support. The non-support metric adds the monitored pelvis/leg and arm/torso collision channels as a conservative rejection measure. It is not a whole-body energy budget.

[Initial rejected results](evidence/phase-h11-interference-heldout-summary.csv) · [Initial source audit](evidence/phase-h11-interference-heldout-source.txt) · [Amended development](evidence/phase-h11-unloading-development-summary.csv) · [Amended held-out results](evidence/phase-h11-unloading-heldout-summary.csv) · [Amended held-out source audit](evidence/phase-h11-unloading-heldout-source.txt) · [Selected samples](evidence/phase-h11-unloading-milestones.csv)

## Backward-transfer diagnosis

The historical staggered fit reproduced H10's backward error. The table shows percentage of measured support at both feet during the backward pulse, and the late return. The torso and leg channels were independently withheld while keeping the same geometry, actuator bounds and neutral feedback.

| Policy and released demand channel | Late pulse (%) | Late return (%) |
| --- | ---: | ---: |
| Reactive, neither | 46.83 | 46.83 |
| Reactive, torso lean only | 41.72 | 46.87 |
| Reactive, leg geometry only | 56.98 | 28.57 |
| Reactive, both | 48.34 | 35.46 |
| Anticipatory, neither | 45.03 | 45.03 |
| Anticipatory, torso lean only | 39.72 | 45.04 |
| Anticipatory, leg geometry only | 55.97 | 36.03 |
| Anticipatory, both | 57.55 | 38.45 |

The torso-only response decreases foot share and returns close to neutral in both controllers. The error requires the leg geometry channel in this fixture. Bench forward is +Z. The torso rotates about local X with the same sign as demand, consistent with the torso-only measurements. The leg path subtracts 52 mm times sagittal demand from its virtual foot-span input. A negative demand therefore increases the requested hip-to-ankle horizontal span while the soles remain constrained by their real contact patches. The shared sagittal solver maps the span and height into a knee angle and then into hip/ankle commands, with fitted limits and torque saturation. The reactive target-foot share and negative anticipatory height offset alone do not guarantee a decrease in measured foot normal force. The estimate includes pelvis motion but only its lateral component enters the anticipatory bias. Lumbar feedforward continues to use the same wrist lever. These mechanisms explain how the leg target can oppose torso-only behavior without a global coordinate inversion. The combined response is nonlinear. A sign flip is not a validated correction.

The data identify the channel responsible in the original fit. They do not isolate an individual joint gain or establish that every fitted posture is mechanically capable of the requested transfer. The next diagnosis should hold sole geometry constant and separately perturb vertical extension and sagittal span, with actual contact point, momentum and signed joint torque recorded before changing the shared controller. [Controller](../Assets/DreamMachine/Unity/NativeSeatedLegs.cs) · [Load plan](../Assets/DreamMachine/Core/Body/SeatedLoadTransfer.cs) · [Sagittal fit](../Assets/DreamMachine/Core/Body/GroundedGait.cs)

## Causal developmental slice

The [Minimum Viable Squire register](MINIMUM_VIABLE_SQUIRE.md) maps the body, hearing, touch, sensor frames, learned control, library and development dependencies. The narrow executable result is an evidence-driven motor update in Arthur's existing supported household station. The researcher offers the grasp goal. The actuation sees opposing contact and relative motion, not an assigned success. The station's engineered rule increases the cap after a failed hold with at least two slip ticks and preserves the record. Two native failures (6 and 7 slip ticks) raised the cap from 0.18 to 0.46 to 0.74 N. A native lift succeeded. The settled tick-235 checkpoint contained 23,008 bytes, including the learner's original evidence and the new attempts.

A separate Unity process restored exact bytes. Arthur's retained effort cap was reconstructed from the archived physical outcomes and linked to his firsthand record `motor:h2:grip:2`. The test confirmed that Alice did not own that record. The three native comparison arms read identical checkpoint bytes, body seed, object, station and position. In the counterfactual arms the cap was masked to the initial value or replaced with the fixed engineered reference. All personal memories stayed intact. The counterfactual attempts were kept as researcher evidence. They did not write memories into either learner.

| Grip command | Cap (N) | Slip ticks | Held ticks | Lift (mm) | Physical result |
| --- | ---: | ---: | ---: | ---: | --- |
| Initial cap, retained setting masked | 0.18 | 6 | 0 | 0.00 | Hold failed |
| Retrieved from Arthur's practice | 0.74 | 0 | 12 | 58.40 | Lifted, held, released |
| Fixed engineered reference | 3.20 | 0 | 12 | 57.53 | Lifted, held, released |

The live UI then used 0.74 N, reproduced the 58.4 mm lift and returned the same Arthur to Living at tick 307. This establishes causal use of one retained parameter in the familiar task. It has one learner and one fixture for causal scoring. Independently chosen intentions, explicit predictive branching and transfer to the household Ball remain open. The grip-cap update is traceable across sensation, physical outcome, append-only memory, restored policy and later command. [Matched native outcomes](evidence/phase-h11-grip-retention.csv) · [Verified fixture inputs](evidence/phase-h11-grip-source.txt) · [Unity harness](../tools/unity/HouseholdPracticeSmoke.cs)

The separate H5 path already shows physical displacement → learned Ball sighting or site absence → retrieval → changed inspection location, with different Arthur/Alice beliefs and settled object continuity. Library III owns firsthand records on both paths. H2's reconstructed cap and H5's current site model are narrow learned-state projections. Library I's general knowledge can be queried in experimental code, but it does not retrieve a generalized physical relationship from either path at runtime. Library II's proposals and matched factorial exist in the Discovery Room and search experiments. The native station still gets an assigned command. H11 therefore provides no first-person candidate generation or full three-library behavioral advantage. The next minimum scenario should retrieve one sourced Ball relationship, generate two bounded inspect/approach alternatives, enact the selected one and retain correction after fresh-context and restart controls. Selection should allow safe inaction. Compare retrievable versus masked evidence at equal time and access, and record candidate prediction before action. [H5 causal sighting boundary](HOUSEHOLD_TRANSFER_H5.md#spatial-evidence-and-learner-history) · [Existing library experiments](LIBRARY_OBSERVATORY.md)

## Runtime independence, regressions and cost

The owner editor's `NoSubscription` messages came from the model selector inside `com.unity.ai.assistant` calling Unity Generators. The shared kernel and Dreamer runtime assemblies have no reference to that service or package. In the separate scratch project, removing only the AI Assistant manifest entry and letting Unity resolve dependencies left MCP present and AI Assistant absent. Both DX12 clock smoke processes completed with no `NoSubscription` error. Control and observed runs advanced to tick 1,140 and produced the same world hash, learner checkpoint SHA-256 and 18,184-byte save. The observed run also exercised the pause/step and tray paths. The scratch manifest and lockfile were then restored. The owner package list and Unity MCP connection remained intact.

Release .NET passed 138/138, and Unity 6000.3.19f1 Edit Mode passed 139/139. Eight fresh H5–H10 restore runs checked earlier success and failure states, identity, Ball pose and replay. The first H5 invocation rejected the valid non-H5 primary checkpoint because its harness demanded two transfers of both the current world and the incoming archive. The harness now checks the archive for those two records, then uses the shared valid-world check for atomic replacement. The H5 success and failure restored at ticks 203 and 407 on rerun. H10 open and camera-off household runs again produced identical authoritative trace and checkpoint bytes. The C.1.4 native study repeated 32 trials at 5 ms. Both active variants recovered 8/8, the combined reference 5/8, and early cancellation alone 0/8. No step completed. The inspected DX12 live and replay frames show the physical assembly beside the displayed character skin. This remains a retargeting gap. [C.1.4 regression data](evidence/phase-h11-regression-c14.csv)

Across the eight forward fits per policy, median PhysX time was 1.273 ms/tick passive, 1.201 reactive and 1.240 anticipatory. Total instrumented time, including physical stepping, control, sensors and CSV output, was 1.526, 1.456 and 1.504 ms per 50 ms tick. H10's restarted observer comparison measured 3.326 ms/shared tick with the human-facing camera disabled and 5.408 ms during explicit DX12 captures. The live and playback render submissions took 1.998 and 1.641 ms. The open run's peak whole-editor working set was about 3.46 GB. These whole-editor figures do not isolate native per-character memory. No H11 production checkpoint or tape schema changed. Native multi-individual scaling, graphics costs on Android, and exact live-contact restoration remain open.

The paired Release kernel benchmark ran after the isolated Unity tests on the Laptop 16 × 16 grid and seed 11, with 30 warm-up and 2,000 measured ticks per process. In 12 alternating four-person Living pairs the H10/H11 medians were 33,962 and 34,578 ticks/s. Eight 12-person kernel pairs measured 21,634 and 21,452 ticks/s. Both populations' ranges overlapped. Current-thread allocation was 390,120 bytes and the Living checkpoint was 27,575 bytes in both revisions. The shared kernel sources were unchanged in H11. The benchmark excludes the native station. [Paired samples](evidence/phase-h11-kernel-paired.csv)
