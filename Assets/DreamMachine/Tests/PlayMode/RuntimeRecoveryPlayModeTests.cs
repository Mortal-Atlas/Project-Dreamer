using System.Collections;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.UnityBridge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DreamMachine.PlayModeTests
{
    public sealed class RuntimeRecoveryPlayModeTests
    {
        GameObject _appGo;

        [TearDown]
        public void TearDown()
        {
            if (_appGo != null)
            {
                Object.DestroyImmediate(_appGo);
                _appGo = null;
            }
            if (DreamAudioRig.Instance != null) Object.DestroyImmediate(DreamAudioRig.Instance.gameObject);
            if (AmbiencePlayer.Instance != null) Object.DestroyImmediate(AmbiencePlayer.Instance.gameObject);
            foreach (var name in new[] { "Ground", "Household play and rest area", "People", "DreamAnchor", "Banner", "Home", "Roof", "Baby Eye", "Baby Segmentation", "MobileHud", "EventSystem", "Sun" })
            {
                var found = GameObject.Find(name);
                if (found != null) Object.DestroyImmediate(found);
            }
        }

        [UnityTest]
        public IEnumerator FreshNewLifeHasDay1Tick0AndStablePhysXBodies()
        {
            _appGo = new GameObject("DreamMachinePlayTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            Assert.IsNotNull(app.Simulation);
            Assert.AreEqual(0, app.Simulation.DayIndex);
            Assert.LessOrEqual(app.Simulation.TickCount, 2);
            Assert.IsFalse(app.Simulation.IsNight);

            SimChild arthur = app.Simulation.Find("son");
            SimChild alice = app.Simulation.Find("daughter");
            Assert.IsNotNull(arthur);
            Assert.IsNotNull(alice);
            Assert.Less(arthur.Body.AgeDays, 0.05f);
            Assert.Less(alice.Body.AgeDays, 0.05f);
            Assert.AreEqual(MotorStage.Lie, app.Simulation.Skeleton.Walkers[FamilySeats.Son].Stage);
            Assert.AreEqual(MotorStage.Lie, app.Simulation.Skeleton.Walkers[FamilySeats.Daughter].Stage);

            // Step real Unity PhysX FixedUpdates (~1.2 seconds of physics) so bodies settle and babble naturally.
            for (int f = 0; f < 60; f++)
            {
                yield return new WaitForFixedUpdate();
                if ((f % 10) == 0) yield return null;
            }

            var drivers = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            Assert.AreEqual(4, drivers.Length, "Expected 4 physically driven family bodies.");
            bool sawBabyBabble = false;
            for (int i = 0; i < drivers.Length; i++)
            {
                var d = drivers[i];
                Assert.IsTrue(d.HasRoot, d.name + " missing pelvis Rigidbody.");
                Vector3 pos = d.WorldPosition;
                Assert.IsTrue(float.IsFinite(pos.x) && float.IsFinite(pos.y) && float.IsFinite(pos.z), d.name + " position non-finite.");
                Assert.Greater(pos.y, 0.02f, d.name + " fell through floor: y=" + pos.y);
                Assert.Less(pos.y, 2.0f, d.name + " exploded vertically: y=" + pos.y);
                Assert.Less(d.CurrentPeakAngularSpeed, 5.5f, $"{d.name} spinning/shaking violently: w={d.CurrentPeakAngularSpeed:F2} on {d.PeakAngularBone}");
                Assert.AreEqual(0, d.LastOverlaps, d.name + " has internal self-overlaps: " + d.LastOverlaps);
                Assert.IsTrue(d.IsPhysicallyStable, $"{d.name} unstable: y={pos.y:F2}, w={d.CurrentPeakAngularSpeed:F2}, tilt={d.CurrentTiltErrorDeg:F1}, overlaps={d.LastOverlaps}");
                if ((d.name == "Arthur" || d.name == "Alice") && d.CumulativeJointMotionRad > 0.01f)
                    sawBabyBabble = true;
                Debug.Log($"[PlayModeBody] {d.name}: stage={d.ShownStage}, y={pos.y:F3}m, w={d.CurrentPeakAngularSpeed:F2}rad/s, tilt={d.CurrentTiltErrorDeg:F1}deg, overlaps={d.LastOverlaps}, motion={d.CumulativeJointMotionRad:F3}rad");
            }
            Assert.IsTrue(sawBabyBabble, "Expected intentional newborn motor babbling motion.");
            Debug.Log("[PlayModeVerify] Day1 newborn stability & babble PASSED for all 4 bodies (0 overlaps).");
        }

        [UnityTest]
        public IEnumerator AudioRigDefaultsQuietAndEnforcesIndependentChannelControls()
        {
            var rig = DreamAudioRig.Ensure();
            float prevMaster = rig.MasterVolume;
            float prevVoice = rig.VoiceVolume;
            float prevAmbience = rig.AmbienceVolume;
            float prevMusic = rig.MusicVolume;
            bool prevMuted = rig.Muted;
            try
            {
                rig.SetMuted(false);
                rig.SetMasterVolume(0.55f);
                rig.SetVoiceVolume(0.45f);
                rig.SetAmbienceVolume(0.08f);
                rig.SetMusicVolume(0.0f);
                yield return null;

                // Silence by default when nobody is vocalizing.
                rig.SilenceAllVoices();
                Assert.AreEqual(0, rig.ActiveVoiceCount);
                Assert.AreEqual(0f, rig.EffectiveMusicGain, 1e-5f);
                Assert.Greater(rig.EffectiveVoiceGain, 0f);
                Assert.Less(rig.EffectiveAmbienceGain, 0.05f, "Default ambience should stay gentle.");

                // Independent channel controls and mute override.
                rig.SetMusicVolume(0.5f);
                Assert.Greater(rig.EffectiveMusicGain, 0f);
                rig.SetVoiceVolume(0f);
                Assert.AreEqual(0f, rig.EffectiveVoiceGain, 1e-5f);
                rig.SetMuted(true);
                Assert.AreEqual(0f, rig.EffectiveVoiceGain, 1e-5f);
                Assert.AreEqual(0f, rig.EffectiveAmbienceGain, 1e-5f);
                Assert.AreEqual(0f, rig.EffectiveMusicGain, 1e-5f);
            }
            finally
            {
                rig.SetMasterVolume(prevMaster);
                rig.SetVoiceVolume(prevVoice);
                rig.SetAmbienceVolume(prevAmbience);
                rig.SetMusicVolume(prevMusic);
                rig.SetMuted(prevMuted);
            }
        }

        [UnityTest]
        public IEnumerator ClosedLoopPhysicalLearningOvernightConsolidationAndCheckpointWorkInPlayMode()
        {
            _appGo = new GameObject("DreamMachineLearningPlayTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();

            var sim = app.Simulation;
            var arthurWalker = sim.Skeleton.Walkers[FamilySeats.Son];
            Assert.IsTrue(arthurWalker.UseExternalPhysicalFeedback, "Play Mode must gate motor learning on Unity PhysX feedback.");

            // Run real Unity Play Mode Update + FixedUpdate frames across several physical feedback cycles.
            for (int step = 0; step < 6; step++)
            {
                sim.RunTicks(22);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            var aliceWalker = sim.Skeleton.Walkers[FamilySeats.Daughter];
            Assert.GreaterOrEqual(arthurWalker.PhysicalAttempts, 3, "Expected repeated real Unity PhysX feedback attempts for Arthur.");
            Assert.GreaterOrEqual(aliceWalker.PhysicalAttempts, 3, "Expected repeated real Unity PhysX feedback attempts for Alice.");
            Assert.Greater(arthurWalker.PhysicalSuccesses, 0, "Expected measurable physical success for Arthur.");
            Assert.Greater(arthur.State.Library.Count, 1, "Expected Library II + III records from Unity physics.");
            Assert.Greater(arthur.State.Library.AppendixCount, arthur.State.Library.Count, "Expected append-only Library III amendments across repeated attempts.");
            Assert.Greater(alice.State.Library.Count, 1, "Expected Alice to build her own independent memories.");

            // Verify all three libraries hold meaningful entries (Lib I anatomy/priors, Lib II hypotheses, Lib III lived evidence).
            Assert.Greater(arthur.State.Anatomy.AtAge(WorldSimulation.AnatomyAge(arthur.Body.AgeDays)).Height, 0.4f);
            bool hasLib2 = false, hasLib3 = false;
            foreach (var b in arthur.State.Library.All())
            {
                if (b.Id.StartsWith("hyp:")) hasLib2 = true;
                if (b.Id.StartsWith("skill:") || b.Id.StartsWith("affordance:")) hasLib3 = true;
            }
            Assert.IsTrue(hasLib2, "Expected Library II hypothesis records.");
            Assert.IsTrue(hasLib3, "Expected Library III firsthand physical outcome records.");

            // Transition cleanly into night and verify overnight consolidation & noise reduction.
            float noiseBefore = arthurWalker.ExplorationNoise;
            sim.SimSeconds = WorldSimulation.AwakeLength + 0.1f;
            yield return null;
            yield return null;
            Assert.IsTrue(sim.IsNight);
            Assert.GreaterOrEqual(arthurWalker.ConsolidatedDays, 1, "Expected overnight consolidation upon nightfall.");
            Assert.Less(arthurWalker.ExplorationNoise, noiseBefore, "Expected overnight consolidation to tighten exploration noise.");
            Assert.IsNotNull(arthur.State.Library.GetOrNull("sleep:consolidation"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("dream:consolidated:day1"));
            Debug.Log($"[PlayModeVerify] Learning & consolidation PASSED: Arthur attempts={arthurWalker.PhysicalAttempts}, successes={arthurWalker.PhysicalSuccesses}, err={arthurWalker.InitialAttemptError:F3}->{arthurWalker.LastAttemptError:F3}, lib3={arthur.State.Library.Count} ({arthur.State.Library.AppendixCount} apps).");

            // Verify checkpoint persistence round-trip preserves full learned state.
            string tempCheckpoint = Path.Combine(Path.GetTempPath(), "dreamer_playmode_" + System.Guid.NewGuid().ToString("N") + ".checkpoint");
            try
            {
                sim.SaveCheckpoint(tempCheckpoint);
                WorldSimulation restored = WorldSimulation.LoadCheckpoint(tempCheckpoint);
                Assert.IsNotNull(restored);
                Assert.AreEqual(sim.TickCount, restored.TickCount);
                Assert.AreEqual(arthur.State.Library.Count, restored.Find("son").State.Library.Count);
                Assert.AreEqual(arthurWalker.Stage, restored.Skeleton.Walkers[FamilySeats.Son].Stage);
            }
            finally
            {
                if (File.Exists(tempCheckpoint)) File.Delete(tempCheckpoint);
            }
        }
    }
}
