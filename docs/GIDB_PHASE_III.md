# GIDB Phase III engineering protocol v3.0

The older checkpoints experience six apparatus sessions. The younger checkpoints start with empty experience. Compare them at an unfamiliar route under one frozen executable and identical budgets, with no body maturation in this fixture. Run seeds 201 through 212 and use up to 16 interventions per session. Each session ends when it produces three observed target effects, exhausts its budget, or requests help. Help ends the session without providing a hint. Also evaluate held-out blocks of externally controlled interventions with no feedback to the learner.

The apparatus and route have independent rules, local controls and sensor ranges. They expose unnamed sensor channels, action costs and observation timing through one interface. Compare frozen forecasts, adaptive action baselines, acquired sensory models and a separate condition with a researcher-supplied relational prior. Acquired transfer carries estimates about how well generic model forms worked and how long effects took. It starts the unfamiliar route with an empty local predictor. The generic operators for comparison are supplied by the program. The evidence selects conditions, their applicability, and exceptions.

Run the full factorial library restrictions on the older checkpoints and fork masked, relevant and unrelated restoration from serialized histories. Include both route variants, with a predictive indicator or a coincidental indicator. Delayed causal probes include active controls and withholding. Record an action, pending interval and observed completion separately. Preserve episode and individual decision traces, researcher-supplied priors, hypotheses and append-only revisions. Report acquisition, cost, prediction error, help and intervention comparisons. Record uncertainty when results depend on the chosen actions or the observed sample.

Compare acquired policies with the first route sensor channel visible and masked under both indicator conditions. Masking changes the learner view while preserving evaluator observations, intervention outcomes and apparatus training. The held-out blocks use the same exogenous observations across all available actions, with the route reset before each intervention.

## First results

The run recorded 6,408 sessions, 74,111 decisions and 38,016 held-out interventions. Each row group below aggregates 12 seeds. Attempts include unsuccessful sessions. Completion requires three effects. Held-out loss uses the same 36 interventions per seed in each matched arm.

| Route | Policy and checkpoint | Completed | Mean attempts | Held-out Brier loss |
| --- | --- | ---: | ---: | ---: |
| Incidental indicator | Acquired, younger | 11/12 | 7.750 | 0.2003 |
| Incidental indicator | Acquired, older | 11/12 | 7.833 | 0.1893 |
| Incidental indicator | Action frequency, both ages | 12/12 | 7.417 | 0.2075 |
| Incidental indicator | Frozen, both ages | 12/12 | 8.583 | 0.2500 |
| Predictive indicator | Acquired, younger | 8/12 | 9.750 | 0.1677 |
| Predictive indicator | Acquired, older | 8/12 | 9.500 | 0.1783 |
| Predictive indicator | Action frequency, both ages | 10/12 | 10.667 | 0.1775 |
| Predictive indicator | Frozen, both ages | 8/12 | 12.083 | 0.2500 |

- The incidental route repeats the Phase II tradeoff on held-out forecasts, where policies did not select the test interventions. The predictive route reverses the tradeoff. The simpler action-frequency control completed more sessions in both variants. Neither route demonstrates a reproducible gain in acquisition efficiency.
- Masking the predictive indicator increased younger mean attempts from 9.750 to 10.250. It reduced older mean attempts from 9.500 to 9.417. Held-out Brier changes were below 0.001 in both. The visible cue appeared in some selected conditions, alongside unrelated features. The learner's selection offers no reliable test of causal relevance yet.
- Across matched held-out frames with the indicator present, active interventions moved the route marker 54/108 times under the incidental rule and 0/108 under the predictive rule. With the indicator absent they moved it 90/180 times under each rule. Withholding never moved it. These evaluator controls distinguish the obstruction from the incidental cue. The learner did not design those matched probes.
- On the incidental route, relevant restoration improved held-out loss from 0.2003 to 0.1570. Unrelated restoration worsened it to 0.2050, even though it used fewer mean attempts than relevant restoration. On the predictive route, masked, relevant and unrelated restoration scored 0.1677, 0.1725 and 0.1883. Relevant restoration recovered prior measured context for prediction. Its effect depended on the route.
- The authored comparison control supplies the route's raw channel pair through Library I. Acquired and researcher-guided records carry separate sources. The learned model selects from authored equality, order and single-channel operators. It can switch hypotheses as errors accrue. The transfer comparison carries learned preferences among those operators and an estimate of effect duration. It carries no route examples or mapping from a mechanism control to a route control.
- Intervention choice considers forecast, disagreement, observed time and cost. The two checkpoints did not vary those incentives independently. The held-out interventions distinguish a predictive sensor from an incidental one for the evaluator. The learner still lacks matched causal intervention design, object permanence, unrestricted concept formation and native household library verification.

### Earlier Phase II tradeoff

The untouched Phase II decision trace shows that all 12 fresh learners started by establishing a reference. Nine of 12 experienced learners instead started with traversal and cited the overnight traversal summary. In the authored route this sent them to the decoy state before a reference was established. Experienced learners attempted 21 traversals and 24 tests, up from 12 and 15. Their mean forecast fell from 0.500 to 0.347 across all selected actions. This identifies an early cost of applying prior experience. The overall change in Brier loss also reflects which actions each policy selected. Phase III's matched held-out interventions let both policies forecast the same actions.

Run `dotnet run --project dotnet/DreamMachine.Cli -c Release -- --gidb-phase3 <output-directory>`. Open `phase3_observatory.html` with `phase3-individuals/` beside it. Filter by seed, policy, checkpoint, mask, indicator, restoration arm and session. The report reads persisted measurements, decision alternatives, held-out interventions, and attributed autobiographical revisions. The four original CSV tables are under the verification workspace's `Logs/gidb-phase3-final`. [All session results](evidence/gidb-phase3-sessions.csv)

Two final runs produced identical hashes for all four tables. The Phase I and II commands each reproduced their three prior CSV hashes.

| Table | SHA-256 |
| --- | --- |
| Held-out interventions | `9909f252942af1812e45ad3d8483df4a9623dab076415b337a6cb98ee5c2d781` |
| History | `9dfca889e20126546c54c40af7fa5856533b51cb7aed265acb7b21e9e15e9783` |
| Sessions | `6de9c84b7d4c42bef4b9c1520d3f5e2e84e024d7420852c3e9db1279389b957b` |
| Timeline | `3bf15ba7fb5514a94cc025255305f20fe8354f0b511c26d42324450845b77ac8` |
