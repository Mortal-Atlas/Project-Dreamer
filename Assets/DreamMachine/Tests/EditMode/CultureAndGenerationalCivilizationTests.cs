using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.Universe;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class CultureAndGenerationalCivilizationTests
    {
        [Test]
        public void EmergentCulture_RequiresExecutedActions_TracksLineageAndComputesVoluntaryTopRankings()
        {
            var archive = new CulturalArchive();

            // Fabricated unexecuted text (executedActionId <= 0) must be rejected.
            Assert.Throws<InvalidOperationException>(() => archive.PublishExecutedArtifact(
                "fake-song", CulturalDomain.Music, "Imaginary Song", "never executed", new[] { "son" }, 0, 1, 1, 100L));

            CulturalArtifact songA = archive.PublishExecutedArtifact(
                "art:chime-canon-1", CulturalDomain.Music, "Courtyard Chime Canon", "4-note ascending chime pattern",
                new[] { "son", "daughter" }, executedActionId: 12, generation: 0, year: 1, timestampMs: 1000L);

            CulturalArtifact songB = archive.PublishExecutedArtifact(
                "art:bench-rhythm-1", CulturalDomain.Music, "Bench Hammer Waltz", "3/4 wooden mallet groove",
                new[] { "squire_3_leo" }, executedActionId: 19, generation: 0, year: 1, timestampMs: 1500L);

            CulturalArtifact remix = archive.ReinterpretArtifact(
                "art:chime-canon-v2", songA.ArtifactId, "daughter", "Chime Canon (Acoustic Variation)",
                "inverted cadence on final bar", executedActionId: 25, generation: 1, year: 1, timestampMs: 2200L);

            archive.RecordVoluntaryEngagement(songA.ArtifactId, "son", listened: true, participated: false, shared: false, rejected: false);
            archive.RecordVoluntaryEngagement(songB.ArtifactId, "daughter", listened: true, participated: true, shared: true, rejected: false);
            archive.RecordVoluntaryEngagement(songB.ArtifactId, "squire_3_leo", listened: true, participated: true, shared: false, rejected: false);

            List<CulturalArtifact> topMusic = archive.ComputeAnnualTopRankings(CulturalDomain.Music, year: 1);
            Assert.AreEqual(2, topMusic.Count, "Artifacts with 0 voluntary engagement must not enter Top 100.");
            Assert.AreEqual(songB.ArtifactId, topMusic[0].ArtifactId);
            Assert.Greater(topMusic[0].EngagementScore, topMusic[1].EngagementScore);
            Assert.AreEqual(1, songA.Revisions);
            Assert.AreEqual(songA.ArtifactId, remix.ParentArtifactIds[0]);

            // Read-only observatory snapshot boundary.
            CulturalArchive roSnap = archive.CaptureReadOnlySnapshot();
            roSnap.Artifacts.Clear();
            Assert.AreEqual(3, archive.Artifacts.Count);
        }

        [Test]
        public void GenerationalReproduction_SupportsAllFourModes_FreshAutobiographyAndZeroInheritanceControl()
        {
            var legacy = new LegacyArchive();
            var p1 = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 303 });
            var p2 = AgentPersistentState.CreateNew(new PersonSpec { Id = "daughter", DisplayName = "Alice", BirthSeed = 404 });
            var p3 = AgentPersistentState.CreateNew(new PersonSpec { Id = "squire_3_leo", DisplayName = "Leo", BirthSeed = 505 });
            var p4 = AgentPersistentState.CreateNew(new PersonSpec { Id = "squire_4_clara", DisplayName = "Clara", BirthSeed = 606 });

            p1.Library.AppendExperience("arthur:secret", "Arthur personally fixed stage amp", "private-obs", 0.9f, 50, "trial", ExperienceOrigin.Lived);
            p2.Library.AppendExperience("alice:poem", "Alice composed garden couplet", "private-obs", 0.9f, 60, "trial", ExperienceOrigin.Lived);
            p3.Library.AppendExperience("leo:chime", "Leo tuned brass bar", "private-obs", 0.8f, 70, "trial", ExperienceOrigin.Lived);
            p4.Library.AppendExperience("clara:seed", "Clara planted courtyard herb", "private-obs", 0.8f, 80, "trial", ExperienceOrigin.Lived);

            AgentPersistentState singleChild = GenerationalReproductionEngine.CreateNaturalNewborn("gen1_s", "Rowan", 1001, new[] { p1 }, legacy, 10000L, true);
            AgentPersistentState dualChild = GenerationalReproductionEngine.CreateNaturalNewborn("gen1_d", "Sienna", 1002, new[] { p1, p2 }, legacy, 10050L, true);
            AgentPersistentState trinityChild = GenerationalReproductionEngine.CreateNaturalNewborn("gen1_t", "Corin", 1003, new[] { p1, p2, p3 }, legacy, 10100L, true);
            AgentPersistentState pluralChild = GenerationalReproductionEngine.CreateNaturalNewborn("gen1_p", "Lyra", 1004, new[] { p1, p2, p3, p4 }, legacy, 10150L, true);
            AgentPersistentState zeroInheritanceControl = GenerationalReproductionEngine.CreateNaturalNewborn("gen1_ctrl", "NoInheritCtrl", 1005, new[] { p1, p2 }, legacy, 10200L, permitBoundedInheritance: false);

            Assert.AreEqual(ReproductionConsolidationKind.SingleParent, legacy.Genomes["gen1_s"].ConsolidationKind);
            Assert.AreEqual(ReproductionConsolidationKind.DualParent, legacy.Genomes["gen1_d"].ConsolidationKind);
            Assert.AreEqual(ReproductionConsolidationKind.Trinity, legacy.Genomes["gen1_t"].ConsolidationKind);
            Assert.AreEqual(ReproductionConsolidationKind.Plural, legacy.Genomes["gen1_p"].ConsolidationKind);

            // Natural newborns NEVER inherit parents' Lived autobiographical experiences.
            foreach (AgentPersistentState child in new[] { singleChild, dualChild, trinityChild, pluralChild, zeroInheritanceControl })
            {
                Assert.AreEqual(1, child.Generation);
                Assert.AreEqual(0, child.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived));
                Assert.LessOrEqual(child.Library.Count, ArtificialInheritanceGenome.MaxTinyFragments);
            }
            Assert.AreEqual(0, zeroInheritanceControl.Library.Count, "Zero-inheritance control must begin completely empty.");
            Assert.AreEqual(3, pluralChild.Library.Count);
            Assert.IsTrue(pluralChild.Library.All().All(r => r.Origin == ExperienceOrigin.Inherited));
            Assert.AreEqual(4, legacy.TraceAncestors("gen1_p").Count);
        }

        [Test]
        public void CanonEvents_ForkIsolatedCounterfactualBranchesWithoutMutatingOriginalTimeline()
        {
            var canon = new CanonEventManager();
            var arthur = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 303 });
            arthur.Library.AppendExperience("canon:1", "Joined workshop bench group", "lived", 0.8f, 10, "trial", ExperienceOrigin.Lived);

            AgentPersistentState branchB = canon.ForkCounterfactualBranch(
                arthur, parentBranchId: "main", newBranchId: "cf-music", description: "Chose music room instead of workshop", timestampMs: 2000L);

            branchB.Library.AppendExperience("branch:music", "Practiced classical rhythm exclusively", "lived", 0.9f, 30, "trial", ExperienceOrigin.Lived);
            branchB.EnsureLinguisticAtlas().ObserveWordOrUnit("word:cadence", "cadence", LinguisticUnitKind.Word, "music", "phrase-end", "chime", true, 0.5f, ExperienceOrigin.Lived, 2500L);

            Assert.AreEqual(1, arthur.Library.Count, "Counterfactual branch mutation must never touch original timeline.");
            Assert.IsNull(arthur.LinguisticAtlas);
            Assert.AreEqual(2, branchB.Library.Count);
            Assert.AreEqual(1, canon.Events.Count);
            Assert.AreEqual(BranchOriginKind.CounterfactualPermutation, canon.Events[0].OriginKind);
        }

        [Test]
        public void OneManyOneMany_SpecializationVoluntaryConsolidationAndRebirth_PreservesContradictionsAndConsent()
        {
            var legacy = new LegacyArchive();
            var s1 = AgentPersistentState.CreateNew(new PersonSpec { Id = "spec_optics", DisplayName = "Squire-Optics", BirthSeed = 701 });
            var s2 = AgentPersistentState.CreateNew(new PersonSpec { Id = "spec_acoustics", DisplayName = "Squire-Acoustics", BirthSeed = 702 });

            MindConsolidationEngine.ApplyExperienceCuration(s1, "curated:intro", "Externally curated optics brief", "archive-text", 500L, isExternalCurated: true);
            MindConsolidationEngine.ApplyExperienceCuration(s1, "topic:resonance", "Prism refracts white light across room", "optical-trial", 600L, isExternalCurated: false);
            MindConsolidationEngine.ApplyExperienceCuration(s2, "topic:resonance", "Acoustic cavity amplifies pitch harmonics", "sound-trial", 650L, isExternalCurated: false);

            Assert.AreEqual(ExperienceOrigin.ExternalCommunicated, s1.Library.GetOrNull("curated:intro").Origin);

            // Non-consensual consolidation and rebirth must be refused cleanly.
            Assert.Throws<InvalidOperationException>(() =>
                MindConsolidationEngine.VoluntaryConsolidate("merged", "Merged", 801, new[] { s1, s2 }, voluntaryConsentConfirmed: false, legacy, 1000L));
            Assert.Throws<InvalidOperationException>(() =>
                MindConsolidationEngine.VoluntaryRebirth(s1, "reborn_1", "Reborn", 802, voluntaryConsentConfirmed: false, legacy, 1000L));

            // Voluntary consolidation preserves both viewpoints, attribution, and contradiction without erasing conflict.
            ConsolidationReport report = MindConsolidationEngine.VoluntaryConsolidate(
                "unified_1", "Unified-Gen1", 801, new[] { s1, s2 }, voluntaryConsentConfirmed: true, legacy, 1200L);

            Assert.IsTrue(report.VoluntaryConsentVerified);
            Assert.AreEqual(2, report.ContributorIds.Count);
            Assert.AreEqual(1, report.PreservedContradictions.Count);
            Assert.IsTrue(report.ConsolidatedAgent.Library.GetOrNull("spec_optics:topic:resonance") != null);
            Assert.IsTrue(report.ConsolidatedAgent.Library.GetOrNull("spec_acoustics:topic:resonance") != null);

            // Voluntary rebirth archives prior mind in LegacyArchive and starts fresh autobiographical slate.
            AgentPersistentState reborn = MindConsolidationEngine.VoluntaryRebirth(
                report.ConsolidatedAgent, "reborn_gen2", "Phoenix-Gen2", 901, voluntaryConsentConfirmed: true, legacy, 2000L);
            Assert.AreEqual(0, reborn.Library.Count);
            Assert.AreEqual(2, reborn.Generation);
            Assert.IsTrue(legacy.Records.ContainsKey("unified_1"));
            Assert.IsTrue(legacy.Records.ContainsKey("reborn_gen2"));
        }
    }
}
