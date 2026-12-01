# Town world scaffold

Locations, mentors, visitors, and a year clock beside `FamilyDirector`. The household tick does not call it. Movement, senses, voice, and brain-template files were not edited.

## What exists

- Seven locations: home, school, store, mall, woods, beach, party. Each has an id, travel ticks, two event bytes, `SceneName`, and `AmbientSoundBedId`. Scenes are names only. Nothing is loaded.
- `MentorPost` is born adult and gives care until a child milestone. There is no field that can hold a learner's weights or beliefs.
- `VisitorRoster` has one recurring visitor and one one-off. Voice pitch and loudness are placeholders. Recurring visitors carry `SignatureMotifId` for the voice branch's motif ids. Arrival is refused before day 240 (about eight 30-day months). A successful arrival is already greeted by the parent, and the child is not available until that greet. Leaving sets goodbye.
- `Outing.Begin` uses motor stage as an int. Stage 4 is the walk stage on `feature/procedural-movement`. Below that the outing is a stroller: the child is carried, and `PointAndName` is set. At stage 4 the child walks and that flag stays off.
- `LostEpisode` runs only away from home, only once, and only while the director's distress watch accepts a cry. The stranger's path is staff, then reunion, then comfort, then talk. It ends within 6 ticks. Reunion is forced if the bound is hit.
- `AdultState` is the high-fidelity slice: three needs, a mood, a per-child episode count, a utility goal, and a point target. Mentors, and visitors inside 4 metres, are high tier. Other townsfolk stay on the script tier. `IDialogueBrain` returns no line. There is no language model.
- `TownCalendar` uses `WorldSimulation.DayLength` (52 seconds) and a 360-day year. Four shared holidays and two birthdays (son day 40, daughter day 200) carry `SeasonId`, `DecorationSetId`, and `SongMotifId`. The three days before are countdown, the day is a ritual, and the next day is look-back. Song ids are not audio.

## Stubbed

| Piece | Status |
| --- | --- |
| Unity scenes | Name strings. No additive load. |
| Sound beds and songs | Ids. No clips. Songs must be public domain and sung by our own voices. |
| Motifs | Integers only. `MotifCulture` is not referenced. |
| Dialogue | `NoDialogueBrain`. |
| Townsfolk | Tier selection only. No path and no shop script. |
| Mentor mind | Needs and a goal id. Not stepped and not saved. |

## Asset needs

Finder notes only. Do not commit Asset Store or Mixamo files. See [THIRD_PARTY.md](THIRD_PARTY.md).

| Location | Scene | Bed id | Needs later |
| --- | --- | --- | --- |
| Home | `TownHome` | 1 | Room shell, door, stroller prop |
| School | `TownSchool` | 2 | Yard, gate, bench |
| Store | `TownStore` | 3 | Counter, staff marker, door |
| Mall | `TownMall` | 4 | Concourse, a few storefront blocks |
| Woods | `TownWoods` | 5 | Path, trees, clear meeting spot |
| Beach | `TownBeach` | 6 | Shore, path back to town |
| Party | `TownParty` | 7 | Room, table, open floor |

Each holiday also needs its decoration overlay (`DecorationSetId`) as an additive set, not a new scene. No melody assets belong in the repo.

## Gaps

1. `WorldSimulation` does not move the family or read the calendar.
2. Travel ticks are placeholders. Stage 4 is a copied contract, not a live `MotorStage`.
3. Visitor schedules are not on the director queue. Greet and goodbye are flags.
4. High-fidelity adults do not run every tick. Episode counts are not Library III entries. Goals are three utilities, not a GOAP plan library.
5. The lost-child path has no positions. "Store staff" is a flag.
6. Holiday notices do not yet enqueue `FamilyDirector` events. Countdown and look-back are query results.
7. Birthdays do not read a saved birth day from `PersonSpec`.

## Verification

`TownWorldSmokeTests` (three tests): a stroller outing points and arrives at the store, and stage 4 walks without that point. A mentor is adult and stops care at the milestone. A lost child away from home reaches staff, reunion, comfort, and talk within the tick bound, and cannot start again. A visitor is refused before day 240, then greeted by the parent and dismissed. Near visitors and mentors are high tier. New Year has a decoration and a song id, the day before is countdown, the day after is look-back, and day 40 is the son's birthday. The full suite and the benchmark were not run.
