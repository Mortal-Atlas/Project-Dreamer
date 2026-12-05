using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class EducationalShelfTests
    {
        [Test]
        public void LocalCatalogChecksRightsDigestAndMediaTypeWithoutCreatingExposure()
        {
            var shelf = new EducationalShelf();
            string dir = Path.Combine(Path.GetTempPath(), "dreamer-library-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                using var sha = SHA256.Create();
                var formats = new[] { ".txt", ".png", ".ogg", ".wav", ".mp4", ".txt" };
                for (int i = 0; i < formats.Length; i++)
                {
                    string file = $"fixture-{i}{formats[i]}";
                    byte[] bytes = { (byte)i, 3, 9 };
                    File.WriteAllBytes(Path.Combine(dir, file), bytes);
                    string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                    Assert.IsFalse(shelf.TryAdmitLocal(dir, "unlicensed", file, "Example", (EducationalMedium)i,
                        MediaClaim.FactualClaim, "", "", "", digest));
                    Assert.IsFalse(shelf.TryAdmitLocal(dir, "bad-digest", file, "Example", (EducationalMedium)i,
                        MediaClaim.FactualClaim, "", "", "fixture authorization", new string('0', 64)));
                    Assert.IsTrue(shelf.TryAdmitLocal(dir, $"fixture-{i}", file, "Example", (EducationalMedium)i,
                        MediaClaim.FactualClaim, "", "", "fixture authorization", digest));
                    Assert.IsEmpty(shelf.Find($"fixture-{i}").Excerpt);
                }
                Assert.IsFalse(shelf.TryAdmitLocal(dir, "traversal", "../test.txt", "Example", EducationalMedium.Book,
                    MediaClaim.Opinion, "", "", "fixture authorization", new string('0', 64)));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void VoluntaryExcerptsSurviveReloadAndStayDistinctFromWakingFacts()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 16);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Find("son").State.Culture = new CulturalStudy();
            world.RunTicks(1500);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            world.RunTicks(3300);
            var son = world.Find("son");
            Assert.IsNotNull(son.State.Culture);
            var entries = son.State.Library.All().ToArray();
            var reads = entries.Where(x => x.Source == "library-i-excerpt-exposure").ToArray();
            Assert.GreaterOrEqual(reads.Length, 2);
            Assert.Greater(entries.Count(x => x.Source == "library-i-excerpt-selection"), 0);
            Assert.IsTrue(reads.Any(x => x.Appendices[0].Evidence.Contains("kind=Fiction")));
            Assert.IsTrue(reads.Any(x => x.Appendices[0].Evidence.Contains("kind=FactualClaim")));
            Assert.IsTrue(reads.Any(x => x.Appendices[0].Evidence.Contains("kind=Opinion")));
            Assert.IsTrue(entries.Any(x => x.Source == "recalled-media-excerpt"));
            Assert.IsTrue(entries.Any(x => x.Source == "media-linked-question-emitted"));
            Assert.IsTrue(entries.Any(x => x.Source == "media-linked-mentor-reply-emitted" &&
                x.Appendices[0].Evidence.Contains("scaffold=mentor-template")));
            Assert.IsFalse(world.Find("daughter").State.Library.All().Any(x => x.Source == "library-i-excerpt-exposure"));
            Assert.IsFalse(son.State.Infant.Milestones.Walking);
        }
    }
}
