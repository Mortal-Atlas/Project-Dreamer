using System.Collections;
using System.IO;
using System.Text;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.UnityBridge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.EventSystems;
using UnityEngine.UI;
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
            foreach (var name in new[] { "Ground", "Household play and rest area", "BattleSummonerTownWorld", "People", "DreamAnchor", "Banner", "Home", "Roof", "Baby Eye", "Baby Segmentation", "MobileHud", "EventSystem", "Sun" })
            {
                var found = GameObject.Find(name);
                if (found != null) Object.DestroyImmediate(found);
            }
        }

        [UnityTest]
        public IEnumerator AdultWalksAroundFurnitureOnApproach()
        {
            _appGo = new GameObject("AdultFurnitureNavigationFixture");
            var cabinet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabinet.transform.SetParent(_appGo.transform);
            cabinet.transform.position = new Vector3(0f, .45f, 0f);
            cabinet.transform.localScale = new Vector3(.68f, .9f, .78f);
            Physics.SyncTransforms();
            var obstacle = new FurnitureObstacle
            {
                Name = "Fixture cabinet", HorizontalBounds = cabinet.GetComponent<Collider>().bounds,
                BedPerson = -1, SeatItem = -1
            };
            var spec = new PersonSpec { Id = "route-fixture", DisplayName = "Adult", Role = MemberRole.Mentor };
            var body = CharacterFactory.Build(_appGo.transform, AppearanceCatalog.For(spec),
                cabinet.GetComponent<Renderer>().sharedMaterial, new HumanoidAnatomy(19), HumanoidAnatomy.AdultAgeDays);
            var mentor = body.gameObject.AddComponent<MentorEmbodiment>();
            mentor.ResetState(new Vector3(-1.5f, 0f, .15f), 90f);
            var goal = new Vector3(1.5f, 0f, .15f);
            var obstacles = new[] { obstacle };
            float largestStep = 0f;
            for (int step = 0; step < 150 && Vector3.Distance(mentor.WorldPosition, goal) > .14f; step++)
            {
                Vector3 before = mentor.WorldPosition;
                mentor.StepMentor(goal, null, null, false, false, false, default, 0f, .05f,
                    null, 0, false, 0f, 0f, obstacles, -1, -1);
                Vector3 after = mentor.WorldPosition;
                largestStep = Mathf.Max(largestStep, Vector3.Distance(before, after));
                Assert.IsFalse(Mathf.Abs(after.x) < .34f && Mathf.Abs(after.z) < .39f,
                    $"Adult entered the cabinet at {after}.");
            }
            Assert.Less(Vector3.Distance(mentor.WorldPosition, goal), .15f, "Adult must reach the approach point.");
            Assert.Less(largestStep, .15f, "Detour must travel by bounded steps.");
            Assert.GreaterOrEqual(mentor.StepCount, 2);
            yield return null;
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

            string activityPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "multiday-activity-budget.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(activityPath));
            File.WriteAllText(activityPath, "day,window,squire,native_s,world_s,carried_s,sleeping_s,resting_s,independent_limb_motion_s,exploration_intent_s,toy_play_intent_s,instruction_session_s,skill_intent_s,unclassified_idle_s,care_response_s,pickups,limb_delta_rad\n");

            System.Action SampleActivity(int day, string window, int slot, SimChild child, InfantState infant,
                EmbodimentDriver driver, out System.Action write)
            {
                double startWorld = sim.SimSeconds;
                double lastFixed = Time.fixedTimeAsDouble;
                long lastNative = app.CompletedNativePhysicsSteps;
                float startMotion = driver.ActualLimbMotionRad;
                float lastMotion = startMotion;
                bool previousHeld = driver.IsHeldByCaregiver;
                double native = 0, carried = 0, sleep = 0, rest = 0, moving = 0, explore = 0, play = 0;
                double instruction = 0, skill = 0, idle = 0, care = 0;
                int pickups = 0;

                write = () => File.AppendAllText(activityPath, System.FormattableString.Invariant(
                    $"{day},{window},{child.Spec.Id},{native:F3},{sim.SimSeconds - startWorld:F3},{carried:F3},{sleep:F3},{rest:F3},{moving:F3},{explore:F3},{play:F3},{instruction:F3},{skill:F3},{idle:F3},{care:F3},{pickups},{driver.ActualLimbMotionRad - startMotion:F4}\n"));

                return () =>
                {
                    long nativeSteps = app.CompletedNativePhysicsSteps;
                    double fixedTime = Time.fixedTimeAsDouble;
                    double elapsed = nativeSteps > lastNative
                        ? (nativeSteps - lastNative) * Time.fixedDeltaTime
                        : nativeSteps == 0 ? fixedTime - lastFixed : 0;
                    lastFixed = fixedTime;
                    lastNative = nativeSteps;
                    if (elapsed <= 0) return;

                    bool held = driver.IsHeldByCaregiver;
                    bool limbMotion = driver.ActualLimbMotionRad > lastMotion + 0.001f;
                    lastMotion = driver.ActualLimbMotionRad;
                    var behavior = infant.CurrentBehavior;
                    bool sleeping = behavior == InfantMotorBehavior.Sleeping;
                    bool resting = behavior == InfantMotorBehavior.CalmRest;
                    bool exploring = behavior is InfantMotorBehavior.ExploreKickWave or InfantMotorBehavior.GraspExplore
                        or InfantMotorBehavior.CrawlExplore or InfantMotorBehavior.PlayExploreToy;
                    bool playing = behavior == InfantMotorBehavior.PlayExploreToy;
                    bool receivingInstruction = sim.ActiveLessons[slot].IsActive && !sim.ActiveLessons[slot].LearnerDeclined;
                    bool attemptingSkill = behavior is InfantMotorBehavior.RollAttempt or InfantMotorBehavior.SitBalance
                        or InfantMotorBehavior.PullToStand or InfantMotorBehavior.CrawlExplore;

                    native += elapsed;
                    if (held && !previousHeld) pickups++;
                    previousHeld = held;
                    if (held) carried += elapsed;
                    if (sleeping) sleep += elapsed;
                    if (resting) rest += elapsed;
                    if (!held && !sleeping && limbMotion) moving += elapsed;
                    if (exploring) explore += elapsed;
                    if (playing) play += elapsed;
                    if (receivingInstruction) instruction += elapsed;
                    if (attemptingSkill) skill += elapsed;
                    if (infant.CarePhase is CaregivingPhase.Approaching or CaregivingPhase.KneelingCheck or
                        CaregivingPhase.PickingUp or CaregivingPhase.HoldingCradling or CaregivingPhase.Feeding or
                        CaregivingPhase.SoothingRocking or CaregivingPhase.ReturningToMat) care += elapsed;
                    if (!held && !sleeping && !resting && !limbMotion && !exploring && !receivingInstruction &&
                        !attemptingSkill && infant.CarePhase == CaregivingPhase.Idle) idle += elapsed;
                };
            }

            bool capturedHeldFrame = false;
            bool capturedCrawlOrProneFrame = false;
            int crawlSeqCount = 0;
            int nextCrawlSeqFrame = 0;

            for (int day = 1; day <= 7; day++)
            {
                var sampleArthur = SampleActivity(day, "awake", 0, arthur, arthurState, arthurDriver, out var writeArthur);
                var sampleAlice = SampleActivity(day, "awake", 1, alice, aliceState, aliceDriver, out var writeAlice);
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
                    sampleArthur();
                    sampleAlice();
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

                writeArthur();
                writeAlice();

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
                sampleArthur = SampleActivity(day, "overnight", 0, arthur, arthurState, arthurDriver, out writeArthur);
                sampleAlice = SampleActivity(day, "overnight", 1, alice, aliceState, aliceDriver, out writeAlice);
                int nightFrames = 0;
                while (sim.DayIndex < day && nightFrames < 220)
                {
                    bool stillLowering = arthurDriver.IsHeldByCaregiver || aliceDriver.IsHeldByCaregiver;
                    sim.RunTicks(stillLowering ? 2 : 16);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    sampleArthur();
                    sampleAlice();
                    nightFrames++;
                }
                writeArthur();
                writeAlice();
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

        [UnityTest]
        public IEnumerator RecordsNaturalMorningApproachWithoutFurnitureInterventions()
        {
            _appGo = new GameObject("Natural morning approach");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            app.SetHouseholdInquiryTracing(true);
            var world = app.Simulation;
            app.SetSimulationSpeed(5f);
            var learners = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            var mentors = Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None);
            var arthur = System.Array.Find(learners, driver => driver.name.Contains("Arthur"));
            var alice = System.Array.Find(learners, driver => driver.name.Contains("Alice"));
            var merlin = System.Array.Find(mentors, mentor => mentor.name.Contains("Merlin"));
            var marie = System.Array.Find(mentors, mentor => mentor.name.Contains("Marie"));
            var arthurBed = GameObject.Find("Arthur's bed").transform;
            var aliceBed = GameObject.Find("Alice's bed").transform;
            var rows = new StringBuilder("tick,learner,phase,stage_x,stage_z,route,parent_x,parent_z,parent_kneels,parent_bed,learner_x,learner_y,learner_z,mattress_n,carry_fraction,caregiver_vertical_n,physics_steps\n");
            float arthurLift = 0f, aliceLift = 0f;
            int next = 0;
            bool extended = System.Environment.GetEnvironmentVariable("DREAMER_LONG_INQUIRY") == "1";
            float finalTime = (extended ? 2f : 1f) * WorldSimulation.DayLength + 16f;
            float wallEnd = Time.realtimeSinceStartup + (extended ? 75f : 40f);
            try
            {
                while (world.SimSeconds < finalTime && Time.realtimeSinceStartup < wallEnd)
                {
                    yield return null;
                    if (world.TickCount < next) continue;
                    next = world.TickCount + 4;
                    Record("son", arthur, merlin, arthurBed);
                    Record("daughter", alice, marie, aliceBed);
                    if (arthur.IsHeldByCaregiver) arthurLift = Mathf.Max(arthurLift, arthur.WorldPosition.y);
                    if (alice.IsHeldByCaregiver) aliceLift = Mathf.Max(aliceLift, alice.WorldPosition.y);
                }
                Assert.GreaterOrEqual(world.SimSeconds, finalTime);
                Assert.Greater(arthurLift, .55f, "Native steps must physically lift Arthur during caregiver support.");
                Assert.Greater(aliceLift, .55f, "Native steps must physically lift Alice during caregiver support.");
            }
            finally
            {
                var folder = Path.Combine(Application.dataPath, "..", "Logs");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "phase2-natural-morning.csv"), rows.ToString());
                var inquiry = new StringBuilder("learner,tick,record,statement,evidence\n");
                foreach (string learner in new[] { "son", "daughter" })
                {
                    var journal = world.Find(learner).State.Library;
                    foreach (string recordId in new[] { "phase4:decisions:visual-reach", "phase4:effects:visual-reach" })
                    {
                        var record = journal.GetOrNull(recordId);
                        if (record == null) continue;
                        foreach (var entry in record.Appendices)
                            inquiry.AppendLine(string.Join(",", learner, entry.Timestamp.ToString(), recordId,
                                DreamMachine.Util.CsvTable.Escape(entry.NewStatement), DreamMachine.Util.CsvTable.Escape(entry.Evidence)));
                    }
                }
                File.WriteAllText(Path.Combine(folder, "phase4-ordinary-inquiry.csv"), inquiry.ToString());
                File.WriteAllText(Path.Combine(folder, "phase5-inquiry-totals.csv"), app.HouseholdInquiryTraceCsv(totals: true));
                File.WriteAllText(Path.Combine(folder, "phase5-inquiry-events.csv"), app.HouseholdInquiryTraceCsv());
            }

            void Record(string id, EmbodimentDriver learner, MentorEmbodiment parent, Transform mattress)
            {
                app.TryReadCaregivingApproach(id, out Vector3 stage, out string route);
                Vector3 body = learner.WorldPosition;
                Vector3 adult = parent.WorldPosition;
                rows.AppendLine(System.FormattableString.Invariant(
                    $"{world.TickCount},{id},{app.GetCaregivingPhaseForInfant(id)},{stage.x:F3},{stage.z:F3},{route},{adult.x:F3},{adult.z:F3},{parent.IsKneelingForInfant},{parent.BedPhase},{body.x:F3},{body.y:F3},{body.z:F3},{learner.MattressReactionN(mattress):F3},{learner.CareSupportWeight:F3},{learner.CaregiverVerticalForceN:F3},{app.CompletedNativePhysicsSteps}"));
            }
        }

        [UnityTest]
        public IEnumerator PhysicalContinuityFurnitureSittingAndSleepingPlayMode()
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            string prevCheckpointPath = checkpointPath + ".previous";
            byte[] backupCheckpoint = File.Exists(checkpointPath) ? File.ReadAllBytes(checkpointPath) : null;
            byte[] backupPrev = File.Exists(prevCheckpointPath) ? File.ReadAllBytes(prevCheckpointPath) : null;
            var transfers = new StringBuilder("transfer,tick,learner,phase,x_m,y_m,z_m,carry_fraction,applied_vertical_n,bed_reaction_n,total_ground_reaction_n,parent_x_m,parent_y_m,parent_z_m,parent_kneeling,parent_bed_phase,approach_leg,stage_x_m,stage_z_m\n");
            string transferPath = Path.Combine(Application.dataPath, "..", "Logs", "phase2-bed-approach.csv");


            try
            {
                _appGo = new GameObject("DreamMachineP0AContinuityPlayTest");
                var app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
                app.StartNewLife();
                yield return null;

                bool canRender = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
                string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
                if (canRender) Directory.CreateDirectory(footageDir);
                var csv = new StringBuilder();
                csv.AppendLine("phase,subject,joint_sep_m,overlaps,min_y_m,hips_y_m,head_y_m,foot_y_m,torso_up_y,torso_up_z,bed_phase,seated,ok");

                void Snap(string label)
                {
                    if (!canRender || Camera.main == null) return;
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, label + ".png"), 960, 540);
                }

                // 1. Verify ALL structural furniture is grounded on floor (minY ~= 0) and has non-trigger colliders.
                string[] groundedNames =
                {
                    "Sofa", "Left seat", "Right seat",
                    "Merlin's bed", "Marie's bed", "Arthur's bed", "Alice's bed",
                    "Supply shelf", "Supply table",
                    "North wall", "South wall left", "South wall right", "West wall", "East wall"
                };
                for (int i = 0; i < groundedNames.Length; i++)
                {
                    GameObject go = GameObject.Find(groundedNames[i]);
                    Assert.IsNotNull(go, "Missing furniture/wall: " + groundedNames[i]);
                    var cols = go.GetComponentsInChildren<Collider>();
                    Assert.Greater(cols.Length, 0, groundedNames[i] + " missing colliders.");
                    float minColY = float.MaxValue;
                    for (int c = 0; c < cols.Length; c++)
                    {
                        Assert.IsFalse(cols[c].isTrigger, groundedNames[i] + " collider should be solid, not trigger.");
                        if (cols[c].bounds.min.y < minColY) minColY = cols[c].bounds.min.y;
                    }
                    Assert.LessOrEqual(Mathf.Abs(minColY), 0.02f, $"{groundedNames[i]} floats above floor: minY={minColY:F3}m");
                    csv.AppendLine($"furniture,{groundedNames[i]},0.000,0,{minColY:F3},0,0,0,0,0,0,False,True");
                }

                var drivers = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
                var mentors = Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None);
                Assert.AreEqual(2, drivers.Length);
                Assert.AreEqual(2, mentors.Length);
                EmbodimentDriver arthurD = drivers[0].name.Contains("Arthur") ? drivers[0] : drivers[1];
                EmbodimentDriver aliceD = drivers[0].name.Contains("Alice") ? drivers[0] : drivers[1];
                MentorEmbodiment merlin = mentors[0].name.Contains("Merlin") ? mentors[0] : mentors[1];
                MentorEmbodiment marie = mentors[0].name.Contains("Marie") ? mentors[0] : mentors[1];

                // Settle infants briefly on mat so spontaneous motion is active.
                for (int s = 0; s < 40; s++)
                {
                    if ((s % 2) == 0) app.Simulation.RunTicks(1);
                    yield return new WaitForFixedUpdate();
                }

                // 2. Pause / Resume 3x loop: zero bone drift, zero limb separation, motion continues on Resume.
                for (int cycle = 0; cycle < 3; cycle++)
                {
                    app.PauseSimulation();
                    yield return new WaitForFixedUpdate();
                    Vector3 arthurPausedPos = arthurD.WorldPosition;
                    Vector3 alicePausedPos = aliceD.WorldPosition;
                    for (int f = 0; f < 15; f++) yield return new WaitForFixedUpdate();
                    Assert.Less(Vector3.Distance(arthurD.WorldPosition, arthurPausedPos), 0.003f, $"Arthur drifted while paused cycle {cycle}.");
                    Assert.Less(Vector3.Distance(aliceD.WorldPosition, alicePausedPos), 0.003f, $"Alice drifted while paused cycle {cycle}.");
                    Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                    Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                    app.ResumeSimulation();
                    for (int f = 0; f < 20; f++)
                    {
                        if ((f % 2) == 0) app.Simulation.RunTicks(1);
                        yield return new WaitForFixedUpdate();
                    }
                    Assert.AreEqual(0, arthurD.LastOverlaps);
                    Assert.AreEqual(0, aliceD.LastOverlaps);
                    Assert.IsTrue(arthurD.VerifyNoDuplicatePhysicsComponents(out string detA), detA);
                    Assert.IsTrue(aliceD.VerifyNoDuplicatePhysicsComponents(out string detB), detB);
                }

                // Save and load through the visible simulation controls during active gameplay.
                ClickRuntimeButton("Reset layout");
                Vector3 preSaveArthur = arthurD.WorldPosition;
                Vector3 preSaveAlice = aliceD.WorldPosition;
                Snap("p0a_01_before_continue");
                ClickRuntimeButton("Save");
                for (int rep = 0; rep < 3; rep++)
                {
                    var before = app.Simulation;
                    ClickRuntimeButton("Load Save");
                    Assert.AreNotSame(before, app.Simulation);
                    yield return new WaitForFixedUpdate();
                    Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f, $"Arthur limbs separated immediately after Continue {rep}: {arthurD.MeasureMaxJointAnchorSeparationM():F4}m");
                    Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f, $"Alice limbs separated immediately after Continue {rep}: {aliceD.MeasureMaxJointAnchorSeparationM():F4}m");
                    for (int f = 0; f < 25; f++)
                    {
                        if ((f % 2) == 0) app.Simulation.RunTicks(1);
                        yield return new WaitForFixedUpdate();
                    }
                    Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f, $"Arthur limbs separated post-Continue {rep}.");
                    Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f, $"Alice limbs separated post-Continue {rep}.");
                    Assert.AreEqual(0, arthurD.LastOverlaps);
                    Assert.AreEqual(0, aliceD.LastOverlaps);
                    Assert.IsTrue(arthurD.VerifyNoDuplicatePhysicsComponents(out string dA), dA);
                    Assert.IsTrue(aliceD.VerifyNoDuplicatePhysicsComponents(out string dB), dB);
                }
                Assert.Less(Vector3.Distance(new Vector3(arthurD.WorldPosition.x, 0f, arthurD.WorldPosition.z),
                    new Vector3(preSaveArthur.x, 0f, preSaveArthur.z)), 0.18f, "Arthur XZ position shifted excessively on Continue.");
                Assert.Less(Vector3.Distance(new Vector3(aliceD.WorldPosition.x, 0f, aliceD.WorldPosition.z),
                    new Vector3(preSaveAlice.x, 0f, preSaveAlice.z)), 0.18f, "Alice XZ position shifted excessively on Continue.");
                Snap("p0a_02_after_continue");
                csv.AppendLine($"continue,Arthur,{arthurD.MeasureMaxJointAnchorSeparationM():F4},{arthurD.LastOverlaps},0,{arthurD.WorldPosition.y:F3},0,0,0,0,0,False,True");
                csv.AppendLine($"continue,Alice,{aliceD.MeasureMaxJointAnchorSeparationM():F4},{aliceD.LastOverlaps},0,{aliceD.WorldPosition.y:F3},0,0,0,0,0,False,True");

                // Verify RestoreWorld pauses cleanly with zero limb spread, then resume.
                app.RestoreWorld();
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(app.Paused, "RestoreWorld should leave simulation paused.");
                Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                app.ResumeSimulation();

                // Record the entire chair and bedside transitions from an overview camera.
                int motionFrame = 0;
                void CaptureMotion(int fixedFrame)
                {
                    if (!canRender || fixedFrame % 3 != 0 || Camera.main == null) return;
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, $"p0a_motion_{motionFrame++:0000}.png"), 640, 360);
                }
                app.SetDemoCamera(new Vector3(0f, .60f, 1.6f), 160f, 35f, 6.6f);
                app.TrySeatMentor("father", 6);
                app.TrySeatMentor("mother", -2);
                for (int f = 0; f < 600; f++)
                {
                    if ((f % 4) == 0) app.Simulation.RunTicks(1);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    CaptureMotion(f);
                    if (merlin.IsSeatedNow && marie.IsSeatedNow && merlin.SeatedWeight >= 0.90f && marie.SeatedWeight >= 0.90f)
                        break;
                }
                Assert.IsTrue(merlin.IsSeatedNow, $"Merlin did not sit on Left chair (pos={merlin.WorldPosition}, sw={merlin.SeatedWeight:F2}, hold={merlin.IsHoldingInfant}, kneel={merlin.IsKneelingForInfant}).");
                Assert.IsTrue(marie.IsSeatedNow, $"Marie did not sit on Sofa (pos={marie.WorldPosition}, sw={marie.SeatedWeight:F2}, hold={marie.IsHoldingInfant}, kneel={marie.IsKneelingForInfant}).");
                if (app.TryGetAvatarPostureMetrics("father", out Vector3 fHips, out Vector3 fHead, out Vector3 fLFoot, out Vector3 fRFoot, out Vector3 fUp))
                {
                    Assert.LessOrEqual(fHips.y, 0.62f, $"Merlin seated VRoid hips too high (hovering): {fHips.y:F3}m");
                    Assert.GreaterOrEqual(fHips.y, 0.36f, $"Merlin seated VRoid hips too low: {fHips.y:F3}m");
                    Assert.LessOrEqual(Mathf.Min(fLFoot.y, fRFoot.y), 0.18f, $"Merlin seated feet floating: L={fLFoot.y:F3}, R={fRFoot.y:F3}");
                    csv.AppendLine($"seated,Merlin,0,0,0,{fHips.y:F3},{fHead.y:F3},{Mathf.Min(fLFoot.y, fRFoot.y):F3},{fUp.y:F3},{fUp.z:F3},0,True,True");
                }
                if (app.TryGetAvatarPostureMetrics("mother", out Vector3 mHips, out Vector3 mHead, out Vector3 mLFoot, out Vector3 mRFoot, out Vector3 mUp))
                {
                    Assert.LessOrEqual(mHips.y, 0.64f, $"Marie seated sofa VRoid hips too high: {mHips.y:F3}m");
                    Assert.GreaterOrEqual(mHips.y, 0.38f, $"Marie seated sofa VRoid hips too low: {mHips.y:F3}m");
                    Assert.LessOrEqual(Mathf.Min(mLFoot.y, mRFoot.y), 0.18f, $"Marie seated sofa feet floating: L={mLFoot.y:F3}, R={mRFoot.y:F3}");
                    csv.AppendLine($"seated,Marie,0,0,0,{mHips.y:F3},{mHead.y:F3},{Mathf.Min(mLFoot.y, mRFoot.y):F3},{mUp.y:F3},{mUp.z:F3},0,True,True");
                }
                app.SetDemoCamera(new Vector3(-1.7f, 0.55f, 2.8f), 155f, 22f, 2.4f);
                yield return null;
                Snap("p0a_03_mentor_seated");
                app.ClearDemoCamera();
                app.TrySeatMentor("father", -1);
                app.TrySeatMentor("mother", -1);

                var arthurBed = GameObject.Find("Arthur's bed").transform;
                var aliceBed = GameObject.Find("Alice's bed").transform;
                void RecordTransfer(string transfer, string id, EmbodimentDriver driver, Transform mattress)
                {
                    Vector3 p = driver.WorldPosition;
                    var mentor = id == "son" ? merlin : marie;
                    Vector3 parent = mentor.WorldPosition;
                    app.TryReadCaregivingApproach(id, out Vector3 stage, out string approach);
                    transfers.AppendLine(System.FormattableString.Invariant(
                        $"{transfer},{app.Simulation.TickCount},{id},{app.GetCaregivingPhaseForInfant(id)},{p.x:F4},{p.y:F4},{p.z:F4},{driver.CareSupportWeight:F3},{driver.CaregiverVerticalForceN:F3},{driver.MattressReactionN(mattress):F3},{driver.TotalGroundReactionForceN:F3},{parent.x:F4},{parent.y:F4},{parent.z:F4},{mentor.IsKneelingForInfant},{mentor.BedPhase},{approach},{stage.x:F4},{stage.z:F4}"));
                }

                // 5. Night transition & proper bed sleeping (NO mentors standing upright on beds!).
                int guardTicks = 0;
                int initialBedDiscontinuities = app.NativePositionDiscontinuities;
                bool supportedArthur = false, supportedAlice = false;
                while (app.Simulation.SimSeconds % WorldSimulation.DayLength < WorldSimulation.AwakeLength - DreamMachineApp.BedtimePreparationSeconds &&
                    guardTicks < 900)
                {
                    app.Simulation.RunTicks(12);
                    guardTicks += 12;
                }
                app.SetDemoCamera(new Vector3(0f, .52f, .6f), 186f, 35f, 6.8f);
                int bedtimeDay = app.Simulation.DayIndex;
                for (int f = 0; f < 1500 && app.Simulation.DayIndex == bedtimeDay; f++)
                {
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    CaptureMotion(f);
                    if (f % 5 == 0)
                    {
                        RecordTransfer("bedtime", "son", arthurD, arthurBed);
                        RecordTransfer("bedtime", "daughter", aliceD, aliceBed);
                    }
                    if (f % 60 == 0) Snap($"priority-bedtime-{f:D4}");
                    supportedArthur |= arthurD.IsHeldByCaregiver && arthurD.IsHeadSupported;
                    supportedAlice |= aliceD.IsHeldByCaregiver && aliceD.IsHeadSupported;
                    if (merlin.BedPhase == MentorBedPhase.Sleeping && marie.BedPhase == MentorBedPhase.Sleeping)
                        break;
                }
                string bedTrace = $"clock={app.Simulation.SimSeconds:F2} " +
                    $"Merlin={merlin.WorldPosition} Arthur={arthurD.WorldPosition} care={app.GetCaregivingPhaseForInfant("son")} " +
                    $"Marie={marie.WorldPosition} Alice={aliceD.WorldPosition} care={app.GetCaregivingPhaseForInfant("daughter")}";
                Assert.AreEqual(MentorBedPhase.Sleeping, merlin.BedPhase, bedTrace);
                Assert.AreEqual(MentorBedPhase.Sleeping, marie.BedPhase, bedTrace);
                Assert.GreaterOrEqual(merlin.SleepReclineWeight, 0.95f);
                Assert.GreaterOrEqual(marie.SleepReclineWeight, 0.95f);

                if (app.TryGetAvatarPostureMetrics("father", out fHips, out fHead, out fLFoot, out fRFoot, out fUp))
                {
                    Assert.Less(Mathf.Abs(fUp.y), 0.35f, $"Merlin sleeping VRoid torso is standing upright (up.y={fUp.y:F2})!");
                    Assert.Less(fUp.z, -0.60f, $"Merlin head not oriented toward pillow (-Z): up.z={fUp.z:F2}");
                    Assert.Less(fHips.y, 0.58f, $"Merlin sleeping hips floating: {fHips.y:F3}m");
                    Assert.Less(fHead.y, 0.65f, $"Merlin sleeping head floating: {fHead.y:F3}m");
                    Assert.GreaterOrEqual(Mathf.Min(fLFoot.y, fRFoot.y), BedRest.MattressHeight,
                        "Merlin's sleeping feet entered the mattress.");
                    var fBoard = GameObject.Find("Merlin's bed").transform.Find("Headboard").GetComponent<Collider>();
                    Assert.Greater(fHead.z - fBoard.bounds.max.z, .07f, "Merlin's head entered the headboard.");
                    csv.AppendLine($"sleep,Merlin,0,0,0,{fHips.y:F3},{fHead.y:F3},{Mathf.Min(fLFoot.y, fRFoot.y):F3},{fUp.y:F3},{fUp.z:F3},{(int)merlin.BedPhase},False,True");
                }
                if (app.TryGetAvatarPostureMetrics("mother", out mHips, out mHead, out mLFoot, out mRFoot, out mUp))
                {
                    Assert.Less(Mathf.Abs(mUp.y), 0.35f, $"Marie sleeping VRoid torso is standing upright (up.y={mUp.y:F2})!");
                    Assert.Less(mUp.z, -0.60f, $"Marie head not oriented toward pillow (-Z): up.z={mUp.z:F2}");
                    Assert.Less(mHips.y, 0.58f, $"Marie sleeping hips floating: {mHips.y:F3}m");
                    Assert.Less(mHead.y, 0.65f, $"Marie sleeping head floating: {mHead.y:F3}m");
                    Assert.GreaterOrEqual(Mathf.Min(mLFoot.y, mRFoot.y), BedRest.MattressHeight,
                        "Marie's sleeping feet entered the mattress.");
                    var mBoard = GameObject.Find("Marie's bed").transform.Find("Headboard").GetComponent<Collider>();
                    Assert.Greater(mHead.z - mBoard.bounds.max.z, .07f, "Marie's head entered the headboard.");
                    csv.AppendLine($"sleep,Marie,0,0,0,{mHips.y:F3},{mHead.y:F3},{Mathf.Min(mLFoot.y, mRFoot.y):F3},{mUp.y:F3},{mUp.z:F3},{(int)marie.BedPhase},False,True");
                }
                Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.AreEqual(0, arthurD.LastOverlaps);
                Assert.AreEqual(0, aliceD.LastOverlaps);
                Assert.Greater(arthurD.WorldPosition.y, 0.25f, "Arthur should rest on his bed mattress at night.");
                Assert.Greater(aliceD.WorldPosition.y, 0.25f, "Alice should rest on her bed mattress at night.");

                Assert.IsTrue(supportedArthur && supportedAlice, "Each learner must be physically supported during bedtime transport.");
                Assert.AreEqual(initialBedDiscontinuities, app.NativePositionDiscontinuities,
                    "Bedtime must not write an atomic position.");

                Snap("p0a_04_night_sleeping_room");
                app.SetDemoCamera(new Vector3(2.08f, 0.42f, -0.80f), 140f, 26f, 2.2f);
                yield return null;
                Snap("p0a_05_mentor_bed_closeup");
                app.ClearDemoCamera();

                // Save and ContinueSavedLife WHILE SLEEPING.
                app.SaveAll();
                Assert.IsTrue(app.ContinueSavedLife());
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.AreEqual(MentorBedPhase.Sleeping, merlin.BedPhase);
                Assert.AreEqual(MentorBedPhase.Sleeping, marie.BedPhase);

                // Morning wake-up: mentors get out of bed cleanly onto the floor; infants return to the mat cleanly.
                guardTicks = 0;
                while (app.Simulation.IsNight && guardTicks < 450)
                {
                    app.Simulation.RunTicks(8);
                    guardTicks += 8;
                }
                Assert.IsFalse(app.Simulation.IsNight, "Simulation failed to reach morning.");
                yield return null;
                bool morningArthur = false, morningAlice = false, bothOnMat = false;
                for (int f = 0; f < 1050; f++)
                {
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    if (f % 5 == 0)
                    {
                        RecordTransfer("morning", "son", arthurD, arthurBed);
                        RecordTransfer("morning", "daughter", aliceD, aliceBed);
                    }
                    if (f % 60 == 0) Snap($"priority-morning-{f:D4}");
                    morningArthur |= arthurD.IsHeldByCaregiver && arthurD.IsHeadSupported;
                    morningAlice |= aliceD.IsHeldByCaregiver && aliceD.IsHeadSupported;
                    bothOnMat = OnMat(arthurD) && OnMat(aliceD);
                    CaptureMotion(f);
                    if (bothOnMat && morningArthur && morningAlice) break;
                }
                Assert.AreEqual(MentorBedPhase.Awake, merlin.BedPhase);
                Assert.AreEqual(MentorBedPhase.Awake, marie.BedPhase);
                if (app.TryGetAvatarPostureMetrics("mother", out mHips, out mHead, out mLFoot, out mRFoot, out mUp))
                {
                    Assert.Greater(mUp.y, 0.80f, $"Marie should be upright again in morning: up.y={mUp.y:F2}");
                }
                Assert.Less(arthurD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.Less(aliceD.MeasureMaxJointAnchorSeparationM(), 0.025f);
                Assert.IsTrue(morningArthur && morningAlice,
                    $"Morning carry missing: Arthur={morningArthur} Alice={morningAlice}.");
                Assert.IsTrue(bothOnMat, $"Morning landing: Arthur={arthurD.WorldPosition}, Alice={aliceD.WorldPosition}.");
                static bool OnMat(EmbodimentDriver driver) => !driver.IsHeldByCaregiver &&
                    driver.HasGroundContact && driver.WorldPosition.y < .35f && driver.WorldPosition.z > .55f;
                Snap("p0a_06_morning_awake");

                string csvPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p0a-continuity-furniture-sleep-metrics.csv"));
                Directory.CreateDirectory(Path.GetDirectoryName(csvPath));
                File.WriteAllText(csvPath, csv.ToString());
                Debug.Log("[P0-A] PlayMode verification PASSED: Pause/Resume, Continue/Restore, Grounded Furniture/Colliders, Real Sitting, Proper Bed Lifecycle & Sleep Continuity.");
            }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(transferPath));
                File.WriteAllText(transferPath, transfers.ToString());
                if (backupCheckpoint != null) File.WriteAllBytes(checkpointPath, backupCheckpoint);
                else if (File.Exists(checkpointPath)) File.Delete(checkpointPath);
                if (backupPrev != null) File.WriteAllBytes(prevCheckpointPath, backupPrev);
                else if (File.Exists(prevCheckpointPath)) File.Delete(prevCheckpointPath);
            }
        }

        [UnityTest]
        public IEnumerator LoadSaveButtonRestoresDevelopmentAndNativeHouseholdBodies()
        {
            string path = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(path, path + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            _appGo = new GameObject("DreamMachineHouseholdPhysicsTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;

            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
            var sphere = ball.GetComponent<SphereCollider>();
            var seam = ball.transform.Find("Ball seam");
            var shell = ball.transform.Find("Ball shell");
            var block = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var ground = GameObject.Find("Ground").GetComponent<BoxCollider>();
            var floor = GameObject.Find("Floor");
            Assert.AreEqual(1, ball.GetComponentsInChildren<Collider>().Length);
            Assert.AreEqual(1, ball.GetComponentsInChildren<Rigidbody>().Length);
            Assert.AreEqual(HouseholdLife.BallRadius, sphere.radius);
            Assert.AreEqual(Vector3.zero, sphere.center);
            Assert.IsTrue(ball.useGravity);
            Assert.AreEqual(CollisionDetectionMode.ContinuousSpeculative, ball.collisionDetectionMode);
            Assert.AreEqual(0, floor.GetComponentsInChildren<Collider>().Length);
            Assert.That(ground.bounds.max.y, Is.EqualTo(floor.GetComponent<Renderer>().bounds.max.y).Within(.0001f));
            Assert.AreEqual(ball.transform, seam.parent);
            Assert.AreEqual(Vector3.zero, seam.localPosition);
            Assert.AreEqual(Vector3.zero, shell.localPosition);
            var props = Object.FindObjectsByType<HouseholdPropContact>(FindObjectsSortMode.None);
            // The walking equipment is deployed separately. Every standard prop must still be present.
            Assert.AreEqual((int)HouseholdBody.PushWalker, props.Length);
            Assert.IsFalse(app.Simulation.Home.ReadPhysicalBody(HouseholdBody.PushWalker, out _));
            foreach (var prop in props)
            {
                var body = prop.GetComponent<Rigidbody>();
                var colliders = prop.GetComponentsInChildren<Collider>();
                Assert.IsNotNull(body);
                Assert.IsTrue(body.useGravity && !body.isKinematic);
                Assert.Greater(colliders.Length, 0);
                Assert.Greater(prop.GetComponentsInChildren<Renderer>().Length, 0);
                foreach (var collider in colliders)
                    Assert.IsTrue(collider.enabled && !collider.isTrigger && collider.attachedRigidbody == body);
            }

            var drivers = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            Assert.AreEqual(2, drivers.Length);
            var arthur = drivers[0].name.Contains("Arthur") ? drivers[0] : drivers[1];
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            string footage = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p0a-runtime-frames"));
            if (render) Directory.CreateDirectory(footage);
            int frame = 0;
            void Render(bool showControls = false)
            {
                if (render) CaptureCameraPng(Camera.main, Path.Combine(footage, $"frame-{frame++:0000}.png"), 640, 360, showControls);
            }
            var metrics = new StringBuilder("phase,age_days,forearm_m,expected_forearm_m,max_anchor_gap_m,ball_y_m\n");
            Vector3 ballStart = new Vector3(3.48f, .75f, 1.92f);
            ball.position = ballStart;
            ball.AddForce(new Vector3(.04f, 0f, 0f), ForceMode.Impulse);
            ball.AddTorque(new Vector3(0f, 0f, .0012f), ForceMode.Impulse);
            Physics.SyncTransforms();
            block.position = new Vector3(2.4f, .78f, 2.9f);
            block.AddForce(new Vector3(.22f, 0f, .08f), ForceMode.Impulse);
            app.SetDemoCamera(new Vector3(2.9f, .28f, 2.2f), 115f, 32f, 3.2f);
            bool bounced = false, hitTable = false;
            float maximumPenetration = 0f;
            Vector3 seamPoint = seam.GetComponent<MeshFilter>().sharedMesh.vertices[0];
            Vector3 seamStart = seam.TransformPoint(seamPoint) - ball.position;
            for (int n = 0; n < 135; n++)
            {
                yield return new WaitForFixedUpdate();
                if (ball.position.y < .26f && ball.linearVelocity.y > .5f) bounced = true;
                if (block.position.y > .55f && Mathf.Abs(block.linearVelocity.y) < .20f && n > 6) hitTable = true;
                if (Physics.ComputePenetration(sphere, ball.position, ball.rotation, ground,
                    ground.transform.position, ground.transform.rotation, out _, out float depth))
                    maximumPenetration = Mathf.Max(maximumPenetration, depth);
                Assert.GreaterOrEqual(ball.position.y, sphere.radius - .03f,
                    $"Ball crossed the floor at step {n}: pos={ball.position:F4}, vel={ball.linearVelocity:F3}, " +
                    $"penetration={maximumPenetration:F4}, floor enabled={ground.enabled}, mode={ball.collisionDetectionMode}.");
                Assert.That(Vector3.Distance(seam.position, ball.position), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(seam.rotation, ball.rotation), Is.LessThan(.02f));
                if (n % 3 == 0) Render();
            }
            Assert.IsTrue(bounced, "The ball did not bounce on floor contact.");
            Assert.IsTrue(hitTable, "The block did not contact the table before falling.");
            Assert.That(Vector3.Distance(seamStart, seam.TransformPoint(seamPoint) - ball.position), Is.GreaterThan(.02f));
            Assert.That(maximumPenetration, Is.LessThan(.03f));

            // Isolate wall and furniture impacts from the vertical bounce.
            IEnumerator CheckBarrier(Vector3 start, Vector3 drive, float boundary, string label)
            {
                ball.position = start;
                ball.linearVelocity = drive;
                ball.angularVelocity = Vector3.zero;
                bool hitBarrier = false;
                for (int n = 0; n < 24; n++)
                {
                    yield return new WaitForFixedUpdate();
                    float direction = Mathf.Sign(drive.x);
                    Assert.LessOrEqual(direction * (ball.position.x - boundary), .025f, $"{label} was crossed.");
                    if (Mathf.Abs(ball.position.x - boundary) < .12f && ball.linearVelocity.x * direction < .25f)
                        hitBarrier = true;
                    if (n % 2 == 0) Render();
                }
                Assert.IsTrue(hitBarrier, $"No measurable {label} impact.");
            }

            yield return CheckBarrier(new Vector3(3.40f, .24f, 1.93f), new Vector3(3.6f, 0f, 0f), 3.975f, "east wall");
            app.SetDemoCamera(new Vector3(-1.9f, .40f, 1.5f), 170f, 32f, 3.0f);
            yield return CheckBarrier(new Vector3(-1.40f, .24f, 1.38f), new Vector3(-3.6f, 0f, 0f), -2.055f, "supply shelf");

            // A character's physical collider must redirect a moving ball.
            var ballContact = ball.GetComponent<HouseholdPropContact>();
            int contactsBefore = ballContact.CharacterContactCount;
            Vector3 baby = arthur.WorldPosition;
            ball.position = new Vector3(baby.x, .14f, baby.z + .46f);
            ball.linearVelocity = new Vector3(0f, 0f, -2.2f);
            for (int n = 0; n < 23; n++)
            {
                yield return new WaitForFixedUpdate();
                if (n % 2 == 0) Render();
            }
            Assert.Greater(ballContact.CharacterContactCount, contactsBefore, "No native character-to-ball contact occurred.");

            float[] ages = { 0f, 3.2f, 50f, 310f };
            foreach (float age in ages)
            {
                var original = app.Simulation;
                foreach (var learner in original.Children) learner.Body.AgeDays = age;
                if (age == 3.2f)
                    original.GetInfantState("son").PostureMode = InfantPostureMode.QuadrupedCrawl;
                yield return null;
                ball.position = new Vector3(2.9f, .37f, 1.08f);
                ball.rotation = Quaternion.Euler(37f, 19f, -12f);
                ball.linearVelocity = new Vector3(.24f, -.05f, .16f);
                ball.angularVelocity = new Vector3(.9f, -.4f, .2f);
                ClickRuntimeButton("Save");
                var blockPosition = block.position;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    WorldSimulation beforeLoad = app.Simulation;
                    ball.position += Vector3.back * .4f;
                    block.position += Vector3.up * .25f;
                    for (int n = 0; n < 6; n++) { yield return new WaitForFixedUpdate(); Render(showControls: true); }
                    ClickRuntimeButton("Load Save");
                    Assert.AreNotSame(beforeLoad, app.Simulation, "The Load Save button did not replace the world.");
                    Assert.That(Vector3.Distance(ball.position, new Vector3(2.9f, .37f, 1.08f)), Is.LessThan(.0001f));
                    Assert.That(Vector3.Distance(ball.linearVelocity, new Vector3(.24f, -.05f, .16f)), Is.LessThan(.0001f));
                    Assert.That(Vector3.Distance(ball.angularVelocity, new Vector3(.9f, -.4f, .2f)), Is.LessThan(.0001f));
                    Assert.That(Quaternion.Angle(ball.rotation, Quaternion.Euler(37f, 19f, -12f)), Is.LessThan(.02f));
                    Assert.That(Vector3.Distance(block.position, blockPosition), Is.LessThan(.0001f));
                    foreach (var driver in drivers)
                    {
                        var rig = driver.GetComponent<SegmentedBody>();
                        float expected = new HumanoidAnatomy(rig.AnatomySeed).AtAge(rig.SampledDevelopmentDays).Forearm;
                        float spacing = Vector3.Distance(rig.RigPivot("leftElbow").position, rig.RigPivot("leftHand").position);
                        float anchorGap = driver.MeasureMaxJointAnchorSeparationM();
                        Assert.That(spacing, Is.EqualTo(expected).Within(.001f));
                        Assert.Less(anchorGap, .025f);
                        Assert.IsTrue(driver.VerifyNoDuplicatePhysicsComponents(out string detail), detail);
                        metrics.AppendLine(System.FormattableString.Invariant($"load,{age:F2},{spacing:F4},{expected:F4},{anchorGap:F5},{ball.position.y:F3}"));
                    }
                    for (int n = 0; n < 8; n++)
                    {
                        yield return new WaitForFixedUpdate();
                        Render(showControls: true);
                    }
                }
                app.SetDemoCamera(new Vector3(0f, .4f, 1.2f), 145f + age, 24f + age % 29f, age < 10f ? 3.2f : 5.1f);
            }
            int initialDay = app.Simulation.DayIndex;
            for (int day = 0; day < 3; day++)
            {
                app.Simulation.RunTicks(Mathf.CeilToInt(WorldSimulation.DayLength / WorldSimulation.Dt));
                for (int n = 0; n < 30; n++)
                {
                    yield return new WaitForFixedUpdate();
                    if (n % 3 == 0) Render();
                }
                for (int i = 0; i < (int)HouseholdBody.PushWalker; i++)
                {
                    Assert.IsTrue(app.Simulation.Home.ReadPhysicalBody((HouseholdBody)i, out var body));
                    Assert.IsFalse(body.Escaped, $"{(HouseholdBody)i} left the world on day {app.Simulation.DayIndex}.");
                    Assert.Greater(body.Position.Y, -.07f, $"{(HouseholdBody)i} crossed the floor.");
                }
            }
            Assert.GreaterOrEqual(app.Simulation.DayIndex, initialDay + 3);

            // A v9 household has no Unity body snapshots. It must still load with its saved developmental anatomy.
            var legacy = WorldSimulation.Create(app.Simulation.Population, app.Simulation.Preset, 7);
            Assert.IsTrue(legacy.EnableHouseholdLife());
            foreach (var learner in legacy.Children) learner.Body.AgeDays = 50f;
            legacy.SaveCheckpoint(path);
            ClickRuntimeButton("Load Save");
            Assert.That(app.Simulation.Find("son").Body.AgeDays, Is.EqualTo(50f));
            foreach (var driver in drivers)
            {
                var rig = driver.GetComponent<SegmentedBody>();
                float span = Vector3.Distance(rig.RigPivot("leftElbow").position, rig.RigPivot("leftHand").position);
                Assert.That(span, Is.EqualTo(rig.Dimensions.Forearm).Within(.001f));
                Assert.Less(driver.MeasureMaxJointAnchorSeparationM(), .025f);
            }
            Render(showControls: true);
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", "p0a-runtime-metrics.csv"), metrics.ToString());
        }

        [UnityTest]
        public IEnumerator MentorMotionIsBoundedAtTwoControllerSampleRates()
        {
            _appGo = new GameObject("DreamMachineMentorMotionTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            app.PauseSimulation();
            yield return null;

            var results = new StringBuilder("person,step_s,walk_m,peak_acceleration_m_s2,peak_yaw_acceleration_deg_s2,peak_elbow_step_deg\n");
            foreach (var mentor in Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None))
            {
                Vector3 start = new Vector3(0f, 0f, -.75f);
                var elbow = mentor.GetComponent<SegmentedBody>().RigPivot("rightElbow");
                float referenceTravel = -1f;
                foreach (float dt in new[] { .02f, .04f })
                {
                    mentor.ResetState(start, 0f);
                    Vector3 before = start, previousVelocity = Vector3.zero;
                    float previousYawVelocity = 0f, previousYaw = 0f;
                    Quaternion beforeElbow = elbow.localRotation;
                    float peakAcceleration = 0f, peakYawAcceleration = 0f, peakElbowStep = 0f;
                    for (int n = 0; n < Mathf.RoundToInt(5f / dt); n++)
                    {
                        float time = n * dt;
                        var goal = start + Vector3.forward * 1.4f;
                        Vector3? attention = time < 1.6f ? null : goal + Vector3.left * 2f + Vector3.up;
                        Vector3? reach = time > 2.4f && time < 3.6f ? goal + Vector3.up * .62f : null;
                        mentor.StepMentor(goal, attention, reach, reach.HasValue, false, false, BedRest.Select(0), time, dt);
                        Vector3 velocity = (mentor.WorldPosition - before) / dt;
                        float yawVelocity = Mathf.DeltaAngle(previousYaw, mentor.YawDegrees) / dt;
                        peakAcceleration = Mathf.Max(peakAcceleration, Vector3.Distance(velocity, previousVelocity) / dt);
                        peakYawAcceleration = Mathf.Max(peakYawAcceleration, Mathf.Abs(yawVelocity - previousYawVelocity) / dt);
                        if (n > 0) peakElbowStep = Mathf.Max(peakElbowStep, Quaternion.Angle(beforeElbow, elbow.localRotation));
                        previousVelocity = velocity;
                        previousYawVelocity = yawVelocity;
                        before = mentor.WorldPosition;
                        previousYaw = mentor.YawDegrees;
                        beforeElbow = elbow.localRotation;
                    }
                    float travel = Vector3.Distance(start, mentor.WorldPosition);
                    Assert.That(travel, Is.EqualTo(1.4f).Within(.03f));
                    Assert.Less(peakAcceleration, 4f);
                    Assert.Less(peakYawAcceleration, 725f);
                    Assert.Less(peakElbowStep, 425f * dt);
                    if (referenceTravel >= 0f) Assert.That(travel, Is.EqualTo(referenceTravel).Within(.015f));
                    referenceTravel = travel;
                    results.AppendLine(System.FormattableString.Invariant(
                        $"{mentor.name},{dt:F3},{travel:F4},{peakAcceleration:F3},{peakYawAcceleration:F1},{peakElbowStep:F2}"));
                }
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", "p0a-motion-metrics.csv"), results.ToString());
        }

        [UnityTest]
        public IEnumerator SquireLiftsAndDropsThroughLivePalmContact()
        {
            _appGo = new GameObject("SquireManipulationPlayTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            EmbodimentDriver arthur = null;
            foreach (var driver in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (driver.GetComponent<SegmentedBody>().PersonId == "son") arthur = driver;
            Assert.IsNotNull(arthur);
            var rig = arthur.GetComponent<SegmentedBody>();
            var palm = rig.RigPivot("rightHand").GetComponent<GraspPoint>();
            var capsule = palm.GetComponent<CapsuleCollider>();
            var prop = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var witness = prop.GetComponent<HouseholdPropContact>();
            Vector3 hand = palm.transform.TransformPoint(capsule.center);
            Vector3 offset = Vector3.ProjectOnPlane(hand - arthur.WorldPosition, Vector3.up).normalized;
            if (offset.sqrMagnitude < .1f) offset = Vector3.right;
            Vector3 setupPosition = new Vector3(hand.x, .074f, hand.z) + offset * .087f;
            prop.transform.SetPositionAndRotation(setupPosition, Quaternion.identity);
            prop.position = setupPosition;
            prop.rotation = Quaternion.identity;
            prop.linearVelocity = Vector3.zero;
            prop.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Vector3 start = prop.position;
            app.SetDemoCamera((hand + start) * .5f, 165f, 43f, 1.8f);
            Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Drop, HouseholdBody.BlockA), $"Could not request the nearby prop: hand={hand:F3} block={start:F3}, paused={app.Paused}, need={app.Simulation.GetInfantState("son").PrimaryNeed}");
            bool held = false, released = false;
            float peak = start.y;
            string footage = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p0b-live-grasp"));
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            Directory.CreateDirectory(footage);
            var trace = new StringBuilder("step,object_y_m,palm_gap_m,held,prop_character_contacts,support_contacts,palm_y_m,shoulder_y_m\n");
            for (int n = 0; n < 225; n++)
            {
                yield return new WaitForFixedUpdate();
                bool grip = false;
                foreach (var handGrip in arthur.GetComponentsInChildren<GraspPoint>())
                    grip |= handGrip.GrabbedBody == prop;
                held |= grip;
                released |= held && !grip;
                peak = Mathf.Max(peak, prop.position.y);
                trace.AppendLine(System.FormattableString.Invariant(
                    $"{n},{prop.position.y:F5},{Vector3.Distance(prop.position, palm.ContactPoint):F4},{grip},{witness.CharacterContactCount},{witness.SupportContacts},{palm.ContactPoint.y:F4},{rig.RigPivot("rightShoulder").position.y:F4}"));
                if (render && n % 2 == 0)
                    CaptureCameraPng(Camera.main, Path.Combine(footage, $"frame-{n / 2:0000}.png"), 640, 360);
                if (app.LastManipulation("son") != ManipulationOutcome.None && n > 65) break;
            }
            File.WriteAllText(Path.Combine(footage, "..", "p0b-live-grasp.csv"), trace.ToString());
            Assert.Greater(witness.CharacterContactCount, 0, "No native collision transferred momentum.");
            Assert.IsTrue(held, $"The prop never entered a force-limited grasp. Outcome was {app.LastManipulation("son")}.");
            Assert.That(peak - start.y, Is.GreaterThan(HouseholdManipulation.LiftClearanceMetres));
            Assert.IsTrue(released);
            Assert.That(app.LastManipulation("son"), Is.EqualTo(ManipulationOutcome.Dropped));
            Assert.That(prop.position.y, Is.EqualTo(.07f).Within(.035f));
        }

        [UnityTest]
        public IEnumerator SpokenReferentSelectionRunsThroughNativeManipulation()
        {
            string saveRoot = Application.persistentDataPath;
            string checkpoint = Path.Combine(saveRoot, "world.checkpoint");
            string outing = Path.Combine(saveRoot, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(saveRoot, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("SpokenReferentNativeTrial");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            EmbodimentDriver driver = null;
            foreach (var candidate in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (candidate.GetComponent<SegmentedBody>().PersonId == "son") driver = candidate;
            Assert.IsNotNull(driver);
            var rig = driver.GetComponent<SegmentedBody>();
            var sim = app.Simulation;
            var infant = sim.GetInfantState("son");
            var son = sim.Find("son");
            son.Body.Hunger = infant.Loneliness = infant.TimeSinceCareSeconds = infant.Discomfort = 0f;
            infant.PrimaryNeed = InfantNeedKind.None;
            var block = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var transfer = GameObject.Find("Block B").GetComponent<Rigidbody>();
            var round = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            Vector3 root = driver.WorldPosition;
            var head = rig.RigPivot("head");
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            var hand = rig.RigPivot("rightHand").GetComponent<GraspPoint>();
            Vector3 nearest = hand.transform.TransformPoint(hand.GetComponent<CapsuleCollider>().center);
            Place(transfer, new Vector3(nearest.x, .074f, nearest.z) + forward * .09f);
            Place(round, new Vector3(head.position.x, .08f, head.position.z) + forward * .27f - right * .20f);
            Place(block, root + new Vector3(1.5f, .08f, 1.8f));
            Physics.SyncTransforms();

            var untrained = app.OfferSquireReferentChoice(FamilySeats.Mother, "son", "Find the dax.");
            Assert.IsFalse(untrained.Selected.HasValue, "An unfamiliar label must not route a motor target.");
            var trainedCue = app.BuildSensoryCueForProp(HouseholdBody.BlockA);
            var distractor = app.BuildSensoryCueForProp(HouseholdBody.RoundPiece);
            for (int exposure = 0; exposure < 4; exposure++)
                sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "dax", trainedCue,
                    new[] { distractor }, root.x, root.z, root.x, root.z);

            var witness = transfer.GetComponent<HouseholdPropContact>();
            int contactsBefore = witness.CharacterContactCount;
            var choice = app.OfferSquireReferentChoice(FamilySeats.Father, "son", "Dax, please.");
            for (int n = 0; choice.Started && n < 180 && app.LastManipulation("son") == ManipulationOutcome.None; n++)
                yield return new WaitForFixedUpdate();
            int nativeContacts = witness.CharacterContactCount - contactsBefore;
            string logRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-two"));
            Directory.CreateDirectory(logRoot);
            File.WriteAllText(Path.Combine(logRoot, "native-referent.csv"),
                "heard_association,selected,motor_started,dynamics_outcome,target_contacts,heard,visible,target_dynamic\n" +
                $"{choice.Recognized},{choice.Selected},{choice.Started},{app.LastManipulation("son")},{nativeContacts},{choice.Heard},{choice.Visible},{!transfer.isKinematic}\n");
            Assert.IsTrue(choice.Recognized, $"The learner must recognize the association. Heard units {choice.Heard}, visible props {choice.Visible}.");
            Assert.AreEqual(HouseholdBody.BlockB, choice.Selected);
            Assert.IsTrue(choice.Started, "The semantic choice must enter the existing native reach controller.");
            Assert.Greater(nativeContacts, 0, "Native contact must connect the learner to the chosen object.");

            static void Place(Rigidbody body, Vector3 position)
            {
                body.transform.SetPositionAndRotation(position, Quaternion.identity);
                body.position = position;
                body.rotation = Quaternion.identity;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        [UnityTest]
        public IEnumerator RenderSourceLinkedDreamApproachInHousehold()
        {
            string saveRoot = Application.persistentDataPath;
            string checkpoint = Path.Combine(saveRoot, "world.checkpoint");
            string outing = Path.Combine(saveRoot, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(saveRoot, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("DreamApproachPlayback");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            for (int n = 0; n < 8; n++) yield return new WaitForFixedUpdate();
            app.SetSimulationSpeed(0f);

            var world = app.Simulation;
            var child = world.Find("son");
            var isolated = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var state = isolated.Find("son").State;
            var prop = GameObject.Find("Block A");
            Assert.IsNotNull(prop);
            Vector3 propPosition = prop.transform.position;
            var cue = app.BuildSensoryCueForProp(HouseholdBody.BlockA);
            var foil = app.BuildSensoryCueForProp(HouseholdBody.RoundPiece);
            for (int k = 0; k < 4; k++)
                isolated.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                    UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, "dax", cue, new[] { foil }, loudness: .85f);
            Assert.IsTrue(isolated.ObserveExpressiveReferent(FamilySeats.Son, cue));
            string record = state.Expression.SourceMemoryId;
            state.EnsureMentalCanvas().ObserveMultimodalReality("preview-block", "Block A", "play-object",
                propPosition.x, propPosition.y, propPosition.z, .95f, .3f, .2f, world.CoordinateMilliseconds,
                new DreamMachine.Mind.SensoryCanvasPayload(), record);
            var dream = DreamMachine.Vision.MultimodalDreamBuilder.BeginProgressiveDreamSession(
                state, 1, world.CoordinateMilliseconds, frameIntervalMs: 500);
            dream.TargetFrameCount = 9;
            while (!dream.IsComplete)
                DreamMachine.Vision.MultimodalDreamBuilder.AdvanceProgressiveDreamSession(state, dream, dream.NextFrameAvailableAtMs);
            var episode = state.Dreams.Episodes[state.Dreams.Episodes.Count - 1];
            Assert.IsTrue(episode.ConstructedFrames[episode.ConstructedFrames.Count - 1].Approach.Inspected);
            Assert.IsNull(child.State.Library.GetOrNull(record));
            Assert.AreEqual(0, state.Expression.ArticulatedCount);
            var voice = System.Linq.Enumerable.Single(episode.ConstructedFrames, f => f.ImaginedVocalForm != 0);

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            foreach (var wakingRig in Object.FindObjectsByType<SegmentedBody>(FindObjectsSortMode.None))
                foreach (var renderer in wakingRig.GetComponentsInChildren<Renderer>())
                    renderer.enabled = false;
            var puppet = CharacterFactory.Build(_appGo.transform, AppearanceCatalog.For(child.Spec),
                prop.GetComponentInChildren<Renderer>().sharedMaterial, new HumanoidAnatomy(child.Spec.BirthSeed), 600f);
            var cameraObject = new GameObject("Dream recording camera");
            cameraObject.transform.SetParent(_appGo.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            var sequence = episode.ConstructedFrames;
            float firstX = sequence[0].Approach.ActorX;
            puppet.transform.position = new Vector3(firstX, 0f, propPosition.z);
            puppet.ApplyGroundedGait(0f, 0f, 90f);
            var bounds = new Bounds(propPosition, Vector3.one * .12f);
            foreach (var renderer in puppet.GetComponentsInChildren<Renderer>())
                bounds.Encapsulate(renderer.bounds);
            Vector3 center = bounds.center;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(.75f, bounds.extents.y * 1.25f);
            camera.transform.position = center + new Vector3(-.11f, .44f, -2.6f);
            camera.transform.LookAt(center);
            yield return null;
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-three", "unity-dream-preview"));
            Directory.CreateDirectory(output);
            float lastX = firstX;
            int frameCount = 0;
            for (int segment = 1; segment < sequence.Count; segment++)
            {
                var previous = sequence[segment - 1].Approach;
                var next = sequence[segment].Approach;
                for (int subframe = 0; subframe < 12; subframe++)
                {
                    float x = Mathf.Lerp(previous.ActorX, next.ActorX, subframe / 11f);
                    puppet.transform.position = new Vector3(x, 0f, next.ActorZ);
                    puppet.ApplyGroundedGait(x - firstX, x - lastX, 90f);
                    if (next.Inspected)
                        puppet.ApplyHouseholdPose(propPosition, false, false, false, .05f, frameCount / 24f);
                    lastX = x;
                    CaptureCameraPng(camera, Path.Combine(output, $"frame-{frameCount++:0000}.png"), 640, 360);
                }
            }
            for (int hold = 0; hold < 24; hold++)
                CaptureCameraPng(camera, Path.Combine(output, $"frame-{frameCount++:0000}.png"), 640, 360);
            File.WriteAllText(Path.Combine(output, "episode.json"), DreamMachine.Util.MiniJson.Stringify(episode.ToData()));
            WriteImaginedVoice(voice, sequence[0].AvailableAtMs, frameCount / 24f, world.ReadVocalIdentity(FamilySeats.Son),
                Path.Combine(output, "imagined-voice.wav"));
            Assert.IsFalse(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(Path.Combine(output, "frame-0000.png")),
                File.ReadAllBytes(Path.Combine(output, $"frame-{frameCount - 1:0000}.png"))));
            Assert.AreEqual(propPosition, prop.transform.position, "Render playback must preserve the waking object.");
        }

        static void WriteImaginedVoice(DreamMachine.Vision.DreamSequenceFrame voice, long firstTime, float videoSeconds,
            DreamMachine.Audio.VocalIdentity identity, string path)
        {
            const int rate = 22050;
            const int block = 128;
            int total = Mathf.RoundToInt(videoSeconds * rate);
            int start = Mathf.RoundToInt((voice.AvailableAtMs - firstTime) * (rate / 1000f));
            int count = Mathf.Min(total - start, Mathf.RoundToInt((.35f + .13f * voice.ImaginedAcousticTokens.Length) * rate));
            var samples = new float[total];
            var synth = new DreamMachine.Audio.VoiceSynth(rate);
            var utterance = new SpeechUtterance { Phonemes = voice.ImaginedAcousticTokens, Prosody = SpeechProsody.Calm };
            for (int i = 0; i < count; i += block)
            {
                float phase = (float)i / count;
                var frame = DreamMachine.Audio.VoiceParams.From(default, identity.Articulation, identity.Tract,
                    .50f * Mathf.Sin(Mathf.PI * phase));
                DreamMachine.Audio.VoiceParams.ApplyPhonemeArticulation(ref frame, utterance, phase,
                    identity.Tract, identity.Expressiveness);
                synth.Render(frame, samples, start + i, Mathf.Min(block, count - i));
            }
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + total * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(total * 2);
            foreach (float sample in samples) writer.Write((short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
        }

        [UnityTest]
        public IEnumerator SquireExpressesAnAbsentReferentAndPeerActs() => RunPeerExpressionTrial(false);

        [UnityTest]
        public IEnumerator SelfSelectedPhysicalInvestigationCanLeadToSpontaneousPeerExpression() =>
            RunPeerExpressionTrial(true);

        IEnumerator RunPeerExpressionTrial(bool spontaneous)
        {
            string root = Application.persistentDataPath;
            string checkpoint = Path.Combine(root, "world.checkpoint");
            string outing = Path.Combine(root, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(root, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("ReciprocalExpressionTrial");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            var world = app.Simulation;
            EmbodimentDriver arthur = null, alice = null;
            foreach (var driver in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
            {
                string id = driver.GetComponent<SegmentedBody>().PersonId;
                if (id == "son") arthur = driver;
                if (id == "daughter") alice = driver;
            }
            Assert.IsNotNull(arthur);
            Assert.IsNotNull(alice);
            foreach (string id in new[] { "son", "daughter" })
            {
                var infant = world.GetInfantState(id);
                world.Find(id).Body.Hunger = infant.Loneliness = infant.TimeSinceCareSeconds = infant.Discomfort = 0f;
                infant.PrimaryNeed = InfantNeedKind.None;
            }
            var original = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var unfamiliar = GameObject.Find("Block B").GetComponent<Rigidbody>();
            var distractor = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            var aRig = arthur.GetComponent<SegmentedBody>();
            var bRig = alice.GetComponent<SegmentedBody>();
            var theirEye = bRig.RigPivot("head");
            Vector3 aForward = FlatForward(aRig.RigPivot("head"));
            Vector3 bForward = FlatForward(theirEye);
            if (spontaneous)
            {
                var palm = aRig.RigPivot("rightHand").GetComponent<GraspPoint>();
                Vector3 handPosition = palm.transform.TransformPoint(palm.GetComponent<CapsuleCollider>().center);
                Place(original, handPosition + aForward * .09f);
                Place(unfamiliar, arthur.WorldPosition + new Vector3(-1.1f, 0f, 1.6f));
                Place(distractor, arthur.WorldPosition + new Vector3(-1.3f, 0f, 1.6f));
                Place(GameObject.Find("Ball").GetComponent<Rigidbody>(), arthur.WorldPosition + new Vector3(-1.4f, 0f, 1.5f));
                Physics.SyncTransforms();
                Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Drop),
                    "The fixture opens a motor opportunity without assigning an object.");
                var intention = world.Find("son").State.Intention;
                for (int n = 0; n < 160 && !intention.HasEvidence; n++) yield return new WaitForFixedUpdate();
                Assert.IsTrue(intention.HasEvidence, "Native contact from the selected reach must create the observation.");
                Assert.Greater(intention.Cue.Similarity(app.BuildSensoryCueForProp(HouseholdBody.BlockA)), .9f);
            }
            else
            {
                Place(original, aRig.RigPivot("head").position + aForward * .28f);
                Physics.SyncTransforms();
                Assert.IsTrue(app.ObserveVisibleExpressiveProp("son", HouseholdBody.BlockA), "Arthur must first see the object.");
            }
            var targetCue = app.BuildSensoryCueForProp(HouseholdBody.BlockA);
            var foilCue = app.BuildSensoryCueForProp(HouseholdBody.RoundPiece);
            for (int i = 0; i < 4; i++)
            foreach (int learner in new[] { FamilySeats.Son, FamilySeats.Daughter })
            {
                var pos = learner == FamilySeats.Son ? arthur.WorldPosition : alice.WorldPosition;
                world.SpeakHouseholdUtterance(FamilySeats.Mother, learner, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "dax", targetCue, new[] { foilCue },
                    pos.x, pos.z, pos.x, pos.z, loudness: .8f);
            }
            Place(original, arthur.WorldPosition + new Vector3(-2.5f, 0f, 2.5f));
            var hand = bRig.RigPivot("rightHand").GetComponent<GraspPoint>();
            Vector3 nearest = hand.transform.TransformPoint(hand.GetComponent<CapsuleCollider>().center);
            Place(unfamiliar, nearest + bForward * .09f);
            Place(distractor, theirEye.position + bForward * .28f - Vector3.Cross(Vector3.up, bForward) * .21f);
            Physics.SyncTransforms();
            int initial = unfamiliar.GetComponent<HouseholdPropContact>().CharacterContactCount;
            int utterance;
            if (spontaneous)
            {
                var intention = world.Find("son").State.Intention;
                for (int n = 0; n < 160 && intention.Emissions == 0; n++)
                {
                    foreach (string id in new[] { "son", "daughter" })
                    {
                        var infant = world.GetInfantState(id);
                        infant.Loneliness = infant.Discomfort = 0f;
                    }
                    yield return new WaitForFixedUpdate();
                }
                utterance = intention.Emissions > 0 ? world.Find("son").State.Expression.PendingUtterance : 0;
                int propOffset = 0;
                foreach (string name in new[] { "Ball", "Square piece", "Long piece", "Block A" })
                {
                    var prop = GameObject.Find(name)?.GetComponent<Rigidbody>();
                    if (prop != null)
                        Place(prop, alice.WorldPosition + new Vector3(1.35f + .24f * propOffset++, 0f, 1.75f));
                }
                bForward = FlatForward(theirEye);
                nearest = hand.transform.TransformPoint(hand.GetComponent<CapsuleCollider>().center);
                Place(unfamiliar, nearest + bForward * .09f);
                Place(distractor, theirEye.position + bForward * .28f - Vector3.Cross(Vector3.up, bForward) * .21f);
                Physics.SyncTransforms();
                initial = unfamiliar.GetComponent<HouseholdPropContact>().CharacterContactCount;
            }
            else utterance = app.OfferPeerExpression("son", "daughter", respectTurn: false);
            var speech = world.Conversation.LastUtterance;
            Assert.Greater(utterance, 0);
            Assert.IsFalse(app.ReadPeerInterpretation("daughter").Started, "The response must wait for the transmitted sound.");
            for (int n = 0; n < 110 && app.ReadPeerInterpretation("daughter").Heard == 0; n++)
                yield return new WaitForFixedUpdate();
            var choice = app.ReadPeerInterpretation("daughter");
            for (int n = 0; choice.Started && n < 180 && app.LastManipulation("daughter") == ManipulationOutcome.None; n++)
                yield return new WaitForFixedUpdate();
            var motorOutcome = app.LastManipulation("daughter");
            int contacts = unfamiliar.GetComponent<HouseholdPropContact>().CharacterContactCount - initial;
            var expression = world.Find("son").State.Expression;
            for (int frame = 0; expression.PendingUtterance == utterance && frame < 650; frame++)
                yield return new WaitForFixedUpdate();
            Assert.AreNotEqual(utterance, expression.PendingUtterance, "Observe the full response window or an earlier acknowledgement.");
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-seven"));
            Directory.CreateDirectory(output);
            var motion = world.Find("son").State.MotionStudy;
            File.WriteAllText(Path.Combine(output, spontaneous ? "native-spontaneous.csv" : "native-prompted-regression.csv"),
                "origin,heard,recognized,selected,motor_started,outcome,contacts,observed_feedback,display_text_length,spontaneous,visible,response_evidence,sender_visible_samples,motion_stage,last_motion_tick,motion_attempts\n" +
                $"{expression.LastDisposition},{choice.Heard},{choice.Recognized},{choice.Selected},{choice.Started},{motorOutcome},{contacts},{expression.ReceivedFeedbackCount},{speech.Text.Length},{expression.PendingSpontaneous},{choice.Visible},{expression.ResponseEvidence},{expression.VisibleResponseSamples},{motion.Progress},{motion.LastObservation},{motion.Attempts}\n");
            Assert.AreEqual(spontaneous, expression.PendingSpontaneous);
            Assert.AreEqual(FamilySeats.Son, speech.SpeakerSeat, "The utterance must originate from Arthur.");
            Assert.AreEqual("", speech.Text, "No Mentor-authored transcript should route the communication.");
            Assert.IsTrue(choice.Recognized);
            if (spontaneous) yield break; // The fixture measures initiation and hearing. Native selection is a separate endpoint.
            Assert.AreEqual(HouseholdBody.BlockB, choice.Selected);
            Assert.IsTrue(choice.Started);
            Assert.Greater(contacts, 0);

            static Vector3 FlatForward(Transform pivot)
            {
                Vector3 direction = Vector3.ProjectOnPlane(pivot.forward, Vector3.up).normalized;
                return direction.sqrMagnitude > .1f ? direction : Vector3.forward;
            }
            static void Place(Rigidbody body, Vector3 position)
            {
                position.y = .074f;
                body.transform.SetPositionAndRotation(position, Quaternion.identity);
                body.position = position;
                body.rotation = Quaternion.identity;
                if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            }
        }

        [UnityTest]
        public IEnumerator HouseholdWorkshopProvidesUnassignedNativeInvestigationMaterials() => RunWorkshopOpportunityStudy(7);

        [UnityTest]
        public IEnumerator HouseholdWorkshopProvidesUnassignedNativeInvestigationMaterialsAlternateSeed() => RunWorkshopOpportunityStudy(19);

        [UnityTest]
        public IEnumerator NativeAttentionSeed7WithSomaticFeedback() => RunWorkshopOpportunityStudy(7, true);

        [UnityTest]
        public IEnumerator NativeAttentionSeed7WithoutSomaticFeedback() => RunWorkshopOpportunityStudy(7, false);

        [UnityTest]
        public IEnumerator NativeAttentionSeed19WithSomaticFeedback() => RunWorkshopOpportunityStudy(19, true);

        [UnityTest]
        public IEnumerator NativeAttentionSeed19WithoutSomaticFeedback() => RunWorkshopOpportunityStudy(19, false);

        [UnityTest]
        public IEnumerator RevisedRetinalTrackingInOrdinaryHousehold() =>
            RunWorkshopOpportunityStudy(7, true, "milestone-eight-g");

        [UnityTest]
        public IEnumerator RevisedRetinalTrackingInOrdinaryHouseholdAlternateSeed() =>
            RunWorkshopOpportunityStudy(19, true, "milestone-eight-g");

        [UnityTest]
        public IEnumerator NaturalWorkshopInvestigationTracesLaterForecasts() =>
            RunWorkshopOpportunityStudy(7, true, "milestone-eight-h", 980);

        [UnityTest]
        public IEnumerator NaturalWorkshopInvestigationTracesLaterForecastsAlternateSeed() =>
            RunWorkshopOpportunityStudy(19, true, "milestone-eight-h", 980);

        IEnumerator RunWorkshopOpportunityStudy(int seed, bool? somaticFeedback = null, string archive = null, int ticks = 660)
        {
            string root = Application.persistentDataPath;
            string checkpoint = Path.Combine(root, "world.checkpoint");
            string outing = Path.Combine(root, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(root, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("Household workshop fixture");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife(seed);
            yield return new WaitForFixedUpdate();
            var station = GameObject.Find("Investigation materials");
            Assert.IsNotNull(station);
            var materials = station.GetComponentsInChildren<Rigidbody>();
            Assert.AreEqual(3, materials.Length);
            foreach (var material in materials)
            {
                Assert.IsNotNull(material.GetComponent<HouseholdPropContact>());
                Assert.IsTrue(material.GetComponentInChildren<Collider>().enabled);
            }
            var world = app.Simulation;
            if (somaticFeedback.HasValue)
                foreach (var learner in world.Children)
                    learner.State.SomaticFeedbackEnabled = somaticFeedback.Value;
            app.SetHouseholdInquiryTracing(true);
            int start = world.TickCount;
            string milestone = archive ?? (somaticFeedback.HasValue ? "milestone-eight-f" : "milestone-eight-e");
            string run = somaticFeedback.HasValue ? $"seed-{seed}-{(somaticFeedback.Value ? "feedback" : "control")}" : $"seed-{seed}";
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", milestone, run));
            Directory.CreateDirectory(output);
            var savedEffects = new System.Collections.Generic.HashSet<string>();
            for (int step = 0; step < ticks * 3 && world.TickCount - start < ticks; step++)
            {
                yield return new WaitForFixedUpdate();
                if (archive != "milestone-eight-h") continue;
                foreach (var learner in world.Children)
                {
                    string effect = learner.State.ObjectAttention.LastEffectEvidence;
                    if (string.IsNullOrEmpty(effect) || !savedEffects.Add(learner.Spec.Id + effect)) continue;
                    byte[] bytes = world.CaptureCheckpoint();
                    File.WriteAllBytes(Path.Combine(output, $"effect-{learner.Spec.Id}-{world.TickCount}.checkpoint"), bytes);
                    var restored = WorldSimulation.RestoreCheckpoint(bytes).Find(learner.Spec.Id).State;
                    Assert.AreEqual(effect, restored.ObjectAttention.LastEffectEvidence);
                    Assert.IsNotNull(restored.Library.GetOrNull(effect));
                }
            }
            Assert.GreaterOrEqual(world.TickCount - start, ticks - 60);
            File.WriteAllText(Path.Combine(output, "autonomous-gates.csv"), app.HouseholdInquiryTraceCsv(totals: true));
            File.WriteAllText(Path.Combine(output, "autonomous-trace.csv"), app.HouseholdInquiryTraceCsv());
            app.SetHouseholdInquiryTracing(false);
            using var report = new StreamWriter(Path.Combine(output, "native-workshop.csv"));
            report.WriteLine("learner,start_tick,end_tick,attention_encodings,recorded_lift_outcomes,wet_patches");
            foreach (var learner in world.Children)
                report.WriteLine($"{learner.Spec.Id},{start},{world.TickCount},{learner.State.ObjectAttention.Encoded},{learner.State.ObjectAttention.ObservedOutcomes},{learner.State.Moisture.ActivePatches}");
            using var signals = new StreamWriter(Path.Combine(output, "native-somatic-window.csv"));
            signals.WriteLine("learner,anatomical_site,channel,origin,source,time_ms,value,unit,duration_seconds,confidence");
            foreach (var learner in world.Children)
            {
                var field = learner.State.Somatic;
                Assert.IsNotNull(field);
                Assert.IsNotEmpty(field.Trace(SomaticSite.Heart, SomaticChannel.HeartRate));
                foreach (var stream in field.Latest)
                foreach (var sample in field.Trace(stream.Site, stream.Channel, stream.Origin))
                    signals.WriteLine(System.FormattableString.Invariant(
                        $"{learner.Spec.Id},{SomaticSite.Describe(sample.Site)},{sample.Channel},{sample.Origin},{sample.Source},{sample.Milliseconds},{sample.Value:R},{sample.Unit},{sample.Duration:R},{sample.Confidence:R}"));
            }
        }

        [UnityTest]
        public IEnumerator LocalContactPadsSeparateRigidityRecoveryAndDamping()
        {
            yield return null;
            _appGo = new GameObject("Native pad assay");
            var faces = new Rigidbody[3];
            var pads = new CompliantSurface[3];
            float[] stiffness = { 0f, 280f, 85f }, damping = { 0f, 7f, 14f }, stroke = { 0f, .021f, .032f };
            var measurements = new (float Load, float Release, float Recovered, float MaxDepth)[3];
            var previous = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                for (int i = 0; i < faces.Length; i++)
                {
                    var backing = new GameObject("Backing");
                    backing.transform.SetParent(_appGo.transform);
                    backing.transform.position = new Vector3(75f + i * .7f, 6f, 50f);
                    var root = backing.AddComponent<Rigidbody>();
                    root.isKinematic = true;
                    var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    face.transform.SetParent(_appGo.transform);
                    face.transform.position = root.position + Vector3.up * .08f;
                    var faceCollider = face.GetComponent<BoxCollider>();
                    faceCollider.size = new Vector3(.15f, .05f, .15f);
                    var surface = face.AddComponent<Rigidbody>();
                    surface.mass = .13f;
                    faces[i] = surface;
                    pads[i] = CompliantSurface.Fit(root, surface, stiffness[i], damping[i], stroke[i]);
                    var puck = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    puck.transform.SetParent(_appGo.transform);
                    puck.transform.localScale = Vector3.one * .04f;
                    puck.transform.position = surface.position + Vector3.up * .049f;
                    var load = puck.AddComponent<Rigidbody>();
                    load.mass = .20f;
                    load.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    Physics.SyncTransforms();
                    float depth = 0f;
                    for (int step = 0; step < 50; step++)
                    {
                        Physics.Simulate(.02f);
                        var sphere = puck.GetComponent<SphereCollider>();
                        if (Physics.ComputePenetration(faceCollider, surface.position, surface.rotation,
                            sphere, load.position, load.rotation, out _, out float penetration))
                            depth = Mathf.Max(depth, penetration);
                    }
                    float loaded = pads[i].CompressionMetres;
                    Object.DestroyImmediate(puck);
                    for (int step = 0; step < 5; step++) Physics.Simulate(.02f);
                    float early = pads[i].CompressionMetres;
                    for (int step = 0; step < 65; step++) Physics.Simulate(.02f);
                    measurements[i] = (loaded, early, pads[i].CompressionMetres, depth);
                }
            }
            finally { Physics.simulationMode = previous; }
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-d"));
            Directory.CreateDirectory(output);
            using var report = new StreamWriter(Path.Combine(output, "compliant-contact.csv"));
            report.WriteLine("profile,applied_load_n,loaded_m,recovery_at_100ms_m,recovery_at_1400ms_m,puck_face_max_penetration_m");
            for (int i = 0; i < measurements.Length; i++)
            {
                var row = measurements[i];
                report.WriteLine(System.FormattableString.Invariant(
                    $"{i},{.20f * Physics.gravity.magnitude:F4},{row.Load:F6},{row.Release:F6},{row.Recovered:F6},{row.MaxDepth:F6}"));
            }
            Assert.Less(measurements[0].Load, .002f);
            Assert.Greater(measurements[1].Load, .003f);
            Assert.Greater(measurements[2].Load, measurements[1].Load + .006f);
            Assert.Greater(measurements[2].Release, measurements[1].Release + .003f);
            foreach (var row in measurements)
            {
                Assert.Less(row.Recovered, .002f);
                Assert.Less(row.MaxDepth, .005f);
            }
        }

        [UnityTest]
        public IEnumerator SupportedArticulatedGripComparesCurrentFeedbackAndRetainedPractice()
        {
            yield return null;
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-h", "grip"));
            Directory.CreateDirectory(output);
            using var report = new StreamWriter(Path.Combine(output, "controller-comparison.csv"));
            report.WriteLine("case,phase,mass_kg,friction,stiffness_n_m,start_cap_n,final_cap_n,corrections,outcome,held_ticks,slip_ticks,peak_clearance_m,peak_force_n,work_j,peak_compression_m,peak_overlap_m,released_to_support");
            const int seed = 303;
            var practice = new GripAcquisition("supported-articulated-303", seed);
            (float Mass, float Friction, float Stiffness) standard = (.082f, .65f, 1250f);
            var heldOut = new[] { (.097f, .53f, 850f), (.118f, .72f, 1400f) };
            string[] lanes = { "fixed", "reactive", "adaptive", "memory-disabled", "somatic-disabled", "strong-reference" };
            foreach (string lane in lanes)
                foreach (var item in heldOut)
                    Run(lane, "early", item, GripAcquisition.InitialCap);
            for (int trial = 0; trial < 10; trial++)
            {
                var (slip, held, lift, success) = Run("adaptive", "practice", standard, practice.Cap);
                practice.Observe(slip, held, lift, success);
                yield return null;
            }
            byte[] checkpoint = practice.Capture();
            File.WriteAllBytes(Path.Combine(output, "supported-practice.checkpoint"), checkpoint);
            var restored = GripAcquisition.Restore(checkpoint, practice.Individual, seed);
            foreach (string lane in lanes)
                foreach (var item in heldOut)
                    Run(lane, "late", item, restored.Cap);

            (int Slip, int Held, float Lift, bool Success) Run(string lane, string phase,
                (float Mass, float Friction, float Stiffness) item, float learned)
            {
                bool feedback = lane is "reactive" or "memory-disabled" || (lane == "adaptive" && phase != "practice");
                float cap = lane == "strong-reference" ? 3.2f :
                    lane is "adaptive" or "somatic-disabled" ? learned : GripAcquisition.InitialCap;
                using var hand = new NativeHandLab(seed, item.Mass, HouseholdLife.BallRadius, item.Friction, cap,
                    placement: true, contactGated: feedback,
                    household: new HouseholdHandSetup(new Vector3(-.56f, 0f, 1.88f), new Vector3(0f, .125f, 0f), Quaternion.identity,
                        new Vector3(-.27f, .05f, 0f), new Vector3(-.27f, .05f, 0f), 0f),
                    articulated: new ArmBenchSetup(true, developmentDays: 3f), digitStiffness: item.Stiffness);
                Assert.IsTrue(hand.FreeObject);
                for (int step = 0; step < 560 && !hand.Settled; step++) hand.Step();
                Assert.IsTrue(hand.FreeObject);
                Assert.IsTrue(float.IsFinite(hand.PeakPenetration));
                bool success = hand.ControlledPlacement && hand.HeldTicks >= 4;
                report.WriteLine(System.FormattableString.Invariant(
                    $"{lane},{phase},{item.Mass:R},{item.Friction:R},{item.Stiffness:R},{cap:R},{hand.EffectiveGripCap:R},{hand.GripCorrections},{hand.Outcome},{hand.HeldTicks},{hand.SlipTicks},{hand.PeakClearance:R},{hand.PeakPadForce:R},{hand.Work:R},{hand.PeakDigitCompression:R},{hand.PeakPenetration:R},{hand.ControlledPlacement}"));
                report.Flush();
                return (hand.SlipTicks, hand.HeldTicks, hand.PeakClearance, success);
            }
        }

        [UnityTest]
        public IEnumerator ArticulatedSquirePalmCellsTransmitNativeContact()
        {
            string root = Application.persistentDataPath;
            string checkpoint = Path.Combine(root, "world.checkpoint");
            string outing = Path.Combine(root, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous", Path.Combine(root, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("Articulated palm study");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife(7);
            yield return new WaitForFixedUpdate();
            app.PauseSimulation();
            var research = new GameObject("Controlled palm load");
            research.transform.SetParent(_appGo.transform);
            var readings = new StringBuilder("learner,cell,compression_m,normal_n,max_penetration_m,residual_m,palm_friction_n,probe_slip_m\n");
            var previous = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                foreach (string id in new[] { "son", "daughter" })
                {
                    var driver = System.Linq.Enumerable.Single(Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None),
                        d => d.GetComponent<SegmentedBody>().PersonId == id);
                    var palm = driver.GetComponent<SegmentedBody>().RigPivot("rightHand").GetComponent<GraspPoint>();
                    var cells = palm.InstallCompliantPalmCells(research.transform);
                    var handBody = palm.GetComponent<Rigidbody>();
                    Assert.IsTrue(handBody.isKinematic, "The supported fixture holds the articulated posture.");
                    var probe = new GameObject("External palm probe");
                    probe.transform.SetParent(research.transform);
                    var middle = cells[1].GetComponent<BoxCollider>();
                    Vector3 normal = palm.transform.forward;
                    probe.transform.SetPositionAndRotation(middle.transform.position + normal * .012f, palm.transform.rotation);
                    var box = probe.AddComponent<BoxCollider>();
                    box.size = new Vector3(middle.size.x * 1.2f, middle.size.y * 4.4f, .012f);
                    box.contactOffset = .0006f;
                    box.sharedMaterial = middle.sharedMaterial;
                    var body = probe.AddComponent<Rigidbody>();
                    body.mass = .045f;
                    body.useGravity = false;
                    body.sleepThreshold = 0f;
                    body.constraints = RigidbodyConstraints.FreezeRotation;
                    foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                        if (collider != box && collider.gameObject != palm.gameObject &&
                            !System.Array.Exists(cells, cell => cell.gameObject == collider.gameObject))
                            Physics.IgnoreCollision(box, collider);
                    const float dt = .005f;
                    Physics.SyncTransforms();
                    float depth = 0f;
                    for (int step = 0; step < 80; step++)
                    {
                        foreach (var cell in cells) cell.ResetContactMeasurement();
                        body.AddForce(-normal * .36f);
                        Physics.Simulate(dt);
                        foreach (var cell in cells)
                            if (Physics.ComputePenetration(box, body.position, body.rotation, cell.GetComponent<Collider>(),
                                cell.transform.position, cell.transform.rotation, out _, out float overlap))
                                depth = Mathf.Max(depth, overlap);
                    }
                    var compression = System.Array.ConvertAll(cells, cell => cell.CompressionMetres);
                    var forces = System.Array.ConvertAll(cells, cell => cell.NormalImpulse / dt);
                    Vector3 tangent = palm.transform.up;
                    const float shearPulse = .20f;
                    float before = Vector3.Dot(body.linearVelocity, tangent);
                    body.AddForce(-normal * .36f + tangent * shearPulse);
                    Physics.Simulate(dt);
                    float after = Vector3.Dot(body.linearVelocity, tangent);
                    float friction = shearPulse - body.mass * (after - before) / dt;
                    Vector3 start = body.position;
                    for (int step = 0; step < 12; step++)
                    {
                        body.AddForce(-normal * .36f + tangent * .55f);
                        Physics.Simulate(dt);
                    }
                    float slip = Vector3.Dot(body.position - start, tangent);
                    Object.DestroyImmediate(probe);
                    for (int step = 0; step < 100; step++) Physics.Simulate(dt);
                    for (int i = 0; i < cells.Length; i++)
                        readings.AppendLine(System.FormattableString.Invariant(
                            $"{id},{i},{compression[i]:R},{forces[i]:R},{depth:R},{cells[i].CompressionMetres:R},{friction:R},{slip:R}"));
                    Assert.Greater(System.Linq.Enumerable.Sum(forces), .05f);
                    Assert.Greater(System.Linq.Enumerable.Max(compression), .0001f);
                    Assert.Less(depth, .003f);
                    Assert.Greater(friction, .015f);
                    Assert.Greater(slip, .003f);
                }
            }
            finally
            {
                Physics.simulationMode = previous;
                Object.DestroyImmediate(research);
                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-g"));
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "articulated-palm.csv"), readings.ToString());
            }
        }

        [UnityTest]
        public IEnumerator LocalizedPalmCellsDistributePhysicalLoadAndRecover()
        {
            yield return null;
            _appGo = new GameObject("Localized palm assay");
            var results = new System.Text.StringBuilder(
                "material,load,cell,compression_m,normal_n,contact_impulse_lateral_proxy_n,nominal_pressure_pa,engaged_area_m2,target_compression_m,recovered_m,platen_friction_reaction_n\n");
            var material = new PhysicsMaterial("Palm assay friction")
            {
                staticFriction = .65f, dynamicFriction = .55f, frictionCombine = PhysicsMaterialCombine.Average
            };
            var previous = Physics.simulationMode;
            float dt = .01f;
            const float area = .013f * .018f;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                for (int condition = 0; condition < 3; condition++)
                {
                    var basePoint = new Vector3(68f + condition * .5f, 6f, 49f);
                    var support = MakeBody("Tissue backing", basePoint);
                    support.isKinematic = true;
                    var cells = new CompliantSurface[3];
                    for (int cell = 0; cell < cells.Length; cell++)
                    {
                        var face = MakeBody("Tissue contact cell", basePoint +
                            new Vector3((cell - 1) * .014f, cell == 1 ? .019f : .016f, 0f));
                        FitBox(face, new Vector3(.013f, .009f, .018f));
                        cells[cell] = CompliantSurface.Fit(support, face, 165f, 4f, .015f);
                        cells[cell].MeasureContact = true;
                    }
                    var load = MakeBody("Material load", basePoint + Vector3.up * .053f);
                    load.rotation = Quaternion.Euler(0f, 0f, 180f);
                    load.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionZ;
                    load.mass = .026f;
                    var plate = MakeBody("Material face", load.position - Vector3.up * .02f);
                    FitBox(plate, new Vector3(.062f, .010f, .028f));
                    var targetPad = CompliantSurface.Fit(load, plate, condition == 1 ? 370f : 115f,
                        condition == 1 ? 6f : 16f, condition == 0 ? 0f : .024f);
                    Physics.SyncTransforms();
                    Physics.Simulate(dt);
                    float heavyCompression = 0f;
                    float heavyFriction = 0f;
                    for (int loadCase = 0; loadCase < 2; loadCase++)
                    {
                        load.mass = loadCase == 0 ? .026f : .21f;
                        for (int step = 0; step < 100; step++) Physics.Simulate(dt);
                        foreach (var cell in cells) cell.ResetContactMeasurement();
                        float push = loadCase == 0 ? 0f : .30f;
                        float before = load.linearVelocity.x * load.mass + plate.linearVelocity.x * plate.mass;
                        plate.AddForce(Vector3.right * push);
                        Physics.Simulate(dt);
                        float after = load.linearVelocity.x * load.mass + plate.linearVelocity.x * plate.mass;
                        float lateralReaction = push - (after - before) / dt;
                        int engaged = System.Linq.Enumerable.Count(cells, cell => cell.NormalImpulse / dt > .025f);
                        for (int cell = 0; cell < cells.Length; cell++)
                        {
                            var skin = cells[cell];
                            float force = skin.NormalImpulse / dt;
                            float shear = skin.ShearImpulse / dt;
                            results.AppendLine(System.FormattableString.Invariant(
                                $"{condition},{loadCase},{cell},{skin.CompressionMetres:F6},{force:F5},{shear:F5},{force / area:F1},{engaged * area:F6},{targetPad.CompressionMetres:F6},,{lateralReaction:F5}"));
                        }
                        if (condition == 0) Assert.AreEqual(loadCase == 0 ? 1 : 3, engaged);
                        if (loadCase == 1)
                        {
                            heavyCompression = targetPad.CompressionMetres;
                            heavyFriction = lateralReaction;
                        }
                    }
                    Assert.Greater(heavyFriction, .08f);
                    if (condition == 0) Assert.Less(heavyCompression, .001f);
                    else Assert.Greater(heavyCompression, condition == 1 ? .002f : .007f);
                    Object.DestroyImmediate(plate.gameObject);
                    Object.DestroyImmediate(load.gameObject);
                    for (int step = 0; step < 120; step++) Physics.Simulate(dt);
                    for (int cell = 0; cell < cells.Length; cell++)
                    {
                        float recovered = cells[cell].CompressionMetres;
                        results.AppendLine(System.FormattableString.Invariant($"{condition},unloaded,{cell},,,,,,{recovered:F6},"));
                        Assert.Less(recovered, .001f);
                    }
                }
            }
            finally
            {
                Physics.simulationMode = previous;
                Object.DestroyImmediate(material);
                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-f"));
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "localized-palm.csv"), results.ToString());
            }

            Rigidbody MakeBody(string name, Vector3 position)
            {
                var go = new GameObject(name);
                go.transform.SetParent(_appGo.transform);
                go.transform.position = position;
                var body = go.AddComponent<Rigidbody>();
                // The assay samples steady contact impulses after settling.
                body.sleepThreshold = 0f;
                return body;
            }

            void FitBox(Rigidbody body, Vector3 size)
            {
                var box = body.gameObject.AddComponent<BoxCollider>();
                box.size = size;
                box.contactOffset = .0006f;
                box.sharedMaterial = material;
            }
        }

        [UnityTest]
        public IEnumerator IdenticalWorkshopShellsProvideDiscriminatingNativePalmEvidence() =>
            RunControlledPalmStudy(matchedCheckpoints: false);

        [UnityTest]
        public IEnumerator NativePalmExperienceChangesForecastAcrossMatchedDevelopmentalCheckpoints() =>
            RunControlledPalmStudy(matchedCheckpoints: true);

        IEnumerator RunControlledPalmStudy(bool matchedCheckpoints)
        {
            yield return null;
            _appGo = new GameObject("Controlled palm assay");
            var palmObject = new GameObject("Assay palm");
            palmObject.transform.SetParent(_appGo.transform);
            var origin = new Vector3(60f, 8f, 50f);
            palmObject.transform.position = origin;
            var capsule = palmObject.AddComponent<CapsuleCollider>();
            capsule.radius = .04f;
            capsule.height = .10f;
            palmObject.AddComponent<Rigidbody>().isKinematic = true;
            var palm = palmObject.AddComponent<GraspPoint>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var close = typeof(GraspPoint).GetMethod("CloseOn", flags);
            var peak = typeof(GraspPoint).GetProperty("PeakContactForce", flags);
            var passive = typeof(GraspPoint).GetProperty("SkinNormalForce", flags);
            Assert.IsNotNull(close);
            Assert.IsNotNull(peak);
            Assert.IsNotNull(passive);
            var training = new (float Force, float Travel)[12];
            var probes = new (float Force, float Travel)[8];
            var previousMode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Assert.Greater(TestShell(PrimitiveType.Sphere, .12f, .054f, intendingGrip: false).Item1, 0f,
                    "A palm can sense a physical collision with no selected grasp.");
                for (int sample = 0; sample < training.Length; sample++)
                    training[sample] = TestShell(PrimitiveType.Sphere, sample % 2 == 0 ? .12f : .34f, .054f);
                for (int sample = 0; sample < probes.Length; sample++)
                    probes[sample] = TestShell(sample < 4 ? PrimitiveType.Cube : PrimitiveType.Sphere,
                        sample % 2 == 0 ? .15f : .42f, sample < 4 ? .050f : .059f);
            }
            finally { Physics.simulationMode = previousMode; }
            foreach (var result in training) Assert.Greater(result.Force, 0f, "The palm must sample a real impact.");
            foreach (var result in probes) Assert.Greater(result.Force, 0f, "A held-out shell must make real palm contact.");

            if (matchedCheckpoints)
            {
                EvaluateMatchedCheckpoints(training, probes);
                yield break;
            }
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-c"));
            Directory.CreateDirectory(output);
            using var evidence = new StreamWriter(Path.Combine(output, "controlled-palm-samples.csv"));
            evidence.WriteLine("phase,sample,normal_force_n,press_travel_m");
            for (int i = 0; i < training.Length; i++) WriteSample("training", i, training[i]);
            for (int i = 0; i < probes.Length; i++) WriteSample("heldout", i, probes[i]);
            using var report = new StreamWriter(Path.Combine(output, "controlled-palm-probes.csv"));
            report.WriteLine("learner,channels,condition,phase,pair,forecast_a,forecast_b,choice,observed_resistant_index");
            foreach (int seat in new[] { FamilySeats.Son, FamilySeats.Daughter })
            foreach (var senses in new[] { ObjectSenses.Visual, ObjectSenses.Touch, ObjectSenses.Visual | ObjectSenses.Touch })
            foreach (string condition in new[] { "experience", "attention-masked", "outcome-masked", "recall-masked" })
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7810);
                Assert.IsTrue(world.EnableHouseholdLife());
                Probe(world, "early", seat, senses, condition);
                for (int sample = 0; sample < training.Length; sample++)
                {
                    int track = 200 + sample;
                    var percept = Percept(senses, training[sample].Force, .68f, .34f);
                    for (int fixation = 0; fixation < 3; fixation++)
                    {
                        world.Tick();
                        if (condition != "attention-masked") world.ObserveObjectAttention(seat, track, percept, .9f);
                    }
                    if (condition == "outcome-masked") continue;
                    var forecast = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, percept);
                    world.ObserveObjectEffect(seat, track, ObjectTrial.ResistAppliedImpulse, percept,
                        training[sample].Travel < .023f, .9f, forecast, assisted: true);
                }
                world.EnableLifetimeDevelopment();
                for (int batch = 0; batch < 20 && world.DayIndex == 0; batch++) world.AdvanceLifetime(1, 128, 1000);
                Assert.AreEqual(1, world.DayIndex);
                var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                if (condition == "recall-masked")
                    restored.Find(restored.Home.PersonId(seat)).State.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
                Probe(restored, "after-sleep", seat, senses, condition);
            }

            void Probe(WorldSimulation world, string phase, int seat, ObjectSenses senses, string condition)
            {
                for (int pair = 0; pair < probes.Length / 2; pair++)
                {
                    int first = pair * 2 + pair % 2, second = pair * 2 + 1 - pair % 2;
                    var a = Percept(senses, probes[first].Force, .23f + .08f * pair, .47f);
                    var b = Percept(senses, probes[second].Force, .23f + .08f * pair, .47f);
                    int chosen = world.ChooseObjectForAction(seat, ObjectTrial.ResistAppliedImpulse, new[] { a, b }, out _, out _);
                    bool resistsA = probes[first].Travel < .023f, resistsB = probes[second].Travel < .023f;
                    int answer = resistsA == resistsB ? -1 : resistsA ? 0 : 1;
                    float fa = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, a).Forecast;
                    float fb = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, b).Forecast;
                    string channel = senses.ToString().Replace(", ", "+");
                    report.WriteLine(System.FormattableString.Invariant($"{world.Home.PersonId(seat)},{channel},{condition},{phase},{pair},{fa:F5},{fb:F5},{chosen},{answer}"));
                }
            }

            void WriteSample(string phase, int sample, (float Force, float Travel) measure) =>
                evidence.WriteLine(System.FormattableString.Invariant($"{phase},{sample},{measure.Force:F6},{measure.Travel:F6}"));

            static ObjectPercept Percept(ObjectSenses senses, float force, float shade, float size) =>
                new ObjectPercept(senses, new SensoryFeatureCue(shade, .43f, .31f, size, .45f), 0f, force / 16f, 0f);

            (float, float) TestShell(PrimitiveType shape, float mass, float size, bool intendingGrip = true)
            {
                var shell = GameObject.CreatePrimitive(shape);
                shell.transform.SetParent(_appGo.transform);
                shell.transform.localScale = Vector3.one * size;
                shell.transform.position = origin + Vector3.right * .155f;
                var body = shell.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.mass = mass;
                close.Invoke(palm, new object[] { intendingGrip ? body : null, 0f });
                Physics.SyncTransforms();
                body.linearVelocity = Vector3.left * .8f;
                for (int step = 0; step < 14; step++) Physics.Simulate(.02f);
                float measuredForce = (float)(intendingGrip ? peak : passive).GetValue(palm);
                Vector3 start = origin + 2f * Vector3.right;
                body.position = start;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                body.AddForce(Vector3.forward * .06f, ForceMode.Impulse);
                for (int step = 0; step < 5; step++) Physics.Simulate(.02f);
                float travel = Vector3.Dot(body.position - start, Vector3.forward);
                Object.DestroyImmediate(shell);
                return (measuredForce, travel);
            }
        }

        static void EvaluateMatchedCheckpoints((float Force, float Travel)[] training, (float Force, float Travel)[] probes)
        {
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-g", "development"));
            Directory.CreateDirectory(output);
            using var report = new StreamWriter(Path.Combine(output, "predictions.csv"));
            report.WriteLine("learner,condition,checkpoint,tick,probe,force_n,actual_travel_m,predicted_resistance,choice,observed_resistance");
            using var exposure = new StreamWriter(Path.Combine(output, "training.csv"));
            exposure.WriteLine("sample,force_n,travel_m,observed_resistance");
            for (int i = 0; i < training.Length; i++)
                exposure.WriteLine(System.FormattableString.Invariant($"{i},{training[i].Force:R},{training[i].Travel:R},{training[i].Travel < .023f}"));

            var founding = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 7810);
            Assert.IsTrue(founding.EnableHouseholdLife());
            byte[] early = founding.CaptureCheckpoint();
            File.WriteAllBytes(Path.Combine(output, "shared-early.checkpoint"), early);
            foreach (int seat in new[] { FamilySeats.Son, FamilySeats.Daughter })
            {
                foreach (bool receivesOutcomes in new[] { true, false })
                {
                    var world = WorldSimulation.RestoreCheckpoint(early);
                    var learner = world.Find(world.Home.PersonId(seat));
                    string condition = receivesOutcomes ? "contact-and-outcome" : "contact-only";
                    string label = learner.Spec.Id + "-" + condition;
                    Probe(world, "early", seat, condition);
                    for (int sample = 0; sample < training.Length; sample++)
                    {
                        var measured = training[sample];
                        var percept = Touch(measured.Force);
                        int track = 300 + sample;
                        for (int exposureTick = 0; exposureTick < 3; exposureTick++)
                        {
                            world.Tick();
                            world.ObserveObjectAttention(seat, track, percept, .9f);
                        }
                        if (receivesOutcomes)
                        {
                            var forecast = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, percept);
                            Assert.IsTrue(world.ObserveObjectEffect(seat, track, ObjectTrial.ResistAppliedImpulse,
                                percept, measured.Travel < .023f, .9f, forecast, assisted: true));
                        }
                    }
                    var trained = RestoreAt(world, label, "late");
                    Probe(trained, "late", seat, condition);
                    // Lifetime growth stays disabled. Both conditions get identical elapsed ticks and rest.
                    for (int tick = 0; tick < 180; tick++) trained.Tick();
                    var delayed = RestoreAt(trained, label, "delayed");
                    Probe(delayed, "delayed", seat, condition);
                    Assert.AreEqual(receivesOutcomes ? training.Length : 0,
                        delayed.Find(learner.Spec.Id).State.ObjectAttention.ObservedOutcomes);
                }
            }

            WorldSimulation RestoreAt(WorldSimulation world, string label, string phase)
            {
                byte[] checkpoint = world.CaptureCheckpoint();
                File.WriteAllBytes(Path.Combine(output, label + "-" + phase + ".checkpoint"), checkpoint);
                return WorldSimulation.RestoreCheckpoint(checkpoint);
            }

            void Probe(WorldSimulation world, string phase, int seat, string condition)
            {
                for (int i = 0; i < probes.Length; i += 2)
                {
                    bool reverse = (i / 2) % 2 != 0;
                    var pair = new[] { probes[i + (reverse ? 1 : 0)], probes[i + (reverse ? 0 : 1)] };
                    var cues = new[] { Touch(pair[0].Force), Touch(pair[1].Force) };
                    int chosen = world.ChooseObjectForAction(seat, ObjectTrial.ResistAppliedImpulse, cues, out _, out _);
                    for (int item = 0; item < pair.Length; item++)
                    {
                        var forecast = world.ForecastObjectEffect(seat, ObjectTrial.ResistAppliedImpulse, cues[item]);
                        report.WriteLine(System.FormattableString.Invariant(
                            $"{world.Home.PersonId(seat)},{condition},{phase},{world.TickCount},{i + item},{pair[item].Force:R},{pair[item].Travel:R},{forecast.Forecast:R},{chosen == item},{pair[item].Travel < .023f}"));
                    }
                }
            }

            static ObjectPercept Touch(float force) => new ObjectPercept(ObjectSenses.Touch, default, 0f, force / 16f, 0f);
        }

        [UnityTest]
        public IEnumerator PlaygroundPoolMeshFollowsTheAuthoritativeSimulationClock()
        {
            string root = Application.persistentDataPath;
            string checkpoint = Path.Combine(root, "world.checkpoint");
            string outing = Path.Combine(root, "outing_world_state.json");
            using var files = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(root, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("Playground wave clock fixture");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            for (int step = 0; step < 12; step++) yield return new WaitForFixedUpdate();
            var pool = GameObject.Find("Playground shallow pool");
            Assert.IsNotNull(pool);
            var mesh = pool.GetComponent<MeshFilter>().sharedMesh;
            var world = app.Simulation;
            int start = world.TickCount;
            for (int step = 0; step < 120 && world.TickCount - start < 15; step++)
                yield return new WaitForFixedUpdate();
            Assert.GreaterOrEqual(world.TickCount - start, 12);
            int lastWaveTick = world.TickCount - world.TickCount % 3;
            float lag = (world.TickCount - lastWaveTick) * WorldSimulation.Dt;
            // Rendering can follow the previous completed physics step.
            float waveHeight = mesh.vertices[0].y;
            float error = Mathf.Min(Mathf.Abs(waveHeight - ParkEnvironment.Surface(0f, 0f, world.SimSeconds - lag)),
                Mathf.Abs(waveHeight - ParkEnvironment.Surface(0f, 0f, world.SimSeconds - lag - 3f * WorldSimulation.Dt)));
            Assert.Less(error, .0002f);
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-eight"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "native-pool-clock.csv"), "tick,mesh_height,maximum_wave_error\n" +
                System.FormattableString.Invariant($"{world.TickCount},{waveHeight},{error}\n"));
        }

        [UnityTest]
        public IEnumerator TownLeafBendsRecoversAndKeepsItsBodyWhenDetached()
        {
            _appGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _appGo.name = "Leaf dynamics test";
            _appGo.transform.position = new Vector3(40f, 3f, 40f);
            _appGo.transform.localScale = new Vector3(.09f, .022f, .18f);
            var leaf = _appGo.AddComponent<AdaptiveTownLeaf>();
            leaf.Initialize();
            var body = leaf.GetComponent<Rigidbody>();
            var collider = leaf.GetComponent<Collider>();
            int identity = body.GetInstanceID();
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(body.isKinematic);
            leaf.Activate();
            float bend = 0f;
            for (int step = 0; step < 14; step++)
            {
                body.AddForceAtPosition(Vector3.down * .32f, body.position + Vector3.forward * .065f);
                yield return new WaitForFixedUpdate();
                bend = Mathf.Max(bend, Quaternion.Angle(Quaternion.identity, body.rotation));
            }
            Assert.IsTrue(leaf.Attached);
            Assert.Greater(bend, 1f, "Sub-threshold force should bend the leaf.");
            for (int step = 0; step < 45; step++) yield return new WaitForFixedUpdate();
            float settled = Quaternion.Angle(Quaternion.identity, body.rotation);
            Assert.Less(settled, bend);
            for (int step = 0; step < 20 && leaf.Attached; step++)
            {
                body.AddForceAtPosition(Vector3.down * 24f, body.position + Vector3.forward * .08f);
                yield return new WaitForFixedUpdate();
            }
            Assert.IsFalse(leaf.Attached);
            Assert.AreEqual(identity, leaf.GetComponent<Rigidbody>().GetInstanceID());
            Assert.IsTrue(collider.enabled);
            var payload = new WorldCheckpointPayload { AdaptiveLeaf = leaf.Capture() };
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, WorldCheckpointCodec.SerializeEnvelope(payload));
                Assert.IsTrue(WorldCheckpointCodec.TryReadAndValidate(path, 1, out var verified, out string issue), issue);
                leaf.Restore(verified.AdaptiveLeaf);
            }
            finally { File.Delete(path); }
            Assert.IsFalse(leaf.Attached);
            Assert.AreEqual(identity, leaf.GetComponent<Rigidbody>().GetInstanceID());
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-four"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "leaf-physics.csv"), "peak_bend_deg,residual_bend_deg,detached,collider_enabled\n" +
                System.FormattableString.Invariant($"{bend:F3},{settled:F3},{!leaf.Attached},{collider.enabled}\n"));
        }

        [UnityTest]
        public IEnumerator SquireImperfectGraspCarryThrowAndPersistencePlayMode()
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpointPath, checkpointPath + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));

            _appGo = new GameObject("DreamMachineP0BManipulationTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            EmbodimentDriver arthur = null;
            foreach (var driver in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (driver.GetComponent<SegmentedBody>().PersonId == "son") arthur = driver;
            Assert.IsNotNull(arthur);
            var rig = arthur.GetComponent<SegmentedBody>();
            var palm = rig.RigPivot("rightHand").GetComponent<GraspPoint>();
            var capsule = palm.GetComponent<CapsuleCollider>();

            var blockA = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var blockBase = GameObject.Find("Block base").GetComponentInParent<Rigidbody>();
            var roundPiece = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            var blockAWitness = blockA.GetComponent<HouseholdPropContact>();
            var roundWitness = roundPiece.GetComponent<HouseholdPropContact>();

            void PlaceProp(Rigidbody rb, Vector3 pos, Quaternion rot)
            {
                rb.transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
            Directory.CreateDirectory(footageDir);
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            void CaptureShot(string fileName, bool showControls = false)
            {
                if (render) CaptureCameraPng(Camera.main, Path.Combine(footageDir, fileName), 640, 360, showControls);
            }

            var metrics = new StringBuilder("phase,outcome,adaptation,metric_a,metric_b\n");

            // Phase 1: Weak grip closes on contact then slips under load, updating Library III adaptation.
            Vector3 hand = palm.transform.TransformPoint(capsule.center);
            Vector3 offset = Vector3.ProjectOnPlane(hand - arthur.WorldPosition, Vector3.up).normalized;
            if (offset.sqrMagnitude < .1f) offset = Vector3.right;
            PlaceProp(blockA, new Vector3(hand.x, .074f, hand.z) + offset * .087f, Quaternion.identity);
            Physics.SyncTransforms();
            app.SetDemoCamera((hand + blockA.position) * .5f, 165f, 43f, 1.8f);
            Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Carry, HouseholdBody.BlockA, pressureOverride: .12f));
            bool slipshot = false;
            for (int n = 0; n < 225; n++)
            {
                yield return new WaitForFixedUpdate();
                if (!slipshot && (palm.GrabbedBody == blockA || n == 12)) { CaptureShot("p0b_01_imperfect_slip.png"); slipshot = true; }
                if (app.LastManipulation("son") != ManipulationOutcome.None && n > 12) break;
            }
            CaptureShot("p0b_01_imperfect_slip.png");
            float adapted = app.Simulation.ReadGripAdaptation("son", HouseholdBody.BlockA);
            metrics.AppendLine(System.FormattableString.Invariant($"imperfect_slip,{app.LastManipulation("son")},{adapted:F3},{blockAWitness.CharacterContactCount},{blockA.position.y:F4}"));
            Assert.That(app.LastManipulation("son"), Is.EqualTo(ManipulationOutcome.Slipped));
            Assert.Greater(adapted, 0f);

            // Grow Arthur to child scale in place on his own side of the play mat for Carry, Throw, and Stack.
            var child = app.Simulation.Find("son");
            var infant = app.Simulation.GetInfantState("son");
            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
            Vector3 arthurHome = arthur.WorldPosition;
            Vector3 initSpine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up);
            float arthurYaw = initSpine.sqrMagnitude > .01f ? Mathf.Atan2(initSpine.x, initSpine.z) * Mathf.Rad2Deg : 0f;
            child.Body.AgeDays = 600f;
            infant.Milestones.Crawling = true;
            infant.Discomfort = 0f;
            infant.CryIntensity = 0f;
            infant.PrimaryNeed = InfantNeedKind.None;
            infant.PostureMode = InfantPostureMode.Supine;
            yield return null;
            Assert.Greater(rig.Dimensions.UpperArm, .11f);
            arthur.PreservePhysicalPlacement(arthurHome, arthurYaw,
                BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
            PlaceProp(blockA, arthurHome + Vector3.forward * 1.1f, Quaternion.identity);
            PlaceProp(ball, arthurHome + new Vector3(-1.2f, .125f, -.9f), Quaternion.identity);
            Physics.SyncTransforms();
            for (int n = 0; n < 30; n++)
            {
                infant.PostureMode = InfantPostureMode.Supine;
                yield return new WaitForFixedUpdate();
            }

            void OpenWorkspace(out Vector3 openShoulder, out Vector3 openHand, out Vector3 torsoAxis, out Vector3 sideOut)
            {
                torsoAxis = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up).normalized;
                if (torsoAxis.sqrMagnitude < .1f) torsoAxis = Vector3.forward;
                Vector3 axis = torsoAxis;
                Vector3 chestPos = rig.RigPivot("chest").position;
                Vector3 chestFlat = new Vector3(chestPos.x, 0f, chestPos.z);
                Vector3 perp = Vector3.Cross(Vector3.up, axis).normalized;
                Vector3[] obstacles =
                {
                    GameObject.Find("Toy bin") is GameObject tb ? tb.transform.position : new Vector3(-.87f, 0f, .68f),
                    new Vector3(.44f, 0f, 1.42f),   // Alice's mat home
                    new Vector3(.95f, 0f, .53f),    // Shape board
                    new Vector3(-1.80f, 0f, 1.00f), // Picture cards
                    new Vector3(-1.85f, 0f, 2.50f)  // Left seat
                };
                float Clearance(Vector3 dir)
                {
                    Vector3 work = chestFlat + dir * .32f - axis * .22f;
                    Vector3 throwPt = chestFlat + dir * .78f - axis * .25f;
                    float minDist = float.PositiveInfinity;
                    for (int i = 0; i < obstacles.Length; i++)
                    {
                        Vector3 o = new Vector3(obstacles[i].x, 0f, obstacles[i].z);
                        minDist = Mathf.Min(minDist, Vector3.Distance(work, o));
                        minDist = Mathf.Min(minDist, Vector3.Distance(throwPt, o));
                    }
                    return minDist;
                }
                sideOut = Clearance(perp) >= Clearance(-perp) ? perp : -perp;
                Vector3 leftS = rig.RigPivot("leftShoulder").position;
                Vector3 rightS = rig.RigPivot("rightShoulder").position;
                bool pickLeft = Vector3.Dot(leftS - chestPos, sideOut) >= Vector3.Dot(rightS - chestPos, sideOut);
                openShoulder = pickLeft ? leftS : rightS;
                var openPalm = rig.RigPivot(pickLeft ? "leftHand" : "rightHand").GetComponent<GraspPoint>();
                openHand = openPalm.transform.TransformPoint(openPalm.GetComponent<CapsuleCollider>().center);
            }

            void KeepCalmAndPlaying()
            {
                child.Body.Hunger = 0f;
                infant.Loneliness = 0f;
                infant.TimeSinceCareSeconds = 0f;
                infant.Discomfort = 0f;
                infant.CryIntensity = 0f;
                infant.PrimaryNeed = InfantNeedKind.None;
                infant.PostureMode = InfantPostureMode.Supine;
            }

            IEnumerator ResetToddlerSupine(float? customYaw = null)
            {
                arthur.PreservePhysicalPlacement(arthurHome, customYaw ?? arthurYaw,
                    BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
                Physics.SyncTransforms();
                for (int n = 0; n < 18; n++)
                {
                    KeepCalmAndPlaying();
                    yield return new WaitForFixedUpdate();
                }
            }

            // Phase 2: Carry RoundPiece via live palm grasp.
            KeepCalmAndPlaying();
            OpenWorkspace(out _, out Vector3 openHand, out Vector3 torsoAxis, out Vector3 sideOut);
            Vector3 carryStart = new Vector3(openHand.x, .054f, openHand.z) + sideOut * .08f;
            PlaceProp(roundPiece, carryStart, Quaternion.identity);
            Physics.SyncTransforms();
            int roundContactsBefore = roundWitness.CharacterContactCount;
            app.SetDemoCamera(arthur.WorldPosition + Vector3.up * .15f, 165f, 40f, 1.85f);
            Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Carry, HouseholdBody.RoundPiece));
            float carryTravel = 0f;
            bool carryShot = false;
            bool roundHeld = false;
            for (int n = 0; n < 260; n++)
            {
                KeepCalmAndPlaying();
                yield return new WaitForFixedUpdate();
                foreach (var handGrip in arthur.GetComponentsInChildren<GraspPoint>())
                    roundHeld |= handGrip.GrabbedBody == roundPiece;
                float horiz = Vector3.ProjectOnPlane(roundPiece.position - carryStart, Vector3.up).magnitude;
                carryTravel = Mathf.Max(carryTravel, horiz);
                if (!carryShot && horiz > .04f) { CaptureShot("p0b_02_carry.png"); carryShot = true; }
                if (app.LastManipulation("son") != ManipulationOutcome.None && n > 20) break;
            }
            if (!carryShot) CaptureShot("p0b_02_carry.png");
            int roundContactsAfter = roundWitness.CharacterContactCount;
            metrics.AppendLine(System.FormattableString.Invariant($"carry,{app.LastManipulation("son")},{adapted:F3},{carryTravel:F4},{roundContactsAfter - roundContactsBefore}"));
            Assert.That(app.LastManipulation("son"), Is.EqualTo(ManipulationOutcome.Carried));
            Assert.IsTrue(roundHeld);
            Assert.GreaterOrEqual(carryTravel, .06f);
            Assert.Greater(roundContactsAfter, roundContactsBefore);

            // Phase 3: Throw RoundPiece through live Swing acceleration and airborne release.
            PlaceProp(roundPiece, arthurHome + Vector3.forward * 1.3f, Quaternion.identity);
            yield return ResetToddlerSupine();
            KeepCalmAndPlaying();
            OpenWorkspace(out _, out openHand, out torsoAxis, out sideOut);
            Vector3 throwStart = new Vector3(openHand.x, .054f, openHand.z) + sideOut * .08f;
            PlaceProp(roundPiece, throwStart, Quaternion.identity);
            Physics.SyncTransforms();
            Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Throw, HouseholdBody.RoundPiece));
            float peakThrowSpeed = 0f;
            bool throwShot = false;
            for (int n = 0; n < 260; n++)
            {
                KeepCalmAndPlaying();
                yield return new WaitForFixedUpdate();
                float speed = Vector3.ProjectOnPlane(roundPiece.linearVelocity, Vector3.up).magnitude;
                peakThrowSpeed = Mathf.Max(peakThrowSpeed, speed);
                bool anyHeld = false;
                foreach (var g in arthur.GetComponentsInChildren<GraspPoint>()) anyHeld |= g.GrabbedBody == roundPiece;
                if (!throwShot && !anyHeld && speed > .55f) { CaptureShot("p0b_03_throw.png"); throwShot = true; }
                if (app.LastManipulation("son") != ManipulationOutcome.None && n > 20) break;
            }
            if (!throwShot) CaptureShot("p0b_03_throw.png");
            float throwDist = Vector3.ProjectOnPlane(roundPiece.position - throwStart, Vector3.up).magnitude;
            metrics.AppendLine(System.FormattableString.Invariant($"throw,{app.LastManipulation("son")},{adapted:F3},{peakThrowSpeed:F4},{throwDist:F4}"));
            Assert.That(app.LastManipulation("son"), Is.EqualTo(ManipulationOutcome.Thrown));

            // Phase 4: Generalized workspace reachability & provenance separation (no independent ReachGrasp credit for controlled motor runs).
            yield return ResetToddlerSupine();
            KeepCalmAndPlaying();
            Vector3 probeSpine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up).normalized;
            if (probeSpine.sqrMagnitude < .1f) probeSpine = Vector3.forward;
            Vector3 probeChestFlat = rig.RigPivot("chest").position; probeChestFlat.y = 0f;
            Vector3 probeRightFlat = rig.RigPivot("rightShoulder").position; probeRightFlat.y = 0f;
            Vector3 probeLat = probeRightFlat - probeChestFlat;
            probeLat = probeLat.sqrMagnitude > .001f ? probeLat.normalized : Vector3.Cross(Vector3.up, probeSpine).normalized;
            Vector3 rightProbe = probeRightFlat + probeLat * .20f - probeSpine * .31f + Vector3.up * .073f;
            Vector3 crossTorsoProbe = probeRightFlat - probeLat * .24f - probeSpine * .28f + Vector3.up * .073f;
            ArmReachResult rightReach = arthur.EvaluateArmReach(true, rightProbe);
            ArmReachResult crossReach = arthur.EvaluateArmReach(true, crossTorsoProbe);
            Assert.IsTrue(rightReach.Reachable, $"Expected ipsilateral right probe reachable (margin={rightReach.Margin:F3}, dist={rightReach.DistanceM:F3})");
            Assert.IsFalse(crossReach.Reachable, $"Expected contralateral cross-torso probe unreachable (margin={crossReach.Margin:F3}, dist={crossReach.DistanceM:F3})");
            Assert.That(child.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockA}")?.Source, Is.EqualTo("controlled-motor-execution"));
            Assert.That(child.State.Library.GetOrNull($"grasp:{HouseholdBody.RoundPiece}")?.Source, Is.EqualTo("controlled-motor-execution"));
            Assert.IsFalse(infant.Milestones.ReachGrasp, "Controlled motor execution must not grant independent ReachGrasp milestone.");
            metrics.AppendLine(System.FormattableString.Invariant($"reachability,Evaluated,{adapted:F3},{rightReach.DistanceM:F4},{rightReach.Margin:F4}"));
            PlaceProp(blockA, rightProbe, Quaternion.identity);
            Physics.SyncTransforms();

            // Phase 5: Persist props + grip adaptation + motor precision across UI Save / Load Save.
            Vector3 savedBlockA = blockA.position;
            Vector3 savedRound = roundPiece.position;
            float savedPrecision = app.Simulation.GetInfantState("son").MotorPrecision;
            ClickRuntimeButton("Save");
            PlaceProp(blockA, savedBlockA + new Vector3(.35f, .18f, -.25f), Quaternion.Euler(25f, 40f, 15f));
            PlaceProp(roundPiece, savedRound + new Vector3(-.30f, .14f, .25f), Quaternion.identity);
            Physics.SyncTransforms();
            for (int n = 0; n < 6; n++) yield return new WaitForFixedUpdate();
            ClickRuntimeButton("Load Save");

            var blockAAfter = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var roundAfter = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            EmbodimentDriver arthurAfter = null;
            foreach (var driver in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (driver.GetComponent<SegmentedBody>().PersonId == "son") arthurAfter = driver;
            Assert.IsNotNull(arthurAfter);

            float restoreGapA = Vector3.Distance(blockAAfter.position, savedBlockA);
            float restoreGapRound = Vector3.Distance(roundAfter.position, savedRound);
            float anchorGap = arthurAfter.MeasureMaxJointAnchorSeparationM();
            Assert.Less(restoreGapA, .01f);
            Assert.Less(restoreGapRound, .01f);
            Assert.That(app.Simulation.ReadGripAdaptation("son", HouseholdBody.BlockA), Is.EqualTo(adapted).Within(.001f));
            Assert.That(app.Simulation.GetInfantState("son").MotorPrecision, Is.EqualTo(savedPrecision).Within(.001f));
            Assert.Less(anchorGap, .025f);
            Assert.IsTrue(arthurAfter.VerifyNoDuplicatePhysicsComponents(out string detail), detail);
            CaptureShot("p0b_05_load_save.png", showControls: true);
            metrics.AppendLine(System.FormattableString.Invariant($"save_load,Restored,{adapted:F3},{restoreGapA:F5},{anchorGap:F5}"));

            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p0b-manipulation-metrics.csv")), metrics.ToString());
        }

        [UnityTest, Explicit("Known P0-B supine single-hand stacking blocker — see docs/CONTINUATION_CHECKPOINT.md")]
        public IEnumerator SquireMultiConfigStackingBlockerPlayMode()
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpointPath, checkpointPath + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));

            _appGo = new GameObject("DreamMachineP0BStackingBlockerTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            EmbodimentDriver arthur = null;
            foreach (var driver in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (driver.GetComponent<SegmentedBody>().PersonId == "son") arthur = driver;
            Assert.IsNotNull(arthur);
            var rig = arthur.GetComponent<SegmentedBody>();
            var blockA = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var blockBase = GameObject.Find("Block base").GetComponentInParent<Rigidbody>();
            var roundPiece = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();

            void PlaceProp(Rigidbody rb, Vector3 pos, Quaternion rot)
            {
                rb.transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            var child = app.Simulation.Find("son");
            var infant = app.Simulation.GetInfantState("son");
            Vector3 arthurHome = arthur.WorldPosition;
            Vector3 initSpine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up);
            float arthurYaw = initSpine.sqrMagnitude > .01f ? Mathf.Atan2(initSpine.x, initSpine.z) * Mathf.Rad2Deg : 0f;
            child.Body.AgeDays = 600f;
            infant.Milestones.Crawling = true;
            yield return null;
            arthur.PreservePhysicalPlacement(arthurHome, arthurYaw, BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
            PlaceProp(ball, arthurHome + new Vector3(-1.2f, .125f, -.9f), Quaternion.identity);
            Physics.SyncTransforms();

            void KeepCalmAndPlaying()
            {
                child.Body.Hunger = 0f;
                infant.Loneliness = 0f;
                infant.TimeSinceCareSeconds = 0f;
                infant.Discomfort = 0f;
                infant.CryIntensity = 0f;
                infant.PrimaryNeed = InfantNeedKind.None;
                infant.PostureMode = InfantPostureMode.Supine;
            }

            IEnumerator ResetToddlerSupine(float? customYaw = null)
            {
                arthur.PreservePhysicalPlacement(arthurHome, customYaw ?? arthurYaw,
                    BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
                Physics.SyncTransforms();
                for (int n = 0; n < 18; n++)
                {
                    KeepCalmAndPlaying();
                    yield return new WaitForFixedUpdate();
                }
            }

            void FindReachableStackPair(bool rightArm, out Vector3 blockStart, out Vector3 basePos)
            {
                Vector3 spine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up).normalized;
                if (spine.sqrMagnitude < .1f) spine = Vector3.forward;
                Vector3 chestFlat = rig.RigPivot("chest").position; chestFlat.y = 0f;
                Vector3 shoulderFlat = rig.RigPivot(rightArm ? "rightShoulder" : "leftShoulder").position; shoulderFlat.y = 0f;
                Vector3 lat = shoulderFlat - chestFlat;
                lat = lat.sqrMagnitude > .001f ? lat.normalized : Vector3.Cross(Vector3.up, spine).normalized * (rightArm ? 1f : -1f);
                blockStart = shoulderFlat + lat * .20f - spine * .33f + Vector3.up * .073f;
                basePos = shoulderFlat + lat * .26f - spine * .16f;
                float bestMargin = float.NegativeInfinity;
                for (float sb = .18f; sb <= .26f; sb += .04f)
                for (float cb = .29f; cb <= .37f; cb += .04f)
                {
                    Vector3 candA = shoulderFlat + lat * sb - spine * cb + Vector3.up * .073f;
                    var rA = arthur.EvaluateArmReach(rightArm, candA);
                    if (!rA.Reachable) continue;
                    for (float sd = .22f; sd <= .30f; sd += .04f)
                    for (float cd = .12f; cd <= .22f; cd += .05f)
                    {
                        Vector3 candBase = shoulderFlat + lat * sd - spine * cd;
                        if (Vector3.Distance(new Vector3(candA.x, 0f, candA.z), candBase) < .185f) continue;
                        Vector3 destTop = candBase + Vector3.up * .236f;
                        var rDest = arthur.EvaluateArmReach(rightArm, destTop, levelWrist: true);
                        var rClear = arthur.EvaluateArmReach(rightArm, destTop + Vector3.up * .035f, levelWrist: true);
                        if (!rDest.Reachable || !rClear.Reachable) continue;
                        float m = Mathf.Min(rA.Margin, Mathf.Min(rDest.Margin, rClear.Margin));
                        if (m > bestMargin) { bestMargin = m; blockStart = candA; basePos = candBase; }
                    }
                }
                Assert.Greater(bestMargin, -.05f, $"Expected reachable stack pair for rightArm={rightArm}");
            }

            IEnumerator RunStackTrial(string trialName, bool rightArm, float? yawOverride, float blockYawDeg)
            {
                PlaceProp(roundPiece, arthurHome + new Vector3(-.95f, .054f, .85f), Quaternion.identity);
                yield return ResetToddlerSupine(yawOverride);
                KeepCalmAndPlaying();
                FindReachableStackPair(rightArm, out Vector3 blockStart, out Vector3 basePos);
                PlaceProp(blockBase, basePos, Quaternion.identity);
                PlaceProp(blockA, blockStart, Quaternion.Euler(0f, blockYawDeg, 0f));
                Physics.SyncTransforms();
                Assert.IsTrue(app.TrySquireManipulation("son", ManipulationIntent.Stack, HouseholdBody.BlockA));
                float peakStackY = blockA.position.y;
                for (int n = 0; n < 340; n++)
                {
                    KeepCalmAndPlaying();
                    yield return new WaitForFixedUpdate();
                    peakStackY = Mathf.Max(peakStackY, blockA.position.y);
                    if (app.LastManipulation("son") != ManipulationOutcome.None && n > 30) break;
                }
                float stackHeight = blockA.position.y - blockBase.position.y;
                float stackOffset = Vector3.ProjectOnPlane(blockA.position - blockBase.position, Vector3.up).magnitude;
                Assert.That(app.LastManipulation("son"), Is.EqualTo(ManipulationOutcome.Stacked),
                    $"{trialName} failed: peakY={peakStackY:F4}m, height={stackHeight:F4}m, offset={stackOffset:F4}m, basePos={basePos:F3}");
                Assert.That(stackHeight, Is.EqualTo(.22f).Within(.035f));
            }

            yield return RunStackTrial("stack", rightArm: true, yawOverride: null, blockYawDeg: 0f);
            yield return RunStackTrial("stack_left_rotated", rightArm: false, yawOverride: arthurYaw + 30f, blockYawDeg: 20f);
        }

        [UnityTest]
        public IEnumerator ActiveTeachingGroundedLanguageAndIndependentExplorationPlayMode()
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpointPath, checkpointPath + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));

            _appGo = new GameObject("DreamMachineP1AActiveTeachingTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            WorldSimulation sim = app.Simulation;
            SimChild son = sim.Find("son");
            InfantState infant = sim.GetInfantState("son");
            EmbodimentDriver arthur = null;
            MentorEmbodiment marie = null;
            foreach (var d in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                if (d.GetComponent<SegmentedBody>().PersonId == "son") arthur = d;
            foreach (var m in Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None))
                if (m.name == "Marie") marie = m;
            Assert.IsNotNull(arthur);
            Assert.IsNotNull(marie);
            marie.ResetSafetyMetrics();

            var rig = arthur.GetComponent<SegmentedBody>();
            var blockA = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var blockB = GameObject.Find("Block B").GetComponent<Rigidbody>();
            var roundPiece = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();

            void PlaceProp(Rigidbody rb, Vector3 pos, Quaternion rot)
            {
                rb.transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            void KeepCalmAndPlaying()
            {
                son.Body.Hunger = 0f;
                infant.Loneliness = 0f;
                infant.TimeSinceCareSeconds = 0f;
                infant.Discomfort = 0f;
                infant.CryIntensity = 0f;
                infant.PrimaryNeed = InfantNeedKind.None;
                infant.PostureMode = InfantPostureMode.Supine;
            }

            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
            Directory.CreateDirectory(footageDir);
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            void CaptureShot(string fileName)
            {
                if (render && Camera.main != null)
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, fileName), 640, 360);
            }

            // Grow Arthur into toddler floor exploration scale on his mat home.
            Vector3 arthurHome = arthur.WorldPosition;
            Vector3 initSpine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up);
            float arthurYaw = initSpine.sqrMagnitude > .01f ? Mathf.Atan2(initSpine.x, initSpine.z) * Mathf.Rad2Deg : 0f;
            son.Body.AgeDays = 600f;
            infant.Milestones.Crawling = true;
            yield return null;
            arthur.PreservePhysicalPlacement(arthurHome, arthurYaw, BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
            PlaceProp(ball, arthurHome + new Vector3(-1.3f, .125f, -.9f), Quaternion.identity);
            Physics.SyncTransforms();

            // Place Block A in Arthur's reachable ipsilateral right workspace and Round piece as nearby distractor.
            Vector3 spine = Vector3.ProjectOnPlane(rig.RigPivot("head").position - rig.RigPivot("pelvis").position, Vector3.up).normalized;
            if (spine.sqrMagnitude < .1f) spine = Vector3.forward;
            Vector3 chestFlat = rig.RigPivot("chest").position; chestFlat.y = 0f;
            Vector3 rightFlat = rig.RigPivot("rightShoulder").position; rightFlat.y = 0f;
            Vector3 lat = (rightFlat - chestFlat).sqrMagnitude > .001f
                ? (rightFlat - chestFlat).normalized
                : Vector3.Cross(Vector3.up, spine).normalized;
            Vector3 blockSpot = rightFlat + lat * .20f - spine * .31f + Vector3.up * .073f;
            PlaceProp(blockA, blockSpot, Quaternion.identity);
            PlaceProp(roundPiece, blockSpot + lat * .22f + Vector3.up * .02f, Quaternion.identity);
            PlaceProp(blockB, arthurHome + new Vector3(.95f, .07f, 1.15f), Quaternion.identity);
            Physics.SyncTransforms();

            app.SetDemoCamera(arthurHome + Vector3.up * .25f, 165f, 38f, 2.35f);

            // Phase 1: Audible Merlin <-> Marie conversation without leaking vocabulary to Arthur.
            bool shotConvo = false;
            for (int n = 0; n < 120 && sim.Conversation.MentorToMentorCount < 2; n++)
            {
                KeepCalmAndPlaying();
                sim.RunTicks(3);
                yield return new WaitForFixedUpdate();
                if (!shotConvo && sim.Conversation.MentorToMentorCount >= 1)
                {
                    CaptureShot("p1a_01_mentor_convo.png");
                    shotConvo = true;
                }
            }
            if (!shotConvo) CaptureShot("p1a_01_mentor_convo.png");
            Assert.GreaterOrEqual(sim.Conversation.MentorToMentorCount, 2, "Expected audible mentor-to-mentor turn-taking.");
            Assert.Greater(sim.Skeleton.Ears[FamilySeats.Son].Count, 0, "Arthur should receive phoneme stream events.");
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount, "Mentor conversation alone must never grant vocabulary.");
            Assert.IsNotNull(sim.Conversation.NativeSpeechPosition);
            var ear = rig.RigPivot("leftEar").position;
            Assert.AreEqual(new System.Numerics.Vector2(ear.x, ear.z),
                sim.Conversation.NativeSpeechPosition(FamilySeats.Son));

            // Phase 2: Marie leads active lesson on Block A -> demo -> processing -> Arthur independent attempt -> feedback.
            Assert.IsTrue(app.TryStartActiveLesson(FamilySeats.Mother, "son", HouseholdBody.BlockA, TeachingStrategy.VisualDemo));
            var session = sim.ActiveLessons[0];
            bool checkedSingleExposure = false;
            bool shotDemo = false;
            bool shotAttempt = false;
            int vocabAfterOneUtterance = -1;
            for (int n = 0; n < 480; n++)
            {
                KeepCalmAndPlaying();
                yield return new WaitForFixedUpdate();
                if (!checkedSingleExposure && session.DemoSpoken)
                {
                    vocabAfterOneUtterance = son.State.Lexicon.VocabularyCount;
                    checkedSingleExposure = true;
                }
                if (!shotDemo && session.Phase == LessonPhase.Demonstrate && n % 12 == 0)
                {
                    CaptureShot("p1a_02_physical_demo.png");
                    shotDemo = true;
                }
                if (!shotAttempt && session.Phase == LessonPhase.LearnerAttempt && session.AttemptStarted)
                {
                    CaptureShot("p1a_03_independent_attempt.png");
                    shotAttempt = true;
                }
                if (!session.IsActive && session.CompletedLessons >= 1) break;
            }
            if (!shotDemo) CaptureShot("p1a_02_physical_demo.png");
            if (!shotAttempt) CaptureShot("p1a_03_independent_attempt.png");

            Assert.IsTrue(checkedSingleExposure, "Expected mentor invite utterance during lesson.");
            Assert.AreEqual(0, vocabAfterOneUtterance, "Single spoken exposure must not grant word acquisition.");
            Assert.GreaterOrEqual(session.CompletedLessons, 1, "Active lesson session should complete cleanly.");
            Assert.GreaterOrEqual(son.State.Competence.IndependentAttempts, 1, "Arthur should make an independent attempt.");
            Assert.GreaterOrEqual(sim.TeachingMemory[FamilySeats.Mother * 2 + 0].AttemptsFor(TeachingStrategy.VisualDemo), 1);
            Assert.IsNotNull(son.State.Library.GetOrNull("learn:attempt:BlockA"));
            Assert.Greater(marie.MinInfantFootClearanceM, 0.08f, "Marie must respect infant safety zone during demo.");

            // Phase 3: Repeated co-occurrence -> overnight sleep + checkpoint restore -> novel Block B generalization.
            var blockCue = app.BuildSensoryCueForProp(HouseholdBody.BlockA);
            var distractor = new[] { app.BuildSensoryCueForProp(HouseholdBody.RoundPiece) };
            for (int k = 0; k < 3 && son.State.Lexicon.VocabularyCount == 0; k++)
            {
                sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "block", blockCue, distractor, 0f, 1.8f, arthurHome.x, arthurHome.z, true);
            }
            Assert.GreaterOrEqual(son.State.Lexicon.VocabularyCount, 1, "Repeated grounded co-occurrence should acquire 'block'.");

            sim.ConsolidateNightLearning();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            SimChild restoredSon = restored.Find("son");
            uint blockSig = PhonemeWordCodec.ComputeWordSignature("block");
            var novelCandidates = new[]
            {
                app.BuildSensoryCueForProp(HouseholdBody.BlockB),
                app.BuildSensoryCueForProp(HouseholdBody.RoundPiece)
            };
            Assert.IsTrue(restoredSon.State.Lexicon.VerifyPostSleepComprehension(blockSig, novelCandidates, expectedIndex: 0),
                "Restored learner should generalize 'block' after sleep to novel Block B vs Round piece.");
            Assert.GreaterOrEqual(restoredSon.State.Lexicon.RetainedVocabularyCount, 1);

            // Phase 4: Respect autonomy cooldown window during independent exploration.
            Assert.Greater(session.AutonomyCooldownSec, 4.0f);
            Assert.IsFalse(app.TryStartActiveLesson(FamilySeats.Mother, "son", HouseholdBody.BlockB),
                "Autonomy cooldown must block immediate back-to-back lessons.");
            for (int n = 0; n < 30; n++)
            {
                KeepCalmAndPlaying();
                yield return new WaitForFixedUpdate();
            }
            Assert.IsFalse(session.IsActive);
            CaptureShot("p1a_04_solo_exploration.png");

            var p1aCsv = new StringBuilder();
            p1aCsv.AppendLine("metric,value");
            p1aCsv.AppendLine($"mentor_to_mentor_utterances,{sim.Conversation.MentorToMentorCount}");
            p1aCsv.AppendLine($"mentor_to_learner_utterances,{sim.Conversation.MentorToLearnerCount}");
            p1aCsv.AppendLine($"ear_phoneme_events,{sim.Skeleton.Ears[FamilySeats.Son].Count}");
            p1aCsv.AppendLine($"vocab_after_1_exposure,{vocabAfterOneUtterance}");
            p1aCsv.AppendLine($"vocab_after_lesson,{son.State.Lexicon.VocabularyCount}");
            p1aCsv.AppendLine($"retained_post_sleep_novel,{restoredSon.State.Lexicon.RetainedVocabularyCount}");
            p1aCsv.AppendLine($"independent_attempts,{son.State.Competence.IndependentAttempts}");
            p1aCsv.AppendLine(System.FormattableString.Invariant($"rolling_competence,{son.State.Competence.RollingCompetence:F4}"));
            p1aCsv.AppendLine(System.FormattableString.Invariant($"marie_min_clearance_m,{marie.MinInfantFootClearanceM:F4}"));
            p1aCsv.AppendLine(System.FormattableString.Invariant($"autonomy_cooldown_s,{session.AutonomyCooldownSec:F2}"));
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p1a-teaching-language-metrics.csv")), p1aCsv.ToString());
        }

        [UnityTest]
        public IEnumerator IndependentPlayNeurodiversityAndAccommodationsPlayMode()
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpointPath, checkpointPath + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));

            _appGo = new GameObject("DreamMachineP1BPlayNeurodiversityTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            WorldSimulation sim = app.Simulation;
            SimChild son = sim.Find("son");
            SimChild daughter = sim.Find("daughter");
            var sonDev = son.State.Development;
            var daughterDev = daughter.State.Development;
            var sonInfant = sim.GetInfantState("son");

            // Distinct seeded profiles without uniform stereotypes
            Assert.AreNotEqual(sonDev.Profile.PreferredRoundness, daughterDev.Profile.PreferredRoundness);
            Assert.AreNotEqual(sonDev.Profile.AuditorySensitivity, daughterDev.Profile.AuditorySensitivity);

            EmbodimentDriver arthur = null;
            EmbodimentDriver alice = null;
            foreach (var d in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
            {
                if (d.GetComponent<SegmentedBody>().PersonId == "son") arthur = d;
                else if (d.GetComponent<SegmentedBody>().PersonId == "daughter") alice = d;
            }
            Assert.IsNotNull(arthur);
            Assert.IsNotNull(alice);

            var blockA = GameObject.Find("Block A").GetComponent<Rigidbody>();
            var roundPiece = GameObject.Find("Round piece").GetComponent<Rigidbody>();
            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
            void PlaceProp(Rigidbody rb, Vector3 pos)
            {
                rb.transform.SetPositionAndRotation(pos, Quaternion.identity);
                rb.position = pos;
                rb.rotation = Quaternion.identity;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            void KeepCalm()
            {
                son.Body.Hunger = daughter.Body.Hunger = 0f;
                sonInfant.Loneliness = sonInfant.Discomfort = sonInfant.CryIntensity = 0f;
                sonInfant.PrimaryNeed = InfantNeedKind.None;
                var dInf = sim.GetInfantState("daughter");
                dInf.Loneliness = dInf.Discomfort = dInf.CryIntensity = 0f;
                dInf.PrimaryNeed = InfantNeedKind.None;
            }

            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
            Directory.CreateDirectory(footageDir);
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            void CaptureShot(string fileName)
            {
                if (render && Camera.main != null)
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, fileName), 640, 360);
            }

            Vector3 arthurHome = arthur.WorldPosition;
            son.Body.AgeDays = 600f;
            daughter.Body.AgeDays = 600f;
            sonInfant.Milestones.Crawling = true;
            yield return null;
            arthur.PreservePhysicalPlacement(arthurHome, 0f, BodyGrowth.HeightFraction(600f), lying: true, InfantPostureMode.Supine);
            PlaceProp(ball, arthurHome + new Vector3(-1.3f, .125f, -.9f));
            PlaceProp(blockA, arthurHome + new Vector3(.26f, .073f, -.25f));
            PlaceProp(roundPiece, arthurHome + new Vector3(-.28f, .054f, -.22f));
            Physics.SyncTransforms();

            app.SetDemoCamera(arthurHome + Vector3.up * .25f, 165f, 38f, 2.5f);

            // 1. Solitary play + emergent perceptual interest from lived physical focus
            SensoryFeatureCue blockCue = app.PerceivePropFeatures(blockA, 1f);
            for (int n = 0; n < 12; n++)
            {
                KeepCalm();
                sonDev.StepRegulationAndPlay(sim.TickCount + n, .2f, .14f, .15f,
                    peerNearby: false, peerSharingMaterials: false, sharedGoalAvailable: false,
                    energy: .85f, curiosity: .85f, blockCue);
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(SocialPlayForm.Solitary, sonDev.CurrentPlayForm);
            float emergedInterest = sonDev.ReadInterestFor(blockCue);
            Assert.Greater(emergedInterest, 0.35f);
            CaptureShot("p1b_01_solitary_interest.png");

            // 2. Voluntary Parallel play alongside Alice (no forced sharing or eye contact)
            sonDev.Profile.SocialInitiationThreshold = 0.25f;
            sonDev.SensoryLoad = 0.16f;
            sonDev.StepRegulationAndPlay(sim.TickCount + 20, .3f, .15f, .18f,
                peerNearby: true, peerSharingMaterials: false, sharedGoalAvailable: false,
                energy: .85f, curiosity: .80f);
            Assert.AreEqual(SocialPlayForm.Parallel, sonDev.CurrentPlayForm);
            for (int n = 0; n < 6; n++) { KeepCalm(); yield return new WaitForFixedUpdate(); }
            CaptureShot("p1b_02_parallel_play.png");

            // 3. Sensory load triggers harmless regulatory stimming; mentor respects rather than punishes
            sonDev.SensoryLoad = 0.78f;
            float wbBeforeStim = sonDev.WellBeing;
            for (int n = 0; n < 6; n++)
            {
                sonDev.StepRegulationAndPlay(sim.TickCount + 30 + n, .25f, .25f, .25f,
                    peerNearby: false, peerSharingMaterials: false, sharedGoalAvailable: false,
                    energy: .80f, curiosity: .60f);
            }
            Assert.GreaterOrEqual(sonDev.StimRegulationEpisodes, 1);
            Assert.Less(sonDev.SensoryLoad, 0.78f);
            Assert.GreaterOrEqual(sonDev.WellBeing, wbBeforeStim);
            CaptureShot("p1b_03_stim_regulation.png");

            // When stim regulation is active under overload, lesson backs off cleanly without suppressing stim
            sonDev.SensoryLoad = 0.65f;
            sonDev.ActiveStim = StimBehavior.GentleRock;
            Assert.IsTrue(app.TryStartActiveLesson(FamilySeats.Mother, "son", HouseholdBody.BlockA, TeachingStrategy.VisualDemo));
            for (int n = 0; n < 30 && sim.ActiveLessons[0].IsActive; n++)
            {
                KeepCalm();
                yield return new WaitForFixedUpdate();
            }
            Assert.IsTrue(sim.ActiveLessons[0].LearnerDeclined || !sim.ActiveLessons[0].AttemptStarted);
            Assert.GreaterOrEqual(sonDev.StimRegulationEpisodes, 1);

            // 4. Advance transition notice + matched accommodations + Cooperative play + checkpoint restore
            sim.RecordRoutineTransition("daughter", RoutineKind.TidyUp, advanceNotice: true);
            Assert.AreEqual(1, daughterDev.AdvanceNoticesReceived);

            sonDev.SensoryLoad = 0.58f;
            sonDev.Profile.Distractibility = 0.85f;
            sonDev.Profile.SustainedAttentionSpan = 0.25f;
            sonDev.Profile.ActivityNeed = 0.80f;
            sonDev.EvaluateSelfSelectedGoal(0.65f, 3.0f, alignedWithInterest: true, AccommodationFlags.None,
                out float unaccommProg, out _);
            AccommodationFlags matched = AccommodationFlags.ShortChunkedSteps |
                                         AccommodationFlags.QuietLowStimEnvironment |
                                         AccommodationFlags.MovementBreakAllowed |
                                         AccommodationFlags.VisualSupportCue;
            sim.ApplyLearnerAccommodations("son", matched);
            sonDev.EvaluateSelfSelectedGoal(0.65f, 3.0f, alignedWithInterest: true, matched,
                out float accommProg, out _);
            Assert.Greater(accommProg, unaccommProg + 0.15f);

            sonDev.SensoryLoad = 0.15f;
            sonDev.StepRegulationAndPlay(sim.TickCount + 60, .4f, .14f, .14f,
                peerNearby: true, peerSharingMaterials: true, sharedGoalAvailable: true,
                energy: .88f, curiosity: .90f,
                reciprocalParticipation: true, communicatedIntent: true,
                provenance: PlayObservationProvenance.ResearcherCondition);
            Assert.AreEqual(SocialPlayForm.Cooperative, sonDev.CurrentPlayForm);
            CaptureShot("p1b_04_cooperative_play.png");

            float preSaveInterest = sonDev.ReadInterestFor(blockCue);
            Assert.Greater(preSaveInterest, 0.35f);
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            var restoredSonDev = restored.Find("son").State.Development;
            Assert.AreEqual(preSaveInterest, restoredSonDev.ReadInterestFor(blockCue), 1e-3f);
            Assert.AreEqual(matched, restoredSonDev.ActiveAccommodations);

            var csv = new StringBuilder();
            csv.AppendLine("metric,value");
            csv.AppendLine($"solitary_count,{sonDev.PlayFormCounts[(int)SocialPlayForm.Solitary]}");
            csv.AppendLine($"parallel_count,{sonDev.PlayFormCounts[(int)SocialPlayForm.Parallel]}");
            csv.AppendLine($"cooperative_count,{sonDev.PlayFormCounts[(int)SocialPlayForm.Cooperative]}");
            csv.AppendLine($"stim_episodes,{sonDev.StimRegulationEpisodes}");
            csv.AppendLine(System.FormattableString.Invariant($"emerged_interest,{emergedInterest:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"unaccommodated_goal_prog,{unaccommProg:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"accommodated_goal_prog,{accommProg:F4}"));
            csv.AppendLine($"daughter_advance_notices,{daughterDev.AdvanceNoticesReceived}");
            csv.AppendLine(System.FormattableString.Invariant($"well_being,{sonDev.WellBeing:F4}"));
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p1b-play-neurodiversity-metrics.csv")), csv.ToString());
        }

        [UnityTest]
        public IEnumerator EmbodiedScentAndAssistedStandingPlayMode()
            => RunEmbodiedGroundingAudit();

        [UnityTest, Explicit("Research acceptance: native contact peaks do not sustain loading on one patch in this fixture.")]
        public IEnumerator NativeContactParesthesiaAndRecoveryPlayMode()
            => RunEmbodiedGroundingAudit(checkPressure: true);

        [UnityTest, Explicit("Research acceptance: the current upright controller applies external balance torque and traction.")]
        public IEnumerator IndependentStandingAndWalkingPlayMode()
            => RunEmbodiedGroundingAudit(checkIndependent: true);

        IEnumerator RunEmbodiedGroundingAudit(bool checkPressure = false, bool checkIndependent = false)
        {
            string checkpointPath = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpointPath, checkpointPath + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));

            _appGo = new GameObject("DreamMachineP1CEmbodiedSensesTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int n = 0; n < 12; n++) yield return new WaitForFixedUpdate();

            WorldSimulation sim = app.Simulation;
            SimChild son = sim.Find("son");
            var sonInfant = sim.GetInfantState("son");
            var daughterInfant = sim.GetInfantState("daughter");

            EmbodimentDriver arthur = null;
            foreach (var d in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
            {
                if (d.GetComponent<SegmentedBody>().PersonId == "son") { arthur = d; break; }
            }
            Assert.IsNotNull(arthur);
            MentorEmbodiment merlin = null;
            foreach (var m in Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None))
            {
                if (m.name.Contains("Merlin") || m.GetComponent<SegmentedBody>()?.PersonId == "father") { merlin = m; break; }
            }
            Assert.IsNotNull(merlin);

            void KeepCalm()
            {
                son.Body.Hunger = 0f;
                sonInfant.Loneliness = sonInfant.Discomfort = sonInfant.CryIntensity = 0f;
                sonInfant.PrimaryNeed = InfantNeedKind.None;
                daughterInfant.Loneliness = daughterInfant.Discomfort = daughterInfant.CryIntensity = 0f;
                daughterInfant.PrimaryNeed = InfantNeedKind.None;
            }

            string footageDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "footage"));
            Directory.CreateDirectory(footageDir);
            bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            void CaptureShot(string fileName)
            {
                if (render && Camera.main != null)
                    CaptureCameraPng(Camera.main, Path.Combine(footageDir, fileName), 640, 360);
            }

            // 1. Dynamic moving caregiver scent emitter + strict no-scent -> no-association audit
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-5f);
            Vector3 arthurHome = arthur.WorldPosition;
            son.Body.AgeDays = 600f;
            sonInfant.Milestones.Crawling = true;
            sonInfant.Milestones.Sitting = true;
            son.X = 8.5f;
            son.Z = 8.5f;
            float outOfRangeRelief = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Lonely, "warm_hold", 0.85f, 0.15f, heardVoice: true, heldWithHeadSupport: true);
            Assert.Greater(outOfRangeRelief, 0.20f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-5f,
                "Caregiving outside detected olfactory range must yield zero scent comfort association.");

            Vector3 merlinPos = merlin.WorldPosition;
            sim.SyncCaregiverScentPosition(FamilySeats.Father, merlinPos.x, merlinPos.z);
            son.X = merlinPos.x;
            son.Z = merlinPos.z + 0.25f;
            float sampledFatherScent = sim.Scents.Sample(son.X, son.Z, ScentSignature.CaregiverA,
                sim.Skeleton != null ? sim.Skeleton.Occlusion : null, 0f);
            Assert.Greater(sampledFatherScent, 0.25f);

            float relief = sim.RecordCaregivingExperience("son", FamilySeats.Father, "Merlin",
                InfantNeedKind.Lonely, "warm_hold", 0.82f, 0.14f, heardVoice: true, heldWithHeadSupport: true);
            Assert.Greater(relief, 0.20f);
            float earnedComfortA = son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA);
            Assert.Greater(earnedComfortA, 0.10f);
            Assert.AreEqual(0f, son.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverB), 1e-5f);

            app.SetDemoCamera(arthurHome + Vector3.up * 0.35f, 165f, 32f, 2.3f);
            yield return new WaitForFixedUpdate();
            CaptureShot("p1c_01_olfactory_comfort.png");

            // 2. Physical caregiver handholding (zero root-lift abstraction) + measured forces
            float standScale = BodyGrowth.HeightFraction(600f);
            arthur.PreservePhysicalPlacement(arthurHome, 0f, standScale, lying: false, InfantPostureMode.Standing);
            sonInfant.PostureMode = InfantPostureMode.Standing;
            sonInfant.MotorCommand.PostureMode = InfantPostureMode.Standing;
            son.State.AssistedLocomotion.BeginSupport(SupportModality.TwoHandCaregiver, 0.85f);
            Vector3 standPos = arthur.WorldPosition;
            arthur.SetAssistedSupport(SupportModality.TwoHandCaregiver, 0.85f,
                standPos + new Vector3(-0.18f, 0.14f, 0.10f),
                standPos + new Vector3(0.18f, 0.14f, 0.10f),
                useRootLiftAbstraction: false);
            yield return new WaitForFixedUpdate();

            float peakHandSupportN = 0f;
            float peakRootAbstractionN = 0f;
            float peakFootReactionN = 0f;
            int previousAssistedSteps = arthur.StepCount;
            for (int n = 0; n < 25; n++)
            {
                KeepCalm();
                arthur.Offer(new LocomotionSample { Stage = MotorStage.Stand, Strength = 0.72f, HeightScale = standScale },
                    standPos, false);
                yield return new WaitForFixedUpdate();
                peakHandSupportN = Mathf.Max(peakHandSupportN, arthur.MeasuredLeftHandSupportN + arthur.MeasuredRightHandSupportN);
                peakRootAbstractionN = Mathf.Max(peakRootAbstractionN, arthur.MeasuredRootLiftAbstractionN);
                peakFootReactionN = Mathf.Max(peakFootReactionN, arthur.LeftFootReactionN + arthur.RightFootReactionN);
                int currentSteps = arthur.StepCount;
                sim.RecordAssistedLocomotionStep("son", Time.fixedDeltaTime, arthur.HasLoadedFoot,
                    arthur.CurrentTiltErrorDeg < 55f, currentSteps > previousAssistedSteps,
                    LocomotorEvidenceSource.ControlledNativePhysics,
                    arthur.MeasuredLeftHandSupportN + arthur.MeasuredRightHandSupportN, arthur.MeasuredRootLiftAbstractionN);
                previousAssistedSteps = currentSteps;
            }
            Assert.IsFalse(arthur.IsUsingRootLiftAbstraction);
            Assert.AreEqual(0f, peakRootAbstractionN, 1e-5f);
            Assert.Greater(peakHandSupportN, 1.0f);
            Assert.Greater(peakFootReactionN, 0.1f);
            Assert.Greater(son.State.AssistedLocomotion.AssistedStandingSec, 0.25f);
            Assert.AreEqual(0f, son.State.AssistedLocomotion.UnsupportedStandingSec, 1e-5f);
            Assert.IsFalse(sonInfant.Milestones.Standing);
            Assert.IsFalse(sonInfant.Milestones.Walking);
            CaptureShot("p1c_02_assisted_two_hand.png");

            // Label check: explicit root-lift abstraction reports non-zero telemetry and never unlocks milestones
            arthur.SetAssistedSupport(SupportModality.TwoHandCaregiver, 0.85f,
                standPos + new Vector3(-0.18f, 0.14f, 0.10f),
                standPos + new Vector3(0.18f, 0.14f, 0.10f),
                useRootLiftAbstraction: true);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(arthur.IsUsingRootLiftAbstraction);
            float labeledAbstractionN = arthur.MeasuredRootLiftAbstractionN;
            Assert.Greater(labeledAbstractionN, 0.5f);

            son.State.AssistedLocomotion.BeginSupport(SupportModality.OneHandCaregiver, 0.45f);
            arthur.SetAssistedSupport(SupportModality.OneHandCaregiver, 0.45f,
                Vector3.zero, standPos + new Vector3(0.18f, 0.14f, 0.10f), useRootLiftAbstraction: false);
            float peakRightHandSupportN = 0f;
            for (int n = 0; n < 10; n++)
            {
                KeepCalm();
                yield return new WaitForFixedUpdate();
                Assert.AreEqual(0f, arthur.MeasuredLeftHandSupportN, 1e-5f);
                Assert.AreEqual(0f, arthur.MeasuredRootLiftAbstractionN, 1e-5f);
                peakRightHandSupportN = Mathf.Max(peakRightHandSupportN, arthur.MeasuredRightHandSupportN);
            }
            Assert.Greater(peakRightHandSupportN, 0f);

            var csv = new StringBuilder();
            csv.AppendLine("metric,value");
            csv.AppendLine(System.FormattableString.Invariant($"sampled_father_scent,{sampledFatherScent:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"earned_comfort_caregiver_a,{earnedComfortA:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"peak_hand_support_n,{peakHandSupportN:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"peak_foot_reaction_n,{peakFootReactionN:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"pure_hand_root_abstraction_n,{peakRootAbstractionN:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"labeled_root_abstraction_n,{labeledAbstractionN:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"assisted_standing_sec,{son.State.AssistedLocomotion.AssistedStandingSec:F4}"));

            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            SimChild saved = restored.Find("son");
            Assert.AreEqual(earnedComfortA, saved.State.Attachment.ComfortAssociationOf(ScentSignature.CaregiverA), 1e-3f);
            Assert.AreEqual(son.State.AssistedLocomotion.AssistedStandingSec, saved.State.AssistedLocomotion.AssistedStandingSec, 1e-3f);
            Assert.IsFalse(restored.GetInfantState("son").Milestones.Standing);
            Assert.IsFalse(restored.GetInfantState("son").Milestones.Walking);
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs",
                "p1c-senses-locomotion-metrics.csv")), csv.ToString());

            if (checkIndependent)
            {
                son.State.AssistedLocomotion.FadeSupport(1f);
                arthur.SetAssistedSupport(SupportModality.None, 0f, Vector3.zero, Vector3.zero);
                Vector3 goal = standPos + Vector3.forward;
                arthur.PreservePhysicalPlacement(standPos, 0f, standScale, lying: false, InfantPostureMode.Standing);
                arthur.SetUprightControllerTrial(true, standPos);
                var stand = new LocomotionSample { Stage = MotorStage.Stand, Strength = 0.72f, HeightScale = standScale };
                var walk = new LocomotionSample { Stage = MotorStage.Walk, Strength = 0.80f, HeightScale = standScale };
                float standingSeconds = 0f, bestStandingSeconds = 0f, peakFootReaction = 0f;
                int controllerFrames = 0;
                bool PhysicallyUnassisted() => arthur.ActiveSupportModality == SupportModality.None &&
                    arthur.MeasuredTotalSupportForceN <= 0.01f && arthur.CareSupportWeight <= 0.001f &&
                    !arthur.AppliedUprightControllerForces;

                for (int n = 0; n < 120; n++)
                {
                    KeepCalm();
                    arthur.Offer(stand, standPos, false);
                    yield return new WaitForFixedUpdate();
                    if (arthur.AppliedUprightControllerForces) controllerFrames++;
                    peakFootReaction = Mathf.Max(peakFootReaction, arthur.LeftFootReactionN + arthur.RightFootReactionN);
                    standingSeconds = PhysicallyUnassisted() && arthur.HasLoadedFoot && arthur.CurrentTiltErrorDeg < 35f
                        ? standingSeconds + Time.fixedDeltaTime : 0f;
                    bestStandingSeconds = Mathf.Max(bestStandingSeconds, standingSeconds);
                }

                arthur.SetUprightControllerTrial(true, goal);
                int walkStartSteps = arthur.StepCount;
                int walkStartFalls = arthur.FallCount;
                Vector3 walkStart = arthur.WorldPosition;
                bool unassistedWalk = true;
                for (int n = 0; n < 180; n++)
                {
                    KeepCalm();
                    arthur.Offer(walk, goal, false);
                    yield return new WaitForFixedUpdate();
                    unassistedWalk &= PhysicallyUnassisted();
                    if (arthur.AppliedUprightControllerForces) controllerFrames++;
                }
                int contactSteps = arthur.StepCount - walkStartSteps;
                int falls = arthur.FallCount - walkStartFalls;
                float distance = Vector3.Dot(arthur.WorldPosition - walkStart, Vector3.forward);
                string evidence = System.FormattableString.Invariant(
                    $"standing={bestStandingSeconds:F2}s, peakFootReaction={peakFootReaction:F2}N, contactSteps={contactSteps}, forward={distance:F3}m, falls={falls}, tilt={arthur.CurrentTiltErrorDeg:F1}deg, controllerFrames={controllerFrames}");
                TestContext.WriteLine(evidence);
                Assert.GreaterOrEqual(bestStandingSeconds, 2f, evidence);
                Assert.IsTrue(unassistedWalk, evidence);
                Assert.AreEqual(0, falls, evidence);
                Assert.GreaterOrEqual(contactSteps, 4, evidence);
                Assert.GreaterOrEqual(distance, 0.35f, evidence);
                Assert.Less(arthur.CurrentTiltErrorDeg, 35f, evidence);
                yield break;
            }

            Assert.AreEqual(0, son.State.LocomotorExperiment.IndependentTrials);
            Assert.AreEqual(0f, son.State.LocomotorExperiment.PostSleepRetention);
            if (!checkPressure) yield break;

            // 3. Embodied paresthesia driven SOLELY by live PhysX contact pressure -> spontaneous repositioning -> recovery
            SkinPainMap skin = sim.Skeleton.Skin[FamilySeats.Son];
            arthur.BindSkinPainMap(skin);
            Vector3 stationarySpot = standPos;
            arthur.PreservePhysicalPlacement(stationarySpot, 0f, standScale, lying: false, InfantPostureMode.Standing);
            arthur.SetAssistedSupport(SupportModality.TwoHandCaregiver, 0.85f,
                stationarySpot + new Vector3(-0.18f, 0.14f, 0.10f),
                stationarySpot + new Vector3(0.18f, 0.14f, 0.10f),
                useRootLiftAbstraction: false);

            float peakParesthesia = 0f;
            float peakPressure = 0f;
            float peakTingle = 0f;
            for (int n = 0; n < 300; n++)
            {
                KeepCalm();
                arthur.Offer(new LocomotionSample { Stage = MotorStage.Stand, Strength = 0.72f, HeightScale = standScale },
                    stationarySpot, false);
                yield return new WaitForFixedUpdate();
                for (int patch = 0; patch < SkinPainMap.PatchCount; patch++)
                    peakPressure = Mathf.Max(peakPressure, skin.PressureOf(patch));
                peakParesthesia = Mathf.Max(peakParesthesia, skin.MaxParesthesia);
                if (arthur.SpontaneousRepositionCount >= 1 && peakParesthesia >= 0.12f) break;
            }
            TestContext.WriteLine(System.FormattableString.Invariant(
                $"peakPressure={peakPressure:F4}, peakParesthesia={peakParesthesia:F4}, repositionCount={arthur.SpontaneousRepositionCount}"));
            Assert.Greater(peakParesthesia, 0.12f, "Sustained live floor pressure must generate paresthesia without manual pressure injection.");
            Assert.GreaterOrEqual(arthur.SpontaneousRepositionCount, 1, "Paresthesia must trigger spontaneous limb repositioning.");

            int affectedPatch = skin.MostAffectedPatch >= 0 ? skin.MostAffectedPatch : (int)BodySegment.LeftFoot;
            float impairedMotor = skin.MotorReliabilityOf(affectedPatch);
            Assert.Less(impairedMotor, 0.96f);

            for (int n = 0; n < 120; n++)
            {
                KeepCalm();
                arthur.Offer(new LocomotionSample { Stage = MotorStage.Stand, Strength = 0.72f, HeightScale = standScale },
                    stationarySpot, false);
                yield return new WaitForFixedUpdate();
                for (int p = 0; p < SkinPainMap.PatchCount; p++)
                    peakTingle = Mathf.Max(peakTingle, skin.TingleOf(p));
                if (skin.ParesthesiaOf(affectedPatch) < peakParesthesia * 0.5f && peakTingle > 0.005f) break;
            }
            Assert.Greater(peakTingle, 0.005f, "Unloading the compressed limb must emit benign release tingle.");
            Assert.Less(skin.ParesthesiaOf(affectedPatch), peakParesthesia);
            CaptureShot("p1c_04_paresthesia_recovery.png");

            csv.AppendLine(System.FormattableString.Invariant($"peak_paresthesia,{peakParesthesia:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"impaired_motor_reliability,{impairedMotor:F4}"));
            csv.AppendLine(System.FormattableString.Invariant($"release_tingle,{peakTingle:F4}"));
            csv.AppendLine($"spontaneous_reposition_count,{arthur.SpontaneousRepositionCount}");
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "p1c-pressure-metrics.csv")), csv.ToString());
        }

        [UnityTest]
        public IEnumerator HouseholdScheduleAndPhysicalSaveContinueInTheMainScene()
        {
            string checkpoint = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            _appGo = new GameObject("DreamMachineHouseholdScheduleTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;

            WorldSimulation sim = app.Simulation;
            sim.Find("son").Body.AgeDays = TownContract.AttachmentAgeDays;
            sim.Find("daughter").Body.AgeDays = TownContract.AttachmentAgeDays;
            sim.SimSeconds = 1.8f;
            for (int n = 0; n < 40 && !sim.Skeleton.Visit.Present; n++)
                yield return new WaitForFixedUpdate();
            Assert.IsTrue(sim.Skeleton.Visit.Present);
            Assert.AreEqual(LocationId.Home, sim.Skeleton.Place);
            Assert.IsFalse(sim.Skeleton.Visit.ParentGreeted);

            sim.SimSeconds = 21.8f;
            for (int n = 0; n < 40 && sim.Skeleton.Travel.Place != "playground"; n++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual("playground", sim.Skeleton.Travel.Place);
            Assert.IsFalse(sim.Skeleton.Visit.Present);
            Assert.IsFalse(sim.Skeleton.Visit.SaidGoodbye);

            app.PauseSimulation();
            int savedTick = sim.TickCount;
            app.SaveAll();
            Assert.IsTrue(File.Exists(checkpoint));
            app.RestoreWorld();
            yield return null;
            Assert.AreNotSame(sim, app.Simulation);
            Assert.AreEqual(savedTick, app.Simulation.TickCount);
            Assert.AreEqual("playground", app.Simulation.Skeleton.Travel.Place);
            Assert.AreEqual(sim.Find("son").Spec.BirthSeed, app.Simulation.Find("son").Spec.BirthSeed);
            Assert.AreEqual(sim.Skeleton.Visit.VisitorNameId, app.Simulation.Skeleton.Visit.VisitorNameId);
            Assert.IsFalse(app.Simulation.GetInfantState("son").Milestones.Walking);
            Assert.IsTrue(app.Paused);
        }

        [UnityTest]
        public IEnumerator NeighborReachesTheDoorAndConversesWithTheEmbodiedHost()
        {
            string checkpoint = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            _appGo = new GameObject("DreamMachineVisitorTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;

            var sim = app.Simulation;
            sim.Find("son").Body.AgeDays = TownContract.AttachmentAgeDays;
            sim.Find("daughter").Body.AgeDays = TownContract.AttachmentAgeDays;
            // Isolate an available host by keeping both learners' care needs settled.
            void KeepCareNeedsSettled()
            {
                for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
                {
                    var learner = sim.Find(FamilySeats.Keys[seat]);
                    var infant = sim.GetInfantStateBySeat(seat);
                    learner.Body.Hunger = 0f;
                    infant.Discomfort = infant.Loneliness = infant.CryIntensity = 0f;
                    infant.PrimaryNeed = InfantNeedKind.None;
                }
            }
            KeepCareNeedsSettled();
            MentorEmbodiment robin = null;
            bool heardReply = false;
            for (int n = 0; n < 520; n++)
            {
                KeepCareNeedsSettled();
                yield return new WaitForFixedUpdate();
                if (robin == null)
                {
                    foreach (var mentor in Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None))
                    {
                        if (mentor.GetComponent<SegmentedBody>().PersonId != "neighbor-1") continue;
                        robin = mentor;
                        break;
                    }
                }
                if (!heardReply && sim.Conversation.TryGetActive(sim.SimSeconds, out var turn) &&
                    turn.Text == "Good to see you.")
                {
                    Assert.IsNotNull(robin);
                    Assert.Greater(robin.TotalStrideDistanceM, .7f);
                    Assert.Greater(robin.WorldPosition.z, -2.05f, "Robin must reach the inside of the doorway.");
                    Assert.Greater(robin.StepCount, 0);
                    heardReply = true;
                }
                if (heardReply && robin == null && !sim.Skeleton.Visit.Present) break;
            }
            Assert.IsTrue(sim.Skeleton.Visit.ParentGreeted, "Merlin and Robin must physically meet at the doorway.");
            Assert.IsTrue(heardReply, "Robin must answer after the greeting.");
            Assert.IsTrue(robin == null, $"Robin must walk out (position={robin?.WorldPosition}, " +
                $"clock={sim.SimSeconds:F2}, present={sim.Skeleton.Visit.Present}).");
            string episode = $"visitor:1:visit:{sim.Skeleton.Visit.ArriveTick}";
            string witness = sim.Find("son").State.Library.GetOrNull(episode) != null ? "son" : "daughter";
            Assert.IsNotNull(sim.Find(witness).State.Library.GetOrNull(episode), "At least one learner in the house must hear the visit.");
            app.PauseSimulation();
            app.SaveAll();
            app.RestoreWorld();
            yield return null;
            Assert.AreNotSame(sim, app.Simulation);
            Assert.IsTrue(app.Simulation.Skeleton.Visit.ParentGreeted);
            Assert.AreEqual("native-visitor-episode", app.Simulation.Find(witness).State.Library.GetOrNull(episode).Source);
            Assert.AreEqual(sim.Skeleton.Visit.LeaveTick, app.Simulation.Skeleton.Visit.LeaveTick);
        }

        [UnityTest]
        public IEnumerator BothLearnersArePhysicallyCarriedToTownGreenAndBack()
        {
            string checkpoint = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            _appGo = new GameObject("DreamMachineFamilyOutingTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;

            var sim = app.Simulation;
            var son = sim.Find("son");
            var daughter = sim.Find("daughter");
            float initialAge = son.Body.AgeDays;
            son.State.Library.AppendExperience("outing-baseline", "Earlier household encounter", "fixture before departure",
                .3f, sim.TickCount, "test-fixture");
            var learners = new EmbodimentDriver[2];
            foreach (var rig in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
            {
                string id = rig.GetComponent<SegmentedBody>().PersonId;
                if (id == "son") learners[0] = rig;
                if (id == "daughter") learners[1] = rig;
            }
            Assert.IsNotNull(learners[0]);
            Assert.IsNotNull(learners[1]);
            Assert.IsTrue(app.TryStartFamilyOuting());
            bool atGreen = false;
            for (int i = 0; i < 1500 && app.FamilyOutingActive; i++)
            {
                yield return new WaitForFixedUpdate();
                if (!app.FamilyAtTownGreen || atGreen) continue;
                foreach (var learner in learners)
                {
                    Assert.Less(learner.WorldPosition.z, -3.8f);
                    Assert.IsTrue(learner.IsHeldByCaregiver && learner.IsHeadSupported);
                }
                atGreen = true;
            }
            Assert.IsTrue(atGreen, $"Family never reached the green. {learners[0].WorldPosition}, {learners[1].WorldPosition}");
            Assert.IsFalse(app.FamilyOutingActive, $"Family did not finish the return. {learners[0].WorldPosition}, {learners[1].WorldPosition}");
            foreach (var learner in learners)
            {
                Assert.Greater(learner.WorldPosition.z, 0f);
                Assert.IsFalse(learner.IsHeldByCaregiver);
                Assert.IsTrue(learner.HasGroundContact);
            }
            Assert.AreSame(son, app.Simulation.Find("son"));
            Assert.AreSame(daughter, app.Simulation.Find("daughter"));
            Assert.IsFalse(sim.GetInfantState("son").Milestones.Walking);
            Assert.IsFalse(sim.GetInfantState("daughter").Milestones.Walking);
            app.PauseSimulation();
            app.SaveAll();
            Assert.IsTrue(sim.Home.ReadPhysicalBody(HouseholdBody.Ball, out var savedBall));
            Assert.Greater(son.Body.AgeDays, initialAge);
            app.RestoreWorld();
            yield return null;
            Assert.AreNotSame(sim, app.Simulation);
            var loadedSon = app.Simulation.Find("son");
            Assert.AreEqual(son.Spec.BirthSeed, loadedSon.Spec.BirthSeed);
            Assert.AreEqual(daughter.Spec.BirthSeed, app.Simulation.Find("daughter").Spec.BirthSeed);
            Assert.AreEqual(son.Body.AgeDays, loadedSon.Body.AgeDays);
            Assert.AreEqual(son.Body.Hunger, loadedSon.Body.Hunger);
            Assert.AreEqual(sim.GetInfantState("son").CaregiverTrust[0], app.Simulation.GetInfantState("son").CaregiverTrust[0]);
            Assert.IsNotNull(loadedSon.State.Library.GetOrNull("outing-baseline"));
            Assert.IsTrue(app.Simulation.Home.ReadPhysicalBody(HouseholdBody.Ball, out var loadedBall));
            Assert.AreEqual(savedBall.Position, loadedBall.Position);
        }

        [UnityTest]
        public IEnumerator BinocularViewsUseSeparateEyePosesAndRespectOcclusionCommands()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Stereo requires rendering.");
            _appGo = new GameObject("DreamMachineBinocularFixture");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            Assert.IsTrue(app.SetLearnerOcularMode("son", DreamMachine.Vision.OcularMode.Crossed));
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            app.SelectLearnerVisionView(LearnerVisionView.Fused);
            Assert.Greater(Vector3.Distance(app.EyeCamera.transform.position, app.RightEyeCamera.transform.position), .01f);
            Assert.Greater(Vector3.Angle(app.EyeCamera.transform.forward, app.RightEyeCamera.transform.forward), 25f);
            var state = app.Simulation.Find("son").State.Ocular;
            Assert.IsFalse(state.CanFuse);

            Assert.IsTrue(app.SetLearnerEyeTargets("son", 19f, -7f, 6f, 11f));
            int targetTick = app.Simulation.TickCount + 5;
            for (int i = 0; i < 120 && app.Simulation.TickCount < targetTick; i++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }
            Assert.GreaterOrEqual(app.Simulation.TickCount, targetTick, "Ocular commands need world ticks to settle.");
            Assert.AreEqual(19f, state.LeftYaw, .1f);
            Assert.AreEqual(-7f, state.LeftPitch, .1f);
            Assert.AreEqual(6f, state.RightYaw, .1f);
            Assert.AreEqual(11f, state.RightPitch, .1f);
            Assert.IsTrue(app.SetLearnerOcularMode("son", DreamMachine.Vision.OcularMode.LeftOnly));
            for (int i = 0; i < 16; i++) yield return new WaitForFixedUpdate();
            app.SelectLearnerVisionView(LearnerVisionView.RightEye);
            var closed = app.LearnerVisionImage.GetPixels32();
            foreach (var pixel in closed) Assert.AreEqual(0, pixel.a);
            app.SelectLearnerVisionView(LearnerVisionView.LeftEye);
            var open = app.LearnerVisionImage.GetPixels32();
            int valid = 0;
            foreach (var pixel in open) if (pixel.a == 255) valid++;
            Assert.Greater(valid, open.Length / 3);
        }

        [UnityTest]
        public IEnumerator NativeStereoDistinguishesNearAndFarRenderedSurfaces()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Stereo requires rendering.");
            _appGo = new GameObject("DreamMachineNativeStereoDepth");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            Assert.IsTrue(app.SetLearnerOcularMode("son", DreamMachine.Vision.OcularMode.Fixed));
            for (int i = 0; i < 24; i++) yield return new WaitForFixedUpdate();
            app.PauseSimulation();
            app.SelectLearnerVisionView(LearnerVisionView.Depth);
            var left = app.EyeCamera;
            var right = app.RightEyeCamera;
            Vector3 origin = (left.transform.position + right.transform.position) * .5f;
            Vector3 forward = left.transform.forward;
            float span = Vector3.Distance(left.transform.position, right.transform.position);
            float focal = DreamMachine.Vision.BinocularVision.Height / (2f * Mathf.Tan(left.fieldOfView * .5f * Mathf.Deg2Rad));
            left.cullingMask = right.cullingMask = 1 << 31;
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.layer = 31;
            panel.transform.SetParent(_appGo.transform);
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            try
            {
                var pixels = new Color32[64 * 64];
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                    pixels[y * 64 + x] = new Color32(
                        (byte)(125f + 100f * Mathf.Sin(.52f * x + .16f * y)),
                        (byte)(125f + 100f * Mathf.Sin(.31f * x - .47f * y)),
                        (byte)(125f + 100f * Mathf.Sin(.21f * x + .68f * y)), 255);
                texture.SetPixels32(pixels);
                texture.Apply(false);
                material.mainTexture = texture;
                material.SetFloat("_Cull", 0f);
                panel.GetComponent<Renderer>().sharedMaterial = material;
                float last = 0f;
                foreach (float disparity in new[] { 5f, 2f })
                {
                    float expected = focal * span / disparity;
                    panel.transform.SetPositionAndRotation(origin + forward * expected,
                        Quaternion.LookRotation(forward, left.transform.up));
                    panel.transform.localScale = Vector3.one * expected * 1.9f;
                    app.SelectLearnerVisionView(LearnerVisionView.Depth);
                    Assert.IsTrue(app.TryReadPreviewDepth(.5f, .5f, out float measured, out float confidence),
                        $"Missing stereo depth for the {expected:F3} m fixture.");
                    Assert.Greater(confidence, .1f);
                    Assert.AreEqual(expected, measured, expected * .28f);
                    Assert.Greater(measured, last);
                    Debug.Log($"[StereoDepth] distance {expected:F3} m, inferred {measured:F3} m from RGB");
                    last = measured;
                }
            }
            finally
            {
                Object.Destroy(material);
                Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator ShelfPlaybackProducesRetinalAndAcousticEvidenceFromLocalFiles()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Shelf image needs rendering.");
            _appGo = new GameObject("DreamMachineShelfPlaybackTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            var world = app.Simulation;
            var student = world.Find("son").State;
            student.Culture = new DreamMachine.Libraries.CulturalStudy();
            SegmentedBody rig = null;
            foreach (var candidate in Object.FindObjectsByType<SegmentedBody>(FindObjectsSortMode.None))
                if (candidate.PersonId == "son") rig = candidate;
            Assert.IsNotNull(rig);

            string folder = Path.Combine(Application.temporaryCachePath, "shelf-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string imagePath = Path.Combine(folder, "card.png"), audioPath = Path.Combine(folder, "tone.wav");
            string videoFixture = System.Environment.GetEnvironmentVariable("DREAMER_TEST_LIBRARY_VIDEO");
            try
            {
                var image = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                var red = new Color32[64];
                for (int i = 0; i < red.Length; i++) red[i] = new Color32(230, 15, 10, 255);
                image.SetPixels32(red);
                image.Apply();
                File.WriteAllBytes(imagePath, image.EncodeToPNG());
                Object.Destroy(image);
                using (var wave = new BinaryWriter(File.OpenWrite(audioPath)))
                {
                    const int rate = 16000, bytes = rate * 3 * 2;
                    wave.Write(Encoding.ASCII.GetBytes("RIFF")); wave.Write(36 + bytes);
                    wave.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); wave.Write(16);
                    wave.Write((short)1); wave.Write((short)1); wave.Write(rate); wave.Write(rate * 2);
                    wave.Write((short)2); wave.Write((short)16);
                    wave.Write(Encoding.ASCII.GetBytes("data")); wave.Write(bytes);
                    for (int i = 0; i < rate * 3; i++) wave.Write((short)(12000 * Mathf.Sin(i * 2f * Mathf.PI * 440f / rate)));
                }

                Add("color-card", imagePath, DreamMachine.Libraries.EducationalMedium.Image);
                Add("test-tone", audioPath, DreamMachine.Libraries.EducationalMedium.Audio);
                Assert.IsTrue(app.TryPlayShelfTitle("color-card"));
                for (int i = 0; i < 210 && Find("firsthand-media-vision", "color-card") == null; i++)
                {
                    PlaceForView();
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }
                var visual = Find("firsthand-media-vision", "color-card");
                Assert.IsNotNull(visual);
                var color = System.Text.RegularExpressions.Regex.Match(visual.Appendices[0].Evidence, "retinalRgb=#([0-9A-F]{6})");
                Assert.IsTrue(color.Success);
                int rgb = System.Convert.ToInt32(color.Groups[1].Value, 16);
                Assert.Greater(rgb >> 16, ((rgb >> 8) & 255) + 40, "The eye sample must contain the actual red card.");

                Assert.IsTrue(app.TryPlayShelfTitle("test-tone"));
                for (int i = 0; i < 210 && Find("firsthand-media-audio", "test-tone") == null; i++)
                {
                    PlaceForView();
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }
                Assert.IsNotNull(Find("firsthand-media-audio", "test-tone"));
                Assert.IsNull(Find("library-i-excerpt-exposure", "test-tone"));
                Assert.IsFalse(student.Infant.Milestones.Walking);
                if (!string.IsNullOrEmpty(videoFixture))
                {
                    Add("blue-clip", videoFixture, DreamMachine.Libraries.EducationalMedium.Movie, Path.GetDirectoryName(videoFixture));
                    Assert.IsTrue(app.TryPlayShelfTitle("blue-clip"));
                    for (int i = 0; i < 400 && Find("firsthand-media-vision", "blue-clip") == null; i++)
                    {
                        PlaceForView();
                        yield return new WaitForFixedUpdate();
                        yield return null;
                    }
                    var video = Find("firsthand-media-vision", "blue-clip");
                    Assert.IsNotNull(video);
                    var frame = System.Text.RegularExpressions.Regex.Match(video.Appendices[0].Evidence, "retinalRgb=#([0-9A-F]{6})");
                    Assert.IsTrue(frame.Success);
                    int videoRgb = System.Convert.ToInt32(frame.Groups[1].Value, 16);
                    Assert.Greater(videoRgb & 255, (videoRgb >> 16) + 40, "The eye sample must contain the decoded blue frame.");
                }
            }
            finally
            {
                File.Delete(imagePath);
                File.Delete(audioPath);
                Directory.Delete(folder);
            }

            void PlaceForView()
            {
                var head = rig.RigPivot("head");
                var stage = app.ShelfPresentation;
                if (stage != null) stage.SetPositionAndRotation(head.position + head.forward * .32f, head.rotation);
            }
            void Add(string id, string path, DreamMachine.Libraries.EducationalMedium medium, string root = null)
            {
                using var hash = System.Security.Cryptography.SHA256.Create();
                string digest = System.BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                Assert.IsTrue(world.Home.LibraryShelf.TryAdmitLocal(root ?? folder, id, Path.GetFileName(path), id, medium,
                    DreamMachine.Libraries.MediaClaim.FactualClaim, "", "", "Original test fixture", digest));
            }
            DreamMachine.Libraries.BeliefRecord Find(string source, string id)
            {
                foreach (var item in student.Library.Beliefs.Values)
                    if (item.Source == source && item.Appendices[0].Evidence.Contains($"catalog={id};")) return item;
                return null;
            }
        }

        [UnityTest]
        public IEnumerator DreamHypothesisSelectsAnActualBinocularGazeCommand()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Waking RGB requires rendering.");
            _appGo = new GameObject("DreamMachineWakingEyeStudy");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            var world = app.Simulation;
            world.TickCount = (int)System.Math.Round(WorldSimulation.DayLength / WorldSimulation.Dt);
            world.SimSeconds = WorldSimulation.DayLength;
            var learner = world.Find("son").State;
            learner.Library.NoteIdea(DreamMachine.Vision.WakingViewExperiment.ClaimId(1),
                "The view might change if I move my eyes.", .2f, world.TickCount - 1, "dream-hypothesis-unverified");
            for (int i = 0; i < 400 && learner.WakingViewTrial?.Active != true; i++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }
            Assert.IsTrue(learner.WakingViewTrial?.Active == true, "Arthur should choose a test after an awake RGB sample.");
            Assert.IsNotNull(learner.WakingViewTrial.Command);
            Assert.IsNull(world.Find("daughter").State.WakingViewTrial);
            Assert.IsFalse(learner.Infant.Milestones.Walking);
        }

        [UnityTest]
        public IEnumerator ABlockedLessonDoesNotRecordAManipulationAttemptOrOutcome()
        {
            _appGo = new GameObject("Blocked teaching test");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            var sim = app.Simulation;
            var lesson = sim.ActiveLessons[0];
            lesson.AutonomyCooldownSec = 0f;
            // Commission the existing lesson at its attempt phase. The cup stays at its ordinary kitchen location.
            Assert.IsTrue(lesson.BeginLesson(FamilySeats.Mother, FamilySeats.Son,
                TeachingStrategy.QuietIndependentSpace, HouseholdBody.Cup, "cup"));
            lesson.Phase = LessonPhase.LearnerAttempt;
            for (int step = 0; step < 70 && !lesson.LearnerObservedOnly; step++)
                yield return new WaitForFixedUpdate();

            Assert.IsTrue(lesson.LearnerObservedOnly, "The real reach guard prevented practice.");
            Assert.IsFalse(lesson.AttemptStarted);
            Assert.IsFalse(lesson.OutcomeObserved);
            Assert.IsNull(sim.Find("son").State.Library.GetOrNull("learn:attempt:Cup"));
        }

        [UnityTest]
        public IEnumerator FirstPersonRgbKeyframesFeedSeparateLearnerDreams()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("RGB capture requires a graphics device.");
            _appGo = new GameObject("DreamMachineCameraDreamTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            var sim = app.Simulation;
            for (int n = 0; n < 320 && sim.TickCount < 82; n++)
                yield return new WaitForFixedUpdate();
            sim.ConsolidateNightLearning();
            foreach (string id in new[] { "son", "daughter" })
            {
                var learner = sim.Find(id);
                Assert.IsNotNull(learner.State.CameraModel, id);
                // Inquiry can refresh its visual model sooner. Dream inputs still have the original keyframe cadence.
                int lastKeyframe = -1;
                foreach (var observation in learner.State.Observations)
                    if (observation?.Source == DreamMachine.Vision.DreamRecombinator.CameraSource)
                        lastKeyframe = System.Math.Max(lastKeyframe, observation.Trial);
                Assert.Greater(lastKeyframe, 0, id);
                Assert.AreEqual(id == "son" ? 20 : 0, lastKeyframe % 40, id);
                Assert.GreaterOrEqual(learner.State.CameraModel.LastObservedTick, lastKeyframe, id);
                var dream = learner.State.Library.GetOrNull("dream:camera:day1");
                Assert.IsNotNull(dream, id);
                Assert.AreEqual("dream-rgb-reconstruction", dream.Source);
                StringAssert.IsMatch(@"(?:^|;)camera:[0-3]:[0-2]=#[0-9A-F]{6}@\d+", dream.Appendices[0].Evidence,
                    "Dream evidence must include a sampled image patch. A gaze shift can move any one patch outside both eyes.");
            }
            Assert.AreNotSame(sim.Find("son").State.CameraModel, sim.Find("daughter").State.CameraModel);
        }

        [UnityTest]
        public IEnumerator NativeImpactInquiryUsesPriorSightingsWithoutTreatingOcclusionAsAMiss()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.IsTrue(world.EnableHouseholdLife());

            var first = new ActivePerceptionSetup(-23f, .90f, 8f, ImpactMaterial.Wood, memory: ImpactMemory.Integrated);
            var otherSide = new ActivePerceptionSetup(23f, .90f, -8f, ImpactMaterial.Wood, memory: ImpactMemory.Integrated);
            using (var trial = new NativeActivePerception(world, 2, first))
            {
                Run(trial);
                Assert.AreEqual(ImpactConfirmation.Seen, trial.Outcome);
            }
            using (var trial = new NativeActivePerception(world, 2, otherSide))
            {
                Run(trial);
                Assert.AreEqual(ImpactConfirmation.Seen, trial.Outcome);
            }

            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var obscured = new ActivePerceptionSetup(-23f, .90f, 8f, ImpactMaterial.Wood,
                exposure: ImpactExposure.OpaqueScreen, memory: ImpactMemory.Integrated);
            using (var trial = new NativeActivePerception(world, 2, obscured))
            {
                Run(trial);
                Assert.IsNotNull(trial.Plan);
                Assert.AreEqual(ImpactConfirmation.Unavailable, trial.Outcome);
            }

            var history = world.Find("son").State.Library;
            var memory = history.GetOrNull("inquiry:impact-dull:look:inquiry-firsthand-outcome");
            Assert.AreEqual(2, memory.Appendices.Count);
            StringAssert.Contains(memory.Id, history.GetOrNull("active:h14:plan:3").Appendices[0].Evidence);
            StringAssert.Contains("forecast 0.75", history.GetOrNull("active:h14:plan:3").Appendices[0].Evidence);
            yield return null;

            static void Run(NativeActivePerception trial)
            {
                for (int i = 0; i < 85 && !trial.Complete; i++) trial.Step();
                Assert.IsTrue(trial.Complete);
                Assert.IsTrue(trial.Impact.HasValue);
            }
        }

        [UnityTest]
        public IEnumerator NativeReflectiveLookUsesThreeLibrariesAndKeepsUnavailableEvidenceOut()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.IsTrue(world.EnableHouseholdLife());
            float first = Trial(world, ReflectiveAccess.All, ImpactExposure.Natural, out var outcome);
            Assert.AreEqual(ImpactConfirmation.Seen, outcome);
            byte[] saved = world.CaptureCheckpoint();
            float learned = Trial(WorldSimulation.RestoreCheckpoint(saved), ReflectiveAccess.All, ImpactExposure.Natural, out _);
            float masked = Trial(WorldSimulation.RestoreCheckpoint(saved), ReflectiveAccess.All & ~ReflectiveAccess.Autobiography,
                ImpactExposure.Natural, out _);
            Assert.That(learned, Is.LessThan(masked));
            float noPrior = Trial(WorldSimulation.RestoreCheckpoint(saved), ReflectiveAccess.Generation, ImpactExposure.Natural, out _);
            float noAlternatives = Trial(WorldSimulation.RestoreCheckpoint(saved), 0, ImpactExposure.Natural, out _);
            Assert.Less(noPrior, noAlternatives);
            Assert.Greater(first, noPrior);
            Trial(world, ReflectiveAccess.All, ImpactExposure.OpaqueScreen, out var obscured);
            Assert.AreEqual(ImpactConfirmation.Unavailable, obscured);
            var journal = world.Find("son").State.Library;
            Assert.AreEqual(1, journal.GetOrNull("phase4:effects:auditory-search").Appendices.Count);
            Assert.AreEqual(2, journal.GetOrNull("phase4:decisions:auditory-search").Appendices.Count);
            Assert.IsNull(world.Find("daughter").State.Library.GetOrNull("phase4:effects:auditory-search"));
            Debug.Log(System.FormattableString.Invariant(
                $"[Reflective look] initial {first:F4}; recall {learned:F4}; masked {masked:F4}; no prior {noPrior:F4}; no generation {noAlternatives:F4}."));
            yield return null;

            static float Trial(WorldSimulation sim, ReflectiveAccess access, ImpactExposure exposure, out ImpactConfirmation outcome)
            {
                var setup = new ActivePerceptionSetup(-23f, .90f, 8f, ImpactMaterial.Wood, exposure: exposure,
                    memory: ImpactMemory.Reflective, inquiryAccess: access);
                using var trial = new NativeActivePerception(sim, 2, setup);
                for (int step = 0; step < 85 && !trial.Complete; step++) trial.Step();
                Assert.IsTrue(trial.Complete);
                Assert.IsTrue(trial.Impact.HasValue);
                Assert.IsNotNull(trial.Plan);
                outcome = trial.Outcome;
                return trial.Plan.SearchHalfWidth;
            }
        }

        [UnityTest]
        public IEnumerator SearchLidsStayOnTheirNativeHingesUnderLoad()
        {
            _appGo = new GameObject("Search lid containment");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            var lids = new ConfigurableJoint[HouseholdLife.SearchBoxCount];
            var closed = new Quaternion[lids.Length];
            for (int box = 0; box < lids.Length; box++)
            {
                string name = HouseholdLife.ItemName(HouseholdLife.FirstSearchBox + box) + " lid";
                lids[box] = GameObject.Find(name).GetComponent<ConfigurableJoint>();
                closed[box] = lids[box].transform.rotation;
                var lid = lids[box].GetComponent<Rigidbody>();
                lid.AddForce(new Vector3(.035f, .025f, -.015f), ForceMode.Impulse);
                lid.AddTorque(Vector3.left * .009f, ForceMode.Impulse);
            }
            var greatestDrift = new float[lids.Length];
            var greatestRotation = new float[lids.Length];
            for (int step = 0; step < 100; step++)
            {
                yield return new WaitForFixedUpdate();
                for (int box = 0; box < lids.Length; box++)
                {
                    var hinge = lids[box];
                    Assert.IsNotNull(hinge.connectedBody);
                    Vector3 connected = hinge.connectedBody.transform.TransformPoint(hinge.connectedAnchor);
                    Vector3 moving = hinge.transform.TransformPoint(hinge.anchor);
                    greatestDrift[box] = Mathf.Max(greatestDrift[box], Vector3.Distance(connected, moving));
                    greatestRotation[box] = Mathf.Max(greatestRotation[box], Quaternion.Angle(closed[box], hinge.transform.rotation));
                    Assert.Greater(moving.y, 0f);
                }
            }
            for (int box = 0; box < lids.Length; box++)
            {
                Assert.Less(greatestDrift[box], .045f, "The loaded hinge should remain attached to its crate.");
                Assert.Greater(greatestRotation[box], 1f, "The lid should still move under applied torque.");
            }
            Debug.Log("[Search lid] maximum anchor drift in meters " + string.Join(" / ", greatestDrift) +
                ". Maximum rotation in degrees " + string.Join(" / ", greatestRotation));
        }

        [UnityTest]
        public IEnumerator PassiveHouseholdWalkerMovesUnderLoadAndKeepsItsPoseOnReload()
        {
            string path = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            using var saveFiles = new SaveFileBackup(path, path + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            _appGo = new GameObject("DreamMachineWalkerHousehold");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            Assert.IsTrue(app.DeployHouseholdPushWalker());
            var walker = GameObject.Find("Push walker").GetComponent<Rigidbody>();
            var wheels = walker.GetComponentsInChildren<HingeJoint>();
            Assert.AreEqual(4, wheels.Length);
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            Assert.That(wheels, Has.All.Matches<HingeJoint>(wheel => wheel.connectedBody == walker && !wheel.useMotor));
            float initialWheelY = wheels[0].transform.position.y;
            Assert.That(initialWheelY, Is.InRange(.05f, .11f), "The wheel must settle near floor support.");
            Vector3 before = walker.position;
            // A measured fixture load qualifies the passive hardware independently of learner readiness.
            const float pushN = 10f;
            for (int i = 0; i < 26; i++)
            {
                walker.AddForce(Vector3.back * pushN, ForceMode.Force);
                yield return new WaitForFixedUpdate();
            }
            Vector3 displaced = walker.position;
            Assert.Greater(before.z - displaced.z, .025f);
            app.PauseSimulation();
            app.SaveAll();
            app.RestoreWorld();
            yield return null;
            Assert.Less(Vector3.Distance(displaced, walker.position), .02f);
            Assert.IsFalse(app.Simulation.GetInfantState("son").Milestones.Walking);
            Assert.IsFalse(app.Simulation.GetInfantState("daughter").Milestones.Walking);
            if (Camera.main != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                app.SetDemoCamera(walker.position + Vector3.up * .23f, 145f, 21f, 2.2f);
                yield return null;
                var folder = Path.Combine(Application.dataPath, "..", "Logs", "footage");
                Directory.CreateDirectory(folder);
                CaptureCameraPng(Camera.main, Path.Combine(folder, "priority-push-walker.png"), 960, 540);
            }
        }

        [UnityTest]
        public IEnumerator CoordinatedHouseholdMeasuresThroughputAndPausesPhysicsWithCognition()
        {
            _appGo = new GameObject("DreamMachineCoordinatedClock");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            app.ConfigureNativeClock(true, lowRendering: true);
            var sim = app.Simulation;
            var trace = new StringBuilder("requested,world_scale,physics_scale,completed_steps,world_ticks,wall_seconds\n");
            float baseline = 0f, tenfoldRequest = 0f;
            string logs = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(logs);
            try
            {
                foreach (float requested in new[] { 1f, 2f, 5f, 10f, 25f, 50f })
                {
                    app.SetSimulationSpeed(requested);
                    int tick = sim.TickCount;
                    long step = app.CompletedNativePhysicsSteps;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    do { yield return null; } while (timer.Elapsed.TotalSeconds < .65 && sim.TickCount - tick < 120);
                    double wall = timer.Elapsed.TotalSeconds;
                    long steps = app.CompletedNativePhysicsSteps - step;
                    int ticks = sim.TickCount - tick;
                    float achieved = (float)(ticks * WorldSimulation.Dt / wall);
                    if (requested == 1f) baseline = achieved;
                    if (requested == 10f) tenfoldRequest = achieved;
                    trace.AppendLine(System.FormattableString.Invariant(
                        $"{requested},{achieved:F3},{steps * Time.fixedDeltaTime / wall:F3},{steps},{ticks},{wall:F3}"));
                    Assert.Greater(steps, 0L);
                    Assert.AreEqual(steps * Time.fixedDeltaTime, ticks * WorldSimulation.Dt, WorldSimulation.Dt);
                    Assert.AreEqual(SimulationMode.Script, Physics.simulationMode);
                }
                Assert.Greater(tenfoldRequest, baseline * 1.5f, "Native 10x must achieve materially more than 1x.");
                app.StartNewLife();
                sim = app.Simulation;
                app.SetSimulationSpeed(10f);
                int sustainedTick = sim.TickCount;
                long sustainedStep = app.CompletedNativePhysicsSteps;
                var sustainedTimer = System.Diagnostics.Stopwatch.StartNew();
                bool extendedNativeRun = System.Environment.GetEnvironmentVariable("DREAMER_TEST_NATIVE_LONG") == "1";
                double duration = extendedNativeRun ? 10.0 : 3.0;
                while (sustainedTimer.Elapsed.TotalSeconds < duration) yield return null;
                double sustainedWall = sustainedTimer.Elapsed.TotalSeconds;
                int sustainedTicks = sim.TickCount - sustainedTick;
                long sustainedSteps = app.CompletedNativePhysicsSteps - sustainedStep;
                float sustainedScale = (float)(sustainedTicks * WorldSimulation.Dt / sustainedWall);
                File.WriteAllText(Path.Combine(logs, "priority-native-sustained.csv"),
                    "requested,world_scale,physics_scale,completed_steps,world_ticks,wall_seconds\n" +
                    System.FormattableString.Invariant($"10,{sustainedScale:F3},{sustainedSteps * Time.fixedDeltaTime / sustainedWall:F3},{sustainedSteps},{sustainedTicks},{sustainedWall:F3}\n"));
                Assert.Greater(sustainedScale, baseline * 1.5f);
                Assert.AreEqual(sustainedSteps * Time.fixedDeltaTime, sustainedTicks * WorldSimulation.Dt, WorldSimulation.Dt);
                app.PauseSimulation();
                long pausedStep = app.CompletedNativePhysicsSteps;
                int pausedTick = sim.TickCount;
                yield return null;
                yield return null;
                Assert.AreEqual(pausedTick, sim.TickCount);
                Assert.AreEqual(pausedStep, app.CompletedNativePhysicsSteps);
                ClickRuntimeButton("Step");
                yield return null;
                yield return null;
                Assert.AreEqual(pausedTick + 1, sim.TickCount);
                long firstStep = app.CompletedNativePhysicsSteps;
                Assert.That(firstStep - pausedStep, Is.InRange(1L, 3L),
                    "A partial physics interval can already exist when pause is requested.");
                ClickRuntimeButton("Step");
                yield return null;
                yield return null;
                Assert.AreEqual(pausedTick + 2, sim.TickCount);
                Assert.That(app.CompletedNativePhysicsSteps - firstStep, Is.InRange(2L, 3L));
                Assert.IsTrue(app.Paused);

                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    app.ConfigureNativeClock(true);
                    var camera = Camera.main;
                    if (camera != null)
                    {
                        var frame = new RenderTexture(960, 540, 24);
                        var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
                        var prior = RenderTexture.active;
                        var target = camera.targetTexture;
                        try
                        {
                            camera.targetTexture = frame;
                            camera.Render();
                            RenderTexture.active = frame;
                            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                            File.WriteAllBytes(Path.Combine(logs, "priority-native-household.png"), image.EncodeToPNG());
                        }
                        finally
                        {
                            camera.targetTexture = target;
                            RenderTexture.active = prior;
                            Object.Destroy(frame);
                            Object.Destroy(image);
                        }
                    }
                }
            }
            finally
            {
                File.WriteAllText(Path.Combine(logs, "priority-native-throughput.csv"), trace.ToString());
                app.ConfigureNativeClock(false);
            }
        }

        [UnityTest]
        public IEnumerator ScriptedNativeRatesPreserveContactAndHouseholdTicks()
        {
            _appGo = new GameObject("Native rate equivalence");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.transform.SetParent(_appGo.transform);
            platform.transform.position = new Vector3(2.8f, .8f, -1.35f);
            platform.transform.localScale = new Vector3(.6f, .12f, .6f);
            Vector3 release = platform.transform.position + Vector3.up * .72f;
            var trace = new StringBuilder("requested,achieved,physics_steps,ticks,first_contact_tick,first_contact_y,arthur_motion,alice_motion,arthur_hunger,alice_hunger\n");
            const int targetTick = 36;
            int referenceContact = 0;
            float referenceHeight = 0f;
            string logs = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(logs);
            app.ConfigureNativeClock(true, lowRendering: true);
            try
            {
                foreach (float rate in new[] { 1f, 2f, 5f, 10f, 25f, 50f })
                {
                    app.StartNewLife();
                    app.SetSimulationSpeed(rate);
                    app.ResumeSimulation();
                    var world = app.Simulation;
                    var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
                    var contact = ball.GetComponent<HouseholdPropContact>();
                    var learners = _appGo.GetComponentsInChildren<EmbodimentDriver>();
                    var arthur = System.Array.Find(learners, driver => driver.name.Contains("Arthur"));
                    var alice = System.Array.Find(learners, driver => driver.name.Contains("Alice"));
                    ball.position = release;
                    ball.linearVelocity = Vector3.zero;
                    ball.angularVelocity = Vector3.zero;
                    ball.WakeUp();
                    Physics.SyncTransforms();
                    int initialContacts = contact.SupportContacts, firstContact = 0;
                    long firstStep = app.CompletedNativePhysicsSteps;
                    float firstHeight = 0f;
                    float arthurBefore = arthur.CumulativeJointMotionRad, aliceBefore = alice.CumulativeJointMotionRad;
                    void ObserveTick()
                    {
                        if (firstContact == 0 && contact.SupportContacts > initialContacts)
                        {
                            firstContact = world.TickCount;
                            firstHeight = ball.position.y;
                        }
                        if (world.TickCount == targetTick) app.PauseSimulation();
                    }

                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    app.NativeTickCompleted += ObserveTick;
                    try
                    {
                        while (!app.Paused && clock.Elapsed.TotalSeconds < 8) yield return null;
                    }
                    finally { app.NativeTickCompleted -= ObserveTick; }

                    long steps = app.CompletedNativePhysicsSteps - firstStep;
                    float arthurMotion = arthur.CumulativeJointMotionRad - arthurBefore;
                    float aliceMotion = alice.CumulativeJointMotionRad - aliceBefore;
                    trace.AppendLine(System.FormattableString.Invariant(
                        $"{rate},{world.SimSeconds / clock.Elapsed.TotalSeconds:F3},{steps},{world.TickCount},{firstContact},{firstHeight:F4},{arthurMotion:F4},{aliceMotion:F4},{world.Find("son").Body.Hunger:F5},{world.Find("daughter").Body.Hunger:F5}"));
                    Assert.AreEqual(targetTick, world.TickCount);
                    Assert.AreEqual(targetTick * WorldSimulation.Dt, steps * Time.fixedDeltaTime, .0001f);
                    Assert.Greater(firstContact, 0);
                    Assert.Greater(arthurMotion, 0f);
                    Assert.Greater(aliceMotion, 0f);
                    if (referenceContact == 0)
                    {
                        referenceContact = firstContact;
                        referenceHeight = firstHeight;
                    }
                    Assert.AreEqual(referenceContact, firstContact, $"First support changed at requested {rate}x.");
                    Assert.AreEqual(referenceHeight, firstHeight, .002f);
                }
            }
            finally
            {
                app.ConfigureNativeClock(false);
                File.WriteAllText(Path.Combine(logs, "phase3-native-equivalence.csv"), trace.ToString());
            }
        }

        [UnityTest]
        public IEnumerator NativeHouseholdLimitsClockToObservedPhysicsUnderHighRequests()
        {
            _appGo = new GameObject("DreamMachineNativeClockTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            var sim = app.Simulation;

            foreach (float scale in new[] { 1f, 2f, 5f, 10f, 25f, 50f, 1000f })
            {
                app.SetSimulationSpeed(scale, coordinatedNative: false);
                int start = sim.TickCount;
                double fixedStart = Time.fixedTimeAsDouble;
                for (int n = 0; n < 28; n++) yield return new WaitForFixedUpdate();
                float elapsed = (float)(Time.fixedTimeAsDouble - fixedStart);
                float lived = (sim.TickCount - start) * WorldSimulation.Dt;
                Assert.Greater(lived, 0f, $"No world progress at {scale}x.");
                Assert.LessOrEqual(lived, elapsed + WorldSimulation.Dt, $"Clock outran native physics at {scale}x.");
            }
        }

        [UnityTest]
        public IEnumerator BallFallsAndContactsTheSameSurfaceAcrossClockRequests()
        {
            _appGo = new GameObject("DreamMachineClockContactTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.transform.SetParent(_appGo.transform);
            platform.transform.position = new Vector3(2.8f, .8f, -1.35f);
            platform.transform.localScale = new Vector3(.6f, .12f, .6f);
            Physics.SyncTransforms();
            int referenceSteps = -1;
            float referenceHeight = 0f;
            foreach (float rate in new[] { .1f, 1f, 2f, 5f, 10f, 25f, 50f, 100f, 1000f })
            {
                app.StartNewLife();
                app.SetSimulationSpeed(rate, coordinatedNative: false);
                for (int n = 0; n < 8; n++) yield return new WaitForFixedUpdate();
                Rigidbody ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
                var observer = ball.GetComponent<HouseholdPropContact>();
                Assert.IsFalse(ball.isKinematic);
                Vector3 release = platform.transform.position + .72f * Vector3.up;
                // The test fixes each trial's release state. PhysX determines every subsequent position.
                ball.position = release;
                ball.linearVelocity = Vector3.zero;
                ball.angularVelocity = Vector3.zero;
                ball.WakeUp();
                int priorContacts = observer.SupportContacts;
                int contactStep = 0;
                for (int n = 1; n <= 35; n++)
                {
                    yield return new WaitForFixedUpdate();
                    if (observer.SupportContacts <= priorContacts) continue;
                    contactStep = n;
                    break;
                }
                Assert.Greater(contactStep, 0, $"Expected a measured ball contact at {rate}x.");
                float contactHeight = ball.position.y;
                Assert.Less(contactHeight, release.y - .25f);
                Assert.Greater(contactHeight, platform.transform.position.y + .06f);
                if (referenceSteps < 0)
                {
                    referenceSteps = contactStep;
                    referenceHeight = contactHeight;
                }
                else
                {
                    Assert.AreEqual(referenceSteps, contactStep);
                    Assert.AreEqual(referenceHeight, contactHeight, .002f);
                }
                Debug.Log($"[ClockContact] {rate}x requested: first native contact after {contactStep} fixed steps at {contactHeight:F4}m");
            }
        }

        [UnityTest]
        public IEnumerator MotionAuditTracksTheEmbodiedVisitorAfterArrival()
        {
            _appGo = new GameObject("DreamMachineVisitorMotionTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            var sim = app.Simulation;
            sim.Find("son").Body.AgeDays = TownContract.AttachmentAgeDays;
            sim.Find("daughter").Body.AgeDays = TownContract.AttachmentAgeDays;
            MentorEmbodiment visitor = null;
            for (int n = 0; visitor == null && n < 400; n++)
            {
                yield return new WaitForFixedUpdate();
                foreach (var mentor in Object.FindObjectsByType<MentorEmbodiment>(FindObjectsSortMode.None))
                    if (mentor.GetComponent<SegmentedBody>().PersonId == "neighbor-1") visitor = mentor;
            }
            Assert.IsNotNull(visitor);
            yield return null;
            yield return null;
            for (int i = 0; i < app.NativeMotionEventCount; i++)
            {
                var entry = app.ReadNativeMotionEvent(i);
                Assert.IsFalse(entry.Subject == "neighbor-1" && (entry.Change & NativeMotionChange.Position) != 0,
                    "Initial arrival must establish a fresh motion baseline.");
            }
            int start = app.NativeMotionEventCount;
            visitor.ResetState(visitor.WorldPosition + Vector3.right * 1.4f, visitor.YawDegrees);
            yield return null;
            yield return null;
            bool found = false;
            for (int i = start; i < app.NativeMotionEventCount; i++)
            {
                var entry = app.ReadNativeMotionEvent(i);
                found |= entry.Subject == "neighbor-1" && entry.Context == "visitor-controller" &&
                    (entry.Change & NativeMotionChange.Position) != 0 &&
                    System.Numerics.Vector3.Distance(entry.After.Position, entry.Before.Position) > 1f;
            }
            Assert.IsTrue(found, "The injected discontinuity must appear in the visitor trace.");
        }

        [UnityTest]
        public IEnumerator ResearchMotionAuditIncludesLearnerLimbSupportContext()
        {
            _appGo = new GameObject("DreamMachineLimbMotionTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            app.StartNewLife();
            ClickRuntimeButton("Living / research");
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            SegmentedBody learner = null;
            foreach (var body in Object.FindObjectsByType<SegmentedBody>(FindObjectsSortMode.None))
                if (body.PersonId == "son") learner = body;
            Assert.IsNotNull(learner);
            var limb = learner.RigPivot("leftFoot").GetComponent<Rigidbody>();
            Assert.IsNotNull(limb);
            float timeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                yield return null;
                int start = app.NativeMotionEventCount;
                Vector3 position = limb.position;
                limb.position = position + Vector3.up * .55f;
                yield return null;
                bool detected = false;
                for (int i = start; i < app.NativeMotionEventCount; i++)
                {
                    var entry = app.ReadNativeMotionEvent(i);
                    detected |= entry.Subject == "son/leftFoot" && entry.Context == "learner-foot-reaction" &&
                        (entry.Change & NativeMotionChange.Position) != 0 && float.IsFinite(entry.SupportN);
                }
                limb.position = position;
                Assert.IsTrue(detected, "The observer must associate the measured foot discontinuity and support context.");
            }
            finally { Time.timeScale = timeScale; }
        }

        [UnityTest]
        public IEnumerator MotionAuditMeasuresAnInjectedPropDiscontinuity()
        {
            _appGo = new GameObject("DreamMachineMotionAuditTest");
            var app = _appGo.AddComponent<DreamMachineApp>();
            yield return null;
            ClickRuntimeButton("Reset layout");
            ClickRuntimeButton("New Life");
            yield return null;
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();

            var ball = GameObject.Find("Ball").GetComponent<Rigidbody>();
            int first = app.NativeMotionEventCount;
            ball.position += Vector3.right * 1.4f; // Explicit injection to test the observer.
            yield return null;
            yield return null;
            bool detected = false;
            for (int i = first; i < app.NativeMotionEventCount; i++)
            {
                var change = app.ReadNativeMotionEvent(i);
                if (change.Subject != "Ball" || (change.Change & NativeMotionChange.Position) == 0) continue;
                detected |= System.Numerics.Vector3.Distance(change.Before.Position, change.After.Position) > 1.2f;
            }
            Assert.IsTrue(detected);
        }

        static void ClickRuntimeButton(string name)
        {
            foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (button.name != name || !button.IsInteractable()) continue;
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                Assert.IsTrue(ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler));
                return;
            }
            Assert.Fail("Missing runtime button " + name);
        }

        sealed class SaveFileBackup : System.IDisposable
        {
            readonly string[] _paths;
            readonly byte[][] _contents;

            public SaveFileBackup(params string[] paths)
            {
                _paths = paths;
                _contents = new byte[paths.Length][];
                for (int i = 0; i < paths.Length; i++)
                    if (File.Exists(paths[i])) _contents[i] = File.ReadAllBytes(paths[i]);
            }

            public void Dispose()
            {
                for (int i = 0; i < _paths.Length; i++)
                {
                    if (_contents[i] == null) File.Delete(_paths[i]);
                    else File.WriteAllBytes(_paths[i], _contents[i]);
                }
            }
        }

        static void CaptureCameraPng(Camera cam, string path, int width, int height, bool showControls = false)
        {
            var rt = new RenderTexture(width, height, 24);
            var prev = cam.targetTexture;
            var overlays = new System.Collections.Generic.List<(Canvas Canvas, float PlaneDistance)>();
            cam.targetTexture = rt;
            try
            {
                if (showControls)
                {
                    foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    {
                        if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                        overlays.Add((canvas, canvas.planeDistance));
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = cam;
                        canvas.planeDistance = cam.nearClipPlane + .25f;
                    }
                    Canvas.ForceUpdateCanvases();
                }
                cam.Render();
                SaveRenderTextureAndMeasureVariance(rt, path);
            }
            finally
            {
                foreach (var (canvas, distance) in overlays)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                    canvas.planeDistance = distance;
                }
                cam.targetTexture = prev;
                rt.Release();
                Object.Destroy(rt);
            }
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

        [UnityTest]
        public IEnumerator FirstPersonObservatoryShowsBothRealRetinasWithoutAdvancingTheWorld()
        {
            string root = Application.persistentDataPath;
            string worldPath = Path.Combine(root, "world.checkpoint");
            string outing = Path.Combine(root, "outing_world_state.json");
            using var files = new SaveFileBackup(worldPath, worldPath + ".previous", outing, outing + ".bak",
                Path.Combine(root, "growth_days.csv"));
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("Native sensory observatory fixture");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            for (int step = 0; step < 150 && app.Simulation.TickCount < 46; step++)
                yield return new WaitForFixedUpdate();
            Assert.GreaterOrEqual(app.Simulation.TickCount, 40);
            app.PauseSimulation();
            var panel = Object.FindAnyObjectByType<ResearchHubPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel);
            panel.SetVisible(true);
            var world = app.Simulation;
            byte[] before = world.CaptureCheckpoint();
            ClickRuntimeButton("First person");
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-e"));
            Directory.CreateDirectory(output);
            bool sawArthur = false, sawAlice = false;
            for (int view = 0; view < 2; view++)
            {
                ClickRuntimeButton("Next person");
                string title = "";
                foreach (var label in panel.GetComponentsInChildren<Text>())
                    if (label.name == "Title") { title = label.text; break; }
                string who;
                if (title.EndsWith("Arthur", System.StringComparison.Ordinal)) { sawArthur = true; who = "arthur"; }
                else if (title.EndsWith("Alice", System.StringComparison.Ordinal)) { sawAlice = true; who = "alice"; }
                else { Assert.Fail(title); yield break; }
                Texture2D retina = null;
                foreach (var display in panel.GetComponentsInChildren<RawImage>())
                    if (display.name == "Display") { retina = display.texture as Texture2D; break; }
                Assert.IsNotNull(retina, title);
                Assert.AreEqual(48, retina.width);
                Assert.AreEqual(36, retina.height);
                File.WriteAllBytes(Path.Combine(output, who + "-retinal-sample.png"), retina.EncodeToPNG());
            }
            Assert.IsTrue(sawArthur && sawAlice);
            CollectionAssert.AreEqual(before, world.CaptureCheckpoint());
        }

        [UnityTest]
        public IEnumerator ResolvedNeedReleasesBothSidesOfTheNativeCareAssignment()
        {
            string save = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            string outing = Path.Combine(Application.persistentDataPath, "outing_world_state.json");
            using var files = new SaveFileBackup(save, save + ".previous", outing, outing + ".bak",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"));
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("Care ownership fixture");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            app.SetHouseholdInquiryTracing(true);
            Assert.IsTrue(app.TriggerInfantNeedForDemo("son", InfantNeedKind.Lonely, .60f));
            var child = app.Simulation.Find("son");
            var infant = app.Simulation.GetInfantState("son");
            for (int step = 0; step < 32 && infant.CarePhase != CaregivingPhase.Approaching; step++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual(CaregivingPhase.Approaching, infant.CarePhase);
            Assert.IsFalse(infant.BeingHeld);
            infant.PrimaryNeed = InfantNeedKind.None;
            infant.CryIntensity = infant.Agitation = infant.Discomfort = infant.Loneliness = 0f;
            child.Body.Hunger = .15f;
            child.Body.Energy = .85f;
            for (int step = 0; step < 32 && infant.CarePhase == CaregivingPhase.Approaching; step++)
                yield return new WaitForFixedUpdate();
            StringAssert.Contains("need cleared before pickup", app.HouseholdInquiryTraceCsv());
            Assert.IsFalse(infant.BeingHeld);
            Assert.AreNotEqual(CaregivingPhase.PickingUp, infant.CarePhase);
            app.SetHouseholdInquiryTracing(false);
        }

        [UnityTest]
        public IEnumerator OrdinaryHouseholdLeavesTownAndReturnsWithAMemory()
        {
            string checkpoint = Path.Combine(Application.persistentDataPath, "world.checkpoint");
            string outing = Path.Combine(Application.persistentDataPath, "outing_world_state.json");
            using var saveFiles = new SaveFileBackup(checkpoint, checkpoint + ".previous",
                Path.Combine(Application.persistentDataPath, "growth_days.csv"), outing, outing + ".bak");
            yield return null;
            var app = Object.FindAnyObjectByType<DreamMachineApp>();
            _appGo = app != null ? app.gameObject : new GameObject("DreamMachineOrdinaryOuting");
            if (app == null)
            {
                app = _appGo.AddComponent<DreamMachineApp>();
                yield return null;
            }
            app.StartNewLife();
            yield return null;
            app.SetSimulationSpeed(5f);
            app.ResumeSimulation();

            bool left = false, town = false, returned = false;
            float minLearnerZ = 99f;
            var sim = app.Simulation;
            for (int i = 0; i < 2500 && !returned; i++)
            {
                yield return null;
                sim = app.Simulation;
                if (sim == null) break;
                string place = sim.Skeleton.Travel.Place;
                if (place != "home") left = true;
                if (place == "store" || place == "playground") town = true;
                if (left && town && place == "home" && sim.Skeleton.Outing.CompletedOutings > 0)
                    returned = true;
                foreach (var rig in Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None))
                {
                    string id = rig.GetComponent<SegmentedBody>()?.PersonId;
                    if (id == "son" || id == "daughter")
                        minLearnerZ = Mathf.Min(minLearnerZ, rig.WorldPosition.z);
                }
            }

            var director = sim.Skeleton.Outing;
            var travel = sim.Skeleton.Travel;
            string trace = System.FormattableString.Invariant(
                $"tick={sim.TickCount} seconds={sim.SimSeconds:F2} phase={director.Phase} place={travel.Place} floor-pending={director.NativeFloorPlayPending} hold={travel.HeldSeconds:F2} reason={director.Reason}");
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "milestone-eight-d"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "ordinary-outing-result.txt"),
                $"{trace}\nleft={left}, town={town}, returned={returned}, minimum learner z={minLearnerZ}\n" +
                string.Join("\n", director.Log));
            Assert.IsTrue(left, "The family never left home. " + trace);
            Assert.IsTrue(town, "The family never reached the store or playground. " + trace);
            Assert.IsTrue(returned, "The family did not return home with a completed outing. " + trace);
            Assert.IsNotNull(sim.Find("son").State.Library.GetOrNull("outing:return:day0"),
                "The return was not written into Library III.");
            Assert.Less(minLearnerZ, -3f, "Learners were not carried out the south door. minZ=" + minLearnerZ);
        }
    }
}
