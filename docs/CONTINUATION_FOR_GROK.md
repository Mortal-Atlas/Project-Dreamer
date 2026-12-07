# Continuation for Grok

Updated 7 December 2026. Start from `main` after the outing integration PR. Authoritative tree: `D:\Games\Project Dreamer\Project Dreamer`. Do not develop in `dreamer-integration`. Do not resurrect an abandoned experimental Grok branch. OpenPI stays unauthorized. Lost-child stays disabled.

## What just landed

Ordinary household outings are on the one `WorldSimulation`, not a second town demo.

- `HouseholdOutingDirector` (`Assets/DreamMachine/Core/Social/HouseholdOuting.cs`) runs inside `HouseholdSkeleton.Step` around `FamilyTravel.Advance`.
- The existing clock legs are unchanged when nothing delays them: street 6s, store 14s, playground 22s, home 30s, day length 52s.
- Care (infant `NeedsCaregiverAttention`, hunger ≥ 0.82, energy ≤ 0.20) or a learned value under 0.30 holds **departure from home** for at most 4s, twice, then the family leaves. Researcher **Outing** calls `RequestForce` / `RequestCancel`.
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
