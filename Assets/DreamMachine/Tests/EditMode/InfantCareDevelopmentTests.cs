using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class InfantCareDevelopmentTests
    {
        [Test]
        public void NewbornStartsWithZeroCaregiverTrustAndRichSpontaneousMotorRepertoire()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7);
            sim.EnableHouseholdLife();
            SimChild arthur = sim.Find("son");
            InfantState infant = sim.GetInfantState("son");

            Assert.IsNotNull(infant);
            Assert.AreEqual(0f, infant.CaregiverFamiliarity[0], 1e-5f, "Newborn must not start with innate Merlin familiarity.");
            Assert.AreEqual(0f, infant.CaregiverFamiliarity[1], 1e-5f, "Newborn must not start with innate Marie familiarity.");
            Assert.AreEqual(0f, infant.CaregiverTrust[0], 1e-5f, "Newborn must not start with innate Merlin trust.");
            Assert.AreEqual(0f, infant.CaregiverTrust[1], 1e-5f, "Newborn must not start with innate Marie trust.");
            Assert.AreEqual(0f, infant.CryToCareAssociation, 1e-5f);

            // Step comfortable awake infant across time and verify visibly expressive supine motor repertoire
            // (upward flexion off mat, lateral outward clearance, multiple behaviors, zero crying).
            float maxHipUpDeg = 0f;
            float maxShoulderUpDeg = 0f;
            bool sawRollAttempt = false;
            bool sawInfeasibleIntent = false;
            bool sawReach = false;

            for (int step = 0; step < 180; step++)
            {
                float t = step * 0.1f;
                bool kneelingNear = step >= 150 && step <= 165;
                infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f,
                    t, 0.1f, night: false, nearestCaregiverDist: kneelingNear ? 0.65f : 2.1f,
                    nearestCaregiverSeat: 0, stimulusYawRad: 0.4f, caregiverSpeaking: kneelingNear,
                    caregiverKneelingNearby: kneelingNear, tick: step, seed: arthur.Spec.BirthSeed);

                var cmd = infant.MotorCommand;
                if (-cmd.LeftHipPitch > maxHipUpDeg) maxHipUpDeg = -cmd.LeftHipPitch;
                if (-cmd.LeftShoulderPitch > maxShoulderUpDeg) maxShoulderUpDeg = -cmd.LeftShoulderPitch;
                Assert.LessOrEqual(cmd.LeftShoulderRoll, -12f, "Left shoulder must maintain outward clearance from torso.");
                Assert.GreaterOrEqual(cmd.RightShoulderRoll, 12f, "Right shoulder must maintain outward clearance from torso.");
                if (infant.CurrentBehavior == InfantMotorBehavior.RollAttempt) sawRollAttempt = true;
                if (infant.CurrentBehavior == InfantMotorBehavior.ReachCaregiver) sawReach = true;
                if (!infant.CurrentIntention.PhysicallyFeasible) sawInfeasibleIntent = true;
            }

            Assert.Greater(maxHipUpDeg, 55f, "Newborn kicking must visibly lift legs upward off the mat.");
            Assert.Greater(maxShoulderUpDeg, 55f, "Newborn waving must visibly lift arms upward off the mat.");
            Assert.IsTrue(sawRollAttempt, "Comfortable newborn should spontaneously attempt rolling.");
            Assert.IsTrue(sawReach, "Newborn should reach toward a kneeling caregiver.");
            Assert.IsTrue(sawInfeasibleIntent, "Observatory intention must honestly distinguish wanting vs physical infeasibility at Lie stage.");
        }

        [Test]
        public void DiscomfortIsWelfareCappedDrivesCryingAndCalmsWithCareIntoLibraryThreeAndDreamConsolidation()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7);
            sim.EnableHouseholdLife();
            SimChild arthur = sim.Find("son");
            InfantState infant = sim.GetInfantState("son");

            // Trigger bounded hunger need (respecting welfare caps).
            infant.ExpressNaturalNeed(InfantNeedKind.Hungry, arthur.Body, arthur.State.Emotions, 0.95f);
            Assert.LessOrEqual(infant.Discomfort, InfantState.WelfareDiscomfortCap, "Discomfort must remain welfare-capped.");
            Assert.AreEqual(0f, arthur.Body.Pain, 1e-5f, "Natural hunger must not inject artificial pain.");

            infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f,
                1.0f, 0.05f, false, 2.5f, 0, 0f, false, false, 20, arthur.Spec.BirthSeed);
            Assert.AreEqual(InfantMotorBehavior.AgitatedCryFlail, infant.CurrentBehavior);
            Assert.IsTrue(infant.MotorCommand.IsCrying, "Uncomfortable infant should cry.");
            Assert.IsTrue(infant.NeedsCaregiverAttention);

            float hungerBefore = arthur.Body.Hunger;
            float discomfortBefore = infant.Discomfort;
            float cortisolBefore = arthur.Body.Cortisol;
            float oxytocinBefore = arthur.Body.Oxytocin;

            // Parent picks up with head support, feeds, rocks, and speaks softly.
            infant.BeingHeld = true;
            infant.HeldBySeat = FamilySeats.Father;
            infant.CarePhase = CaregivingPhase.Feeding;
            for (int k = 0; k < 50; k++)
            {
                infant.ApplyCareRelief(arthur.Body, arthur.State.Emotions, FamilySeats.Father,
                    feeding: true, soothing: true, speaking: true, headSupported: true, dt: 0.06f);
                infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f,
                    1.0f + k * 0.06f, 0.06f, false, 0.2f, FamilySeats.Father, 0f, true, false, 20 + k, arthur.Spec.BirthSeed);
            }

            Assert.Less(arthur.Body.Hunger, hungerBefore - 0.3f, "Feeding must measurably reduce hunger.");
            Assert.Less(infant.Discomfort, discomfortBefore - 0.3f, "Care must measurably reduce discomfort.");
            Assert.Less(arthur.Body.Cortisol, cortisolBefore, "Soothing must lower cortisol.");
            Assert.Greater(arthur.Body.Oxytocin, oxytocinBefore, "Warm holding must raise oxytocin.");
            Assert.AreEqual(InfantMotorBehavior.CradledCalm, infant.CurrentBehavior);
            Assert.IsFalse(infant.MotorCommand.IsCrying, "Settled infant should stop crying.");

            // Complete episode and verify append-only Library III + Library II + earned trust.
            float relief = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Hungry, "feeding-and-cradling", discomfortBefore, infant.Discomfort,
                heardVoice: true, heldWithHeadSupport: true);
            Assert.Greater(relief, 0.3f);
            Assert.Greater(infant.CaregiverTrust[FamilySeats.Father], 0.2f, "Merlin trust should grow strictly from lived relief.");
            Assert.AreEqual(0f, infant.CaregiverTrust[FamilySeats.Mother], 1e-5f, "Uninvolved parent trust must remain 0 until lived interaction.");
            Assert.Greater(infant.CryToCareAssociation, 0.2f);
            Assert.IsNotNull(arthur.State.Library.GetOrNull("care:caregiver:merlin"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("care:relief:hungry"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("care:trust:merlin"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("hyp:care:response"));

            // Overnight consolidation reinforces caregiving memories in Library II & III.
            sim.ConsolidateNightLearning();
            Assert.IsNotNull(arthur.State.Library.GetOrNull("dream:care:day1"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("care:consolidation"));
        }
    }
}
