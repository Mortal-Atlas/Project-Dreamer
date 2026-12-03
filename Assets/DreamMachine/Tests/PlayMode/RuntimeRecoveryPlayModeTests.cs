using System.Collections;
using System.IO;
using System.Text;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.UnityBridge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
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
        public IEnumerator SustainedGroundedLocomotionMentorsNewbornsAndCameraPlayMode()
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

            bool canRender = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
            if (canRender) Directory.CreateDirectory(footageDir);
            int savedFrames = 0;

            // Sustained real-time PlayMode session: 240 FixedUpdates (~4.8s real-time) with sim ticks advancing
            // through mentor walking, turning, stopping, object interactions, and newborn babbling.
            for (int f = 0; f < 240; f++)
            {
                if ((f % 2) == 0) app.Simulation.RunTicks(2);
                yield return new WaitForFixedUpdate();
                if ((f % 4) == 0) yield return null;
                if (canRender && (f % 30) == 0 && Camera.main != null)
                {
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, $"frame_{savedFrames:000}.png"), 960, 540);
                    savedFrames++;
                }
            }

            // 1. Verify competent adult mentors (Merlin & Marie) are separated from learner ragdolls.
            var mentors = Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None);
            var learners = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            Assert.AreEqual(2, mentors.Length, "Expected exactly 2 adult mentors (Merlin & Marie) on MentorEmbodiment.");
            Assert.AreEqual(2, learners.Length, "Expected exactly 2 developing learners (Arthur & Alice) on EmbodimentDriver.");

            var csv = new StringBuilder();
            csv.AppendLine("name,role,stage,y_m,left_foot_m,right_foot_m,max_slip_m,grf_n,unsupported_m,steps,stride_m,falls,recoveries,peak_w,tilt_deg,overlaps,vrm_active");

            int totalMentorSteps = 0;
            for (int i = 0; i < mentors.Length; i++)
            {
                var m = mentors[i];
                bool vrmFileExists = File.Exists(Path.Combine(Application.dataPath, "DreamMachineLocalAvatars", m.name + ".vrm"));
                bool vrmActive = m.transform.Find(m.name + " (local avatar)") != null;
                if (vrmFileExists)
                    Assert.IsTrue(vrmActive, m.name + ".vrm exists locally but failed to bind as skinned VRM avatar (silent primitive fallback).");
                totalMentorSteps += m.StepCount;
                Assert.AreEqual(0f, m.UnsupportedTranslationM, 0.005f, m.name + " had unsupported airborne translation.");
                Assert.Greater(m.StanceGroundReactionForceN, 400f, m.name + " missing stance ground support.");
                Assert.Less(m.MaxStanceFootSlipM, 0.08f, m.name + " stance foot slid excessively: " + m.MaxStanceFootSlipM);
                Assert.Less(Mathf.Min(m.LeftFootGroundDistanceM, m.RightFootGroundDistanceM), 0.03f, m.name + " floating above floor.");
                Assert.Less(m.PeakAngularSpeedRad, 4.5f, m.name + " spinning/shaking: w=" + m.PeakAngularSpeedRad);
                csv.AppendLine($"{m.name},mentor,Walk,{m.WorldPosition.y:F3},{m.LeftFootGroundDistanceM:F4},{m.RightFootGroundDistanceM:F4},{m.MaxStanceFootSlipM:F4},{m.StanceGroundReactionForceN:F1},{m.UnsupportedTranslationM:F4},{m.StepCount},{m.MeanStrideLengthM:F3},0,0,{m.PeakAngularSpeedRad:F2},{m.TiltErrorDeg:F1},0,{vrmActive}");
                Debug.Log($"[GroundedMentor] {m.name}: steps={m.StepCount}, stride={m.MeanStrideLengthM:F3}m, footY=({m.LeftFootGroundDistanceM:F3},{m.RightFootGroundDistanceM:F3})m, slip={m.MaxStanceFootSlipM:F4}m, grf={m.StanceGroundReactionForceN:F0}N, unsup={m.UnsupportedTranslationM:F4}m, vrm={vrmActive}");
            }
            Assert.GreaterOrEqual(totalMentorSteps, 2, "Expected mentors to complete actual grounded walking steps.");

            // 2. Verify developing learners (Arthur & Alice) rest genuinely on the PhysX floor collider (zero artificial suspension).
            bool sawBabyBabble = false;
            for (int i = 0; i < learners.Length; i++)
            {
                var d = learners[i];
                Assert.IsTrue(d.HasRoot, d.name + " missing pelvis Rigidbody.");
                Vector3 pos = d.WorldPosition;
                Assert.IsTrue(float.IsFinite(pos.x) && float.IsFinite(pos.y) && float.IsFinite(pos.z), d.name + " position non-finite.");
                Assert.Greater(pos.y, 0.01f, d.name + " fell through floor: y=" + pos.y);
                Assert.Less(pos.y, 0.35f, d.name + " floating/suspended off floor: y=" + pos.y);
                Assert.IsTrue(d.HasGroundContact, d.name + " must have real PhysX floor contact.");
                Assert.Greater(d.TotalGroundReactionForceN, 5f, d.name + " missing real PhysX ground reaction force.");
                Assert.Less(d.UnsupportedTranslationM, 0.03f, d.name + " had unsupported translation: " + d.UnsupportedTranslationM);
                Assert.Less(d.CurrentPeakAngularSpeed, 5.5f, $"{d.name} spinning/shaking: w={d.CurrentPeakAngularSpeed:F2} on {d.PeakAngularBone}");
                Assert.AreEqual(0, d.LastOverlaps, d.name + " has internal self-overlaps: " + d.LastOverlaps);
                if (d.CumulativeJointMotionRad > 0.05f) sawBabyBabble = true;
                csv.AppendLine($"{d.name},learner,{d.ShownStage},{pos.y:F3},{d.LeftFootGroundDistanceM:F4},{d.RightFootGroundDistanceM:F4},{d.MaxStanceFootSlipM:F4},{d.TotalGroundReactionForceN:F1},{d.UnsupportedTranslationM:F4},{d.StepCount},{d.MeanStrideLengthM:F3},{d.FallCount},{d.RecoveryCount},{d.CurrentPeakAngularSpeed:F2},{d.CurrentTiltErrorDeg:F1},{d.LastOverlaps},False");
                Debug.Log($"[GroundedLearner] {d.name}: stage={d.ShownStage}, y={pos.y:F3}m, grf={d.TotalGroundReactionForceN:F1}N, unsup={d.UnsupportedTranslationM:F4}m, w={d.CurrentPeakAngularSpeed:F2}rad/s, overlaps={d.LastOverlaps}, motion={d.CumulativeJointMotionRad:F2}rad");
            }
            Assert.IsTrue(sawBabyBabble, "Expected intentional newborn motor babbling motion.");

            // 3. Verify unobstructed first-person eye camera perception.
            Assert.IsNotNull(app.EyeCamera);
            Assert.LessOrEqual(app.EyeCamera.nearClipPlane, 0.03f, "First-person camera nearClipPlane must prevent head/close clipping.");
            Assert.IsTrue(app.CaptureFirstPersonEyeNow());
            if (canRender && app.EyeRenderTexture != null)
            {
                float eyeStdDev = SaveRenderTextureAndMeasureVariance(app.EyeRenderTexture, Path.Combine(footageDir, "eye_arthur.png"));
                Debug.Log($"[FirstPersonEye] Arthur eye capture variance={eyeStdDev:F4}, frames_saved={savedFrames}");
                Assert.Greater(eyeStdDev, 0.005f, "First-person eye camera appears occluded by a uniform self-mesh.");
            }

            string csvPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "grounded-locomotion-metrics.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(csvPath));
            File.WriteAllText(csvPath, csv.ToString());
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

                rig.SilenceAllVoices();
                Assert.AreEqual(0, rig.ActiveVoiceCount);
                Assert.AreEqual(0f, rig.EffectiveMusicGain, 1e-5f);
                Assert.Greater(rig.EffectiveVoiceGain, 0f);
                Assert.Less(rig.EffectiveAmbienceGain, 0.05f);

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
            var aliceWalker = sim.Skeleton.Walkers[FamilySeats.Daughter];
            Assert.IsTrue(arthurWalker.UseExternalPhysicalFeedback, "Play Mode must gate motor learning on Unity PhysX feedback.");

            // Allow newborns to touch down on real floor collider first.
            for (int settle = 0; settle < 12; settle++) yield return new WaitForFixedUpdate();

            for (int step = 0; step < 6; step++)
            {
                sim.RunTicks(22);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            Assert.GreaterOrEqual(arthurWalker.PhysicalAttempts, 3);
            Assert.GreaterOrEqual(aliceWalker.PhysicalAttempts, 3);
            Assert.Greater(arthurWalker.PhysicalSuccesses, 0);
            Assert.Greater(arthur.State.Library.Count, 1);
            Assert.Greater(arthur.State.Library.AppendixCount, arthur.State.Library.Count);
            Assert.Greater(alice.State.Library.Count, 1);

            Assert.Greater(arthur.State.Anatomy.AtAge(WorldSimulation.AnatomyAge(arthur.Body.AgeDays)).Height, 0.4f);
            bool hasLib2 = false, hasLib3 = false;
            foreach (var b in arthur.State.Library.All())
            {
                if (b.Id.StartsWith("hyp:")) hasLib2 = true;
                if (b.Id.StartsWith("skill:") || b.Id.StartsWith("affordance:")) hasLib3 = true;
            }
            Assert.IsTrue(hasLib2);
            Assert.IsTrue(hasLib3);

            float noiseBefore = arthurWalker.ExplorationNoise;
            sim.SimSeconds = WorldSimulation.AwakeLength + 0.1f;
            yield return null;
            yield return null;
            Assert.IsTrue(sim.IsNight);
            Assert.GreaterOrEqual(arthurWalker.ConsolidatedDays, 1);
            Assert.Less(arthurWalker.ExplorationNoise, noiseBefore);
            Assert.IsNotNull(arthur.State.Library.GetOrNull("sleep:consolidation"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("dream:consolidated:day1"));
            Debug.Log($"[PlayModeVerify] Learning & consolidation PASSED: Arthur attempts={arthurWalker.PhysicalAttempts}, successes={arthurWalker.PhysicalSuccesses}, err={arthurWalker.InitialAttemptError:F3}->{arthurWalker.LastAttemptError:F3}, lib3={arthur.State.Library.Count} ({arthur.State.Library.AppendixCount} apps).");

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

        static void CaptureCameraPng(Camera cam, string path, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            SaveRenderTextureAndMeasureVariance(rt, path);
            cam.targetTexture = prev;
            rt.Release();
            Object.Destroy(rt);
        }

        static float SaveRenderTextureAndMeasureVariance(RenderTexture rt, string path)
        {
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Color[] pixels = tex.GetPixels();
            double sum = 0, sumSq = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                double lum = 0.299 * pixels[i].r + 0.587 * pixels[i].g + 0.114 * pixels[i].b;
                sum += lum;
                sumSq += lum * lum;
            }
            Object.Destroy(tex);
            double mean = sum / System.Math.Max(1, pixels.Length);
            double var = System.Math.Max(0.0, sumSq / System.Math.Max(1, pixels.Length) - mean * mean);
            return (float)System.Math.Sqrt(var);
        }
    }
}
