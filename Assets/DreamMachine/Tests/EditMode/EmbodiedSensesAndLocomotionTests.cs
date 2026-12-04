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

            // Lived caregiving relief while exposed to caregiver scent earns selective comfort attachment.
            son.X = -1.1f;
            son.Z = 1.4f;
            float relief = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Lonely, "warm_hold", 0.85f, 0.15f, heardVoice: true, heldWithHeadSupport: true);
            Assert.Greater(relief, 0.20f);
            float earnedA = son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA);
            Assert.Greater(earnedA, 0.10f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverB), 1e-6f);
            Assert.Greater(son.State.Attachment.VoluntaryApproachAffinity(ScentSignature.CaregiverA, near), 0.05f);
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
        public void AssistedStandingAndWalkingFadeSupportWithoutGrantingUnsupportedMilestones()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 122);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SimChild daughter = sim.Find("daughter");
            InfantState infant = sim.GetInfantState("daughter");

            daughter.State.AssistedLocomotion.BeginSupport(SupportModality.TwoHandCaregiver, 0.85f);
            for (int i = 0; i < 12; i++)
                sim.RecordAssistedLocomotionStep("daughter", 0.5f, grounded: true, balanced: true, stepDistanceM: 0.08f);

            Assert.Greater(daughter.State.AssistedLocomotion.AssistedStandingSec, 4f);
            Assert.GreaterOrEqual(daughter.State.AssistedLocomotion.AssistedSteps, 10);
            Assert.AreEqual(0f, daughter.State.AssistedLocomotion.UnsupportedStandingSec, 1e-6f);
            Assert.AreEqual(0, daughter.State.AssistedLocomotion.UnsupportedSteps);
            Assert.IsFalse(infant.Milestones.Standing);
            Assert.IsFalse(infant.Milestones.Walking);

            // Assisted stepping must not accrue independent locomotor competence.
            Assert.IsFalse(sim.RecordIndependentLocomotorTrial("daughter", 0.18f, 8f, fell: false, novelCondition: false, out float astScore));
            Assert.AreEqual(0f, astScore, 1e-6f);

            // Gradual fade through one-hand support down to zero external support.
            daughter.State.AssistedLocomotion.FadeSupport(0.45f);
            Assert.IsTrue(daughter.State.AssistedLocomotion.IsExternallyAssisted);
            daughter.State.AssistedLocomotion.BeginSupport(SupportModality.OneHandCaregiver, 0.30f);
            daughter.State.AssistedLocomotion.FadeSupport(0.35f);
            Assert.IsFalse(daughter.State.AssistedLocomotion.IsExternallyAssisted);
            Assert.AreEqual(SupportModality.None, daughter.State.AssistedLocomotion.ActiveSupport);

            // Only genuine unsupported standing & steps earn Standing and Walking milestones.
            for (int i = 0; i < 6; i++)
                sim.RecordAssistedLocomotionStep("daughter", 0.5f, grounded: true, balanced: true, stepDistanceM: 0.08f);

            Assert.IsTrue(infant.Milestones.Standing);
            Assert.IsTrue(infant.Milestones.Walking);
            Assert.IsNotNull(daughter.State.Library.GetOrNull("milestone:Standing"));
            Assert.IsNotNull(daughter.State.Library.GetOrNull("milestone:Walking"));
        }

        [Test]
        public void IndependentLocomotorExperimentationImprovesOverFrozenBaselineAndPersistsAcrossCheckpoints()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 123);
            Assert.IsTrue(sim.EnableHouseholdLife());
            SimChild son = sim.Find("son");
            var active = son.State.LocomotorExperiment;
            var frozen = new LocomotorExperimentTracker { FrozenPolicy = true };

            // Early balance challenge + slow step: active learner widens stance, moderates cadence, boosts push.
            for (int i = 0; i < 3; i++)
            {
                active.EvaluateLocomotorTrial(0f, 0.04f, 32f, fell: i == 0, novelCondition: false, out _);
                frozen.EvaluateLocomotorTrial(0f, 0.04f, 32f, fell: i == 0, novelCondition: false, out _);
            }
            Assert.Greater(active.StanceWidthBias, frozen.StanceWidthBias);
            Assert.Greater(active.PushForceScale, frozen.PushForceScale);

            for (int i = 0; i < 3; i++)
            {
                bool ok = sim.RecordIndependentLocomotorTrial("son", 0.16f + 0.02f * i, 14f, fell: false,
                    novelCondition: i == 2, out float s);
                Assert.IsTrue(ok);
                Assert.Greater(s, 0.50f);
            }
            active.RecordPostSleepRetention(true, 0.72f);

            Assert.GreaterOrEqual(active.IndependentSuccesses, 3);
            Assert.GreaterOrEqual(active.GrowthTransferSuccesses, 1);
            Assert.Greater(active.RollingLocomotorCompetence, 0.40f);
            Assert.Greater(active.PostSleepRetention, 0.55f);

            // Verify Attachment, AssistedLocomotion, and LocomotorExperiment survive full checkpoint serialization.
            son.State.Attachment.RecordScentComfortAssociation(ScentSignature.Bedding, 0.65f, 0.45f, 0.6f);
            son.State.AssistedLocomotion.RecordStandingStep(1.2f, grounded: true, balanced: true, stepDistanceM: 0.09f);

            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            SimChild rSon = restored.Find("son");
            Assert.AreEqual(son.State.Attachment.ComfortAssociationOf(ScentSignature.Bedding),
                rSon.State.Attachment.ComfortAssociationOf(ScentSignature.Bedding), 1e-3f);
            Assert.AreEqual(son.State.AssistedLocomotion.UnsupportedSteps, rSon.State.AssistedLocomotion.UnsupportedSteps);
            Assert.AreEqual(active.StanceWidthBias, rSon.State.LocomotorExperiment.StanceWidthBias, 1e-3f);
            Assert.AreEqual(active.PushForceScale, rSon.State.LocomotorExperiment.PushForceScale, 1e-3f);
            Assert.AreEqual(active.GrowthTransferSuccesses, rSon.State.LocomotorExperiment.GrowthTransferSuccesses);
            Assert.AreEqual(active.PostSleepRetention, rSon.State.LocomotorExperiment.PostSleepRetention, 1e-3f);
        }
    }
}
