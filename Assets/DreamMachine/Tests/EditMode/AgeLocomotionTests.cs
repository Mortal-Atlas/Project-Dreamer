using DreamMachine.Body;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class AgeLocomotionTests
    {
        [Test]
        public void AgeSelectsCrawlCruiseThenWalk()
        {
            Assert.AreEqual(AgeGait.Crawl, AgeLocomotion.Select(0f));
            Assert.AreEqual(AgeGait.Crawl, AgeLocomotion.Select(0.19f));
            Assert.AreEqual(AgeGait.Cruise, AgeLocomotion.Select(0.2f));
            Assert.AreEqual(AgeGait.Cruise, AgeLocomotion.Select(0.9f));
            Assert.AreEqual(AgeGait.Walk, AgeLocomotion.Select(1f));
            Assert.AreEqual(AgeGait.Walk, AgeLocomotion.Select(1363f));
            Assert.Less(AgeLocomotion.Speed(AgeGait.Crawl), AgeLocomotion.Speed(AgeGait.Cruise));
            Assert.Less(AgeLocomotion.Speed(AgeGait.Cruise), AgeLocomotion.Speed(AgeGait.Walk));
        }

        [Test]
        public void ComponentsAreAddedAndTheTickDrivesTheGait()
        {
            var infant = new FamilyWalker();
            Assert.IsFalse(infant.GaitDriver);
            infant.AddLocomotionComponents();
            Assert.IsTrue(infant.GaitDriver && infant.BreathDriver && infant.LookDriver);
            Assert.IsTrue(infant.SpringHair && infant.SpringCloth);

            infant.Step(0f, 1f, 0.4f, true, 1f, 0.2f);
            Assert.IsTrue(infant.Driven);
            Assert.AreEqual(MotorStage.Lie, infant.Pose.Stage);
            Assert.AreEqual(infant.ShownStage, infant.Pose.Stage);
            Assert.AreEqual(0f, infant.Distance);
            Assert.IsFalse(infant.Pose.Traveling);
            Assert.IsFalse(infant.Pose.Scripted);
            Assert.AreNotEqual(infant.Pose.LeftHip, infant.Pose.RightHip);
            Assert.AreNotEqual(0f, infant.Pose.Breath);
            Assert.AreNotEqual(0f, infant.Pose.HeadYaw);
            Assert.Less(infant.Pose.HeightScale, 0.36f);

            var toddler = new FamilyWalker();
            toddler.ScriptedFallback = true;
            toddler.AddLocomotionComponents();
            toddler.Step(0.5f, 1f, 0.4f, true, 1f, 0f);
            Assert.IsTrue(toddler.Pose.Scripted);
            Assert.Greater(System.Math.Abs(toddler.Pose.Yaw), 0.05f);

            var child = new FamilyWalker();
            child.ScriptedFallback = true;
            child.AddLocomotionComponents();
            float held = child.Distance;
            child.Step(1363f, 1f, 1f, false, 0f, 1f);
            Assert.AreEqual(AgeGait.Walk, child.Pose.Gait);
            Assert.AreEqual(held, child.Distance);
            Assert.IsFalse(child.Pose.Traveling);
            child.Step(1363f, 1f, 1f, true, 0f, 1f);
            Assert.Greater(child.Distance, held);
            Assert.IsTrue(child.Pose.Traveling);
            Assert.AreNotEqual(child.Pose.LeftShoulder, 0f);
        }
    }
}
