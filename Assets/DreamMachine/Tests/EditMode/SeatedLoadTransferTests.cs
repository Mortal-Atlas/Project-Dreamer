using System;
using System.Numerics;
using DreamMachine.Body;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SeatedLoadTransferTests
    {
        [Test]
        public void SeatedFitKeepsTheSameSagittalKinematicConvention()
        {
            const float thigh = .22f, shin = .21f, vertical = .17f, forward = .18f;
            var fit = GroundedGait.FitLeg(thigh, shin, vertical, forward);
            Assert.That(thigh * Math.Cos(fit.Hip) + shin * Math.Cos(fit.Hip + fit.Knee), Is.EqualTo(vertical).Within(.00001f));
            Assert.That(-thigh * Math.Sin(fit.Hip) - shin * Math.Sin(fit.Hip + fit.Knee), Is.EqualTo(forward).Within(.00001f));
            Assert.That(fit.Hip + fit.Knee + fit.Ankle, Is.EqualTo(0f).Within(.00001f));
        }

        [Test]
        public void LoadFeedbackRespondsToMeasuredSupportWithinBoundedGeometry()
        {
            var forward = SeatedLoadTransfer.Plan(PelvicSupportMode.Reactive, Vector2.UnitY, 70f, 10f, 10f, default, 0f);
            var back = SeatedLoadTransfer.Plan(PelvicSupportMode.Reactive, -Vector2.UnitY, 70f, 10f, 10f, default, 0f);
            var loaded = SeatedLoadTransfer.Plan(PelvicSupportMode.Reactive, Vector2.UnitX, 0f, 25f, 60f, default, 0f);
            var noSupport = SeatedLoadTransfer.Plan(PelvicSupportMode.Reactive, Vector2.UnitX, 0f, 0f, 0f, default, 0f);
            Assert.That(forward.TargetFeet, Is.GreaterThan(back.TargetFeet));
            Assert.That(forward.Lift, Is.GreaterThan(back.Lift));
            Assert.That(loaded.Lift, Is.LessThan(0f));
            Assert.That(noSupport.Lift, Is.Zero);
            Assert.That(noSupport.Bias, Is.Zero);
        }
    }
}
