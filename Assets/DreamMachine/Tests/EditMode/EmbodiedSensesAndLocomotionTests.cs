using System;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class EmbodiedSensesAndLocomotionTests
    {
        sealed class TestOcclusion : ISoundOcclusion
        {
            public float WallX;
            public float TransFactor;
            public float Transmission(Vector3 a, Vector3 b) =>
                (a.X < WallX && b.X > WallX) || (a.X > WallX && b.X < WallX) ? TransFactor : 1f;
        }

        [Test]
        public void OlfactoryFieldAttenuatesWithDistanceOcclusionAndHabituationAndLearnsComfortAttachment()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 121);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SimChild son = sim.Find("son");
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-6f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverB), 1e-6f);

            var occlusion = new TestOcclusion { WallX = 0f, TransFactor = 0.25f };
            sim.Scents.SetEmitter(0, ScentSignature.CaregiverA, -1.2f, 1.4f, 0.85f, 3.0f);

            float near = sim.Scents.Sample(-1.0f, 1.4f, ScentSignature.CaregiverA, occlusion, 0f);
            float mid = sim.Scents.Sample(-2.2f, 1.4f, ScentSignature.CaregiverA, occlusion, 0f);
            float occluded = sim.Scents.Sample(0.3f, 1.4f, ScentSignature.CaregiverA, occlusion, 0f);
            float farOut = sim.Scents.Sample(-5.0f, 1.4f, ScentSignature.CaregiverA, occlusion, 0f);
            float habituated = sim.Scents.Sample(-1.0f, 1.4f, ScentSignature.CaregiverA, occlusion, 0.8f);

            Assert.Greater(near, mid);
            Assert.Greater(near, occluded * 1.5f);
            Assert.Greater(near, habituated * 1.4f);
            Assert.AreEqual(0f, farOut, 1e-6f);

            // Exposure without actual relief must NOT earn comfort attachment.
            son.State.Attachment.RecordScentComfortAssociation(ScentSignature.CaregiverA, near, 0f, 0.2f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-6f);
            Assert.Greater(son.State.Attachment.HabituationOf(ScentSignature.CaregiverA), 0f);
            float habBeforeDecay = son.State.Attachment.HabituationOf(ScentSignature.CaregiverA);
            son.State.Attachment.DecayHabituation(4f);
            Assert.Less(son.State.Attachment.HabituationOf(ScentSignature.CaregiverA), habBeforeDecay);

            // Lived caregiving relief while OUT OF SCENT RANGE must NOT earn comfort attachment.
            son.X = 8.5f;
            son.Z = 8.5f;
            float reliefOutOfRange = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Lonely, "warm_hold", 0.85f, 0.15f, heardVoice: true, heldWithHeadSupport: true);
            Assert.Greater(reliefOutOfRange, 0.20f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-6f);

            // Moving caregiver emitter shifts scent peak dynamically; relief IN RANGE earns attachment.
            sim.SyncCaregiverScentPosition(FamilySeats.Father, 2.2f, 1.0f);
            sim.Tick();
            float shiftedPeak = sim.Scents.Sample(2.2f, 1.0f, ScentSignature.CaregiverA, occlusion, 0f);
            float oldSpot = sim.Scents.Sample(-1.2f, 1.4f, ScentSignature.CaregiverA, occlusion, 0f);
            Assert.Greater(shiftedPeak, 0.50f);
            Assert.Less(oldSpot, 0.05f);

            son.X = 8.5f;
            son.Z = 8.5f;
            float relief = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Lonely, "warm_hold", 0.85f, 0.15f, heardVoice: true, heldWithHeadSupport: true,
                nativeLearnerPosition: new Vector2(2.1f, 1.0f));
            Assert.Greater(relief, 0.20f);
            float earnedA = son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA);
            Assert.Greater(earnedA, 0.10f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverB), 1e-6f);
            Assert.Greater(son.State.Attachment.VoluntaryApproachAffinity(ScentSignature.CaregiverA, shiftedPeak), 0.05f);
        }

        [Test]
        public void SkinPainMapSustainedPressureProducesReversibleParesthesiaAndReleaseTingle()
        {
            var skin = new SkinPainMap();
            int footPatch = (int)BodySegment.LeftFoot;
            Assert.AreEqual(1f, skin.SensoryReliabilityOf(footPatch), 1e-6f);
            Assert.AreEqual(1f, skin.MotorReliabilityOf(footPatch), 1e-6f);

            // Brief moderate pressure below pain threshold does not cause immediate paresthesia or pain.
            skin.SetPressure(footPatch, 0.32f);
            for (int i = 0; i < 10; i++) skin.Tick(0.1f);
            Assert.AreEqual(0f, skin.PainOf(footPatch), 1e-6f);
            Assert.AreEqual(0f, skin.ParesthesiaOf(footPatch), 1e-6f);

            // Sustained compression beyond ParesthesiaOnsetSeconds (4s) induces reversible paresthesia.
            for (int i = 0; i < 65; i++) skin.Tick(0.1f);
            float peakParesthesia = skin.ParesthesiaOf(footPatch);
            Assert.Greater(peakParesthesia, 0.15f);
            Assert.LessOrEqual(peakParesthesia, SkinPainMap.ParesthesiaCap);
            Assert.Less(skin.SensoryReliabilityOf(footPatch), 0.92f);
            Assert.Less(skin.MotorReliabilityOf(footPatch), 0.94f);
            Assert.AreEqual(footPatch, skin.MostAffectedPatch);

            // Releasing pressure yields benign transient tingle, followed by complete reversible recovery.
            skin.SetPressure(footPatch, 0f);
            skin.Tick(0.1f);
            Assert.Greater(skin.TingleOf(footPatch), 0.02f);

            for (int i = 0; i < 120; i++) skin.Tick(0.1f);
            Assert.AreEqual(0f, skin.ParesthesiaOf(footPatch), 1e-4f);
            Assert.AreEqual(0f, skin.TingleOf(footPatch), 1e-4f);
            Assert.AreEqual(1f, skin.SensoryReliabilityOf(footPatch), 1e-4f);
            Assert.AreEqual(1f, skin.MotorReliabilityOf(footPatch), 1e-4f);
        }

        [Test]
        public void NativeSkinMapAdvancesOnlyOnItsOwnClock()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 124);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SkinPainMap skin = sim.Skeleton.UseNativeSkinSource(FamilySeats.Son);
            int patch = (int)BodySegment.LeftFoot;
            skin.SetPressure(patch, 0.35f);
            sim.RunTicks(120);
            Assert.AreEqual(0.35f, skin.PressureOf(patch), 1e-5f);
            Assert.AreEqual(0f, skin.MaxParesthesia);

            for (int n = 0; n < 120; n++) skin.Tick(WorldSimulation.Dt);
            Assert.Greater(skin.ParesthesiaOf(patch), 0.1f);
        }

        [Test]
        public void AssistedAndSyntheticSamplesCannotGrantIndependentLocomotion()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 122);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SimChild daughter = sim.Find("daughter");
            InfantState infant = sim.GetInfantState("daughter");
            var state = daughter.State.AssistedLocomotion;

            void Record(LocomotorEvidenceSource source, float hand, float root, bool loadedFoot = true)
            {
                sim.RecordAssistedLocomotionStep("daughter", 0.5f, loadedFoot, true, true, source, hand, root);
            }

            state.BeginSupport(SupportModality.TwoHandCaregiver, 0.85f);
            Record(LocomotorEvidenceSource.ExternalSynthetic, 12f, 0f);
            Record(LocomotorEvidenceSource.ControlledNativePhysics, 12f, 5f);
            Record(LocomotorEvidenceSource.ControlledNativePhysics, 12f, 0f, loadedFoot: false);
            Record(LocomotorEvidenceSource.ControlledNativePhysics, 0f, 0f);
            Assert.AreEqual(0f, state.AssistedStandingSec);

            for (int i = 0; i < 12; i++)
                Record(LocomotorEvidenceSource.ControlledNativePhysics, 12f, 0f);
            Assert.AreEqual(6f, state.AssistedStandingSec);
            Assert.AreEqual(12, state.AssistedSteps);
            Assert.AreEqual(0f, state.UnsupportedStandingSec);
            Assert.AreEqual(0, state.UnsupportedSteps);

            state.FadeSupport(0.45f);
            Assert.IsTrue(state.IsExternallyAssisted);
            state.BeginSupport(SupportModality.OneHandCaregiver, 0.30f);
            state.FadeSupport(0.35f);
            Assert.AreEqual(SupportModality.None, state.ActiveSupport);

            // Stored counters from older audits remain readable and cannot trigger new milestones.
            state.UnsupportedStandingSec = 6f;
            state.UnsupportedSteps = 6;
            state.UnsupportedDistanceM = 0.48f;
            Record(LocomotorEvidenceSource.ControlledNativePhysics, 12f, 0f);
            Assert.IsFalse(infant.Milestones.Standing);
            Assert.IsFalse(infant.Milestones.Walking);
            Assert.IsNull(daughter.State.Library.GetOrNull("milestone:Standing"));
            Assert.IsNull(daughter.State.Library.GetOrNull("milestone:Walking"));

            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            var saved = restored.Find("daughter").State.AssistedLocomotion;
            Assert.AreEqual(6f, saved.AssistedStandingSec);
            Assert.AreEqual(12, saved.AssistedSteps);
            Assert.AreEqual(6, saved.UnsupportedSteps);
            Assert.AreEqual(0.48f, saved.UnsupportedDistanceM, 1e-5f);
        }

        [Test]
        public void LocomotorPolicyModelAndCheckpointPreserveScoredState()
        {
            // Controlled model inputs exercise scoring and serialization.
            var active = new LocomotorExperimentTracker();
            var frozen = new LocomotorExperimentTracker { FrozenPolicy = true };

            for (int i = 0; i < 3; i++)
            {
                active.EvaluateLocomotorTrial(0f, 0.04f, 32f, fell: i == 0, novelCondition: false, out _);
                frozen.EvaluateLocomotorTrial(0f, 0.04f, 32f, fell: i == 0, novelCondition: false, out _);
            }
            Assert.Greater(active.StanceWidthBias, frozen.StanceWidthBias);
            Assert.Greater(active.PushForceScale, frozen.PushForceScale);

            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(active.EvaluateLocomotorTrial(0f, 0.16f + 0.02f * i, 14f,
                    fell: false, novelCondition: i == 2, out float score));
                Assert.Greater(score, 0.50f);
            }
            Assert.AreEqual(0f, active.PostSleepRetention);
            active.MarkSleepCycleCompleted(1);
            Assert.IsTrue(active.AwaitingPostSleepVerification);
            Assert.IsFalse(active.EvaluateLocomotorTrial(0.85f, 0.19f, 12f,
                fell: false, novelCondition: true, out _));
            Assert.IsTrue(active.AwaitingPostSleepVerification);
            Assert.IsTrue(active.EvaluateLocomotorTrial(0f, 0.19f, 12f,
                fell: false, novelCondition: true, out float postScore));

            Assert.GreaterOrEqual(active.IndependentSuccesses, 4);
            Assert.GreaterOrEqual(active.GrowthTransferSuccesses, 2);
            Assert.Greater(active.RollingLocomotorCompetence, 0.40f);
            Assert.AreEqual(postScore, active.PostSleepRetention, 1e-5f);

            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 123);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SimChild son = sim.Find("son");
            Assert.AreEqual(0, son.State.LocomotorExperiment.CompletedSleepCycles);
            Assert.AreEqual(0f, son.State.LocomotorExperiment.PostSleepRetention);
            son.State.LocomotorExperiment.LoadData(active.ToData());
            son.State.Attachment.RecordScentComfortAssociation(ScentSignature.Bedding, 0.65f, 0.45f, 0.6f);

            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            SimChild saved = restored.Find("son");
            Assert.AreEqual(son.State.Attachment.ComfortAssociationOf(ScentSignature.Bedding),
                saved.State.Attachment.ComfortAssociationOf(ScentSignature.Bedding), 1e-3f);
            Assert.AreEqual(active.StanceWidthBias, saved.State.LocomotorExperiment.StanceWidthBias, 1e-3f);
            Assert.AreEqual(active.PushForceScale, saved.State.LocomotorExperiment.PushForceScale, 1e-3f);
            Assert.AreEqual(active.GrowthTransferSuccesses, saved.State.LocomotorExperiment.GrowthTransferSuccesses);
            Assert.AreEqual(active.PostSleepRetention, saved.State.LocomotorExperiment.PostSleepRetention, 1e-3f);
        }
    }
}
