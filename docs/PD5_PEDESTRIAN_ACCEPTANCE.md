# PD5 pedestrian travel acceptance

## Unity 6000.3.19f1 Play Mode

`PD5_PedestrianRoute` passed in live Play Mode under the persistent runtime supervisor and external watchdog. The seeded newborn household traveled from home to the grocery store and back in 105.55 simulated seconds and 107.51 wall seconds. The same run completed one existing grocery activity and resumed after writing and restoring an isolated outing checkpoint. The stage verified the saved Mentor position to within 1 mm in the same running world.

| Measurement | Result |
| --- | ---: |
| Both Mentors' combined sidewalk and path travel | 65.23 m |
| Both Mentors' combined crossing travel | 38.02 m |
| Both Mentors' combined unmarked road travel | 4.31 m |
| Peak measured Merlin speed | 0.88 m/s |
| Episodes where the town sweep shortened a step | 4 |
| Plans attempted / failed | 6 / 0 |
| Sampled arm references, Merlin / Marie | 568 / 375 |
| Unity frame rate, mean of supervisor samples | 138.8 FPS |
| Peak GPU temperature / peak Unity managed heap | 71°C / 1,192 MiB |
| Lowest available system RAM, watchdog samples | 440 MiB |
| Exceptions observed by the supervisor | 0 |

A separate read-only return-leg probe (ticks 1,232–2,111) measured a minimum 0.363 m between Mentor roots. The carried Squires' measured caregiver vertical-force ranges were −163.46 to +80.44 N and −123.15 to +70.35 N. The signed forces include corrective loads during the carry and unloading. Mesh penetration depth and individual hand support forces require further instrumented trials. Both local Mentor VRMs were observed bound and applying motion references. Three-speed gait transitions, jogging, matched companion pace and collision-free person-to-person movement require their own trials.

## Earlier runs

- `pd5-pedestrian-a` failed at mid-trip restore. The older reset code replaced the saved outdoor ground height. Restore now applies the saved Mentor pose.
- `pd5-pedestrian-b` restored successfully, then stalled at reachable intermediate points. Precompacting collinear segments kept the route cursor progressing. A regression test covers compaction endpoints and corners.
- `pd5-pedestrian-c` hit the external 250 MiB available-RAM floor during Editor startup. The repeat used the same supervisor, thresholds and code after the Editor had loaded and memory recovered.

Local evidence is in `Logs/pd5-pedestrian-d`. It includes the result, isolated checkpoint, runtime telemetry, pose samples and watchdog hardware samples. The three earlier directories retain their respective failure records.

## Scope

The weighted grid uses authored paths and crossings with physics queries for registered town obstacles. It uses the route from the individual's current physical position after checkpoint restore. The grocery scenario exercised fixed scenery and resident presence. A controlled moving-obstacle injection and sustained-penetration measurements remain open. The gameplay grocery outcome comes from the existing location activity code. Independent physical grocery manipulation, ordinary one- and two-hand assistance, learner-driven push-walker use, withdrawal trials and assisted-session persistence require production integration and acceptance.

The one-command verification gate passed metadata and JSON checks and 420 Release .NET tests, with the three explicit throughput cases excluded from the default run. Unity Edit Mode passed 424 tests in 161.16 seconds. The headless four-agent, 16×16 benchmark measured 5,105.7–5,886.3 ticks/s across two runs on this workstation. These samples capture the current build and are unsuitable as a matched performance comparison with PD3.

The existing `AdultWalksAroundFurnitureOnApproach` Play Mode fixture passed. The existing `EmbodiedScentAndAssistedStandingPlayMode` fixture stopped before assistance measurement. The combined invocation logged destroyed scene transforms. An isolated invocation stopped at the missing `Reset layout` runtime button. The fixture needs to use the current shell flow before it can supply assisted-standing acceptance evidence.

The continuation repaired the fixture by reusing the bootstrapped application and starting a fresh simulation through its API. In Unity Play Mode the original physical assertions passed. The assigned hand-anchor trial measured 53.79 N peak hand support, 28.99 N peak foot reaction, 0.0001 m peak nonadjacent self-penetration, 0 N abstract root lift, and 0.46 seconds of assisted standing. The one-hand trial and checkpoint provenance assertions also passed. These are researcher-assigned assistance measurements. Production handholding, walker propulsion and independent balance still need ordinary gameplay trials.
