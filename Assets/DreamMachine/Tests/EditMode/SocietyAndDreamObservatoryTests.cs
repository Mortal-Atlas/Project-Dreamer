using System;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SocietyAndDreamObservatoryTests
    {
        [Test]
        public void ExpandedThreeAndFourPairSocieties_PreserveFoundingCastSupportPrivacyAndIndividualSleep()
        {
            // 3-pair society: Merlin/Arthur, Marie/Alice, Elena/Leo.
            var session = ExpandableSocietySession.CreateDefaultMultiPairSociety(extraPairs: 1, seed: 501);
            Assert.AreEqual(6, session.Population.People.Count);
            Assert.AreEqual(3, session.Population.MentorCount);
            Assert.AreEqual(3, session.Population.BabyCount);

            // Preserve founding IDs & names.
            Assert.AreEqual("Merlin", session.Population.Find("father").DisplayName);
            Assert.AreEqual("Marie", session.Population.Find("mother").DisplayName);
            Assert.AreEqual("Arthur", session.Population.Find("son").DisplayName);
            Assert.AreEqual("Alice", session.Population.Find("daughter").DisplayName);

            // Also verify scaling cleanly to 4 pairs (8 people) without household-seat assumptions.
            PopulationConfig fourPair = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 2);
            Assert.AreEqual(8, fourPair.People.Count);
            Assert.AreEqual(4, fourPair.MentorCount);
            Assert.AreEqual(4, fourPair.BabyCount);

            SocietyMemberRecord arthur = session.GetMember("son");
            SocietyMemberRecord alice = session.GetMember("daughter");
            SocietyMemberRecord leo = session.GetMember("squire_3_leo");
            Assert.IsNotNull(leo);

            // Place Arthur & Alice in the courtyard briefly to trigger voluntary peer communication.
            session.MoveMember("son", "courtyard");
            session.MoveMember("daughter", "courtyard");
            session.MoveMember("squire_3_leo", "workshop");

            for (int step = 0; step < 5; step++)
                session.AdvanceStep(0.05);

            // Individualized sleep: put Leo to sleep while Arthur & Alice remain awake and keep running.
            leo.SleepPressure = 0.85f;
            session.SetSleeping("squire_3_leo", true);
            int arthurDecisionsBefore = arthur.State.Navigation.DecisionSequence;
            int leoDecisionsBefore = leo.State.Navigation.DecisionSequence;

            for (int step = 0; step < 4; step++)
                session.AdvanceStep(0.05);

            Assert.Greater(arthur.State.Navigation.DecisionSequence, arthurDecisionsBefore, "Awake Squires must continue while a peer sleeps.");
            Assert.AreEqual(leoDecisionsBefore, leo.State.Navigation.DecisionSequence, "Sleeping Squire must not execute awake decisions.");
            Assert.GreaterOrEqual(leo.State.Dreams.Episodes.Count, 1, "Individual sleep must record a DreamArchive episode.");
            Assert.Greater(session.Communications.Count, 0, "Co-located peers must emit voluntary peer communications.");

            // Peer communication is marked ExternalCommunicated in Library III, never firsthand Lived.
            Assert.IsTrue(alice.State.Library.All().Any(r => r.Origin == ExperienceOrigin.ExternalCommunicated));

            // Read-only snapshot isolation: mutating returned collections must not touch live state.
            SocietyReadOnlySnapshot ro = session.CaptureReadOnlyRoster();
            ro.MemberIds.Clear();
            Assert.AreEqual(6, session.Population.People.Count);
        }

        [Test]
        public void DreamArchive_AttachesLateRenderWithoutOverwritingLiveState_AndSurvivesCheckpoint()
        {
            var arthur = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 303 });
            arthur.Library.AppendExperience(
                "wake:obs:1", "Saw warm lantern light in workshop", "hex=#FFAA44", 0.75f, 10, "camera-observation",
                ExperienceOrigin.Observed);

            DreamArchive archive = arthur.EnsureDreams();
            DreamEpisodeRecord ep = archive.RecordSleepDreamEpisode(
                arthur,
                day: 1,
                startMs: 5000L,
                endMs: 5500L,
                sleepPressureAtOnset: 0.78f,
                possibilities: new[] { "v1:home-plan#3" },
                acousticFragments: new[] { "chime-motif-c4-g4" },
                queueExternalRender: true);

            Assert.AreEqual(DreamRenderStatus.Queued, ep.RenderStatus);
            Assert.AreEqual(1, ep.Media.Count);
            Assert.Greater(ep.SourceMemoryIds.Count, 0);

            // Advance live agent state further AFTER queueing render.
            arthur.Library.AppendExperience(
                "wake:obs:2", "Tested bench switch after waking", "switch=loose", 0.85f, 45, "direct-trial",
                ExperienceOrigin.Lived);
            int l3CountAfterWake = arthur.Library.Count;

            // Wrong owner must be rejected cleanly.
            bool wrongOwner = archive.TryAttachLateRenderResult("daughter", ep.EpisodeId, ep.InputChecksumSha256,
                new DreamMediaReference { ContentSha256 = "aaaa1111", RelativePath = "clip.mp4", MediaKind = "video", ByteSize = 2048 }, out _);
            Assert.IsFalse(wrongOwner);

            // Late valid render completes on the existing episode WITHOUT reverting later live Library III history.
            bool attached = archive.TryAttachLateRenderResult("son", ep.EpisodeId, ep.InputChecksumSha256,
                new DreamMediaReference
                {
                    ContentSha256 = "bbbb2222deadbeef",
                    RelativePath = "dreams/arthur_day1.mp4",
                    MediaKind = "video",
                    ByteSize = 4096,
                    BackendName = "LTX-Local",
                    ModelVersion = "ltx-v1",
                    GenerationSeed = "303",
                    ConfigSummary = "rtx4070-lowcost"
                },
                out string attachReason);

            Assert.IsTrue(attached, attachReason);
            Assert.AreEqual(DreamRenderStatus.Completed, ep.RenderStatus);
            Assert.AreEqual(2, ep.Media.Count);
            Assert.AreEqual(l3CountAfterWake, arthur.Library.Count, "Late dream intake must never roll back live Library III state.");

            // Duplicate artifact checksum must be rejected.
            bool dup = archive.TryAttachLateRenderResult("son", ep.EpisodeId, ep.InputChecksumSha256,
                new DreamMediaReference { ContentSha256 = "bbbb2222deadbeef", RelativePath = "dup.mp4", MediaKind = "video", ByteSize = 1024 }, out _);
            Assert.IsFalse(dup);

            // Honest null verification recorded without overwriting waking observations.
            Assert.IsTrue(archive.RecordWakingVerification(ep.EpisodeId, agreed: false, "waking-check-diverged-from-dream-fragment"));

            // Read-only observatory snapshot boundary.
            DreamArchive roSnap = archive.CaptureReadOnlySnapshot();
            roSnap.Episodes.Clear();
            Assert.AreEqual(1, arthur.Dreams.Episodes.Count);

            // Full AgentPersistentState JSON round-trip preserves DreamArchive faithfully.
            string json = arthur.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.IsNotNull(restored.Dreams);
            Assert.AreEqual(1, restored.Dreams.Episodes.Count);
            Assert.AreEqual(DreamRenderStatus.Completed, restored.Dreams.Episodes[0].RenderStatus);
            Assert.AreEqual(2, restored.Dreams.Episodes[0].Media.Count);
            Assert.IsTrue(restored.Dreams.Episodes[0].WakingVerificationRun);
            Assert.IsFalse(restored.Dreams.Episodes[0].WakingVerificationAgreed);
        }

        [Test]
        public void LocalDreamSpool_HandlesExpandedSocietyChildrenByRole()
        {
            PopulationConfig threePairs = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 1);
            WorldSimulation sim = WorldSimulation.Create(threePairs, QualityPreset.Phone, 77);
            Assert.AreEqual(3, sim.Children.Count);

            string tempDir = Path.Combine(Path.GetTempPath(), "dreamer_spool_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                // Add a valid camera dream on the 3rd Squire (not "son" or "daughter") to confirm role-based lookup works.
                SimChild thirdSquire = sim.Children[2];
                Assert.AreEqual("squire_3_leo", thirdSquire.Spec.Id);
                string patches = string.Join(";", Enumerable.Range(0, 6).Select(i => $"camera:{i % 4}:{i / 4}=#4080C0"));
                thirdSquire.State.Library.AppendExperience(
                    "dream:camera:day1",
                    "Reconstructed visual fragment",
                    patches,
                    1.0f,
                    10,
                    "dream-rgb-reconstruction");

                string spooledDir = LocalDreamSpool.Request(sim, day: 1, tempDir);
                Assert.IsNotNull(spooledDir, "LocalDreamSpool must pick up expanded Squires by MemberRole.Baby, not hardcoded IDs.");
                string reqJson = File.ReadAllText(Path.Combine(spooledDir, "request.json"));
                StringAssert.Contains("squire_3_leo", reqJson);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
