using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Affect;
using DreamMachine.Elements;
using DreamMachine.Physiology;
using DreamMachine.Sim;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Experiment;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using DreamMachine.World;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public class GroundedGaitTests
    {
        [Test]
        public void IsolatedSupportReferenceRedistributesWeightAndRejectsTheSwingFoot()
        {
            var d = new HumanoidAnatomy(101).AtAge(6f);
            const float mass = 10f, weight = mass * 9.80665f;
            var centered = LowerBodyReference.Evaluate(d, 0, false, 0, 0, mass);
            Assert.IsTrue(centered.LoadInsideSupport);
            Assert.AreEqual(weight / 2f, centered.LeftVerticalNewtons, 0.0001f);
            var shifted = LowerBodyReference.Evaluate(d, 0, false, -d.HipWidth / 4f, 0, mass);
            Assert.AreEqual(weight * 0.75f, shifted.LeftVerticalNewtons, 0.0001f);
            float distance = GroundedGait.Stride(d) * 0.125f;
            var stance = LowerBodyReference.Evaluate(d, distance, true, d.HipWidth / 2f, 0, mass);
            Assert.IsTrue(stance.LoadInsideSupport);
            Assert.AreEqual(weight, stance.RightVerticalNewtons, 0.0001f);
            var swing = LowerBodyReference.Evaluate(d, distance, true, -d.HipWidth / 2f, 0, mass);
            Assert.IsFalse(swing.LoadInsideSupport);
            Assert.AreEqual(0, swing.LeftVerticalNewtons + swing.RightVerticalNewtons);
        }

        [Test]
        public void StandingGeometryKeepsBothFeetLevelAcrossSeedsAndGrowth()
        {
            for (int seed = 0; seed < 64; seed++)
            foreach (float stage in new[] { 0f, 1f, 3f, 6f })
            {
                var d = new HumanoidAnatomy(seed).AtAge(stage);
                var atRest = GroundedGait.Sample(d, 0f, false, true);
                var later = GroundedGait.Sample(d, 33f, false, false);
                Assert.AreEqual(atRest.Hip, later.Hip);
                Assert.That(atRest.Knee, Is.InRange(0f, 0.1222f), "neutral knee must stay below 7 degrees");
                Assert.That(d.PelvisHeight - GroundedGait.PelvisHeight(d, false), Is.InRange(0f, 0.002f));
                AssertGeometry(d, atRest, false);
                for (int i = 0; i < 16; i++)
                {
                    float distance = GroundedGait.Stride(d) * i / 16f;
                    var left = GroundedGait.Sample(d, distance, true, true);
                    var right = GroundedGait.Sample(d, distance, true, false);
                    Assert.AreNotEqual(left.Supports, right.Supports);
                    AssertGeometry(d, left, true);
                    AssertGeometry(d, right, true);
                }
            }
        }

        [Test]
        public void StraightGaitPlantsTheSupportFootAndClampsObstructedRootTravel()
        {
            var d = new HumanoidAnatomy(101).AtAge(6f);
            float stride = GroundedGait.Stride(d);
            var first = GroundedGait.Sample(d, stride * 0.1f, true, false);
            var later = GroundedGait.Sample(d, stride * 0.3f, true, false);
            Assert.That(first.Forward + stride * 0.1f, Is.EqualTo(later.Forward + stride * 0.3f).Within(0.00001f));
            Assert.That(YardClearance.MotionFraction(0, 1, 0, -4, 0.12f), Is.InRange(0.36f, 0.38f), "house collision");
            Assert.That(YardClearance.MotionFraction(-4.25f, -3f, 0, 3, 0.12f), Is.InRange(0.35f, 0.37f), "prop collision");
            Assert.AreEqual(1f, YardClearance.MotionFraction(7, 6, 0.2f, 0.2f, 0.12f));
            Assert.AreEqual(1f, YardClearance.MotionFraction(-4.25f, -1.3f, 0f, 0.1f, 0.12f), "legacy overlap can retreat");
        }

        static void AssertGeometry(HumanoidDimensions d, GroundedGait.Leg leg, bool moving)
        {
            double down = d.Thigh * Math.Cos(leg.Hip) + d.Shin * Math.Cos(leg.Hip + leg.Knee);
            double front = -d.Thigh * Math.Sin(leg.Hip) - d.Shin * Math.Sin(leg.Hip + leg.Knee);
            Assert.That(GroundedGait.PelvisHeight(d, moving) - down - d.AnkleHeight,
                Is.EqualTo(leg.Lift).Within(0.00001f));
            Assert.That(front, Is.EqualTo(leg.Forward).Within(0.00001f));
            Assert.That(leg.Hip + leg.Knee + leg.Ankle, Is.EqualTo(0f).Within(0.00001f));
            Assert.That(leg.Knee, Is.InRange(0f, 1.0f));
        }
    }

    public class ElbowLabTests
    {
        [Test]
        public void ImpulseForecastIgnoresQueryLabelAndForceFallbackPersists()
        {
            var previous = new ElbowLab.StepSample(1, 0.9, 0, 0.1, 999, 999,
                new ElbowLab.Proprioception(0.25, 2, 1.5, -0.3));
            var data = new List<ImpulsePredictor.Example>();
            for (int i = 0; i < 10; i++) data.Add(new ImpulsePredictor.Example(previous, 0.9, 0.2 + i * 0.01));
            var model = new ImpulsePredictor(data).Calibrate(data);
            var p = model.Predict(new ImpulsePredictor.Example(previous, 0.9, 0));
            Assert.AreEqual(p, model.Predict(new ImpulsePredictor.Example(previous, 0.9, 100)));
            var force = new ForceResidual(true);
            var ungated = new ForceResidual(false);
            for (int n = 0; n < 4; n++)
            {
                force.Before(previous, 0.9, p.Impulse, 0.4);
                ungated.Before(previous, 0.9, p.Impulse, 0.4);
            }
            Assert.That(Math.Abs(force.PreviousCorrection), Is.LessThan(Math.Abs(ungated.PreviousCorrection)));
            var impact = new ElbowLab.StepSample(2, 0.9, 0.25, 0.8, 0, 0, previous.Feedback);
            force.After(impact, 0.9, p.Impulse, p.Uncertainty);
            Assert.AreEqual(ForceFallback.PeakImpulse, force.Fallback);
            Assert.AreEqual(2, force.FallbackTick);
            using var memory = new MemoryStream();
            using var writer = new BinaryWriter(memory);
            model.Write(writer);
            force.Write(writer);
            memory.Position = 0;
            using var reader = new BinaryReader(memory);
            Assert.AreEqual(p, ImpulsePredictor.Read(reader).Predict(data[0]));
            var copy = ForceResidual.Read(reader);
            Assert.AreEqual(force.SignedError, copy.SignedError);
            Assert.AreEqual(ForceFallback.PeakImpulse, copy.Fallback);
            Assert.AreEqual(0, copy.Before(previous, 0.9, p.Impulse, p.Uncertainty));
        }

        [Test]
        public void PredictiveCorrectionAndLearningAreBoundedAndPersisted()
        {
            var predictor = new ContactPredictor();
            var adaptive = new PredictiveMotor(MotorCondition.Adaptive, predictor);
            var frozen = new PredictiveMotor(MotorCondition.Frozen, predictor);
            var engineered = new PredictiveMotor(MotorCondition.Engineered, predictor);
            var sensed = new ElbowLab.StepSample(1, 1, 0, 0.2, 0, 0,
                new ElbowLab.Proprioception(0.1, 2, 1, -0.5));
            var first = adaptive.Before(sensed, 1);
            Assert.AreEqual(0, engineered.Before(sensed, 1).Correction);
            Assert.That(first.Correction, Is.Negative);
            for (int i = 0; i < 20; i++)
            {
                var prediction = adaptive.Before(sensed, 1);
                Assert.That(Math.Abs(prediction.Correction), Is.LessThanOrEqualTo(PredictiveMotor.MaximumCorrection));
                Assert.AreEqual(0.5, adaptive.After(prediction.Probability, sensed));
                frozen.After(prediction.Probability, sensed);
            }
            Assert.AreEqual(1, adaptive.Gain);
            Assert.AreEqual(0.75, frozen.Gain);
            Assert.AreEqual(20, adaptive.Updates);
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            adaptive.WriteState(writer);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var restored = PredictiveMotor.ReadState(reader, predictor);
            Assert.AreEqual(adaptive.Before(sensed, 1), restored.Before(sensed, 1));
            var forceful = new ElbowLab.StepSample(2, 1, 0.1, 2, 0, 0, sensed.Feedback);
            restored.After(0.5, forceful);
            Assert.IsTrue(restored.Stopped);
            Assert.Throws<InvalidOperationException>(() => restored.Before(sensed, 1));
        }

        [Test]
        public void TrainedContactProbabilitySurvivesReloadWithoutPrivilegedObjectData()
        {
            ElbowLab lab = Create(0.28, 0.20);
            var rows = new List<ContactPredictor.Example>();
            for (int i = 0; i < 15; i++)
            {
                var previous = lab.Latest;
                rows.Add(new ContactPredictor.Example(previous, 0.9, lab.Step(0.9).NormalImpulse > 0));
            }
            var predictor = new ContactPredictor();
            predictor.Train(rows, 200);
            var probe = rows[3];
            double expected = predictor.Predict(probe.Previous, probe.Requested);
            Assert.AreNotEqual(0.5, expected);
            var changed = new ElbowLab.StepSample(probe.Previous.Tick, 0, probe.Previous.PreviousAngle,
                probe.Previous.NormalImpulse, 999, -999, probe.Previous.Feedback);
            Assert.AreEqual(expected, predictor.Predict(changed, probe.Requested));
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".predictor");
            try
            {
                predictor.Save(path, "son", "numerical trial fixture", "unit test");
                Assert.AreEqual(expected, ContactPredictor.Load(path, "son").Predict(changed, probe.Requested), 1e-12);
                Assert.Throws<InvalidDataException>(() => ContactPredictor.Load(path, "daughter"));
            }
            finally { File.Delete(path); }
        }

        static ElbowLab Create(double x, double y, double mass = 0.25, double friction = 0.4) =>
            new ElbowLab(new ElbowLab.Settings(-1.1, 1.3, 0, mass, friction, x, y, 80), "son");

        [Test]
        public void FreeMotionTracksTheJointWithoutFalseTactileSignals()
        {
            ElbowLab lab = Create(1, 1);
            for (int i = 0; i < 35; i++)
            {
                ElbowLab.StepSample sample = lab.Step(0.9);
                Assert.AreEqual(lab.Angle, sample.Feedback.Angle);
                Assert.AreEqual(lab.Velocity, sample.Feedback.Velocity);
                Assert.That(Math.Abs(sample.Feedback.Effort), Is.LessThanOrEqualTo(2));
                Assert.AreEqual(0, sample.NormalImpulse);
                Assert.AreEqual(0, sample.Feedback.Resistance);
                for (int j = 0; j < ElbowLab.ReceptorCount; j++) Assert.AreEqual(0, lab.ReadRegion(j).Force);
            }
            Assert.That(lab.Angle, Is.EqualTo(0.9).Within(0.02));
            Assert.AreEqual(1, lab.X);
        }

        [Test]
        public void ContactDisplacesThePuckAndLocalizesToNeighboringRegions()
        {
            ElbowLab front = Create(0.28, 0.20);
            ElbowLab back = Create(0.28, -0.20);
            var a = FirstContact(front, 0.9);
            var b = FirstContact(back, -0.9);
            Assert.That(a.Feedback.Resistance, Is.LessThan(0));
            Assert.That(b.Feedback.Resistance, Is.GreaterThan(0));
            Assert.That(a.ObjectDeltaY, Is.GreaterThan(0));
            Assert.That(b.ObjectDeltaY, Is.LessThan(0));
            Assert.That(front.ReadRegion(4).Force, Is.GreaterThan(front.ReadRegion(0).Force));
            Assert.That(back.ReadRegion(0).Force, Is.GreaterThan(back.ReadRegion(4).Force));
            Assert.That(front.ReadRegion(3).Force, Is.GreaterThan(0));
            Assert.IsTrue(ElbowLab.AreNeighbors(3, 4));
        }

        [Test]
        public void MassPositionAndFrictionAffectObservedInteraction()
        {
            ElbowLab light = Create(0.28, 0.20, 0.1), heavy = Create(0.28, 0.20, 0.9);
            Assert.That(FirstContact(light, 0.9).ObjectDeltaY, Is.GreaterThan(FirstContact(heavy, 0.9).ObjectDeltaY));
            Assert.That(FirstContact(Create(0.30, 0.12), 0.9).Tick,
                Is.LessThan(FirstContact(Create(0.28, 0.20), 0.9).Tick));
            var smooth = Create(0.28, 0.20, friction: 0);
            var rough = Create(0.28, 0.20, friction: 0.8);
            FirstContact(smooth, 0.9);
            FirstContact(rough, 0.9);
            Assert.AreEqual(0, smooth.Spin);
            Assert.That(Math.Abs(rough.Spin), Is.GreaterThan(0));
        }

        [Test]
        public void DiskRestorePreservesExactContactTraceAndPendingCommand()
        {
            ElbowLab control = Create(0.28, 0.20), observed = Create(0.28, 0.20);
            while (control.Tick < 22)
            {
                control.Step(0.9);
                observed.Step(0.9);
                for (int i = 0; i < ElbowLab.ReceptorCount; i++) observed.ReadRegion(i);
            }
            observed.RequestTarget(-0.55);
            control.RequestTarget(-0.55);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".elbow");
            try
            {
                observed.SaveCheckpoint(path);
                observed = ElbowLab.LoadCheckpoint(path);
                Assert.AreEqual("son", observed.IndividualId);
                Assert.AreEqual(-0.55, observed.RequestedTarget);
                while (!control.Finished)
                {
                    control.Step();
                    observed.Step();
                    Assert.AreEqual(control.Angle, observed.Angle, "joint angle");
                    Assert.AreEqual(control.X, observed.X, "puck X");
                    Assert.AreEqual(control.Spin, observed.Spin, "puck spin");
                    CollectionAssert.AreEqual(control.CaptureCheckpoint(), observed.CaptureCheckpoint());
                }
                byte[] bad = File.ReadAllBytes(path);
                bad[bad.Length - 1] ^= 1;
                File.WriteAllBytes(path, bad);
                Assert.Throws<InvalidDataException>(() => ElbowLab.LoadCheckpoint(path));
                Assert.Throws<InvalidDataException>(() => observed.SaveCheckpoint(path));
                CollectionAssert.AreEqual(bad, File.ReadAllBytes(path));
            }
            finally { File.Delete(path); }
        }

        static ElbowLab.StepSample FirstContact(ElbowLab lab, double target)
        {
            while (!lab.Finished)
            {
                ElbowLab.StepSample sample = lab.Step(target);
                if (sample.NormalImpulse > 0) return sample;
            }
            Assert.Fail("Expected contact in the configured movement.");
            return default;
        }
    }

    public class WorldCheckpointTests
    {
        [Test]
        public void LegacyOutingInspectionVerifiesDigestWithoutAllowingLiveRestore()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                const string payload = "{\"schemaVersion\":2,\"simTick\":46,\"simDay\":2}";
                string checksum = WorldCheckpointCodec.ComputeFullSha256(payload).Substring(0, 16);
                string legacy = "{\"schemaVersion\":2,\"checksum\":\"" + checksum + "\",\"payload\":" + payload + "}";
                System.IO.File.WriteAllText(path, legacy);
                Assert.IsTrue(WorldCheckpointCodec.TryInspectLegacyOuting(path, out int tick, out int day, out string error), error);
                Assert.AreEqual(46, tick);
                Assert.AreEqual(2, day);
                Assert.IsFalse(WorldCheckpointCodec.TryReadAndValidate(path, 1, out _, out _));

                System.IO.File.WriteAllText(path, legacy.Replace("46", "47"));
                Assert.IsFalse(WorldCheckpointCodec.TryInspectLegacyOuting(path, out _, out _, out _));
            }
            finally { System.IO.File.Delete(path); }
        }

        [Test]
        public void TruncatedEnvelopeAndMissingPayloadAreRejectedWithoutChangingBackup()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "world");
            try
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
                world.SaveCheckpoint(path);
                byte[] valid = File.ReadAllBytes(path);
                world.Tick();
                world.SaveCheckpoint(path);
                foreach (int length in new[] { 0, 1, 58, valid.Length - 1 })
                {
                    byte[] truncated = new byte[length];
                    Array.Copy(valid, truncated, length);
                    File.WriteAllBytes(path, truncated);
                    Assert.Throws<InvalidDataException>(() => WorldSimulation.LoadPrimaryCheckpoint(path));
                    Assert.Throws<InvalidDataException>(() => world.SaveCheckpoint(path));
                    CollectionAssert.AreEqual(truncated, File.ReadAllBytes(path));
                    CollectionAssert.AreEqual(valid, File.ReadAllBytes(path + ".previous"));
                }
                byte[] badManifest = (byte[])valid.Clone();
                badManifest[1] = (byte)'X';
                Assert.Throws<InvalidDataException>(() => WorldSimulation.RestoreCheckpoint(badManifest));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void WindowsShareLockPreventsReplacementAndPreservesBothGenerations()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) Assert.Ignore("Windows share-mode test.");
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "world");
            try
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
                world.SaveCheckpoint(path);
                byte[] prior = File.ReadAllBytes(path);
                world.Tick();
                world.SaveCheckpoint(path);
                byte[] current = File.ReadAllBytes(path);
                world.Tick();
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.Catch<IOException>(() => world.SaveCheckpoint(path));
                CollectionAssert.AreEqual(current, File.ReadAllBytes(path));
                CollectionAssert.AreEqual(prior, File.ReadAllBytes(path + ".previous"));
                Assert.That(Directory.GetFiles(directory, "*.pending"), Is.Empty);
                Assert.AreEqual(1, WorldSimulation.LoadPrimaryCheckpoint(path).TickCount);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [TestCase(7)]
        [TestCase(18)]
        [TestCase(101)]
        public void FileRoundTripContinuesAcrossNightAndDay(int seed)
        {
            string path = Path.GetTempFileName();
            File.Delete(path);
            try
            {
                var continuous = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
                continuous.RunTicks(690);
                continuous.Elements.Pour(13, 0.6f);
                continuous.SaveCheckpoint(path);
                WorldSimulation restarted = WorldSimulation.LoadCheckpoint(path);
                AssertEquivalent(continuous, restarted);
                for (int i = 0; i < 450; i++)
                {
                    continuous.Tick();
                    restarted.Tick();
                    if (i % 37 == 0 || i == 449) AssertEquivalent(continuous, restarted);
                }
                Assert.AreEqual(1, restarted.DayIndex);
                Assert.IsFalse(restarted.IsNight);
            }
            finally { File.Delete(path); }
        }

        static void AssertEquivalent(WorldSimulation expected, WorldSimulation actual)
        {
            Assert.AreEqual(expected.TickCount, actual.TickCount, "clock tick");
            Assert.AreEqual(expected.SimSeconds, actual.SimSeconds, "clock seconds");
            CollectionAssert.AreEqual(expected.Elements.Water, actual.Elements.Water, "environment water");
            CollectionAssert.AreEqual(expected.Elements.Temperature, actual.Elements.Temperature, "environment temperature");
            foreach (SimChild learner in expected.Children)
            {
                SimChild restored = actual.Find(learner.Spec.Id);
                Assert.AreEqual(learner.State.Generation, restored.State.Generation, learner.Spec.Id + " generation");
                Assert.AreEqual(learner.Body.AgeDays, restored.Body.AgeDays, learner.Spec.Id + " age");
                Assert.AreEqual(learner.X, restored.X, learner.Spec.Id + " X");
                Assert.AreEqual(learner.Z, restored.Z, learner.Spec.Id + " Z");
                CollectionAssert.AreEqual(learner.State.Walker.Genome, restored.State.Walker.Genome, learner.Spec.Id + " motor genome");
                CollectionAssert.AreEqual(learner.Wetware.Snapshot().Weights, restored.Wetware.Snapshot().Weights,
                    learner.Spec.Id + " wetware weights");
                Assert.AreEqual(learner.State.ToJson(), restored.State.ToJson(), learner.Spec.Id + " persisted observations and memory");
            }
            CollectionAssert.AreEqual(expected.CaptureCheckpoint(), actual.CaptureCheckpoint(), "full checkpoint fields");
        }

        [Test]
        public void InterruptedOrInvalidPublicationPreservesRecoverableFiles()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "world");
            try
            {
                Assert.IsNull(WorldSimulation.LoadCheckpoint(path));
                WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
                world.SaveCheckpoint(path);
                byte[] first = File.ReadAllBytes(path);
                File.WriteAllBytes(path + ".interrupted.pending", new byte[] { 1 });
                AssertEquivalent(world, WorldSimulation.LoadCheckpoint(path));
                world.RunTicks(7);
                world.SaveCheckpoint(path);
                CollectionAssert.AreEqual(first, File.ReadAllBytes(path + ".previous"));
                AssertEquivalent(world, WorldSimulation.LoadCheckpoint(path));

                byte[] corrupt = File.ReadAllBytes(path);
                corrupt[corrupt.Length - 1] ^= 1;
                File.WriteAllBytes(path, corrupt);
                Assert.Throws<InvalidDataException>(() => WorldSimulation.LoadCheckpoint(path));
                Assert.Throws<InvalidDataException>(() => world.SaveCheckpoint(path));
                CollectionAssert.AreEqual(corrupt, File.ReadAllBytes(path));
                CollectionAssert.AreEqual(first, File.ReadAllBytes(path + ".previous"));

                byte[] incompatible = (byte[])first.Clone();
                incompatible[1 + "DreamMachine.World".Length] = 99;
                Assert.Throws<InvalidDataException>(() => WorldSimulation.RestoreCheckpoint(incompatible));
                File.Delete(path);
                Assert.Throws<InvalidDataException>(() => WorldSimulation.LoadPrimaryCheckpoint(path));
                Assert.Throws<InvalidDataException>(() => world.SaveCheckpoint(path));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void ExplicitResetPersistsLedgerAndPassiveCaptureDoesNotAppend()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
            world.RunTicks(20);
            world.CaptureCheckpoint();
            Assert.That(world.ReadInterventions(), Is.Empty);
            world.ResetLearnerForResearch("son", "Reset trial baseline");
            var copied = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            ResearchIntervention entry = copied.ReadInterventions()[0];
            Assert.AreEqual("son", entry.EntityId);
            Assert.AreEqual(20, entry.Tick);
            Assert.AreEqual("reset-learner", entry.Kind);
            Assert.AreEqual("Reset trial baseline", entry.Reason);
            Assert.AreNotEqual(entry.Previous, entry.Result);
            AssertEquivalent(world, copied);
        }
    }

    public class SimulationClockTests
    {
        [Test]
        public void PausedCatchupRetainsDebtAndOnlyOneExplicitStepRuns()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
            var expected = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
            var governor = new TimeGovernor { CatchingUp = true, Paused = true, Accumulator = 0.025f };
            string before = world.StateHash().ToString();
            Assert.AreEqual(0, governor.Plan(1f, WorldSimulation.Dt, 64));
            Assert.AreEqual(before, world.StateHash().ToString());
            governor.RequestSingleStep();
            if (governor.TakeSingleStep()) world.Tick();
            expected.Tick();
            Assert.AreEqual(expected.StateHash(), world.StateHash());
            Assert.AreEqual(1, world.TickCount);
            Assert.AreEqual(WorldSimulation.Dt, world.SimSeconds);
            Assert.IsTrue(governor.Paused);
            Assert.IsTrue(governor.CatchingUp);
            Assert.IsFalse(governor.TakeSingleStep());
            Assert.AreEqual(0.025f, governor.Accumulator);
            governor.Paused = false;
            Assert.AreEqual(64, governor.Plan(1f, WorldSimulation.Dt, 64));
        }
    }

    public class AgentSaveFileTests
    {
        [Test]
        public void AtomicReplacementRestoresLatestBodyAndIgnoresInterruptedWrite()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "son.json");
            try
            {
                Assert.IsNull(AgentSaveFile.Load(path));
                PersonSpec spec = PopulationConfig.CreateDefault().Find("son");
                AgentPersistentState state = AgentPersistentState.CreateNew(spec);
                AgentSaveFile.Save(path, state);
                Assert.AreEqual(0, AgentSaveFile.Load(path).Physiology.AgeDays);
                state.Physiology.AgeDays = 2.5f;
                AgentSaveFile.Save(path, state);
                Assert.That(Directory.GetFiles(directory), Is.EquivalentTo(new[] { path }));
                File.WriteAllText(path + ".interrupted.pending", "{");
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7,
                    person => AgentSaveFile.Load(Path.Combine(directory, person.Id + ".json")));
                Assert.AreEqual(spec.BirthSeed, world.Find("son").State.BirthSeed);
                Assert.AreEqual(2.5f, world.Find("son").State.Physiology.AgeDays);
                Assert.AreEqual(0f, world.Find("daughter").State.Physiology.AgeDays);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [TestCase("{")]
        [TestCase("null")]
        [TestCase("{\"agentId\":\"son\",\"displayName\":\"Arthur\",\"birthSeed\":303,\"generation\":0,\"day\":0,\"ageDays\":-1}")]
        public void InvalidSaveStaysOnDisk(string contents)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, contents);
                Assert.Throws<InvalidDataException>(() => AgentSaveFile.Load(path));
                Assert.AreEqual(contents, File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void RestoreRejectsAnotherIndividualOrBirthSeed()
        {
            PopulationConfig population = PopulationConfig.CreateDefault();
            AgentPersistentState saved = AgentPersistentState.CreateNew(population.Find("daughter"));
            Assert.Throws<InvalidDataException>(() => WorldSimulation.Create(population, QualityPreset.Phone, 7,
                spec => spec.Id == "son" ? saved : null));
            saved.AgentId = "son";
            Assert.Throws<InvalidDataException>(() => WorldSimulation.Create(population, QualityPreset.Phone, 7,
                spec => spec.Id == "son" ? saved : null));
        }
    }

    public class HumanoidAnatomyTests
    {
        [Test]
        public void BirthSeedAndAgeDetermineDistinctSegmentProportions()
        {
            var profile = new HumanoidAnatomy(12);
            var newborn = profile.AtAge(0);
            var adult = profile.AtAge(HumanoidAnatomy.AdultAgeDays);
            Assert.AreEqual(adult, new HumanoidAnatomy(12).AtAge(6));
            Assert.AreNotEqual(adult, new HumanoidAnatomy(125).AtAge(6));
            Assert.AreEqual(adult, profile.AtAge(200));
            Assert.That(newborn.Head / newborn.Height, Is.InRange(0.23f, 0.26f));
            Assert.That(adult.Head / adult.Height, Is.InRange(0.12f, 0.14f));
            Assert.AreEqual(adult.Height, adult.PelvisHeight + adult.Torso + adult.Neck + adult.Head, 0.0001f);
            Assert.Greater(adult.Forearm / newborn.Forearm, adult.Head / newborn.Head);

            for (int seed = 0; seed < 64; seed++)
            {
                var anatomy = new HumanoidAnatomy(seed);
                var last = anatomy.AtAge(0);
                for (int step = 1; step <= 96; step++)
                {
                    var next = anatomy.AtAge(step / 16f);
                    Assert.Greater(next.Height, last.Height);
                    Assert.Greater(next.GripReach, last.GripReach);
                    Assert.Greater(next.Torso, 0f);
                    last = next;
                }
            }
        }

        [Test]
        public void SleepStagesGrowReachAndChangeTheSameMotorCommandOutcome()
        {
            Assert.AreEqual(0f, WorldSimulation.AnatomyAge(0.60f));
            Assert.That(WorldSimulation.AnatomyAge(0.85f), Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(1f, WorldSimulation.AnatomyAge(1.60f));
            var profile = new HumanoidAnatomy(75);
            var newborn = profile.AtAge(0);
            var adult = profile.AtAge(6);
            Assert.IsFalse(newborn.WithinGripReach(0.35f));
            Assert.IsTrue(adult.WithinGripReach(0.35f));
            newborn.GripPosition(-(float)Math.PI / 2f, 0f, out float childDown, out float childForward);
            adult.GripPosition(-(float)Math.PI / 2f, 0f, out float adultDown, out float adultForward);
            Assert.AreEqual(0f, childDown, 0.00001f);
            Assert.AreEqual(0f, adultDown, 0.00001f);
            Assert.AreEqual(newborn.GripReach, childForward, 0.00001f);
            Assert.AreEqual(adult.GripReach, adultForward, 0.00001f);
        }

        [Test]
        public void CheckpointRestoresSeededMatureBodyIntoTheKernelAndReadsLegacySaves()
        {
            var population = PopulationConfig.CreateDefault();
            PersonSpec son = population.Find("son");
            var state = AgentPersistentState.CreateNew(son);
            state.Physiology.AgeDays = 3.82f;
            state.Physiology.RecomputeGrowth();
            var restored = AgentPersistentState.FromJson(state.ToJson(), false);
            var legacy = state.ToData();
            legacy.Remove("anatomyVersion");
            var previousFormat = AgentPersistentState.FromJson(MiniJson.Stringify(legacy), false);
            var world = WorldSimulation.Create(population, QualityPreset.Phone, 7, spec => spec.Id == son.Id ? restored : null);
            SimChild child = world.Find(son.Id);
            float age = WorldSimulation.AnatomyAge(state.Physiology.AgeDays);
            Assert.AreSame(restored, child.State);
            Assert.AreEqual(state.Physiology.AgeDays, child.Body.AgeDays);
            Assert.AreEqual(state.Anatomy.AtAge(age), child.State.Anatomy.AtAge(age));
            Assert.AreEqual(previousFormat.Anatomy.AtAge(age), child.State.Anatomy.AtAge(age));
            Assert.AreEqual(state.Anatomy.NewbornHeight, world.ResetChild(son.Id).State.Anatomy.AtAge(0).Height);
            Assert.AreEqual(0f, child.Body.AgeDays);
        }
    }

    public class PilotLibraryArchiveTests
    {
        string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "dreamer-archive-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test]
        public void LibrariesExposeRealHistoryAndNavigateAcrossShelves()
        {
            var archive = new PilotLibraryArchive(_root, reserve: 0);
            PilotVolume volume = archive.Capture(12, true, true);
            var acquired = archive.Search(volume.Id, LibraryShelf.Knowledge);
            var hypotheses = archive.Search(volume.Id, LibraryShelf.Possibility, "hypothesis");
            var teacher = archive.Search(volume.Id, LibraryShelf.LivedMemory, "teacher");
            Assert.IsNotEmpty(acquired);
            Assert.AreEqual(1, hypotheses.Count);
            Assert.AreEqual(1, teacher.Count);
            StringAssert.Contains("probabilityOfEffect", archive.Read(volume.Id, acquired[0].Id));

            LibraryBook hypothesis = hypotheses[0];
            LibraryBook replay = archive.GetBook(volume.Id, hypothesis.Links[0]);
            StringAssert.StartsWith("Replay", replay.Title);
            Assert.AreEqual(LibraryShelf.LivedMemory, replay.Shelf);
            StringAssert.StartsWith("Probe", archive.ReferencedBy(volume.Id, hypothesis.Id)[0].Title);
            Assert.AreEqual(LatchRoomSimulation.TeacherTick, teacher[0].Tick);

            PilotVolume empty = archive.Capture(13, true, true, 0);
            Assert.Throws<KeyNotFoundException>(() => archive.Read(empty.Id, teacher[0].Id));
            Assert.AreEqual(PilotLibraryArchive.PageSize, archive.Search(volume.Id, LibraryShelf.LivedMemory).Count);
            Assert.IsNotEmpty(archive.Search(volume.Id, LibraryShelf.LivedMemory, after: 40));
        }

        [Test]
        public void RestorationReplaysTheSameStateAndContinuesAfterBrowsing()
        {
            var archive = new PilotLibraryArchive(_root, reserve: 0);
            PilotVolume volume = archive.Capture(12, true, true, LatchRoomSimulation.WakeTick);
            var restored = archive.Restore(volume.Id);
            Assert.AreEqual(LatchRoomSimulation.WakeTick, restored.TickCount);
            foreach (LibraryBook book in archive.Search(volume.Id, LibraryShelf.Knowledge)) archive.Read(volume.Id, book.Id);
            restored.RunTicks(LatchRoomSimulation.EndTick);
            var original = new LatchRoomSimulation(12, true, true);
            original.RunTicks(LatchRoomSimulation.EndTick);
            CollectionAssert.AreEqual(original.Trace, restored.Trace);
            CollectionAssert.AreEqual(original.LivedMemory, restored.LivedMemory);
        }

        [Test]
        public void DuplicateBodiesUseOneBlobAndRejectedCapturePreservesPriorRecords()
        {
            var archive = new PilotLibraryArchive(_root, reserve: 0);
            PilotVolume first = archive.Capture(50, false, false, 1);
            LibraryStorage before = archive.Storage();
            Assert.AreEqual(first.Id, archive.Capture(50, false, false, 1).Id);
            archive.Capture(51, false, false, 1);
            LibraryStorage shared = archive.Storage();
            Assert.AreEqual(before.Blobs, shared.Blobs);
            Assert.AreEqual(before.Books * 2, shared.Books);

            var full = new PilotLibraryArchive(_root, shared.PhysicalBytes, 0);
            Assert.Throws<IOException>(() => full.Capture(52, true, true));
            Assert.AreEqual(shared.PhysicalBytes, full.Storage().PhysicalBytes);
            Assert.IsNotEmpty(full.Read(first.Id, 1));
        }

        [Test]
        public void InterruptedCatalogIsInvisibleAndCorruptedBodiesReportFailure()
        {
            var archive = new PilotLibraryArchive(_root, reserve: 0);
            PilotVolume volume = archive.Capture(1, false, false, 1);
            File.WriteAllText(Path.Combine(_root, "volumes", "interrupted.pending"), "incomplete");
            Assert.AreEqual(1, archive.Volumes().Count);
            foreach (string blob in Directory.GetFiles(Path.Combine(_root, "blobs")))
                File.WriteAllText(blob, "bad gzip");
            Assert.Throws<InvalidDataException>(() => archive.Read(volume.Id, 1));
        }
    }

    public class DiscoveryRoomTests
    {
        [Test]
        public void FixedTicksPreserveQuestionsAcrossNightAndKeepProbesOutOfTraining()
        {
            var room = new DiscoveryRoom(14, 9, true, true);
            room.RunTicks(LatchRoomSimulation.NightTick);
            var question = room.Questions[0];
            int evidenceBeforeSleep = question.Evidence.Count;
            room.RunTicks(LatchRoomSimulation.WakeTick - LatchRoomSimulation.NightTick);
            Assert.AreSame(question, room.Questions[0]);
            Assert.AreEqual(evidenceBeforeSleep, question.Evidence.Count);

            while (room.TickCount < DiscoveryRoom.EndTick - 1) room.RunTicks(1);
            Assert.AreEqual(18, room.Attempts.Count);
            Assert.IsNull(room.Transferred);
            bool followedRehearsal = false;
            foreach (DiscoveryAttempt attempt in room.Attempts)
            {
                Assert.AreNotEqual(DiscoveryRoom.HeldOutCue, attempt.Cue);
                if (!attempt.ReplaySource.HasValue) continue;
                var remembered = room.Attempts[attempt.ReplaySource.Value - 1];
                Assert.Less(remembered.Tick, LatchRoomSimulation.NightTick);
                Assert.Greater(attempt.Tick, LatchRoomSimulation.WakeTick);
                Assert.AreEqual(remembered.Control, attempt.Control);
                Assert.AreEqual(remembered.Cue, attempt.Cue);
                Assert.AreNotEqual(remembered.Movement, attempt.Movement);
                followedRehearsal = true;
            }
            Assert.IsTrue(followedRehearsal);
            room.RunTicks(1);
            Assert.IsNotNull(room.Retained);
            Assert.IsNotNull(room.Transferred);
            Assert.AreEqual(18, room.Attempts.Count);
        }

        [Test]
        public void BatchedRunsMatchAndAblationsKeepTheSameOpportunities()
        {
            var full = new DiscoveryRoom(51, 8, true, true);
            var batched = new DiscoveryRoom(51, 8, true, true);
            var baseline = new DiscoveryRoom(51, 8, false, false);
            full.RunTicks(DiscoveryRoom.EndTick);
            baseline.RunTicks(DiscoveryRoom.EndTick);
            while (batched.TickCount < DiscoveryRoom.EndTick) batched.RunTicks(37);

            CollectionAssert.AreEqual(full.Attempts, batched.Attempts);
            Assert.AreEqual(full.Transferred, batched.Transferred);
            Assert.AreEqual(full.Attempts.Count, baseline.Attempts.Count);
            for (int i = 0; i < full.Attempts.Count; i++)
            {
                var a = full.Attempts[i];
                var b = baseline.Attempts[i];
                Assert.AreEqual(a.Tick, b.Tick);
                Assert.AreEqual(a.Cue, b.Cue);
                if (a.Control == b.Control && a.Movement == b.Movement) Assert.AreEqual(a.Effect, b.Effect);
            }
        }

        [Test]
        public void MaximumTrainingBudgetKeepsProbabilitiesFinite()
        {
            var room = new DiscoveryRoom(75, DiscoveryRoom.MaximumAttemptsPerDay, false, false);
            room.RunTicks(DiscoveryRoom.EndTick);
            Assert.AreEqual(2 * DiscoveryRoom.MaximumAttemptsPerDay, room.Attempts.Count);
            foreach (DiscoveryQuestion question in room.Questions)
            {
                double total = question.NoiseProbability;
                for (int model = 0; model < DiscoveryQuestion.MechanismCount; model++)
                    total += question.MechanismProbability(model);
                Assert.AreEqual(1d, total, 1e-12);
            }
        }
    }

    public class LatchRoomTests
    {
        [Test]
        public void GidbFrozenForecastRecordsExperienceWithoutUsingIt()
        {
            const InquiryAccess full = InquiryAccess.Learning | InquiryAccess.Mentorship |
                InquiryAccess.Reflection | InquiryAccess.Retrieval;
            var learned = new LatchRoomSimulation(12, full);
            var frozen = new LatchRoomSimulation(12, full & ~InquiryAccess.Learning);
            learned.RunTicks(LatchRoomSimulation.EndTick);
            frozen.RunTicks(LatchRoomSimulation.EndTick);

            var learnedActions = learned.Trace.Where(evt => evt.Kind == RoomEventKind.Action).ToArray();
            var frozenActions = frozen.Trace.Where(evt => evt.Kind == RoomEventKind.Action).ToArray();
            Assert.AreEqual(learnedActions.Length, frozenActions.Length);
            Assert.AreEqual(learnedActions[0].Action, frozenActions[0].Action);
            Assert.IsTrue(frozenActions.All(evt => evt.Prediction == .5f));
            Assert.IsTrue(learnedActions.Any(evt => evt.Prediction != .5f));
            Assert.IsTrue(frozen.InquiryHistory.Beliefs.Values.Any(record =>
                record.Source == "inquiry-firsthand-outcome"));
            Assert.IsTrue(learned.InquiryHistory.Beliefs.Values.Any(record =>
                record.Source == "inquiry-observed-demonstration"));
            Assert.IsTrue(learned.InquiryHistory.Beliefs.Values.Any(record =>
                record.Source == "library-II-room-reflection"));
            Assert.IsFalse(frozen.InquiryHistory.Beliefs.Values.Any(record =>
                record.Source == "library-II-room-reflection"));

            var transfer = learnedActions.Single(evt => evt.Transfer);
            Assert.AreEqual(3, transfer.Position);
            var record = learned.InquiryHistory.GetOrNull($"room:prediction:{transfer.Id}");
            StringAssert.Contains("inquiry:Latch:", record.Appendices[0].Evidence);
        }

        [Test]
        public void SameSeedAndSettingsProduceIdenticalTraceInDifferentBatches()
        {
            var whole = new LatchRoomSimulation(12, true, true);
            var batched = new LatchRoomSimulation(12, true, true);
            whole.RunTicks(LatchRoomSimulation.EndTick);
            while (batched.TickCount < LatchRoomSimulation.EndTick) batched.RunTicks(17);
            batched.RunTicks(17);

            Assert.AreEqual(whole.TickCount, batched.TickCount);
            Assert.AreEqual(whole.Trace, batched.Trace);
            Assert.AreEqual(whole.LivedMemory, batched.LivedMemory);
        }

        [Test]
        public void DreamComesFromOwnFeedbackAndNextDayProbeTestsIt()
        {
            var room = new LatchRoomSimulation(12, true, true);
            room.RunTicks(LatchRoomSimulation.NightTick);
            int wakingMemories = room.LivedMemory.Count;
            room.RunTicks(LatchRoomSimulation.WakeTick - LatchRoomSimulation.NightTick);

            Assert.AreEqual(wakingMemories, room.LivedMemory.Count);
            RoomEvent idea = Find(room.Trace, RoomEventKind.Hypothesis);
            RoomEvent replay = room.Trace[idea.ParentId.Value - 1];
            RoomEvent memory = room.Trace[replay.ParentId.Value - 1];
            RoomEvent feedback = room.Trace[memory.ParentId.Value - 1];
            Assert.AreEqual(RoomEventKind.Feedback, feedback.Kind);
            Assert.AreEqual(RoomEventKind.Memory, memory.Kind);
            Assert.Less(memory.Tick, LatchRoomSimulation.NightTick);
            Assert.AreNotEqual(memory.Action, idea.Action);

            room.RunTicks(LatchRoomSimulation.EndTick - LatchRoomSimulation.WakeTick);
            RoomEvent probe = Find(room.Trace, RoomEventKind.Probe);
            Assert.AreEqual(idea.Id, probe.ParentId);
            Assert.AreEqual(idea.Action, probe.Action);
            Assert.AreEqual(LatchRoomSimulation.WakeTick, probe.Tick);
            Assert.IsTrue(room.LivedMemory[room.LivedMemory.Count - 1].Transfer);
        }

        [Test]
        public void ExperimentalSwitchesChangePolicyWithoutChangingOpportunitiesOrDemonstration()
        {
            var baseline = new LatchRoomSimulation(12, false, false);
            var integrated = new LatchRoomSimulation(12, true, true);
            baseline.RunTicks(LatchRoomSimulation.EndTick);
            integrated.RunTicks(LatchRoomSimulation.EndTick);

            Assert.AreEqual(baseline.LivedMemory.Count, integrated.LivedMemory.Count);
            foreach (RoomEvent entry in baseline.Trace)
            {
                Assert.AreNotEqual(RoomEventKind.Question, entry.Kind);
                Assert.AreNotEqual(RoomEventKind.Hypothesis, entry.Kind);
            }
            Assert.AreEqual(1, Find(integrated.Trace, RoomEventKind.Question).Tick);
            RoomEvent baselineTeacher = Find(baseline.Trace, RoomEventKind.TeacherDemonstration);
            RoomEvent integratedTeacher = Find(integrated.Trace, RoomEventKind.TeacherDemonstration);
            Assert.AreEqual(baselineTeacher.Tick, integratedTeacher.Tick);
            Assert.AreEqual(baselineTeacher.Action, integratedTeacher.Action);
            Assert.AreEqual(baselineTeacher.Effect, integratedTeacher.Effect);
        }

        static RoomEvent Find(IReadOnlyList<RoomEvent> trace, RoomEventKind kind)
        {
            foreach (RoomEvent entry in trace)
                if (entry.Kind == kind) return entry;
            throw new AssertionException("Missing room event " + kind);
        }
    }

    public class SeedAndAtlasTests
    {
        [Test]
        public void SameSeed_SameNumbers()
        {
            var a = new SeededRandom(42);
            var b = new SeededRandom(42);
            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual(a.NextFloat(), b.NextFloat());
            }
            Assert.AreNotEqual(new SeededRandom(1).NextFloat(), new SeededRandom(2).NextFloat());
        }

        [Test]
        public void Atlas_DependsOnBirthSeed_AndCoordinateLandsInside()
        {
            PossibilityAtlas a = PossibilityAtlas.FromBirth(7);
            PossibilityAtlas b = PossibilityAtlas.FromBirth(7);
            PossibilityAtlas c = PossibilityAtlas.FromBirth(8);
            Assert.AreEqual(a.Options.Count, b.Options.Count);
            for (int i = 0; i < a.Options.Count; i++)
            {
                Assert.AreEqual(a.Options[i].Predicate, b.Options[i].Predicate);
                Assert.AreEqual(a.Options[i].Thinkable, b.Options[i].Thinkable);
            }
            Assert.IsTrue(a.Allows("color:Red"));
            DecisionCoordinate coord = a.Coordinate("color:Red", 0.25f);
            Assert.GreaterOrEqual(coord.Index, 0);
            Assert.AreEqual("color:Red", a.Options[coord.Index].Predicate);
            bool differ = false;
            for (int i = 0; i < a.Options.Count; i++)
            {
                if (a.Options[i].Thinkable != c.Options[i].Thinkable || Math.Abs(a.Options[i].Weight - c.Options[i].Weight) > 0.0001f)
                {
                    differ = true;
                    break;
                }
            }
            Assert.IsTrue(differ);
        }
    }

    public class LibraryTests
    {
        [Test]
        public void Beliefs_AreAmended_NeverDeleted()
        {
            var lib = new LibraryThree();
            lib.Observe("color:Red", true, 1, "touched obj-1", "lived-experience");
            int afterFirst = lib.Count;
            int apps = lib.AppendixCount;
            Assert.AreEqual(1, afterFirst);
            Assert.GreaterOrEqual(apps, 1);
            for (int i = 0; i < 12; i++)
            {
                lib.Observe("color:Red", i > 6, i + 2, "again", "lived-experience");
            }
            lib.Observe("shape:Cube", false, 20, "cube was safe", "lived-experience");
            Assert.GreaterOrEqual(lib.Count, afterFirst);
            Assert.IsNotNull(lib.GetOrNull("color:Red"));
            Assert.Greater(lib.AppendixCount, apps);
            bool amended = false;
            foreach (AppendixEntry entry in lib.GetOrNull("color:Red").Appendices)
            {
                if (entry.OldStatement.Length > 0 && entry.OldStatement != entry.NewStatement)
                {
                    amended = true;
                }
            }
            Assert.IsTrue(amended);
        }

        [Test]
        public void Library_RoundTrips_ThroughJson()
        {
            var lib = new LibraryThree();
            lib.Observe("mark:Spot", true, 3, "spot stung", "lived-experience");
            lib.Observe("mark:Spot", true, 4, "spot stung again", "lived-experience");
            string json = lib.ToJson();
            LibraryThree copy = LibraryThree.FromJson(json);
            Assert.AreEqual(lib.Count, copy.Count);
            BeliefRecord original = lib.GetOrNull("mark:Spot");
            BeliefRecord loaded = copy.GetOrNull("mark:Spot");
            Assert.AreEqual(original.Statement, loaded.Statement);
            Assert.AreEqual(original.Appendices.Count, loaded.Appendices.Count);
            Assert.AreEqual(original.Appendices[0].Evidence, loaded.Appendices[0].Evidence);
            Assert.AreEqual(original.Confidence, loaded.Confidence, 0.0001f);
        }

        [Test]
        public void StatisticalPrior_IsBetweenZeroAndOne_AndHookIsSeparate()
        {
            var stats = new StatisticalLibraryOne();
            var obj = new ObjectInstance { Id = "obj-1", Color = "Red", Shape = "Sphere", Mark = "Spot" };
            float prior = stats.PriorHarm(obj);
            Assert.Greater(prior, 0f);
            Assert.Less(prior, 1f);
            var hook = new LlmLibraryOneHook();
            Assert.AreEqual("llm-hook", hook.Name);
            Assert.Throws<InvalidOperationException>(delegate { hook.PriorHarm(obj); });
            hook.Transport = delegate { return "0.25"; };
            Assert.AreEqual(0.25f, hook.PriorHarm(obj), 0.0001f);
        }
    }

    public class ExperimentTests
    {
        [Test]
        public void FullMind_BecomesMoreAccurate_ThanPriorOnly()
        {
            var experiment = new BeliefExperiment();
            ExperimentReport report = experiment.Run(ExperimentConfig.Standard());
            float priorBefore = report.MeanAccuracy(MindCondition.LibraryOneOnly, 20, 40);
            float fullBefore = report.MeanAccuracy(MindCondition.Full, 20, 40);
            float priorAfter = report.MeanAccuracy(MindCondition.LibraryOneOnly, 60, 80);
            float fullAfter = report.MeanAccuracy(MindCondition.Full, 60, 80);
            Assert.Greater(fullBefore, priorBefore + 0.04f);
            Assert.Greater(fullAfter, priorAfter + 0.08f);
            Assert.IsTrue(report.Verdict().StartsWith("SUPPORTS"));
        }

        [Test]
        public void RuleShift_ProducesAmendments_AndInstanceCanOverrideCategory()
        {
            var world = new HiddenRuleWorld { ShiftAt = 40 };
            var mind = new AgentMind(3, MindCondition.Full);
            List<ObjectInstance> pool = HiddenRuleWorld.StandardPool();
            var rng = new SeededRandom(3);
            for (int t = 0; t < 70; t++)
            {
                mind.Encounter(pool[rng.NextInt(pool.Count)], t, world);
            }
            int flips = 0;
            foreach (BeliefRecord belief in mind.Library.All())
            {
                for (int i = 0; i < belief.Appendices.Count; i++)
                {
                    AppendixEntry entry = belief.Appendices[i];
                    if (entry.Timestamp >= 40 && entry.OldStatement.Length > 0 && entry.OldStatement != entry.NewStatement)
                    {
                        flips++;
                    }
                }
            }
            Assert.Greater(flips, 0);
            Assert.Greater(mind.Library.Count, 0);

            var particular = new AgentMind(9, MindCondition.Full);
            var exception = new ObjectInstance { Id = "obj-11", Color = "Blue", Shape = "Sphere", Mark = "None" };
            var ordinary = new ObjectInstance { Id = "obj-3", Color = "Blue", Shape = "Sphere", Mark = "None" };
            for (int t = 0; t < 8; t++)
            {
                particular.Encounter(exception, t, world);
                particular.Encounter(ordinary, t, world);
            }
            TrialDecision againEx = particular.Encounter(exception, 8, world);
            TrialDecision againOrd = particular.Encounter(ordinary, 9, world);
            Assert.AreNotEqual(againEx.PredictedHarm, againOrd.PredictedHarm);
            Assert.IsTrue(againEx.Hypothesis.StartsWith("object:"));
        }

        [Test]
        public void Conditions_A_And_B_DoNotAccumulateBeliefs()
        {
            var world = new HiddenRuleWorld();
            var pool = HiddenRuleWorld.StandardPool();
            var a = new AgentMind(1, MindCondition.LibraryOneOnly);
            var b = new AgentMind(1, MindCondition.LibraryOneAndTwo);
            for (int t = 0; t < 15; t++)
            {
                a.Encounter(pool[t % pool.Count], t, world);
                b.Encounter(pool[t % pool.Count], t, world);
            }
            Assert.AreEqual(0, a.Library.Count);
            Assert.AreEqual(0, b.Library.Count);
        }
    }

    public class EmotionTests
    {
        [Test]
        public void Emotions_MoveContinuously_Blend_AndDecay()
        {
            var mood = new EmotionState(4);
            float start = mood.Curiosity;
            mood.Excite(0.9f, 0f, 0f, 0f, 0f);
            mood.Tick(0.05f);
            float nudged = mood.Curiosity;
            Assert.Greater(nudged, start);
            Assert.Less(nudged - start, 0.2f);
            mood.Tick(0.25f);
            Assert.Greater(mood.Curiosity, nudged);
            Assert.Less(mood.Curiosity, 0.98f);
            mood.Settle(3f);
            Assert.Greater(mood.Curiosity, 0.65f);
            mood.Excite(0.4f, 0f, 0f, 0.85f, 0f);
            mood.Settle(1.2f);
            Assert.Greater(mood.Curiosity, 0.45f);
            Assert.Greater(mood.FearOfFalling, 0.45f);
            mood.Settle(40f);
            Assert.Less(mood.FearOfFalling, 0.35f);
        }

        [Test]
        public void Exploration_ScalesWithCuriosity_NotASwitch()
        {
            float low = EmotionState.ExplorationFrom(0.2f, 0.15f, 0.1f);
            float mid = EmotionState.ExplorationFrom(0.55f, 0.15f, 0.1f);
            float high = EmotionState.ExplorationFrom(0.9f, 0.15f, 0.1f);
            Assert.Greater(mid, low + 0.05f);
            Assert.Greater(high, mid + 0.05f);
            var mood = new EmotionState();
            mood.Rest();
            float before = mood.Exploration;
            mood.Excite(0.4f, 0f, 0f, 0f, 0f);
            mood.Settle(1.2f);
            Assert.Greater(mood.Exploration, before);
            Assert.AreEqual(
                EmotionState.ExplorationFrom(mood.Curiosity, mood.FearOfFalling, mood.Fatigue),
                mood.Exploration,
                0.0001f);
        }
    }

    public class SocietyTests
    {
        [Test]
        public void DefaultPopulation_IsPaired_Sexed_AndHierarchical()
        {
            PopulationConfig pop = PopulationConfig.CreateDefault();
            Assert.IsTrue(pop.IsHousehold);
            Assert.AreEqual(2, pop.BabyCount);
            Assert.AreEqual(2, pop.MentorCount);
            Assert.AreEqual("Father", pop.Find("father").DisplayName);
            Assert.AreEqual("Mother", pop.Find("mother").DisplayName);
            Assert.AreEqual("Son", pop.Find("son").DisplayName);
            Assert.AreEqual("Daughter", pop.Find("daughter").DisplayName);
            Assert.IsTrue(pop.Find("father").IsLeader && pop.Find("father").Sex == Sex.Male);
            Assert.IsTrue(pop.Find("mother").IsLeader && pop.Find("mother").Sex == Sex.Female);
            Assert.AreEqual(GroupStyle.Household, pop.Find("father").Style);
            PersonSpec son = pop.Find("son");
            PersonSpec daughter = pop.Find("daughter");
            Assert.AreEqual("father", pop.PrimaryRoleModel(son).Id);
            Assert.AreEqual("mother", pop.PrimaryRoleModel(daughter).Id);
            Assert.Greater(SocialAttention.RoleModelWeight(son, pop.Find("father")), SocialAttention.RoleModelWeight(son, pop.Find("mother")));
            Assert.Greater(SocialAttention.RoleModelWeight(son, pop.Find("mother")), SocialAttention.RoleModelWeight(son, daughter));
            Assert.Greater(SocialAttention.RoleModelWeight(daughter, pop.Find("mother")), SocialAttention.RoleModelWeight(daughter, pop.Find("father")));
            Assert.AreEqual(SocialAttention.BondCouple(), 0.9f, 0.001f);
            Assert.Greater(SocialAttention.BondParentChild(son, pop.Find("father")), SocialAttention.BondParentChild(son, pop.Find("mother")));
            string renamed = "{\"members\":[{\"id\":\"father\",\"name\":\"Father\"},{\"id\":\"mother\",\"name\":\"Mother\"},{\"id\":\"son\",\"name\":\"Son\"},{\"id\":\"daughter\",\"name\":\"Daughter\"}]}";
            PopulationConfig loaded = PopulationConfig.FromJson(renamed);
            Assert.AreEqual("Daughter", loaded.Find("daughter").DisplayName);
            Assert.AreEqual(FamilyRoutine.Bedtime, PopulationConfig.RoutineAt(40f, 52f, 36f));
            Assert.AreEqual(FamilyRoutine.Play, PopulationConfig.RoutineAt(10f, 52f, 36f));
        }

        [Test]
        public void UnequalCounts_AreRejected()
        {
            PopulationConfig pop = PopulationConfig.CreateDefault();
            pop.People.RemoveAt(pop.People.Count - 1);
            Assert.Throws<InvalidOperationException>(delegate { pop.Validate(); });
        }

        [Test]
        public void Looks_AreDistinct_AndLeadersStandOut()
        {
            List<AppearanceProfile> looks = AppearanceCatalog.Defaults(PopulationConfig.CreateDefault());
            Assert.AreEqual(4, looks.Count);
            var cloth = new HashSet<string>();
            foreach (AppearanceProfile look in looks)
            {
                cloth.Add(look.Cloth);
                Assert.IsFalse(string.IsNullOrEmpty(look.HairStyle));
                if (look.IsLeader)
                {
                    Assert.AreEqual("circlet", look.Marker);
                    Assert.Greater(look.Height, 1.05f);
                }
            }
            Assert.GreaterOrEqual(cloth.Count, 3);
            List<AppearanceProfile> loaded = AppearanceCatalog.FromJson(AppearanceCatalog.ToJson(looks));
            Assert.AreEqual("Mother", loaded.Find(delegate (AppearanceProfile p) { return p.Id == "mother"; }).DisplayName);
            Assert.IsTrue(loaded.Find(delegate (AppearanceProfile p) { return p.Id == "father"; }).IsLeader);
            Assert.IsTrue(loaded.Find(delegate (AppearanceProfile p) { return p.Id == "mother"; }).IsLeader);
        }
    }

    public class BodyTests
    {
        [Test]
        public void Walking_Improves_AndDiffersBySeed()
        {
            var a = new WalkLearner(1);
            var b = new WalkLearner(2);
            float start = a.InitialDistance;
            a.Practice(30, 1f, new SeededRandom(99), null, 0f);
            Assert.Greater(a.BestDistance, start + 0.4f);
            Assert.AreNotEqual(a.Signature(), b.Signature());
            a.Babble(new SeededRandom(5), 4);
            Assert.Greater(a.Memory.Count, 4);
            int before = a.Memory.GetOrNull("rom:leftHip").Appendices.Count;
            a.Memory.NoteRange("rom:leftHip", -1.4f, 1.4f, 2, "wider reach");
            Assert.GreaterOrEqual(a.Memory.Count, before);
            Assert.IsNotNull(a.Memory.GetOrNull("rom:leftHip"));
            Assert.Greater(a.Memory.GetOrNull("rom:leftHip").Appendices.Count, before);
        }

        [Test]
        public void Imitation_UsesObservedAngles_AndMovesTowardThem()
        {
            PoseTrace trace = MentorMotion.Record("father", "walk", 1.2f, 0.1f, 3);
            Assert.Greater(trace.Frames.Count, 4);
            Assert.IsNull(trace.GetType().GetField("Style"));
            var baby = new WalkLearner(11);
            var mapper = new PoseMapper(11);
            PoseTrace seen = mapper.MapTrace(trace);
            float before = baby.Similarity(seen);
            baby.BlendToward(seen, 0.95f);
            float after = baby.Similarity(seen);
            Assert.Greater(after, before + 0.05f);
        }
    }

    public class WetwareTests
    {
        [Test]
        public void Hebbian_AndLif_Respond()
        {
            var hebb = new HebbianWetware(3, 2, 5);
            WetwareSnapshot before = hebb.Snapshot();
            hebb.Step(0.1f, new[] { 1f, 0.2f, -0.4f });
            hebb.ApplyPlasticity(1f);
            WetwareSnapshot after = hebb.Snapshot();
            bool changed = false;
            for (int i = 0; i < before.Weights.Length; i++)
            {
                if (Math.Abs(before.Weights[i] - after.Weights[i]) > 0.000001f) changed = true;
            }
            Assert.IsTrue(changed);
            float[] rates = hebb.Readout();
            Assert.AreEqual(2, rates.Length);

            var lif = new LeakyIntegrateFireWetware(4, 5);
            bool spiked = false;
            for (int i = 0; i < 30; i++)
            {
                lif.Step(0.01f, new[] { 1f, 1f, 1f });
                float[] spikes = lif.Readout();
                for (int s = 0; s < spikes.Length; s++) if (spikes[s] > 0.5f) spiked = true;
            }
            Assert.IsTrue(spiked);
        }

        [Test]
        public void ReplayFile_ReadsRows()
        {
            string csv = "t,n0,n1,n2,n3,s0,s1,s2,s3\n0,0.1,0.2,0.3,0.4,0,1,0,0\n0.1,0.5,0.6,0.7,0.8,1,0,0,0\n";
            var replay = new ReplayFileWetware();
            replay.LoadText(csv);
            float[] first = replay.Readout();
            Assert.AreEqual(0.1f, first[0], 0.0001f);
            replay.Step(0.01f, null);
            Assert.AreEqual(0.5f, replay.Readout()[0], 0.0001f);
        }
    }

    public class VisionAndGrowthTests
    {
        [Test]
        public void NativeMotionAuditFlagsPoseVelocityAndAttachmentChanges()
        {
            var origin = System.Numerics.Vector3.Zero;
            var linear = new System.Numerics.Vector3(.4f, 0f, 0f);
            var identity = System.Numerics.Quaternion.Identity;
            var initial = new HouseholdBodyState(origin, identity, linear, origin, false, false);
            var small = new HouseholdBodyState(linear * .02f, new System.Numerics.Quaternion(0, 0, 0, -1f),
                linear, origin, false, false);
            Assert.AreEqual(NativeMotionChange.None, NativeMotionCheck.Compare(initial, small, .02f, 4, 4));
            var jump = new HouseholdBodyState(linear * 10f,
                System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, 2f),
                linear * 12f, System.Numerics.Vector3.UnitY * 16f, false, false);
            Assert.AreEqual(NativeMotionChange.Position | NativeMotionChange.Rotation |
                NativeMotionChange.LinearVelocity | NativeMotionChange.AngularVelocity | NativeMotionChange.Attachment,
                NativeMotionCheck.Compare(initial, jump, .02f, 4, 7));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(5)]
        [TestCase(10)]
        [TestCase(25)]
        [TestCase(50)]
        [TestCase(1000)]
        public void NativeClockWaitsForFixedPhysicsAndBoundsUnservedWork(int requested)
        {
            var clock = new TimeGovernor { TargetScale = requested };
            int consumed = 0;
            for (int i = 0; i < 100; i++)
            {
                consumed += clock.PlanNative(.02f, WorldSimulation.Dt, .02f);
                Assert.AreEqual(0, clock.PlanNative(0f, WorldSimulation.Dt, 0f));
            }
            Assert.AreEqual(40, consumed);
            Assert.AreEqual(0, clock.PlanNative(100f, WorldSimulation.Dt, 0f));
            Assert.LessOrEqual(clock.Accumulator, .1f);
        }

        [Test]
        public void StereoMeasuresDepthAndWithholdsItForOccludedOrMisalignedViews()
        {
            var frame = new BinocularVision();
            var near = StereoTexture(6);
            frame.Observe(near.Left, near.Right, .06f, 25f, true);
            int center = BinocularVision.Height / 2 * BinocularVision.Width + BinocularVision.Width / 2;
            Assert.AreEqual(6f, frame.Disparity[center]);
            Assert.AreEqual(.25f, frame.Depth[center], 1e-4);
            Assert.Greater(frame.Confidence[center], 0);
            var far = StereoTexture(2);
            frame.Observe(far.Left, far.Right, .06f, 25f, true);
            Assert.AreEqual(.75f, frame.Depth[center], 1e-4);
            frame.Observe(near.Left, new byte[near.Right.Length], .06f, 25f, true);
            Assert.AreEqual(0f, frame.Depth[center]);
            Assert.AreEqual(near.Left[center * 4], frame.Fused[center * 4]);
            frame.Observe(near.Left, near.Right, .06f, 25f, false);
            Assert.AreEqual(0f, frame.FusionConfidence);
            Assert.IsTrue(frame.HasUnfusedViews);
        }

        [Test]
        public void LearnedAccommodationRetainsMoreNearImageContrastThanFixedGaze()
        {
            var frame = new BinocularVision();
            var sample = StereoTexture(6);
            frame.Observe(sample.Left, sample.Right, .06f, 25f, true);
            var fixedGaze = new OcularState { Mode = OcularMode.Fixed };
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 5);
            var adaptive = world.Find("son").State.Ocular = new OcularState();
            for (int tick = 1; tick <= 40; tick++)
            {
                adaptive.Observe(frame, Array.Empty<CameraWorldModel.ImageTrack>());
                adaptive.Step(tick, 7, false, 0f, 0f, 36f, 4f / 3f, .06f);
                fixedGaze.Step(tick, 7, false, 0f, 0f, 36f, 4f / 3f, .06f);
            }
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint()).Find("son").State.Ocular;
            Assert.AreEqual(adaptive.FocusDiopters, restored.FocusDiopters);
            Assert.AreEqual(adaptive.LeftYaw, restored.LeftYaw);
            Assert.Greater(restored.LeftYaw - restored.RightYaw, 3f);
            var blurred = new byte[frame.Fused.Length];
            var adapted = new byte[frame.Fused.Length];
            frame.ApplyOptics(frame.Fused, blurred, fixedGaze, .7265f);
            frame.ApplyOptics(frame.Fused, adapted, restored, .7265f);
            int sharpnessFixed = 0, sharpnessAdapted = 0;
            for (int y = 13; y < 23; y++)
            for (int x = 18; x < 30; x++)
            {
                int i = (y * BinocularVision.Width + x) * 4;
                sharpnessFixed += Math.Abs(blurred[i] - blurred[i + 4]);
                sharpnessAdapted += Math.Abs(adapted[i] - adapted[i + 4]);
            }
            Assert.Greater(sharpnessAdapted, sharpnessFixed);
            float priorFocus = restored.FocusDiopters;
            restored.Step(41, 7, true, 0f, 0f, 36f, 4f / 3f, .06f);
            Assert.IsFalse(restored.LeftOpen);
            Assert.IsFalse(restored.RightOpen);
            Assert.AreEqual(priorFocus, restored.FocusDiopters);
        }

        static (byte[] Left, byte[] Right) StereoTexture(int disparity)
        {
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            var left = new byte[width * height * 4];
            var right = new byte[left.Length];
            var random = new Random(199);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                for (int c = 0; c < 3; c++) left[i + c] = (byte)random.Next(256);
                left[i + 3] = 255;
                if (x >= disparity) Array.Copy(left, i, right, i - disparity * 4, 4);
            }
            return (left, right);
        }

        [Test]
        public void LearnerSelectsAMonocularProbeAndComparesObservedDetailAfterReload()
        {
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            byte[] Scene(byte red, byte green)
            {
                var pixels = new byte[width * height * 4];
                for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                for (int y = 15; y < 21; y++)
                for (int x = 21; x < 27; x++)
                {
                    int i = (y * width + x) * 4;
                    pixels[i] = red;
                    pixels[i + 1] = pixels[i + 2] = green;
                }
                return pixels;
            }
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 5);
            var learner = sim.Find("son").State;
            learner.CameraModel = new CameraWorldModel();
            learner.Ocular = new OcularState();
            var retina = new BinocularVision();
            var binocular = Scene(180, 0);
            retina.Observe(binocular, binocular, .06f, 25f, false);
            int tick = 240;
            for (; tick <= 440 && learner.Ocular.MonocularProbeEye == 0; tick += 40)
            {
                learner.CameraModel.Observe(binocular, width, height, tick, retina);
                learner.Ocular.Observe(retina, learner.CameraModel.Tracks, binocular, tick, 7);
            }
            int eye = learner.Ocular.MonocularProbeEye;
            Assert.AreNotEqual(0, eye);
            var restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint()).Find("son").State;
            Assert.AreEqual(eye, restored.Ocular.MonocularProbeEye);
            Assert.AreEqual(eye > 0, restored.Ocular.RightOpen);
            Assert.AreEqual(eye < 0, restored.Ocular.LeftOpen);
            var monocular = Scene(205, 20);
            var shut = new byte[monocular.Length];
            retina.Observe(eye < 0 ? monocular : shut, eye > 0 ? monocular : shut, .06f, 25f, true);
            restored.CameraModel.Observe(monocular, width, height, tick, retina);
            restored.Ocular.Observe(retina, restored.CameraModel.Tracks, monocular, tick, 7);
            Assert.AreEqual(tick, restored.Ocular.LastMonocularComparisonTick);
            Assert.Greater(restored.Ocular.LastMonocularDetailChange.Value, 0f);
            Assert.Greater(eye * restored.Ocular.EyePreference, 0f);
            Assert.AreEqual(0, restored.Ocular.MonocularProbeEye);
        }

        [Test]
        public void SelfSelectedReachRevisesExpectationsAndRetainsSourceAfterRestore()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 5);
            var learner = sim.Find("son").State;
            learner.ReachModel = new DreamMachine.Mind.ReachSelfModel();
            learner.CameraModel = new CameraWorldModel();
            const int width = 32, height = 24;
            var frame = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int pixel = (y * width + x) * 4;
                frame[pixel] = x >= 12 && x < 20 && y >= 8 && y < 16 ? (byte)220 : (byte)30;
                frame[pixel + 3] = 255;
            }
            learner.CameraModel.Observe(frame, width, height, 10);
            Assert.IsNotEmpty(learner.CameraModel.Tracks);
            var image = learner.CameraModel.Tracks[0];
            var initial = learner.ReachModel.Predict(image);
            Assert.AreEqual(.5f, initial.Probability);

            var controlled = Miss(DreamMachine.Body.ManipulationInitiation.ControlledMotor);
            Assert.IsFalse(learner.ReachModel.Observe(learner.Library, initial, controlled, 0, 55));
            var miss = Miss(DreamMachine.Body.ManipulationInitiation.SelfInitiated);
            Assert.IsTrue(learner.ReachModel.Observe(learner.Library, initial, miss, 0, 55));
            Assert.IsFalse(learner.ReachModel.Observe(learner.Library, initial, miss, 0, 55));
            var revised = learner.ReachModel.Predict(image);
            Assert.Less(revised.Probability, initial.Probability);
            var touched = Miss(DreamMachine.Body.ManipulationInitiation.SelfInitiated);
            Assert.IsTrue(learner.ReachModel.Observe(learner.Library, revised, touched, 1, 110));
            Assert.AreEqual(.5f, learner.ReachModel.Predict(image).Probability);
            learner.ReachModel.Consolidate(learner.Library, 0, 120);

            var restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            var state = restored.Find("son").State;
            Assert.AreEqual(.5f, state.ReachModel.Predict(state.CameraModel.Tracks[0]).Probability);
            Assert.Less(state.ReachModel.Predict(state.CameraModel.Tracks[0]).Uncertainty, initial.Uncertainty);
            Assert.AreEqual("self-observed-native-reach", state.Library.GetOrNull($"reach-self:55:{image.Id}").Source);
            Assert.AreEqual("overnight-native-reach-review", state.Library.GetOrNull("reach-self:review:0").Source);
            Assert.IsNull(restored.Find("daughter").State.ReachModel);

            static DreamMachine.Body.HouseholdManipulation Miss(DreamMachine.Body.ManipulationInitiation source)
            {
                var action = new DreamMachine.Body.HouseholdManipulation(DreamMachine.Body.ManipulationIntent.Explore, source);
                action.Advance(2.2f, false, 0f, 0f, 0f, false, false, false, false, false);
                return action;
            }
        }

        [Test]
        public void PursuitRetainsMoreDetailOnAMovingPatternThanFixedGaze()
        {
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            var adaptive = new OcularState();
            var stationary = new OcularState { Mode = OcularMode.Fixed };
            var motion = new CameraWorldModel();
            var retina = new BinocularVision();
            var pixels = new byte[width * height * 4];
            var absent = new byte[pixels.Length];
            int tick = 0;
            for (int center = 22; center <= 40; center += 3)
            {
                Array.Clear(pixels, 0, pixels.Length);
                for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                for (int y = 15; y < 21; y++)
                for (int x = center - 2; x < center + 2; x++)
                    pixels[(y * width + x) * 4] = 230;
                tick += 20;
                retina.Observe(pixels, absent, .06f, 25f, true);
                motion.Observe(retina.Fused, width, height, tick, retina);
                adaptive.Observe(retina, motion.Tracks);
                for (int n = 1; n <= 12; n++)
                    adaptive.Step(tick + n, 7, false, 0f, 0f, 36f, 4f / 3f, .06f);
            }
            Assert.Greater(adaptive.LeftYaw, 22f);
            var nominal = new byte[pixels.Length];
            var tracking = new byte[pixels.Length];
            retina.ApplyOptics(retina.Fused, nominal, stationary, .7265f);
            retina.ApplyOptics(retina.Fused, tracking, adaptive, .7265f);
            Assert.IsTrue(BinocularVision.TryMeasureDetail(nominal, 40f / width, .5f, out float fixedDetail));
            Assert.IsTrue(BinocularVision.TryMeasureDetail(tracking, 40f / width, .5f, out float adaptiveDetail));
            Assert.Greater(adaptiveDetail, fixedDetail);
        }

        [Test]
        public void RgbTracksKeepUncertainIdentityAfterBriefOcclusionAndReload()
        {
            const int width = 32, height = 24;
            byte[] Frame(int redX)
            {
                var pixels = new byte[width * height * 4];
                for (int y = 7; y < 12; y++)
                {
                    for (int x = redX; redX > 0 && x < redX + 5; x++) pixels[(y * width + x) * 4] = 200;
                    for (int x = 22; x < 27; x++) pixels[(y * width + x) * 4 + 1] = 200;
                }
                return pixels;
            }
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 5);
            Assert.IsTrue(world.EnableHouseholdLife());
            var model = new CameraWorldModel();
            world.Find("son").State.CameraModel = model;
            model.Observe(Frame(5), width, height, 20);
            int id = model.Tracks.Single(x => x.Rgb == 0xC80000).Id;
            model.Observe(Frame(7), width, height, 40);
            Assert.Greater(model.Tracks.Single(x => x.Id == id).DxPerTick, 0f);
            model.Observe(Frame(-1), width, height, 60);
            Assert.AreEqual(1, model.Tracks.Single(x => x.Id == id).MissedViews);

            var loaded = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var restored = loaded.Find("son").State.CameraModel;
            Assert.IsNull(loaded.Find("daughter").State.CameraModel);
            var retained = restored.Tracks.Single(x => x.Id == id);
            Assert.AreEqual(20, retained.PredictionSourceTick);
            Assert.AreEqual(2f / width, retained.ImagePredictionError.Value, 1e-5f);
            restored.Observe(Frame(12), width, height, 80);
            var reacquired = restored.Tracks.Single(x => x.Rgb == 0xC80000);
            Assert.AreEqual(id, reacquired.Id);
            Assert.AreEqual(1, reacquired.Reappearances);
            Assert.AreEqual(40, reacquired.PredictionSourceTick);
            Assert.AreEqual(1f / width, reacquired.ImagePredictionError.Value, 1e-5f);
            Assert.Less(reacquired.Confidence, 1f);
            Assert.IsTrue(restored.TryImageOffset(id, restored.Tracks.Single(x => x.Rgb == 0x00C800).Id,
                out float dx, out float dy));
            Assert.Greater(dx, 0f);
            Assert.AreEqual(0f, dy, 1e-5f);
            Assert.IsFalse(loaded.GetInfantState("son").Milestones.Walking);
        }

        [Test]
        public void RgbReconstructionKeepsDreamEvidenceSeparateAcrossSaveAndReload()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 21);
            Assert.IsTrue(world.EnableHouseholdLife());
            var son = world.Find("son");
            var first = new byte[16 * 12 * 4];
            var second = new byte[first.Length];
            for (int i = 0; i < first.Length; i += 4)
            {
                first[i] = 160;
                second[i + 2] = 200;
            }
            DreamRecombinator.ObserveCamera(first, 16, 12, 20, 0, son.State.Observations, 12f);
            DreamRecombinator.ObserveCamera(second, 16, 12, 40, 0, son.State.Observations, 42f);
            Assert.AreEqual(24, son.State.Observations.Count);
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var learner = restored.Find("son");
            Assert.AreEqual(DreamRecombinator.CameraSource, learner.State.Observations[0].Source);
            restored.ConsolidateNightLearning();
            var dream = learner.State.Library.GetOrNull("dream:camera:day1");
            Assert.AreEqual("dream-rgb-reconstruction", dream.Source);
            StringAssert.Contains("#A00000@20", dream.Appendices[0].Evidence);
            StringAssert.Contains("#0000C8@40", dream.Appendices[0].Evidence);
            Assert.AreEqual("dream-hypothesis-unverified", learner.State.Library.GetOrNull("hyp:dream:camera:day1").Source);
            Assert.IsNull(restored.Find("daughter").State.Library.GetOrNull("dream:camera:day1"));
            Assert.AreEqual(24, learner.State.Observations.Count);
            byte[] reconstructed = DreamRecombinator.RenderCameraDream(dream);
            Assert.IsNotNull(reconstructed);
            Assert.AreEqual(200, reconstructed[2]);
            Assert.AreEqual(160, reconstructed[4 * 4]);
            Assert.IsFalse(restored.GetInfantState("son").Milestones.Walking);
            restored.ConsolidateNightLearning();
            Assert.AreEqual(1, dream.Appendices.Count);
            DreamRecombinator.ObserveCamera(first, 16, 12, 1060, 1, learner.State.Observations, 15f);
            DreamRecombinator.ObserveCamera(first, 16, 12, 1080, 1, learner.State.Observations, 36f);
            DreamRecombinator.CompareWakingCameraViews(learner.State.Observations, learner.State.Library, 1);
            var evidence = learner.State.Library.GetOrNull("wake:camera:day1");
            Assert.AreEqual("The waking views had similar colors", evidence.Statement);
            Assert.AreEqual("waking-rgb-viewpoint-observation", evidence.Source);
            StringAssert.Contains("headingDeltaDeg=21.0", evidence.Appendices[0].Evidence);
            Assert.AreEqual("dream-hypothesis-unverified", learner.State.Library.GetOrNull("hyp:dream:camera:day1").Source);
            Assert.IsFalse(restored.GetInfantState("son").Milestones.Walking);
        }

        [Test]
        public void MaskDecoder_FindsOneObject_AndDreamsOnlyReplayIt()
        {
            int w = 8, h = 6;
            var pixels = new byte[w * h * 4];
            for (int y = 1; y <= 3; y++)
            {
                for (int x = 2; x <= 5; x++) IdMaskDecoder.WriteId(pixels, w, x, y, 11);
            }
            List<MaskRegion> regions = IdMaskDecoder.Decode(pixels, w, h);
            Assert.AreEqual(1, regions.Count);
            Assert.AreEqual(11, regions[0].NumericId);
            Assert.AreEqual(2, regions[0].MinX);
            Assert.AreEqual(5, regions[0].MaxX);
            Assert.AreEqual(12, regions[0].PixelCount);

            var memory = new List<VisualObservation>
            {
                new VisualObservation { ObjectId = "obj-2", Color = "Blue", Shape = "Cube", WorldX = 1f, WorldZ = 2f },
                new VisualObservation { ObjectId = "obj-2", Color = "Blue", Shape = "Cube", WorldX = 1f, WorldZ = 2f },
                new VisualObservation { ObjectId = "obj-5", Color = "Green", Shape = "Capsule", WorldX = -1f, WorldZ = 0.5f }
            };
            List<DreamProp> dream = new DreamRecombinator().Remix(memory, new LibraryTwo(), new SeededRandom(2));
            Assert.AreEqual(2, dream.Count);
            foreach (DreamProp prop in dream)
            {
                Assert.IsTrue(prop.SourceObjectId == "obj-2" || prop.SourceObjectId == "obj-5");
            }
        }

        [Test]
        public void Nursery_GrowsOneModel_AndRoundTrips()
        {
            NurserySimulator nursery = NurserySimulator.Create(PopulationConfig.CreateDefault(), new NurseryOptions
            {
                WalkIterations = 6,
                ObjectEncounters = 2,
                PerformanceMode = true
            });
            nursery.RunDays(1);
            AgentPersistentState ada = nursery.Babies["daughter"];
            Assert.Greater(ada.Library.Count, 0);
            Assert.Greater(ada.Observations.Count, 0);
            Assert.Greater(nursery.Growth.Count, 0);
            Assert.AreEqual("awake", nursery.Growth[0].Phase);
            GrowthSample night = nursery.Growth[nursery.Growth.Count - 1];
            Assert.AreEqual("night", night.Phase);
            Assert.GreaterOrEqual(night.Curiosity, 0f);
            Assert.LessOrEqual(night.Curiosity, 1f);
            string json = ada.ToJson();
            AgentPersistentState loaded = AgentPersistentState.FromJson(json, true);
            Assert.AreEqual(ada.Generation + 1, loaded.Generation);
            Assert.AreEqual(ada.Walker.BestDistance, loaded.Walker.BestDistance, 0.0001f);
            Assert.AreEqual(ada.Walker.Genome[0], loaded.Walker.Genome[0], 0.0001f);
            Assert.AreEqual(ada.Library.Count, loaded.Library.Count);
            Assert.AreEqual(ada.Emotions.Curiosity, loaded.Emotions.Curiosity, 0.0001f);
            string dir = Path.Combine(Path.GetTempPath(), "dream-machine-tests");
            nursery.WriteGrowthCsv(Path.Combine(dir, "growth.csv"));
            string csv = File.ReadAllText(Path.Combine(dir, "growth.csv"));
            StringAssert.Contains("curiosity", csv);
            StringAssert.Contains("motor_distance", csv);
            StringAssert.Contains("sleep_pressure", csv);
        }
    }

    public class PhysiologyTests
    {
        [Test]
        public void SeededDials_ReflexDelay_Cardio_Energy_Hormones_AndGrowth()
        {
            var a = new PhysiologyState(4);
            var b = new PhysiologyState(4);
            var c = new PhysiologyState(9);
            Assert.AreEqual(a.RestingHeartRate, b.RestingHeartRate, 0.001f);
            Assert.AreNotEqual(a.RestingHeartRate, c.RestingHeartRate);
            float hr0 = a.HeartRate;
            float delay = a.NerveDelaySeconds;
            var input = new PhysInput
            {
                Pain = 1f,
                Arousal = 0.9f,
                Exertion = 0.8f,
                JointAngles = new float[] { 1.2f, 0f, 1.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f },
                Descending = new float[] { 0.2f, 0.2f, 0.2f, 0.2f }
            };
            a.Step(input, 0.02f, null);
            Assert.Less(a.FlexorDrive(), 0.2f);
            for (int i = 0; i < 8; i++) a.Step(input, 0.02f, null);
            Assert.Greater(a.FlexorDrive(), 0.4f);
            Assert.Greater(a.HeartRate, hr0 + 5f);
            float energy = a.Energy;
            for (int i = 0; i < 40; i++) a.Step(input, 0.05f, null);
            Assert.Less(a.Energy, energy);
            var bonded = new PhysInput { Eating = true, BondSameParent = 1f, BondOtherParent = 0.7f, BondSibling = 0.5f, CoupleWarmth = 0.9f };
            float energyBeforeEat = a.Energy;
            for (int i = 0; i < 25; i++) a.Step(bonded, 0.05f, null);
            Assert.Greater(a.Energy, energyBeforeEat);
            Assert.Greater(a.Oxytocin, 0.45f);
            var mood = new EmotionState(4);
            float fatigue = mood.Fatigue;
            var night = new PhysInput { Night = true, Smoke = 0.8f, Pain = 0.6f };
            for (int i = 0; i < 40; i++)
            {
                a.Step(night, 0.05f, mood);
                mood.Tick(0.05f);
            }
            Assert.Greater(a.Melatonin, 0.4f);
            Assert.Greater(a.Cortisol, 0.2f);
            Assert.Greater(mood.Fatigue, fatigue + 0.02f);
            Assert.Less(a.BreathingEfficiency, 0.6f);
            float babyHr = a.RestingHeartRate;
            float babyDelay = a.NerveDelaySeconds;
            float babyStrength = a.MuscleStrength;
            a.AgeDays = 40f;
            a.SetGeneration(3);
            Assert.Greater(a.Maturity, 0.8f);
            Assert.Less(a.RestingHeartRate, babyHr - 15f);
            Assert.Less(a.NerveDelaySeconds, babyDelay);
            Assert.Greater(a.MuscleStrength, babyStrength);
            Assert.AreEqual(delay > 0f, true);
            var memory = new MuscleMemoryLibrary();
            a.WriteRom(memory, 3);
            Assert.IsNotNull(memory.GetOrNull("rom:leftHip"));
        }
    }

    public class ElementTests
    {
        [Test]
        public void PhaseChanges_FireSpreads_WaterExtinguishes_SmokeRises()
        {
            var grid = new ElementGrid(8, 8);
            int ice = grid.Index(2, 2);
            grid.Ice[ice] = 1f;
            grid.Temperature[ice] = 15f;
            grid.Step(0.2f);
            Assert.Greater(grid.Water[ice], 0.1f);
            Assert.Less(grid.Ice[ice], 1f);
            grid.Water[ice] = 1f;
            grid.Temperature[ice] = 140f;
            grid.Step(0.2f);
            Assert.Greater(grid.Steam[ice], 0.05f);
            grid.Steam[ice] = 0.5f;
            grid.Temperature[ice] = 10f;
            grid.Step(0.2f);
            Assert.Less(grid.Steam[ice], 0.5f);

            int wood = grid.Index(5, 4);
            grid.Material[wood] = ElementGrid.Wood;
            grid.Fuel[wood] = 1.5f;
            grid.Temperature[wood] = 400f;
            grid.Burning[wood] = 1;
            grid.Material[wood + 1] = ElementGrid.Wood;
            grid.Fuel[wood + 1] = 1.2f;
            for (int i = 0; i < 40; i++) grid.Step(0.05f);
            Assert.Greater(grid.Temperature[wood + 1], 40f);
            Assert.Greater(grid.Smoke[wood], 0.01f);
            float smokeBelow = grid.Smoke[wood];
            int above = wood + grid.Width;
            grid.Smoke[above] = 0f;
            grid.Step(0.1f);
            Assert.Greater(grid.Smoke[above] + grid.Smoke[wood], smokeBelow * 0.2f);
            grid.Pour(wood, 0.8f);
            Assert.AreEqual(0, grid.Burning[wood]);
            grid.Fuel[wood + 1] = 1f;
            grid.Water[wood + 1] = 0.8f;
            grid.Temperature[wood + 1] = 500f;
            grid.Burning[wood + 1] = 0;
            grid.Step(0.05f);
            Assert.AreEqual(0, grid.Burning[wood + 1]);
        }
    }

    public class TimeFidelityTests
    {
        [Test]
        public void RunBudget_MeasuresTheWholeBatchAndPreservesTickState()
        {
            PopulationConfig population = PopulationConfig.CreateDefault();
            WorldSimulation budgeted = WorldSimulation.Create(population, QualityPreset.Laptop, 5);
            WorldSimulation replay = WorldSimulation.Create(population, QualityPreset.Laptop, 5);
            const double budgetMs = 20;
            const int hardCap = 100000;
            budgeted.RunTicks(256);
            replay.RunTicks(256);

            SimProfile profile = budgeted.RunBudget(hardCap, budgetMs, 0.016f, 1000f, false, 0f);

            Assert.Greater(profile.Ticks, 0);
            Assert.Less(profile.Ticks, hardCap);
            Assert.GreaterOrEqual(profile.Ticks / (double)profile.TicksPerSecond * 1000, budgetMs - 0.01);
            replay.RunTicks(profile.Ticks);
            Assert.AreEqual(replay.TickCount, budgeted.TickCount);
            Assert.AreEqual(replay.StateHash(), budgeted.StateHash());
        }

        [Test]
        public void FastForward_MatchesOneByOne_AndJumpIsJustMoreTicks()
        {
            PopulationConfig pop = PopulationConfig.CreateDefault();
            WorldSimulation one = WorldSimulation.Create(pop, QualityPreset.Phone, 5);
            WorldSimulation fast = WorldSimulation.Create(pop, QualityPreset.Phone, 5);
            one.RunTicks(96);
            int left = 96;
            while (left > 0)
            {
                int batch = left > 17 ? 17 : left;
                fast.RunTicks(batch);
                left -= batch;
            }
            Assert.AreEqual(one.TickCount, fast.TickCount);
            Assert.AreEqual(96, one.TickCount);
            Assert.AreEqual(one.StateHash(), fast.StateHash());
            Assert.Greater(one.MinAgeDays(), 0f);
            Assert.AreEqual(one.Children[0].Body.HeartRate, fast.Children[0].Body.HeartRate, 0.001f);

            WorldSimulation jumped = WorldSimulation.Create(pop, QualityPreset.Phone, 5);
            WorldSimulation manual = WorldSimulation.Create(pop, QualityPreset.Phone, 5);
            float goal = WorldSimulation.AgeOf(LifeStage.Toddler);
            int guard = 0;
            while (manual.MinAgeDays() < goal && guard < 20000)
            {
                manual.Tick();
                guard++;
            }
            int ran = 0;
            while (jumped.MinAgeDays() < goal && ran < 20000)
            {
                ran += jumped.RunUntilAge(goal, 13);
            }
            Assert.AreEqual(manual.TickCount, jumped.TickCount);
            Assert.AreEqual(manual.StateHash(), jumped.StateHash());
            Assert.GreaterOrEqual(jumped.MinAgeDays(), goal);
            TimeGovernor gov = new TimeGovernor();
            gov.TargetScale = 1000f;
            int planned = gov.Plan(0.016f, WorldSimulation.Dt, 64);
            Assert.LessOrEqual(planned, 64);
            Assert.Greater(planned, 1);
        }
    }

