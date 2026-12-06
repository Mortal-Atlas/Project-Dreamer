using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ThreeLibraryExperienceLoopTests
    {
        sealed class StubOfflineTransport : ILocalExpressionTransport
        {
            public bool Available = true;
            public string Version = "offline-test-v1";
            public bool IsAvailable => Available;
            public string ModelVersion => Version;

            public bool TrySuggestExpression(string query, string topic, out string suggestion, out float priorProbability)
            {
                suggestion = "Tentative hypothesis for " + topic + ": inspect cable continuity before boosting gain.";
                priorProbability = 0.68f;
                return Available;
            }
        }

        [Test]
        public void LibraryOneDistinguishesStatisticalFallbackUnavailableBackendAndUnverifiedLocalModelSuggestions()
        {
            var lib = new HumanExpressionLibrary();

            // Without transport & allowLocalModel=false -> deterministic statistical fallback.
            List<ExpressionKnowledgeItem> stat = lib.Retrieve(10, "Open", "household", allowLocalModel: false);
            Assert.Greater(stat.Count, 0);
            Assert.AreEqual("offline-statistical-fallback", lib.LastAdapterStatus);
            Assert.IsTrue(stat.All(i => !i.LearnerVerified));

            // Probing local model with no transport reports unavailable explicitly.
            lib.Retrieve(11, "AmplifierGain", "workshop", allowLocalModel: true);
            Assert.AreEqual("unavailable-backend:no-transport", lib.LastAdapterStatus);

            // Offline transport going unavailable reports offline explicitly.
            var transport = new StubOfflineTransport { Available = false };
            lib.LocalTransport = transport;
            lib.Retrieve(12, "AmplifierGain", "workshop", allowLocalModel: true);
            Assert.AreEqual("unavailable-backend:offline", lib.LastAdapterStatus);

            // Active local transport adds LocalModelSuggestion marked LearnerVerified == false.
            transport.Available = true;
            List<ExpressionKnowledgeItem> modelHits = lib.Retrieve(13, "AmplifierGain", "workshop", allowLocalModel: true);
            Assert.AreEqual("local-model-suggestion", lib.LastAdapterStatus);
            ExpressionKnowledgeItem modelItem = modelHits.FirstOrDefault(i => i.Provenance == ExpressionProvenance.LocalModelSuggestion);
            Assert.IsNotNull(modelItem);
            Assert.IsFalse(modelItem.LearnerVerified);
            Assert.AreEqual(4, lib.RetrievalHistory.Count);

            var roundTripped = HumanExpressionLibrary.FromData(lib.ToData());
            Assert.AreEqual(lib.RetrievalHistory.Count, roundTripped.RetrievalHistory.Count);
            Assert.IsNotNull(roundTripped.FindById(modelItem.Id));
        }

        [Test]
        public void LibraryThreeRetrievesByContextPreservesOriginsAndSeparatesImaginedFromLivedRecords()
        {
            var lib = new LibraryThree();
            lib.AppendExperience("amp:cable", "Loose XLR shield caused hum", "continuity=fail", 0.85f, 100,
                "workbench", ExperienceOrigin.Lived, "workshop|audio|cable", "");
            lib.AppendExperience("amp:dream", "Imagined glowing transformer", "sleep-episode-2", 0.30f, 110,
                "dream-spool", ExperienceOrigin.Dreamed, "workshop|audio|transformer", "");
            lib.AppendExperience("amp:mentor", "Merlin warned about blown fuse", "spoken-tip", 0.60f, 120,
                "mentor:father", ExperienceOrigin.ExternalCommunicated, "workshop|audio|fuse", "");

            // Contradiction / revision appends without deleting history.
            lib.AppendExperience("amp:cable", "Reseated XLR shield fixed hum", "continuity=pass", 0.92f, 140,
                "workbench", ExperienceOrigin.Lived, "workshop|audio|cable", "revised-after-reseat");

            List<BeliefRecord> allAudio = lib.RetrieveByContext("workshop audio", "repair", maxResults: 5, excludeNonDirectSimulation: false);
            Assert.AreEqual(3, allAudio.Count);
            Assert.IsTrue(allAudio.Any(r => r.Origin == ExperienceOrigin.Dreamed));
            Assert.IsTrue(allAudio.Any(r => r.Origin == ExperienceOrigin.ExternalCommunicated));

            List<BeliefRecord> directOnly = lib.RetrieveByContext("workshop audio", "repair", maxResults: 5, excludeNonDirectSimulation: true);
            Assert.AreEqual(2, directOnly.Count);
            Assert.IsFalse(directOnly.Any(r => r.Origin == ExperienceOrigin.Dreamed));

            BeliefRecord cable = lib.GetOrNull("amp:cable");
            Assert.AreEqual(2, cable.Appendices.Count);
            Assert.AreEqual("revised-after-reseat", cable.ContradictionNote);

            var restored = LibraryThree.FromJson(lib.ToJson());
            BeliefRecord restoredCable = restored.GetOrNull("amp:cable");
            Assert.AreEqual(ExperienceOrigin.Lived, restoredCable.Origin);
            Assert.AreEqual("revised-after-reseat", restoredCable.ContradictionNote);
            Assert.IsTrue(restoredCable.ContextTag.Contains("workshop", StringComparison.Ordinal));
        }

        [Test]
        public void SameCognitionOperatesInDissimilarWorkshopDomainWithCompositionalPlansAndControls()
        {
            var spec = new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 41 };
            var state = AgentPersistentState.CreateNew(spec);

            state.EnsureHumanExpression().RegisterExpression(new ExpressionKnowledgeItem
            {
                Id = "expr:workshop:oscilloscope",
                Topic = "workshop-fault",
                ClaimKind = MediaClaim.EmpiricalEvidence,
                Attribution = "workshop-manual-v1",
                Provenance = ExpressionProvenance.CulturalRule,
                PriorProbability = 0.78f,
                Statement = "Checking signal path before replacing components isolates amplifier stage faults.",
                Confidence = 0.75f,
                LearnerVerified = false
            });

            List<ExpressionKnowledgeItem> l1 = state.HumanExpression.Retrieve(50, "oscilloscope", "workshop-fault", allowLocalModel: false);
            List<BeliefRecord> l3Initial = state.Library.RetrieveByContext("workshop-fault", "amplifier", maxResults: 3);
            Assert.Greater(l1.Count, 0);
            Assert.AreEqual(0, l3Initial.Count);

            var cloud = state.EnsureMindCloud();
            cloud.AddObservation(50, "audio-meter", "preamp-stage", "hum-60hz", 0.5f, 0.9f);
            cloud.GenerateQuestion(50, "amplifier-hum", 0.72f, "isolate-fault");

            var ctx = new PreDecisionContext
            {
                Tick = 50,
                LocalTimeSeconds = 2.5f,
                Goal = "isolate-amplifier-hum",
                Question = "which-stage-failed",
                Domain = "workshop-equipment-fault",
                Energy = 0.80f,
                Curiosity = 0.65f,
                Uncertainty = 0.72f,
                VariationNonce = 1
            };
            ctx.RetrievedLibraryOneSources.Add(l1[0].Id);
            ctx.Affordances.Add(new AffordanceCue(20, 1, "Probe Preamp Output", 1.0f, 0, 0, 0, false, false, l1[0].PriorProbability, 0.5f, 0f));
            ctx.Affordances.Add(new AffordanceCue(21, 2, "Swap Power Fuse", 2.2f, 0, 0, 1, false, false, 0.40f, 0.25f, 1f));
            ctx.Affordances.Add(new AffordanceCue(22, 3, "Inspect Stage Cable", 0.8f, 0, 0, 0, false, false, 0.62f, 0.5f, 0f));

            var trace = state.Navigation.RecordDecision(ctx, searchBudget: 3);
            Assert.IsNotNull(trace.SelectedCandidate);
            Assert.IsNotNull(trace.SelectedCandidate.Plan);
            Assert.AreEqual("workshop-equipment-fault", trace.SelectedCandidate.Plan.Domain);
            Assert.IsTrue(trace.SelectedCandidate.Plan.Steps.Contains(PlanStepKind.Investigate));
            Assert.IsTrue(trace.SelectedCandidate.Plan.Steps.Contains(PlanStepKind.Verify));
            Assert.IsTrue(trace.SelectedCandidate.Plan.Steps.Contains(PlanStepKind.Execute));

            // Simulate measured outcome & Library III revision -> subsequent retrieval sees lived record.
            int actionId = state.Navigation.AllocateActionId();
            cloud.RecordPreActionPrediction(actionId, 50, trace.SelectedCandidate.Statement, 0.70f);
            cloud.ResolvePrediction(actionId, actualSuccess: true);
            state.Library.AppendExperience(
                "workshop:probe:stage",
                "Probe Preamp Output isolated clean signal",
                "scope-vpp=1.2V;actionId=" + actionId,
                0.88f,
                55,
                "lived-workshop:" + trace.SelectedCandidate.Address.ToString(),
                ExperienceOrigin.Lived,
                "workshop-equipment-fault|amplifier-hum");

            List<BeliefRecord> l3After = state.Library.RetrieveByContext("workshop-equipment-fault amplifier-hum", "isolate-fault");
            Assert.AreEqual(1, l3After.Count);

            // Equal-budget baseline control check on exact same non-household affordances.
            var randomCtrl = PersonalPossibilityNavigator.Navigate(state.Navigation.BirthSeed, ctx, NavigationMode.RandomControl, searchBudget: 3);
            Assert.AreEqual(3, randomCtrl.Candidates.Count);
            Assert.IsTrue(randomCtrl.Candidates.All(c => c.FollowUpMode == PersonalPossibilityNavigator.FollowUpDirect));
        }

        [Test]
        public void ReadOnlyLibraryObservatoryInspectsAllThreeLibrariesWithoutMutatingSimulationState()
        {
            ThreeLibraryObservatorySnapshot lastSnapshot = null;

            // Identical twin simulations verify zero mutation from repeated read-only inspection.
            var twinA = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 73);
            var twinB = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 73);
            Assert.IsTrue(twinA.EnableHouseholdLife());
            Assert.IsTrue(twinB.EnableHouseholdLife());

            for (int step = 0; step < 24; step++)
            {
                twinA.RunTicks(50);
                twinB.RunTicks(50);
                lastSnapshot = LibraryObservatory.Inspect(twinA.Find("son").State, twinA.TickCount);
            }

            Assert.IsNotNull(lastSnapshot);
            Assert.AreEqual("son", lastSnapshot.AgentId);
            Assert.Greater(lastSnapshot.LibraryOne.KnowledgeItems.Count, 0);
            Assert.Greater(lastSnapshot.LibraryOne.RetrievalHistory.Count, 0);
            Assert.Greater(lastSnapshot.LibraryTwo.Decisions.Count, 0);
            Assert.Greater(lastSnapshot.LibraryThree.TotalBooks, 0);
            Assert.Greater(lastSnapshot.LibraryThree.PredictionsAndOutcomes.Count, 0);

            byte[] ckA = twinA.CaptureCheckpoint();
            byte[] ckB = twinB.CaptureCheckpoint();
            CollectionAssert.AreEqual(ckB, ckA, "Read-only observatory inspection must not alter simulation bytes.");
        }

        [Test]
        public void IndependentLibraryAblationsRunThroughSameLiveHouseholdDecisionLoopAndSurviveCheckpoint()
        {
            var results = new Dictionary<LibraryAblationMask, (int Decisions, int Books, int Appendices, float FinalAtlasMean)>();
            foreach (LibraryAblationMask mask in new[]
            {
                LibraryAblationMask.None,
                LibraryAblationMask.MaskLibraryOne,
                LibraryAblationMask.MaskLibraryTwo,
                LibraryAblationMask.MaskLibraryThree
            })
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
                Assert.IsTrue(world.EnableHouseholdLife());
                var son = world.Find("son");
                son.State.LibraryMasks = mask;

                world.RunTicks(700);
                byte[] ck = world.CaptureCheckpoint();
                var restored = WorldSimulation.RestoreCheckpoint(ck);
                var restoredSon = restored.Find("son");
                Assert.AreEqual(mask, restoredSon.State.LibraryMasks);

                restored.RunTicks(1000);
                var obs = LibraryObservatory.Inspect(restoredSon.State, restored.TickCount);
                Assert.Greater(obs.LibraryTwo.Decisions.Count, 0);
                Assert.Greater(obs.LibraryThree.TotalBooks, 0);

                if ((mask & LibraryAblationMask.MaskLibraryTwo) != 0)
                {
                    Assert.IsTrue(obs.LibraryTwo.Decisions.All(d =>
                        d.Candidates.All(c => c.Provenance.StartsWith("masked-L2-baseline", StringComparison.Ordinal))));
                }
                if ((mask & LibraryAblationMask.MaskLibraryOne) != 0)
                {
                    Assert.IsTrue(obs.LibraryTwo.Decisions.All(d =>
                        d.Candidates.All(c => c.Provenance.Contains("|L1:masked|", StringComparison.Ordinal))));
                }
                if ((mask & LibraryAblationMask.MaskLibraryThree) != 0)
                {
                    Assert.IsTrue(obs.LibraryTwo.Decisions.All(d =>
                        d.Candidates.All(c => c.Provenance.EndsWith("|L3:masked", StringComparison.Ordinal))));
                }

                float meanAtlas = obs.LibraryTwo.PersonalAtlasWeights.Count > 0
                    ? obs.LibraryTwo.PersonalAtlasWeights.Values.Average()
                    : 0.5f;
                results[mask] = (restoredSon.State.Navigation.DecisionSequence, obs.LibraryThree.TotalBooks, obs.LibraryThree.TotalRevisions, meanAtlas);
            }

            Assert.AreEqual(4, results.Count);
        }
    }
}
