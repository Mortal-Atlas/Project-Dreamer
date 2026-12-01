using System.IO;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MediaCacheTests
    {
        [Test]
        public void ManifestPinsKeysLocksChecksumsAndBlocksSources()
        {
            MediaCache cache = MediaCache.Load(FindManifest(), 48);
            Assert.AreEqual(1, cache.Version);
            Assert.AreEqual("2026-11-30", cache.Checked);
            MediaItem city = cache.Find("env.kenney.city_suburban");
            MediaItem holiday = cache.Find("env.kenney.holiday");
            MediaItem video = cache.Find("video.walking_tours");
            Assert.IsTrue(city.Pinned);
            Assert.IsTrue(city.AiTraining);
            Assert.AreEqual("true", city.Repo);
            Assert.IsFalse(holiday.Pinned);
            Assert.AreEqual("pose files only", video.Repo);
            Assert.IsTrue(video.DeleteAfterPoseExtract);
            Assert.IsTrue(string.IsNullOrEmpty(city.Sha256));
            Assert.IsTrue(cache.IsBlocked("Mixamo"));
            Assert.IsTrue(cache.IsBlocked("Unity Asset Store"));
            Assert.IsTrue(cache.IsBlocked("YouTube, Spotify"));
            Assert.IsFalse(cache.TryPut("not-in-the-manifest", new byte[4], "aaaa"));

            byte[] first = new byte[20];
            first[0] = 1;
            Assert.IsTrue(cache.TryPut(city.Id, first, "sha-city"));
            Assert.AreEqual("sha-city", city.Sha256);
            Assert.IsFalse(cache.TryPut(city.Id, first, "sha-other"));
            Assert.IsTrue(cache.TryGet(city.Id, out byte[] got));
            Assert.AreEqual(1, got[0]);

            byte[] loose = new byte[20];
            Assert.IsTrue(cache.TryPut(holiday.Id, loose, "sha-holiday"));
            MediaItem furniture = cache.Find("env.quaternius.furniture");
            byte[] third = new byte[20];
            Assert.IsTrue(cache.TryPut(furniture.Id, third, "sha-furniture"));
            Assert.IsFalse(cache.TryGet(holiday.Id, out _));
            Assert.IsTrue(cache.TryGet(city.Id, out _));
            Assert.LessOrEqual(cache.StoredBytes, 48);
        }

        static string FindManifest()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                string path = Path.Combine(dir.FullName, "Assets", "DreamMachine", "Data", "media_manifest.json");
                if (File.Exists(path)) return path;
                dir = dir.Parent;
            }
            Assert.Fail("media_manifest.json was not found");
            return "";
        }
    }
}
