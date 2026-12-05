using System.Linq;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdLifeTests
    {
        [Test]
        public void ManipulationRequiresMeasuredGripLiftReleaseAndImpact()
        {
            var trial = new DreamMachine.Body.HouseholdManipulation(DreamMachine.Body.ManipulationIntent.Throw);
            Assert.IsTrue(trial.CloseHand);
            trial.Advance(.2f, false, .4f, .4f, 3f, false, false, false, false, false);
            Assert.That(trial.Phase, Is.EqualTo(DreamMachine.Body.ManipulationPhase.Reach));
            trial.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
            trial.Advance(.3f, true, .08f, 0f, 0f, false, false, false, false, false);
            trial.Advance(.25f, true, .08f, 0f, .9f, false, false, false, false, false);
            Assert.IsTrue(trial.Released);
            Assert.IsFalse(trial.CloseHand);
            trial.Advance(.2f, false, 0f, 0f, 0f, false, true, false, false, false);
            Assert.IsFalse(trial.Completed);
            trial.Advance(.2f, false, 0f, 0f, 0f, true, false, false, false, false);
            Assert.That(trial.Outcome, Is.EqualTo(DreamMachine.Body.ManipulationOutcome.Thrown));

            var failure = new DreamMachine.Body.HouseholdManipulation(DreamMachine.Body.ManipulationIntent.Stack);
            failure.Advance(2.3f, false, 0f, 0f, 0f, true, false, true, false, true);
            Assert.That(failure.Outcome, Is.EqualTo(DreamMachine.Body.ManipulationOutcome.Miss));
        }

        static WorldSimulation Create()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 37);
            Assert.That(world.EnableHouseholdLife(), Is.True);
            return world;
        }

        [Test]
        public void LivingBoatLocationComesFromPhysicalContainmentAndLidPose()
        {
            var world = Create();
            var item = world.Home.ReadItem(HouseholdLife.FirstSearchBox + 2);
            var pos = new System.Numerics.Vector3(item.X, .052f, item.Z);
            var rotation = System.Numerics.Quaternion.Identity;
            world.Home.ObservePhysicalBody(HouseholdBody.RedBoat,
                new HouseholdBodyState(pos, rotation, default, default, true, false));
            world.Home.ObservePhysicalBody(HouseholdBody.TrunkLid,
                new HouseholdBodyState(pos, rotation, default, default, true, false));
            Assert.That(world.Home.ReadSearchBox(2), Is.EqualTo((false, 0)));
            var open = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, -1.4f);
            world.Home.ObservePhysicalBody(HouseholdBody.TrunkLid,
                new HouseholdBodyState(pos, open, default, default, true, false));
            Assert.That(world.Home.ReadSearchBox(2), Is.EqualTo((true, HouseholdLife.TargetToy)));
            world.RunTicks(1900);
            Assert.That(world.Home.ReadPhysicalBody(HouseholdBody.RedBoat, out var body), Is.True);
            Assert.That(body.Position, Is.EqualTo(pos));
            Assert.That(world.Home.SpatialEnvironmentChangeTick, Is.EqualTo(-1));
        }

        [Test]
        public void CurrentPhysicalBodyPoseAndMomentumRoundTripWithoutReferenceMotion()
        {
            var world = Create();
            var position = new System.Numerics.Vector3(2.8f, .6f, 1.7f);
            var rotation = System.Numerics.Quaternion.CreateFromYawPitchRoll(.4f, -.3f, .2f);
            var velocity = new System.Numerics.Vector3(.6f, -.3f, .1f);
            var angular = new System.Numerics.Vector3(.4f, .8f, -.2f);
            world.Home.ObservePhysicalBody(HouseholdBody.Ball,
                new HouseholdBodyState(position, rotation, velocity, angular, false, false));
            world.Home.ObservePhysicalBody(HouseholdBody.BlockB,
                new HouseholdBodyState(position, rotation, default, default, true, true));
            byte[] checkpoint = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            Assert.That(restored.CaptureCheckpoint(), Is.EqualTo(checkpoint));
            restored.RunTicks(1500);
            Assert.That(restored.Home.ReadPhysicalBody(HouseholdBody.Ball, out var ball), Is.True);
            Assert.That(ball.Position, Is.EqualTo(position));
            Assert.That(ball.Rotation, Is.EqualTo(rotation));
            Assert.That(ball.Velocity, Is.EqualTo(velocity));
            Assert.That(ball.AngularVelocity, Is.EqualTo(angular));
            Assert.That(restored.Home.ReadPhysicalBody(HouseholdBody.BlockB, out var block), Is.True);
            Assert.That(block.Sleeping && block.Escaped, Is.True);
            Assert.That(restored.Home.ReadItem(HouseholdLife.BallItem).X, Is.EqualTo(position.X));
            Assert.That(restored.Home.ReadBallPose().Y, Is.EqualTo(position.Y));
        }

        [Test]
        public void MultidayHouseholdChangesObjectsAndRecordsDistinctExperience()
        {
            var world = Create();
            world.RunTicks(4200);
            Assert.That(world.DayIndex, Is.GreaterThanOrEqualTo(4));
            var events = Enumerable.Range(0, world.Home.ExperienceCount).Select(world.Home.Experience).ToArray();
            foreach (var activity in new[] { HomeActivity.Inspect, HomeActivity.Roll, HomeActivity.Stack, HomeActivity.Open })
                Assert.That(events.Any(e => e.Activity == activity && e.Evidence != HomeEvidence.Failed), Is.True, activity.ToString());
            Assert.That(world.Home.ReadItem(1).Revision, Is.Positive);
            Assert.That(world.Home.ReadItem(2).Revision, Is.Positive);
            Assert.That(world.Home.ReadItem(3).Revision, Is.Positive);
            Assert.That(events.Any(e => e.Evidence == HomeEvidence.Imitation), Is.True, "Imitation needs an actual prior observation");
            Assert.That(events.Any(e => e.Evidence == HomeEvidence.Replay), Is.True);
            for (int i = 0; i < events.Length; i++)
            {
                var e = events[i];
                if (e.Evidence == HomeEvidence.Witnessed) Assert.That(events[e.Source].Evidence, Is.EqualTo(HomeEvidence.Demonstration));
                if (e.Evidence == HomeEvidence.Imitation) Assert.That(events[e.Source].Evidence, Is.EqualTo(HomeEvidence.Witnessed));
                if (e.Evidence == HomeEvidence.Replay) { Assert.That(e.Changed, Is.False); Assert.That(events[e.Source].Actor, Is.EqualTo(e.Actor)); }
            }
        }

        [Test]
        public void ObserverReadsAndSaveRestoreAreDeterministicAcrossActivityBoundaries()
        {
            var control = Create();
            control.RunTicks(1733);
            byte[] original = control.CaptureCheckpoint();
            var observed = WorldSimulation.RestoreCheckpoint(original);
            Assert.That(observed.CaptureCheckpoint(), Is.EqualTo(original));
            for (int i = 0; i < 600; i++)
            {
                observed.Tick();
                foreach (string id in new[] { "father", "mother", "son", "daughter" }) observed.Home.ReadPerson(observed.Home.FindPerson(id));
                observed.Home.ReadItem(i % HouseholdLife.ItemCount);
            }
            control.RunTicks(600);
            Assert.That(observed.CaptureCheckpoint(), Is.EqualTo(control.CaptureCheckpoint()));
        }

        [Test]
        public void LegacySaveCanEnableLivingWithoutResettingLearners()
        {
            var original = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 18);
            original.RunTicks(500);
            var restored = WorldSimulation.RestoreCheckpoint(original.CaptureCheckpoint());
            var child = restored.Find("son");
            string data = child.State.ToJson();
            Assert.That(restored.Home, Is.Null);
            Assert.That(restored.EnableHouseholdLife(), Is.True);
            Assert.That(restored.Find("son"), Is.SameAs(child));
            Assert.That(child.State.ToJson(), Is.EqualTo(data));
            Assert.That(child.X, Is.EqualTo(original.Find("son").X));
        }

        [Test]
        public void ManipulationSlipAdaptsGripPressureAndSuccessBuildsMotorPrecision()
        {
            var world = Create();
            var child = world.Find("son");
            var infant = world.GetInfantState("son");
            float initialPrecision = infant.MotorPrecision;
            float initialProgress = infant.Milestones.ReachGraspProgress;
            int initialCount = child.State.Library.Count;
            int initialAppendices = child.State.Library.AppendixCount;

            for (int k = 0; k < 6; k++)
            {
                var slip = new DreamMachine.Body.HouseholdManipulation(DreamMachine.Body.ManipulationIntent.Drop);
                slip.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                slip.Advance(.02f, false, 0f, 0f, 0f, false, false, false, false, false);
                Assert.That(slip.Outcome, Is.EqualTo(DreamMachine.Body.ManipulationOutcome.Slipped));
                world.RecordHouseholdManipulation("son", HouseholdBody.BlockA, slip, 2);
                Assert.That(infant.MotorPrecision, Is.EqualTo(initialPrecision));
            }

            Assert.That(world.ReadGripAdaptation("son", HouseholdBody.BlockA), Is.EqualTo(.24f).Within(.001f));
            Assert.That(child.State.Library.Count, Is.EqualTo(initialCount + 2));
            Assert.That(child.State.Library.AppendixCount, Is.EqualTo(initialAppendices + 12));

            for (int k = 0; k < 6; k++)
            {
                var controlledDrop = new DreamMachine.Body.HouseholdManipulation(
                    DreamMachine.Body.ManipulationIntent.Drop, DreamMachine.Body.ManipulationInitiation.ControlledMotor);
                controlledDrop.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                controlledDrop.Advance(.09f, true, .04f, 0f, .05f, false, false, false, false, false);
                controlledDrop.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                Assert.That(controlledDrop.Outcome, Is.EqualTo(DreamMachine.Body.ManipulationOutcome.Dropped));
                world.RecordHouseholdManipulation("son", HouseholdBody.BlockA, controlledDrop, 3);
            }

            Assert.That(infant.MotorPrecision, Is.EqualTo(System.Math.Min(1f, initialPrecision + .09f)).Within(.0001f));
            Assert.That(infant.Milestones.ReachGraspProgress, Is.EqualTo(initialProgress).Within(.0001f));
            Assert.IsFalse(infant.Milestones.ReachGrasp);
            Assert.That(child.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockA}")?.Source, Is.EqualTo("controlled-motor-execution"));

            for (int k = 0; k < 6; k++)
            {
                var drop = new DreamMachine.Body.HouseholdManipulation(
                    DreamMachine.Body.ManipulationIntent.Drop, DreamMachine.Body.ManipulationInitiation.IndependentLearner);
                drop.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                drop.Advance(.09f, true, .04f, 0f, .05f, false, false, false, false, false);
                drop.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                Assert.That(drop.Outcome, Is.EqualTo(DreamMachine.Body.ManipulationOutcome.Dropped));
                world.RecordHouseholdManipulation("son", HouseholdBody.BlockA, drop, 3);
            }

            Assert.That(infant.MotorPrecision, Is.EqualTo(System.Math.Min(1f, initialPrecision + .18f)).Within(.0001f));
            Assert.That(infant.Milestones.ReachGraspProgress, Is.EqualTo(System.Math.Min(1f, initialProgress + .90f)).Within(.0001f));
            Assert.IsTrue(infant.Milestones.ReachGrasp);
            Assert.That(infant.Milestones.ReachGraspDay, Is.EqualTo(world.DayIndex + 1));
            Assert.That(child.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockA}")?.Source, Is.EqualTo("independent-learner-manipulation"));
            Assert.That(child.State.Library.Count, Is.EqualTo(initialCount + 2));
            Assert.That(child.State.Library.AppendixCount, Is.EqualTo(initialAppendices + 24));
        }

        [Test]
        public void HouseholdCheckpointV12RoundTripsAll17PhysicalBodies()
        {
            var world = Create();
            Assert.That((int)HouseholdBody.PushWalker, Is.EqualTo(17));
            Assert.That((int)HouseholdBody.Count, Is.EqualTo(18));
            var expected = new HouseholdBodyState[(int)HouseholdBody.Count];
            for (int i = 0; i < (int)HouseholdBody.Count; i++)
            {
                var pos = new System.Numerics.Vector3(-.4f + i * .12f, .08f + (i % 4) * .05f, 1.1f + (i % 3) * .25f);
                var rot = System.Numerics.Quaternion.Normalize(
                    System.Numerics.Quaternion.CreateFromYawPitchRoll(.15f * i, -.08f * i, .05f * i));
                var vel = new System.Numerics.Vector3(.03f * (i - 5), -.01f * (i % 3), .02f * (i % 4));
                var ang = new System.Numerics.Vector3(.1f * i, -.05f * i, .04f * i);
                var state = new HouseholdBodyState(pos, rot, vel, ang, sleeping: i % 2 == 0, escaped: i == 15);
                expected[i] = state;
                world.Home.ObservePhysicalBody((HouseholdBody)i, state);
            }

            byte[] checkpoint = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            for (int i = 0; i < (int)HouseholdBody.Count; i++)
            {
                Assert.That(restored.Home.ReadPhysicalBody((HouseholdBody)i, out var actual), Is.True);
                Assert.That(actual.Position.X, Is.EqualTo(expected[i].Position.X).Within(1e-5f));
                Assert.That(actual.Position.Y, Is.EqualTo(expected[i].Position.Y).Within(1e-5f));
                Assert.That(actual.Position.Z, Is.EqualTo(expected[i].Position.Z).Within(1e-5f));
                Assert.That(actual.Rotation.X, Is.EqualTo(expected[i].Rotation.X).Within(1e-5f));
                Assert.That(actual.Rotation.Y, Is.EqualTo(expected[i].Rotation.Y).Within(1e-5f));
                Assert.That(actual.Rotation.Z, Is.EqualTo(expected[i].Rotation.Z).Within(1e-5f));
                Assert.That(actual.Rotation.W, Is.EqualTo(expected[i].Rotation.W).Within(1e-5f));
                Assert.That(actual.Velocity.X, Is.EqualTo(expected[i].Velocity.X).Within(1e-5f));
                Assert.That(actual.Velocity.Y, Is.EqualTo(expected[i].Velocity.Y).Within(1e-5f));
                Assert.That(actual.Velocity.Z, Is.EqualTo(expected[i].Velocity.Z).Within(1e-5f));
                Assert.That(actual.AngularVelocity.X, Is.EqualTo(expected[i].AngularVelocity.X).Within(1e-5f));
                Assert.That(actual.AngularVelocity.Y, Is.EqualTo(expected[i].AngularVelocity.Y).Within(1e-5f));
                Assert.That(actual.AngularVelocity.Z, Is.EqualTo(expected[i].AngularVelocity.Z).Within(1e-5f));
                Assert.That(actual.Sleeping, Is.EqualTo(expected[i].Sleeping));
                Assert.That(actual.Escaped, Is.EqualTo(expected[i].Escaped));
            }
            Assert.That(restored.CaptureCheckpoint(), Is.EqualTo(checkpoint));
        }
    }
}
