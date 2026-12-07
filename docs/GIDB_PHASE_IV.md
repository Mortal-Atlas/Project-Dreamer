# GIDB Phase IV engineering protocol v4.0

Preserve the previous protocols and their original outcomes. Use seeds 301–312 without increasing the cohort size. The younger checkpoints start without personal evidence. Older checkpoints acquire evidence in a gauge apparatus before entering an unfamiliar gate. Freeze the code, hold the per-task intervention and time budgets fixed, and keep outcomes outside the learner until a pending intervention completes.

Compare a fixed balanced policy, an action-frequency learner, and adaptive selection between pooled, conditional and controlled-comparison strategies. Check warm starts with relevant, unrelated, contradictory and unavailable records using equal access to new outcomes. Record task completion, attempts, effort, elapsed time, calibration, composed hypotheses, matched controls and help. Report passive exposure, chosen interventions, and held-out researcher probes separately. Count only observed target effects toward completion. Report fewer attempts without equal or better completion as a tradeoff.

The learner can compose two sensory conditions and revise their applicability using new evidence. Composed candidates, provenance, supporting and contradicting episodes, and uncertainty belong to the individual history. The protocol tests the bounded rule language, context-sensitive recall and strategy selection. It leaves broader benchmarks and native acceptance to separately measured household runs.

The gate allows 18 interventions and 56 simulated ticks. Completion requires four frames with an observed active effect. A matched comparison can occupy two interventions in one frame and contributes at most one completion effect. Withholding can provide evidence without completing the task. Older checkpoints experience three sessions each on an independent apparatus, a related mechanism and an older rule. Each recall arm exposes up to eight records from one history branch. The reflective policy may separately use recent forecast calibration on the apparatus to adjust how much local evidence it needs before switching to the simpler model. The stronger acceptance criterion is greater completion or equal completion at lower attempts and effort on matched unfamiliar tasks across independent domains. The frozen policy follows a balanced schedule and the frequency control adapts from pooled action outcomes. Both use the same effort and time constraints.

## Measured results

The 108 sessions generated 1,439 learner decisions, including help, and 2,592 held-out assessor interventions. The exported journal includes the earlier exposures stored at each checkpoint. Each report row below covers 12 seeds.

| Policy and recall | Completed | Mean attempts | Mean effort | Held-out Brier loss |
| --- | ---: | ---: | ---: | ---: |
| Frozen, either age | 1/12 | 17.667 | 1.825 | 0.2500 |
| Action frequency, either age | 4/12 | 12.000 | 1.175 | 0.1672 |
| Reflective, younger, masked | 3/12 | 11.083 | 1.096 | 0.1500 |
| Reflective, older, masked | 3/12 | 11.083 | 1.096 | 0.1500 |
| Reflective, older, relevant | 3/12 | 11.667 | 1.148 | 0.1486 |
| Reflective, older, unrelated | 3/12 | 11.083 | 1.101 | 0.1499 |
| Reflective, older, misleading | 3/12 | 11.083 | 1.088 | 0.1544 |

- The reflective policy made lower-error held-out forecasts than the frequency control. It completed fewer tasks and requested help in nine of twelve cases per cohort, compared with five for the frequency control. The older masked cohort matched the younger cohort on attempts, completion and held-out loss. This run did not meet the acquisition or transfer criterion.
- Relevant recall lowered held-out loss from 0.1500 to 0.1486 and added 0.584 mean attempts. Misleading recall raised held-out loss to 0.1544 and raised the error on learner-selected attempts from 0.2303 to 0.2425. Archive entries remained readable after local contradictions. The controlled unit case confirms that contradictory observations can suppress reliance on a prior without rewriting its history.
- Every reflective session used its budget of three matched comparisons. Of 107 pairs that included withholding, 91 produced no effect on either arm, 15 produced an effect on both arms, and one produced an effect from the active intervention alone. The policy usually selected comparisons that supplied little evidence about agency. A future version should vary comparison costs and score expected information separately from raw uncertainty.
- The learner can compose two supplied sensory predicates, search alternative rules and append supporting observations or counterexamples. Its hypothesis space and sensing interface remain bounded. The reproduced concept tests establish conjunction use and correction in this representation.

Run `dotnet run --project dotnet/DreamMachine.Cli -c Release -- --gidb-phase4 <output-directory>`. The CSVs record session metrics, learner and assessor actions, paired comparisons, supporting and opposing evidence, and longitudinal journal entries. [All 108 session results](evidence/gidb-phase4-sessions.csv)

The audit project's `Logs/gidb-phase4-release` contains the raw exports. The Phase I–III experiment tables reproduced their prior hashes. Two release Phase IV runs produced the following SHA-256 hashes.

| Table | SHA-256 |
| --- | --- |
| History | `af32ff1060daecbdf1af68d2da184d6ac2dfdf9a3879cb0d4d4960bc1fc951a5` |
| Sessions | `b118c77dfefd651730f87b09521e6b05a433f89ceaa3ebf640cfddce1f94d4ee` |
| Timeline | `8d94509ff7a80fba6f3530d11b533527f1587c92929ebefef2ded847026cdabd` |
