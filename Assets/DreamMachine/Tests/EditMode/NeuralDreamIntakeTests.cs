using System.Collections.Generic;
using System.Linq;
using System.IO;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class NeuralDreamIntakeTests
    {
        const string Digest = "00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF";

        static string[] Frame(string color) => Enumerable.Repeat(color, 12).ToArray();

        static (WorldSimulation world, SimChild son) DreamingWorld()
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
            world.ConsolidateNightLearning();
            Assert.IsNotNull(son.State.Library.GetOrNull("dream:camera:day1"));
            return (world, son);
        }

        [Test]
        public void NightSpoolQueuesTheBoundSnapshotOnceWithoutChangingTheIndividuals()
        {
            var (world, son) = DreamingWorld();
            var directory = Path.Combine(Path.GetTempPath(), "dreamer-night-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                byte[] before = world.CaptureCheckpoint();
                string job = LocalDreamSpool.Request(world, 1, directory);
                Assert.IsNotNull(job);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(Path.Combine(job, "source.checkpoint")));
                CollectionAssert.AreEqual(before, world.CaptureCheckpoint());
                StringAssert.Contains("\"learners\":[\"son\"]", File.ReadAllText(Path.Combine(job, "request.json")));
                Assert.IsNull(LocalDreamSpool.Request(world, 1, directory));
                Assert.IsNull(LocalDreamSpool.Request(world, 2, directory));
                Assert.IsNull(son.State.Library.GetOrNull(NeuralDreamIntake.DreamId(1)));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void GeneratedClipBecomesProvenancedDreamImageryWithoutWakingOrSkillEffects()
        {
            var (world, son) = DreamingWorld();
            var library = son.State.Library;
            int observations = son.State.Observations.Count;
            int tried = son.State.BeliefsTried;
            var infant = world.GetInfantState("son");

            var frames = new List<string[]> { Frame("#0000C8"), Frame("#00C8C8"), Frame("#C8C800") };
            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 1, 777, Digest, Digest, "42", frames, out string reason), reason);

            var record = library.GetOrNull(NeuralDreamIntake.DreamId(1));
            Assert.AreEqual(NeuralDreamIntake.GeneratedSource, record.Source);
            Assert.LessOrEqual(record.Confidence, 0.25f);
            StringAssert.Contains("parent=dream:camera:day1", record.Appendices[0].Evidence);
            StringAssert.Contains("seed=42", record.Appendices[0].Evidence);
            StringAssert.Contains("generatedPatches=#", record.Appendices[0].Evidence);
            Assert.AreEqual("dream-hypothesis-unverified", library.GetOrNull("hyp:dream:neural:day1").Source);

            // The procedural dream, waking observations, competence and milestones are untouched.
            Assert.AreEqual("dream-rgb-reconstruction", library.GetOrNull("dream:camera:day1").Source);
            Assert.AreEqual(1, library.GetOrNull("dream:camera:day1").Appendices.Count);
            Assert.AreEqual(observations, son.State.Observations.Count);
            Assert.AreEqual(tried, son.State.BeliefsTried);
            Assert.IsFalse(infant.Milestones.Standing);
            Assert.IsFalse(infant.Milestones.Walking);
            Assert.IsNull(world.Find("daughter").State.Library.GetOrNull(NeuralDreamIntake.DreamId(1)));

            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint()).Find("son");
            Assert.AreEqual(NeuralDreamIntake.GeneratedSource,
                restored.State.Library.GetOrNull(NeuralDreamIntake.DreamId(1)).Source);
        }

        [Test]
        public void IntakeRefusesMissingDreamsDuplicatesAndMalformedFrames()
        {
            var (_, son) = DreamingWorld();
            var library = son.State.Library;
            var good = new List<string[]> { Frame("#102030"), Frame("#102030") };

            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 2, 1, Digest, Digest, "1", good, out _), "no dream on day 2");
            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 1, 1, Digest, Digest, "1",
                new List<string[]> { Frame("#102030") }, out _), "one frame is not a clip");
            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 1, 1, Digest, Digest, "1",
                new List<string[]> { Frame("#102030"), new[] { "#102030" } }, out _));
            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 1, 1, Digest, Digest, "1",
                new List<string[]> { Frame("#102030"), Frame("blue") }, out _));
            Assert.IsNull(library.GetOrNull(NeuralDreamIntake.DreamId(1)));

            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 1, 1, Digest, Digest, "1", good, out _));
            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 1, 2, Digest, Digest, "2", good, out string reason));
            StringAssert.Contains("append-only", reason);
            Assert.AreEqual(1, library.GetOrNull(NeuralDreamIntake.DreamId(1)).Appendices.Count);
        }

        [Test]
        public void WakingCameraSamplesCheckGeneratedImageryAndLowerFutureConfidenceAfterDivergence()
        {
            var (world, son) = DreamingWorld();
            var library = son.State.Library;
            Assert.AreEqual(0.5f, NeuralDreamIntake.ImageryTrust(library), 1e-6f);

            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 1, 100, Digest, Digest, "7",
                new List<string[]> { Frame("#0000C8"), Frame("#0000C8") }, out _));
            float firstConfidence = library.GetOrNull(NeuralDreamIntake.DreamId(1)).Confidence;

            // No waking sample on day 1 yet: no check and no invention.
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 1);
            Assert.IsNull(library.GetOrNull(NeuralDreamIntake.CheckId(1)));

            var waking = new byte[16 * 12 * 4];
            for (int i = 0; i < waking.Length; i += 4) waking[i] = 200; // red room, blue dream
            DreamRecombinator.ObserveCamera(waking, 16, 12, 1060, 1, son.State.Observations, 15f);
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 1);

            var check = library.GetOrNull(NeuralDreamIntake.CheckId(1));
            Assert.AreEqual(NeuralDreamIntake.RealityCheckSource, check.Source);
            StringAssert.Contains("differs=true", check.Appendices[0].Evidence);
            StringAssert.Contains("wakingTick=1060", check.Appendices[0].Evidence);
            Assert.AreEqual(0f, NeuralDreamIntake.ImageryTrust(library), 1e-6f);

            // The check is append-only and the generated record is unchanged.
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 1);
            Assert.AreEqual(1, check.Appendices.Count);
            Assert.AreEqual(1, library.GetOrNull(NeuralDreamIntake.DreamId(1)).Appendices.Count);

            // A later generated dream is weighed less after imagery diverged from waking reality.
            library.AppendExperience("dream:camera:day2", "Experienced reconstructed imagery",
                string.Join(";", Enumerable.Range(0, 12).Select(i => $"camera:{i % 4}:{i / 4}=#0000C8@1060")),
                0.35f, 2000, "dream-rgb-reconstruction");
            Assert.IsFalse(NeuralDreamIntake.Ingest(library, 2, 2001, Digest, Digest.ToLowerInvariant(), "8",
                new List<string[]> { Frame("#0000C8"), Frame("#0000C8") }, out string replay));
            StringAssert.Contains("another generated dream", replay);
            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 2, 2001, Digest, new string('A', 64), "8",
                new List<string[]> { Frame("#0000C8"), Frame("#0000C8") }, out string reason), reason);
            Assert.Less(library.GetOrNull(NeuralDreamIntake.DreamId(2)).Confidence, firstConfidence);
            Assert.IsFalse(world.GetInfantState("son").Milestones.Walking);
        }

        [Test]
        public void MatchingWakingColorsAreRecordedAsAgreementAndRaiseTrust()
        {
            var (_, son) = DreamingWorld();
            var library = son.State.Library;
            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 1, 100, Digest, Digest, "7",
                new List<string[]> { Frame("#C80000"), Frame("#C80000") }, out _));
            var waking = new byte[16 * 12 * 4];
            for (int i = 0; i < waking.Length; i += 4) waking[i] = 200;
            DreamRecombinator.ObserveCamera(waking, 16, 12, 1060, 1, son.State.Observations, 15f);
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 1);
            StringAssert.Contains("differs=false", library.GetOrNull(NeuralDreamIntake.CheckId(1)).Appendices[0].Evidence);
            Assert.AreEqual(1f, NeuralDreamIntake.ImageryTrust(library), 1e-6f);
        }

        [Test]
        public void MaskedPatchesKeepTheirLocationsAndOnlyLaterWakingSamplesCount()
        {
            var (_, son) = DreamingWorld();
            var library = son.State.Library;
            var parent = library.AppendExperience("dream:camera:day2", "Reconstructed imagery",
                string.Join(";", Enumerable.Range(4, 8).Select(i => $"camera:{i % 4}:{i / 4}=#123456@60")),
                .35f, 70, "dream-rgb-reconstruction");
            var image = DreamRecombinator.RenderCameraDream(parent);
            Assert.AreEqual(0, image[3]);
            Assert.AreEqual(0x12, image[DreamRecombinator.DreamWidth * 4 * 4]);
            var frames = new List<string[]> { Frame("#123456"), Frame("#123456") };
            Assert.IsTrue(NeuralDreamIntake.Ingest(library, 2, 100, Digest, Digest, "7", frames, out string reason), reason);
            StringAssert.Contains("comparedSeedPatches=8", library.GetOrNull(NeuralDreamIntake.DreamId(2)).Appendices[0].Evidence);
            var waking = new byte[16 * 12 * 4];
            for (int i = 16 * 4 * 4; i < waking.Length; i += 4)
            {
                waking[i] = 0x12; waking[i + 1] = 0x34; waking[i + 2] = 0x56; waking[i + 3] = 255;
            }
            DreamRecombinator.ObserveCamera(waking, 16, 12, 99, 2, son.State.Observations, respectRetinalMask: true);
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 2);
            Assert.IsNull(library.GetOrNull(NeuralDreamIntake.CheckId(2)));
            DreamRecombinator.ObserveCamera(waking, 16, 12, 101, 2, son.State.Observations, respectRetinalMask: true);
            NeuralDreamIntake.CheckAgainstWaking(son.State.Observations, library, 2);
            var evidence = library.GetOrNull(NeuralDreamIntake.CheckId(2)).Appendices[0].Evidence;
            StringAssert.Contains("comparablePatches=8", evidence);
            StringAssert.Contains("differs=false", evidence);
        }
    }
}
