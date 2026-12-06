using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.World;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class RuntimeConvergenceAndDreamPlaybackTests
    {
        [Test]
        public void OrdinaryWorldSimulation_PopulatesDreamArchiveAndLinguisticAtlasAcrossThreePairs()
        {
            PopulationConfig threePairs = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 1);
            WorldSimulation sim = WorldSimulation.Create(threePairs, QualityPreset.Phone, 41);
            Assert.AreEqual(3, sim.Children.Count);

            // Feed genuine acoustic lexicon exposure on each Squire so consolidation syncs LinguisticAtlas too.
            for (int c = 0; c < sim.Children.Count; c++)
            {
                SimChild child = sim.Children[c];
                child.State.Observations.Add(new VisualObservation
                {
                    ObjectId = "ball", Category = "toy", Color = "#DD4444", Shape = "sphere",
                    Day = 1, Trial = c + 1, PixelCount = 64, Source = "camera"
                });
                var cue = new SensoryFeatureCue(0.85f, 0.25f, 0.25f, 0.4f, 0.9f);
                for (int rep = 0; rep < 3; rep++)
                {
                    child.State.Lexicon.ObserveGroundedUtterance(
                        tick: 100 + c * 10 + rep,
                        phonemeSig: 0xBA11u,
                        acousticLevel: 0.85f,
                        attendedCue: cue,
                        hasJointAttention: true,
                        debugHint: "ball");
                }
            }

            sim.RunTicks(120);
            sim.ConsolidateNightLearning();

            foreach (SimChild child in sim.Children)
            {
                Assert.IsNotNull(child.State.Dreams, $"Missing DreamArchive on {child.Spec.Id}");
                Assert.AreEqual(1, child.State.Dreams.Episodes.Count);
                Assert.IsFalse(string.IsNullOrEmpty(child.State.Dreams.Episodes[0].ProceduralRgbaBase64));
                Assert.AreEqual(sim.CoordinateMilliseconds, child.State.Dreams.Episodes[0].EndTimestampMs);
                Assert.IsNotNull(child.State.LinguisticAtlas);
                Assert.Greater(child.State.LinguisticAtlas.Nodes.Count, 0);
            }
        }

        [Test]
        public void DreamSpoolScanner_DiscoversVerifiesSha256AndAttachesLateVideoWithoutRollingBackLiveSim()
        {
            WorldSimulation sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(sim.EnableHouseholdLife());
            sim.RunTicks(80);
            sim.ConsolidateNightLearning();

            SimChild arthur = sim.Find("son");
            DreamEpisodeRecord ep = arthur.State.Dreams.Episodes[0];

            // Advance live simulation cleanly past sleep & add a fresh waking L3 memory.
            sim.RunTicks(120);
            arthur.State.Library.AppendExperience("wake:post-sleep", "Checked bench after waking", "lived", 0.85f, sim.TickCount, "direct", ExperienceOrigin.Lived);
            int liveTicks = sim.TickCount;
            int liveL3Count = arthur.State.Library.Count;

            string spoolDir = Path.Combine(Path.GetTempPath(), "dream_scanner_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                string validEpDir = Path.Combine(spoolDir, "ep-valid");
                string corruptEpDir = Path.Combine(spoolDir, "ep-corrupt");
                Directory.CreateDirectory(validEpDir);
                Directory.CreateDirectory(corruptEpDir);

                string validVideoPath = Path.Combine(validEpDir, "arthur_day1.mp4");
                File.WriteAllBytes(validVideoPath, Encoding.UTF8.GetBytes("FAKE-MP4-HEADER-VERIFIED-PAYLOAD-63ad"));
                string actualSha = DreamArchive.ComputeFileSha256Hex(validVideoPath);
                string stagingTmp = Path.Combine(validEpDir, "render.tmp");
                File.WriteAllText(stagingTmp, "temp-staging");

                File.WriteAllText(Path.Combine(validEpDir, "completed.json"), MiniJson.Stringify(new Dictionary<string, object>
                {
                    { "ownerAgentId", "son" },
                    { "episodeId", ep.EpisodeId },
                    { "inputSha256", ep.InputChecksumSha256 },
                    { "outputSha256", actualSha },
                    { "mediaPath", "arthur_day1.mp4" },
                    { "mediaKind", "video" },
                    { "backendName", "LTX-Local" },
                    { "modelVersion", "ltx-0.9" },
                    { "seed", "303" }
                }));

                // Corrupt entry: SHA mismatch on disk must be rejected honestly.
                string corruptVideoPath = Path.Combine(corruptEpDir, "corrupt.mp4");
                File.WriteAllBytes(corruptVideoPath, Encoding.UTF8.GetBytes("CORRUPTED-BYTES"));
                File.WriteAllText(Path.Combine(corruptEpDir, "manifest.json"), MiniJson.Stringify(new Dictionary<string, object>
                {
                    { "ownerAgentId", "daughter" },
                    { "episodeId", "daughter:dream:1:1" },
                    { "inputSha256", "0000" },
                    { "outputSha256", "ffffffffffffffff" },
                    { "mediaPath", "corrupt.mp4" },
                    { "mediaKind", "video" }
                }));

                sim.ScanDreamSpoolDirectory(spoolDir, out int attached, out int rejected);

                Assert.AreEqual(1, attached);
                Assert.AreEqual(1, rejected);
                Assert.AreEqual(DreamRenderStatus.Completed, ep.RenderStatus);
                Assert.AreEqual(2, ep.Media.Count);
                Assert.IsFalse(File.Exists(stagingTmp), "Temporary staging files should be cleaned on verified import.");
                Assert.IsTrue(File.Exists(validVideoPath), "Archived generated video file must be preserved.");
                Assert.AreEqual(liveTicks, sim.TickCount, "Late spool intake must never alter simulation time.");
                Assert.AreEqual(liveL3Count, arthur.State.Library.Count, "Late spool intake must never overwrite waking Library III.");
            }
            finally
            {
                if (Directory.Exists(spoolDir))
                    Directory.Delete(spoolDir, recursive: true);
            }
        }

        [Test]
        public void UnifiedWorldSimulation_SupportsCultureLegacyClockAndCheckpointContinuation()
        {
            WorldSimulation sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(sim.EnableHouseholdLife());
            sim.RunTicks(60);
            sim.ConsolidateNightLearning();

            Assert.AreEqual((long)sim.TickCount * 50L, sim.CoordinateMilliseconds);
            Assert.IsNotNull(sim.CultureArchive);
            Assert.IsNotNull(sim.LegacyArchive);
            Assert.IsNotNull(sim.CanonEvents);
            Assert.IsNotNull(sim.MusicEnvironment);

            sim.CultureArchive.PublishExecutedArtifact(
                "art:hh-song", Universe.CulturalDomain.Music, "Nursery Chime", "4-beat tone",
                new[] { "son" }, executedActionId: 1, generation: 0, year: 1, timestampMs: sim.CoordinateMilliseconds);
            Assert.AreEqual(1, sim.CultureArchive.Artifacts.Count);

            byte[] ckpt = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(ckpt);
            Assert.AreEqual(sim.TickCount, restored.TickCount);
            Assert.AreEqual(1, restored.Find("son").State.Dreams.Episodes.Count);
        }
    }
}
