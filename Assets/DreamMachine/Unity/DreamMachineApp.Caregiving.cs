using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        readonly float[] _careSpeechUntil = new float[2];
        readonly int[] _nextBedTransferTick = new int[FamilySeats.Count];

        enum WakeApproachLeg { LeaveOwnBed, CrossAisle, ChildBedside }

        struct CareAssignment
        {
            public bool Outing;
            public bool BedTransfer;
            public bool ReachedBedLane;
            public bool WakeTransfer;
            public WakeApproachLeg WakeApproach;
            public bool ToMattress => BedTransfer && !WakeTransfer;
            public bool DirectedTransport => Outing || BedTransfer;
            public int InfantSeat; // 2 = Arthur, 3 = Alice, -1 = none
            public CaregivingPhase Phase;
            public CareTeachingMode TeachingMode;
            public float PhaseElapsed;
            public InfantNeedKind ActiveNeed;
            public float DiscomfortAtStart;
            public float? DiscomfortAfterSupportedCare;
            public bool HeardVoice;
            public Vector3 ReturnSpot;
            public Vector3 StageSpot;
            public Vector3 LandingSpot;
            public bool HasLandingSpot;
            public bool GroundConfirmedForRelease;
            public float ReleaseProgress;
            public float ReleaseStartSupport;
            public bool ReleasedOnReturn;
        }

        readonly CareAssignment[] _careAssignments =
        {
            new CareAssignment { InfantSeat = -1 },
            new CareAssignment { InfantSeat = -1 }
        };
        readonly float[] _caregiverCooldown = new float[2];
        readonly float[] _infantDemoPlayCooldown = new float[2];
        readonly float[] _sensoryScanCooldown = new float[2];
        readonly float[] _supportedFloorSeconds = new float[2];
        readonly int[] _lastFloorAccrualTick = { -1, -1 };
        const float FloorOpportunityBeforeOutingSeconds = 10f;
        readonly Vector3[] _sensoryGoalWorld =
        {
            new Vector3(-0.44f, 0f, 1.42f),
            new Vector3(0.44f, 0f, 1.42f)
        };
        readonly bool[] _hasSensoryGoal = new bool[2];
        readonly InfantSafetyZone[] _safetyZoneBuffer = new InfantSafetyZone[2];
        bool _showIntentionMarkers;
        bool _demoCameraOverride;
        Vector3 _demoCameraLook;

        public bool ShowIntentionMarkers
        {
            get => _showIntentionMarkers;
            set
            {
                _showIntentionMarkers = value;
                RefreshIntentionMarkerVisibilityNow();
                RefreshElementMarks();
            }
        }

        void RefreshIntentionMarkerVisibilityNow()
        {
            if (_sim == null || _sim.Home == null) return;
            for (int i = FamilySeats.Son; i < _livingActors.Length; i++)
            {
                Actor actor = _livingActors[i];
                if (actor?.Body == null) continue;
                bool havePose = _sim.Skeleton != null && i < _sim.Skeleton.Walkers.Length && _sim.Skeleton.Walkers[i] != null;
                bool want = _showIntentionMarkers && havePose && _sim.Skeleton.Walkers[i].Pose.Intent;
                ShowIntent(actor, want, InfantMatHomePosition(i));
            }
        }

        void ResetCaregivingState()
        {
            _familyOuting = CarryOutingPhase.Idle;
            for (int p = 0; p < 2; p++)
            {
                _careAssignments[p] = new CareAssignment { InfantSeat = -1, Phase = CaregivingPhase.Idle };
                _caregiverCooldown[p] = 0f;
                _infantDemoPlayCooldown[p] = 1.8f + p * 1.5f;
                _sensoryScanCooldown[p] = 0.25f + p * 0.2f;
                _supportedFloorSeconds[p] = 0f;
                _lastFloorAccrualTick[p] = -1;
                _sensoryGoalWorld[p] = InfantMatHomePosition(FamilySeats.Son + p);
                _hasSensoryGoal[p] = false;
                _forcedMentorSeat[p] = -1;
            }
            System.Array.Clear(_careSpeechUntil, 0, _careSpeechUntil.Length);
            System.Array.Clear(_nextBedTransferTick, 0, _nextBedTransferTick.Length);
            for (int k = 0; k < _learnerWasSleeping.Length; k++) _learnerWasSleeping[k] = false;
            _demoCameraOverride = false;
        }

        void OnLivingMorningWake()
        {
            if (_sim?.Home == null) return;
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                int parent = seat - FamilySeats.Son;
                _caregiverCooldown[parent] = .6f;
                _infantDemoPlayCooldown[parent] = 1.5f + parent * 1.2f;
                _sensoryScanCooldown[parent] = 0f;
                _supportedFloorSeconds[parent] = 0f;
                _lastFloorAccrualTick[parent] = -1;
            }
        }

        /// <summary>Triggers a welfare-bounded natural infant need (hunger, loneliness, startle, fatigue) for live demos/tests.</summary>
        public bool TriggerInfantNeedForDemo(string learnerId, InfantNeedKind need, float intensity = 0.64f)
        {
            if (_sim == null) return false;
            SimChild child = _sim.Find(learnerId);
            InfantState infant = _sim.GetInfantState(learnerId);
            if (child == null || infant == null) return false;
            infant.ExpressNaturalNeed(need, child.Body, child.State.Emotions, intensity);
            return true;
        }

        public CaregivingPhase GetCaregivingPhaseForInfant(string learnerId)
        {
            InfantState infant = _sim != null ? _sim.GetInfantState(learnerId) : null;
            return infant != null ? infant.CarePhase : CaregivingPhase.Idle;
        }

        public int GetActiveCaregiverSeatForInfant(string learnerId)
        {
            int targetSeat = learnerId == "son" ? FamilySeats.Son : learnerId == "daughter" ? FamilySeats.Daughter : -1;
            if (targetSeat < 0) return -1;
            for (int p = 0; p < 2; p++)
                if (_careAssignments[p].InfantSeat == targetSeat && _careAssignments[p].Phase != CaregivingPhase.Idle)
                    return p;
            return -1;
        }

        public float MeasureMentorMinArmTorsoClearance(string mentorId)
        {
            if (!_actors.TryGetValue(mentorId, out Actor actor) || actor == null || actor.Body == null) return -1f;
            float minClear = float.MaxValue;
            var mentor = actor.Body.GetComponent<MentorEmbodiment>();
            if (mentor != null) minClear = Mathf.Min(minClear, mentor.MeasureMinArmTorsoClearanceM());
            if (actor.LocalAvatar != null && actor.LocalAvatar.IsVisible)
                minClear = Mathf.Min(minClear, actor.LocalAvatar.MeasureMinArmTorsoClearanceM());
            return minClear == float.MaxValue ? 0f : minClear;
        }

        public float GetMentorMinInfantFootClearance(string mentorId)
        {
            if (!_actors.TryGetValue(mentorId, out Actor actor) || actor == null || actor.Body == null) return -1f;
            var mentor = actor.Body.GetComponent<MentorEmbodiment>();
            return mentor != null ? mentor.MinInfantFootClearanceM : -1f;
        }

        public int GetMentorUnsafeStepRejections(string mentorId)
        {
            if (!_actors.TryGetValue(mentorId, out Actor actor) || actor == null || actor.Body == null) return 0;
            var mentor = actor.Body.GetComponent<MentorEmbodiment>();
            return mentor != null ? mentor.UnsafeStepRejections : 0;
        }

        public int CountActiveIntentionSpheres()
        {
            int count = 0;
            foreach (Actor actor in _actors.Values)
            {
                if (actor?.Body == null) continue;
                Transform mark = actor.Body.transform.Find("Intent");
                if (mark != null && mark.gameObject.activeInHierarchy) count++;
            }
            return count;
        }

        public void SetDemoCamera(Vector3 lookTarget, float yaw, float pitch, float zoom)
        {
            _demoCameraOverride = true;
            _demoCameraLook = lookTarget;
            _orbitYaw = yaw;
            _orbitPitch = pitch;
            _zoom = zoom;
            OrbitCamera();
        }

        public void ClearDemoCamera() => _demoCameraOverride = false;

        static Vector3 InfantMatHomePosition(int seat) =>
            new Vector3(seat == FamilySeats.Son ? -0.44f : 0.44f, 0f, 1.42f);

        void UpdateInfantRegulationAndCareAssignments(float dt)
        {
            if (_sim == null || _sim.Home == null || _governor.Paused || _awaitingLifeChoice) return;
            if (dt <= 0f) dt = WorldSimulation.Dt;
            bool night = _sim.IsNight;

            // 1. Step each infant's real physiological needs, emotions, spontaneous motor command, and intention.
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                Actor babyActor = _livingActors[seat];
                if (babyActor == null) continue;
                string id = _sim.Home.PersonId(seat);
                SimChild child = _sim.Find(id);
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (child == null || infant == null) continue;

                var driver = babyActor.Body.GetComponent<EmbodimentDriver>();
                Vector3 babyPos = driver != null && driver.HasRoot ? driver.WorldPosition : InfantMatHomePosition(seat);

                // Find nearest caregiver & sensory stimulus bearing for realistic newborn head turning and reaching.
                float nearestDist = 99f;
                int nearestParent = 0;
                bool caregiverSpeaking = false;
                bool caregiverKneelingNearby = false;
                Vector3 stimulusPos = babyPos + Vector3.forward;

                for (int p = 0; p < 2; p++)
                {
                    Actor parentActor = _livingActors[p];
                    if (parentActor == null || parentActor.Body == null) continue;
                    var mentor = parentActor.Body.GetComponent<MentorEmbodiment>();
                    Vector3 pPos = mentor != null ? mentor.WorldPosition : parentActor.Pos;
                    float d = Vector3.Distance(new Vector3(babyPos.x, 0f, babyPos.z), new Vector3(pPos.x, 0f, pPos.z));
                    if (d < nearestDist)
                    {
                        nearestDist = d;
                        nearestParent = p;
                        stimulusPos = pPos + Vector3.up * 0.9f;
                    }
                    if (d < 3.6f)
                    {
                        bool speaking = _nativeClockOwner == this
                            ? _sim.SimSeconds < _careSpeechUntil[p] ||
                                (_sim.Conversation.TryGetActive(_sim.SimSeconds, out var line) && line.SpeakerSeat == p)
                            : Time.unscaledTime < _utteranceEnd[p];
                        caregiverSpeaking |= speaking;
                    }
                    if (d < 1.35f && mentor != null && mentor.IsKneelingForInfant)
                        caregiverKneelingNearby = true;
                }

                Vector3 toStim = stimulusPos - babyPos;
                float stimYawRad = Mathf.Atan2(toStim.x, toStim.z) * 0.7f;
                MotorStage stage = _sim.Skeleton != null ? _sim.Skeleton.Walkers[seat].Stage : MotorStage.Lie;
                float skill = _sim.Skeleton != null ? _sim.Skeleton.Walkers[seat].Skill : 0f;

                UpdateLearnerSensoryAttention(seat, babyPos, stimulusPos, caregiverSpeaking, child, infant, driver, dt, ref stimYawRad);

                infant.Step(child.Body, child.State.Emotions, stage, skill, child.Body.AgeDays,
                    _sim.SimSeconds, dt, night, nearestDist, nearestParent,
                    stimYawRad, caregiverSpeaking, caregiverKneelingNearby, _sim.TickCount, child.Spec.BirthSeed);
                RecordWorkshopOpportunity(seat, infant, driver, night);
                child.State.Somatic ??= new SomaticField();
                int opportunitySlot = seat - FamilySeats.Son;
                if (_lastFloorAccrualTick[opportunitySlot] != _sim.TickCount)
                {
                    _lastFloorAccrualTick[opportunitySlot] = _sim.TickCount;
                    if (!night && !infant.BeingHeld && !infant.NeedsCaregiverAttention &&
                        driver != null && driver.HasGroundContact && nearestDist <= 2f)
                        _supportedFloorSeconds[opportunitySlot] = Mathf.Min(FloorOpportunityBeforeOutingSeconds,
                            _supportedFloorSeconds[opportunitySlot] + WorldSimulation.Dt);
                }

                // Gentle natural daytime need emergence during normal real-time play (never harsh, welfare-capped).
                if (!night && !infant.BeingHeld && !infant.NeedsCaregiverAttention && infant.TimeSinceCareSeconds > 20f)
                {
                    if (child.Body.Hunger > 0.64f)
                        infant.ExpressNaturalNeed(InfantNeedKind.Hungry, child.Body, child.State.Emotions, 0.56f);
                    else if (infant.Loneliness > 0.44f)
                        infant.ExpressNaturalNeed(InfantNeedKind.Lonely, child.Body, child.State.Emotions, 0.54f);
                }
            }

            if (_sim.Skeleton?.Outing != null)
                _sim.Skeleton.Outing.NativeFloorPlayPending = !night && !FamilyOutingActive &&
                    (_supportedFloorSeconds[0] < FloorOpportunityBeforeOutingSeconds ||
                     _supportedFloorSeconds[1] < FloorOpportunityBeforeOutingSeconds);
            if (FamilyOutingActive) return;
            ReconcileCareAssignments();

            // 2. Assign free parents (Merlin & Marie) to respond physically when Arthur or Alice needs care,
            // or kneel & engage in stage-appropriate play/teaching when comfortable.
            for (int p = 0; p < 2; p++)
            {
                if (_caregiverCooldown[p] > 0f) _caregiverCooldown[p] -= dt;
                if (_infantDemoPlayCooldown[p] > 0f) _infantDemoPlayCooldown[p] -= dt;
                if (night && !_careAssignments[p].BedTransfer && _careAssignments[p].Phase != CaregivingPhase.Idle && _careAssignments[p].Phase != CaregivingPhase.ReturningToMat)
                {
                    InfantState heldInf = _careAssignments[p].InfantSeat >= FamilySeats.Son
                        ? _sim.GetInfantStateBySeat(_careAssignments[p].InfantSeat)
                        : null;
                    if (heldInf != null && heldInf.BeingHeld)
                    {
                        // Gently finish returning held infant to a clear mat spot before bedtime.
                        _careAssignments[p].Phase = CaregivingPhase.ReturningToMat;
                        _careAssignments[p].PhaseElapsed = 0f;
                        _careAssignments[p].ReleasedOnReturn = false;
                        _careAssignments[p].HasLandingSpot = false;
                        _careAssignments[p].GroundConfirmedForRelease = false;
                        _careAssignments[p].ReleaseProgress = 0f;
                    }
                    else
                    {
                        if (heldInf != null) heldInf.CarePhase = CaregivingPhase.Idle;
                        _careAssignments[p] = new CareAssignment { InfantSeat = -1, Phase = CaregivingPhase.Idle };
                    }
                }
            }

            if (night) return;

            // Priority A: Infants actively signaling distress / physiological need (crying, hungry, lonely, startled, tired).
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (infant == null || !infant.NeedsCaregiverAttention) continue;
                if (IsInfantAssignedToAnyParent(seat)) continue;

                int chosenParent = PickAvailableParentForInfant(seat, urgent: true);
                if (chosenParent < 0) continue;
                ReleaseCareAssignment(chosenParent, "preempted by an active need");
                _sim.Home.NotifyCaregiverInterrupt(chosenParent);

                Actor babyActor = _livingActors[seat];
                var driver = babyActor?.Body?.GetComponent<EmbodimentDriver>();
                Vector3 babyWorld = driver != null && driver.HasRoot ? driver.WorldPosition : InfantMatHomePosition(seat);
                _careAssignments[chosenParent] = new CareAssignment
                {
                    InfantSeat = seat,
                    Phase = CaregivingPhase.Approaching,
                    TeachingMode = CareTeachingMode.ComfortOnly,
                    PhaseElapsed = 0f,
                    ActiveNeed = infant.PrimaryNeed != InfantNeedKind.None ? infant.PrimaryNeed : InfantNeedKind.Lonely,
                    DiscomfortAtStart = Mathf.Max(infant.Discomfort, infant.LastDiscomfortPeak),
                    HeardVoice = false,
                    ReturnSpot = babyWorld,
                    StageSpot = ComputeSafeStagingSpot(chosenParent, seat, babyWorld, driver),
                    LandingSpot = babyWorld,
                    HasLandingSpot = false,
                    GroundConfirmedForRelease = false,
                    ReleaseProgress = 0f,
                    ReleasedOnReturn = false
                };
                infant.CarePhase = CaregivingPhase.Approaching;
                TraceInquiry(seat, InquiryGate.CareAssigned, details: $"parent={chosenParent}; need={_careAssignments[chosenParent].ActiveNeed}");
            }

            // Priority B: Stage-adaptive playful teaching & sensory engagement when an infant is comfortable and awake.
            if (_sim.Skeleton != null && _sim.Skeleton.Travel.Place != "home") return;
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                int slot = seat - FamilySeats.Son;
                if (_infantDemoPlayCooldown[slot] > 0f || _squireAttempts[slot] != null || _sim.ActiveLessons[slot].IsActive) continue;
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (infant == null || infant.BeingHeld || infant.NeedsCaregiverAttention) continue;
                if (IsInfantAssignedToAnyParent(seat)) continue;

                string id = _sim.Home.PersonId(seat);
                SimChild child = _sim.Find(id);
                if (child == null) continue;

                int chosenParent = PickAvailableParentForInfant(seat);
                if (chosenParent < 0) continue;
                _sim.Home.NotifyCaregiverInterrupt(chosenParent);

                CareTeachingMode mode = SelectStageAdaptiveTeachingMode(infant, child);
                CaregivingPhase startPhase = mode == CareTeachingMode.AllowRest || mode == CareTeachingMode.PresentToy
                    ? CaregivingPhase.PlayingDemonstrating
                    : CaregivingPhase.TeachingMovement;

                Actor babyActor = _livingActors[seat];
                var driver = babyActor?.Body?.GetComponent<EmbodimentDriver>();
                Vector3 babyWorld = driver != null && driver.HasRoot ? driver.WorldPosition : InfantMatHomePosition(seat);
                _careAssignments[chosenParent] = new CareAssignment
                {
                    InfantSeat = seat,
                    Phase = startPhase,
                    TeachingMode = mode,
                    PhaseElapsed = 0f,
                    ActiveNeed = InfantNeedKind.None,
                    DiscomfortAtStart = infant.Discomfort,
                    HeardVoice = false,
                    ReturnSpot = babyWorld,
                    StageSpot = ComputeSafeStagingSpot(chosenParent, seat, babyWorld, driver),
                    LandingSpot = babyWorld,
                    HasLandingSpot = false,
                    GroundConfirmedForRelease = false,
                    ReleaseProgress = 0f,
                    ReleasedOnReturn = false
                };
                infant.CarePhase = startPhase;
                _infantDemoPlayCooldown[slot] = 10f;
            }
        }

        void ReconcileCareAssignments()
        {
            for (int parent = FamilySeats.Father; parent <= FamilySeats.Mother; parent++)
            {
                ref var job = ref _careAssignments[parent];
                if (job.Phase == CaregivingPhase.Idle || job.DirectedTransport || job.InfantSeat < FamilySeats.Son) continue;
                var learner = _sim.GetInfantStateBySeat(job.InfantSeat);
                bool beforeContact = job.Phase is CaregivingPhase.Approaching or CaregivingPhase.KneelingCheck or CaregivingPhase.PickingUp;
                if (learner == null || (beforeContact && !learner.BeingHeld &&
                    (!learner.NeedsCaregiverAttention || _forcedMentorSeat[parent] != -1)))
                    ReleaseCareAssignment(parent, learner == null ? "learner unavailable" :
                        _forcedMentorSeat[parent] != -1 ? "caregiver unavailable" : "need cleared before pickup", .4f);
                else if (beforeContact && learner.PrimaryNeed != InfantNeedKind.None)
                    job.ActiveNeed = learner.PrimaryNeed;
            }
            for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
            {
                var learner = _sim.GetInfantStateBySeat(seat);
                if (learner == null || learner.BeingHeld || learner.CarePhase == CaregivingPhase.Idle ||
                    IsInfantAssignedToAnyParent(seat)) continue;
                TraceInquiry(seat, InquiryGate.CareReleased, details: $"unowned {learner.CarePhase}");
                learner.CarePhase = CaregivingPhase.Idle;
            }
        }

        void ReleaseCareAssignment(int parent, string reason, float cooldown = 0f)
        {
            var job = _careAssignments[parent];
            if (job.Phase == CaregivingPhase.Idle) return;
            _careAssignments[parent] = new CareAssignment { InfantSeat = -1 };
            _caregiverCooldown[parent] = Mathf.Max(_caregiverCooldown[parent], cooldown);
            if (job.InfantSeat >= FamilySeats.Son)
            {
                var learner = _sim.GetInfantStateBySeat(job.InfantSeat);
                if (learner != null && !learner.BeingHeld && !IsInfantAssignedToAnyParent(job.InfantSeat))
                    learner.CarePhase = CaregivingPhase.Idle;
                TraceInquiry(job.InfantSeat, InquiryGate.CareReleased, details: $"parent={parent}; phase={job.Phase}; {reason}");
            }
            _livingActors[parent]?.Body?.GetComponent<MentorEmbodiment>()?.ClearCaregivingPose();
        }

        CareTeachingMode SelectStageAdaptiveTeachingMode(InfantState infant, SimChild child)
        {
            if (child.Body.MeanFatigue > 0.58f || child.Body.Energy < 0.34f)
                return CareTeachingMode.AllowRest;
            if (!infant.Milestones.RollToProne)
                return ((child.Spec.BirthSeed + _sim.DayIndex) % 2 == 0)
                    ? CareTeachingMode.PresentToy
                    : CareTeachingMode.EncourageRollingAndTummyTime;
            if (!infant.Milestones.Crawling)
                return CareTeachingMode.EncourageCrawling;
            return ((_sim.DayIndex + infant.Milestones.ExploratoryActions) % 2 == 0)
                ? CareTeachingMode.EncourageCrawling
                : CareTeachingMode.PresentToy;
        }

        void UpdateLearnerSensoryAttention(int seat, Vector3 babyPos, Vector3 caregiverStimPos, bool caregiverSpeaking,
            SimChild child, InfantState infant, EmbodimentDriver driver, float dt, ref float stimYawRad)
        {
            int slot = seat - FamilySeats.Son;
            if ((uint)slot >= 2u) return;

            _sensoryScanCooldown[slot] -= dt;
            string bestLabel = caregiverSpeaking ? "parent_voice" : "play_mat_surroundings";
            string bestKind = caregiverSpeaking ? "voice" : "social";
            Vector3 bestTarget = caregiverStimPos;
            float bestScore = caregiverSpeaking ? 0.92f : 0.45f;

            // Scan sibling for mutual social curiosity.
            int siblingSeat = seat == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son;
            Actor siblingActor = _livingActors[siblingSeat];
            if (siblingActor != null && siblingActor.Body != null)
            {
                var sibDriver = siblingActor.Body.GetComponent<EmbodimentDriver>();
                Vector3 sibPos = sibDriver != null && sibDriver.HasRoot ? sibDriver.WorldPosition : InfantMatHomePosition(siblingSeat);
                float sibDist = Vector3.Distance(new Vector3(babyPos.x, 0f, babyPos.z), new Vector3(sibPos.x, 0f, sibPos.z));
                float sibScore = sibDist < 1.6f ? 0.58f : 0.25f;
                if (sibScore > bestScore)
                {
                    bestScore = sibScore;
                    bestLabel = siblingSeat == FamilySeats.Son ? "sibling_Arthur" : "sibling_Alice";
                    bestKind = "sibling";
                    bestTarget = sibPos + Vector3.up * 0.08f;
                }
            }

            // Scan household toys/objects near the play zone when exploring (always excluding debug/element markers).
            for (int idx = 0; idx < _livingItems.Length; idx++)
            {
                Transform itemT = _livingItems[idx];
                if (itemT == null || !itemT.gameObject.activeInHierarchy) continue;
                string name = HouseholdLife.ItemName(idx);
                bool isToy = idx == 0 || idx == HouseholdLife.BallItem || idx == 2 || idx == 3 ||
                             idx == HouseholdLife.SortingBoard || name.Contains("Ball") ||
                             name.Contains("Block") || name.Contains("Picture") || name.Contains("Board");
                if (!isToy) continue;

                Vector3 pPos = itemT.position;
                float dist = Vector3.Distance(new Vector3(babyPos.x, 0f, babyPos.z), new Vector3(pPos.x, 0f, pPos.z));
                float toyScore = Mathf.Clamp01(0.76f - dist * 0.18f) + infant.PersistentCuriosity * 0.14f;
                if (dist < 2.2f && toyScore > bestScore)
                {
                    bestScore = toyScore;
                    bestLabel = name;
                    bestKind = "toy";
                    bestTarget = pPos + Vector3.up * 0.06f;
                }
            }

            // If infant hasn't been picked up and their hand lifted, occasionally inspect their own hand!
            if (bestScore < 0.62f && driver != null && driver.PeakHandLiftAbovePelvisM > 0.09f)
            {
                bestScore = 0.66f;
                bestLabel = "own_moving_hand";
                bestKind = "self_body";
                bestTarget = babyPos + new Vector3(Mathf.Sin(_sim.SimSeconds * 1.1f) * 0.18f, 0.14f, 0.18f);
            }

            Vector3 toBest = bestTarget - babyPos;
            stimYawRad = Mathf.Atan2(toBest.x, toBest.z) * 0.72f;
            float stimPitchRad = Mathf.Clamp(Mathf.Atan2(toBest.y + 0.08f, Mathf.Max(0.25f, new Vector2(toBest.x, toBest.z).magnitude)), -0.35f, 0.45f);
            infant.SetSensoryAttention(stimYawRad, stimPitchRad, bestLabel, bestScore > 0.25f);

            // Keep a steady, attractive goal >= 0.55m away during crawling bouts so goal switches don't cancel forward progress.
            bool crawlingIntent = !infant.BeingHeld &&
                (infant.PostureMode == InfantPostureMode.QuadrupedCrawl || infant.CurrentBehavior == InfantMotorBehavior.CrawlExplore);
            if (crawlingIntent)
            {
                float curGoalDist = _hasSensoryGoal[slot]
                    ? Vector2.Distance(new Vector2(babyPos.x, babyPos.z), new Vector2(_sensoryGoalWorld[slot].x, _sensoryGoalWorld[slot].z))
                    : 0f;
                if (!_hasSensoryGoal[slot] || curGoalDist < 0.24f || curGoalDist > 2.4f)
                {
                    Vector3 crawlTarget = Vector3.zero;
                    float bestCrawlScore = -999f;
                    bool investigatingWorkshop = TryWorkshopApproach(seat, babyPos, infant, out var workshopGoal, out float workshopScore);

                    // Candidate 1: closest reachable play-mat toy/object >= 0.50m away.
                    for (int idx = 0; idx < _livingItems.Length; idx++)
                    {
                        Transform itemT = _livingItems[idx];
                        if (itemT == null || !itemT.gameObject.activeInHierarchy) continue;
                        string name = HouseholdLife.ItemName(idx);
                        bool isToy = idx == 0 || idx == HouseholdLife.BallItem || idx == 2 || idx == 3 ||
                                     idx == HouseholdLife.SortingBoard || name.Contains("Ball") ||
                                     name.Contains("Block") || name.Contains("Picture") || name.Contains("Board");
                        if (!isToy) continue;

                        Vector3 tp = new Vector3(
                            Mathf.Clamp(itemT.position.x, -1.50f, 1.50f),
                            0f,
                            Mathf.Clamp(itemT.position.z, 0.78f, 2.15f));
                        float d = Vector2.Distance(new Vector2(babyPos.x, babyPos.z), new Vector2(tp.x, tp.z));
                        if (d < 0.50f || d > 2.2f) continue;
                        float score = 2.0f - d;
                        if (score > bestCrawlScore) { bestCrawlScore = score; crawlTarget = tp; }
                    }

                    if (investigatingWorkshop && workshopScore > bestCrawlScore)
                    {
                        crawlTarget = workshopGoal;
                        bestCrawlScore = workshopScore;
                        TraceInquiry(seat, InquiryGate.WorkshopApproachSelected);
                    }

                    // Candidate 2: caregiver speaking or kneeling nearby at safe distance >= 0.65m.
                    float cgDist = Vector2.Distance(new Vector2(babyPos.x, babyPos.z), new Vector2(caregiverStimPos.x, caregiverStimPos.z));
                    if (bestCrawlScore < 0f && cgDist >= 0.65f && cgDist <= 2.1f)
                    {
                        crawlTarget = new Vector3(
                            Mathf.Clamp(caregiverStimPos.x, -1.50f, 1.50f),
                            0f,
                            Mathf.Clamp(caregiverStimPos.z, 0.78f, 2.15f));
                        float d = Vector2.Distance(new Vector2(babyPos.x, babyPos.z), new Vector2(crawlTarget.x, crawlTarget.z));
                        if (d >= 0.52f) bestCrawlScore = 1.5f;
                    }

                    // Fallback: opposite playful zone across the mat (>= 0.85m clear path).
                    if (bestCrawlScore < 0f)
                    {
                        crawlTarget = new Vector3(babyPos.x >= 0f ? -0.82f : 0.82f, 0f, babyPos.z >= 1.45f ? 1.05f : 1.82f);
                    }

                    _sensoryGoalWorld[slot] = crawlTarget;
                    _hasSensoryGoal[slot] = true;
                }
            }
            else if (!infant.BeingHeld && (bestKind == "toy" || bestKind == "sibling" || bestKind == "voice" || bestKind == "social" || infant.PostureMode >= InfantPostureMode.QuadrupedCrawl))
            {
                _sensoryGoalWorld[slot] = new Vector3(
                    Mathf.Clamp(bestTarget.x, -1.35f, 1.35f),
                    0f,
                    Mathf.Clamp(bestTarget.z, 0.85f, 2.05f));
                _hasSensoryGoal[slot] = true;
            }
            else
            {
                _sensoryGoalWorld[slot] = new Vector3(
                    Mathf.Clamp(babyPos.x, -1.35f, 1.35f),
                    0f,
                    Mathf.Clamp(babyPos.z, 0.90f, 2.00f));
                _hasSensoryGoal[slot] = false;
            }

            if (_sensoryScanCooldown[slot] <= 0f && !_sim.IsNight)
            {
                _sensoryScanCooldown[slot] = 2.6f;
                float headMotion = driver != null ? driver.MeasuredHeadMotionDeg : 0f;
                bool eyeOpen = infant.MotorCommand.BlinkOpenness > 0.25f;
                string appearance = $"head={headMotion:0}deg,eye={(eyeOpen ? "open" : "blink")}";
                _sim.RecordSensoryObservation(child.Spec.Id, bestLabel, bestKind, appearance, infant.BeingHeld || bestKind == "toy");
            }
        }

        Vector3 GetSensoryGoalWorld(int seat, InfantState infant, EmbodimentDriver driver)
        {
            int slot = seat - FamilySeats.Son;
            if ((uint)slot >= 2u) return InfantMatHomePosition(seat);
            if (infant != null && infant.PostureMode >= InfantPostureMode.ProneTummyTime && _hasSensoryGoal[slot])
                return _sensoryGoalWorld[slot];
            if (driver != null && driver.HasRoot)
                return new Vector3(driver.WorldPosition.x, 0f, driver.WorldPosition.z);
            return InfantMatHomePosition(seat);
        }

        int BuildSafetyZonesForParent(int parentSeat, out InfantSafetyZone[] buffer)
        {
            int count = 0;
            buffer = _safetyZoneBuffer;
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                InfantState inf = _sim != null ? _sim.GetInfantStateBySeat(seat) : null;
                if (inf != null && inf.BeingHeld) continue;
                Actor babyActor = _livingActors[seat];
                var driver = babyActor != null && babyActor.Body != null ? babyActor.Body.GetComponent<EmbodimentDriver>() : null;
                Vector3 center;
                float bodyRadius;
                float safetyRadius;
                if (driver != null && driver.HasRoot)
                {
                    driver.GetOccupiedHorizontalZone(out center, out bodyRadius, out safetyRadius);
                }
                else
                {
                    center = InfantMatHomePosition(seat);
                    bodyRadius = 0.24f;
                    safetyRadius = 0.50f;
                }
                _safetyZoneBuffer[count++] = new InfantSafetyZone
                {
                    InfantSeat = seat,
                    Center = center,
                    BodyRadius = bodyRadius,
                    SafetyRadius = safetyRadius
                };
            }
            return count;
        }

        Vector3 ComputeSafeStagingSpot(int parentSeat, int targetInfantSeat, Vector3 babyWorld, EmbodimentDriver driver)
        {
            Vector2 babyCenter = new Vector2(babyWorld.x, babyWorld.z);
            float babyRadius = 0.50f;
            Vector3 fwd = Vector3.forward;
            if (driver != null && driver.HasRoot)
            {
                driver.GetOccupiedHorizontalZone(out Vector3 centerW, out _, out babyRadius);
                babyCenter = new Vector2(centerW.x, centerW.z);
                fwd = driver.GetSpineForwardHorizontal();
            }
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();

            float safeDist = Mathf.Max(babyRadius + 0.22f, 0.68f);
            float siblingRadius = 0.50f;
            Vector2 siblingCenter = new Vector2(99f, 99f);
            int siblingSeat = targetInfantSeat == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son;
            Actor sibActor = _livingActors[siblingSeat];
            var sibDriver = sibActor?.Body?.GetComponent<EmbodimentDriver>();
            InfantState sibInf = _sim?.GetInfantStateBySeat(siblingSeat);
            if (sibInf == null || !sibInf.BeingHeld)
            {
                if (sibDriver != null && sibDriver.HasRoot)
                {
                    sibDriver.GetOccupiedHorizontalZone(out Vector3 sibCenterW, out _, out siblingRadius);
                    siblingCenter = new Vector2(sibCenterW.x, sibCenterW.z);
                }
                else
                {
                    Vector3 sibHome = InfantMatHomePosition(siblingSeat);
                    siblingCenter = new Vector2(sibHome.x, sibHome.z);
                }
            }

            // Approach from beside the infant (perpendicular to infant spine) first, never stepping over head/torso.
            float prefSign = parentSeat == FamilySeats.Father ? -1f : 1f;
            Vector3[] candidates =
            {
                new Vector3(babyCenter.x, 0f, babyCenter.y) + right * (prefSign * safeDist),
                new Vector3(babyCenter.x, 0f, babyCenter.y) - right * (prefSign * safeDist),
                new Vector3(babyCenter.x, 0f, babyCenter.y) + (right * prefSign - Vector3.forward).normalized * safeDist,
                new Vector3(babyCenter.x, 0f, babyCenter.y) + (-right * prefSign - Vector3.forward).normalized * safeDist,
                new Vector3(babyCenter.x, 0f, babyCenter.y) - Vector3.forward * safeDist,
                new Vector3(babyCenter.x, 0f, babyCenter.y) + right * (prefSign * (safeDist + 0.16f)),
            };

            Vector3 best = candidates[0];
            float bestScore = -999f;
            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 c = candidates[i];
                c.x = Mathf.Clamp(c.x, -1.75f, 1.75f);
                c.z = Mathf.Clamp(c.z, 0.45f, 2.35f);
                float dSelf = Vector2.Distance(new Vector2(c.x, c.z), babyCenter);
                float dSib = Vector2.Distance(new Vector2(c.x, c.z), siblingCenter);
                if (dSelf < babyRadius + 0.16f) continue;
                if (dSib < siblingRadius + 0.12f) continue;
                // Prefer camera-visible south/side positioning and closeness to desired staging radius.
                float score = 10f - i * 0.5f + Mathf.Min(dSib, 1.2f) - Mathf.Max(0f, c.z - babyCenter.y) * 0.35f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            best.y = 0f;
            return best;
        }

        Vector3 ComputeClearLandingSpot(int infantSeat, Vector3 preferredSpot)
        {
            int siblingSeat = infantSeat == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son;
            Vector2 siblingCenter = new Vector2(99f, 99f);
            float siblingRadius = 0.50f;
            InfantState sibInf = _sim?.GetInfantStateBySeat(siblingSeat);
            if (sibInf == null || !sibInf.BeingHeld)
            {
                Actor sibActor = _livingActors[siblingSeat];
                var sibDriver = sibActor?.Body?.GetComponent<EmbodimentDriver>();
                if (sibDriver != null && sibDriver.HasRoot)
                {
                    sibDriver.GetOccupiedHorizontalZone(out Vector3 sibCenterW, out _, out siblingRadius);
                    siblingCenter = new Vector2(sibCenterW.x, sibCenterW.z);
                }
                else
                {
                    Vector3 sibHome = InfantMatHomePosition(siblingSeat);
                    siblingCenter = new Vector2(sibHome.x, sibHome.z);
                }
            }

            Vector3 anchor = new Vector3(
                Mathf.Clamp(preferredSpot.x, -1.15f, 1.15f),
                0f,
                Mathf.Clamp(preferredSpot.z, 1.05f, 1.88f));

            float[] radii = { 0f, 0.32f, 0.56f, 0.78f };
            Vector3 best = InfantMatHomePosition(infantSeat);
            float bestScore = -999f;

            for (int rIdx = 0; rIdx < radii.Length; rIdx++)
            {
                float r = radii[rIdx];
                int steps = rIdx == 0 ? 1 : 8;
                for (int k = 0; k < steps; k++)
                {
                    float ang = (k / (float)steps) * Mathf.PI * 2f;
                    Vector3 c = anchor + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    c.x = Mathf.Clamp(c.x, -1.25f, 1.25f);
                    c.z = Mathf.Clamp(c.z, 1.00f, 1.92f);
                    float dSib = Vector2.Distance(new Vector2(c.x, c.z), siblingCenter);
                    if (dSib < siblingRadius + 0.46f) continue;

                    float distToPref = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(anchor.x, anchor.z));
                    float score = 10f - distToPref * 2.0f + Mathf.Min(dSib, 1.4f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = c;
                    }
                }
            }
            best.y = 0f;
            return best;
        }

        public bool TryReadCaregivingApproach(string learner, out Vector3 stage, out string route)
        {
            stage = default;
            route = "";
            if (_sim?.Home == null) return false;
            int seat = _sim.Home.FindPerson(learner);
            if (seat < FamilySeats.Son) return false;
            foreach (var assignment in _careAssignments)
            {
                if (assignment.Phase == CaregivingPhase.Idle || assignment.InfantSeat != seat) continue;
                stage = assignment.StageSpot;
                route = assignment.WakeTransfer ? assignment.WakeApproach.ToString() : assignment.Phase.ToString();
                return true;
            }
            return false;
        }

        bool IsInfantAssignedToAnyParent(int infantSeat)
        {
            for (int p = 0; p < 2; p++)
                if (_careAssignments[p].InfantSeat == infantSeat && _careAssignments[p].Phase != CaregivingPhase.Idle)
                    return true;
            return false;
        }

        int PickAvailableParentForInfant(int infantSeat, bool urgent = false)
        {
            // Prefer opposite-index or closest free parent so Merlin & Marie share care naturally across Arthur & Alice.
            int preferred = infantSeat == FamilySeats.Son ? FamilySeats.Father : FamilySeats.Mother;
            int alternate = preferred == FamilySeats.Father ? FamilySeats.Mother : FamilySeats.Father;
            if (_forcedMentorSeat[preferred] == -1 && _careAssignments[preferred].Phase == CaregivingPhase.Idle && _caregiverCooldown[preferred] <= 0f)
                return preferred;
            if (_forcedMentorSeat[alternate] == -1 && _careAssignments[alternate].Phase == CaregivingPhase.Idle && _caregiverCooldown[alternate] <= 0f)
                return alternate;
            // If an infant is crying and both are merely in casual play, interrupt play immediately to respond!
            for (int p = 0; urgent && p < 2; p++)
                if (_forcedMentorSeat[p] == -1 && _careAssignments[p].Phase is CaregivingPhase.PlayingDemonstrating or CaregivingPhase.TeachingMovement)
                    return p;
            return -1;
        }

        /// <summary>
        /// Drives a parent's physical caregiving locomotion, kneeling, safe pickup with head/neck support,
        /// cradling, rocking, feeding, soothing, and safe return to the play mat.
        /// Returns true when the parent is actively executing a caregiving interaction (overriding toy loops).
        /// </summary>
        bool DriveMentorCaregiving(int parentSeat, MentorEmbodiment mentor, float dt,
            ref Vector3 goal, ref Vector3? attention, ref Vector3? contact, ref bool teaching, ref bool seatedNow)
        {
            ref CareAssignment job = ref _careAssignments[parentSeat];
            if (job.Phase == CaregivingPhase.Idle || job.InfantSeat < FamilySeats.Son)
            {
                mentor.ClearCaregivingPose();
                return false;
            }

            Actor babyActor = _livingActors[job.InfantSeat];
            string learnerId = _sim.Home.PersonId(job.InfantSeat);
            SimChild child = _sim.Find(learnerId);
            InfantState infant = _sim.GetInfantStateBySeat(job.InfantSeat);
            if (babyActor == null || child == null || infant == null)
            {
                job.Phase = CaregivingPhase.Idle;
                job.InfantSeat = -1;
                mentor.ClearCaregivingPose();
                return false;
            }

            var driver = babyActor.Body.GetComponent<EmbodimentDriver>();
            Vector3 babyWorld = driver != null && driver.HasRoot ? driver.WorldPosition : job.ReturnSpot;
            // Recompute dynamic safe staging beside the infant's current physical body and limb bounds.
            Vector3 approachSpot = ComputeSafeStagingSpot(parentSeat, job.InfantSeat, babyWorld, driver);
            if (job.WakeTransfer && job.Phase is CaregivingPhase.Approaching or CaregivingPhase.KneelingCheck or CaregivingPhase.PickingUp)
                approachSpot = ChildBedside(BedRest.Select(job.InfantSeat));
            job.StageSpot = approachSpot;
            float distToStand = Vector3.Distance(
                new Vector3(mentor.WorldPosition.x, 0f, mentor.WorldPosition.z),
                new Vector3(approachSpot.x, 0f, approachSpot.z));

            void RecordNativeCaregiving(string id, int seat, string name, InfantNeedKind need, string action,
                float discomfortBefore, float discomfortAfter, bool heardVoice, bool heldWithHeadSupport = true)
            {
                Vector3 caregiverPosition = mentor.WorldPosition;
                _sim.SyncCaregiverScentPosition(seat, caregiverPosition.x, caregiverPosition.z);
                System.Numerics.Vector2? learnerPosition = driver != null && driver.HasRoot
                    ? new System.Numerics.Vector2(babyWorld.x, babyWorld.z)
                    : null;
                _sim.RecordCaregivingExperience(id, seat, name, need, action, discomfortBefore, discomfortAfter,
                    heardVoice, heldWithHeadSupport, nativeLearnerPosition: learnerPosition);
            }

            seatedNow = false;
            teaching = false;
            job.PhaseElapsed += dt;

            switch (job.Phase)
            {
                case CaregivingPhase.Approaching:
                    goal = approachSpot;
                    if (job.BedTransfer && job.PhaseElapsed > 12f)
                    {
                        goal = mentor.WorldPosition;
                        _nextBedTransferTick[job.InfantSeat] = _sim.TickCount + 200;
                        infant.CarePhase = CaregivingPhase.Idle;
                        job = new CareAssignment { InfantSeat = -1, Phase = CaregivingPhase.Idle };
                        mentor.ClearCaregivingPose();
                        break;
                    }
                    if (job.WakeTransfer && job.WakeApproach != WakeApproachLeg.ChildBedside)
                    {
                        Vector3 position = mentor.WorldPosition;
                        Vector3 lane = new Vector3(approachSpot.x, 0f, .67f);
                        if (job.WakeApproach == WakeApproachLeg.LeaveOwnBed && position.z >= .55f)
                            job.WakeApproach = WakeApproachLeg.CrossAisle;
                        if (job.WakeApproach == WakeApproachLeg.CrossAisle && Vector3.Distance(position, lane) < .22f)
                            job.WakeApproach = WakeApproachLeg.ChildBedside;
                        if (job.WakeApproach != WakeApproachLeg.ChildBedside)
                        {
                            goal = job.WakeApproach == WakeApproachLeg.LeaveOwnBed
                                ? new Vector3(position.x, 0f, lane.z) : lane;
                            mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, babyWorld);
                            infant.CarePhase = CaregivingPhase.Approaching;
                            break;
                        }
                    }
                    if (job.ToMattress && Mathf.Abs(mentor.WorldPosition.x) > 3.28f &&
                        mentor.WorldPosition.z < .56f)
                    {
                        // Leave the outside aisle along the bed's edge before crossing toward the mat.
                        goal = new Vector3(mentor.WorldPosition.x, 0f, .67f);
                        mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, babyWorld);
                        infant.CarePhase = CaregivingPhase.Approaching;
                        break;
                    }
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = CaregivingPhase.Approaching;
                    if (distToStand < 0.20f)
                    {
                        job.Phase = CaregivingPhase.KneelingCheck;
                        job.PhaseElapsed = 0f;
                    }
                    else if (!job.DirectedTransport && job.PhaseElapsed > 5f)
                    {
                        // Reopen assignment so a caregiver can try another physical approach.
                        ReleaseCareAssignment(parentSeat, "approach timed out", .4f);
                    }
                    break;

                case CaregivingPhase.KneelingCheck:
                    goal = approachSpot;
                    attention = babyWorld + Vector3.up * 0.06f;
                    contact = babyWorld + Vector3.up * 0.04f;
                    mentor.SetCaregivingPose(kneeling: true, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = CaregivingPhase.KneelingCheck;
                    if (!job.HeardVoice)
                    {
                        TriggerCaregiverSpeechBurst(parentSeat, 0.85f);
                        job.HeardVoice = true;
                    }
                    if (!job.DirectedTransport)
                        infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, false, true, false, dt * 0.35f);
                    if (job.PhaseElapsed >= 0.85f)
                    {
                        bool floorContact = driver != null && driver.HasGroundContact && !infant.BeingHeld;
                        if (!job.DirectedTransport && !infant.NeedsCaregiverAttention && !infant.BeingHeld)
                        {
                            if (floorContact)
                                RecordNativeCaregiving(learnerId, parentSeat, parentSeat == FamilySeats.Father ? "Merlin" : "Marie",
                                    job.ActiveNeed, "floor-side reassurance", job.DiscomfortAtStart, infant.Discomfort, job.HeardVoice,
                                    heldWithHeadSupport: false);
                            ReleaseCareAssignment(parentSeat, "need cleared during kneeling", 2.5f);
                            return false;
                        }
                        bool mildLoneliness = !job.DirectedTransport && job.ActiveNeed == InfantNeedKind.Lonely &&
                            (infant.PrimaryNeed == InfantNeedKind.None || infant.PrimaryNeed == InfantNeedKind.Lonely) &&
                            infant.Discomfort < .42f && floorContact &&
                            infant.PostureMode is InfantPostureMode.Supine or InfantPostureMode.SideLeft or InfantPostureMode.SideRight;
                        if (mildLoneliness)
                        {
                            infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, false, true, false, dt);
                            if (infant.Discomfort <= .22f && !infant.NeedsCaregiverAttention)
                            {
                                RecordNativeCaregiving(learnerId, parentSeat, parentSeat == FamilySeats.Father ? "Merlin" : "Marie",
                                    job.ActiveNeed, "floor-side reassurance", job.DiscomfortAtStart, infant.Discomfort, job.HeardVoice,
                                    heldWithHeadSupport: false);
                                TraceInquiry(job.InfantSeat, InquiryGate.WorkshopFloorCare);
                                ReleaseCareAssignment(parentSeat, "floor-side care completed", 2.5f);
                                return false;
                            }
                            if (job.PhaseElapsed < 2.5f) break;
                        }
                        job.Phase = distToStand < .30f ? CaregivingPhase.PickingUp : CaregivingPhase.Approaching;
                        job.PhaseElapsed = 0f;
                    }
                    break;

                case CaregivingPhase.PickingUp:
                {
                    goal = approachSpot;
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    bool stillKneeling = job.PhaseElapsed < 0.44f;
                    float supportWeight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(job.PhaseElapsed / 0.72f));
                    mentor.SetCaregivingPose(kneeling: stillKneeling, holding: true, rocking: false, feeding: false, babyWorld);
                    infant.BeingHeld = true;
                    infant.HeldBySeat = parentSeat;
                    infant.HeadSupported = true;
                    infant.CarePhase = CaregivingPhase.PickingUp;
                    if (driver != null)
                        driver.SetCaregiverHold(true, supportWeight, mentor.InfantCradleWorldPos, mentor.InfantChestSupportWorldPos,
                            mentor.InfantHeadSupportWorldPos, mentor.InfantCradleWorldRot, true);
                    if (!job.DirectedTransport)
                        infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, true, true, true, dt * 0.65f);
                    if (job.PhaseElapsed >= 0.95f)
                    {
                        job.Phase = job.DirectedTransport ? CaregivingPhase.HoldingCradling :
                            job.ActiveNeed == InfantNeedKind.Hungry ? CaregivingPhase.Feeding : CaregivingPhase.SoothingRocking;
                        job.PhaseElapsed = 0f;
                        TriggerCaregiverSpeechBurst(parentSeat, 0.95f);
                    }
                    break;
                }

                case CaregivingPhase.Feeding:
                case CaregivingPhase.SoothingRocking:
                case CaregivingPhase.HoldingCradling:
                {
                    bool isFeeding = job.Phase == CaregivingPhase.Feeding;
                    goal = mentor.WorldPosition;
                    attention = mentor.WorldPosition + new Vector3(0f, 1.05f, 1.2f);
                    contact = null;
                    mentor.SetCaregivingPose(kneeling: false, holding: true, rocking: true, feeding: isFeeding, mentor.InfantCradleWorldPos);
                    infant.BeingHeld = true;
                    infant.HeldBySeat = parentSeat;
                    infant.HeadSupported = true;
                    infant.CarePhase = job.Phase;
                    if (driver != null)
                        driver.SetCaregiverHold(true, 1f, mentor.InfantCradleWorldPos, mentor.InfantChestSupportWorldPos,
                            mentor.InfantHeadSupportWorldPos, mentor.InfantCradleWorldRot, true);
                    if (job.DirectedTransport)
                    {
                        bool settledInArms = driver != null && driver.IsHeldByCaregiver && driver.IsHeadSupported &&
                            Vector3.Distance(driver.WorldPosition, mentor.InfantCradleWorldPos) < .48f;
                        if (settledInArms && job.ToMattress)
                        {
                            BedSlot destination = BedRest.Select(job.InfantSeat);
                            Vector3 besideBed = ChildBedside(destination);
                            Vector3 lane = new Vector3(besideBed.x, 0f, .67f);
                            if (!job.ReachedBedLane && Vector3.Distance(mentor.WorldPosition, lane) < .21f)
                                job.ReachedBedLane = true;
                            goal = job.ReachedBedLane ? besideBed : lane;
                            if (job.ReachedBedLane && Vector3.Distance(mentor.WorldPosition, goal) < .24f)
                            {
                                job.HasLandingSpot = true;
                                job.LandingSpot = new Vector3(destination.LieX, destination.MattressY, destination.LieZ);
                                job.Phase = CaregivingPhase.ReturningToMat;
                                job.PhaseElapsed = 0f;
                            }
                        }
                        else if (settledInArms && job.WakeTransfer)
                        {
                            Vector3 bedside = ChildBedside(BedRest.Select(job.InfantSeat));
                            var lane = new Vector3(bedside.x, 0f, .67f);
                            if (!job.ReachedBedLane && Vector3.Distance(mentor.WorldPosition, lane) < .21f)
                                job.ReachedBedLane = true;
                            goal = lane;
                            if (job.ReachedBedLane)
                            {
                                job.HasLandingSpot = true;
                                job.LandingSpot = ComputeClearLandingSpot(job.InfantSeat, InfantMatHomePosition(job.InfantSeat));
                                job.Phase = CaregivingPhase.ReturningToMat;
                                job.PhaseElapsed = 0f;
                            }
                        }
                        else if (settledInArms) goal = FamilyOutingGoal(parentSeat, mentor.WorldPosition);
                        attention = goal + Vector3.up * 1.1f;
                        break;
                    }
                    infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat,
                        feeding: isFeeding, soothing: true, speaking: true, headSupported: true, dt);

                    if ((int)(job.PhaseElapsed * 10f) == 14)
                        TriggerCaregiverSpeechBurst(parentSeat, 0.75f);

                    bool settled = job.PhaseElapsed >= 1.9f && infant.Discomfort < 0.24f && (!isFeeding || (child.Body.Hunger < 0.24f && child.Body.Energy > 0.72f));
                    if (settled || job.PhaseElapsed >= 3.2f)
                    {
                        job.DiscomfortAfterSupportedCare = infant.Discomfort;
                        job.Phase = CaregivingPhase.ReturningToMat;
                        job.PhaseElapsed = 0f;
                        job.ReleasedOnReturn = false;
                        job.HasLandingSpot = false;
                        job.GroundConfirmedForRelease = false;
                        job.ReleaseProgress = 0f;
                    }
                    break;
                }

                case CaregivingPhase.ReturningToMat:
                {
                    if (!job.HasLandingSpot)
                    {
                        job.LandingSpot = ComputeClearLandingSpot(job.InfantSeat, babyWorld);
                        job.HasLandingSpot = true;
                    }
                    Vector3 landSpot = job.LandingSpot;
                    BedSlot destinationBed = BedRest.Select(job.InfantSeat);
                    Vector3 returnStage = job.ToMattress ? ChildBedside(destinationBed) :
                        ComputeSafeStagingSpot(parentSeat, job.InfantSeat, landSpot, null);
                    goal = returnStage;
                    attention = landSpot + Vector3.up * 0.08f;
                    contact = null;
                    infant.CarePhase = CaregivingPhase.ReturningToMat;

                    if (!job.ReleasedOnReturn)
                    {
                        if (job.DirectedTransport && job.ReleaseProgress <= 0f && job.PhaseElapsed < 0.56f &&
                            Vector3.Distance(mentor.WorldPosition, returnStage) > .24f)
                        {
                            job.PhaseElapsed = 0f;
                            mentor.SetCaregivingPose(kneeling: false, holding: true, rocking: false, feeding: false, landSpot);
                            if (driver != null)
                                driver.SetCaregiverHold(true, 1f, mentor.InfantCradleWorldPos, mentor.InfantChestSupportWorldPos,
                                    mentor.InfantHeadSupportWorldPos, mentor.InfantCradleWorldRot, true);
                            break;
                        }
                        mentor.SetCaregivingPose(kneeling: true, holding: true, rocking: false, feeding: false, landSpot);
                        float lowerT = Mathf.Clamp01(job.PhaseElapsed / 0.56f);
                        Vector3 lowerPos = Vector3.Lerp(mentor.InfantCradleWorldPos, landSpot + Vector3.up * 0.07f, lowerT);
                        Vector3 lowerChest = Vector3.Lerp(mentor.InfantChestSupportWorldPos, landSpot + Vector3.up * 0.07f, lowerT);
                        Vector3 lowerHead = Vector3.Lerp(mentor.InfantHeadSupportWorldPos, landSpot + new Vector3(0f, 0.075f, -0.18f), lowerT);
                        Quaternion lowerRot = Quaternion.Slerp(mentor.InfantCradleWorldRot, Quaternion.Euler(88f, driver != null ? driver.WorldYawDeg : 0f, 0f) * Quaternion.Euler(0f, 180f, 0f), lowerT);

                        if (job.ToMattress && driver != null)
                        {
                            driver.GetMattressSupport(destinationBed, out Vector3 pelvis, out Vector3 chest,
                                out Vector3 head, out Quaternion pose);
                            lowerPos = Vector3.Lerp(mentor.InfantCradleWorldPos, pelvis, lowerT);
                            lowerChest = Vector3.Lerp(mentor.InfantChestSupportWorldPos, chest, lowerT);
                            lowerHead = Vector3.Lerp(mentor.InfantHeadSupportWorldPos, head, lowerT);
                            lowerRot = Quaternion.Slerp(mentor.InfantCradleWorldRot, pose, lowerT);
                        }

                        // Transfer some weight before requiring a measured reaction from the destination surface.
                        float supportWeight = job.DirectedTransport
                            ? 1f - .75f * Mathf.Clamp01((job.PhaseElapsed - .56f) / 1f)
                            : 1f;
                        bool physFloorContact = job.ToMattress
                            ? driver != null && driver.MattressReactionN(_livingItems[destinationBed.BedItem]) > 3.5f
                            : driver == null || (driver.HasGroundContact && driver.TotalGroundReactionForceN > 3.5f);
                        if (!job.GroundConfirmedForRelease && job.PhaseElapsed >= 0.45f &&
                            (physFloorContact || (!job.DirectedTransport && job.PhaseElapsed >= 1.25f)))
                        {
                            job.GroundConfirmedForRelease = true;
                            job.ReleaseStartSupport = supportWeight;
                        }

                        if (job.GroundConfirmedForRelease)
                        {
                            job.ReleaseProgress = Mathf.Clamp01(job.ReleaseProgress + dt / 0.34f);
                            supportWeight = (job.DirectedTransport ? job.ReleaseStartSupport : 1f) * (1f - job.ReleaseProgress);
                        }

                        if (driver != null)
                            driver.SetCaregiverHold(true, supportWeight, lowerPos, lowerChest, lowerHead, lowerRot, true);

                        if (job.GroundConfirmedForRelease && job.ReleaseProgress >= 1f)
                        {
                            job.ReleasedOnReturn = true;
                            job.PhaseElapsed = 0f;
                            infant.BeingHeld = false;
                            infant.HeldBySeat = -1;
                            infant.HeadSupported = false;
                            if (driver != null)
                            {
                                driver.SetCaregiverHold(false, 0f, lowerPos, lowerChest, lowerHead, lowerRot, false);
                                if (job.BedTransfer) _learnerWasSleeping[job.InfantSeat] = job.ToMattress;
                                infant.LastPhysicalPosX = driver.WorldPosition.x;
                                infant.LastPhysicalPosZ = driver.WorldPosition.z;
                                infant.LastPhysicalYawDeg = driver.WorldYawDeg;
                                infant.HasSavedPhysicalPose = true;
                            }
                        }
                    }
                    else
                    {
                        mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, landSpot);
                        if (job.PhaseElapsed >= 0.45f)
                        {
                            string caregiverName = parentSeat == FamilySeats.Father ? "Merlin" : "Marie";
                            string careAction = job.ActiveNeed == InfantNeedKind.Hungry ? "feeding-and-cradling" : "holding-and-soothing";
                            if (!job.DirectedTransport)
                                RecordNativeCaregiving(learnerId, parentSeat, caregiverName, job.ActiveNeed, careAction,
                                    job.DiscomfortAtStart, job.DiscomfortAfterSupportedCare ?? infant.Discomfort, job.HeardVoice);
                            infant.CarePhase = CaregivingPhase.Idle;
                        ReleaseCareAssignment(parentSeat, "supported return completed", 2.5f);
                        }
                    }
                    break;
                }

                case CaregivingPhase.PlayingDemonstrating:
                case CaregivingPhase.TeachingMovement:
                {
                    int manipSlot = job.InfantSeat - FamilySeats.Son;
                    if ((uint)manipSlot < 2u && _squireAttempts[manipSlot] != null)
                    {
                        infant.CarePhase = CaregivingPhase.Idle;
                        job.Phase = CaregivingPhase.Idle;
                        job.InfantSeat = -1;
                        _caregiverCooldown[parentSeat] = 2.0f;
                        mentor.ClearCaregivingPose();
                        return false;
                    }
                    Vector3 teachGoal = approachSpot;
                    if (job.TeachingMode == CareTeachingMode.EncourageCrawling)
                    {
                        Vector3 fwd = driver != null && driver.HasRoot ? driver.GetSpineForwardHorizontal() : Vector3.forward;
                        Vector3 ahead = babyWorld + fwd * 0.85f;
                        ahead.x = Mathf.Clamp(ahead.x, -1.6f, 1.6f);
                        ahead.z = Mathf.Clamp(ahead.z, 0.55f, 2.25f);
                        if (Vector2.Distance(new Vector2(ahead.x, ahead.z), new Vector2(babyWorld.x, babyWorld.z)) > 0.65f)
                            teachGoal = ahead;
                    }
                    else if (job.TeachingMode == CareTeachingMode.AllowRest)
                    {
                        teachGoal = approachSpot + new Vector3(0f, 0f, -0.35f);
                    }

                    goal = teachGoal;
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    float distToTeach = Vector3.Distance(
                        new Vector3(mentor.WorldPosition.x, 0f, mentor.WorldPosition.z),
                        new Vector3(teachGoal.x, 0f, teachGoal.z));
                    bool arrived = distToTeach < 0.25f;
                    bool calmRest = job.TeachingMode == CareTeachingMode.AllowRest;
                    teaching = arrived && !calmRest;
                    mentor.SetCaregivingPose(kneeling: arrived, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = job.Phase;
                    if (arrived && !job.HeardVoice)
                    {
                        TriggerCaregiverSpeechBurst(parentSeat, calmRest ? 0.45f : 0.72f);
                        job.HeardVoice = true;
                    }
                    bool needsCare = infant.NeedsCaregiverAttention;
                    if (arrived && !needsCare)
                        infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, true, true, true, dt * (calmRest ? 0.35f : 0.22f));
                    if (needsCare)
                    {
                        job.ActiveNeed = infant.PrimaryNeed != InfantNeedKind.None ? infant.PrimaryNeed : InfantNeedKind.Lonely;
                        job.DiscomfortAtStart = Mathf.Max(infant.Discomfort, infant.LastDiscomfortPeak);
                        job.Phase = arrived ? CaregivingPhase.KneelingCheck : CaregivingPhase.Approaching;
                        job.PhaseElapsed = 0f;
                    }
                    else if (job.PhaseElapsed >= 2.8f)
                    {
                        string caregiverName = parentSeat == FamilySeats.Father ? "Merlin" : "Marie";
                        string teachLabel = calmRest ? "respectful-quiet-rest-support" : "stage-adaptive-play-and-voice-" + job.TeachingMode;
                        RecordNativeCaregiving(learnerId, parentSeat, caregiverName, InfantNeedKind.None,
                            teachLabel, job.DiscomfortAtStart, infant.Discomfort, job.HeardVoice);
                        ReleaseCareAssignment(parentSeat, "floor activity completed", 2.4f);
                    }
                    break;
                }
            }

            return true;
        }

        void TriggerCaregiverSpeechBurst(int parentSeat, float duration)
        {
            if ((uint)parentSeat >= 2u) return;
            _careSpeechUntil[parentSeat] = _sim.SimSeconds + duration;
            StartBurst(parentSeat, Time.unscaledTime, duration, 2.2f);
        }
    }
}
