using System.IO;
using DreamMachine.Body;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class TrainingSourceTests
    {
        [Test]
        public void GateRejectsBlockedOriginsAndUnsignedSources()
        {
            Assert.IsFalse(TrainingGate.Allows(Sample(SourceLicense.CcBy, SourceOrigin.Mixamo, false)));
            Assert.IsFalse(TrainingGate.Allows(Sample(SourceLicense.CcBy, SourceOrigin.AssetStore, false)));
            Assert.IsFalse(TrainingGate.Allows(Sample(SourceLicense.CcBy, SourceOrigin.YouTube, false)));
            Assert.IsFalse(TrainingGate.Allows(Sample(SourceLicense.NonCommercial, SourceOrigin.Direct, false)));
            Assert.IsFalse(TrainingGate.Allows(Sample(SourceLicense.Other, SourceOrigin.Direct, false)));
            TrainingSource unsigned = Sample(SourceLicense.Apache2, SourceOrigin.Direct, false);
            unsigned.NeedsVerification = true;
            unsigned.ProfessorSignedOff = false;
            unsigned.AllowedForLearnerTraining = true;
            Assert.IsFalse(TrainingGate.Allows(unsigned));
            TrainingSource signed = Sample(SourceLicense.OwnFootage, SourceOrigin.Direct, false);
            signed.NeedsVerification = false;
            signed.ProfessorSignedOff = true;
            signed.AllowedForLearnerTraining = true;
            Assert.IsTrue(TrainingGate.Allows(signed));

            string path = FindManifest();
            var sources = TrainingManifest.Load(path);
            TrainingSource cmu = null;
            for (int i = 0; i < sources.Count; i++) if (sources[i].Id == "cmu-mocap") cmu = sources[i];
            Assert.IsNotNull(cmu);
            Assert.IsTrue(cmu.NeedsVerification);
            Assert.IsFalse(cmu.ProfessorSignedOff);
            Assert.AreEqual(SourceLicense.Other, cmu.License);
            Assert.IsFalse(TrainingGate.Allows(cmu));
            TrainingSource willie = null;
            for (int i = 0; i < sources.Count; i++) if (sources[i].Id == "steamboat-willie-1928") willie = sources[i];
            Assert.AreEqual(MotionStyle.NonPhysical, willie.Style);
            Assert.IsTrue(willie.BrandingForbidden);
            Assert.IsFalse(TrainingGate.TrainsPhysics(willie));
        }

        [Test]
        public void ASignedClipIsSeenOnlyAsAPose()
        {
            var motor = new ProceduralMotor(3);
            int hip = (int)ProceduralBone.LeftThigh;
            float before = motor.Target[hip];
            var teacher = new ClipPoseTeacher();
            var frame = new float[JointNames.Count];
            frame[JointNames.LeftHip] = 0.35f;
            teacher.Frame = frame;

            TrainingSource cartoon = Sample(SourceLicense.PublicDomain, SourceOrigin.Direct, false);
            cartoon.Content = TrainingContent.Cartoon;
            cartoon.Style = MotionStyle.NonPhysical;
            cartoon.NeedsVerification = false;
            cartoon.ProfessorSignedOff = true;
            cartoon.AllowedForLearnerTraining = true;
            Assert.IsFalse(DemonstrationFeed.ShowForPhysics(motor, teacher, cartoon));
            Assert.AreEqual(before, motor.Target[hip]);

            TrainingSource mocap = Sample(SourceLicense.CcBy, SourceOrigin.Direct, false);
            mocap.Content = TrainingContent.Mocap;
            mocap.NeedsVerification = false;
            mocap.ProfessorSignedOff = true;
            mocap.AllowedForLearnerTraining = true;
            Assert.IsTrue(DemonstrationFeed.ShowForPhysics(motor, teacher, mocap));
            Assert.AreEqual(0.35f, motor.Target[hip], 1e-5f);
        }

        static TrainingSource Sample(SourceLicense license, SourceOrigin origin, bool nonCommercial)
        {
            return new TrainingSource
            {
                Id = "sample",
                License = license,
                Origin = origin,
                NonCommercial = nonCommercial,
                Content = TrainingContent.Mocap,
                Style = MotionStyle.Physical
            };
        }

        static string FindManifest()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                string path = Path.Combine(dir.FullName, "docs", "training-sources.json");
                if (File.Exists(path)) return path;
                dir = dir.Parent;
            }
            Assert.Fail("training-sources.json was not found");
            return "";
        }
    }
}
