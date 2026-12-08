# Agent interfaces

Agent A (`feature/cognition-p0`) is the only authority for these shared contracts. Agent B (`feature/dreams-ui-p0`) consumes them. Dream rendering is a view of A's construction state. Do not add a second sensory, memory, or dream-content model.

Code: `Assets/DreamMachine/Core/Interfaces/AgentReadModels.cs`, type `DreamMachine.Interfaces.AgentInterfaceReader`.

`AgentInterfaceReader.Read(AgentPersistentState, simMs)` returns a `IndividualMindView`. It copies existing objects. It does not step the simulation, train weights, or invent missing senses.

| View | Source | What B may display |
| --- | --- | --- |
| `SensoryFrameView` | Canvas frame plus `SensoryCanvasPayload` | `VisualFeatures` (16), `AuditorySpectrum` (8), `SpatialOccupancy` (8), `TactileForces` (8), `JointAngles` (10), `EntityId`. Zero tensors are omitted and named in `Missing`. |
| `EntityIdentityView` | Canvas entities | Persistent id, source record id, xyz, and the same tensors. |
| `SpatialRelationView` | Canvas relations | Subject, object, predicate, distance, confidence. |
| `PossibilityEvaluationView` | `PossibilityNavigationState.RecentTraces` | Statement, relevance score, selected, rejected. |
| `DreamEpisodeContentView` | `DreamArchive` episodes | Episode id, source memory ids, media sha256 and path, procedural RGBA only when the archive already stored it. |
| `ExperienceItemView` | `ExperienceBuffer` timeline | Provenance and progress. Not a new buffer. |
| `CallosumActivityView` | Callosum plus wetware | Counts plus `SiliconToWetware` and `WetwareToSilicon` copies. Empty vectors are `Missing`, not zeros invented here. |
| `MemoryProvenanceView` | Libraries I–III | Attribution, origin, statement. External material is not autobiographical. |
| `DreamConstructionView` | `ProgressiveDreamSession`, `DreamArchive`, canvas id | Frames built so far, source memory ids, render status mapped from `DreamRenderStatus`. |
| `CheckpointCognitiveView` | Which subsystems are non-null on the agent | A checklist of what a restore must still hold. It does not write a checkpoint. |

Render status strings: `pending`, `complete`, `unavailable`, `failed`. `ProceduralOnly` and `StaleRejected` map to `unavailable`. A missing dream session is `unavailable` with `Missing` listing `active-dream`.

If a field is absent, `Missing` names it (`visual-features`, `auditory-spectrum`, `spatial-occupancy`, `tactile-forces`, `joint-angles`, `source-record`, `media`). Do not fill it with a placeholder cue. Text may condition ComfyUI/LTX only on top of these tensors, entity positions, or an already stored image. A prompt alone is not a reconstruction.

Additive changes belong in this file first. Agent A implements them. Agent B does not fork the types.

The in-game research hub is only a consumer of `AgentInterfaceReader.Read`. Four-condition probe numbers are the outing director's recorded `ExperimentalProbeScore` and `ControlProbeScore`; a delta under 0.02 is labeled null transfer.

`PerceivedPatchView` copies each stored `VisualObservation` color and bounds. Retained eye PNGs stay on `VisualKeyframeMemory`, linked to Library III ids. `MemoryGroundedDream` recombines those stored PNGs through `SharedMentalCanvas` and tags frames RECALLED, IMAGINED, or EXTERNAL. It does not read a live camera or the world scene graph. LTX is conditioned on an IMAGINED frame. Rectangle compositing is a low-fidelity fallback and is not the Dream page image.
