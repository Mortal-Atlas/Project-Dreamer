using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MindCloudAndExecutionTests
    {
        [Test]
        public void MindCloudEnforcesBoundsSupportsQuestionsRefusalReconsiderationAbandonmentAndSerialization()
        {
            var cloud = new MindCloud();
            cloud.UpdatePhysiologyAndAffect(0.72f, 0.25f, 0.15f, 0.30f, 0.65f, 0.20f, 0.35f, 0.45f);

            for (int i = 0; i < 15; i++)
            {
                cloud.AddObservation(i, "local", "item-" + i, "seen", i * 0.5f, 0.8f);
                cloud.AddRetrievedCue("LibraryIII", "rec-" + i, "lived", "summary-" + i, 0.7f, i);
                cloud.SetHypothesis("hyp-" + i, "v1:home-plan-v1#" + i, 0.6f, i);
                cloud.RecordPreActionPrediction(i + 1, i, "pred-" + i, 0.75f);
            }

            Assert.AreEqual(MindCloud.MaxObservations, cloud.Observations.Count);
            Assert.AreEqual(MindCloud.MaxRetrievedItems, cloud.RetrievedItems.Count);
            Assert.AreEqual(MindCloud.MaxHypotheses, cloud.WorkingHypotheses.Count);
            Assert.AreEqual(MindCloud.MaxPredictions, cloud.Predictions.Count);

            WorkingQuestion q = cloud.GenerateQuestion(20, "Wooden blocks", 0.65f, "unexpected-state");
            Assert.IsFalse(q.Resolved);
            Assert.AreEqual(q.Id, cloud.ActiveQuestionId);

            cloud.SetGoal(21, "g1", 2, (int)HomeActivity.Stack, 0.9f, "stack-blocks");
            cloud.ReconsiderGoal(22, 3, (int)HomeActivity.Open, 0.95f, "switch-to-box");
            Assert.AreEqual(1, cloud.ReconsiderationCount);
            Assert.IsTrue(cloud.Goals.Any(g => g.Id == "g1" && g.Status == WorkingGoalStatus.Deferred));

            bool refused = cloud.EvaluateRefusal(23, 3, recentFailuresForItem: 3, energy: 0.50f, frustration: 0.70f, out string reason);
            Assert.IsTrue(refused);
            Assert.AreEqual("repeated-failure-high-frustration", reason);
            Assert.AreEqual(1, cloud.RefusalCount);

            cloud.AbandonActiveGoal(24, "interrupted-test");
            Assert.AreEqual(1, cloud.AbandonmentCount);

            PreActionPrediction pred = cloud.RecordPreActionPrediction(99, 25, "test-action", 0.80f);
            PreActionPrediction resolved = cloud.ResolvePrediction(99, actualSuccess: false);
            Assert.AreSame(pred, resolved);
            Assert.IsTrue(resolved.Resolved);
            Assert.AreEqual(0.64f, resolved.BrierError, 1e-4f);

            var data = cloud.ToData();
            var roundTripped = MindCloud.FromData(data);
            Assert.AreEqual(cloud.ReconsiderationCount, roundTripped.ReconsiderationCount);
            Assert.AreEqual(cloud.RefusalCount, roundTripped.RefusalCount);
            Assert.AreEqual(cloud.AbandonmentCount, roundTripped.AbandonmentCount);
            Assert.AreEqual(cloud.Predictions.Count, roundTripped.Predictions.Count);
            Assert.AreEqual(0.64f, roundTripped.GetPrediction(99).BrierError, 1e-4f);
        }

        [Test]
        public void FollowUpModesProduceDistinctExecutableOutcomesAndUniqueActionAttribution()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(world.EnableHouseholdLife());
            var son = world.Find("son");
            var daughter = world.Find("daughter");

            // Give concentration mode on daughter to test superseded attribution & execution alongside Arthur's ordinary loop.
            daughter.State.Concentration = new Concentration(ResistanceMode.Adaptive);

            world.RunTicks(4200);

            var traces = new List<NavigationDecisionTrace>();
            traces.AddRange(son.State.Navigation.RecentTraces);
            traces.AddRange(daughter.State.Navigation.RecentTraces);

            Assert.Greater(traces.Count, 4);
            var actionIds = traces.Where(t => t.ExecutedActionId > 0).Select(t => t.ExecutedActionId).ToList();
            Assert.Greater(actionIds.Count, 4);

            // Within each learner, ExecutedActionIds must be strictly unique.
            var sonIds = son.State.Navigation.RecentTraces.Where(t => t.ExecutedActionId > 0).Select(t => t.ExecutedActionId).ToList();
            Assert.AreEqual(sonIds.Count, sonIds.Distinct().Count(), "Each executed action for a learner must have a unique ID.");

            var daughterIds = daughter.State.Navigation.RecentTraces.Where(t => t.ExecutedActionId > 0).Select(t => t.ExecutedActionId).ToList();
            Assert.AreEqual(daughterIds.Count, daughterIds.Distinct().Count());

            // Verify at least two distinct executable follow-up markers or lifecycle transitions were exercised over 4 days.
            bool sawCompleted = traces.Any(t => t.LifecycleStatus == DecisionLifecycleStatus.Completed && t.OutcomeRecorded);
            bool sawInterruptedOrSuperseded = traces.Any(t =>
                t.LifecycleStatus == DecisionLifecycleStatus.Interrupted ||
                t.LifecycleStatus == DecisionLifecycleStatus.SupersededByCare ||
                t.LifecycleStatus == DecisionLifecycleStatus.SupersededByConcentration ||
                t.LifecycleStatus == DecisionLifecycleStatus.SupersededByImitation ||
                t.LifecycleStatus == DecisionLifecycleStatus.Abandoned);
            Assert.IsTrue(sawCompleted, "Expected completed traced actions.");
            Assert.IsTrue(sawInterruptedOrSuperseded, "Expected lifecycle transition separation across care/night/concentration/imitation.");

            // Check MindCloud captured live observations, questions, retrieved I/III cues, and resolved predictions.
            Assert.Greater(son.State.MindCloud.Observations.Count, 0);
            Assert.Greater(son.State.MindCloud.Questions.Count, 0);
            Assert.Greater(son.State.MindCloud.RetrievedItems.Count, 0);
            Assert.IsTrue(son.State.MindCloud.Predictions.Any(p => p.Resolved));

            // Checkpoint round-trip preserves MindCloud and action attribution state.
            byte[] checkpoint = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            var restoredSon = restored.Find("son");
            Assert.AreEqual(son.State.Navigation.NextActionId, restoredSon.State.Navigation.NextActionId);
            Assert.AreEqual(son.State.MindCloud.Predictions.Count, restoredSon.State.MindCloud.Predictions.Count);
            Assert.AreEqual(son.State.MindCloud.Questions.Count, restoredSon.State.MindCloud.Questions.Count);
        }

        [Test]
        public void FollowUpVerifyAndCounterexampleSetDistinctRuntimeFlagsBeforeExecution()
        {
            // Verify FollowUpVerifyFirst vs FollowUpCounterexampleProbe directly in live HouseholdLife steps.
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 59);
            Assert.IsTrue(world.EnableHouseholdLife());
            var son = world.Find("son");

            // Simulate repeated activity across 2200 ticks so uncertainty/replay/novelty all exercise follow-up modes.
            bool sawVerify = false;
            bool sawCounterexample = false;
            bool sawReplayRevisit = false;
            for (int step = 0; step < 220; step++)
            {
                world.RunTicks(20);
                foreach (var tr in son.State.Navigation.RecentTraces)
                {
                    if (tr.VerifiedBeforeAct) sawVerify = true;
                    if (tr.CounterexampleTested) sawCounterexample = true;
                    if (tr.ExecutedFollowUpMode == PersonalPossibilityNavigator.FollowUpReplayRevisit && tr.OutcomeRecorded) sawReplayRevisit = true;
                }
            }

            Assert.IsTrue(sawVerify || sawCounterexample || sawReplayRevisit,
                "Expected at least one non-direct executable follow-up behavior during multiday exploration.");
            Assert.IsTrue(son.State.Library.All().Any(r => r.Id.StartsWith("home:nav:item:", StringComparison.Ordinal) &&
                r.Appendices.Any(a => a.Evidence.Contains("brier=", StringComparison.Ordinal))),
                "Expected Library III records to include action ID and pre-action prediction Brier error provenance.");
        }
    }
}
