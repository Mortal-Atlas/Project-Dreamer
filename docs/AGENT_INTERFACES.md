# Agent interfaces

Agent A (`feature/cognition-p0`) is the only authority for these shared contracts. Agent B (`feature/dreams-ui-p0`) consumes them. Dream rendering is a view of A's construction state. Do not add a second sensory, memory, or dream-content model.

Code: `Assets/DreamMachine/Core/Interfaces/AgentReadModels.cs`, type `DreamMachine.Interfaces.AgentInterfaceReader`.

`AgentInterfaceReader.Read(AgentPersistentState, simMs)` returns a `IndividualMindView`. It copies existing objects. It does not step the simulation, train weights, or invent missing senses.

| View | Source | What B may display |
| --- | --- | --- |
| `SensoryFrameView` | `SharedMentalCanvas` frames and entities | Real canvas content. Empty fields stay empty. |
| `ExperienceItemView` | `ExperienceBuffer` timeline | Provenance and progress. Not a new buffer. |
| `CallosumActivityView` | `ArtificialCorpusCallosum` plus wetware spike/plasticity counts | Queue depth, completeness, packet counts, plasticity updates. |
| `MemoryProvenanceView` | Libraries I–III | Attribution, origin, statement. External material is not autobiographical. |
| `DreamConstructionView` | `ProgressiveDreamSession`, `DreamArchive`, canvas id | Frames built so far, source memory ids, render status mapped from `DreamRenderStatus`. |
| `CheckpointCognitiveView` | Which subsystems are non-null on the agent | A checklist of what a restore must still hold. It does not write a checkpoint. |

Render status strings: `pending`, `complete`, `unavailable`, `failed`. `ProceduralOnly` and `StaleRejected` map to `unavailable`. A missing dream session is `unavailable` with `Missing` listing `active-dream`.

If a field is absent, `Missing` names it. Do not fill it with a placeholder cue.

Additive changes belong in this file first. Agent A implements them. Agent B does not fork the types.
