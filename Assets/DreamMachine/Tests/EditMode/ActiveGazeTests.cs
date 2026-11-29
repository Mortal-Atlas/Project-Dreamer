using System.IO;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ActiveGazeTests
    {
        static AuditoryCue Hear(int tick)
        {
            return ImpactHearing.Hear(new SurfaceImpact(tick, 2, new Vector3(.3f, 0f, .9f),
                Vector3.UnitY, .10f, 1.9f, ImpactSurface.Floor, ImpactMaterial.Wood), Vector3.UnitY, -9f, 303, 1f).Value;
        }

        [Test]
        public void PhysicalFeedbackCorrectsAndRequiresTwoConsecutiveSightings()
        {
            var gaze = new ActiveGaze(Hear(1), -9f, 8f, true);
            Assert.That(gaze.RequestedYaw, Is.EqualTo(gaze.BearingTarget));
            gaze.Observe(11f, 10f);
            Assert.That(gaze.RequestedYaw, Is.EqualTo(21f));
            Assert.That(gaze.Corrections, Is.EqualTo(1));
            gaze.Observe(21f, 2f);
            gaze.Observe(21f, null);
            gaze.Observe(21f, 2f);
            Assert.That(gaze.Confirmed, Is.False);
            gaze.Observe(21f, 2f);
            Assert.That(gaze.Confirmed, Is.True);
        }

        [Test]
        public void ASettledMissAdvancesOneOfThreeBoundedCandidates()
        {
            var gaze = new ActiveGaze(Hear(1), -9f, 18f, true);
            for (int i = 0; i < 5; i++) gaze.Observe(-9f, null);
            Assert.That(gaze.Candidate, Is.Zero);
            for (int i = 0; i < 9; i++) gaze.Observe(gaze.RequestedYaw, null);
            Assert.That(gaze.Candidate, Is.EqualTo(2));
            Assert.That(gaze.RequestedYaw, Is.InRange(-32f, 32f));
            Assert.That(gaze.Exhausted, Is.True);
        }

        [Test]
        public void AFirsthandResultSurvivesRestoreAndChangesSearchWidthWithIdentityPreserved()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.That(world.EnableHouseholdLife(), Is.True);
            Assert.That(world.Home.BeginActiveLook(2), Is.True);
            Assert.Throws<InvalidDataException>(() => world.CaptureCheckpoint());
            Assert.That(world.EnterPhysicalPractice(), Is.False);
            world.Tick();
            world.Home.PlanActiveLook(Hear(world.TickCount), -9f, true, ImpactMemory.Retained);
            world.Home.CompleteActiveLook(ImpactConfirmation.Seen, "test observation");
            byte[] saved = world.CaptureCheckpoint();
            float Measure(ImpactMemory policy)
            {
                var resumed = WorldSimulation.RestoreCheckpoint(saved);
                string id = resumed.Home.PersonId(2);
                Assert.That(resumed.Population.Find(id).BirthSeed, Is.EqualTo(world.Population.Find(id).BirthSeed));
                Assert.That(resumed.Find(id).State.Library.GetOrNull("active:h14:result:1").Statement, Is.EqualTo("dull:seen"));
                Assert.That(resumed.Home.BeginActiveLook(2), Is.True);
                resumed.Tick();
                return resumed.Home.PlanActiveLook(Hear(resumed.TickCount), -9f, true, policy).SearchHalfWidth;
            }
            Assert.That(Measure(ImpactMemory.Retained), Is.LessThan(Measure(ImpactMemory.Masked)));
            Assert.That(Measure(ImpactMemory.Unified), Is.EqualTo(Measure(ImpactMemory.Retained)));
        }
    }
}
