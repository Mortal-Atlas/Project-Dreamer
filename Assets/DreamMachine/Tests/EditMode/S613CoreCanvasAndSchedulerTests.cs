using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class S613CoreCanvasAndSchedulerTests
    {
        [Test]
        public void CallosumAudit_AggregateBandwidth_NoTimestampDup_NoCrossPacketMix_DecoupledNeuralClock_AndUnseenGeneralization()
        {
            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var trainedAgent = AgentPersistentState.CreateNew(cfg.Find("son"));
            ReciprocalWetwareBridge trainedBridge = trainedAgent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            var callosum = trainedAgent.EnableCallosum(
                CallosumControlMode.BandwidthConstrained, latencyMs: 50, bandwidthFloatsPerStep: 4,
                profile: CallosumRepresentationProfile.Multimodal40D);
            callosum.MaxQueueDepth = 3;

            Assert.AreEqual(40, callosum.Dim);

            // 1. Neural clock advances independently BEFORE any message is even sent or arrives.
            long ticksWithoutMessages = 0;
            for (int t = 1; t <= 4; t++)
                callosum.StepBidirectional(trainedBridge, t * 50L, siliconVec: null, dtSeconds: 0.05);
            ticksWithoutMessages = trainedBridge.ElapsedMilliseconds;
            Assert.AreEqual(200L, ticksWithoutMessages, "Neural clock must advance regardless of incoming message arrivals.");

            // 2. Bounded queue capacity & backpressure + aggregate bandwidth invariant + no cross-packet mix.
            var vecA = new float[40];
            var vecB = new float[40];
            for (int i = 0; i < 40; i++)
            {
                vecA[i] = (i % 2 == 0) ? 0.7f : -0.4f;
                vecB[i] = -0.8f;
            }
            Assert.IsTrue(callosum.TransmitSiliconState(vecA, 300, "rep:alpha"));
            Assert.IsTrue(callosum.TransmitSiliconState(vecB, 300, "rep:beta"));
            Assert.IsTrue(callosum.TransmitSiliconState(vecB, 300, "rep:gamma"));
            // Queue cap = 3 -> 4th packet must trigger backpressure drop cleanly.
            Assert.IsFalse(callosum.TransmitSiliconState(vecB, 300, "rep:overflow"));
            Assert.Greater(callosum.BackpressureDropCount, 0);

            // Multiple delivery calls at identical horizon timestamp MUST NOT over-deliver or mix alpha with beta.
            callosum.AdvanceDelivery(350);
            float comp1 = callosum.LastSiliconCompleteness;
            callosum.AdvanceDelivery(350);
            callosum.AdvanceDelivery(350);
            Assert.AreEqual(comp1, callosum.LastSiliconCompleteness, 1e-6f);
            Assert.AreEqual("rep:alpha", callosum.ActiveS2WRepresentationId);

            // Flush alpha -> beta switches representation cleanly (clears old staging before starting beta).
            for (long ms = 400; ms <= 950; ms += 50)
                callosum.AdvanceDelivery(ms);
            Assert.AreEqual("rep:beta", callosum.ActiveS2WRepresentationId);

            // 3. Matched 40D generalization benchmark: train cleanly on diverse orthogonal/sinusoidal basis vectors,
            //    synchronizing each round-trip packet before training, then probe a PREVIOUSLY UNSEEN vector vs Frozen.
            var trAgent = AgentPersistentState.CreateNew(cfg.Find("son"));
            ReciprocalWetwareBridge trBridge = trAgent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            var trCal = trAgent.EnableCallosum(
                CallosumControlMode.BandwidthConstrained, latencyMs: 50, bandwidthFloatsPerStep: 10,
                profile: CallosumRepresentationProfile.Multimodal40D);

            var frozenAgent = AgentPersistentState.CreateNew(cfg.Find("son"));
            ReciprocalWetwareBridge frozenBridge = frozenAgent.EnableHybridWetware(WetwareBridgeMode.FrozenWetware, 128);
            var frozenCallosum = frozenAgent.EnableCallosum(
                CallosumControlMode.Frozen, latencyMs: 50, bandwidthFloatsPerStep: 10,
                profile: CallosumRepresentationProfile.Multimodal40D);

            long tMs = 1500;
            for (int ep = 0; ep < 48; ep++)
            {
                var trainVec = new float[40];
                int patternIdx = ep % 6;
                for (int d = 0; d < 40; d++)
                    trainVec[d] = 0.65f * (float)Math.Sin(0.35 * (patternIdx + 1) + 0.18 * d);

                string rep = $"train:{ep}";
                // Transmit S->W, advance 4 ticks to deliver into wetware, step neural output W->S, advance 5 ticks to deliver W->S.
                trCal.TransmitSiliconState(trainVec, tMs, rep);
                frozenCallosum.TransmitSiliconState(trainVec, tMs, rep);
                for (int k = 0; k < 5; k++)
                {
                    tMs += 50;
                    trCal.AdvanceDelivery(tMs);
                    frozenCallosum.AdvanceDelivery(tMs);
                }
                trCal.StepBidirectional(trBridge, tMs, null, 0.05, rep);
                frozenCallosum.StepBidirectional(frozenBridge, tMs, null, 0.05, rep);
                for (int k = 0; k < 5; k++)
                {
                    tMs += 50;
                    trCal.AdvanceDelivery(tMs);
                    frozenCallosum.AdvanceDelivery(tMs);
                }
                trCal.TrainStep(trainVec, 0.06f, expectedRepresentationId: rep);
            }

            var unseenVec = new float[40];
            for (int d = 0; d < 40; d++)
                unseenVec[d] = 0.65f * (float)Math.Cos(0.21 * d + 0.45f);

            // Feed unseen vector WITHOUT calling TrainStep on it -> must generalize using learned weights only.
            trCal.TransmitSiliconState(unseenVec, tMs, "unseen:probe");
            frozenCallosum.TransmitSiliconState(unseenVec, tMs, "unseen:probe");
            for (int k = 0; k < 5; k++)
            {
                tMs += 50;
                trCal.AdvanceDelivery(tMs);
                frozenCallosum.AdvanceDelivery(tMs);
            }
            trCal.StepBidirectional(trBridge, tMs, null, 0.05, "unseen:probe");
            frozenCallosum.StepBidirectional(frozenBridge, tMs, null, 0.05, "unseen:probe");
            for (int k = 0; k < 5; k++)
            {
                tMs += 50;
                trCal.AdvanceDelivery(tMs);
                frozenCallosum.AdvanceDelivery(tMs);
            }
            float trainedUnseenMse = CallosumVector.MeanSquaredError(trCal.ReadActiveWetwareToSiliconCopy(), unseenVec);
            float frozenUnseenMse = CallosumVector.MeanSquaredError(frozenCallosum.ReadActiveWetwareToSiliconCopy(), unseenVec);
            TestContext.Out.WriteLine($"Unseen 40D Generalization MSE: Trained={trainedUnseenMse:F4}, Frozen={frozenUnseenMse:F4}");
            Assert.Less(trainedUnseenMse, frozenUnseenMse, "Trained callosum without target shortcuts must generalize better to unseen multimodal inputs than Frozen baseline.");
        }

        [Test]
        public void SharedMentalCanvas_AndExperienceBuffer_DistinguishSources_ReactivateMemories_AndPersist()
        {
            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var agent = AgentPersistentState.CreateNew(cfg.Find("son"));
            agent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            agent.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);
            SharedMentalCanvas canvas = agent.EnsureMentalCanvas();
            ExperienceBuffer buffer = agent.EnsureExperienceQueue();

            // Coexisting distinct canvas representations: waking perception, dream, composed history, possibility, internal speech & musical imagination.
            canvas.ObserveReality("lantern", "Brass Lantern", "light", 1.2f, 0.4f, 0.8f, 0.85f, 0.15f, 0.4f, 100);
            canvas.ProjectInternalExperience(CanvasSourceKind.RememberedLived, "lantern", "First Lantern Memory", "Saw warm glow", 1.1f, 0.4f, 0.9f, 0.7f, 0.2f, 0.5f, 150, "obs:1", "lived-day1");
            canvas.ProjectInternalExperience(CanvasSourceKind.ComposedHistory, "workshop", "Mentor Workshop", "Apprenticed at lathe", 3.0f, 0.8f, -1.0f, 0.6f, 0.25f, 0.3f, 200, "comp:hist_4", "frankenstein-composed");
            canvas.ProjectInternalExperience(CanvasSourceKind.CounterfactualPossibility, "lantern", "Extinguished Branch", "What if flame goes out", 1.2f, 0.4f, 0.8f, 0.65f, 0.65f, -0.3f, 250, "nav:cf_2", "library-II");
            canvas.ProjectInternalExperience(CanvasSourceKind.Dream, "lantern_chime", "Lantern Chime Dream", "Floating chime sound", 0f, 1.5f, 0f, 0.9f, 0.5f, 0.7f, 300, "dream:1", "overnight", audioCue: "chime", musicalCue: "bach_wtc");

            Assert.AreEqual(1, canvas.QueryBySourceKind(CanvasSourceKind.ObservedReality).Count);
            Assert.AreEqual(1, canvas.QueryBySourceKind(CanvasSourceKind.RememberedLived).Count);
            Assert.AreEqual(1, canvas.QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count);
            Assert.AreEqual(1, canvas.QueryBySourceKind(CanvasSourceKind.CounterfactualPossibility).Count);
            Assert.AreEqual(1, canvas.QueryBySourceKind(CanvasSourceKind.Dream).Count);

            // Couple canvas strictly via Callosum and deliver feedback back into canvas.
            float[] encoded = canvas.EncodeToCallosumVector(16);
            for (int step = 0; step < 8; step++)
                agent.Callosum.StepBidirectional(agent.HybridWetware, 350L + step * 50L, encoded, 0.05, "canvas:step");
            canvas.ApplyWetwareCallosumFeedback(agent.Callosum.ReadActiveWetwareToSiliconCopy(), agent.Callosum.ActiveW2SRepresentationId, agent.Callosum.LastWetwareCompleteness, 750L);
            Assert.Greater(canvas.LastCallosumCompleteness, 0f);

            // ExperienceBuffer: chronological timeline + priority queue + partial progress + memory reactivation.
            buffer.Enqueue(100, ExperienceItemKind.SensoryObservation, CanvasSourceKind.ObservedReality, "Quiet background dust", "obs:dust", 0.2f, 0.1f, 0.1f, 0.1f, 0.0f, 0f, "dust");
            buffer.Enqueue(200, ExperienceItemKind.UnresolvedQuestion, CanvasSourceKind.CounterfactualPossibility, "Why did lantern flicker?", "q:flicker", 0.9f, 0.8f, 0.85f, 0.95f, 0.3f, 0.7f, "lantern", "safety");
            Assert.IsTrue(buffer.PendingQueue[0].Summary.Contains("lantern"));

            // Partially process flicker question (0.4 progress) -> save/restore -> resume -> complete -> later reactivate.
            Assert.IsTrue(buffer.ProcessNext(0.4f, 300, out ExperienceQueueItem partialItem));
            Assert.AreEqual(0.4f, partialItem.ProcessingProgress, 1e-4f);

            string json = agent.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.AreEqual(partialItem.ProcessingProgress, restored.ExperienceQueue.PendingQueue[0].ProcessingProgress, 1e-4f);
            Assert.AreEqual(canvas.Entities.Count, restored.MentalCanvas.Entities.Count);
            Assert.AreEqual(canvas.Frames.Count, restored.MentalCanvas.Frames.Count);

            Assert.IsTrue(restored.ExperienceQueue.ProcessNext(0.7f, 400, out _));
            Assert.AreEqual(1, restored.ExperienceQueue.TotalCompleted);

            // Older completed memory ("lantern") reactivates cleanly with original TimestampMs preserved!
            int reactivated = restored.ExperienceQueue.ReactivateRelevantMemories("lantern", 900L, maxItems: 1);
            Assert.AreEqual(1, reactivated);
            Assert.AreEqual(200L, restored.ExperienceQueue.PendingQueue[0].TimestampMs);
            Assert.AreEqual(1, restored.ExperienceQueue.PendingQueue[0].ReactivationCount);
        }

        [Test]
        public void AdaptiveScheduler_ThrottlesOnBackpressure_WhilePreservingAuthoritativeAndBiologicalTime()
        {
            var scheduler = new AdaptiveSimulationScheduler
            {
                TargetSpeedMultiplier = 100.0,
                FrameBudgetMs = 16.0
            };

            // Inject heavy measured tick wall-time (4.0ms/tick) & high queue depth -> budget allows ~4 ticks instead of requested ~33.
            SchedulerDecision d = scheduler.ComputeTickBudget(
                deltaRealSeconds: 0.016,
                lastMeasuredWallMsPerTick: 4.5,
                activeQueueDepth: 24,
                queueCapacity: 32,
                authoritativeSimTimeMs: 5000L);

            Assert.IsTrue(d.BackpressureActive);
            Assert.IsTrue(d.BiologicalTimeUnaltered);
            Assert.Less(d.AllowedTicks, d.RequestedTicks);
            Assert.Less(d.EffectiveSpeedMultiplier, d.TargetSpeedMultiplier);
            Assert.Greater(d.QueuePressure, 0.5);
            Assert.AreEqual(1L, d.BackpressureEventsCount);

            // Parallel world equivalence with live MentalCanvas & ExperienceBuffer enabled.
            WorldSimulation CreateSim(CognitiveExecutionMode mode)
            {
                var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
                var sim = WorldSimulation.Create(pop, QualityPreset.Phone, 515);
                sim.EnableHouseholdLife();
                sim.ParallelExecutor.Mode = mode;
                sim.ParallelExecutor.MaxWorkers = 2;
                foreach (var c in sim.Children)
                {
                    c.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
                    c.State.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);
                    c.State.EnsureMentalCanvas();
                    c.State.EnsureExperienceQueue();
                }
                return sim;
            }

            WorldSimulation s = CreateSim(CognitiveExecutionMode.SingleThreadedReference);
            WorldSimulation p = CreateSim(CognitiveExecutionMode.BoundedParallel);
            s.RunTicks(50);
            p.RunTicks(50);
            Assert.AreEqual(s.StateHash(), p.StateHash());
            Assert.GreaterOrEqual(p.ParallelExecutor.LastTelemetry.EstimatedCpuUtilization, 0.0);
        }
    }
}