#if UNITY_EDITOR
    public class DreamMachineSceneTests
    {
        [Test]
        public void MainCamera_HasNormalizedRotationInEditMode()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/DreamMachine.unity");
            try
            {
                var camera = Array.Find(scene.GetRootGameObjects(), root => root.CompareTag("MainCamera"));
                Assert.IsNotNull(camera);
                Assert.IsNotNull(camera.GetComponent<UnityEngine.Camera>());
                var rotation = camera.transform.localRotation;
                Assert.AreEqual(1f, UnityEngine.Quaternion.Dot(rotation, rotation), 0.000001f);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
#endif

    public class MiniJsonTests
    {
        [Test]
        public void NestedJson_RoundTrips()
        {
            var data = new Dictionary<string, object>
            {
                { "name", "Ada \"bee\"" },
                { "n", 3 },
                { "ok", true },
                { "values", new List<object> { 1.5d, "x" } }
            };
            object parsed = MiniJson.Parse(MiniJson.Stringify(data));
            var back = MiniJson.AsObject(parsed);
            Assert.AreEqual("Ada \"bee\"", MiniJson.AsString(back["name"]));
            Assert.AreEqual(3, MiniJson.AsInt(back["n"]));
            Assert.IsTrue(MiniJson.AsBool(back["ok"]));
            Assert.AreEqual(1.5d, MiniJson.AsDouble(MiniJson.AsArray(back["values"])[0]), 0.0001d);
        }
    }
}
