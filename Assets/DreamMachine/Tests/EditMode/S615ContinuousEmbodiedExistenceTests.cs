using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class S615ContinuousEmbodiedExistenceTests
    {
        [Test]
        public void ProgressiveDreamSession_RespectsCausalTimeHorizon_AndPersistsPartialState()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState agent = AgentPersistentState.CreateNew(pop.Find("son"));
            agent.EnableHybridWetware(Wetware.WetwareBridgeMode.ReciprocalPlastic, 128);
            agent.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);

            SharedMentalCanvas canvas = agent.EnsureMentalCanvas();
            canvas.ObserveMultimodalReality(
                "stage-amp", "Stage Amplifier", "audio-equipment",
                1.2f, 0.6f, 0.8f, 0.9f, 0.3f, 0.2f, 900L, new SensoryCanvasPayload(), "env:amp");
            agent.EnsureExperienceQueue().Enqueue(900L, ExperienceItemKind.UnprocessedExperience,
                CanvasSourceKind.ObservedReality, "Observed the stage amplifier", "env:amp",
                0.8f, 0.4f, 0.3f, 0.1f, 0f);

            ProgressiveDreamSession session = MultimodalDreamBuilder.BeginProgressiveDreamSession(
                agent, day: 1, startSimMs: 1000L, allowFragmentation: false, renderConfig: null, frameIntervalMs: 250L);

            Assert.AreEqual(0, session.ConstructedFrames.Count);
            Assert.AreEqual(1250L, session.NextFrameAvailableAtMs);
            Assert.IsFalse(session.IsComplete);

            // Causal bound: future frame cannot materialize before NextFrameAvailableAtMs.
            bool advancedEarly = MultimodalDreamBuilder.AdvanceProgressiveDreamSession(agent, session, currentSimMs: 1100L);
            Assert.IsFalse(advancedEarly);
            Assert.AreEqual(0, session.ConstructedFrames.Count);

            // Exactly 1 frame materializes at the due timestamp.
            bool advancedDue = MultimodalDreamBuilder.AdvanceProgressiveDreamSession(agent, session, currentSimMs: 1250L);
            Assert.IsTrue(advancedDue);
            Assert.AreEqual(1, session.ConstructedFrames.Count);
            Assert.AreEqual(1250L, session.ConstructedFrames[0].AvailableAtMs);
            Assert.IsFalse(session.IsComplete);

            // Save and restore mid-dream without losing or prematurely completing partial dream state.
            string json = agent.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.IsNotNull(restored.ActiveDreamSession);
            Assert.AreEqual(1, restored.ActiveDreamSession.ConstructedFrames.Count);
            Assert.IsFalse(restored.ActiveDreamSession.IsComplete);
            Assert.AreEqual(session.NextFrameAvailableAtMs, restored.ActiveDreamSession.NextFrameAvailableAtMs);

            long simMs = restored.ActiveDreamSession.NextFrameAvailableAtMs;
            int safety = 0;
            while (!restored.ActiveDreamSession.IsComplete && safety++ < 20)
            {
                bool step = MultimodalDreamBuilder.AdvanceProgressiveDreamSession(
                    restored, restored.ActiveDreamSession, simMs, archiveOnComplete: true);
                Assert.IsTrue(step);
                simMs = restored.ActiveDreamSession.NextFrameAvailableAtMs;
            }

            Assert.IsTrue(restored.ActiveDreamSession.IsComplete);
            MultimodalDreamSequence finalized = restored.ActiveDreamSession.ToMultimodalSequence();
            Assert.AreEqual(restored.ActiveDreamSession.TargetFrameCount, finalized.Frames.Count);
            Assert.GreaterOrEqual(finalized.Frames.Count, 2);

            DreamEpisodeRecord episode = restored.Dreams.Episodes.Single();
            CollectionAssert.AreEqual(new[] { "env:amp" }, episode.SourceMemoryIds);
            Assert.AreEqual(finalized.Frames.Count, episode.ConstructedFrames.Count);
            Assert.AreNotSame(finalized.Frames[0].VisualEntities, episode.ConstructedFrames[0].VisualEntities);
            Assert.IsFalse(finalized.Frames[0].Approach.Inspected);
            Assert.IsTrue(finalized.Frames.Last().Approach.Inspected);
            Assert.Greater(finalized.Frames.Last().Approach.ActorX, finalized.Frames[0].Approach.ActorX);
            Assert.IsTrue(finalized.Frames.All(frame => frame.Approach.EntityId == "stage-amp"));
            Assert.IsFalse(episode.WakingVerificationRun, "An internal inspection is not evidence of a waking success.");
            restored.ActiveDreamSession = null;
            AgentPersistentState reopened = AgentPersistentState.FromJson(restored.ToJson(), beginNewSession: false);
            DreamEpisodeRecord archived = reopened.Dreams.Episodes.Single();
            Assert.AreEqual(episode.InputChecksumSha256, archived.InputChecksumSha256);
            CollectionAssert.AreEqual(episode.ConstructedFrames.Select(frame => MiniJson.Stringify(frame.ToData())),
                archived.ConstructedFrames.Select(frame => MiniJson.Stringify(frame.ToData())));
        }

        [Test]
        public void DevelopmentalArtifact_SeparatesCompetenceOrigin_DurablePaths_AndNativePhysXMetrics()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "dreamer_s615_artifacts_" + Guid.NewGuid().ToString("N"));
            try
            {
                string durablePath = DevelopmentalArtifactRegistry.ResolveDurableStorePath(tempRoot, "s615_registry.json");
                Assert.IsTrue(durablePath.StartsWith(Path.GetFullPath(tempRoot), StringComparison.OrdinalIgnoreCase));

                var artifact = new DevelopmentalCompetenceArtifact
                {
                    ArtifactId = "art:walk:s615",
                    Domain = ArtifactDomain.BipedalWalkingPolicy,
                    Version = "1.0.0",
                    Status = ArtifactValidationStatus.ValidatedFunctional,
                    Origin = CompetenceOrigin.IndependentlyLearned
                };
                var reg = new DevelopmentalArtifactRegistry();
                reg.Artifacts[artifact.ArtifactId] = artifact;
                reg.SaveToFile(durablePath);
                DevelopmentalArtifactRegistry loaded = DevelopmentalArtifactRegistry.LoadFromFile(durablePath);
                Assert.AreEqual(CompetenceOrigin.IndependentlyLearned, loaded.Artifacts["art:walk:s615"].Origin);

                var failedPhysX = new OperationalVerificationResult();
                failedPhysX.RecordNativePhysicsLocomotion(
                    unsupportedDisplacementM: 0.08f, steps: 1, meanNormalForceN: 2.0f, maxJointSepM: 0.02f, requiredDisplacementM: 0.35f);
                Assert.IsTrue(failedPhysX.NativePhysics.MeasuredInNativePhysX);
                Assert.IsFalse(failedPhysX.NativePhysics.MeetsUnsupportedWalkThreshold);

                var passedPhysX = new OperationalVerificationResult();
                passedPhysX.RecordNativePhysicsLocomotion(
                    unsupportedDisplacementM: 0.62f, steps: 4, meanNormalForceN: 145.0f, maxJointSepM: 0.015f, requiredDisplacementM: 0.35f);
                Assert.IsTrue(passedPhysX.NativePhysics.MeasuredInNativePhysX);
                Assert.IsTrue(passedPhysX.NativePhysics.MeetsUnsupportedWalkThreshold);
                // Kinematic WalkLearner score remains separate from PhysX telemetry.
                Assert.AreEqual(0f, passedPhysX.MeasuredWalkEvalDistance, 1e-6f);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
        }

        [Test]
        public void UniversityFestival_BiologicalSleepRegulation_AndSessionCheckpointRoundTrip()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState veteran = AgentPersistentState.CreateNew(pop.Find("son"));
            veteran.Day = 365;
            veteran.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            veteran.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
            veteran.Walker.Practice(24, 0.7f, new DreamMachine.Util.SeededRandom(4141), null, 0f, 1f);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("term:capacitor", "capacitor", LinguisticUnitKind.Word, "electronics", "amp", "part", true, 0.4f, ExperienceOrigin.Lived, 20);
            var registry = new DevelopmentalArtifactRegistry();
            registry.ExtractFromValidatedIndividual(veteran, "arthur_v1", "1.0.0", minWalkDistance: 0.25f);
            var foundation = new DevelopmentalFoundation(
                characterId: "arthur_prior",
                ageYears: 18.0,
                episodes: new[]
                {
                    new FoundationEpisode("ep_walk", 1.2, FoundationSource.Lived, "sim_prev", "Balanced and walked across corridor", "walk_ok", Array.Empty<string>()),
                    new FoundationEpisode("ep_amp", 14.0, FoundationSource.Lived, "sim_prev", "Troubleshot amplifier jack", "amp_ok", new[] { "ep_walk" })
                },
                competencies: new[]
                {
                    new FoundationCompetency("cmp_walk", FoundationDomain.Motor, "1.0.0", "ep_walk"),
                    new FoundationCompetency("cmp_amp", FoundationDomain.PracticalJudgment, "1.0.0", "ep_amp")
                });

            SceneDirectorSpec spec = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(spec, out Dictionary<string, AgentPersistentState> cast);
            AgentPersistentState arthur = cast["son"];
            arthur.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
            arthur.EnsureMentalCanvas();
            arthur.EnsureExperienceQueue();

            var histSpec = new HistoryRecontextualizationSpec
            {
                TargetAgentId = "son",
                TargetDisplayName = "Arthur",
                TargetAgeYears = 18.0,
                SourceLocationToken = "home",
                TargetLocationToken = "main-stage",
                Relationships = { "Alice" },
                EducationTopics = { "signal-continuity" },
                CultureTags = { "university-festival" }
            };
            SceneWorldBuilder.CommissionMatureIndividual(spec, engine, cast, "son", foundation, registry, histSpec);

            // Matched newborn fresh-memory control.
            AgentPersistentState newborn = AgentPersistentState.CreateNew(pop.Find("son"));
            newborn.AgentId = "newborn_ctrl";

            bool sleeping = false;
            // Drive exertion until biological sleep onset triggers naturally via Energy/Melatonin pressure.
            for (int tick = 0; tick < 800 && !sleeping; tick++)
            {
                engine.AdvanceFixedStep(0.2);
                if (tick % 20 == 0)
                    UniverseCognitiveRunner.StepSquireDecision(arthur, engine, "inspect-stage", "audio-equipment", 4);
                SceneWorldBuilder.BiologicalStepAndRegulateSleep(arthur, engine, 0.2f, sleeping, exertionActive: true, out sleeping);
            }

            Assert.IsTrue(sleeping, "Biological fatigue/melatonin regulation must trigger sleep without fixed script.");
            Assert.IsNotNull(arthur.ActiveDreamSession);
            Assert.IsFalse(arthur.ActiveDreamSession.IsComplete);

            // Advance one due progressive dream frame, then save full session checkpoint mid-dream.
            for (int tick = 0; tick < 10 && arthur.ActiveDreamSession.ConstructedFrames.Count == 0; tick++)
            {
                engine.AdvanceFixedStep(0.1);
                SceneWorldBuilder.BiologicalStepAndRegulateSleep(arthur, engine, 0.1f, sleeping, exertionActive: false, out sleeping);
            }
            Assert.GreaterOrEqual(arthur.ActiveDreamSession.ConstructedFrames.Count, 1);

            string checkpointDir = Path.Combine(Path.GetTempPath(), "dreamer_s615_ckpt_" + Guid.NewGuid().ToString("N"));
            string checkpointPath = Path.Combine(checkpointDir, "festival_checkpoint.json");
            try
            {
                var sleepFlags = new Dictionary<string, bool>(StringComparer.Ordinal) { { "son", sleeping } };
                SceneWorldBuilder.SaveCommissionedSession(checkpointPath, engine, cast, sleepFlags);

                FunctionalUniverseEngine reloadedEngine = SceneWorldBuilder.LoadCommissionedSession(
                    checkpointPath, out Dictionary<string, AgentPersistentState> reloadedCast, out Dictionary<string, bool> reloadedSleep);

                AgentPersistentState loadedArthur = reloadedCast["son"];
                bool loadedSleeping = reloadedSleep["son"];
                Assert.IsTrue(loadedSleeping);
                Assert.IsNotNull(loadedArthur.ActiveDreamSession);
                Assert.AreEqual(arthur.ActiveDreamSession.ConstructedFrames.Count, loadedArthur.ActiveDreamSession.ConstructedFrames.Count);

                // Continue sleep after restore until dream finishes and physiological Energy >= 0.80 wakes Arthur.
                for (int tick = 0; tick < 1200 && loadedSleeping; tick++)
                {
                    reloadedEngine.AdvanceFixedStep(0.2);
                    SceneWorldBuilder.BiologicalStepAndRegulateSleep(loadedArthur, reloadedEngine, 0.2f, loadedSleeping, exertionActive: false, out loadedSleeping);
                }

                Assert.IsFalse(loadedSleeping, "Arthur should wake naturally after progressive dream completion and energy restoration.");
                Assert.IsTrue(loadedArthur.ActiveDreamSession.IsComplete);
                Assert.GreaterOrEqual(loadedArthur.Physiology.Energy, 0.80f);

                UniverseCognitiveRunner.StepSquireDecision(loadedArthur, reloadedEngine, "verify-stage-after-wake", "audio-equipment", 6);
                Assert.Greater(loadedArthur.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived), 0);
                Assert.AreEqual(0, newborn.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived));
                Assert.AreEqual(0, newborn.EnsureMentalCanvas().QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count);
            }
            finally
            {
                if (Directory.Exists(checkpointDir)) Directory.Delete(checkpointDir, recursive: true);
            }
        }
    }
}
