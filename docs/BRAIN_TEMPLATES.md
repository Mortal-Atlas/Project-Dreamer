# Brain template scaffold

Hand-sized circuits, a habit shortcut, and a thin Library III gate. No FlyWire file is in the repo. H14, movement, senses, and voice files were not edited.

## What exists

- `RegionTemplate` is neuron count, spare pool, learning rate, and a prune floor. `Mushroom` is 32 active cells plus 16 dormant, each tied to two of four inputs by `(post % 4)` and `(post * 3) % 4`. `Heading` is an 8-bin ring whose neighbors are `post ± 1`. Those sizes are engineering motifs, not connectome counts.
- `RegionCircuit` allocates its weight buffer once. `Reinforce` steps the live weights and, when their mean absolute value crosses 0.75, turns on one dormant cell. A new cell can pull that mean back under the line, so a later step can recruit another. `Prune` zeros weights below the floor only when `sleeping` is true. Awake calls prune nothing.
- `IConnectomeFile` can describe an external neuron and synapse count. `NoConnectomeFile` returns false. A true result is stored and does not resize the hand template.
- `HabitLoop` reinforces a situation and action with positive reward, freezes at strength 0.8 and 4 repeats, ignores further reward while frozen, and unfreezes when prediction error is above 0.35.
- `LivedMemoryGate` writes each encode and each recall through `LibraryThree.NoteIdea` under a new id. Appendix entries there stay tick-stamped. The gate does not call `Observe`, which still rewrites a live belief's current statement. A fixed 16-slot true log keeps the undistorted code beside the stored code. Recall appends a slot and does not change the earlier one. `IEncodingNoise` is the mishearing hook. `LowBitEncoding` flips the low bit on odd ticks. `ReplayFileWetware` remains the Brian2 replay path and is not stepped here.

## Stubbed

| Piece | Status |
| --- | --- |
| Connectome loader | Describes a file. Does not parse, download, or ship one. |
| Mushroom and ring | Index rules and a weight buffer. No spikes, no Kenyon sparsity sample, and no Brian2 equations. |
| Habit | One struct. Not saved and not tied to a household situation. |
| Memory gate | Integer codes plus `NoteIdea`. No text mishearing and no director UI. |

## Gaps

1. `WorldSimulation` does not own a region, a habit, or this gate. Night sleep does not call `Prune`.
2. Saturation is mean weight, not a measured capacity. Spare cells start at weight 0.1 with no new motif edges beyond the same degree-2 rule.
3. An external connectome description is ignored for sizing so a file cannot replace the shipped motif by accident. There is no path check that the file lives outside the build.
4. The true log stops at 16 entries. `NoteIdea` still allocates its strings. The weight and habit ticks do not.
5. Library III's live `Observe` path can still change `Statement` and `Confidence` on an existing id. This gate does not close that path.
6. Frozen habits do not store the shortcut separately from the struct, and surprise does not write a Library III amendment.

## Verification

`BrainTemplateSmokeTests` (two tests): a mushroom region refuses an absent connectome file, keeps its hand size, prunes only when asleep, then grows past 32 cells after reinforcement without changing the total pool. A habit freezes, ignores another reward, and unfreezes on a large error. An odd-tick encode stores a different code than the true one, and recall appends a second Library III idea without moving the first slot. The full suite and the benchmark were not run.
