using System.IO;
using DreamMachine.Body;
using DreamMachine.Brain;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdSkeletonTests
    {
        [Test]
        public void OneTickRunsTheFamilySeamsAndKeepsPainCapped()
        {
            WorldSimulation world = World();
            HouseholdSkeleton home = world.Skeleton;
            Assert.IsNotNull(home);
            Assert.IsTrue(home.Mentor.GivesCare(0));
            Assert.IsFalse(home.Mentor.GivesCare(1));
            Assert.AreEqual(4, home.Colors.Count);
            Assert.AreNotEqual(home.Colors.At(0).Id, home.Colors.At(1).Id);
            float babyHeight = home.Motors[FamilySeats.Son].Rig.StandingHeight;
            world.Tick();
            Assert.AreEqual(world.TickCount, home.Director.Tick);
            Assert.Greater(home.Ears[FamilySeats.Son].Count, 0);
            Assert.AreEqual(home.Mouths[FamilySeats.Son].LipPressure, home.Mouths[FamilySeats.Son].PressureOf(MouthState.UpperLipId));
            Assert.AreEqual(31, home.HolidaySongId);
            Assert.AreEqual(4, home.Songs.Agents(31));
            Assert.IsTrue(home.Director.RestOpen);
            Assert.AreEqual(0, home.Director.Queue.Count);
            Assert.IsFalse(home.Visit.Present);
            Assert.AreEqual(babyHeight, home.Motors[FamilySeats.Son].Rig.StandingHeight);
            AssertPainCapped(home);
            for (int i = 0; i < 4; i++) world.Tick();
            Assert.AreEqual("We can walk to the store.", home.LastLine);
            Assert.IsTrue(home.Dialogue.Client is OllamaHttpClient);
            AssertPainCapped(home);
        }

        [Test]
        public void SleepGrowsTheBabyAndAFoldedArmStaysOutside()
        {
            WorldSimulation world = World();
            ProceduralMotor baby = world.Skeleton.Motors[FamilySeats.Son];
            world.SimSeconds = 0f;
            world.Tick();
            Assert.AreEqual(0f, baby.Rig.DevelopmentDays);
            world.SimSeconds = WorldSimulation.AwakeLength;
            world.Tick();
            Assert.Greater(baby.Rig.DevelopmentDays, 0f);
            Assert.AreEqual(HumanoidAnatomy.AdultAgeDays, world.Skeleton.Motors[FamilySeats.Mother].Rig.DevelopmentDays);

            baby.Target[(int)ProceduralBone.LeftUpperArm] = -0.2f;
            baby.Target[(int)ProceduralBone.LeftForearm] = 1.5f;
            world.Tick();
            Assert.LessOrEqual(baby.MaxPenetration, BodyClearance.PenetrationSlop);
            AssertPainCapped(world.Skeleton);
        }

        [Test]
        public void NightConsolidatesAndTheVisitorWaitsForAttachment()
        {
            WorldSimulation world = World();
            world.Tick();
            Assert.IsTrue(world.Skeleton.Memory.Minds[FamilySeats.Son].Habits.Contains(1));
            world.SimSeconds = WorldSimulation.DayLength - WorldSimulation.Dt;
            world.Tick();
            Assert.AreEqual(1, world.DayIndex);
            int gists = 0;
            var mind = world.Skeleton.Memory.Minds[0];
            for (int i = 0; i < BoundedMind.GistSlots; i++)
                if (mind.Gists[i].Used) gists++;
            Assert.Greater(gists, 0);
            Assert.LessOrEqual(mind.BytesUsed, world.Skeleton.Memory.Budget.MindCapBytes);

            Assert.IsFalse(world.Skeleton.ConsiderVisitor(10, world.TickCount));
            Assert.IsTrue(world.Skeleton.ConsiderVisitor(TownContract.AttachmentAgeDays, world.TickCount));
            Assert.IsTrue(world.Skeleton.Visit.ParentGreeted);
            Assert.IsTrue(world.Skeleton.Director.Townsfolk || world.Skeleton.Director.Queue.Count > 0);
        }

        [Test]
        public void HeardVisitorEpisodesLinkOnlyActualAudibleVisitsAcrossRestore()
        {
            WorldSimulation world = World();
            world.Tick();
            int first = world.TickCount;
            Assert.IsTrue(VisitorRoster.TryArrive(TownContract.AttachmentAgeDays, 0, first, out world.Skeleton.Visit));
            var arthur = world.Find("son").State.Library;
            Assert.IsNull(arthur.GetOrNull("visitor:1:heard"));
            var reply = VisitorReply(world);
            world.SimSeconds = reply.StartSimSeconds;
            int beforeSpeech = world.Skeleton.Ears[FamilySeats.Son].Count;
            world.ObserveVisitorSpeech(reply, 1, FamilySeats.Son, 0, 0, 100, 100);
            Assert.IsNull(arthur.GetOrNull("visitor:1:heard"));
            Assert.AreEqual(beforeSpeech, world.Skeleton.Ears[FamilySeats.Son].Count);

            world.SimSeconds += WorldSimulation.Dt;
            world.ObserveVisitorSpeech(reply, 1, FamilySeats.Son, 0, 0, 0, 0);
            int heardSpeech = world.Skeleton.Ears[FamilySeats.Son].Count;
            world.ObserveVisitorSpeech(reply, 1, FamilySeats.Son, 0, 0, 0, 0);
            Assert.Greater(heardSpeech, beforeSpeech);
            Assert.AreEqual(heardSpeech, world.Skeleton.Ears[FamilySeats.Son].Count);
            Assert.AreEqual(1, arthur.GetOrNull("visitor:1:heard").Appendices.Count);
            Assert.IsNotNull(arthur.GetOrNull($"visitor:1:visit:{first}"));
            Assert.IsNull(world.Find("daughter").State.Library.GetOrNull("visitor:1:heard"));

            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            world.Tick();
            int second = world.TickCount;
            Assert.IsTrue(VisitorRoster.TryArrive(TownContract.AttachmentAgeDays, 0, second, out world.Skeleton.Visit));
            reply = VisitorReply(world);
            world.SimSeconds = reply.StartSimSeconds;
            world.ObserveVisitorSpeech(reply, 1, FamilySeats.Son, 0, 0, 0, 0);
            arthur = world.Find("son").State.Library;
            Assert.AreEqual(2, arthur.GetOrNull("visitor:1:heard").Appendices.Count);
            var encounter = arthur.GetOrNull($"visitor:1:visit:{second}");
            Assert.AreEqual("native-visitor-episode", encounter.Source);
            StringAssert.Contains($"previousHeardAt={first}", encounter.Appendices[0].Evidence);

            static SpeechUtterance VisitorReply(WorldSimulation world) => world.Conversation.Emit(world.TickCount,
                world.SimSeconds, FamilySeats.Count, FamilySeats.Father, UtteranceKind.MentorToMentor,
                SpeechProsody.Warm, "Good to see you.", .6f);
        }

        [Test]
        public void EndRunStopsTheClockAndBlockedClipsDoNotMoveTheBaby()
        {
            WorldSimulation world = World();
            world.Tick();
            int tick = world.TickCount;
            world.Skeleton.EndRun();
            Assert.IsTrue(world.Skeleton.Director.Ended);
            world.Tick();
            Assert.AreEqual(tick, world.TickCount);

            world = World();
            ProceduralMotor baby = world.Skeleton.Motors[FamilySeats.Son];
            int hip = (int)ProceduralBone.LeftThigh;
            float before = baby.Target[hip];
            var blocked = new TrainingSource
            {
                Id = "mixamo",
                License = SourceLicense.CcBy,
                Origin = SourceOrigin.Mixamo,
                Content = TrainingContent.Mocap,
                Style = MotionStyle.Physical,
                AllowedForLearnerTraining = true,
                NeedsVerification = false,
                ProfessorSignedOff = true
            };
            var teacher = new ClipPoseTeacher();
            var frame = new float[JointNames.Count];
            frame[JointNames.LeftHip] = 0.4f;
            teacher.Frame = frame;
            Assert.IsFalse(world.Skeleton.OfferTeacher(blocked, teacher));
            Assert.AreEqual(before, baby.Target[hip]);
            Assert.IsTrue(world.Skeleton.TryLoadTraining(FindManifest()));
            Assert.AreEqual(0, world.Skeleton.AllowedTraining);
        }

        static void AssertPainCapped(HouseholdSkeleton home)
        {
            for (int i = 0; i < HouseholdSkeleton.Seats; i++)
            {
                for (int p = 0; p < SkinPainMap.PatchCount; p++)
                    Assert.LessOrEqual(home.Skin[i].PainOf(p), SkinPainMap.Cap);
                MouthState mouth = home.Mouths[i];
                Assert.LessOrEqual(mouth.LipPain, MouthState.PainCap);
                Assert.LessOrEqual(mouth.TongueTipPain, MouthState.PainCap);
                Assert.LessOrEqual(mouth.JawPain, MouthState.PainCap);
            }
        }

        static WorldSimulation World()
        {
            OllamaHttpClient.SharedPost = new ImmediateHttpPost
            {
                Json = "{\"message\":{\"content\":\"We can walk to the store.\"}}"
            };
            return WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7);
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
