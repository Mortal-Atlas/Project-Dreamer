# Continuation for Grok

Updated 7 December 2026. Start from `main` after the outing integration PR. Authoritative tree: `D:\Games\Project Dreamer\Project Dreamer`. Do not develop in `dreamer-integration`. Do not resurrect an abandoned experimental Grok branch. OpenPI stays unauthorized. Lost-child stays disabled.

## What just landed

Ordinary household outings are on the one `WorldSimulation`, not a second town demo.

- `HouseholdOutingDirector` (`Assets/DreamMachine/Core/Social/HouseholdOuting.cs`) runs inside `HouseholdSkeleton.Step` around `FamilyTravel.Advance`.
- The existing clock legs are unchanged when nothing delays them: street 6s, store 14s, playground 22s, home 30s, day length 52s.
- Genuine care (distress, hunger ≥ 0.82, energy ≤ 0.20, or being tended) holds departure with no cap. A stale learned-value hold expires after 4s. No hygiene channel. Researcher **Outing** still forces or cancels.
- Arrivals and the return append Library III ids `outing:<place>:dayN` once. Night `ConsolidateChildNight` adds `dream:outing:day{N+1}` only if that day already has an outing memory.
- Unity `DreamMachineApp` carries both children out the south door while the phase is Leaving, Traveling, or AtLocation, then walks them back. The Life & experience panel shows phase, destination, activity, reason, delay, mentor line, log, and dream replay.
- `LostEpisode.Enabled` was not turned on.

## How to check

```sh
dotnet test dotnet/DreamMachine.Core.Tests -c Release --nologo --filter "FullyQualifiedName~HouseholdOutingTests|FullyQualifiedName~FamilyTravelTests|FullyQualifiedName~TownEpisodeTests"
```

PlayMode, on a machine with Unity 6000.3.19f1: `OrdinaryHouseholdLeavesTownAndReturnsWithAMemory`. See `docs/ACCEPTANCE_CHECKLIST.md` for the manual watch.

## Do not break

- `FamilyTravel` checkpoint bytes. New hold/force flags are not serialized. Default false preserves the old schedule.
- Arrival memories are written only if that id is absent, so a restored world does not append a second copy and diverge from its twin.
- The short researcher carry (`TryStartFamilyOuting`) is still there for the older town-green test. Autonomous embodiment uses `_kernelEmbodied` and does not replace that path mid-trip.
- Three libraries only. The outing director is not a fourth library. Learned value is a float on the director plus an append-only return record.

## Still open

- Set scenes (`street`, `store`, `playground`) are named by `LocationLoader`. The household view walks the yard; it does not yet swap in those Unity scenes as a full town mesh.
- In-game observatories for callosum, canvas, atlas, culture, and queues are still mostly editor windows (`Dream Machine → …`). The Life panel is the outing observatory.
- Festival PlayMode (`FestivalPlayModeCommissioning`) is a separate host. Do not wire it in as a second simulation.
- Ollama is optional. Offline play must keep the scripted mentor line.
- Native PhysX unsupported walking thresholds were not relaxed.
- If Unity batchmode is unavailable in the agent VM, say so. Do not claim PlayMode passed.

## Checkpoint and four conditions

Byte-27 failures started at `8796746`: restored outings rewrote the learned-value text because `_loggedPlace` and `LearnedOutingValue` were not saved. They are in the town checkpoint now. Release suite after the fix: 377 passed, 0 failed, 1 skipped. Four-condition fork from one pre-street checkpoint: plastic decoderDelta=-0.011 plasticity=1; frozen decoderDelta=0 plasticity=0; dream on/off matched the flag; unfamiliar probe was 0.10 in every arm and in the no-train control (null transfer). Callosum steps on the sim tick. One child's hunger, fatigue, pain, thirst, sleep pressure, or distress blocks departure, including a forced outing. Mentor help uses the weaker child's belief accuracy, not visit count. No separate hygiene signal. Unity Play was not run. Agent B had not merged.

## This increment

Unity sets `ReciprocalVisitEnabled`. At the street leg the son runs a 12-tick callosum exchange, Library I retrieval, scored Library II alternatives, Library III lived plus consequence, and an externally sourced record. A matched control skips `TrainStep`, `ApplyExperiencedOutcome`, and dream. After night, the next home tick probes an unfamiliar dusk-stall and prints both scores, including a null transfer. .NET suite: 369 passed, 4 failed, 1 skipped; those 4 checkpoint mismatches already fail on `b79e3f0`. See `docs/TAKEOVER_AUDIT.md`. Next is priority 2–8. Dreaming is still priority 4 and is not a video. Unity Play was not run here.

## Owner corrections (Dec 7)

Governing texts: [Causal Permutation, Directed Fortune, and Selective Experiential Consolidation](ADDENDUM_CAUSAL_PERMUTATION.md), [Governing Architectural Priority — The Artificial Mind](GOVERNING_PRIORITY_ARTIFICIAL_MIND.md) (includes the Implementation and Continuation Directive and the Final Takeover Checkpoint), [High-Fidelity Dreaming and Mentor–Squire Development](DIRECTIVE_DREAMING_AND_MENTORS.md), and [Educational Development and Cultural Exposure](DIRECTIVE_EDUCATION_AND_CULTURE.md). Library I external knowledge gateway must treat content as untrusted data, attributed, age-gated, no host/account access; film contents are externally sourced narratives, not autobiographical memories. The current dream system (descriptive cues, procedural colored blocks, numeric fidelity scores) is explicitly insufficient; dreaming is priority #4; reuse ComfyUI/LTX; Mentor scripted/Ollama dialogue must taper assistance and never supply privileged answers. Mind before environment. Exactly three libraries. OpenPI unauthorized. Lost-child disabled.

Priority order from the continuation directive: 1. Deep reciprocal cognitive integration. 2. Functional sensory representations and internal imagination. 3. Neural development using adapted biological connectivity. 4. Higher-fidelity dreaming and experiential consolidation. 5. Independent reasoning and artificial phronesis. 6. Causal permutation of choice and environmental fortune. 7. Generational development and selective experiential consolidation. 8. Expansion of the persistent simulated universe.

(a) The current outing rule (care may delay departure 4s twice, then they leave anyway) violates "Do not override genuine caregiving needs merely because an arbitrary delay limit has expired." Fix so genuine caregiving needs always win, while non-genuine or stale holds cannot block exploration forever. (b) Town scenes are not physically loaded during outings; the walk stays in the house yard. (c) PlayMode test `OrdinaryHouseholdLeavesTownAndReturnsWithAMemory` has not been executed. (d) Follow priority order 1–8 above.
