using System.Numerics;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class WakingViewExperimentTests
    {
        static byte[] Frame(byte red)
        {
            var rgb = new byte[BinocularVision.Width * BinocularVision.Height * 4];
            for (int i = 0; i < rgb.Length; i += 4) { rgb[i] = red; rgb[i + 3] = 255; }
            return rgb;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PredictionRequiresARealEyeTurnAndAComparableReturnAfterReload(bool comparable)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 4);
            var son = world.Find("son").State;
            var origin = Vector3.Zero;
            var rotation = Quaternion.Identity;
            var trial = son.WakingViewTrial = new WakingViewExperiment();
            var eyes = son.Ocular = new OcularState();
            Assert.IsFalse(trial.TrySelect(son.Library, 1, 1040, 0f, 0f, origin, rotation, Frame(20)));
            son.Library.NoteIdea(WakingViewExperiment.ClaimId(1), "The image may change when I turn.",
                .2f, 1039, "dream-hypothesis-unverified");
            Assert.IsTrue(trial.TrySelect(son.Library, 1, 1040, 0f, 0f, origin, rotation, Frame(20)));
            trial.Observe(son.Library, 1041, 0f, origin, rotation, Frame(230));
            Assert.IsNull(son.Library.GetOrNull(WakingViewExperiment.ResultId(1)));
            for (int tick = 1041; tick <= 1060; tick++)
                eyes.Step(tick, 5, false, 0f, 0f, 36f, 1.3f, .06f, trial.Command);
            float measured = (eyes.LeftYaw + eyes.RightYaw) * .5f;
            Assert.Less(measured, -15f);
            trial.Observe(son.Library, 1060, measured, origin, rotation, Frame(230));

            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            son = restored.Find("son").State;
            trial = son.WakingViewTrial;
            Assert.IsTrue(trial.Active);
            Assert.AreEqual(0f, trial.Command.Value.Yaw);
            trial.Observe(son.Library, 1080, 0f, comparable ? origin : new Vector3(.4f, 0f, 0f),
                rotation, Frame(20));
            var result = son.Library.GetOrNull(WakingViewExperiment.ResultId(1));
            Assert.AreEqual("self-selected-waking-eye-experiment", result.Source);
            if (comparable)
            {
                StringAssert.Contains("shiftedDelta=70.00", result.Appendices[0].Evidence);
                Assert.AreEqual(.45f, result.Confidence);
            }
            else
            {
                StringAssert.Contains("reason=head-motion", result.Appendices[0].Evidence);
                Assert.AreEqual(0f, result.Confidence);
            }
            Assert.AreEqual("dream-hypothesis-unverified", son.Library.GetOrNull(WakingViewExperiment.ClaimId(1)).Source);
            Assert.IsFalse(son.Infant.Milestones.Walking);
            Assert.IsFalse(trial.Active);
        }
    }
}
