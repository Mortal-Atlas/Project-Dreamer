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
    public sealed class SceneDirectorAndModesTests
    {
        [Test]
        public void AcceleratedPriorLifeRunnerExecutesRealTrialsSeparatesProvenanceAndTransfersAcrossEnvironments()
        {
            var episodes = new[]
            {
                new FoundationEpisode("ep-circuit-practice", 12.0, FoundationSource.Lived, "bench-session-1", "bench-continuity-probe", "measured-drop", null),
                new FoundationEpisode("ep-audio-lecture", 15.0, FoundationSource.Told, "club-mentor-note", "gain-stage-theory", "noted", new[] { "ep-circuit-practice" })
            };
            var competencies = new[]
            {
                new FoundationCompetency("comp-continuity", FoundationDomain.Intellectual, "v1", "ep-circuit-practice"),
                new FoundationCompetency("comp-lecture", FoundationDomain.Language, "v1", "ep-audio-lecture")
            };
            var foundation = new DevelopmentalFoundation("son", 18.0, episodes, competencies);

            SceneDirectorSpec festivalSpec = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            FunctionalUniverseEngine festivalEngine = SceneWorldBuilder.BuildWorld(festivalSpec, out Dictionary<string, AgentPersistentState> cast);
            AgentPersistentState arthur = cast["son"];
            AgentPersistentState alice = cast["daughter"];

            // Reset age cleanly on Arthur to simulate prior history progression up to 18.0y.
            arthur.Physiology.AgeDays = 0f;
            PriorLifeRunReport report = DevelopmentalHistoryRunner.RunAcceleratedHistory(arthur, foundation, festivalEngine, stepsPerEpisode: 2);

            Assert.AreEqual(HistoryOrigin.AcceleratedSimulated, report.ProvenanceOrigin);
            Assert.IsTrue(report.QualificationNote.Contains("Accelerated", StringComparison.OrdinalIgnoreCase));
            Assert.AreEqual(1, report.SimulatedEpisodesExecuted);
            Assert.AreEqual(1, report.AttributedBackgroundEpisodes);
            Assert.AreEqual(2, report.ExecutedActionCount);
            Assert.IsEmpty(report.EarnedCompetencyIds, "Neither practice nor testimony can award unassessed competence.");
            BeliefRecord practice = arthur.Library.GetOrNull("prior:lived:ep-circuit-practice");
            Assert.AreEqual(ExperienceOrigin.Lived, practice.Origin);
            StringAssert.DoesNotContain("measured-drop", practice.Statement);
            Assert.IsTrue(practice.Appendices.Any(entry => entry.Evidence.Contains("action=")));
            Assert.AreEqual(ExperienceOrigin.ExternalCommunicated, arthur.Library.GetOrNull("prior:attr:ep-audio-lecture").Origin);

            // Arrival check succeeds for festival after developmental progression.
            ArrivalCheckResult arrival = SceneWorldBuilder.EvaluateArrival(festivalSpec, festivalEngine, cast);
            Assert.IsTrue(arrival.Passed, string.Join("; ", arrival.UnmetReasons));

            // Execute autonomous unscripted steps for Arthur in the festival stage.
            int arthurRecordsBeforeStation = arthur.Library.Count;
            string arthurFingerprint = arthur.Navigation.BirthSeed.Fingerprint;
            UniverseCognitiveRunner.StepSquireDecision(arthur, festivalEngine, "diagnose-stage-amp", "university-festival");
            UniverseCognitiveRunner.StepSquireDecision(alice, festivalEngine, "check-stage-sound", "university-festival");

            // Private cognition isolation: Alice does not contain Arthur's prior-history episode IDs.
            Assert.IsNull(alice.Library.GetOrNull("prior:lived:ep-circuit-practice"));

            // Transition exact same persistent Arthur & Alice into dissimilar Eastbound Rail Station environment.
            SceneDirectorSpec stationSpec = FunctionalScenarios.BuildRailSignalStationSpec(enableHybridWetware: true);
            FunctionalUniverseEngine stationEngine = SceneWorldBuilder.BuildWorld(stationSpec, out _);
            DevelopmentalHistoryRunner.TransferCastToEnvironment(cast, stationEngine, "platform-junction");

            ActionExecutionResult stationResult = UniverseCognitiveRunner.StepSquireDecision(arthur, stationEngine, "inspect-rail-signal", "transit-station");
            Assert.AreNotEqual(ActionOutcomeStatus.Inconclusive, stationResult.Status);
            Assert.AreEqual(arthurFingerprint, arthur.Navigation.BirthSeed.Fingerprint);
            Assert.IsNotNull(arthur.Library.GetOrNull("prior:lived:ep-circuit-practice"));
            Assert.GreaterOrEqual(arthur.Library.Count, arthurRecordsBeforeStation);
        }

        [Test]
        public void AcceleratedHistoryWithNoAffordancesCannotRecordLivedPractice()
        {
            var episode = new FoundationEpisode(
                "ep-no-affordance", 1.0, FoundationSource.Lived, "curriculum",
                "pick up a cup", "cup lifted", Array.Empty<string>());
            var foundation = new DevelopmentalFoundation(
                "son", 18.0, new[] { episode }, Array.Empty<FoundationCompetency>());
            SceneWorldBuilder.BuildWorld(FunctionalScenarios.BuildUniversityFestivalSpec(), out var cast);
            AgentPersistentState arthur = cast["son"];

            var report = DevelopmentalHistoryRunner.RunAcceleratedHistory(
                arthur, foundation, new FunctionalUniverseEngine(new UniverseWorldState()));

            Assert.AreEqual(0, report.ExecutedActionCount);
            Assert.AreEqual(0, report.SimulatedEpisodesExecuted);
            Assert.IsNull(arthur.Library.GetOrNull("prior:lived:ep-no-affordance"));
            Assert.IsEmpty(report.EarnedCompetencyIds);
        }

        [Test]
        public void ResearcherModesEnforceAuthorityBoundariesZeroMutationInspectionAndBranchIsolation()
        {
            SceneDirectorSpec spec = FunctionalScenarios.BuildUniversityFestivalSpec();
            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(spec, out Dictionary<string, AgentPersistentState> cast);

            var observer = new ResearcherSession(ResearcherMode.Observer, engine, cast);
            string beforeArthurJson = cast["son"].ToJson();
            long eventsBefore = engine.State.EventLedger.Count;

            UniverseWorldState inspectedWorld = observer.InspectWorld();
            ThreeLibraryObservatorySnapshot inspectedSquire = observer.InspectSquire("son");
            Assert.AreEqual("university-music-festival", inspectedWorld.WorldId);
            Assert.AreEqual("son", inspectedSquire.AgentId);

            // Observer cannot mutate world via Director/Actor/Permutation/WorldBuilder operations.
            Assert.Throws<InvalidOperationException>(() => observer.IntroduceCircumstance("main-stage", "stage-amplifier", "power-dip", "Grid voltage sag"));
            Assert.Throws<InvalidOperationException>(() => observer.ActAsEmbodiment(new ActionExecutionRequest { ActorId = "son", TargetObjectId = "stage-amplifier", Verb = "inspect" }));
            Assert.Throws<InvalidOperationException>(() => observer.ForkBranch("unauthorized-fork"));
            Assert.Throws<InvalidOperationException>(() => observer.AddLocation(new UniverseLocation { Id = "extra", Name = "Extra" }));
            Assert.AreEqual(beforeArthurJson, cast["son"].ToJson(), "Observer must not mutate learner state.");
            Assert.AreEqual(eventsBefore, engine.State.EventLedger.Count, "Failed unauthorized calls must not alter EventLedger.");

            // Director introduces circumstance logged with DirectorIntervention provenance.
            observer.Mode = ResearcherMode.Director;
            UniverseEventRecord dirEvent = observer.IntroduceCircumstance("main-stage", "stage-amplifier", "weather-gust", "Evening gust rattled stage cables.");
            Assert.AreEqual(WorldEventProvenance.DirectorIntervention, dirEvent.Provenance);

            // Permutation creates an isolated counterfactual branch without mutating parent timeline or parent cast.
            observer.Mode = ResearcherMode.Permutation;
            ResearcherSession branch = observer.ForkBranch("counterfactual-actor-repair", ResearcherMode.Actor);
            Assert.AreEqual("university-music-festival", branch.InspectWorld().WorldId);
            Assert.AreEqual("counterfactual-actor-repair", branch.Engine.State.Clock.BranchId);

            ActionExecutionResult actorRepair = branch.ActAsEmbodiment(new ActionExecutionRequest
            {
                ActorId = "son",
                TargetObjectId = "stage-amplifier",
                TargetComponentId = "power-stage",
                Verb = "replace-part"
            });
            Assert.AreEqual(ActionOutcomeStatus.Succeeded, actorRepair.Status);
            Assert.IsTrue(branch.Engine.State.FindObject("stage-amplifier").FindComponent("power-stage").Operational);
            Assert.IsFalse(engine.State.FindObject("stage-amplifier").FindComponent("power-stage").Operational,
                "Parent timeline must remain isolated from counterfactual branch edits.");

            // WorldBuilder adds a new dynamic functional object into the parent engine cleanly.
            observer.Mode = ResearcherMode.WorldBuilder;
            observer.AddFunctionalObject(new FunctionalObject
            {
                Id = "backup-di-box",
                Name = "Passive DI Box",
                Category = "audio-tool",
                LocationId = "main-stage"
            });
            Assert.IsNotNull(engine.State.FindObject("backup-di-box"));
            Assert.IsNull(branch.Engine.State.FindObject("backup-di-box"));
        }
    }
}
