using System;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        public bool HasExistingSave()
        {
            if (File.Exists(WorldPath())) return true;
            if (_pop == null) return false;
            for (int i = 0; i < _pop.People.Count; i++)
                if (File.Exists(AgentPath(_pop.People[i].Id))) return true;
            return false;
        }

        WorldSimulation CreateFreshNewLifeSimulation(int worldSeed = 7)
        {
            TextAsset familyFile = Resources.Load<TextAsset>("family");
            PopulationConfig freshPop = familyFile != null
                ? PopulationConfig.FromJson(familyFile.text)
                : PopulationConfig.CreateDefault();
            WorldSimulation sim = WorldSimulation.Create(freshPop, _preset, worldSeed, restore: null);
            if (!LegacyHouseholdPresentation) sim.EnableHouseholdLife();
            if (sim.Skeleton != null) sim.Skeleton.Outing.ReciprocalVisitEnabled = true;
            if (!Application.isBatchMode &&
                !UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("InitTestScene", StringComparison.Ordinal))
            {
                sim.ConfigureDayNightPacing(DayNightPacingConfig.StandardFiveMinuteNight());
            }
            return sim;
        }

        /// <summary>
        /// Explicitly starts a brand-new life at Day 1, tick 0 with newborn Arthur & Alice and empty personal memories.
        /// Never loads or overwrites pre-existing saves on disk.
        /// </summary>
        public void StartNewLife() => StartNewLife(7);

        public void StartNewLife(int worldSeed)
        {
            if (_remote != null && _remote.Active) return;
            ClearPracticeNative();
            _adaptiveTownLeaf?.Restore(null);
            _parkLeaf?.Restore(null);
            if (_mentorSpeech != null) _mentorSpeech.StopAndClear();
            _sim = CreateFreshNewLifeSimulation(worldSeed);
            _pop = _sim.Population;
            _preset = _sim.Preset;
            _day = 0;
            _night = false;
            _clock = 0f;
            _encounters = 0;
            _ruleAnnounced = false;
            _startedNewLife = true;
            _preservedPreviousSave = false;
            _awaitingLifeChoice = false;
            _archiveHouseholdBaseline = false;
            for (int i = 0; i < _nextPhysicalFeedbackTick.Length; i++) _nextPhysicalFeedbackTick[i] = 0;
            for (int i = 0; i < _utteranceEnd.Length; i++)
            {
                _utteranceStart[i] = 0f;
                _utteranceEnd[i] = 0f;
                _utteranceCooldown[i] = Time.unscaledTime + 1.5f;
            }
            _lastSpokenDialogue = "";
            ResetCaregivingState();
            _governor = new TimeGovernor { Paused = false, TargetScale = 1f };

            RebindSceneToCurrentSimulation(resetBodiesToNewborn: true);
            ShowFamilyRigs();
            HideLifeChoiceOverlay();
            if (_banner != null) _banner.text = _sim.Home == null ? "New Life · Day 1 · Newborn Arthur & Alice" : "";
            _practiceStatus = "New Life started at Day 1, tick 0 (existing saves preserved).";
            RefreshLife();
        }

        /// <summary>
        /// Explicitly loads the saved world checkpoint (or saved individual files when no world checkpoint exists).
        /// </summary>
        public bool ContinueSavedLife()
        {
            if (_remote != null && _remote.Active) return false;
            if (!HasExistingSave())
            {
                _practiceStatus = "No saved life found on disk.";
                return false;
            }
            try
            {
                TextAsset familyFile = Resources.Load<TextAsset>("family");
                PopulationConfig pop = familyFile != null
                    ? PopulationConfig.FromJson(familyFile.text)
                    : PopulationConfig.CreateDefault();
                WorldSimulation loaded = WorldSimulation.LoadPrimaryCheckpoint(WorldPath())
                    ?? WorldSimulation.Create(pop, _preset, 7, spec => AgentSaveFile.Load(AgentPath(spec.Id)));
                if (loaded == null) return false;

                ClearPracticeNative();
                if (_mentorSpeech != null) _mentorSpeech.StopAndClear();
                _sim = loaded;
                if (_sim.Skeleton != null) _sim.Skeleton.Outing.ReciprocalVisitEnabled = true;
                EnableLivingPresentation();
                _pop = _sim.Population;
                _preset = _sim.Preset;
                _day = _sim.DayIndex;
                _night = _sim.IsNight;
                _clock = _sim.SimSeconds % WorldSimulation.DayLength;
                _startedNewLife = false;
                _awaitingLifeChoice = false;
                for (int i = 0; i < _nextPhysicalFeedbackTick.Length; i++) _nextPhysicalFeedbackTick[i] = _sim.TickCount + 20;
                ResetCaregivingState();
                _governor = new TimeGovernor { Paused = false, TargetScale = 1f };

                RebindSceneToCurrentSimulation(resetBodiesToNewborn: false);
                RestoreWorldOutingState();
                ShowFamilyRigs();
                HideLifeChoiceOverlay();
                _practiceStatus = $"Continued saved life at Day {_sim.DayIndex + 1}, tick {_sim.TickCount}.";
                RefreshLife();
                return true;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                _startupFailure = "Could not continue saved life:\n" + error.Message;
                Debug.LogError(_startupFailure, this);
                return false;
            }
        }

        void RebindSceneToCurrentSimulation(bool resetBodiesToNewborn)
        {
            _nativeSensors = null;
            _nativeDemand = _nativeWorldCredit = 0;
            System.Array.Clear(_nextBedTransferTick, 0, _nextBedTransferTick.Length);
            System.Array.Clear(_careSpeechUntil, 0, _careSpeechUntil.Length);
            ClearNativeMotionBaseline();
            NativePositionDiscontinuities = 0;
            LastNativePositionDiscontinuity = null;
            for (int i = 0; i < _squireAttempts.Length; i++)
            {
                CancelManipulation(i);
                _lessonAttempts[i] = null;
                _lastInquiryView[i] = -1;
                _lastManipulation[i] = ManipulationOutcome.None;
                _nextExploration[i] = DreamMachineApp.HouseholdFixedTime + 1f;
            }
            for (int k = 0; k < _learnerWasSleeping.Length; k++)
                _learnerWasSleeping[k] = false;

            foreach (Actor actor in _actors.Values)
            {
                actor.ReachViewTick = -1;
                actor.CapturedEyeTick = -1;
                actor.TactileCue = default;
                actor.LastObjectContactTick = -100;
                actor.OrientingToTouch = false;
                PersonSpec spec = _pop.Find(actor.Spec.Id);
                if (spec != null) actor.Spec = spec;
                SimChild child = _sim.Find(actor.Spec.Id);
                if (child != null)
                {
                    BindChild(actor, child);
                    if (child.State.Culture != null) EnsureShelfCatalog();
                    actor.Pos = new Vector3(child.X, 0f, child.Z);
                    actor.Yaw = child.Yaw;
                    actor.GaitDistance = 0f;
                    float devAge = BodyGrowth.DevelopmentDays(child.Body.AgeDays);
                    actor.Body.ApplyDevelopmentAge(devAge);
                }

                // Prevent duplicate embodiment controllers on actor root.
                var allMentors = actor.Body.GetComponents<MentorEmbodiment>();
                for (int m = 1; m < allMentors.Length; m++) Destroy(allMentors[m]);
                var allDrivers = actor.Body.GetComponents<EmbodimentDriver>();
                for (int d = 1; d < allDrivers.Length; d++) Destroy(allDrivers[d]);

                var mentor = actor.Body.GetComponent<MentorEmbodiment>();
                var driver = actor.Body.GetComponent<EmbodimentDriver>();
                int seat = actor.Spec.Id == "father" ? 0 : actor.Spec.Id == "mother" ? 1 : actor.Spec.Id == "son" ? 2 : 3;
                Vector3 goal = actor.Pos;
                if (_sim.Home != null)
                {
                    var hp = _sim.Home.ReadPerson(seat);
                    goal = new Vector3(hp.X, 0f, hp.Z);
                }
                if (mentor != null)
                {
                    if (!resetBodiesToNewborn && seat < 2 && _sim.MentorSnapshots[seat].Valid)
                        mentor.RestoreSnapshot(_sim.MentorSnapshots[seat]);
                    else
                        mentor.ResetState(goal, actor.Yaw);
                    actor.Pos = mentor.WorldPosition;
                    actor.Yaw = mentor.YawDegrees;
                }
                else if (driver != null)
                {
                    bool isLearner = child != null;
                    float scale = isLearner ? BodyGrowth.HeightFraction(child.Body.AgeDays) : 1f;
                    InfantState infant = isLearner ? _sim.GetInfantState(child.Spec.Id) : null;
                    bool lying = _sim.IsNight || (isLearner && (infant != null
                        ? infant.PostureMode <= InfantPostureMode.ProneTummyTime
                        : (_sim.Skeleton == null || _sim.Skeleton.Walkers[seat].Stage <= MotorStage.Roll)));
                    driver.SetPaused(false);
                    bool restoredSnapshot = !resetBodiesToNewborn && infant != null
                        && infant.PhysicalSnapshot != null && infant.PhysicalSnapshot.Valid
                        && driver.RestorePhysicalSnapshotAtomic(infant.PhysicalSnapshot, scale);
                    if (restoredSnapshot)
                    {
                        if (infant.PhysicalSnapshot.HeldByCaregiver && infant.PhysicalSnapshot.HeldBySeat >= 0
                            && infant.PhysicalSnapshot.HeldBySeat < 2)
                        {
                            RestoreHeldCareAssignment(infant.PhysicalSnapshot.HeldBySeat, seat, infant);
                        }
                        else if (infant != null)
                        {
                            infant.BeingHeld = false;
                            infant.HeldBySeat = -1;
                            infant.HeadSupported = false;
                            infant.CarePhase = CaregivingPhase.Idle;
                            driver.SetCaregiverHold(false, 0f, driver.WorldPosition, driver.WorldPosition,
                                driver.WorldPosition, driver.transform.rotation, false);
                        }
                    }
                    else if (!resetBodiesToNewborn && infant != null && infant.HasSavedPhysicalPose && !_sim.IsNight)
                    {
                        driver.PreservePhysicalPlacement(
                            new Vector3(infant.LastPhysicalPosX, 0f, infant.LastPhysicalPosZ),
                            infant.LastPhysicalYawDeg, scale, lying, infant.PostureMode);
                    }
                    else if (!resetBodiesToNewborn && _sim.IsNight)
                    {
                        driver.PlaceAtBedAtomic(BedRest.Select(seat), scale);
                    }
                    else
                    {
                        if (isLearner && lying && !_sim.IsNight)
                            goal = InfantMatHomePosition(seat);
                        driver.ResetToPose(goal, actor.Yaw, scale, lying);
                    }
                    if (isLearner && !resetBodiesToNewborn && driver.HasRoot)
                    {
                        BedSlot bed = BedRest.Select(seat);
                        Vector3 position = driver.WorldPosition;
                        _learnerWasSleeping[seat] = position.y >= bed.MattressY - .03f &&
                            Mathf.Abs(position.x - bed.LieX) < .36f && Mathf.Abs(position.z - bed.LieZ) < .55f;
                    }
                    actor.Pos = driver.HasRoot ? driver.WorldPosition : actor.Body.transform.position;
                    actor.Yaw = driver.WorldYawDeg;
                }
            }
            foreach (GameObject dream in _dreams) Destroy(dream);
            _dreams.Clear();
            if (_sim.Home != null)
            {
                if (resetBodiesToNewborn) PositionMatActivitySurfaces();
                RestoreHouseholdBodies();
                DrawLiving(WorldSimulation.Dt);
                UpdateMentorContacts(snap: true);
                if (!resetBodiesToNewborn) RestoreHouseholdGrasps();
            }
        }

        void RestoreHouseholdGrasps()
        {
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                var snapshot = _sim.GetInfantStateBySeat(seat)?.PhysicalSnapshot;
                if (snapshot == null || !snapshot.Valid || snapshot.GraspHand < 0 ||
                    !Enum.TryParse(snapshot.GraspedObjectId, out HouseholdBody id) ||
                    (uint)id >= (uint)HouseholdBody.Count || _householdEscaped[(int)id]) continue;
                var driver = _livingActors[seat].Body.GetComponent<EmbodimentDriver>();
                driver.RestoreGrasp(snapshot.GraspHand, _householdBodies[(int)id]);
            }
        }

        void RestoreHeldCareAssignment(int parentSeat, int infantSeat, InfantState infant)
        {
            if (parentSeat < 0 || parentSeat >= 2 || infant == null) return;
            _careAssignments[parentSeat] = new CareAssignment
            {
                InfantSeat = infantSeat,
                Phase = CaregivingPhase.HoldingCradling,
                TeachingMode = CareTeachingMode.ComfortOnly,
                PhaseElapsed = 0.5f,
                ActiveNeed = infant.PrimaryNeed,
                DiscomfortAtStart = infant.Discomfort,
                HeardVoice = true,
                ReturnSpot = InfantMatHomePosition(infantSeat),
                StageSpot = InfantMatHomePosition(infantSeat)
            };
            infant.BeingHeld = true;
            infant.HeldBySeat = parentSeat;
            infant.HeadSupported = true;
            infant.CarePhase = CaregivingPhase.HoldingCradling;
        }

        void PreserveExistingSaveBeforeOverwrite()
        {
            if (!_startedNewLife || _preservedPreviousSave) return;
            string primary = WorldPath();
            if (!File.Exists(primary)) return;
            string backupDir = Path.Combine(Application.persistentDataPath, "saves");
            Directory.CreateDirectory(backupDir);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
            string backup = Path.Combine(backupDir, $"preserved-life-{stamp}.checkpoint");
            File.Copy(primary, backup, overwrite: false);
            _preservedPreviousSave = true;
            Debug.Log("Preserved previous life checkpoint at " + backup, this);
        }

        void BuildLifeChoiceOverlay()
        {
            HideLifeChoiceOverlay();
            if (Application.isBatchMode) return;
            bool hasSave = HasExistingSave();
            string saveSummary = DescribeExistingSave(hasSave);

            var root = new GameObject("LifeStartOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(root.transform, false);
            var cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.28f, 0.30f);
            cardRect.anchorMax = new Vector2(0.72f, 0.72f);
            cardRect.offsetMin = cardRect.offsetMax = Vector2.zero;
            card.GetComponent<Image>().color = new Color(0.08f, 0.10f, 0.14f, 0.94f);

            var title = NewLabel(card.transform, "Title", 28);
            title.text = "Project Dreamer — Choose Life Session";
            title.alignment = TextAnchor.MiddleCenter;
            title.fontStyle = FontStyle.Bold;
            title.rectTransform.anchorMin = new Vector2(0.05f, 0.74f);
            title.rectTransform.anchorMax = new Vector2(0.95f, 0.94f);
            title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;

            var subtitle = NewLabel(card.transform, "Subtitle", 17);
            subtitle.text = "New Life starts cleanly at Day 1, tick 0 with newborn Arthur & Alice and fresh memories.\n"
                + "Pre-existing saves are never overwritten on startup.\n"
                + saveSummary;
            subtitle.alignment = TextAnchor.MiddleCenter;
            subtitle.rectTransform.anchorMin = new Vector2(0.06f, 0.38f);
            subtitle.rectTransform.anchorMax = new Vector2(0.94f, 0.72f);
            subtitle.rectTransform.offsetMin = subtitle.rectTransform.offsetMax = Vector2.zero;

            AddOverlayButton(card.transform, "New Life (Day 1 · Newborn)", 0.06f, 0.48f, new Color(0.22f, 0.48f, 0.34f, 1f), true, StartNewLife);
            AddOverlayButton(card.transform, hasSave ? "Continue Saved Life" : "Continue (No Save)", 0.52f, 0.94f,
                hasSave ? new Color(0.24f, 0.38f, 0.56f, 1f) : new Color(0.22f, 0.22f, 0.24f, 0.7f), hasSave, () => ContinueSavedLife());

            _lifeChoiceOverlay = root;
        }

        void AddOverlayButton(Transform parent, string caption, float x0, float x1, Color color, bool interactable, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(x0, 0.10f);
            rect.anchorMax = new Vector2(x1, 0.32f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = color;
            var btn = go.GetComponent<Button>();
            btn.interactable = interactable;
            btn.onClick.AddListener(onClick);
            var label = NewLabel(go.transform, "Label", 18);
            label.text = caption;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        }

        string DescribeExistingSave(bool hasSave)
        {
            if (!hasSave) return "Saved life: none found yet.";
            if (File.Exists(WorldPath()))
            {
                var info = new FileInfo(WorldPath());
                return $"Existing checkpoint found ({info.Length:N0} bytes, {info.LastWriteTime:g}) — preserved separately.";
            }
            return "Existing individual agent save files found — preserved separately.";
        }

        void HideLifeChoiceOverlay()
        {
            if (_lifeChoiceOverlay != null)
            {
                Destroy(_lifeChoiceOverlay);
                _lifeChoiceOverlay = null;
            }
        }
    }
}
