using System.Collections;
using System.IO;
using System.Text;
using DreamMachine.Body;
using DreamMachine.Development;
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
                Assert.IsTrue(d.IsSelectiveCollisionVerified, d.name + " must use selective self-collision (not blanket exclusion).");
                Vector3 pos = d.WorldPosition;
                Assert.IsTrue(float.IsFinite(pos.x) && float.IsFinite(pos.y) && float.IsFinite(pos.z), d.name + " position non-finite.");
                Assert.Greater(pos.y, 0.01f, d.name + " fell through floor: y=" + pos.y);
                if (d.IsHeldByCaregiver)
                {
                    Assert.IsTrue(d.IsHeadSupported, d.name + " held by caregiver without head/neck support.");
                    Assert.Less(pos.y, 1.45f, d.name + " held height implausible: y=" + pos.y);
                }
                else
                {
                    Assert.Less(pos.y, 0.35f, d.name + " floating/suspended off floor: y=" + pos.y);
                    Assert.IsTrue(d.HasGroundContact, d.name + " must have real PhysX floor contact.");
                    Assert.Greater(d.TotalGroundReactionForceN, 5f, d.name + " missing real PhysX ground reaction force.");
                }
                Assert.Less(d.UnsupportedTranslationM, 0.03f, d.name + " had unsupported translation: " + d.UnsupportedTranslationM);
                Assert.Less(d.CurrentPeakAngularSpeed, 6.5f, $"{d.name} spinning/shaking: w={d.CurrentPeakAngularSpeed:F2} on {d.PeakAngularBone}");
                Assert.AreEqual(0, d.LastOverlaps, d.name + " has internal self-overlaps: " + d.LastOverlaps);
                if (d.CumulativeJointMotionRad > 0.05f) sawBabyBabble = true;
                csv.AppendLine($"{d.name},learner,{d.ShownStage},{pos.y:F3},{d.LeftFootGroundDistanceM:F4},{d.RightFootGroundDistanceM:F4},{d.MaxStanceFootSlipM:F4},{d.TotalGroundReactionForceN:F1},{d.UnsupportedTranslationM:F4},{d.StepCount},{d.MeanStrideLengthM:F3},{d.FallCount},{d.RecoveryCount},{d.CurrentPeakAngularSpeed:F2},{d.CurrentTiltErrorDeg:F1},{d.LastOverlaps},False");
                Debug.Log($"[GroundedLearner] {d.name}: stage={d.ShownStage}, y={pos.y:F3}m, held={d.IsHeldByCaregiver}, grf={d.TotalGroundReactionForceN:F1}N, unsup={d.UnsupportedTranslationM:F4}m, w={d.CurrentPeakAngularSpeed:F2}rad/s, overlaps={d.LastOverlaps}, motion={d.CumulativeJointMotionRad:F2}rad, peakExc={d.PeakLimbExcursionDeg:F1}deg");
            }
            Assert.IsTrue(sawBabyBabble, "Expected intentional newborn motor babbling motion.");
            Assert.AreEqual(0, app.CountActiveIntentionSpheres(), "Yellow Intention debug spheres must be hidden by default.");
            Assert.Greater(app.MeasureMentorMinArmTorsoClearance("father"), -0.005f, "Merlin arms must not penetrate torso.");
            Assert.Greater(app.MeasureMentorMinArmTorsoClearance("mother"), -0.005f, "Marie arms must not penetrate torso.");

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

        [UnityTest]
        public IEnumerator CompleteParentInfantCaregivingSequencesAndContinuousFootagePlayMode()
        {
            _appGo = new GameObject("DreamMachineCaregivingPlayTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();

            var sim = app.Simulation;
            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            InfantState arthurState = sim.GetInfantState("son");
            InfantState aliceState = sim.GetInfantState("daughter");
            Assert.IsNotNull(arthurState);
            Assert.IsNotNull(aliceState);
            Assert.AreEqual(0f, arthurState.CaregiverTrust[0], 1e-5f);
            Assert.AreEqual(0f, arthurState.CaregiverTrust[1], 1e-5f);
            Assert.AreEqual(0f, aliceState.CaregiverTrust[0], 1e-5f);
            Assert.AreEqual(0f, aliceState.CaregiverTrust[1], 1e-5f);

            // Clean close-up camera framing Merlin, Marie, Arthur, and Alice facing forward on the play mat.
            app.SetDemoCamera(new Vector3(0f, 0.62f, 1.38f), 178f, 22f, 3.05f);

            var learners = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            var mentors = Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None);
            EmbodimentDriver arthurDriver = null, aliceDriver = null;
            for (int i = 0; i < learners.Length; i++)
            {
                if (learners[i].name == "Arthur") arthurDriver = learners[i];
                else if (learners[i].name == "Alice") aliceDriver = learners[i];
            }
            Assert.IsNotNull(arthurDriver);
            Assert.IsNotNull(aliceDriver);

            // Advance 2 sim ticks so walkers publish their first Pose (Intent=true), verifying spheres stay hidden by default.
            sim.RunTicks(2);
            yield return new WaitForFixedUpdate();
            yield return null;

            // Verify selective self-collision (NOT blanket exclusion) and hidden yellow intention markers by default.
            Assert.IsTrue(arthurDriver.IsSelectiveCollisionVerified, "Arthur must use selective self-collision filtering.");
            Assert.IsTrue(aliceDriver.IsSelectiveCollisionVerified, "Alice must use selective self-collision filtering.");
            Assert.Greater(arthurDriver.SelectiveCollisionActivePairs, 40, "Non-adjacent limb/torso collisions must remain enabled.");
            Assert.AreEqual(0, app.CountActiveIntentionSpheres(), "Intention markers must be hidden by default.");

            // Verify toggling intention markers on/off works and markers are excluded from Squire eye camera.
            app.ShowIntentionMarkers = true;
            yield return null;
            Assert.GreaterOrEqual(app.CountActiveIntentionSpheres(), 1, "Explicitly enabling intention markers should show them.");
            Assert.IsTrue(app.CaptureFirstPersonEyeNow(), "Eye capture should succeed while hiding debug markers.");
            app.ShowIntentionMarkers = false;
            yield return null;
            Assert.AreEqual(0, app.CountActiveIntentionSpheres(), "Disabling intention markers must hide them again.");

            bool canRender = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            string seqDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage", "caregiving"));
            if (canRender) Directory.CreateDirectory(seqDir);
            int seqFrame = 0;
            int stepCounter = 0;
            var timeline = new StringBuilder();
            timeline.AppendLine("step,phase_tag,arthur_y,arthur_disc,arthur_cry,arthur_beh,arthur_care,arthur_held,arthur_exc_deg,alice_y,alice_disc,alice_cry,alice_beh,alice_care,alice_held,alice_exc_deg,merlin_clear_m,marie_clear_m");

            void CaptureSequenceFrame(string milestoneName = null)
            {
                if (!canRender || Camera.main == null) return;
                CaptureCameraPng(Camera.main, Path.Combine(seqDir, $"seq_{seqFrame:0000}.png"), 960, 540);
                seqFrame++;
                if (!string.IsNullOrEmpty(milestoneName))
                    CaptureCameraPng(Camera.main, Path.Combine(seqDir, milestoneName + ".png"), 960, 540);
            }

            void RecordTimeline(string tag)
            {
                float mc = app.MeasureMentorMinArmTorsoClearance("father");
                float mac = app.MeasureMentorMinArmTorsoClearance("mother");
                timeline.AppendLine($"{stepCounter},{tag},{arthurDriver.WorldPosition.y:F3},{arthurState.Discomfort:F2},{arthurState.CryIntensity:F2},{arthurState.CurrentBehavior},{arthurState.CarePhase},{arthurDriver.IsHeldByCaregiver},{arthurDriver.PeakLimbExcursionDeg:F1},{aliceDriver.WorldPosition.y:F3},{aliceState.Discomfort:F2},{aliceState.CryIntensity:F2},{aliceState.CurrentBehavior},{aliceState.CarePhase},{aliceDriver.IsHeldByCaregiver},{aliceDriver.PeakLimbExcursionDeg:F1},{mc:F3},{mac:F3}");
            }

            // PHASE 1: Spontaneous newborn movement while comfortable (~2.2s real-time)
            for (int f = 0; f < 110; f++)
            {
                if ((f % 2) == 0) sim.RunTicks(1);
                yield return new WaitForFixedUpdate();
                yield return null;
                stepCounter++;
                if (f == 45) CaptureSequenceFrame("01_spontaneous_newborns");
                else if ((f % 6) == 0) CaptureSequenceFrame();
                if ((f % 10) == 0) RecordTimeline("spontaneous");
            }
            Assert.Greater(arthurDriver.PeakLimbExcursionDeg, 25f, $"Arthur barely moved during spontaneous exploration: {arthurDriver.PeakLimbExcursionDeg:F1} deg");
            Assert.Greater(aliceDriver.PeakLimbExcursionDeg, 25f, $"Alice barely moved during spontaneous exploration: {aliceDriver.PeakLimbExcursionDeg:F1} deg");
            Assert.Greater(arthurDriver.PeakHandLiftAbovePelvisM, 0.03f, "Arthur arms did not visibly lift off the mat.");
            Assert.Greater(aliceDriver.PeakHandLiftAbovePelvisM, 0.03f, "Alice arms did not visibly lift off the mat.");
            Assert.IsTrue(arthurDriver.HasGroundContact, "Arthur must rest physically on the mat.");
            Assert.IsTrue(aliceDriver.HasGroundContact, "Alice must rest physically on the mat.");
            Assert.AreEqual(0, arthurDriver.LastOverlaps, "Arthur self-overlap detected during spontaneous movement.");
            Assert.AreEqual(0, aliceDriver.LastOverlaps, "Alice self-overlap detected during spontaneous movement.");

            // PHASE 2: Sequence 1 — Arthur experiences hunger discomfort -> crying/flailing -> parent approaches, kneels,
            // physically picks up with head support, feeds & cradles -> discomfort & hunger drop -> returns safely to mat!
            Assert.IsTrue(app.TriggerInfantNeedForDemo("son", InfantNeedKind.Hungry, 0.68f));
            float arthurHungerBefore = arthur.Body.Hunger;
            float arthurDiscBefore = arthurState.Discomfort;
            bool arthurSawCry = false, arthurSawApproach = false, arthurSawKneel = false, arthurSawHeld = false, arthurSawFeed = false, arthurReturned = false;
            int arthurCaregiver = -1;

            for (int f = 0; f < 460; f++)
            {
                if ((f % 2) == 0) sim.RunTicks(1);
                yield return new WaitForFixedUpdate();
                yield return null;
                stepCounter++;

                if (arthurState.MotorCommand.IsCrying && !arthurSawCry)
                {
                    arthurSawCry = true;
                    CaptureSequenceFrame("02_arthur_crying_flailing");
                }
                if (arthurState.CarePhase == CaregivingPhase.Approaching && !arthurSawApproach)
                {
                    arthurSawApproach = true;
                    arthurCaregiver = app.GetActiveCaregiverSeatForInfant("son");
                    CaptureSequenceFrame("03_parent_approaching_arthur");
                }
                if (arthurState.CarePhase == CaregivingPhase.KneelingCheck && !arthurSawKneel)
                {
                    arthurSawKneel = true;
                    CaptureSequenceFrame("04_parent_kneeling_arthur");
                }
                if (arthurDriver.IsHeldByCaregiver && arthurDriver.WorldPosition.y > 0.90f && arthurState.CarePhase == CaregivingPhase.Feeding && !arthurSawHeld)
                {
                    arthurSawHeld = true;
                    Assert.IsTrue(arthurDriver.IsHeadSupported, "Parent pickup must maintain head/neck support.");
                    CaptureSequenceFrame("05_parent_holding_feeding_arthur");
                }
                if (arthurState.CarePhase == CaregivingPhase.Feeding) arthurSawFeed = true;
                if (arthurSawHeld && arthurState.CarePhase == CaregivingPhase.ReturningToMat && (f % 12) == 0)
                    CaptureSequenceFrame("06_parent_returning_arthur");
                if ((f % 6) == 0) CaptureSequenceFrame();
                if ((f % 10) == 0) RecordTimeline("arthur_care");

                if (arthurSawHeld && !arthurDriver.IsHeldByCaregiver && arthurState.CarePhase == CaregivingPhase.Idle && arthurDriver.HasGroundContact)
                {
                    arthurReturned = true;
                    break;
                }
            }

            Assert.IsTrue(arthurSawCry, "Arthur should cry/flail when hungry.");
            Assert.IsTrue(arthurSawKneel, "Parent must physically kneel beside Arthur to check before pickup.");
            Assert.IsTrue(arthurSawHeld && arthurSawFeed, "Parent must physically pick up, hold, and feed Arthur.");
            Assert.Greater(arthurDriver.MaxHeldHeightM, 0.72f, $"Arthur must physically leave the floor into parent's arms (maxY={arthurDriver.MaxHeldHeightM:F2}m).");
            Assert.IsTrue(arthurReturned, "Parent must safely return Arthur to the play mat.");
            Assert.Less(arthurDriver.WorldPosition.y, 0.25f, "Returned Arthur must rest back on the play mat.");
            Assert.Less(arthur.Body.Hunger, arthurHungerBefore - 0.15f, "Feeding must measurably lower Arthur's hunger.");
            Assert.Less(arthurState.Discomfort, arthurDiscBefore - 0.18f, "Caregiving must measurably reduce Arthur's discomfort.");
            Assert.GreaterOrEqual(arthurState.CareEpisodesReceived, 1);
            Assert.Greater(Mathf.Max(arthurState.CaregiverTrust[0], arthurState.CaregiverTrust[1]), 0.12f, "Arthur must earn caregiver trust from lived care.");
            Assert.IsNotNull(arthur.State.Library.GetOrNull("care:relief:hungry"), "Library III must record Arthur's lived hunger relief.");

            // PHASE 3: Sequence 2 — Alice under a different circumstance (Startled + Lonely -> crying -> parent approaches,
            // kneels, physically picks up with head support, rocks & soothes -> returns safely to mat -> comfortable exploration!)
            Assert.IsTrue(app.TriggerInfantNeedForDemo("daughter", InfantNeedKind.Startled, 0.65f));
            Assert.IsTrue(app.TriggerInfantNeedForDemo("daughter", InfantNeedKind.Lonely, 0.66f));
            float aliceDiscBefore = aliceState.Discomfort;
            bool aliceSawCry = false, aliceSawHeld = false, aliceReturned = false;
            int aliceCaregiver = -1;

            for (int f = 0; f < 460; f++)
            {
                if ((f % 2) == 0) sim.RunTicks(1);
                yield return new WaitForFixedUpdate();
                yield return null;
                stepCounter++;

                if (aliceState.MotorCommand.IsCrying && !aliceSawCry)
                {
                    aliceSawCry = true;
                    CaptureSequenceFrame("07_alice_startled_crying");
                }
                if (aliceCaregiver < 0 && aliceState.CarePhase != CaregivingPhase.Idle)
                    aliceCaregiver = app.GetActiveCaregiverSeatForInfant("daughter");
                if (aliceDriver.IsHeldByCaregiver && aliceDriver.WorldPosition.y > 0.90f && !aliceSawHeld)
                {
                    aliceSawHeld = true;
                    Assert.IsTrue(aliceDriver.IsHeadSupported, "Parent pickup of Alice must maintain head/neck support.");
                    CaptureSequenceFrame("08_parent_holding_soothing_alice");
                }
                if ((f % 6) == 0) CaptureSequenceFrame();
                if ((f % 10) == 0) RecordTimeline("alice_care");

                if (aliceSawHeld && !aliceDriver.IsHeldByCaregiver && aliceState.CarePhase == CaregivingPhase.Idle && aliceDriver.HasGroundContact)
                {
                    aliceReturned = true;
                    break;
                }
            }

            Assert.IsTrue(aliceSawCry, "Alice should express distress when startled/lonely.");
            Assert.IsTrue(aliceSawHeld, "Parent must physically pick up and soothe Alice.");
            Assert.Greater(aliceDriver.MaxHeldHeightM, 0.72f, $"Alice must physically leave floor into parent's arms (maxY={aliceDriver.MaxHeldHeightM:F2}m).");
            Assert.IsTrue(aliceReturned, "Parent must safely return Alice to the play mat.");
            Assert.Less(aliceDriver.WorldPosition.y, 0.25f, "Returned Alice must rest back on the play mat.");
            Assert.Less(aliceState.Discomfort, aliceDiscBefore - 0.18f, "Soothing must measurably lower Alice's discomfort.");
            Assert.GreaterOrEqual(aliceState.CareEpisodesReceived, 1);
            Assert.Greater(Mathf.Max(aliceState.CaregiverTrust[0], aliceState.CaregiverTrust[1]), 0.12f, "Alice must earn caregiver trust from lived care.");

            // PHASE 4: Post-care comfortable independent exploration on the play mat (~1.4s)
            // Keep Phase 4 strictly within daytime before the explicit night consolidation check below.
            if (sim.SimSeconds > WorldSimulation.AwakeLength - 4.5f)
                sim.SimSeconds = WorldSimulation.AwakeLength - 4.5f;
            float arthurMotionBefore = arthurDriver.CumulativeJointMotionRad;
            float aliceMotionBefore = aliceDriver.CumulativeJointMotionRad;
            for (int f = 0; f < 70; f++)
            {
                if ((f % 2) == 0) sim.RunTicks(1);
                yield return new WaitForFixedUpdate();
                yield return null;
                stepCounter++;
                if (f == 35) CaptureSequenceFrame("09_both_comfortable_exploring");
                else if ((f % 6) == 0) CaptureSequenceFrame();
                if ((f % 10) == 0) RecordTimeline("post_care_explore");
            }
            Assert.Greater(arthurDriver.CumulativeJointMotionRad - arthurMotionBefore, 0.15f, "Comfortable Arthur should continue independent exploration.");
            Assert.Greater(aliceDriver.CumulativeJointMotionRad - aliceMotionBefore, 0.15f, "Comfortable Alice should continue independent exploration.");

            // Verify zero arm-torso penetration on mentors and zero overlaps on infants after full caregiving sequences!
            float merlinClear = app.MeasureMentorMinArmTorsoClearance("father");
            float marieClear = app.MeasureMentorMinArmTorsoClearance("mother");
            Assert.Greater(merlinClear, -0.005f, $"Merlin arm-torso penetration detected: clearance={merlinClear:F3}m");
            Assert.Greater(marieClear, -0.005f, $"Marie arm-torso penetration detected: clearance={marieClear:F3}m");
            Assert.AreEqual(0, arthurDriver.LastOverlaps, "Arthur has self-overlaps after caregiving.");
            Assert.AreEqual(0, aliceDriver.LastOverlaps, "Alice has self-overlaps after caregiving.");
            Assert.AreEqual(0, app.CountActiveIntentionSpheres(), "Intention markers must remain hidden by default.");
            for (int i = 0; i < mentors.Length; i++)
            {
                Assert.Less(mentors[i].MaxStanceFootSlipM, 0.08f, mentors[i].name + " foot slid excessively during caregiving.");
                Assert.AreEqual(0f, mentors[i].UnsupportedTranslationM, 0.005f, mentors[i].name + " had unsupported translation.");
            }

            // Verify overnight dream consolidation reinforces lived caregiving associations.
            sim.SimSeconds = WorldSimulation.AwakeLength + 0.1f;
            yield return null;
            yield return null;
            Assert.IsNotNull(arthur.State.Library.GetOrNull("dream:care:day1"), "Arthur night dream consolidation must reinforce caregiving memories.");
            Assert.IsNotNull(alice.State.Library.GetOrNull("dream:care:day1"), "Alice night dream consolidation must reinforce caregiving memories.");

            string csvPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "caregiving-sequence-metrics.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(csvPath));
            File.WriteAllText(csvPath, timeline.ToString());
            Debug.Log($"[CaregivingPlayMode] PASSED! frames={seqFrame}, Arthur(cg={arthurCaregiver}, maxY={arthurDriver.MaxHeldHeightM:F2}m, exc={arthurDriver.PeakLimbExcursionDeg:F1}deg, disc={arthurDiscBefore:F2}->{arthurState.Discomfort:F2}, trustM={arthurState.CaregiverTrust[0]:F2}, trustMa={arthurState.CaregiverTrust[1]:F2}), Alice(cg={aliceCaregiver}, maxY={aliceDriver.MaxHeldHeightM:F2}m, exc={aliceDriver.PeakLimbExcursionDeg:F1}deg, disc={aliceDiscBefore:F2}->{aliceState.Discomfort:F2}, trustM={aliceState.CaregiverTrust[0]:F2}, trustMa={aliceState.CaregiverTrust[1]:F2}), clear=(M:{merlinClear:F3}m, Ma:{marieClear:F3}m).");
        }

        [UnityTest]
        public IEnumerator UninterruptedSevenDayDevelopmentSafetyAndContinuityPlayMode()
        {
            _appGo = new GameObject("DreamMachineMultiDayPlayTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();

            WorldSimulation sim = app.Simulation;
            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            InfantState arthurState = sim.GetInfantState("son");
            InfantState aliceState = sim.GetInfantState("daughter");
            Assert.IsNotNull(arthurState);
            Assert.IsNotNull(aliceState);

            app.SetDemoCamera(new Vector3(0f, 0.58f, 1.38f), 178f, 24f, 3.10f);

            var learners = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            var mentors = Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None);
            EmbodimentDriver arthurDriver = null, aliceDriver = null;
            MentorEmbodiment merlin = null, marie = null;
            for (int i = 0; i < learners.Length; i++)
            {
                if (learners[i].name == "Arthur") arthurDriver = learners[i];
                else if (learners[i].name == "Alice") aliceDriver = learners[i];
            }
            for (int i = 0; i < mentors.Length; i++)
            {
                if (mentors[i].name == "Merlin") merlin = mentors[i];
                else if (mentors[i].name == "Marie") marie = mentors[i];
            }
            Assert.IsNotNull(arthurDriver);
            Assert.IsNotNull(aliceDriver);
            Assert.IsNotNull(merlin);
            Assert.IsNotNull(marie);
            merlin.ResetSafetyMetrics();
            marie.ResetSafetyMetrics();

            bool canRender = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage", "multiday"));
            if (canRender) Directory.CreateDirectory(footageDir);
            int seqFrame = 0;

            void CaptureFrame(string tag = null)
            {
                if (!canRender || Camera.main == null) return;
                CaptureCameraPng(Camera.main, Path.Combine(footageDir, $"md_{seqFrame:0000}.png"), 960, 540);
                seqFrame++;
                if (!string.IsNullOrEmpty(tag))
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, tag + ".png"), 960, 540);
            }

            void CaptureEyeFrame(string tag)
            {
                if (!canRender) return;
                Transform head = arthurDriver.transform.Find("head");
                if (head == null) return;
                var eyeGo = new GameObject("TempEyeCam");
                eyeGo.transform.position = head.position + head.forward * 0.06f + Vector3.up * 0.03f;
                eyeGo.transform.rotation = Quaternion.LookRotation(head.forward, Vector3.up);
                var eyeCam = eyeGo.AddComponent<Camera>();
                eyeCam.fieldOfView = 72f;
                eyeCam.nearClipPlane = 0.04f;
                eyeCam.backgroundColor = Camera.main != null ? Camera.main.backgroundColor : Color.gray;
                eyeCam.clearFlags = CameraClearFlags.SolidColor;
                CaptureCameraPng(eyeCam, Path.Combine(footageDir, tag + ".png"), 640, 360);
                Object.Destroy(eyeGo);
            }

            var csv = new StringBuilder();
            csv.AppendLine("day,squire,age_days,posture,motor_stage,earned_milestones,highest_stage,quadruped_support,crawling_earned,curiosity,energy,hunger,care_episodes,actual_limb_motion_rad,day_limb_delta_rad,held_joint_motion_rad,max_held_bend_deg,max_roll_deg,max_chest_lift_m,total_crawl_m,goal_progress_m,alt_limb_cycles,crawl_traction_n,weight_transfer,peak_crawl_mps,sensory_obs,max_inactivity_s,min_merlin_foot_clear_m,min_marie_foot_clear_m,unsafe_step_rejections,lib3_count,lib3_appendices");

            bool capturedHeldFrame = false;
            bool capturedCrawlOrProneFrame = false;
            int crawlSeqCount = 0;
            int nextCrawlSeqFrame = 0;

            for (int day = 1; day <= 7; day++)
            {
                arthurDriver.ResetDailyActivityCounters();
                aliceDriver.ResetDailyActivityCounters();
                float startMotionA = arthurDriver.ActualLimbMotionRad;
                float startMotionB = aliceDriver.ActualLimbMotionRad;
                bool capturedMidDay = false;
                bool capturedMidSave = false;
                int dayFrames = 0;

                // End-of-day measurements captured while still awake right before sleep.
                InfantPostureMode awakePostureA = arthurState.PostureMode;
                InfantPostureMode awakePostureB = aliceState.PostureMode;
                while (!sim.IsNight && sim.DayIndex == day - 1 && dayFrames < 420)
                {
                    if ((sim.SimSeconds % WorldSimulation.DayLength) < WorldSimulation.AwakeLength - 0.6f)
                    {
                        awakePostureA = arthurState.PostureMode;
                        awakePostureB = aliceState.PostureMode;
                    }
                    sim.RunTicks(2);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    dayFrames++;

                    if (!capturedMidDay && dayFrames >= 45)
                    {
                        capturedMidDay = true;
                        CaptureFrame($"day{day}_midday");
                        if (day == 5) CaptureEyeFrame("day5_arthur_eye");
                    }
                    if (!capturedHeldFrame && ((arthurDriver.IsHeldByCaregiver && arthurDriver.WorldPosition.y > 0.85f) || (aliceDriver.IsHeldByCaregiver && aliceDriver.WorldPosition.y > 0.85f)) && (merlin.HoldWeight > 0.5f || marie.HoldWeight > 0.5f))
                    {
                        capturedHeldFrame = true;
                        CaptureFrame($"day{day}_held_3point_support");
                    }
                    if (!capturedCrawlOrProneFrame && ((!arthurDriver.IsHeldByCaregiver && arthurDriver.WorldPosition.y < 0.25f && arthurState.PostureMode >= InfantPostureMode.ProneTummyTime) || (!aliceDriver.IsHeldByCaregiver && aliceDriver.WorldPosition.y < 0.25f && aliceState.PostureMode >= InfantPostureMode.ProneTummyTime)))
                    {
                        capturedCrawlOrProneFrame = true;
                        CaptureFrame($"day{day}_prone_or_crawl");
                    }
                    if (day >= 3 && crawlSeqCount < 3 && dayFrames >= nextCrawlSeqFrame &&
                        ((!arthurDriver.IsHeldByCaregiver && arthurDriver.BalancedQuadrupedNow && arthurDriver.MeasuredCrawlDistanceM > 0.25f) ||
                         (!aliceDriver.IsHeldByCaregiver && aliceDriver.BalancedQuadrupedNow && aliceDriver.MeasuredCrawlDistanceM > 0.25f)))
                    {
                        crawlSeqCount++;
                        nextCrawlSeqFrame = dayFrames + 22;
                        CaptureFrame($"day{day}_crawl_seq_{crawlSeqCount}");
                    }
                    if (dayFrames > 15)
                    {
                        if (!arthurDriver.IsHeldByCaregiver && arthurState.CarePhase == CaregivingPhase.Idle && (sim.SimSeconds % WorldSimulation.DayLength) > 2.0f)
                            Assert.Less(arthurDriver.WorldPosition.y, 0.35f, $"Arthur left suspended in mid-air on Day {day} without caregiver hold.");
                        if (!aliceDriver.IsHeldByCaregiver && aliceState.CarePhase == CaregivingPhase.Idle && (sim.SimSeconds % WorldSimulation.DayLength) > 2.0f)
                            Assert.Less(aliceDriver.WorldPosition.y, 0.35f, $"Alice left suspended in mid-air on Day {day} without caregiver hold.");
                        if (arthurDriver.IsHeldByCaregiver && arthurDriver.WorldPosition.y > 0.55f)
                            Assert.IsTrue(merlin.HoldWeight > 0.05f || marie.HoldWeight > 0.05f, $"Arthur held at y={arthurDriver.WorldPosition.y:F2}m on Day {day} with zero mentor arm hold weight.");
                        if (aliceDriver.IsHeldByCaregiver && aliceDriver.WorldPosition.y > 0.55f)
                            Assert.IsTrue(merlin.HoldWeight > 0.05f || marie.HoldWeight > 0.05f, $"Alice held at y={aliceDriver.WorldPosition.y:F2}m on Day {day} with zero mentor arm hold weight.");
                    }
                    if (day == 4 && !capturedMidSave && dayFrames >= 90)
                    {
                        capturedMidSave = true;
                        byte[] midSnap = sim.CaptureCheckpoint();
                        WorldSimulation midRestored = WorldSimulation.RestoreCheckpoint(midSnap);
                        InfantState rA = midRestored.GetInfantState("son");
                        InfantState rB = midRestored.GetInfantState("daughter");
                        Assert.IsNotNull(rA);
                        Assert.IsNotNull(rB);
                        Assert.AreEqual(arthurState.Milestones.EarnedCount, rA.Milestones.EarnedCount);
                        Assert.AreEqual(aliceState.Milestones.EarnedCount, rB.Milestones.EarnedCount);
                        Assert.AreEqual(arthurState.PostureMode, rA.PostureMode);
                        Assert.AreEqual(arthur.State.Library.Count, midRestored.Find("son").State.Library.Count);
                    }
                    if ((day == 1 || day == 3 || day == 5 || day == 7) && (dayFrames % 30) == 0)
                        CaptureFrame();
                }

                // End-of-day measurements using final awake posture before sleep transition.
                float deltaMotionA = arthurDriver.ActualLimbMotionRad - startMotionA;
                float deltaMotionB = aliceDriver.ActualLimbMotionRad - startMotionB;
                float merlinMinClear = float.IsInfinity(merlin.MinInfantFootClearanceM) ? 0.50f : merlin.MinInfantFootClearanceM;
                float marieMinClear = float.IsInfinity(marie.MinInfantFootClearanceM) ? 0.50f : marie.MinInfantFootClearanceM;
                int totalRejections = merlin.UnsafeStepRejections + marie.UnsafeStepRejections;

                csv.AppendLine($"{day},Arthur,{arthur.Body.AgeDays:F2},{awakePostureA},{sim.Skeleton.Walkers[FamilySeats.Son].Stage},{arthurState.Milestones.EarnedCount},{arthurState.Milestones.HighestDemonstratedStage()},{arthurState.Milestones.QuadrupedSupport},{arthurState.Milestones.Crawling},{arthurState.PersistentCuriosity:F2},{arthur.Body.Energy:F2},{arthur.Body.Hunger:F2},{arthurState.CareEpisodesReceived},{arthurDriver.ActualLimbMotionRad:F2},{deltaMotionA:F2},{arthurDriver.HeldActiveJointMotionRad:F2},{arthurDriver.MaxHeldSpinalBendDeg:F1},{arthurState.Milestones.MaxMeasuredRollDeg:F1},{arthurState.Milestones.MaxMeasuredChestLiftM:F3},{arthurState.Milestones.TotalCrawlDistanceM:F3},{arthurState.Milestones.ForwardGoalProgressM:F3},{arthurState.Milestones.AlternatingLimbCycles},{arthurDriver.MeasuredCrawlTractionN:F2},{arthurDriver.MeasuredWeightTransferRatio:F2},{arthurState.Milestones.PeakCrawlSpeedMps:F3},{arthurState.Milestones.SensoryObservations},{arthurDriver.MaxAwakeInactivitySeconds:F2},{merlinMinClear:F3},{marieMinClear:F3},{totalRejections},{arthur.State.Library.Count},{arthur.State.Library.AppendixCount}");
                csv.AppendLine($"{day},Alice,{alice.Body.AgeDays:F2},{awakePostureB},{sim.Skeleton.Walkers[FamilySeats.Daughter].Stage},{aliceState.Milestones.EarnedCount},{aliceState.Milestones.HighestDemonstratedStage()},{aliceState.Milestones.QuadrupedSupport},{aliceState.Milestones.Crawling},{aliceState.PersistentCuriosity:F2},{alice.Body.Energy:F2},{alice.Body.Hunger:F2},{aliceState.CareEpisodesReceived},{aliceDriver.ActualLimbMotionRad:F2},{deltaMotionB:F2},{aliceDriver.HeldActiveJointMotionRad:F2},{aliceDriver.MaxHeldSpinalBendDeg:F1},{aliceState.Milestones.MaxMeasuredRollDeg:F1},{aliceState.Milestones.MaxMeasuredChestLiftM:F3},{aliceState.Milestones.TotalCrawlDistanceM:F3},{aliceState.Milestones.ForwardGoalProgressM:F3},{aliceState.Milestones.AlternatingLimbCycles},{aliceDriver.MeasuredCrawlTractionN:F2},{aliceDriver.MeasuredWeightTransferRatio:F2},{aliceState.Milestones.PeakCrawlSpeedMps:F3},{aliceState.Milestones.SensoryObservations},{aliceDriver.MaxAwakeInactivitySeconds:F2},{merlinMinClear:F3},{marieMinClear:F3},{totalRejections},{alice.State.Library.Count},{alice.State.Library.AppendixCount}");

                // Per-day non-negotiable vitality & safety assertions!
                Assert.Greater(deltaMotionA, 1.5f, $"Arthur lost physical limb vitality on Day {day} (delta={deltaMotionA:F2} rad).");
                Assert.Greater(deltaMotionB, 1.5f, $"Alice lost physical limb vitality on Day {day} (delta={deltaMotionB:F2} rad).");
                Assert.GreaterOrEqual(arthurState.PersistentCuriosity, 0.40f, $"Arthur curiosity collapsed on Day {day}.");
                Assert.GreaterOrEqual(aliceState.PersistentCuriosity, 0.40f, $"Alice curiosity collapsed on Day {day}.");
                Assert.Less(arthurDriver.MaxAwakeInactivitySeconds, 6.0f, $"Arthur became motionless on Day {day} ({arthurDriver.MaxAwakeInactivitySeconds:F1}s).");
                Assert.Less(aliceDriver.MaxAwakeInactivitySeconds, 6.0f, $"Alice became motionless on Day {day} ({aliceDriver.MaxAwakeInactivitySeconds:F1}s).");
                Assert.AreEqual(0, arthurDriver.LastOverlaps, $"Arthur overlap detected on Day {day}.");
                Assert.AreEqual(0, aliceDriver.LastOverlaps, $"Alice overlap detected on Day {day}.");
                Assert.Greater(merlinMinClear, 0.08f, $"Merlin stepped inside infant safety clearance on Day {day} ({merlinMinClear:F3}m).");
                Assert.Greater(marieMinClear, 0.08f, $"Marie stepped inside infant safety clearance on Day {day} ({marieMinClear:F3}m).");

                // Overnight sleep cycle: let any active ReturningToMat lay infants gently onto the mat before fast-forwarding sleep.
                int nightFrames = 0;
                while (sim.DayIndex < day && nightFrames < 220)
                {
                    bool stillLowering = arthurDriver.IsHeldByCaregiver || aliceDriver.IsHeldByCaregiver;
                    sim.RunTicks(stillLowering ? 2 : 16);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    nightFrames++;
                }
                Assert.GreaterOrEqual(sim.DayIndex, day, $"Day {day} did not roll cleanly into Day {day + 1}.");
            }

            // Final Day 7 assertions across safety, vitality, functional progression, libraries & continuity.
            CaptureFrame("day7_final_overview");
            string csvOutPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "multiday-development-metrics.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(csvOutPath));
            File.WriteAllText(csvOutPath, csv.ToString());

            Assert.GreaterOrEqual(arthurState.Milestones.EarnedCount, 3, $"Arthur demonstrated insufficient functional milestones over 7 days ({arthurState.Milestones.EarnedCount}).");
            Assert.GreaterOrEqual(aliceState.Milestones.EarnedCount, 3, $"Alice demonstrated insufficient functional milestones over 7 days ({aliceState.Milestones.EarnedCount}).");
            Assert.IsTrue(arthurState.Milestones.QuadrupedSupport, "Arthur must demonstrate balanced quadruped support.");
            Assert.IsTrue(aliceState.Milestones.QuadrupedSupport, "Alice must demonstrate balanced quadruped support.");
            Assert.IsTrue(arthurState.Milestones.Crawling, $"Arthur must earn independent Crawling (dist={arthurState.Milestones.TotalCrawlDistanceM:F3}m, goal={arthurState.Milestones.ForwardGoalProgressM:F3}m, alt={arthurState.Milestones.AlternatingLimbCycles}).");
            Assert.IsTrue(aliceState.Milestones.Crawling, $"Alice must earn independent Crawling (dist={aliceState.Milestones.TotalCrawlDistanceM:F3}m, goal={aliceState.Milestones.ForwardGoalProgressM:F3}m, alt={aliceState.Milestones.AlternatingLimbCycles}).");
            Assert.GreaterOrEqual(arthurState.Milestones.TotalCrawlDistanceM, 0.30f, "Arthur must physically crawl >= 0.30 m across Days 1-7.");
            Assert.GreaterOrEqual(aliceState.Milestones.TotalCrawlDistanceM, 0.30f, "Alice must physically crawl >= 0.30 m across Days 1-7.");
            Assert.GreaterOrEqual(arthurState.Milestones.ForwardGoalProgressM, 0.20f, "Arthur must demonstrate goal-directed forward crawl progress >= 0.20 m.");
            Assert.GreaterOrEqual(aliceState.Milestones.ForwardGoalProgressM, 0.20f, "Alice must demonstrate goal-directed forward crawl progress >= 0.20 m.");
            Assert.GreaterOrEqual(arthurState.Milestones.AlternatingLimbCycles, 3, "Arthur must alternate diagonal crawling limb support >= 3 cycles.");
            Assert.GreaterOrEqual(aliceState.Milestones.AlternatingLimbCycles, 3, "Alice must alternate diagonal crawling limb support >= 3 cycles.");
            Assert.Less(arthurDriver.UnsupportedTranslationM, 0.05f, "Arthur crawling must be contact-grounded without unsupported translation.");
            Assert.Less(aliceDriver.UnsupportedTranslationM, 0.05f, "Alice crawling must be contact-grounded without unsupported translation.");
            Assert.Less(merlin.UnsafeStepRejections + marie.UnsafeStepRejections, 80, "Proactive mentor pathfinding must avoid repeated unsafe step rejections.");
            Assert.GreaterOrEqual(arthurState.Milestones.SensoryObservations, 6, "Arthur needs ongoing sensory observations across days.");
            Assert.GreaterOrEqual(aliceState.Milestones.SensoryObservations, 6, "Alice needs ongoing sensory observations across days.");
            Assert.GreaterOrEqual(arthurState.CareEpisodesReceived + aliceState.CareEpisodesReceived, 2, "Parents must naturally engage with awake infants across 7 days.");
            if (arthurDriver.MaxHeldHeightM > 0.5f)
            {
                Assert.Greater(arthurDriver.HeldActiveJointMotionRad, 0.05f, "Arthur must remain actively moving while held, not lifeless.");
                Assert.Less(arthurDriver.MaxHeldSpinalBendDeg, 45f, "Arthur spinal bend while held exceeded safe threshold.");
            }
            if (aliceDriver.MaxHeldHeightM > 0.5f)
            {
                Assert.Greater(aliceDriver.HeldActiveJointMotionRad, 0.05f, "Alice must remain actively moving while held, not lifeless.");
                Assert.Less(aliceDriver.MaxHeldSpinalBendDeg, 45f, "Alice spinal bend while held exceeded safe threshold.");
            }
            Assert.AreEqual(0, app.CountActiveIntentionSpheres(), "Intention markers must stay hidden.");

            // Verify end-of-week sleep consolidation + checkpoint save + Unity physical placement preservation round-trip.
            sim.ConsolidateNightLearning();
            sim.OnMorningWake();
            Assert.IsTrue(arthurState.Milestones.Crawling, "Crawling milestone must persist across sleep/wake.");
            Assert.IsTrue(aliceState.Milestones.Crawling, "Crawling milestone must persist across sleep/wake.");
            Vector3 finalPosA = arthurDriver.WorldPosition;
            InfantPostureMode finalPostureA = arthurState.PostureMode;
            byte[] finalSnap = sim.CaptureCheckpoint();
            WorldSimulation finalRestored = WorldSimulation.RestoreCheckpoint(finalSnap);
            InfantState restoredSon = finalRestored.GetInfantState("son");
            Assert.AreEqual(arthurState.Milestones.EarnedCount, restoredSon.Milestones.EarnedCount);
            Assert.AreEqual(arthurState.Milestones.Crawling, restoredSon.Milestones.Crawling);
            Assert.AreEqual(arthurState.Milestones.TotalCrawlDistanceM, restoredSon.Milestones.TotalCrawlDistanceM, 1e-3f);
            Assert.AreEqual(arthurState.Milestones.ForwardGoalProgressM, restoredSon.Milestones.ForwardGoalProgressM, 1e-3f);
            Assert.AreEqual(arthurState.Milestones.AlternatingLimbCycles, restoredSon.Milestones.AlternatingLimbCycles);
            Assert.AreEqual(finalPostureA, restoredSon.PostureMode);
            arthurDriver.PreservePhysicalPlacement(finalPosA, arthurDriver.WorldYawDeg, BodyGrowth.HeightFraction(arthur.Body.AgeDays),
                finalPostureA <= InfantPostureMode.ProneTummyTime, finalPostureA);
            yield return new WaitForFixedUpdate();
            Assert.Less(Vector3.Distance(new Vector3(arthurDriver.WorldPosition.x, 0f, arthurDriver.WorldPosition.z), new Vector3(finalPosA.x, 0f, finalPosA.z)), 0.08f,
                "PreservePhysicalPlacement must retain the infant's real floor spot.");

            float merlinFinalClear = float.IsInfinity(merlin.MinInfantFootClearanceM) ? 0.50f : merlin.MinInfantFootClearanceM;
            float marieFinalClear = float.IsInfinity(marie.MinInfantFootClearanceM) ? 0.50f : marie.MinInfantFootClearanceM;
            Debug.Log($"[7DayPlayMode] PASSED! Arthur(milestones={arthurState.Milestones.EarnedCount}, stage={sim.Skeleton.Walkers[FamilySeats.Son].Stage}, quad={arthurState.Milestones.QuadrupedSupport}, crawlEarned={arthurState.Milestones.Crawling}, crawlDist={arthurState.Milestones.TotalCrawlDistanceM:F2}m, goal={arthurState.Milestones.ForwardGoalProgressM:F2}m, alt={arthurState.Milestones.AlternatingLimbCycles}, motion={arthurDriver.ActualLimbMotionRad:F1}rad, roll={arthurState.Milestones.MaxMeasuredRollDeg:F1}deg, sens={arthurState.Milestones.SensoryObservations}), Alice(milestones={aliceState.Milestones.EarnedCount}, stage={sim.Skeleton.Walkers[FamilySeats.Daughter].Stage}, quad={aliceState.Milestones.QuadrupedSupport}, crawlEarned={aliceState.Milestones.Crawling}, crawlDist={aliceState.Milestones.TotalCrawlDistanceM:F2}m, goal={aliceState.Milestones.ForwardGoalProgressM:F2}m, alt={aliceState.Milestones.AlternatingLimbCycles}, motion={aliceDriver.ActualLimbMotionRad:F1}rad, roll={aliceState.Milestones.MaxMeasuredRollDeg:F1}deg, sens={aliceState.Milestones.SensoryObservations}), clear=(M:{merlinFinalClear:F3}m, Ma:{marieFinalClear:F3}m), safeRejects=({merlin.UnsafeStepRejections},{marie.UnsafeStepRejections}), frames={seqFrame}.");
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
