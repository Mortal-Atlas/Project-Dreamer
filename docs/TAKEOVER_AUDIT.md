# Takeover audit

Main at audit start: `b79e3f0`. .NET `dotnet test dotnet/DreamMachine.Core.Tests -c Release` after this change: **369 passed, 4 failed, 1 skipped**. The 4 failures are checkpoint byte mismatches at index 27 (`HouseholdLifeTests`, `HouseholdRetentionTests`, `SpatialSearchTests`). `ObserverReadsAndSaveRestoreAreDeterministicAcrossActivityBoundaries` already fails the same way on `b79e3f0`. OpenPI unauthorized. `LostEpisode.Enabled` remains false (`Assets/DreamMachine/Core/Social/TownWorld.cs`).

| Directive | In code | Missing |
| --- | --- | --- |
| Governing priority, mind before environment (`docs/GOVERNING_PRIORITY_ARTIFICIAL_MIND.md`) | Three libraries, callosum, canvas, wetware, household sim (`Assets/DreamMachine/Core`) | No single play-mode trace until the street visit below |
| Priority 1 reciprocal loop | Street visit when enabled: canvas, 12-tick callosum both ways, `TrainStep` + `ApplyExperiencedOutcome`, L1 retrieve, L2 scored alternatives, L3 lived + consequence + external origin, dream line, unfamiliar probe vs no-train control (`HouseholdOuting.cs`) | Not on by default in headless tests; Unity Play not run here |
| Priority 2 senses / imagination | Phoneme ears, skin, canvas payloads (`HouseholdSkeleton.cs`, `SharedMentalCanvas.cs`) | No full internal imagination separate from the street canvas entry |
| Priority 3 adapted connectome | `ConnectomeSubstrateBackend.cs`, motif fixture | Household visit uses the 128-cell plastic bridge, not the connectome backend |
| Priority 4 dreaming (`docs/DIRECTIVE_DREAMING_AND_MENTORS.md`) | `MultimodalDreamBuilder.cs`, `dream:outing` note, ComfyUI probe stays offline | Owner: cues, colored blocks, and fidelity scores are insufficient; no verified playable dream video |
| Priority 5 phronesis | Possibility scores exist (`PossibilityNavigation.cs`) | No independent unfamiliar-judgment claim; probe may be a null transfer |
| Priority 6 causal permutation (`docs/ADDENDUM_CAUSAL_PERMUTATION.md`) | `CanonEventManager` fork (`GenerationalCivilization.cs`) | No directed-fortune controller or combined choice/fortune execution |
| Priority 7 selective consolidation | `MindConsolidationEngine`, `LifeHistoryComposer.cs` | Permutation experiences are not consolidated with provenance |
| Priority 8 universe | `FamilyTravel.cs`, `LocationLoader.cs` name street/store/playground | Town scenes are not loaded; the walk stays in the house yard |
| Education / Library I gateway (`docs/DIRECTIVE_EDUCATION_AND_CULTURE.md`) | `HumanExpressionLibrary.Retrieve`, shelf study | No external gateway, age gate, or film-vs-autobiography pipeline beyond the one external tag on the street visit |
| Mentors taper | Scripted/Ollama ask (`MentorDialogue.cs`); assist drops, then "Your turn." | Does not yet scale with measured competence |
| Caregiving vs outing | Genuine hunger, low energy, distress, or being tended holds with no cap (`HouseholdOuting.cs`). Stale preference hold expires after 4s | No separate hygiene signal |
| Lost child | Type exists, `Enabled` false | Must stay off |
| PlayMode outing test | `OrdinaryHouseholdLeavesTownAndReturnsWithAMemory` | Not executed (no Unity editor here) |
