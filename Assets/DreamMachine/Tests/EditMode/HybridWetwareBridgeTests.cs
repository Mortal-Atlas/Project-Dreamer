using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HybridWetwareBridgeTests
    {
        [Test]
        public void PartialTimeCreditAndCheckpointRoundTripAreDeterministic()
        {
            var bridgeFullStep = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);
            var bridgeSplitStep = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);

            for (int tick = 0; tick < 20; tick++)
            {
                bridgeFullStep.Advance(0.05f, 0.80f, 0.20f, 0.15f, 0.70f, 0.60f, 0.55f, 0.30f, 0.10f);
                bridgeSplitStep.Advance(0.025f, 0.80f, 0.20f, 0.15f, 0.70f, 0.60f, 0.55f, 0.30f, 0.10f);
                bridgeSplitStep.Advance(0.025f, 0.80f, 0.20f, 0.15f, 0.70f, 0.60f, 0.55f, 0.30f, 0.10f);
            }

            Assert.AreEqual(bridgeFullStep.ElapsedMilliseconds, bridgeSplitStep.ElapsedMilliseconds);
            Assert.AreEqual(1000L, bridgeSplitStep.ElapsedMilliseconds);
            Assert.AreEqual(bridgeFullStep.TotalSpikes, bridgeSplitStep.TotalSpikes);
            CollectionAssert.AreEqual(bridgeFullStep.CopyPopulationRates(), bridgeSplitStep.CopyPopulationRates());

            // Mid-stream checkpoint & restore in live WorldSimulation matches un-interrupted twin.
            var worldA = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            var worldB = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(worldA.EnableHouseholdLife());
            Assert.IsTrue(worldB.EnableHouseholdLife());

            worldA.Find("son").State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            worldB.Find("son").State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);

            worldA.RunTicks(500);
            worldB.RunTicks(500);

            byte[] ck = worldA.CaptureCheckpoint();
            var restoredA = WorldSimulation.RestoreCheckpoint(ck);

            Assert.AreEqual("son", restoredA.Find("son").State.HybridWetware.OwnerAgentId);
            Assert.AreEqual(worldA.Find("son").Spec.BirthSeed, restoredA.Find("son").State.HybridWetware.OwnerBirthSeed);
            Assert.AreEqual(worldA.Find("son").State.HybridWetware.ElapsedMilliseconds,
                restoredA.Find("son").State.HybridWetware.ElapsedMilliseconds);
            Assert.AreEqual(worldA.Find("son").State.HybridWetware.TotalSpikes,
                restoredA.Find("son").State.HybridWetware.TotalSpikes);

            restoredA.RunTicks(300);
            worldB.RunTicks(300);
            CollectionAssert.AreEqual(worldB.CaptureCheckpoint(), restoredA.CaptureCheckpoint());
        }

        [Test]
        public void BidirectionalCausalInfluenceConnectsMindAndSyntheticWetware()
        {
            // Direction A: Grounded sensory/physiological/cultural state changes substrate drive and firing rates vs Disconnected.
            var highDrive = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);
            var disconnected = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.DisconnectedWetware, 128);
            var lowDrive = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);

            for (int t = 0; t < 40; t++)
            {
                highDrive.Advance(0.05f, 0.95f, 0.05f, 0.05f, 0.95f, 0.90f, 0.85f, 0.10f, 0.05f);
                lowDrive.Advance(0.05f, 0.25f, 0.65f, 0.55f, 0.15f, 0.15f, 0.20f, 0.80f, 0.60f);
                disconnected.Advance(0.05f, 0.95f, 0.05f, 0.05f, 0.95f, 0.90f, 0.85f, 0.10f, 0.05f);
            }

            Assert.Greater(highDrive.LastDriveSensory, lowDrive.LastDriveSensory);
            Assert.AreEqual(0f, disconnected.LastDriveSensory);
            Assert.Greater(highDrive.TotalSpikes, disconnected.TotalSpikes);
            CollectionAssert.AreNotEqual(highDrive.CopyPopulationRates(), lowDrive.CopyPopulationRates());

            // Direction B: Active wetware readout shifts LiveDecisionCoordinate, Library II candidate generation, and predictions;
            // outcome plasticity modifies subsequent readout compared against FrozenWetware.
            var plastic = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);
            var frozen = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.FrozenWetware, 128);
            for (int t = 0; t < 40; t++)
            {
                plastic.Advance(0.05f, 0.90f, 0.10f, 0.10f, 0.85f, 0.80f, 0.70f, 0.20f, 0.10f);
                frozen.Advance(0.05f, 0.90f, 0.10f, 0.10f, 0.85f, 0.80f, 0.70f, 0.20f, 0.10f);
            }

            WetwareReadoutSignal activeSignal = plastic.ComputeReadout(40);
            Assert.IsTrue(activeSignal.Active);

            var birth = new BirthSeedRecord("son", 41, 0);
            var ctxNoWetware = MakeSampleContext(40, default);
            var ctxWithWetware = MakeSampleContext(40, activeSignal);

            var traceNoWetware = PersonalPossibilityNavigator.Navigate(birth, ctxNoWetware, NavigationMode.SemanticAssociative, 4);
            var traceWithWetware = PersonalPossibilityNavigator.Navigate(birth, ctxWithWetware, NavigationMode.SemanticAssociative, 4);

            Assert.AreNotEqual(traceNoWetware.Coordinate.CoordinateIndex, traceWithWetware.Coordinate.CoordinateIndex);
            Assert.AreNotEqual(traceNoWetware.Coordinate.ContextHash, traceWithWetware.Coordinate.ContextHash);

            // Outcome-coupled plasticity updates plastic substrate & readout/encoder weights while Frozen stays unchanged.
            plastic.ApplyExperiencedOutcome(actionId: 7, memoryRecordId: "home:nav:item:1", success: true, predictedChance: 0.30f);
            frozen.ApplyExperiencedOutcome(actionId: 7, memoryRecordId: "home:nav:item:1", success: true, predictedChance: 0.30f);

            Assert.AreEqual(1, plastic.TotalPlasticityUpdates);
            Assert.AreEqual(7, plastic.LastOutcomeActionId);
            Assert.AreEqual("home:nav:item:1", plastic.LastOutcomeMemoryId);
            Assert.AreEqual(0, frozen.TotalPlasticityUpdates);

            for (int t = 0; t < 10; t++)
            {
                plastic.Advance(0.05f, 0.90f, 0.10f, 0.10f, 0.85f, 0.80f, 0.70f, 0.20f, 0.10f);
                frozen.Advance(0.05f, 0.90f, 0.10f, 0.10f, 0.85f, 0.80f, 0.70f, 0.20f, 0.10f);
            }
            WetwareReadoutSignal postPlastic = plastic.ComputeReadout(50);
            WetwareReadoutSignal postFrozen = frozen.ComputeReadout(50);
            Assert.AreNotEqual(postPlastic.ConfidenceDelta, postFrozen.ConfidenceDelta);
        }

        [Test]
        public void MatchedFiveConditionComparisonTracksCalibrationLearningAndCostAcross128CellNetworks()
        {
            var modes = new[]
            {
                WetwareBridgeMode.SiliconOnly,
                WetwareBridgeMode.ReciprocalPlastic,
                WetwareBridgeMode.FrozenWetware,
                WetwareBridgeMode.ShamReadout,
                WetwareBridgeMode.DisconnectedWetware
            };

            var observed = new Dictionary<WetwareBridgeMode, (int Decisions, int Completions, float MeanBrier, int Books, long Spikes, int PlasticUpdates, double WallMs)>();

            foreach (WetwareBridgeMode mode in modes)
            {
                var sw = Stopwatch.StartNew();
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
                Assert.IsTrue(world.EnableHouseholdLife());
                SimChild son = world.Find("son");
                ReciprocalWetwareBridge bridge = son.State.EnableHybridWetware(mode, 128);

                world.RunTicks(1600);
                sw.Stop();

                Assert.AreEqual(128, bridge.NeuronCount);
                Assert.IsNotNull(son.Wetware, "Legacy HebbianWetware must remain preserved.");
                Assert.Greater(son.State.Navigation.DecisionSequence, 0);

                var resolvedPreds = son.State.MindCloud.Predictions.Where(p => p.Resolved).ToList();
                Assert.Greater(resolvedPreds.Count, 0);
                float meanBrier = resolvedPreds.Average(p => p.BrierError);
                int completions = son.State.Navigation.RecentTraces.Count(t => t.LifecycleStatus == DecisionLifecycleStatus.Completed);

                if (mode == WetwareBridgeMode.SiliconOnly)
                {
                    Assert.AreEqual(0L, bridge.ElapsedMilliseconds);
                    Assert.AreEqual(0L, bridge.TotalSpikes);
                }
                else if (mode == WetwareBridgeMode.DisconnectedWetware)
                {
                    Assert.AreEqual(1600L * 50L, bridge.ElapsedMilliseconds);
                    Assert.AreEqual(0L, bridge.TotalSpikes);
                }
                else
                {
                    Assert.AreEqual(1600L * 50L, bridge.ElapsedMilliseconds);
                    Assert.Greater(bridge.TotalSpikes, 0L);
                }

                if (mode == WetwareBridgeMode.ReciprocalPlastic)
                {
                    Assert.Greater(bridge.TotalPlasticityUpdates, 0);
                    Assert.IsTrue(bridge.LastOutcomeActionId > 0);
                }
                else
                {
                    Assert.AreEqual(0, bridge.TotalPlasticityUpdates);
                }

                observed[mode] = (
                    son.State.Navigation.DecisionSequence,
                    completions,
                    meanBrier,
                    son.State.Library.Count,
                    bridge.TotalSpikes,
                    bridge.TotalPlasticityUpdates,
                    sw.Elapsed.TotalMilliseconds);

                TestContext.WriteLine(
                    $"{mode}: decisions={observed[mode].Decisions} completions={observed[mode].Completions} " +
                    $"meanBrier={observed[mode].MeanBrier:F4} l3Books={observed[mode].Books} " +
                    $"spikes={observed[mode].Spikes} plasticUpdates={observed[mode].PlasticUpdates} wallMs={observed[mode].WallMs:F1}");
            }

            Assert.AreEqual(5, observed.Count);
        }

        static PreDecisionContext MakeSampleContext(int tick, WetwareReadoutSignal signal)
        {
            var ctx = new PreDecisionContext
            {
                Tick = tick,
                LocalTimeSeconds = tick * 0.05f,
                Goal = "explore-household-affordances",
                Question = "which-household-activity",
                Domain = "household",
                Energy = 0.80f,
                Curiosity = 0.55f,
                Uncertainty = 0.35f,
                VariationNonce = 1,
                WetwareSignal = signal
            };
            ctx.Affordances.Add(new AffordanceCue(0, 1, "Picture cards", 1.2f, 0, 0, 0, false, false, 0.35f, 0.5f, 0f));
            ctx.Affordances.Add(new AffordanceCue(1, 2, "Ball", 2.0f, 1, 1, 0, false, false, 0.45f, 0.6f, 1f));
            ctx.Affordances.Add(new AffordanceCue(2, 3, "Wooden blocks", 1.5f, 0, 0, 0, false, false, 0.45f, 0.5f, 0f));
            ctx.Affordances.Add(new AffordanceCue(3, 4, "Lidded box", 2.5f, 0, 0, 1, false, false, 0.50f, 0.35f, 1f));
            return ctx;
        }
    }
}
