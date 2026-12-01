using System.IO;
using DreamMachine.Brain;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class TownEpisodeTests
    {
        [Test]
        public void LoaderPreloadsTheNextPlaceAndUnloadsTheOldOne()
        {
            Outing walk = Outing.Begin(LocationId.Home, LocationId.Store, TownContract.WalkStage);
            var loader = new LocationLoader();
            loader.Follow(walk, new MissingPlaceAssets(), -1);
            Assert.Greater(walk.TicksLeft, 0);
            Assert.AreEqual(LocationId.Store, loader.Preloaded);
            Assert.AreEqual("store", loader.PreloadedScene);
            Assert.AreEqual(LocationId.Home, loader.Loaded);
            Assert.IsTrue(loader.PreloadReady);
            Assert.IsTrue(loader.UsingPlaceholder);
            bool arrived = false;
            while (!arrived) arrived = walk.Step();
            loader.Follow(walk, new MissingPlaceAssets(), 2);
            Assert.AreEqual(LocationId.Store, loader.Loaded);
            Assert.AreEqual("store", loader.LoadedScene);
            Assert.AreEqual("store-door", loader.HandOffSpawn);
            Assert.IsTrue(loader.PreviousUnloaded);
            Assert.AreEqual(2, loader.HolidayOverlay);
            Assert.IsFalse(loader.PreloadReady);
            string build = FindUp("ProjectSettings", "EditorBuildSettings.asset");
            string text = File.ReadAllText(build);
            foreach (string scene in new[] { "street", "store", "playground", "school", "bus", "beach", "alley", "mall" })
                Assert.IsTrue(text.Contains("Assets/Scenes/Sets/" + scene + ".unity"), scene);
        }

        static string FindUp(string folder, string file)
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                string path = Path.Combine(dir.FullName, folder, file);
                if (File.Exists(path)) return path;
                dir = dir.Parent;
            }
            Assert.Fail(file + " was not found");
            return "";
        }

        [Test]
        public void LostChildIsOnceAndTheHelperNeverMovesThem()
        {
            var director = new FamilyDirector();
            var episode = new LostEpisode();
            var mind = new BoundedMind(4);
            Assert.IsFalse(episode.Enabled);
            Assert.IsFalse(episode.TryBegin(director, LocationId.Store, FamilySeats.Son, TownContract.WalkStage));
            episode.Enabled = true;
            Assert.IsFalse(episode.TryBegin(director, LocationId.Home, FamilySeats.Son, TownContract.WalkStage));
            Assert.IsFalse(episode.TryBegin(director, LocationId.Store, FamilySeats.Son, 2));
            Assert.IsTrue(episode.TryBegin(director, LocationId.Store, FamilySeats.Son, TownContract.WalkStage));
            Assert.IsTrue(episode.Accidental);
            Assert.IsFalse(episode.ParentLeftOnPurpose);
            int guard = 0;
            while (episode.Active && guard++ < 12) episode.Step(true);
            Assert.IsTrue(episode.Reunited);
            Assert.LessOrEqual(episode.Ticks, LostEpisode.MaxTicks);
            Assert.IsTrue(episode.ParentVisible);
            Assert.LessOrEqual(episode.ParentDistance, LostEpisode.MaxParentDistance);
            Assert.IsFalse(episode.TouchedChild);
            Assert.IsFalse(episode.LedChildAway);
            Assert.IsTrue(episode.HelperStayed);
            Assert.IsTrue(episode.HelperIsSafe);
            Assert.IsTrue(episode.NoScolding);
            Assert.IsTrue(episode.Explained);
            int calm = 0;
            while (episode.Distress > LostEpisode.DistressCalm && calm++ < 12) episode.Fade();
            Assert.LessOrEqual(episode.Distress, LostEpisode.DistressCalm);
            Assert.Greater(episode.Logged, 0);
            Assert.IsTrue(episode.LogPin(mind));
            Assert.IsTrue(mind.HasPin(LostEpisode.PinWhat, episode.Ticks));
            Assert.IsFalse(episode.TryBegin(director, LocationId.Mall, FamilySeats.Son, TownContract.WalkStage));
        }

        [Test]
        public void UnsettledDistressReunitesImmediately()
        {
            var director = new FamilyDirector();
            var episode = new LostEpisode { Enabled = true };
            Assert.IsTrue(episode.TryBegin(director, LocationId.Mall, FamilySeats.Daughter, TownContract.WalkStage));
            episode.Step(false);
            Assert.IsFalse(episode.Active);
            Assert.IsTrue(episode.Reunited);
            Assert.LessOrEqual(episode.Ticks, 2);
            Assert.IsFalse(episode.TouchedChild);
        }
    }
}
