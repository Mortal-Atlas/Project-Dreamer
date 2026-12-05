using System;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class NeurodiversityAndPlayTests
    {
        static WorldSimulation CreateWorld(int seed = 88)
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, seed);
            Assert.IsTrue(sim.EnableHouseholdLife());
            return sim;
        }

        [Test]
        public void AllSixPartenPlayFormsEmergeVoluntarilyFromContextWithoutCompulsion()
        {
            var dev = new AdaptiveDevelopmentState();
            dev.InitializeFromSeed(2026);
            dev.Profile.SocialInitiationThreshold = 0.25f;

            // 1. Unoccupied (low energy / resting)
            dev.StepRegulationAndPlay(1, 0.5f, 0.10f, 0.10f, peerNearby: false, peerSharingMaterials: false,
                sharedGoalAvailable: false, energy: 0.15f, curiosity: 0.50f);
            Assert.AreEqual(SocialPlayForm.Unoccupied, dev.CurrentPlayForm);

            // 2. Solitary (alone + curious)
            dev.StepRegulationAndPlay(2, 0.5f, 0.12f, 0.10f, peerNearby: false, peerSharingMaterials: false,
                sharedGoalAvailable: false, energy: 0.85f, curiosity: 0.70f);
            Assert.AreEqual(SocialPlayForm.Solitary, dev.CurrentPlayForm);

            // 3. Onlooker (peer nearby, higher social threshold/sensory load -> watches calmly without forced interaction)
            dev.Profile.SocialInitiationThreshold = 0.85f;
            dev.SensoryLoad = 0.45f;
            dev.StepRegulationAndPlay(3, 0.5f, 0.25f, 0.20f, peerNearby: true, peerSharingMaterials: false,
                sharedGoalAvailable: false, energy: 0.80f, curiosity: 0.65f);
            Assert.AreEqual(SocialPlayForm.Onlooker, dev.CurrentPlayForm);

            // 4. Parallel (side-by-side play without sharing materials)
            dev.Profile.SocialInitiationThreshold = 0.30f;
            dev.SensoryLoad = 0.18f;
            dev.StepRegulationAndPlay(4, 0.5f, 0.15f, 0.15f, peerNearby: true, peerSharingMaterials: false,
                sharedGoalAvailable: false, energy: 0.85f, curiosity: 0.75f);
            Assert.AreEqual(SocialPlayForm.Parallel, dev.CurrentPlayForm);

            // 5. Associative (exchanging materials without shared project goal)
            dev.StepRegulationAndPlay(5, 0.5f, 0.15f, 0.15f, peerNearby: true, peerSharingMaterials: true,
                sharedGoalAvailable: false, energy: 0.85f, curiosity: 0.80f);
            Assert.AreEqual(SocialPlayForm.Associative, dev.CurrentPlayForm);

            // 6. Cooperative requires reciprocal participation + communicated intent (researcher test condition)
            dev.StepRegulationAndPlay(6, 0.5f, 0.15f, 0.15f, peerNearby: true, peerSharingMaterials: true,
                sharedGoalAvailable: true, energy: 0.85f, curiosity: 0.85f,
                reciprocalParticipation: true, communicatedIntent: true,
                provenance: PlayObservationProvenance.ResearcherCondition);
            Assert.AreEqual(SocialPlayForm.Cooperative, dev.CurrentPlayForm);
            Assert.AreEqual(PlayObservationProvenance.ResearcherCondition, dev.LastPlayEpisode.Provenance);

            for (int f = 0; f < AdaptiveDevelopmentState.PlayFormCount; f++)
                Assert.GreaterOrEqual(dev.PlayFormCounts[f], 1, $"Play form {(SocialPlayForm)f} should be represented.");
        }

        [Test]
        public void MatchedProfileAccommodationsImproveGoalAchievementAndWellBeingOverUnaccommodatedBaseline()
        {
            var unaccommodated = CreateWorld(51);
            var accommodated = CreateWorld(51);
            var childU = unaccommodated.Find("son");
            var childA = accommodated.Find("son");

            // Give both identical elevated sensory sensitivity + distractibility + activity need
            void ConfigureProfile(AdaptiveDevelopmentState s)
            {
                s.Profile.Distractibility = 0.85f;
                s.Profile.SustainedAttentionSpan = 0.25f;
                s.Profile.ActivityNeed = 0.82f;
                s.Profile.AuditorySensitivity = 0.88f;
                s.Profile.CommunicationProcessingSec = 1.40f;
                s.Profile.InterestHyperfocusGain = 0.78f;
                s.SensoryLoad = 0.62f;
                s.WellBeing = 0.55f;
            }
            ConfigureProfile(childU.State.Development);
            ConfigureProfile(childA.State.Development);

            AccommodationFlags matched = AccommodationFlags.ShortChunkedSteps |
                                         AccommodationFlags.QuietLowStimEnvironment |
                                         AccommodationFlags.MovementBreakAllowed |
                                         AccommodationFlags.VisualSupportCue |
                                         AccommodationFlags.ExtraProcessingTime;
            accommodated.ApplyLearnerAccommodations("son", matched);

            bool okU = childU.State.Development.EvaluateSelfSelectedGoal(0.65f, 3.0f, true, AccommodationFlags.None,
                out float progU, out float wbU);
            bool okA = childA.State.Development.EvaluateSelfSelectedGoal(0.65f, 3.0f, true, matched,
                out float progA, out float wbA);

            Assert.Greater(progA, progU + 0.20f, "Matched accommodations must substantially improve learner goal progress.");
            Assert.Greater(wbA, wbU, "Matched accommodations must improve learner well-being.");
            Assert.IsTrue(okA);
            Assert.IsFalse(okU);
            Assert.Greater(childA.State.Development.AutonomyIndex, childU.State.Development.AutonomyIndex);
        }

        [Test]
        public void HarmlessStimmingLearnsRegulationEffectivenessAndIsNeverSuppressed()
        {
            var dev = new AdaptiveDevelopmentState();
            dev.InitializeFromSeed(303);
            dev.Profile.AuditorySensitivity = 0.90f;
            dev.SensoryLoad = 0.76f;
            dev.WellBeing = 0.50f;

            float initialLoad = dev.SensoryLoad;
            float initialWb = dev.WellBeing;
            for (int n = 0; n < 8; n++)
            {
                dev.StepRegulationAndPlay(10 + n, 0.25f, ambientNoise: 0.25f, visualClutter: 0.25f,
                    peerNearby: false, peerSharingMaterials: false, sharedGoalAvailable: false,
                    energy: 0.80f, curiosity: 0.60f);
            }

            Assert.GreaterOrEqual(dev.StimRegulationEpisodes, 1, "Harmless regulatory stimming must engage under elevated sensory load.");
            Assert.Less(dev.SensoryLoad, initialLoad, "Self-regulation stimming should lower sensory overload.");
            Assert.Greater(dev.WellBeing, initialWb);
        }

        [Test]
        public void RoutinePredictabilityAndAdvanceNoticeBufferSensoryLoad()
        {
            var abruptWorld = CreateWorld(77);
            var noticedWorld = CreateWorld(77);
            var aDev = abruptWorld.Find("daughter").State.Development;
            var nDev = noticedWorld.Find("daughter").State.Development;
            aDev.Profile.PredictabilityPreference = 0.90f;
            nDev.Profile.PredictabilityPreference = 0.90f;
            aDev.SensoryLoad = 0.20f;
            nDev.SensoryLoad = 0.20f;

            abruptWorld.RecordRoutineTransition("daughter", RoutineKind.TidyUp, advanceNotice: false);
            noticedWorld.RecordRoutineTransition("daughter", RoutineKind.TidyUp, advanceNotice: true);

            Assert.Less(nDev.SensoryLoad, aDev.SensoryLoad - 0.15f);
            Assert.Greater(nDev.WellBeing, aDev.WellBeing);
            Assert.Greater(nDev.RoutineFamiliarity, aDev.RoutineFamiliarity);
            Assert.AreEqual(1, nDev.AdvanceNoticesReceived);
            Assert.AreEqual(1, aDev.AbruptTransitionsExperienced);
        }

        [Test]
        public void PersonalInterestsEmergeFromLivedPerceptualExperienceAndPersistAcrossCheckpoints()
        {
            var sim = CreateWorld(123);
            var son = sim.Find("son");
            var daughter = sim.Find("daughter");

            // Distinct seeded profiles should differ across Arthur and Alice without stereotyping
            Assert.AreNotEqual(son.State.Development.Profile.PreferredRoundness,
                daughter.State.Development.Profile.PreferredRoundness);

            var redBox = new SensoryFeatureCue(0.85f, 0.22f, 0.18f, 0.35f, 0.10f, 0.1f, 0f, 1f);
            var blueBall = new SensoryFeatureCue(0.20f, 0.40f, 0.85f, 0.28f, 0.95f, 0.1f, 0f, 1f);

            for (int n = 0; n < 5; n++)
            {
                son.State.Development.StepRegulationAndPlay(n, 0.4f, 0.15f, 0.15f, false, false, false,
                    0.85f, 0.85f, redBox);
            }
            Assert.Greater(son.State.Development.ReadInterestFor(redBox), 0.40f);
            Assert.AreEqual(0f, son.State.Development.ReadInterestFor(blueBall), 1e-5f);

            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            var restoredSon = restored.Find("son");
            Assert.AreEqual(son.State.Development.ReadInterestFor(redBox),
                restoredSon.State.Development.ReadInterestFor(redBox), 1e-4f);
            Assert.AreEqual(son.State.Development.ActiveAccommodations,
                restoredSon.State.Development.ActiveAccommodations);
        }

        [Test]
        public void SpatialDistanceOcclusionReciprocityEmbodiedStimmingAndDynamicInterestsBehaveGroundedly()
        {
            // 1. Spatial proximity & wall occlusion in WorldSimulation
            var sim = CreateWorld(515);
            var son = sim.Find("son");
            var daughter = sim.Find("daughter");
            son.X = -6f; son.Z = 0f;
            daughter.X = 6f; daughter.Z = 0f; // 12m apart + blocked by wall
            int mid = sim.GridSize / 2;
            for (int z = 0; z < sim.GridSize; z++)
                sim.Elements.Material[sim.Elements.Index(mid, z)] = DreamMachine.Elements.ElementGrid.Stone;
            sim.RunTicks(16);
            Assert.IsFalse(son.State.Development.LastPlayEpisode.PeerNearby,
                "Distant or wall-occluded peer must not count as spatially nearby.");
            Assert.AreEqual(PlayObservationProvenance.Autonomous, son.State.Development.LastPlayEpisode.Provenance);

            // 2. Shared goal without reciprocal participation / communicated intent stays Associative, never Cooperative
            var dev = son.State.Development;
            dev.Profile.SocialInitiationThreshold = 0.25f;
            dev.SensoryLoad = 0.15f;
            dev.StepRegulationAndPlay(20, 0.3f, 0.14f, 0.14f, peerNearby: true, peerSharingMaterials: true,
                sharedGoalAvailable: true, energy: 0.85f, curiosity: 0.85f,
                reciprocalParticipation: false, communicatedIntent: false);
            Assert.AreNotEqual(SocialPlayForm.Cooperative, dev.CurrentPlayForm);

            // 3. Embodied stim amplitude + consequence evaluation (relief increases effectiveness, no relief lowers it)
            dev.ActiveStim = StimBehavior.HandFlap;
            dev.GetEmbodiedStimMotion(out float handAmp, out _, out _);
            Assert.Greater(handAmp, 0.5f);
            float baseEff = dev.StimEffectiveness[(int)StimBehavior.HandFlap];
            dev.RecordObservedStimConsequence(StimBehavior.HandFlap, 0.70f, 0.45f, 0.40f, 0.25f);
            Assert.Greater(dev.StimEffectiveness[(int)StimBehavior.HandFlap], baseEff);
            float raisedEff = dev.StimEffectiveness[(int)StimBehavior.HandFlap];
            dev.RecordObservedStimConsequence(StimBehavior.HandFlap, 0.50f, 0.52f, 0.30f, 0.32f);
            Assert.Less(dev.StimEffectiveness[(int)StimBehavior.HandFlap], raisedEff);

            // 4. Personal interest dynamic lifecycle: strengthens -> shifts to new object -> decays/disappears
            var oldCue = new SensoryFeatureCue(0.8f, 0.2f, 0.2f, 0.3f, 0.1f, 0f, 0f, 1f);
            var newCue = new SensoryFeatureCue(0.2f, 0.8f, 0.3f, 0.3f, 0.9f, 0f, 0f, 1f);
            dev.UpdatePersonalInterest(oldCue, pleasureSignal: 0.9f, noveltySignal: 0.8f, boredomDelta: 0f);
            Assert.Greater(dev.ReadInterestFor(oldCue), 0.20f);
            dev.UpdatePersonalInterest(newCue, pleasureSignal: 0.95f, noveltySignal: 0.95f, boredomDelta: 0f);
            dev.DecayUnusedInterests(0.35f);
            Assert.AreEqual(0f, dev.ReadInterestFor(oldCue), 1e-5f, "Decayed/bored interest should disappear below 0.05.");
            dev.RecordActualTaskPerformance(true, 0.9f, 0.25f, AccommodationFlags.ShortChunkedSteps);
            dev.RecordActualTaskPerformance(false, 0.3f, 0.65f, AccommodationFlags.None);
            Assert.Greater(dev.AccommodatedSuccesses, dev.UnaccommodatedSuccesses);
        }
    }
}
