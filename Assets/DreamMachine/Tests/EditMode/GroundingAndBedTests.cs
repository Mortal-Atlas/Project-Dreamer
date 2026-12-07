using DreamMachine.Body;
using DreamMachine.Elements;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class GroundingAndBedTests
    {
        [Test]
        public void SpeedIsStrideTimesCadenceAndStanceFeetStayPlanted()
        {
            Assert.AreEqual(AgeLocomotion.Stride(AgeGait.Walk) * AgeLocomotion.Cadence(AgeGait.Walk), AgeLocomotion.Speed(AgeGait.Walk), 1e-5f);
            Assert.Less(AgeLocomotion.Speed(AgeGait.Crawl), AgeLocomotion.Speed(AgeGait.Cruise));
            var walker = new FamilyWalker();
            walker.ScriptedFallback = true;
            walker.AddLocomotionComponents();
            walker.Step(5f, 1f, 0.2f, true, 0f, 1f);
            Assert.AreEqual(AgeLocomotion.Speed(AgeGait.Walk), walker.Distance, 1e-4f);
            bool held = false;
            for (int i = 0; i < 30; i++)
            {
                bool wasStance = walker.Pose.LeftStance;
                float x = walker.Pose.LeftPlantX;
                float z = walker.Pose.LeftPlantZ;
                walker.Step(5f, 0.05f, i * 0.05f, true, 0f, 1f);
                if (wasStance && walker.Pose.LeftStance)
                {
                    Assert.AreEqual(x, walker.Pose.LeftPlantX, 1e-4f);
                    Assert.AreEqual(z, walker.Pose.LeftPlantZ, 1e-4f);
                    held = true;
                }
            }
            Assert.IsTrue(held);
        }

        [Test]
        public void TurningIsCappedAndBedsHaveASideAndAMattress()
        {
            float turned = AgeLocomotion.TurnToward(0f, 2.5f, 0.25f);
            Assert.AreEqual(0.25f, turned, 1e-5f);
            Assert.Less(System.Math.Abs(turned), 1f);

            BedSlot arthur = BedRest.Select(2);
            BedSlot alice = BedRest.Select(3);
            Assert.AreEqual(10, arthur.BedItem);
            Assert.AreEqual(11, alice.BedItem);
            Assert.Less(arthur.LieZ, arthur.AnchorZ);
            Assert.Greater(arthur.ApproachX, arthur.LieX);
            Assert.Less(alice.ApproachX, alice.LieX);
            Assert.Greater(arthur.MattressY, 0.2f);
            Assert.AreEqual(180f, arthur.YawDegrees);
            Assert.IsTrue(arthur.OnSide);
            Assert.IsTrue(BedRest.UseApproach(0f, 0f, arthur));
            Assert.IsFalse(BedRest.UseApproach(arthur.ApproachX, arthur.ApproachZ, arthur));
        }

        [Test]
        public void GridColorWritesOnlyTheCellItReads()
        {
            float[] temperature = { 20f, 240f, 30f };
            float[] water = { 0f, 0f, 0.5f };
            float[] smoke = { 0f, 0f, 0f };
            var output = new CellColor[3];
            GridColorBuffer.Paint(temperature, water, smoke, output);
            CellColor first = GridColorBuffer.ColorAt(20f, 0f, 0f);
            Assert.AreEqual(first.R, output[0].R);
            Assert.AreEqual(first.A, output[0].A);
            Assert.Greater(output[1].R, output[0].R);
            Assert.Greater(output[2].B, output[0].B);
            temperature[1] = 10f;
            water[2] = 0f;
            GridColorBuffer.Paint(temperature, water, smoke, output);
            Assert.AreEqual(first.R, output[0].R);
            Assert.AreEqual(first.G, output[0].G);
        }
    }
}
