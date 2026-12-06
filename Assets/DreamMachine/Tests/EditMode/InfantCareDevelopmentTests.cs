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
                infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f, arthur.Body.AgeDays,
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

            infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f, arthur.Body.AgeDays,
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
                infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f, arthur.Body.AgeDays,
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

        [Test]
        public void MultiDayWakeSleepPreservesVitalityCuriosityAndDoesNotGrantUnpracticedSkills()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 11);
            sim.EnableHouseholdLife();
            sim.Skeleton.Walkers[FamilySeats.Son].UseExternalPhysicalFeedback = true;
            sim.Skeleton.Walkers[FamilySeats.Daughter].UseExternalPhysicalFeedback = true;
            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            InfantState arthurInf = sim.GetInfantState("son");
            InfantState aliceInf = sim.GetInfantState("daughter");

            int tick = 0;
            for (int day = 0; day < 10; day++)
            {
                sim.OnMorningWake();
                arthur.Body.Hunger = 0.1f;
                alice.Body.Hunger = 0.1f;
                float arthurRange = 0f;
                float aliceRange = 0f;
                float prevHipA = 0f, prevHipB = 0f;

                // Simulate awake daytime steps without granting physical milestones.
                for (int s = 0; s < 120; s++)
                {
                    float dt = 0.1f;
                    sim.RunTicks(2);
                    arthurInf.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f, arthur.Body.AgeDays,
                        day * 20f + s * dt, dt, night: false, 1.4f, 0, 0.35f, s % 20 == 0, false, tick, arthur.Spec.BirthSeed);
                    aliceInf.Step(alice.Body, alice.State.Emotions, MotorStage.Lie, 0.05f, alice.Body.AgeDays,
                        day * 20f + s * dt, dt, night: false, 1.4f, 1, -0.35f, s % 24 == 0, false, tick, alice.Spec.BirthSeed);

                    if (s > 0)
                    {
                        arthurRange += System.Math.Abs(arthurInf.MotorCommand.LeftHipPitch - prevHipA);
                        aliceRange += System.Math.Abs(aliceInf.MotorCommand.LeftHipPitch - prevHipB);
                    }
                    prevHipA = arthurInf.MotorCommand.LeftHipPitch;
                    prevHipB = aliceInf.MotorCommand.LeftHipPitch;
                    tick++;
                }

                Assert.Greater(arthurRange, 40f, $"Arthur lost limb vitality on Day {day + 1}.");
                Assert.Greater(aliceRange, 40f, $"Alice lost limb vitality on Day {day + 1}.");
                Assert.GreaterOrEqual(arthurInf.PersistentCuriosity, 0.40f, $"Arthur lost curiosity on Day {day + 1}.");
                Assert.GreaterOrEqual(aliceInf.PersistentCuriosity, 0.40f, $"Alice lost curiosity on Day {day + 1}.");

                // Overnight sleep rest & consolidation must NOT award Crawl/Walk without physical proof.
                for (int n = 0; n < 40; n++)
                {
                    arthurInf.Step(arthur.Body, arthur.State.Emotions, MotorStage.Lie, 0.05f, arthur.Body.AgeDays,
                        day * 20f + 12f + n * 0.1f, 0.1f, night: true, 2.0f, 0, 0f, false, false, tick + n, arthur.Spec.BirthSeed);
                    aliceInf.Step(alice.Body, alice.State.Emotions, MotorStage.Lie, 0.05f, alice.Body.AgeDays,
                        day * 20f + 12f + n * 0.1f, 0.1f, night: true, 2.0f, 1, 0f, false, false, tick + n, alice.Spec.BirthSeed);
                }
                sim.ConsolidateNightLearning();
                Assert.AreEqual(MotorStage.Lie, sim.Skeleton.Walkers[FamilySeats.Son].Stage,
                    $"Day {day + 1} night sleep must not grant unpracticed motor stages.");
                Assert.AreEqual(MotorStage.Lie, arthurInf.Milestones.HighestDemonstratedStage());
            }
        }

        [Test]
        public void FunctionalMilestonesProgressStrictlyFromPhysicalOutcomesAndHeldActivityPersists()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 23);
            sim.EnableHouseholdLife();
            SimChild arthur = sim.Find("son");
            InfantState infant = sim.GetInfantState("son");

            void ApplyPhysicalSample(float ageDays, float rollDeg, float chestLiftM, bool quadContact,
                float crawlDistM, float goalProgM, int altCycles, float crawlSec, float peakSpd,
                bool balancedQuad, bool hasTraction, float headDeg, float handLiftM, bool independent = true)
            {
                if (infant.RecordFunctionalPhysicalOutcome(ageDays, rollDeg, chestLiftM, quadContact,
                    crawlDistM, goalProgM, altCycles, crawlSec, peakSpd, balancedQuad, hasTraction,
                    headDeg, handLiftM, stable: true, independent: independent, dayIndex: sim.DayIndex, out string unlocked))
                {
                    sim.RecordFunctionalMilestone("son", unlocked, "unit-physical-outcome");
                }
            }

            // Stepping without real physical roll/lift must not unlock milestones.
            for (int k = 0; k < 40; k++)
                ApplyPhysicalSample(arthur.Body.AgeDays, 8f, 0.005f, false, 0f, 0f, 0, 0f, 0f, false, false, 5f, 0.02f);
            Assert.IsFalse(infant.Milestones.RollToSide);
            Assert.AreEqual(MotorStage.Lie, sim.Skeleton.Walkers[FamilySeats.Son].Stage);

            // Real roll outcomes unlock RollToSide -> RollToProne -> Roll stage.
            for (int k = 0; k < 5; k++)
                ApplyPhysicalSample(0.6f, 58f, 0.01f, false, 0f, 0f, 0, 0f, 0f, false, false, 18f, 0.14f);
            Assert.IsTrue(infant.Milestones.RollToSide);
            Assert.IsTrue(infant.Milestones.ReachGrasp);

            for (int k = 0; k < 4; k++)
                ApplyPhysicalSample(0.6f, 118f, 0.02f, false, 0f, 0f, 0, 0f, 0f, false, false, 22f, 0.12f);
            Assert.IsTrue(infant.Milestones.RollToProne);
            Assert.GreaterOrEqual((int)sim.Skeleton.Walkers[FamilySeats.Son].Stage, (int)MotorStage.Roll);

            // Tummy-time chest lift -> QuadrupedSupport (must stay at Roll stage until actual crawling occurs!).
            infant.PostureMode = InfantPostureMode.ProneTummyTime;
            for (int k = 0; k < 5; k++)
                ApplyPhysicalSample(1.5f, 12f, 0.06f, true, 0.001f, 0f, 0, 0f, 0f, true, false, 20f, 0.08f);
            Assert.IsTrue(infant.Milestones.ProneArmProp);
            Assert.IsTrue(infant.Milestones.QuadrupedSupport);
            Assert.IsFalse(infant.Milestones.Crawling, "QuadrupedSupport alone must NOT grant Crawling.");
            Assert.AreEqual(MotorStage.Roll, infant.Milestones.HighestDemonstratedStage());
            Assert.AreEqual(MotorStage.Roll, sim.Skeleton.Walkers[FamilySeats.Son].Stage);

            // In-place fidgeting or zero goal progress / alternating cycles must NOT unlock Crawling.
            infant.PostureMode = InfantPostureMode.QuadrupedCrawl;
            for (int k = 0; k < 4; k++)
                ApplyPhysicalSample(1.8f, 14f, 0.07f, true, 0.02f, 0f, 0, 0.2f, 0.05f, true, true, 24f, 0.09f);
            Assert.IsFalse(infant.Milestones.Crawling, "Zero forward goal progress or alternating cycles must not unlock Crawling.");

            // Small genuine limb-driven crawling steps (>= 0.002 m) with alternating cycles & goal progress unlock Crawling!
            for (int k = 0; k < 6; k++)
                ApplyPhysicalSample(1.8f, 14f, 0.07f, true, 0.06f, 0.05f, 1, 0.4f, 0.15f, true, true, 24f, 0.09f);
            Assert.IsTrue(infant.Milestones.Crawling);
            Assert.GreaterOrEqual(infant.Milestones.TotalCrawlDistanceM, 0.30f);
            Assert.GreaterOrEqual(infant.Milestones.ForwardGoalProgressM, 0.20f);
            Assert.GreaterOrEqual(infant.Milestones.AlternatingLimbCycles, 3);
            Assert.AreEqual(MotorStage.Crawl, sim.Skeleton.Walkers[FamilySeats.Son].Stage);

            // Sleep consolidation & morning wake preserve previously acquired milestones cleanly.
            sim.ConsolidateNightLearning();
            sim.OnMorningWake();
            Assert.IsTrue(infant.Milestones.QuadrupedSupport);
            Assert.IsTrue(infant.Milestones.Crawling);
            Assert.AreEqual(MotorStage.Crawl, sim.Skeleton.Walkers[FamilySeats.Son].Stage);

            // While held, newborn must still turn head, move limbs, blink, and remain sensorially active.
            infant.BeingHeld = true;
            infant.HeldBySeat = FamilySeats.Mother;
            infant.CarePhase = CaregivingPhase.SoothingRocking;
            infant.SetSensoryAttention(0.52f, 0.15f, "Mother_voice", true);
            sim.RecordSensoryObservation("son", "Mother_voice", "voice", "attending while held", true);
            float heldHeadSweep = 0f;
            float heldArmSweep = 0f;
            float prevYaw = 0f, prevShoulder = 0f;
            for (int k = 0; k < 60; k++)
            {
                infant.Step(arthur.Body, arthur.State.Emotions, MotorStage.Crawl, 0.55f, 3.0f,
                    10f + k * 0.1f, 0.1f, night: false, 0.25f, FamilySeats.Mother, 0.52f, true, true, 500 + k, arthur.Spec.BirthSeed);
                if (k > 0)
                {
                    heldHeadSweep += System.Math.Abs(infant.MotorCommand.HeadYaw - prevYaw);
                    heldArmSweep += System.Math.Abs(infant.MotorCommand.LeftShoulderPitch - prevShoulder);
                }
                prevYaw = infant.MotorCommand.HeadYaw;
                prevShoulder = infant.MotorCommand.LeftShoulderPitch;
            }
            Assert.Greater(heldHeadSweep, 10f, "Held infant must keep moving/orienting rather than freezing.");
            Assert.Greater(heldArmSweep, 15f, "Held infant arms must remain naturally active.");
            Assert.GreaterOrEqual(infant.Milestones.SensoryObservations, 1);
        }

        [Test]
        public void CheckpointJsonPreservesInfantMilestonesPoseAndPosture()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 31);
            sim.EnableHouseholdLife();
            InfantState infant = sim.GetInfantState("daughter");
            infant.PostureMode = InfantPostureMode.QuadrupedCrawl;
            for (int k = 0; k < 6; k++)
            {
                if (infant.RecordFunctionalPhysicalOutcome(1.8f, 118f, 0.06f, true, 0.06f, 0.05f, 1, 0.4f, 0.16f, true, true, 20f, 0.14f, true, true, 0, out string m))
                    sim.RecordFunctionalMilestone("daughter", m, "checkpoint-test");
            }
            infant.LastPhysicalPosX = 0.62f;
            infant.LastPhysicalPosZ = 1.58f;
            infant.LastPhysicalYawDeg = 42f;
            infant.HasSavedPhysicalPose = true;

            byte[] saved = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(saved);
            InfantState restoredInf = restored.GetInfantState("daughter");

            Assert.IsNotNull(restoredInf);
            Assert.IsTrue(restoredInf.Milestones.RollToProne);
            Assert.IsTrue(restoredInf.Milestones.ProneArmProp);
            Assert.IsTrue(restoredInf.Milestones.QuadrupedSupport);
            Assert.IsTrue(restoredInf.Milestones.Crawling);
            Assert.GreaterOrEqual(restoredInf.Milestones.TotalCrawlDistanceM, 0.30f);
            Assert.GreaterOrEqual(restoredInf.Milestones.ForwardGoalProgressM, 0.20f);
            Assert.GreaterOrEqual(restoredInf.Milestones.AlternatingLimbCycles, 3);
            Assert.AreEqual(InfantPostureMode.QuadrupedCrawl, restoredInf.PostureMode);
            Assert.IsTrue(restoredInf.HasSavedPhysicalPose);
            Assert.AreEqual(0.62f, restoredInf.LastPhysicalPosX, 1e-3f);
            Assert.AreEqual(1.58f, restoredInf.LastPhysicalPosZ, 1e-3f);
            Assert.AreEqual(42f, restoredInf.LastPhysicalYawDeg, 1e-2f);
        }

        [Test]
        public void FullArticulatedPhysicalAndMentorSnapshotsRoundTripThroughWorldCheckpoint()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7);
            sim.EnableHouseholdLife();
            InfantState son = sim.GetInfantState("son");
            var snap = new InfantPhysicalSnapshot
            {
                Valid = true,
                AppliedScale = 0.34f,
                RootPosX = -0.31f, RootPosY = 0.12f, RootPosZ = 1.48f,
                RootRotX = 0.1f, RootRotY = 0.2f, RootRotZ = 0.3f, RootRotW = 0.927f,
                RootLinVelX = 0.02f, RootLinVelY = -0.01f, RootLinVelZ = 0.04f,
                BoneCount = InfantPhysicalSnapshot.ExpectedBoneCount,
                BoneRelRot = new float[InfantPhysicalSnapshot.ExpectedBoneCount * 4],
                BoneSmooth = new float[InfantPhysicalSnapshot.ExpectedBoneCount * 3],
                BoneLinVel = new float[InfantPhysicalSnapshot.ExpectedBoneCount * 3],
                BoneAngVel = new float[InfantPhysicalSnapshot.ExpectedBoneCount * 3],
                HeldByCaregiver = true,
                HeadSupported = true,
                Sleeping = false,
                HeldBySeat = 1,
                CareSupportWeight = 0.92f,
                GraspedObjectId = "Block A"
            };
            for (int b = 0; b < InfantPhysicalSnapshot.ExpectedBoneCount; b++)
            {
                snap.BoneRelRot[b * 4 + 3] = 1f;
                snap.BoneSmooth[b * 3 + 0] = -15f + b;
                snap.BoneLinVel[b * 3 + 1] = 0.03f * b;
            }
            son.PhysicalSnapshot = snap;
            son.BeingHeld = true;
            son.HeldBySeat = 1;
            son.HeadSupported = true;
            son.CarePhase = CaregivingPhase.HoldingCradling;

            sim.MentorSnapshots[0] = new MentorPhysicalSnapshot
            {
                Valid = true,
                PosX = -2.08f, PosY = 0.30f, PosZ = -0.78f,
                YawDeg = 0f,
                BedPhase = 4,
                SleepReclineWeight = 1f,
                SeatedWeight = 0f,
                Seated = false,
                Sleeping = true,
                SeatItem = 8
            };

            byte[] bytes = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(bytes);
            InfantState rSon = restored.GetInfantState("son");

            Assert.IsNotNull(rSon.PhysicalSnapshot);
            Assert.IsTrue(rSon.PhysicalSnapshot.Valid);
            Assert.AreEqual(0.34f, rSon.PhysicalSnapshot.AppliedScale, 1e-4f);
            Assert.AreEqual(-0.31f, rSon.PhysicalSnapshot.RootPosX, 1e-4f);
            Assert.AreEqual(0.12f, rSon.PhysicalSnapshot.RootPosY, 1e-4f);
            Assert.AreEqual(1.48f, rSon.PhysicalSnapshot.RootPosZ, 1e-4f);
            Assert.IsTrue(rSon.PhysicalSnapshot.HeldByCaregiver);
            Assert.IsTrue(rSon.PhysicalSnapshot.HeadSupported);
            Assert.AreEqual(1, rSon.PhysicalSnapshot.HeldBySeat);
            Assert.AreEqual(0.92f, rSon.PhysicalSnapshot.CareSupportWeight, 1e-4f);
            Assert.AreEqual("Block A", rSon.PhysicalSnapshot.GraspedObjectId);
            Assert.AreEqual(-10f, rSon.PhysicalSnapshot.BoneSmooth[5 * 3 + 0], 1e-3f);
            Assert.AreEqual(CaregivingPhase.HoldingCradling, rSon.CarePhase);

            Assert.IsTrue(restored.MentorSnapshots[0].Valid);
            Assert.AreEqual(4, restored.MentorSnapshots[0].BedPhase);
            Assert.AreEqual(1f, restored.MentorSnapshots[0].SleepReclineWeight, 1e-4f);
            Assert.IsTrue(restored.MentorSnapshots[0].Sleeping);
            Assert.AreEqual(-0.78f, restored.MentorSnapshots[0].PosZ, 1e-4f);
        }
    }
}
