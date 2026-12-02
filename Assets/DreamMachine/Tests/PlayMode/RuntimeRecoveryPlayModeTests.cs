using System.Collections;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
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

            // Step real Unity PhysX FixedUpdates (~0.9 seconds of physics).
            for (int f = 0; f < 45; f++)
                yield return new WaitForFixedUpdate();

            var drivers = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            Assert.AreEqual(4, drivers.Length, "Expected 4 physically driven family bodies.");
            for (int i = 0; i < drivers.Length; i++)
            {
                var d = drivers[i];
                Assert.IsTrue(d.HasRoot, d.name + " missing pelvis Rigidbody.");
                Vector3 pos = d.WorldPosition;
                Assert.IsTrue(float.IsFinite(pos.x) && float.IsFinite(pos.y) && float.IsFinite(pos.z), d.name + " position non-finite.");
                Assert.Greater(pos.y, 0.02f, d.name + " fell through floor: y=" + pos.y);
                Assert.Less(pos.y, 2.0f, d.name + " exploded vertically: y=" + pos.y);
                Assert.Less(d.CurrentPeakAngularSpeed, 6.5f, d.name + " spinning/shaking violently: w=" + d.CurrentPeakAngularSpeed);
                Assert.AreEqual(0, d.LastOverlaps, d.name + " has internal self-overlaps: " + d.LastOverlaps);
                Assert.IsTrue(d.IsPhysicallyStable, $"{d.name} unstable: w={d.CurrentPeakAngularSpeed:F2}, tilt={d.CurrentTiltErrorDeg:F1}");
            }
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
            for (int step = 0; step < 5; step++)
            {
                sim.RunTicks(22);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            SimChild arthur = sim.Find("son");
            Assert.Greater(arthurWalker.PhysicalAttempts, 0, "Expected real Unity PhysX feedback attempts.");
            Assert.Greater(arthur.State.Library.Count, 0, "Expected Library III lived records from Unity physics.");
            Assert.Greater(arthur.State.Library.AppendixCount, 0, "Expected append-only Library III appendices.");

            // Transition cleanly into night and verify overnight consolidation.
            sim.SimSeconds = WorldSimulation.AwakeLength + 0.1f;
            yield return null;
            yield return null;
            Assert.IsTrue(sim.IsNight);
            Assert.GreaterOrEqual(arthurWalker.ConsolidatedDays, 1, "Expected overnight consolidation upon nightfall.");
            Assert.IsNotNull(arthur.State.Library.GetOrNull("sleep:consolidation"));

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
