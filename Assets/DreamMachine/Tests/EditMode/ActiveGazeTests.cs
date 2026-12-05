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

        [Test]
        public void IntegratedImpactLookRetainsConfirmedEvidenceAndIgnoresObscuredOutcomes()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.IsTrue(world.EnableHouseholdLife());

            float initial = Observe(world, ImpactConfirmation.Seen);
            Observe(world, ImpactConfirmation.Seen);
            Observe(world, ImpactConfirmation.Unavailable);
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            float later = Observe(restored, ImpactConfirmation.Miss);
            Assert.Less(later, initial);
            var memory = restored.Find("son").State.Library
                .GetOrNull("inquiry:impact-dull:look:inquiry-firsthand-outcome");
            Assert.AreEqual(3, memory.Appendices.Count);
            Assert.AreEqual("effect", memory.Appendices[0].NewStatement);
            Assert.AreEqual("no effect", memory.Appendices[2].NewStatement);
            StringAssert.Contains("result:4", memory.Appendices[2].Evidence);
            Assert.IsNull(restored.Find("daughter").State.Library.GetOrNull(memory.Id));

            static float Observe(WorldSimulation world, ImpactConfirmation outcome)
            {
                Assert.IsTrue(world.Home.BeginActiveLook(2));
                world.Tick();
                var plan = world.Home.PlanActiveLook(Hear(world.TickCount), -9f, true, ImpactMemory.Integrated);
                world.Home.CompleteActiveLook(outcome, "Controlled visual fixture.");
                return plan.SearchHalfWidth;
            }
        }

        [Test]
        public void AStaticHeadHoldsItsYawAndACorrectiveTurnStaysInsideTheLimit()
        {
            var gaze = new ActiveGaze(Hear(1), -9f, 8f, false);
            Assert.That(gaze.RequestedYaw, Is.EqualTo(-9f));
            Assert.That(gaze.BearingTarget, Is.Not.EqualTo(gaze.RequestedYaw));
            gaze.Observe(-9f, 12f);
            gaze.Observe(-9f, 12f);
            Assert.That(gaze.Confirmed, Is.True);
            Assert.That(gaze.Corrections, Is.Zero);
            Assert.That(gaze.RequestedYaw, Is.EqualTo(-9f));
            Assert.That(gaze.Candidate, Is.Zero);

            var missed = new ActiveGaze(Hear(1), -9f, 8f, false);
            for (int i = 0; i < 20; i++) missed.Observe(missed.RequestedYaw, null);
            Assert.That(missed.Exhausted, Is.False);
            Assert.That(missed.Candidate, Is.Zero);
            Assert.That(missed.RequestedYaw, Is.EqualTo(-9f));

            var active = new ActiveGaze(Hear(1), 0f, 8f, true);
            active.Observe(20f, 30f);
            Assert.That(active.RequestedYaw, Is.EqualTo(ActiveGaze.YawLimit));
            Assert.That(active.Corrections, Is.EqualTo(1));
        }

        [Test]
        public void SilenceAndNearZeroTransmissionRemoveACueTheOpenPathStillHears()
        {
            var head = Vector3.UnitY;
            var wood = new SurfaceImpact(4, 1, new Vector3(.3f, 0f, .9f), head, .04f, .4f,
                ImpactSurface.Floor, ImpactMaterial.Wood);
            var reference = new SurfaceImpact(4, 1, new Vector3(.3f, 0f, .9f), head, .04f, .4f,
                ImpactSurface.Floor, ImpactMaterial.Reference);
            Assert.That(wood.Strength, Is.LessThan(reference.Strength));
            Assert.That(wood.DecaySeconds, Is.EqualTo(.026f));
            Assert.That(reference.DecaySeconds, Is.EqualTo(.035f));
            Assert.That(ImpactHearing.Hear(wood, head, -9f, 303, 0f), Is.Null);
            Assert.That(ImpactHearing.Hear(wood, head, -9f, 303, .001f), Is.Null);
            var heard = ImpactHearing.Hear(wood, head, -9f, 303, 1f).Value;
            var ball = ImpactHearing.Hear(reference, head, -9f, 303, 1f).Value;
            Assert.That(heard.Bright, Is.False);
            Assert.That(ball.Bright, Is.False);
            Assert.That(heard.Level, Is.LessThan(ball.Level));
            Assert.That(heard.Duration, Is.EqualTo(wood.DecaySeconds));

            var shelf = new SurfaceImpact(4, 1, new Vector3(.3f, 0f, .9f), head, .04f, .4f,
                ImpactSurface.Shelf, ImpactMaterial.Reference);
            var bright = ImpactHearing.Hear(shelf, head, -9f, 303, 1f).Value;
            Assert.That(shelf.DecaySeconds, Is.EqualTo(.065f));
            Assert.That(bright.Bright, Is.True);
            var personal = ImpactHearing.Hear(wood, head, -9f, 404, 1f).Value;
            Assert.That(personal.Level, Is.Not.EqualTo(heard.Level));
        }

        [Test]
        public void ALookAppendsSeparateRecordsAndDoesNotCopyThemToTheOtherLearner()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.That(world.EnableHouseholdLife(), Is.True);
            Assert.That(world.Home.BeginActiveLook(2), Is.True);
            Assert.That(world.Home.BeginActiveLook(3), Is.False);
            Assert.That(world.Home.StartBallTransfer(2, HouseholdGripPolicy.Fixed), Is.False);
            world.Tick();
            world.Home.PlanActiveLook(Hear(world.TickCount), -9f, true, ImpactMemory.Retained);
            var son = world.Find("son").State.Library;
            Assert.That(son.GetOrNull("active:h14:heard:1").Statement, Is.EqualTo("Heard an impact"));
            Assert.That(son.GetOrNull("active:h14:heard:1").Source, Is.EqualTo("firsthand-h14-auditory"));
            Assert.That(son.GetOrNull("active:h14:plan:1").Appendices[0].Evidence, Does.Contain("forecast 0.50"));
            world.Home.CompleteActiveLook(ImpactConfirmation.Seen, "wood in view");
            world.Home.CompleteActiveLook(ImpactConfirmation.Miss, "must not replace the first result");
            Assert.That(son.GetOrNull("active:h14:result:1").Statement, Is.EqualTo("dull:seen"));
            Assert.That(son.GetOrNull("active:h14:result:1").Appendices[0].Evidence, Does.Contain("wood in view"));
            Assert.That(son.GetOrNull("active:h14:result:1").Appendices[0].Evidence, Does.Not.Contain("must not replace"));
            Assert.That(son.GetOrNull("active:h14:heard:1").Statement, Is.EqualTo("Heard an impact"));
            Assert.That(world.Find("daughter").State.Library.GetOrNull("active:h14:result:1"), Is.Null);

            byte[] saved = world.CaptureCheckpoint();
            var resumed = WorldSimulation.RestoreCheckpoint(saved);
            Assert.That(resumed.Home.BeginActiveLook(3), Is.True);
            resumed.Tick();
            float daughter = resumed.Home.PlanActiveLook(Hear(resumed.TickCount), -9f, true, ImpactMemory.Retained).SearchHalfWidth;
            Assert.That(resumed.Find("son").State.Library.GetOrNull("active:h14:result:1").Statement, Is.EqualTo("dull:seen"));
            Assert.That(resumed.Find("son").State.Library.GetOrNull("active:h14:heard:2"), Is.Null);
            Assert.That(resumed.Find("daughter").State.Library.GetOrNull("active:h14:result:1"), Is.Null);
            Assert.That(resumed.Find("daughter").State.Library.GetOrNull("active:h14:heard:1").Source, Is.EqualTo("firsthand-h14-auditory"));
            Assert.That(resumed.Find("daughter").State.Library.GetOrNull("active:h14:plan:1").Appendices[0].Evidence, Does.Contain("forecast 0.50"));

            var masked = WorldSimulation.RestoreCheckpoint(saved);
            Assert.That(masked.Home.BeginActiveLook(2), Is.True);
            masked.Tick();
            float sonMasked = masked.Home.PlanActiveLook(Hear(masked.TickCount), -9f, true, ImpactMemory.Masked).SearchHalfWidth;
            Assert.That(daughter, Is.EqualTo(sonMasked));
            Assert.That(masked.Find("son").State.Library.GetOrNull("active:h14:plan:2").Appendices[0].Evidence, Does.Contain("forecast 0.50"));
        }
    }
}
