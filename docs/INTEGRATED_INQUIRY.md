# Integrated developmental inquiry

Start from the Phase IV protocols and keep all prior outputs. First measure the ordinary household from a new life through the first morning. Keep pose, caregiver, prop and sensory conditions unchanged between the baseline and the first tracing run. Report the complete funnel per learner and distinguish researcher diagnostics from lived observations.

## Ordinary household opportunity funnel

The trace records sensory captures, track continuity, competing needs, exploration, candidate visibility, reach limits, recalls, decisions, execution, and reflection. Per-gate counts cover the whole run. The event buffer retains the latest 2,048 sampled events. Research traces are separate from personal memory. An actual completed attempt can append personal memory.

| Run | Arthur/Alice observations | Arthur/Alice retained tracks | Arthur/Alice exploration ticks | Retinal candidates |
| --- | ---: | ---: | ---: | ---: |
| Baseline through first morning | 25 / 26 | 3 / 9 | 6 / 10 | 0 |
| On-demand capture through first morning | 46 / 56 | 38 / 33 | 48 / 118 | 0 |
| Retina-region sampling through second morning | 94 / 98 | 81 / 37 | 188 / 225 | 0 |

The baseline often reached the opportunity gate with stale images or unconfirmed tracks. On-demand samples recovered track continuity and eliminated most stale-frame rejections. The supported learners could request a current image from their normal eye rig. The next run sampled within the measured RGB region and used the same eye origin that supplied the image. No ray found an eligible prop within the existing visual range. It did not reach a physical arm check or start a retinal attempt. The untouched household needs a repeatable perceptual and physical opportunity, possibly through an ordinary mentor presentation. Keep the original physical reach constraints.

A separate felt-support prototype also produced zero initiated inquiries through the second morning. Its source patch and trace are preserved locally in the audit project's `Logs/phase5-surface-prototype.patch` and `Logs/phase5-surface-events.csv`. The normal path uses the retinal changes and trace. Natural retinal inquiry for both Squires remains open. [Measured gate counts](evidence/integrated-household-inquiry-gates.csv)

## Information-gain commissioning check

Run seeds 401–404, with younger and restored older checkpoints and the same Phase IV time, effort, and stopping rules. Compare five policies with recall from task-specific examples masked. The fixed random control is seeded. The action-frequency and Phase IV reflective conditions serve as the adaptive baselines. The new conditions price expected reduction in uncertainty between two outcome models, before any outcome is observed. A second intervention must justify its extra effort, delay, and foregone opportunity. The experience-adaptive condition adjusts the value of information using recent discrepancies between the models on completed comparisons. Count completion, attempts, effort, forecast loss against common held-out actions, comparisons, and assistance. Four seeds are an engineering check. Larger cohorts require demonstrated improvement on task completion and learning efficiency.

Each age group produced the same measurements within each policy in this check.

| Policy | Completion | Mean attempts | Mean effort | Held-out Brier loss | Comparisons | Help requests |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Random | 1/4 | 17.0 | 1.705 | 0.2500 | 0 | 0 |
| Action frequency | 2/4 | 10.0 | 0.955 | 0.1651 | 0 | 2 |
| Phase IV reflective | 2/4 | 13.5 | 1.335 | 0.1579 | 12 | 1 |
| Information gain | 2/4 | 10.0 | 0.963 | 0.1625 | 0 | 2 |
| Experience-adaptive information | 2/4 | 10.0 | 0.963 | 0.1625 | 0 | 2 |

The information policies skipped all additional matched interventions. They tied the simple frequency control on completion and effort was slightly higher. The adaptive information price never received a matched outcome in this run. The estimate assumes that observations are independent conditional on a hypothesis, while the fixture can produce a shared background event across a pair. Stronger evidence requires tests where an informative comparison is worth its cost, plus a joint outcome model for shared disturbances.

Run `dotnet run --project dotnet/DreamMachine.Cli -c Release -- --gidb-information <output-directory>`. Two runs reproduced the three information tables byte-for-byte. Phase I–IV each reproduced all of their previous CSV hashes. Raw information exports are in the audit project's `Logs/gidb-information-final`. [All 40 sessions](evidence/integrated-information-sessions.csv)
