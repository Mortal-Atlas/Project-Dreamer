using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Elements;
using DreamMachine.Sim;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SensesSmokeTests
    {
        [Test]
        public void PainIsCappedAndFadesAfterOneContact()
        {
            var map = new SkinPainMap();
            int hand = (int)BodySegment.LeftHand;
            map.SetPressure(hand, 40f);
            Assert.AreEqual(SkinPainMap.Cap, map.PainOf(hand));
            map.SetPressure(hand, 1000f);
            Assert.AreEqual(SkinPainMap.Cap, map.PainOf(hand));

            map.Tick(WorldSimulation.Dt);
            Assert.Less(map.PainOf(hand), SkinPainMap.Cap);
            Assert.Greater(map.PainOf(hand), 0.9f);
            float faded = map.PainOf(hand);
            map.Tick(WorldSimulation.Dt);
            Assert.Less(map.PainOf(hand), faded);
            for (int i = 0; i < 80; i++) map.Tick(WorldSimulation.Dt);
            Assert.AreEqual(0f, map.PainOf(hand));

            Assert.IsTrue(new RubberHandStub().SameContact(hand, hand, 0));
            Assert.IsFalse(new RubberHandStub().SameContact(hand, (int)BodySegment.RightHand, 0));
            Assert.IsFalse(new RubberHandStub().SameContact(hand, hand, 1));
        }

        [Test]
        public void EarsKeepTheExistingCueAndAPhonemeArrivesEveryTick()
        {
            var head = new Vector3(0f, 1.2f, 0f);
            var right = new SurfaceImpact(4, 0, new Vector3(0.8f, 1.2f, 0f), Vector3.UnitY, 0.2f, 1f, ImpactSurface.Floor);
            var left = new SurfaceImpact(4, 0, new Vector3(-0.8f, 1.2f, 0f), Vector3.UnitY, 0.2f, 1f, ImpactSurface.Floor);
            Assert.IsTrue(BinauralHearing.TryHear(right, head, 0f, 303, null, out BinauralEvent fromRight));
            Assert.IsTrue(BinauralHearing.TryHear(left, head, 0f, 303, null, out BinauralEvent fromLeft));
            Assert.Less(fromRight.ItdSeconds, 0f);
            Assert.Greater(fromLeft.ItdSeconds, 0f);
            Assert.Less(fromRight.Ild, 0f);
            Assert.Greater(fromLeft.Ild, 0f);
            Assert.AreEqual(4, fromRight.Cue.Tick);
            Assert.IsFalse(BinauralHearing.TryHear(right, head, 0f, 303, new ClosedOcclusion(), out _));

            var grid = new ElementGrid(8, 8);
            grid.Material[grid.Index(4, 4)] = ElementGrid.Wood;
            var far = new SurfaceImpact(5, 0, new Vector3(2f, 1f, 0f), Vector3.UnitY, 0.2f, 1f, ImpactSurface.Floor);
            var listener = new Vector3(-2f, 1f, 0f);
            Assert.IsTrue(BinauralHearing.TryHear(far, listener, 0f, 303, null, out BinauralEvent open));
            Assert.IsTrue(BinauralHearing.TryHear(far, listener, 0f, 303, new GridOcclusion(grid, 4f), out BinauralEvent muffled));
            Assert.AreEqual(GridOcclusion.SolidMuffle, muffled.Transmission, 1e-5f);
            Assert.Less(muffled.Cue.Level, open.Cue.Level);

            var phonemes = new PhonemeStream();
            phonemes.Push(1, 2, 0.2f);
            phonemes.Push(2, 9, 0.4f);
            Assert.AreEqual(2, phonemes.Count);
            Assert.AreEqual(1, phonemes.At(0).Tick);
            Assert.AreEqual(9, phonemes.At(1).Id);

            var colors = new IdColorBuffer();
            colors.Read(new CpuIdColorTable(new[] { new PerceivedObject { Id = 7, R = 1, G = 2, B = 3 } }));
            Assert.AreEqual(1, colors.Count);
            Assert.AreEqual(7, colors.At(0).Id);
            Assert.AreEqual(3, colors.At(0).B);
        }

        sealed class ClosedOcclusion : ISoundOcclusion
        {
            public float Transmission(Vector3 source, Vector3 head) => 0f;
        }
    }
}
