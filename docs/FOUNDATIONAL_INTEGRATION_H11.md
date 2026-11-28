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
