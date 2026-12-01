# Procedural movement scaffold

Kernel scaffolding for a growing humanoid and a developmental motor. The household walker, `GroundedGait`, and the H14 gaze station are unchanged. This slice is structure: curves, stage gates, and empty bridges. It is not a walking character.

## What runs

- `ProceduralRig` is a 16-bone parent-before-child chain (pelvis, spine, neck, head, both arms, both legs). It is born at development day 0, so standing height is the seeded newborn height (about 0.48–0.54 m).
- Bone lengths are sampled from the existing `HumanoidAnatomy.AtAge` curve. There is one growth implementation. The neutral newborn head is about a quarter of standing height and the adult head about an eighth, before the small per-seed head scale. The shin bone includes ankle height so thigh + shin + spine + neck + head equals standing height.
- `ProceduralRig.Advance(days, sleeping)` grows only when `sleeping` is true, then clamps at `HumanoidAnatomy.AdultAgeDays` (6). An awake call leaves every length alone.
- `ProceduralMotor` keeps joint angles, perceived targets, a mass-weighted center of mass, and a support interval. `Tick(dt)` blends angles toward targets and refreshes the pose. Buffers are created in the constructor. A tick does not allocate. Pass `WorldSimulation.Dt` (0.05 s). The scaffold does not skip ticks; the caller decides how many run per frame.
- Stages are lie, roll, crawl, stand, walk. Lie needs no skill. Each later stage opens at skill 0.6 only after the previous one is open. A walk skill of 1 with the earlier skills still closed stays at lie.
- `Practice(stage, meanAbsError)` adds at most 0.25 skill, and only on the next closed stage. Error is the child's own joint error in radians. At or above 0.25 rad the attempt adds nothing. An open stage does not gain more skill.
- `Perceive(float[])` copies `JointNames` radians (hip, knee, shoulder, elbow, head, torso) onto those bones. It does not accept a parent walker, genome, or skill value. Neck, hand, and foot hinges stay at 0 because that pose has no channel for them.
- Support depends on the open stage. Lie and roll use the spine plus a trunk patch. Crawl uses the knees and hands with a 2 cm pad. Stand and walk use the two feet, with the heel 32% of foot length behind the ankle. The root stays upright in every stage. The stage does not lay the body on the floor.
- Positive bone angle swings the rest direction toward +X (forward). +Y is up. Lateral offsets are +Z to the left. This sign is not calibrated to `GroundedGait`.
- `BodyClearance` clamps every joint target to a baby-versus-adult range. Each bone is a capsule whose radius is a fraction of that bone's current length, so it grows with the shared anatomy curve. Pairs that are not parent and child are listed once. Overlap deeper than 1 mm rejects the pose step and pulls those joint targets back toward the last clear pose. A gap from that slop out to 8 mm is a self-touch event whose patch ids are the matching `BodySegment` values. Surface contact is kept. There is still no translated fall: a fall in the collision test is only a sequence of poses.

## What is stubbed

| Bridge | File | Behavior now |
| --- | --- | --- |
| `IPoseTeacher` | `ProceduralBridges.cs` | `TryCopyObservedPose` should write `JointNames.Count` perceived radians. `UnavailablePoseTeacher` returns false. No video decode, MediaPipe graph, or DeepMimic reward. |
| `IGrabAnchor`, `GrabSites` | same | Names torso, both hands, and head support as a bone plus a fraction along it. `FixedGrabAnchor` only stores that site. No `ConfigurableJoint`, carry, or feed. |
| `ILimbSense` | same | `ProceduralMotor.CopyLimbState` copies bone angles and writes effort 0. No sense reads it. |

`ProceduralRigView` (`Assets/DreamMachine/Unity/ProceduralRigView.cs`) is a viewer. `Show` places empty child transforms at the kernel joint positions: Unity `(x, y, z) = (-lateral, up, forward)`. If a `Rigidbody` is on the view root it is held still with `linearVelocity`, `angularVelocity`, and `linearDamping`. The view does not create that body, does not simulate, and is not in `DreamMachine.unity`. When VRM models are attached, their spring-bone and cloth colliders must use these same capsules and the same growth scale. Do not give the character a second collider set or a mesh collider.

## Gaps

1. `WorldSimulation` does not construct or tick a `ProceduralMotor`. Sleep growth of this rig is not tied to the household clock. `WalkLearner` is still the family's walker.
2. No root translation, prone or supine orientation, or torque. A fall is not simulated. Balance is a center-of-mass interval, not a physical recovery. Joint limits and capsule rejection are in `BodyClearance`.
3. Masses are placeholder densities. Shoulder attachment is the top of the spine bone. The living view still hangs the arms at 82% of the torso.
4. Skill is not saved, does not decay, and does not reinforce a stage that is already open. Nothing schedules which stage an observed pose belongs to.
5. Pose teacher, grab joints, and proprioception stop at the interfaces above. Senses, NPCs, and the archive do not call them.
6. The Unity view has no meshes and was not opened in the editor. Hinge rotations are not applied to the transforms.

## Verification

Kernel tests are `ProceduralMovementTests` and `SelfCollisionTests`. They cover sleep versus awake growth, the head fractions, the ordered stage gate, a perceived pose that tracks while awake, elbow limits at newborn and adult size, an arm fold that would enter the body and is rejected, and lie, roll, crawl, stand, walk, plus a scripted fall-and-recover pose sequence at both sizes with no capsule penetration. That fall is a list of joint targets only. The rig does not translate and does not simulate a physical fall. The cloud run does not include the Unity editor, so the view script is unchecked. H14 cohorts stay blocked on a local Unity 6000.3.19f1 run and were not part of this slice.

## Not in this slice

No change to H14, the scene, package manifest, or the full benchmark. `com.coplaydev.unity-mcp` stays in `Packages/manifest.json`.
