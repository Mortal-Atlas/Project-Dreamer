using System;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ActiveTeachingAndLanguageTests
    {
        static WorldSimulation CreateWorld(int seed = 41)
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, seed);
            Assert.IsTrue(sim.EnableHouseholdLife());
            return sim;
        }

        [Test]
        public void MatchedSomaticFeedbackChangesGripAndDreamWithoutChangingPhysicalEvidence()
        {
            var world = CreateWorld();
            var learner = world.Find("son").State;
            var percept = new ObjectPercept(ObjectSenses.Visual, new SensoryFeatureCue(.27f, .61f, .64f, .22f, .63f),
                0f, 0f, 0f);
            for (int i = 0; i < 3; i++)
            {
                world.Tick();
                world.ObserveObjectAttention(FamilySeats.Son, 21, percept, .9f);
            }
            int site = SomaticSite.Skin(BodySegment.LeftHand, 3);
            long time = world.CoordinateMilliseconds;
            learner.Somatic = new SomaticField();
            Assert.IsTrue(learner.Somatic.Record(site, SomaticChannel.NormalForce, time, 5f, 0f, .04f, .8f, SomaticSource.PalmCollision));
            Assert.IsTrue(learner.Somatic.Record(site, SomaticChannel.ShearForce, time, .5f, 0f, .04f, .8f, SomaticSource.PalmCollision));
            Assert.IsTrue(world.ObserveObjectTouch(FamilySeats.Son, 21, BodySegment.LeftHand, 5f, .04f,
                System.Numerics.Vector3.Zero, assisted: false, patch: 3));
            var snapshot = world.CaptureCheckpoint();
            var enabledWorld = WorldSimulation.RestoreCheckpoint(snapshot);
            var ablatedWorld = WorldSimulation.RestoreCheckpoint(snapshot);
            var enabled = enabledWorld.Find("son").State;
            var ablated = ablatedWorld.Find("son").State;
            ablated.SomaticFeedbackEnabled = false;

            var active = enabledWorld.WorkshopGripCommand(FamilySeats.Son, BodySegment.LeftHand, 3, .60f);
            var control = ablatedWorld.WorkshopGripCommand(FamilySeats.Son, BodySegment.LeftHand, 3, .60f);
            Assert.AreEqual(.38f, active.Pressure, .0001f);
            Assert.AreEqual(.5f, active.SpeedScale, .0001f);
            Assert.AreEqual((.60f, 1f), control);
            Assert.AreEqual((.60f, 1f), enabled.Somatic.RegulateGrip(site, time + 101, .60f));

            var activeDream = MultimodalDreamBuilder.ConstructDreamSequence(enabled, 1, time + 250, recordIntoArchive: true);
            var controlDream = MultimodalDreamBuilder.ConstructDreamSequence(ablated, 1, time + 250, recordIntoArchive: true);
            Assert.IsTrue(activeDream.Frames.Exists(frame => frame.SourceMemoryIds.Contains(enabled.ObjectAttention.LastTouchEvidence)
                && frame.TactileSensation.Contains("reconstructed contact")));
            Assert.IsFalse(controlDream.Frames.Exists(frame => frame.TactileSensation.Contains("reconstructed contact")));
            Assert.IsNotEmpty(enabled.Somatic.Trace(site, SomaticChannel.NormalForce, SomaticOrigin.Imagined));
            Assert.IsEmpty(ablated.Somatic.Trace(site, SomaticChannel.NormalForce, SomaticOrigin.Imagined));
            Assert.AreEqual(5f, enabled.Somatic.Trace(site, SomaticChannel.NormalForce)[0].Value);
            Assert.AreEqual(5f, ablated.Somatic.Trace(site, SomaticChannel.NormalForce)[0].Value);
        }

        [Test]
        public void MatchedDreamContactReplayChangesProvenanceButPreservesWakingPhysicalEvidence()
        {
            const int seat = FamilySeats.Son;
            var world = CreateWorld();
            var learner = world.Find("son").State;
            learner.Somatic ??= new SomaticField();
            var colors = new[] { new SensoryFeatureCue(.50f, .22f, .40f, .27f, .55f), new SensoryFeatureCue(.25f, .47f, .61f, .28f, .45f) };
            var hands = new[] { BodySegment.LeftHand, BodySegment.RightHand };
            var sites = new[] { SomaticSite.Skin(hands[0], 1), SomaticSite.Skin(hands[1], 2) };
            var ids = new string[2];
            var heldOut = new[]
            {
                new ObjectPercept(ObjectSenses.Visual | ObjectSenses.Touch, new SensoryFeatureCue(.52f, .25f, .44f, .31f, .51f), 0f, .18f, 0f),
                new ObjectPercept(ObjectSenses.Visual | ObjectSenses.Touch, new SensoryFeatureCue(.22f, .50f, .63f, .32f, .44f), 0f, .77f, 0f)
            };
            for (int i = 0; i < hands.Length; i++)
            {
                var tactile = new ObjectPercept(ObjectSenses.Visual | ObjectSenses.Touch, colors[i], 0f, i == 0 ? .20f : .80f, 0f);
                for (int tick = 0; tick < 3; tick++)
                {
                    world.Tick();
                    world.ObserveObjectAttention(seat, 21 + i, tactile, .9f);
                }
                float force = 2f + 2f * i;
                Assert.IsTrue(learner.Somatic.Record(sites[i], SomaticChannel.NormalForce, world.CoordinateMilliseconds,
                    force, 0f, .04f, .9f, SomaticSource.PalmCollision));
                Assert.IsTrue(world.ObserveObjectTouch(seat, 21 + i, hands[i], force, .04f, default, assisted: true, patch: i + 1));
                ids[i] = learner.ObjectAttention.LastTouchEvidence;
                var prior = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, tactile);
                Assert.IsTrue(world.ObserveObjectEffect(seat, 21 + i, ObjectTrial.ResistAppliedImpulse, tactile, i == 1, .9f, prior, assisted: true));
            }
            for (int trial = 0; trial < 10; trial++)
            {
                int category = trial % 2;
                var percept = new ObjectPercept(ObjectSenses.Visual | ObjectSenses.Touch, colors[category],
                    0f, category == 0 ? .20f : .80f, 0f);
                for (int sample = 0; sample < 3; sample++)
                {
                    world.Tick();
                    world.ObserveObjectAttention(seat, 30 + trial, percept, .9f);
                }
                var prior = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, percept);
                Assert.IsTrue(world.ObserveObjectEffect(seat, 30 + trial, ObjectTrial.ResistAppliedImpulse,
                    percept, category == 1, .9f, prior, assisted: true));
            }
            var checkpoint = world.CaptureCheckpoint();
            TestContext.Out.WriteLine("condition,imagined_frames,physics_left_n,physics_right_n,waking_forecast_a,waking_forecast_b,waking_choice");
            foreach (DreamContactReplay mode in new[] { DreamContactReplay.Relevant, DreamContactReplay.Shuffled, DreamContactReplay.Disabled })
            {
                var fork = WorldSimulation.RestoreCheckpoint(checkpoint);
                var individual = fork.Find("son").State;
                var dream = MultimodalDreamBuilder.ConstructDreamSequence(individual, 1, fork.CoordinateMilliseconds + 250,
                    contactReplay: mode);
                int imagined = 0;
                foreach (var frame in dream.Frames)
                {
                    if (!frame.TactileSensation.Contains("reconstructed contact")) continue;
                    imagined++;
                    int visual = System.Array.IndexOf(ids, frame.VisualEntities[0]);
                    Assert.GreaterOrEqual(visual, 0);
                    Assert.That(frame.SourceMemoryIds, Does.Contain(ids[mode == DreamContactReplay.Shuffled ? 1 - visual : visual]));
                }
                if (mode == DreamContactReplay.Disabled) Assert.Zero(imagined);
                else Assert.GreaterOrEqual(imagined, 2);
                for (int tick = 0; tick < 40; tick++) fork.Tick();
                float left = individual.Somatic.Trace(sites[0], SomaticChannel.NormalForce)[0].Value;
                float right = individual.Somatic.Trace(sites[1], SomaticChannel.NormalForce)[0].Value;
                Assert.AreEqual(2f, left);
                Assert.AreEqual(4f, right);
                Assert.AreEqual(0f, individual.Moisture.WetnessOf(hands[0]));
                Assert.AreEqual(0f, individual.Moisture.WetnessOf(hands[1]));
                float a = fork.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, heldOut[0]).Forecast;
                float b = fork.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, heldOut[1]).Forecast;
                int choice = fork.ChooseObjectForAction(seat, ObjectTrial.ResistAppliedImpulse, heldOut, out _, out _);
                TestContext.Out.WriteLine(FormattableString.Invariant($"{mode},{imagined},{left},{right},{a:R},{b:R},{choice}"));
            }
        }

        [Test]
        public void UnassistedObjectOutcomeSuppliesExpressiveEvidenceAcrossRestore()
        {
            var world = CreateWorld();
            const int seat = FamilySeats.Daughter;
            var percept = new ObjectPercept(ObjectSenses.Visual, new SensoryFeatureCue(.38f, .66f, .27f, .24f, .65f),
                0f, 0f, 0f);
            for (int i = 0; i < 3; i++)
            {
                world.Tick();
                world.ObserveObjectAttention(seat, 11, percept, .9f);
            }
            var before = world.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, percept);
            Assert.IsTrue(world.ObserveObjectEffect(seat, 11, ObjectTrial.LiftClearance, percept, false, .8f, before));
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var alice = restored.Find("daughter").State;
            string episode = alice.ObjectAttention.LastEffectEvidence;
            Assert.AreEqual(episode, alice.Intention.Source);
            Assert.AreEqual(episode, alice.Expression.SourceMemoryId);
            Assert.AreEqual("lived-object-outcome", alice.Library.GetOrNull(episode).Source);
            Assert.IsNull(restored.Find("son").State.Library.GetOrNull(episode));
            Assert.AreEqual(-before.Forecast, alice.ObjectAttention.LastOutcomeError);
            Assert.IsFalse(restored.ObserveObjectEffect(seat, 11, ObjectTrial.LiftClearance, percept, false, .8f, before));
            var after = restored.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, percept);
            Assert.AreEqual(1f / 3f, after.Forecast, .0001f);
            Assert.That(after.Supporting, Does.Contain("phase4:effects:object:LiftClearance:Visual"));
            alice.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            Assert.AreEqual(before.Forecast, restored.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, percept).Forecast);
        }

        [Test]
        public void SomaticStreamsRetainAnatomyAndOriginThroughBatchedCheckpointContinuation()
        {
            var world = CreateWorld();
            var child = world.Find("son");
            var field = child.State.Somatic = new SomaticField();
            int left = SomaticSite.Skin(BodySegment.LeftHand, 3);
            int right = SomaticSite.Skin(BodySegment.RightHand, 3);
            Assert.AreNotEqual(left, right);
            Assert.AreEqual("LeftHand patch 3", SomaticSite.Describe(left));
            for (int tick = 1; tick <= 40; tick++)
            {
                world.Tick();
                Assert.IsTrue(field.Record(left, SomaticChannel.NormalForce, world.CoordinateMilliseconds, tick * .1f,
                    0f, .02f, .9f, SomaticSource.PalmCollision));
            }
            Assert.IsFalse(field.Record(left, SomaticChannel.NormalForce, 50, 7f, 0f, .02f, 1f, SomaticSource.PalmCollision));
            Assert.AreEqual(24, field.Trace(left, SomaticChannel.NormalForce).Count);
            Assert.AreEqual(850L, field.Trace(left, SomaticChannel.NormalForce)[0].Milliseconds);
            Assert.AreEqual(0, field.Trace(right, SomaticChannel.NormalForce).Count);
            Assert.IsTrue(field.Record(right, SomaticChannel.Wetness, world.CoordinateMilliseconds, .8f, 0f, .3f, .5f,
                SomaticSource.Dream));
            Assert.IsTrue(field.Record(left, SomaticChannel.NormalForce, world.CoordinateMilliseconds, .4f, 0f, .3f, .5f,
                SomaticSource.Recall));
            Assert.AreEqual(0f, child.State.Moisture.WetnessOf(BodySegment.RightHand));
            Assert.AreEqual(0, field.Trace(right, SomaticChannel.Wetness).Count);
            Assert.AreEqual(1, field.Trace(right, SomaticChannel.Wetness, SomaticOrigin.Imagined).Count);
            byte[] checkpoint = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            CollectionAssert.AreEqual(checkpoint, restored.CaptureCheckpoint());
            var fixedStep = WorldSimulation.RestoreCheckpoint(checkpoint);
            for (int i = 0; i < 20; i++) fixedStep.Tick();
            restored.RunTicks(20);
            CollectionAssert.AreEqual(fixedStep.CaptureCheckpoint(), restored.CaptureCheckpoint());
            Assert.AreEqual(6, restored.Find("son").State.Somatic.Trace(SomaticSite.Heart, SomaticChannel.HeartRate).Count);
        }

        [Test]
        public void ObjectLearningRequiresSustainedAttentionAndPersistsItsGrounding()
        {
            var world = CreateWorld();
            int seat = FamilySeats.Son;
            var visual = new SensoryFeatureCue(.3f, .2f, .7f, .4f, .8f);
            var percept = new ObjectPercept(ObjectSenses.Visual, visual, .7f, .9f, .9f);
            Assert.AreEqual(0f, percept.Yield);
            Assert.AreEqual(0f, percept.Resonance);
            foreach (int track in new[] { 17, 18, 17, 18 })
            {
                world.Tick();
                Assert.IsFalse(world.ObserveObjectAttention(seat, track, percept, .85f));
            }
            var prediction = world.ForecastObjectEffect(seat, ObjectTrial.KeepDroppedItem, percept);
            Assert.IsFalse(world.ObserveObjectEffect(seat, 17, ObjectTrial.KeepDroppedItem, percept, true, .9f, prediction));
            Assert.IsFalse(world.ObserveObjectTouch(seat, 17, BodySegment.LeftHand, 2f, .04f,
                System.Numerics.Vector3.Zero, assisted: true));
            for (int sample = 0; sample < 3; sample++)
            {
                world.Tick();
                Assert.AreEqual(sample == 2, world.ObserveObjectAttention(seat, 17, percept, .85f));
                Assert.IsFalse(world.ObserveObjectAttention(seat, 17, percept, .85f));
            }
            Assert.AreEqual(17, world.Find("son").State.ObjectAttention.ReinspectionTarget(world.TickCount));
            Assert.AreEqual(-1, world.Find("son").State.ObjectAttention.ReinspectionTarget(world.TickCount + 37));
            var retinal = new BinocularVision();
            var tracks = new[]
            {
                GazeTrialTrack(17, .65f, .64f),
                GazeTrialTrack(18, .5f, .70f)
            };
            var eyes = new OcularState();
            eyes.Observe(retinal, tracks, reinspectionTarget: -1);
            Assert.AreEqual(18, eyes.FixatedTrack);
            eyes.Observe(retinal, tracks, reinspectionTarget: 17);
            Assert.AreEqual(17, eyes.FixatedTrack);
            typeof(CameraWorldModel.ImageTrack).GetProperty(nameof(CameraWorldModel.ImageTrack.MissedViews)).SetValue(tracks[0], 1);
            eyes.Observe(retinal, tracks, reinspectionTarget: 17);
            Assert.AreEqual(18, eyes.FixatedTrack);
            Assert.IsFalse(world.ObserveObjectTouch(seat, 17, BodySegment.LeftHand, 2f, .02f,
                System.Numerics.Vector3.Zero, assisted: true));
            Assert.IsTrue(world.ObserveObjectTouch(seat, 17, BodySegment.LeftHand, 2f, .04f,
                System.Numerics.Vector3.Zero, assisted: true));
            Assert.IsTrue(world.ObserveObjectEffect(seat, 17, ObjectTrial.KeepDroppedItem, percept, true, .9f, prediction));
            var snapshot = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(snapshot);
            var learner = restored.Find("son").State;
            Assert.AreEqual(1, learner.ObjectAttention.ObservedOutcomes);
            Assert.AreEqual(percept.Visual.ColorB, learner.ObjectAttention.Percept.Visual.ColorB);
            Assert.IsNotNull(learner.Library.GetOrNull(learner.ObjectAttention.LastEvidence));
            Assert.IsNotNull(learner.Library.GetOrNull($"object:touch:{restored.TickCount}"));
            Assert.AreEqual($"object:touch:{restored.TickCount}", learner.ObjectAttention.LastTouchEvidence);
            Assert.AreEqual(-1, learner.ObjectAttention.ReinspectionTarget(restored.TickCount));
            Assert.IsFalse(restored.ObserveObjectEffect(seat, 17, ObjectTrial.KeepDroppedItem, percept, true, .9f, prediction));
            CollectionAssert.AreEqual(snapshot, restored.CaptureCheckpoint());
            learner.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            Assert.IsFalse(restored.RecallObjectTouch(seat, percept));
            learner.LibraryMasks &= ~LibraryAblationMask.MaskLibraryThree;
            Assert.IsTrue(restored.RecallObjectTouch(seat, percept));
            int palmSite = SomaticSite.Skin(BodySegment.LeftHand);
            Assert.AreEqual(0, learner.Somatic.Trace(palmSite, SomaticChannel.NormalForce).Count);
            var replay = learner.Somatic.Trace(palmSite, SomaticChannel.NormalForce, SomaticOrigin.Remembered);
            Assert.AreEqual(.7f, replay[0].Value, .0001f);
            Assert.AreEqual(0f, learner.Moisture.WetnessOf(BodySegment.LeftHand));
        }

        [Test]
        public void TactileOrientationMovesAdaptiveEyesWithoutCreatingVisualEvidence()
        {
            var eyes = new OcularState();
            var control = new OcularState();
            for (int tick = 30; tick < 36; tick++)
            {
                eyes.Step(tick, 0, false, 0f, 0f, 35f, 1.33f, .04f, tactileView: (24f, -12f));
                control.Step(tick, 0, false, 0f, 0f, 35f, 1.33f, .04f);
            }
            Assert.Greater(eyes.LeftYaw - control.LeftYaw, 8f);
            Assert.Less(eyes.LeftPitch, -4f);
            Assert.AreEqual(-1, eyes.FixatedTrack);
            Assert.AreEqual(-1, eyes.FixationStartTick);
            Assert.AreEqual(0f, eyes.FixationConfidence);
            eyes.Step(36, 0, true, 0f, 0f, 35f, 1.33f, .04f, tactileView: (-24f, 12f));
            Assert.That(eyes.LeftPitch, Is.LessThan(-4f));
            Assert.IsFalse(eyes.LeftOpen);
        }

        [Test]
        public void CurrentRetinalRegionCanDisplaceAMissedTrackWithoutClaimingItsIdentity()
        {
            var camera = new CameraWorldModel();
            byte[] frame = MakeFrame(0);
            camera.Observe(frame, 48, 36, 0);
            Assert.AreEqual(CameraWorldModel.MaxTracks, camera.Tracks.Count);
            int removed = System.Linq.Enumerable.Single(camera.Tracks, t => t.X < .20f && t.Y < .35f).Id;
            camera.Observe(MakeFrame(1), 48, 36, 6);
            var appeared = System.Linq.Enumerable.Single(camera.Tracks, t => t.Y > .80f);
            Assert.That(appeared.Id, Is.GreaterThan(CameraWorldModel.MaxTracks));
            Assert.That(appeared.Id, Is.Not.EqualTo(removed));
            Assert.AreEqual(.30f, appeared.IdentityConfidence, .0001f);
            Assert.AreEqual(1f, appeared.SpatialSupport);
            Assert.IsNull(appeared.PredictionSourceTick);

            static byte[] MakeFrame(int phase)
            {
                var pixels = new byte[48 * 36 * 4];
                for (int i = 0; i < 8; i++)
                {
                    int x = i == 0 && phase == 1 ? 22 : 3 + (i % 4) * 11;
                    int y = i == 0 && phase == 1 ? 30 : 5 + i / 4 * 13;
                    for (int row = y; row < y + 4; row++)
                    for (int col = x; col < x + 4; col++)
                    {
                        int offset = (row * 48 + col) * 4;
                        pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = (byte)(85 + i * 20);
                        pixels[offset + 3] = 255;
                    }
                }
                return pixels;
            }
        }

        static CameraWorldModel.ImageTrack GazeTrialTrack(int id, float x, float confidence)
        {
            var track = new CameraWorldModel.ImageTrack();
            var type = typeof(CameraWorldModel.ImageTrack);
            type.GetProperty(nameof(track.Id)).SetValue(track, id);
            type.GetProperty(nameof(track.X)).SetValue(track, x);
            type.GetProperty(nameof(track.Y)).SetValue(track, .5f);
            type.GetProperty(nameof(track.Confidence)).SetValue(track, confidence);
            return track;
        }

        [Test]
        public void SharedParkWaveReversesTheCurrentAndWetSkinSurvivesRestore()
        {
            var world = CreateWorld();
            float depth = ParkEnvironment.WetDepth(0, .01f, 0, 0);
            Assert.Greater(depth, 0f);
            Assert.AreEqual(0f, ParkEnvironment.WetDepth(2f, .01f, 0, 0));
            var still = System.Numerics.Vector3.Zero;
            Assert.Greater(ParkEnvironment.WaterAcceleration(depth, ParkEnvironment.Flow(0, 0), still).Z, 0f);
            Assert.Less(ParkEnvironment.WaterAcceleration(depth, ParkEnvironment.Flow(0, MathF.PI / 2.7f), still).Z, 0f);
            var skin = world.Find("son").State.Moisture;
            for (int tick = 0; tick < 15; tick++) skin.Sample(BodySegment.LeftFoot, depth, 0f, .02f);
            var saved = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint()).Find("son").State.Moisture;
            Assert.AreEqual(skin.WetnessOf(BodySegment.LeftFoot), saved.WetnessOf(BodySegment.LeftFoot));
            Assert.AreEqual(0f, saved.WetnessOf(BodySegment.RightFoot));
            saved.Sample(BodySegment.LeftFoot, 0f, 1f, 1f);
            Assert.Less(saved.WetnessOf(BodySegment.LeftFoot), skin.WetnessOf(BodySegment.LeftFoot));
        }

        [Test]
        public void LifetimeConsolidatesEachLegacyPhysiologicalNightOnce()
        {
            var world = CreateWorld();
            world.EnableLifetimeDevelopment();
            for (int batch = 0; batch < 12 && world.DayIndex < 1; batch++) world.AdvanceLifetime(1, 160, 10000);
            Assert.AreEqual(1, world.DayIndex);
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            foreach (var learner in restored.Children)
            {
                Assert.AreEqual(1, learner.State.Dreams?.Episodes.Count);
                Assert.AreEqual(1, learner.State.Library.GetOrNull("sleep:consolidation")?.Appendices.Count);
            }
        }

        [Test]
        public void CompressedExperienceKeepsChronologicalAppendicesAndProtectedFailures()
        {
            var world = CreateWorld();
            world.EnableLifetimeDevelopment();
            var history = world.Find("son").State.Library;
            for (int i = 0; i < 30; i++)
                history.AppendExperience("lifetime:lesson:card", "Attended to a named demonstrated object",
                    $"household witness {i}, demonstration {i + 2}, mentor 0", .5f, i, "lifetime-witnessed-lesson");
            history.AppendExperience("failure", "Did not complete the attempt", "The unexpected surface defeated the grip",
                .8f, 31, "significant-failure");
            byte[] original = world.CaptureCheckpoint();
            foreach (var mode in new[] { ExperienceStorage.Selective, ExperienceStorage.Uniform })
            {
                byte[] stored = world.CaptureCheckpoint(mode);
                Assert.Less(stored.Length, original.Length);
                var restored = WorldSimulation.RestoreCheckpoint(stored);
                CollectionAssert.AreEqual(original, restored.CaptureCheckpoint());
            }
        }

        [Test]
        public void LifetimeBatchesPreserveTheFixedTickStateAndEducationCursor()
        {
            var world = CreateWorld();
            world.EnableLifetimeDevelopment();
            world.RunTicks(160);
            byte[] checkpoint = world.CaptureCheckpoint();
            var resumed = WorldSimulation.RestoreCheckpoint(checkpoint);
            Assert.AreEqual(world.Lifetime.WitnessedOpportunities, resumed.Lifetime.WitnessedOpportunities);
            CollectionAssert.AreEqual(checkpoint, resumed.CaptureCheckpoint());
            var batched = WorldSimulation.RestoreCheckpoint(checkpoint);
            world.RunTicks(43);
            int stepped = batched.AdvanceLifetime(world.DayIndex + 1, 43, 10000);
            Assert.AreEqual(43, stepped);
            CollectionAssert.AreEqual(world.CaptureCheckpoint(), batched.CaptureCheckpoint());
        }

        [Test]
        public void MentorFollowUpWaitsForNextDayAndDistinguishesRetentionFromNovelExemplars()
        {
            var world = CreateWorld();
            var learner = world.Find("son").State;
            learner.Education.ObserveTeaching("block", (int)HouseholdBody.BlockA, 0);
            Assert.AreEqual(0, learner.Education.CorrectRetention);
            Assert.IsFalse(learner.Education.ObserveAssessment(0, (int)HouseholdBody.BlockA, true));
            world.RunTicks((int)Math.Ceiling(WorldSimulation.DayLength / WorldSimulation.Dt) + 2);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var education = world.Find("son").State.Education;
            Assert.AreEqual(1, education.Exposures);
            Assert.IsTrue(education.ObserveAssessment(world.DayIndex, (int)HouseholdBody.BlockA, false));
            Assert.IsTrue(education.PracticeDue);
            Assert.AreEqual(1, education.RetentionChecks);
            Assert.AreEqual(0, education.CorrectRetention);
            education.ObserveTeaching("block", (int)HouseholdBody.BlockA, world.DayIndex);
            Assert.IsTrue(education.ObserveAssessment(world.DayIndex + 1, (int)HouseholdBody.BlockB, true));
            Assert.AreEqual(1, education.CorrectTransfer);
            Assert.AreEqual(0, education.CorrectRetention);
            Assert.IsFalse(education.PracticeDue);
            Assert.AreEqual(0, world.Find("daughter").State.Education.Exposures);
        }

        [Test]
        public void WakingMotionQuestionCanWaitAndSurviveAnInterruptedInvestigation()
        {
            var world = CreateWorld();
            var round = new SensoryFeatureCue(.4f, .7f, .1f, .3f, .93f);
            var flat = new SensoryFeatureCue(.4f, .7f, .1f, .3f, .12f);
            const int seat = FamilySeats.Son;
            world.ObserveReleaseMotion(seat, round, .25f, .9f);
            world.Tick();
            world.ObserveReleaseMotion(seat, flat, .03f, .25f);
            Assert.IsFalse(world.CanConsiderMotionInquiry(seat));
            world.ObserveReleaseMotion(seat, flat, .03f, .9f);
            Assert.IsTrue(world.CanConsiderMotionInquiry(seat));
            var learner = world.Find("son");
            learner.Body.Energy = .20f;
            Assert.AreEqual(-1, world.ChooseMotionInvestigation(seat, new[] { round, flat }, out _));
            Assert.AreEqual(InquiryProgress.Deferred, learner.State.MotionStudy.Progress);
            learner.Body.Energy = .90f;
            world.RunTicks(24);
            int selected = world.ChooseMotionInvestigation(seat, new[] { round, flat }, out var plan);
            Assert.GreaterOrEqual(selected, 0);
            world.BeginMotionInvestigation(seat, plan);
            Assert.AreEqual(InquiryProgress.Exploring, learner.State.MotionStudy.Progress);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            learner = world.Find("son");
            Assert.AreEqual(InquiryProgress.Deferred, learner.State.MotionStudy.Progress);
            Assert.AreEqual(1, learner.State.MotionStudy.Attempts);
            Assert.IsTrue(learner.State.MindCloud.Questions.Exists(q => q.Target == MotionInquiry.Topic && !q.Resolved));
            Assert.Greater(world.ForecastReleaseMotion(seat, round).Forecast, .5f);
            Assert.Less(world.ForecastReleaseMotion(seat, flat).Forecast, .5f);
        }

        [Test]
        public void DrawingPossibilityRemainsDistinctFromWakingMarksAndSurvivesRestore()
        {
            var world = CreateWorld(841);
            var green = new SensoryFeatureCue(.18f, .78f, .20f, .30f, .13f, salience: .98f);
            var scarlet = new SensoryFeatureCue(.81f, .23f, .15f, .55f, .87f, salience: .98f);
            world.ObserveExpressiveReferent(FamilySeats.Son, green, investigated: true);
            world.ObserveExpressiveReferent(FamilySeats.Son, scarlet, investigated: true);
            var state = world.Find("son").State;
            state.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            world.ObserveDrawingAffordance(FamilySeats.Son, true, true);
            Assert.AreEqual(SketchStage.Observing, state.Sketch.Stage);
            state.LibraryMasks &= ~LibraryAblationMask.MaskLibraryThree;
            world.ObserveDrawingAffordance(FamilySeats.Son, true, false);
            var sketch = state.Sketch;
            Assert.AreEqual(SketchStage.Imagining, sketch.Stage);
            Assert.AreEqual(0, sketch.Marks.Count);
            Assert.IsNull(state.Library.GetOrNull(sketch.IdeaId));
            Assert.IsNotNull(state.Library.GetOrNull(sketch.FirstSource));
            Assert.IsNotNull(state.Library.GetOrNull(sketch.SecondSource));
            var session = MultimodalDreamBuilder.BeginProgressiveDreamSession(state, 1, 1000L, false, null, 250L);
            Assert.IsTrue(MultimodalDreamBuilder.AdvanceProgressiveDreamSession(state, session, 1250L));
            Assert.IsTrue(MultimodalDreamBuilder.AdvanceProgressiveDreamSession(state, session, 1500L));
            Assert.AreEqual(0, sketch.Marks.Count);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            state = world.Find("son").State;
            sketch = state.Sketch;
            var dreamed = state.ActiveDreamSession.ConstructedFrames[1];
            Assert.AreEqual(sketch.Possibility, dreamed.ImaginedSketch);
            CollectionAssert.Contains(dreamed.SourceMemoryIds, sketch.FirstSource);
            CollectionAssert.Contains(dreamed.SourceMemoryIds, sketch.SecondSource);
            Assert.IsNull(state.Library.GetOrNull($"sketch:artifact:{sketch.ProposalTick}"));

            for (int t = 0; t < 24; t++)
            {
                world.ObserveDrawingAffordance(FamilySeats.Son, true, true);
                world.Tick();
            }
            Assert.Greater(sketch.Marks.Count, 0);
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var restoredSketch = restored.Find("son").State.Sketch;
            for (int t = 0; t < 100; t++)
            {
                world.ObserveDrawingAffordance(FamilySeats.Son, true, true);
                restored.ObserveDrawingAffordance(FamilySeats.Son, true, true);
                world.Tick();
                restored.Tick();
            }
            CollectionAssert.AreEqual(sketch.Marks, restoredSketch.Marks);
            Assert.AreEqual(SketchStage.Completed, restoredSketch.Stage);
            Assert.IsNotNull(restored.Find("son").State.Library.GetOrNull($"sketch:artifact:{sketch.ProposalTick}"));
        }

        [Test]
        public void IndependentIntentionWaitsForPeerAndSurvivesRestoration()
        {
            var world = CreateWorld();
            var cue = new SensoryFeatureCue(.72f, .22f, .12f, .32f, .08f);
            for (int i = 0; i < 4; i++)
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "luma", cue, loudness: .85f);
            world.RunTicks(45);
            Assert.IsTrue(world.ObserveExpressiveReferent(FamilySeats.Son, cue));
            Assert.AreEqual(0, world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                true, -.4f, 1.4f, .4f, 1.4f).Utterance, "A teaching observation alone must not form a spontaneous social intention.");
            Assert.IsTrue(world.ObserveExpressiveReferent(FamilySeats.Son, cue, investigated: true));
            Assert.AreEqual(0, world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                false, -.4f, 1.4f, .4f, 1.4f).Utterance);
            Assert.AreEqual(IntentSelection.Postponed, world.Find("son").State.Intention.Selection);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            world.RunTicks(8);
            var source = world.Find("son").State.Intention.Source;
            var emitted = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                true, -.4f, 1.4f, .4f, 1.4f);
            Assert.Greater(emitted.Utterance, 0);
            Assert.AreEqual(source, world.Find("son").State.Intention.Source);
            Assert.IsTrue(world.Find("son").State.Expression.PendingSpontaneous);
            Assert.AreEqual(1, world.Find("son").State.Intention.Emissions);
        }

        [TestCase(true, ResponseEvidence.NoObservedResponse)]
        [TestCase(false, ResponseEvidence.Unobservable)]
        public void ResponseWindowDistinguishesWatchedSilenceFromOcclusion(bool watches, ResponseEvidence expected)
        {
            var world = CreateWorld();
            var cue = new SensoryFeatureCue(.72f, .22f, .12f, .32f, .08f);
            for (int i = 0; i < 4; i++)
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "luma", cue, loudness: .85f);
            world.RunTicks(45);
            world.ObserveExpressiveReferent(FamilySeats.Son, cue, investigated: true);
            var emitted = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter, true, 0f, 1.4f, .4f, 1.4f);
            Assert.Greater(emitted.Utterance, 0);
            Assert.IsFalse(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, emitted.Utterance, cue));
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var sender = world.Find("son").State;
            while (world.TickCount < sender.Expression.ResponseDeadlineTick)
            {
                if (watches) world.ObserveExpressionAudience(FamilySeats.Son, FamilySeats.Daughter);
                world.Tick();
            }
            Assert.AreEqual(expected, sender.Expression.ResponseEvidence);
            Assert.AreEqual(0, sender.Expression.ReceivedFeedbackCount);
            Assert.AreEqual(watches ? 1 : 0, sender.Intention.Revisions);
            Assert.AreEqual(watches, sender.MindCloud.Questions.Exists(q => q.Trigger == "watched-without-visible-response"));
            Assert.IsFalse(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, emitted.Utterance, cue));
            int repairs = 0;
            for (int tick = 0; tick < 270; tick++)
            {
                var retry = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                    true, 0f, 1.4f, .4f, 1.4f);
                if (retry.Utterance > 0) repairs++;
                if (watches) world.ObserveExpressionAudience(FamilySeats.Son, FamilySeats.Daughter);
                world.Tick();
            }
            Assert.AreEqual(watches ? 1 : 0, repairs);
            Assert.AreEqual(watches ? 1 : 0, sender.Intention.Revisions);
        }

        [Test]
        public void VisualDeixisUsesArmAndCandidateGeometryAndAbstainsOnAmbiguity()
        {
            var origin = System.Numerics.Vector3.Zero;
            var hand = new System.Numerics.Vector3(.19f, -.04f, .08f);
            var target = new System.Numerics.Vector3(.25f, -.05f, .11f);
            var foil = new System.Numerics.Vector3(.08f, -.09f, .24f);
            Assert.AreEqual(1, VisualDeixis.Interpret(origin, hand, new[] { foil, target }));
            Assert.AreEqual(-1, VisualDeixis.Interpret(origin, hand, new[] { target, target }));
            Assert.AreEqual(-1, VisualDeixis.Interpret(origin, origin, new[] { foil, target }));
        }

        [Test]
        public void RecipientGroundingAndPendingFeedbackSurviveSeparateLearnerCheckpoints()
        {
            var world = CreateWorld();
            var target = new SensoryFeatureCue(.9f, .15f, .2f, .35f, .10f);
            var foil = new SensoryFeatureCue(.1f, .4f, .9f, .60f, .90f);
            var candidates = new[] { foil, target };
            for (int i = 0; i < 4; i++)
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "dax", target,
                    new[] { foil }, 0f, 1.5f, 0f, 1.4f);
            Assert.IsTrue(world.ObserveExpressiveReferent(FamilySeats.Son, target));
            world.RunTicks(25);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var unknown = world.OfferExpressionOpportunity(FamilySeats.Son, FamilySeats.Daughter,
                true, -.44f, 1.4f, .44f, 1.4f, respectTurn: false);
            Assert.Greater(unknown.HeardUnits, 0);
            Assert.AreEqual("", world.Conversation.LastUtterance.Text);
            Assert.IsFalse(world.InterpretExpression(unknown, candidates, out _, out _, out _));
            while (world.SimSeconds < unknown.AvailableAtSimSeconds) world.Tick();
            Assert.IsFalse(world.InterpretExpression(unknown, candidates, out _, out bool recognized, out _));
            Assert.IsFalse(recognized);

            for (int i = 0; i < 4; i++)
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Daughter,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "dax", target,
                    new[] { foil }, 0f, 1.5f, 0f, 1.4f);
            world.RunTicks(20);
            var known = world.OfferExpressionOpportunity(FamilySeats.Son, FamilySeats.Daughter,
                true, -.44f, 1.4f, .44f, 1.4f, respectTurn: false);
            while (world.SimSeconds < known.AvailableAtSimSeconds) world.Tick();
            Assert.IsTrue(world.InterpretExpression(known, candidates, out int selected, out _, out _));
            Assert.AreEqual(1, selected);

            // An intervening perception cannot silently become the earlier utterance's intended referent.
            world.ObserveExpressiveReferent(FamilySeats.Son, foil);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            Assert.IsTrue(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, known.Utterance, candidates[selected]));
            Assert.IsTrue(world.Find("son").State.Expression.LastAcknowledgement);
            Assert.IsFalse(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, known.Utterance, candidates[selected]));
        }

        [Test]
        public void ObservedMismatchSelectsIndependentlyLearnedPropertyAfterRestore()
        {
            var world = CreateWorld();
            var target = new SensoryFeatureCue(.9f, .12f, .1f, .44f, .91f, salience: .98f);
            var foil = new SensoryFeatureCue(.12f, .26f, .88f, .44f, .91f, salience: .98f);
            var redBlock = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .10f);
            var redOval = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .55f);
            for (int pass = 0; pass < 6; pass++)
            {
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "dax", target, loudness: .85f);
                world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Daughter, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "dax", foil, loudness: .85f);
                if (pass < 4)
                {
                    foreach (int seat in new[] { FamilySeats.Son, FamilySeats.Daughter })
                        world.SpeakHouseholdUtterance(FamilySeats.Father, seat, UtteranceKind.MentorToLearner,
                            SpeechProsody.Descriptive, "red", pass % 2 == 0 ? redBlock : redOval, loudness: .85f);
                }
                world.RunTicks(14);
            }
            world.ObserveExpressiveReferent(FamilySeats.Son, target, investigated: true);
            var first = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter, true, -.4f, 1.4f, .4f, 1.4f);
            Assert.Greater(first.Utterance, 0);
            var expression = world.Find("son").State.Expression;
            while (world.TickCount < expression.ResponseStartTick || world.SimSeconds < first.AvailableAtSimSeconds) world.Tick();
            var visible = new[] { foil, target };
            Assert.IsTrue(world.InterpretExpression(first, visible, out int selected, out _, out _));
            Assert.AreEqual(0, selected);
            Assert.IsTrue(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, first.Utterance, visible[selected]));

            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            expression = world.Find("son").State.Expression;
            Assert.AreEqual(ResponseEvidence.Different, expression.Reflection.Outcome);
            Assert.AreEqual(1, expression.Reflection.ScoredPredictions);
            Assert.IsNotNull(world.Find("son").State.Library.GetOrNull(expression.Reflection.Evidence));
            HeardExpression retry = default;
            for (int tick = 0; tick < 140 && retry.Utterance == 0; tick++)
            {
                retry = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter, true, -.4f, 1.4f, .4f, 1.4f);
                world.Tick();
            }
            Assert.Greater(retry.Utterance, 0);
            Assert.AreEqual(ExchangeStrategy.DescribeProperty, expression.Reflection.Strategy);
            while (world.TickCount < expression.ResponseStartTick || world.SimSeconds < retry.AvailableAtSimSeconds) world.Tick();
            Assert.IsTrue(world.InterpretExpression(retry, visible, out selected, out _, out _));
            Assert.AreEqual(1, selected);
            Assert.IsTrue(world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, retry.Utterance, visible[selected]));
            Assert.AreEqual(ResponseEvidence.Matching, expression.Reflection.Outcome);
            Assert.AreEqual(2, expression.Reflection.ScoredPredictions);
        }

        [Test]
        public void IndependentlyGroundedColorAndShapeSelectHeldOutCombination()
        {
            var world = CreateWorld();
            var redBlock = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .1f);
            var blueRound = new SensoryFeatureCue(.12f, .19f, .92f, .36f, .91f);
            var redRound = new SensoryFeatureCue(.9f, .12f, .1f, .36f, .91f);
            var redOval = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .55f);
            var greenRound = new SensoryFeatureCue(.14f, .88f, .13f, .36f, .91f);
            for (int i = 0; i < 4; i++)
            foreach (int seat in new[] { FamilySeats.Son, FamilySeats.Daughter })
            {
                world.SpeakHouseholdUtterance(FamilySeats.Father, seat, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "red", i % 2 == 0 ? redBlock : redOval, loudness: .85f);
                world.SpeakHouseholdUtterance(FamilySeats.Mother, seat, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "round", i % 2 == 0 ? blueRound : greenRound, loudness: .85f);
            }
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            uint[] heard = world.DeliverReferentPrompt(FamilySeats.Mother, FamilySeats.Son, "Find red round.",
                0f, 1.5f, 0f, 1.4f);
            var lexicon = world.Find("son").State.Lexicon;
            Assert.IsTrue(lexicon.TryChooseSpokenReferent(heard, new[] { redBlock, blueRound, redRound }, out int choice, out _, out _));
            Assert.AreEqual(2, choice);
            Assert.IsFalse(lexicon.TryChooseSpokenReferent(heard, new[] { redBlock, blueRound }, out _, out _, out _));
            Assert.IsTrue(world.ObserveExpressiveReferent(FamilySeats.Son, redRound));
            var composed = world.OfferExpressionOpportunity(FamilySeats.Son, FamilySeats.Daughter,
                true, -.44f, 1.4f, .44f, 1.4f, respectTurn: false);
            Assert.AreEqual(2, composed.HeardUnits);
            while (world.SimSeconds < composed.AvailableAtSimSeconds) world.Tick();
            Assert.IsTrue(world.InterpretExpression(composed, new[] { redBlock, blueRound, redRound },
                out int fromPeer, out _, out _));
            Assert.AreEqual(2, fromPeer);
        }

        [Test]
        public void MentorToMentorAndMentorToSquireConversationsTakeTurnsWithoutLeakingTranscripts()
        {
            var sim = CreateWorld();
            sim.RunTicks(160); // ~8 seconds awake daytime -> Merlin <-> Marie exchange

            Assert.GreaterOrEqual(sim.Conversation.MentorToMentorCount, 1);
            Assert.IsFalse(string.IsNullOrEmpty(sim.Conversation.LastUtterance.Text));

            var son = sim.Find("son");
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount,
                "Passive mentor-to-mentor speech alone must never grant learner vocabulary.");
            Assert.Greater(sim.Skeleton.Ears[FamilySeats.Son].Count, 0,
                "Learner ears should receive acoustic PhonemeEvents via occlusion gating.");

            // Direct mentor-to-Squire speech with joint attention vs attenuated occlusion
            var blockCue = new SensoryFeatureCue(0.75f, 0.25f, 0.20f, 0.35f, 0.10f);
            var utt = sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                UtteranceKind.MentorToLearner, SpeechProsody.Warm, "block",
                blockCue, null, speakerX: 0f, speakerZ: 1.5f, listenerX: -0.4f, listenerZ: 1.4f,
                hasJointAttention: true);

            Assert.AreEqual(1, sim.Conversation.MentorToLearnerCount);
            Assert.GreaterOrEqual(utt.Phonemes.Length, 3);
            Assert.GreaterOrEqual(utt.DurationSec, 0.50f);
        }

        [Test]
        public void AdultConversationUsesEachMeasuredListenerPosition()
        {
            var sim = CreateWorld();
            sim.Conversation.NativeSpeechPosition = seat => seat == FamilySeats.Daughter
                ? new System.Numerics.Vector2(100f, 100f)
                : new System.Numerics.Vector2(0f, 1f);
            sim.SimSeconds = 1f;
            sim.TickCount = 20;
            sim.Conversation.StepAutoConversation(sim, false);

            var son = sim.Skeleton.Ears[FamilySeats.Son];
            var daughter = sim.Skeleton.Ears[FamilySeats.Daughter];
            Assert.Greater(son.Count, 0);
            Assert.AreEqual(son.Count, daughter.Count);
            Assert.Greater(son.At(0).Level, .12f);
            Assert.Less(daughter.At(0).Level, .12f);
            Assert.AreEqual(son.At(0).Id, daughter.At(0).Id);
            Assert.AreEqual(0, sim.Find("son").State.Lexicon.VocabularyCount);
        }

        [Test]
        public void GroundedLanguageRequiresRepeatedCoOccurrenceRetainsAcrossSleepAndGeneralizes()
        {
            var sim = CreateWorld(73);
            var son = sim.Find("son");
            var blockCue = new SensoryFeatureCue(0.78f, 0.26f, 0.20f, 0.35f, 0.10f);
            var roundCue = new SensoryFeatureCue(0.90f, 0.78f, 0.32f, 0.30f, 0.92f);
            var distractors = new[] { roundCue };

            // Single and double exposures are NOT sufficient for vocabulary acquisition
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount, "1 exposure cannot grant word knowledge.");

            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount, "2 exposures cannot grant word knowledge.");

            // Without joint attention, exposure does not count toward grounded binding
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, hasJointAttention: false);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount);

            // 3rd & 4th grounded joint-attention exposures acquire "block" purely by phoneme signature + perceptual cue
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);

            Assert.GreaterOrEqual(son.State.Lexicon.VocabularyCount, 1);
            Assert.AreEqual(0, son.State.Lexicon.RetainedVocabularyCount,
                "Post-sleep retention cannot be marked verified before sleep + re-test.");

            // Sleep consolidation & checkpoint round-trip
            sim.ConsolidateNightLearning();
            byte[] snap = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(snap);
            SimChild restoredSon = restored.Find("son");
            Assert.GreaterOrEqual(restoredSon.State.Lexicon.VocabularyCount, 1);

            // Generalize to a novel boxy prop (different shade) vs a round distractor purely from perceptual similarity
            var novelYellowBlock = new SensoryFeatureCue(0.86f, 0.72f, 0.42f, 0.34f, 0.14f);
            var novelSphere = new SensoryFeatureCue(0.92f, 0.80f, 0.30f, 0.32f, 0.94f);
            var testSet = new[] { novelSphere, novelYellowBlock };
            uint blockSig = PhonemeWordCodec.ComputeWordSignature("block");

            Assert.IsTrue(restoredSon.State.Lexicon.VerifyPostSleepComprehension(blockSig, testSet, expectedIndex: 1));
            Assert.GreaterOrEqual(restoredSon.State.Lexicon.RetainedVocabularyCount, 1);
        }

        [Test]
        public void SleepRehearsesAcousticIdentityWithoutPromotingAnArchivedTranscript()
        {
            var world = CreateWorld();
            var child = world.Find("son");
            uint signature = PhonemeWordCodec.ComputeWordSignature("dax");
            var cue = new SensoryFeatureCue(.78f, .26f, .20f, .35f, .10f);
            for (int i = 0; i < 5; i++)
                child.State.Lexicon.ObserveGroundedUtterance(i, signature, .9f, cue, true,
                    debugHint: "archived mentor transcript");
            world.ConsolidateNightLearning();

            Assert.That(child.State.Lexicon.FindBySignature(signature).DebugHint,
                Is.EqualTo("archived mentor transcript"));
            var unit = child.State.LinguisticAtlas.Nodes[$"word:sig_{signature}"];
            Assert.That(unit.Label, Is.EqualTo($"sig_{signature}"));
            Assert.That(unit.Comprehension, Is.Zero);
            var memory = child.State.Library.GetOrNull($"lang:grounded:{signature}");
            Assert.That(memory.Statement, Does.Not.Contain("archived mentor transcript"));
            foreach (var appendix in memory.Appendices)
                Assert.That(appendix.Evidence, Does.Not.Contain("archived mentor transcript"));
        }

        [Test]
        public void LearnerSelfEvaluationImprovesStrategyAutonomouslyAndBeatsFrozenBaseline()
        {
            var adaptiveWorld = CreateWorld(91);
            var frozenWorld = CreateWorld(91);
            var adaptiveSon = adaptiveWorld.Find("son");
            var frozenSon = frozenWorld.Find("son");
            frozenSon.State.Competence.FrozenPolicy = true;

            for (int trial = 0; trial < 5; trial++)
            {
                bool adaptedSuccess = adaptiveSon.State.Competence.GripPressureOffset >= 0.12f;
                var outcomeA = adaptedSuccess ? ManipulationOutcome.Carried : ManipulationOutcome.Slipped;
                float progA = adaptedSuccess ? 0.90f : 0.25f;
                adaptiveWorld.RecordAutonomousLearnerOutcome("son", HouseholdBody.BlockA,
                    outcomeA, progA, adaptedSuccess ? 0.15f : 0.35f, 0.20f, isNovelObject: trial >= 3);

                // Frozen policy never raises grip pressure after slipping
                bool frozenSuccess = frozenSon.State.Competence.GripPressureOffset >= 0.12f;
                var outcomeF = frozenSuccess ? ManipulationOutcome.Carried : ManipulationOutcome.Slipped;
                frozenWorld.RecordAutonomousLearnerOutcome("son", HouseholdBody.BlockA,
                    outcomeF, frozenSuccess ? 0.90f : 0.25f, 0.35f, 0.20f, isNovelObject: trial >= 3);
            }

            Assert.Greater(adaptiveSon.State.Competence.GripPressureOffset, 0.10f);
            Assert.AreEqual(0f, frozenSon.State.Competence.GripPressureOffset, 1e-5f);
            Assert.Greater(adaptiveSon.State.Competence.RollingCompetence, frozenSon.State.Competence.RollingCompetence);
            Assert.Greater(adaptiveSon.State.Competence.NovelObjectSuccesses, 0);
            Assert.IsNotNull(adaptiveSon.State.Library.GetOrNull("learn:attempt:BlockA"));
        }

        [Test]
        public void AdaptiveMentorLearnsEffectiveStrategyPerLearnerAndRespectsRefusalAndAutonomy()
        {
            var sim = CreateWorld(55);
            int memIdx = FamilySeats.Mother * 2 + 0; // Marie teaching Arthur
            MentorTeachingMemory mem = sim.TeachingMemory[memIdx];

            // Repeated declines under GuidedScaffold shift mentor away from high-pressure scaffolding
            mem.RecordOutcome(TeachingStrategy.GuidedScaffold, engaged: false, succeeded: false, declined: true);
            mem.RecordOutcome(TeachingStrategy.GuidedScaffold, engaged: false, succeeded: false, declined: true);
            mem.RecordOutcome(TeachingStrategy.VisualDemo, engaged: true, succeeded: true, declined: false);
            mem.RecordOutcome(TeachingStrategy.VisualDemo, engaged: true, succeeded: true, declined: false);

            TeachingStrategy chosenCalm = mem.SelectStrategy(sim.TickCount + 10, learnerFatigue: 0.20f,
                learnerCuriosity: 0.80f, recentDecline: false);
            Assert.AreNotEqual(TeachingStrategy.GuidedScaffold, chosenCalm);
            Assert.Greater(mem.EffectivenessFor(TeachingStrategy.VisualDemo), mem.EffectivenessFor(TeachingStrategy.GuidedScaffold));

            // Recent decline or high fatigue immediately selects QuietIndependentSpace
            TeachingStrategy chosenTired = mem.SelectStrategy(sim.TickCount + 12, learnerFatigue: 0.80f,
                learnerCuriosity: 0.50f, recentDecline: false);
            Assert.AreEqual(TeachingStrategy.QuietIndependentSpace, chosenTired);

            // Autonomy cooldown blocks back-to-back intervention after finishing a session
            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"));
            session.RecordLearnerDecline();
            session.FinishSession(8.5f);
            Assert.IsFalse(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"),
                "Autonomy cooldown must block immediate back-to-back teaching intervention.");
        }

        [Test]
        public void LessonCompletionAloneNeverAwardsMotorOrLanguageCompetence()
        {
            var sim = CreateWorld(12);
            var infant = sim.GetInfantState("son");
            var son = sim.Find("son");

            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"));
            session.MarkDemoPhysicalContact();
            session.FinishSession(8f);

            Assert.IsFalse(infant.Milestones.ReachGrasp);
            Assert.AreEqual(0f, infant.Milestones.ReachGraspProgress, 1e-5f);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount);
            Assert.AreEqual(0, son.State.Competence.IndependentAttempts);

            // Controlled motor execution also never grants ReachGrasp milestone
            var controlled = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.ControlledMotor);
            controlled.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
            controlled.Advance(.3f, true, .08f, 0f, 0f, false, false, false, false, false);
            controlled.Advance(.2f, false, 0f, 0f, 0f, true, true, false, false, false);
            sim.RecordHouseholdManipulation("son", HouseholdBody.BlockA, controlled, 3);
            Assert.IsFalse(infant.Milestones.ReachGrasp);
        }

        [Test]
        public void GroundedLanguageResistsMisleadingAssociationsOcclusionAndConflictingLabels()
        {
            var sim = CreateWorld(103);
            var son = sim.Find("son");
            var redCube = new SensoryFeatureCue(0.80f, 0.22f, 0.20f, 0.35f, 0.12f);
            var blueSphere = new SensoryFeatureCue(0.18f, 0.38f, 0.85f, 0.28f, 0.95f);

            // 1. Conflicting labels ("zav" applied alternately to opposite perceptual cues) fail specificity/evidence gates
            uint conflictSig = PhonemeWordCodec.ComputeWordSignature("zav");
            for (int i = 0; i < 6; i++)
            {
                var cue = (i % 2 == 0) ? redCube : blueSphere;
                sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "zav", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            }
            var conflictEntry = son.State.Lexicon.FindBySignature(conflictSig);
            Assert.IsNotNull(conflictEntry);
            Assert.IsFalse(conflictEntry.Acquired, "Conflicting referent shapes must not falsely acquire word.");
            Assert.Greater(conflictEntry.DistractorExposures, 0);

            // 2. Occluded speech across stone grid wall fails acoustic threshold (<0.25f) and does not acquire
            int wallRow = sim.GridSize / 2;
            for (int gx = 0; gx < sim.GridSize; gx++)
                sim.Elements.Material[sim.Elements.Index(gx, wallRow)] = DreamMachine.Elements.ElementGrid.Stone;
            uint muffleSig = PhonemeWordCodec.ComputeWordSignature("stone");
            for (int i = 0; i < 4; i++)
            {
                sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Calm, "stone", redCube, null,
                    speakerX: 0f, speakerZ: -3.0f, listenerX: 0f, listenerZ: 3.0f, hasJointAttention: true, loudness: 0.45f);
            }
            Assert.IsNull(son.State.Lexicon.FindBySignature(muffleSig), "Sub-threshold occluded/distant speech must not bind words.");
        }

        [Test]
        public void GroundedLanguageGeneralizesAcrossVaryingSpeakersAndUnfamiliarObjects()
        {
            var sim = CreateWorld(209);
            var son = sim.Find("son");
            var cueRound = new SensoryFeatureCue(0.92f, 0.78f, 0.32f, 0.24f, 0.94f);
            var distractors = new[] { new SensoryFeatureCue(0.25f, 0.35f, 0.80f, 0.40f, 0.12f) };

            // Varying speakers (Merlin + Marie) alternate teaching "orb"
            sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Conversational, "orb", cueRound, distractors, -0.2f, 1.6f, -0.44f, 1.42f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Warm, "orb", cueRound, distractors, 0.1f, 1.7f, -0.44f, 1.42f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Encouraging, "orb", cueRound, distractors, -0.2f, 1.6f, -0.44f, 1.42f, true);

            uint orbSig = PhonemeWordCodec.ComputeWordSignature("orb");
            var unfamiliarRound = new SensoryFeatureCue(0.88f, 0.74f, 0.36f, 0.26f, 0.90f);
            var unfamiliarCube = new SensoryFeatureCue(0.20f, 0.32f, 0.78f, 0.42f, 0.12f);
            Assert.IsTrue(son.State.Lexicon.EvaluateComprehension(orbSig, new[] { unfamiliarCube, unfamiliarRound }, out int chosen, out float conf));
            Assert.AreEqual(1, chosen);
            Assert.Greater(conf, 0.55f);
        }

        [Test]
        public void SleepConsolidationNeverGrantsUnacquiredWordsOrUnverifiedRetention()
        {
            var sim = CreateWorld(311);
            var son = sim.Find("son");
            var cue = new SensoryFeatureCue(0.75f, 0.28f, 0.22f, 0.35f, 0.12f);

            // 2 exposures -> unacquired before sleep
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "brick", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "brick", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            uint brickSig = PhonemeWordCodec.ComputeWordSignature("brick");
            var pre = son.State.Lexicon.FindBySignature(brickSig);
            Assert.IsNotNull(pre);
            Assert.IsFalse(pre.Acquired);
            float preWeight = pre.EvidenceWeight;

            sim.ConsolidateNightLearning();
            Assert.IsFalse(pre.Acquired, "Sleep must never upgrade unacquired words.");
            Assert.Less(pre.EvidenceWeight, preWeight, "Unacquired candidate should mildly decay overnight.");
            Assert.AreEqual(0, son.State.Lexicon.RetainedVocabularyCount);
        }

        [Test]
        public void DistinguishesControlledMentorPromptedAndSelfInitiatedActionsAndObserveOnlyLessons()
        {
            var sim = CreateWorld(412);
            var infant = sim.GetInfantState("son");
            var son = sim.Find("son");

            // MentorPrompted records mentor-prompted provenance & does NOT unlock independent ReachGrasp
            for (int i = 0; i < 6; i++)
            {
                var prompted = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.MentorPrompted);
                prompted.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                prompted.Advance(.10f, true, .05f, 0f, .04f, false, false, false, false, false);
                prompted.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                sim.RecordHouseholdManipulation("son", HouseholdBody.BlockA, prompted, 2);
            }
            Assert.AreEqual("mentor-prompted-attempt", son.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockA}")?.Source);
            Assert.IsFalse(infant.Milestones.ReachGrasp, "Mentor-prompted attempts must not unlock self-initiated ReachGrasp milestone.");

            // SelfInitiated DOES unlock ReachGrasp after sufficient physical successes
            for (int i = 0; i < 6; i++)
            {
                var self = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.SelfInitiated);
                self.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                self.Advance(.10f, true, .05f, 0f, .04f, false, false, false, false, false);
                self.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                sim.RecordHouseholdManipulation("son", HouseholdBody.BlockB, self, 2);
            }
            Assert.AreEqual("independent-learner-manipulation", son.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockB}")?.Source);
            Assert.IsTrue(infant.Milestones.ReachGrasp);

            // Observe-only lesson path works calmly without forcing an attempt or recording refusal
            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo, HouseholdBody.BlockA, "block"));
            session.RecordObserveOnly();
            Assert.IsTrue(session.LearnerObservedOnly);
            Assert.IsFalse(session.LearnerDeclined);
            sim.TeachingMemory[FamilySeats.Mother * 2 + 0].RecordOutcome(TeachingStrategy.VisualDemo, false, false, false, observedOnly: true);
            Assert.AreEqual(0, sim.TeachingMemory[FamilySeats.Mother * 2 + 0].DeclinesFor(TeachingStrategy.VisualDemo));
        }
    }
}
