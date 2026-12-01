# Family director scaffold

A scripted scheduler beside the existing household. It reuses `PopulationConfig` ids `father`, `mother`, `son`, and `daughter`. It does not copy the household tick. `WorldSimulation.Tick` does not call it yet. H14, movement, senses, voice, and brain-template files were not edited.

## What exists

- `FamilyDirector.Advance` is one step per household tick. `DirectorQueue` holds up to 16 scripted events, ordered by tick. Kinds include welcome, hard task, argument, repair, distress, comfort, rest, grief, and a townsfolk visit. Parents carry one `NpcScript`: loving, arguing, repairing, comforting, resting. A town visit only sets a flag. Those NPCs have no brain.
- `AffectionGraph` has six edges. Parent warmth starts at 0.85 and other family edges at 0.9. Conflict starts at 0. An argument adds conflict and cannot drop warmth below 0.65. The same step enqueues a repair four ticks later. Repair clears conflict. Welcome (the first 8 ticks) refuses arguments and hard tasks.
- The attachment parent is mother. `Watch` on withdrawal, crying, or a leave attempt sets comforting and blocks hard tasks. `ChooseRest` always returns true. `RestOpen` has no closer. `Pause` and `EndRun` stop `Advance` and append a tick code to a 16-slot episode log.
- `NoteChild` counts approach or comfort after a seen distress or comfort event. The actual act is stored in a separate truth array for the director. `MarkDeath` records who and when, sets a calm comfort script, and queues grief support from the attachment parent. It does not schedule a task or a punishment.

## Stubbed

| Piece | Status |
| --- | --- |
| Household injection | The queue is the seam. The live tick does not drain it. |
| Townsfolk | A visit flag. No path, no shop, no lines. |
| Empathy | A counter and a hidden act. No pose, no approach distance. |
| Grief | One lineage slot and a comfort event. No speech and no inherited weights. |
| Truth | The director does not tell a cover story. No dialogue text is generated. |

## Gaps

1. `WorldSimulation` still runs meals, parent clips, and child steps without this queue.
2. Welcome is 8 ticks, not a day. Repair is 4 ticks. Neither is read from the clock.
3. The graph does not move when people move, and sibling edges are not updated by play.
4. Distress does not read crying from physiology. The caller names the sign.
5. Empathy does not check that the child could see the event. The truth log is a fixed list of acts, not a world transcript.
6. Death does not remove a person from `PopulationConfig`, does not stop their body, and stores only one lineage id.
7. Pause and end are flags on this object. They do not pause `WorldSimulation`.

## Verification

`FamilyDirectorSmokeTests` (two tests): the default population ids match the seat table. An argument during welcome is refused. After welcome, a parent argument raises conflict, keeps warmth at or above 0.65, and is gone once the queued repair runs. A hard task is refused during welcome and while comforting. Rest stays open. A child who approaches after distress counts once, and the hidden act matches. Pause holds the tick. A death queues grief comfort and records the person. The full suite and the benchmark were not run.
