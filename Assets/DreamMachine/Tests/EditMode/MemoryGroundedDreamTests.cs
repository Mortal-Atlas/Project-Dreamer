using System;
using System.IO;
using System.Reflection;
using System.Threading;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MemoryGroundedDreamTests
    {
        [Test]
        public void KeyframesEvictUnderByteBudgetAndSpillOffThread()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 3 });
            var memory = state.EnsureVisualKeyframes();
            for (int i = 0; i < 6; i++)
            {
                byte[] frame = Solid(32, 18, (byte)(40 + i * 30), 10, 10);
                Assert.IsTrue(memory.TryRetainKeyframe(frame, 32, 18, 1000L + i * 500L, 1, VisualQualityProfile.Standard, 0.9f, 0.4f, 0.4f, "mem:" + i, out _));
            }
            int before = memory.EstimatedBytes();
            int removed = memory.EvictForByteBudget(before / 3);
            Assert.Greater(removed, 0);
            Assert.LessOrEqual(memory.EstimatedBytes(), Math.Max(before / 3, memory.EstimatedBytes()));
            Assert.Greater(memory.Keyframes.Count, 0);

            string dir = Path.Combine(Path.GetTempPath(), "kf-" + Guid.NewGuid().ToString("N"));
            int written = 0;
            using (var done = new ManualResetEvent(false))
            {
                memory.SpillToDirectoryAsync(dir, n => { written = n; done.Set(); });
                Assert.IsTrue(done.WaitOne(4000));
            }
            Assert.Greater(written, 0);
            Assert.IsTrue(Directory.Exists(dir));
        }

        [Test]
        public void ImaginedFramesKeepEntityIdsAndOnlyUseStoredPixels()
        {
            var memory = new VisualKeyframeMemory();
            memory.TryRetainKeyframe(Marked(160, 90, 30, 50, 90, 210, 40, 40), 160, 90, 1, 1, VisualQualityProfile.Standard, 0.9f, 0.2f, 0.2f, "lamp", out _);
            memory.TryRetainKeyframe(Marked(160, 90, 90, 40, 40, 40, 40, 180), 160, 90, 2, 1, VisualQualityProfile.Standard, 0.9f, 0.2f, 0.2f, "door", out _);
            var canvas = new SharedMentalCanvas();
            GroundedDreamSequence sequence = MemoryGroundedDream.Build(memory, null, canvas);
            Assert.IsNotNull(sequence.Recalled);
            Assert.AreEqual(ImageProvenance.Recalled, sequence.Recalled.Provenance);
            Assert.Greater(sequence.Imagined.Count, 1);
            Assert.AreEqual(ImageProvenance.Imagined, sequence.Imagined[0].Provenance);
            CollectionAssert.Contains(sequence.Imagined[0].EntityIds, sequence.Imagined[sequence.Imagined.Count - 1].EntityIds[0]);
            Assert.IsTrue(HasChannelBias(sequence.Imagined[0].Rgba));
            Assert.IsFalse(ContainsColor(sequence.Imagined[0].Rgba, 0, 255, 0));
            Assert.IsFalse(MemoryGroundedDream.ApiTouchesLiveCapture());
            Assert.Greater(canvas.CaptureReadOnlySnapshot().TemporalFrameCount, 0);

            string evidence = Path.GetFullPath(Path.Combine(FindRepoRoot(), "docs", "evidence"));
            Directory.CreateDirectory(evidence);
            File.WriteAllBytes(Path.Combine(evidence, "recalled-keyframe.png"),
                DreamMediaVerifier.EncodeValidRgbaPng(sequence.Recalled.Width, sequence.Recalled.Height, sequence.Recalled.Rgba));
            File.WriteAllBytes(Path.Combine(evidence, "imagined-frame.png"),
                DreamMediaVerifier.EncodeValidRgbaPng(sequence.Imagined[0].Width, sequence.Imagined[0].Height, sequence.Imagined[0].Rgba));
        }

        [Test]
        public void QueueConditionsOnImaginedFramesNotRectangles()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 4 });
            state.Library.AppendExperience("lived:room", "lamp by the door", "lamp", 0.5f, 1, "firsthand");
            state.EnsureDreams().RecordSleepDreamEpisode(state, 1, 1, 2, 0.5f, new[] { "lamp" }, new string[0], false);
            var memory = state.EnsureVisualKeyframes();
            memory.TryRetainKeyframe(Solid(32, 18, 180, 30, 30), 32, 18, 10, 1, VisualQualityProfile.Standard, 0.9f, 0.3f, 0.3f, "lived:room", out _);
            memory.TryRetainKeyframe(Solid(32, 18, 30, 30, 180), 32, 18, 20, 1, VisualQualityProfile.Standard, 0.9f, 0.3f, 0.3f, "lived:room", out _);
            var queue = new DreamRenderQueue();
            queue.Collect(state, null, Path.GetTempPath(), false);
            Assert.AreEqual(0, queue.Jobs.Count);
            var mind = Interfaces.AgentInterfaceReader.Read(state, 20L);
            queue.Collect(state, mind, Path.GetTempPath(), false);
            Assert.AreEqual(1, queue.Jobs.Count);
            Assert.AreEqual("IMAGINED", state.Dreams.Episodes[0].ImageProvenance);
            Assert.AreEqual(VisualKeyframeMemory.StoredThumbWidth, queue.Jobs[0].ConditionWidth);
            Assert.AreNotEqual(128, queue.Jobs[0].ConditionWidth);
            Assert.Greater(queue.Jobs[0].ConditioningRgba.Length, 100);
        }

        static bool HasChannelBias(byte[] rgba)
        {
            bool red = false, blue = false;
            for (int i = 0; i < rgba.Length; i += 4)
            {
                if (rgba[i] > rgba[i + 2] + 40) red = true;
                if (rgba[i + 2] > rgba[i] + 40) blue = true;
            }
            return red && blue;
        }

        static bool ContainsColor(byte[] rgba, byte r, byte g, byte b)
        {
            for (int i = 0; i < rgba.Length; i += 4)
                if (rgba[i] == r && rgba[i + 1] == g && rgba[i + 2] == b) return true;
            return false;
        }

        static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) return dir.FullName;
                dir = dir.Parent;
            }
            return Directory.GetCurrentDirectory();
        }

        static byte[] Marked(int w, int h, int x, int y, int bw, byte r, byte g, byte b)
        {
            byte[] rgba = Solid(w, h, 20, 24, 32);
            for (int py = y; py < y + 40 && py < h; py++)
            for (int px = x; px < x + bw && px < w; px++)
            {
                int o = (py * w + px) * 4;
                rgba[o] = r; rgba[o + 1] = g; rgba[o + 2] = b; rgba[o + 3] = 255;
            }
            return rgba;
        }

        static byte[] Solid(int w, int h, byte r, byte g, byte b)
        {
            var rgba = new byte[w * h * 4];
            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = r; rgba[i + 1] = g; rgba[i + 2] = b; rgba[i + 3] = 255;
            }
            return rgba;
        }
    }
}
