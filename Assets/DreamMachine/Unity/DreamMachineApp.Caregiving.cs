using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        struct CareAssignment
        {
            public int InfantSeat; // 2 = Arthur, 3 = Alice, -1 = none
            public CaregivingPhase Phase;
            public float PhaseElapsed;
            public InfantNeedKind ActiveNeed;
            public float DiscomfortAtStart;
            public bool HeardVoice;
            public Vector3 ReturnSpot;
            public bool ReleasedOnReturn;
        }

        readonly CareAssignment[] _careAssignments =
        {
            new CareAssignment { InfantSeat = -1 },
            new CareAssignment { InfantSeat = -1 }
        };
        readonly float[] _caregiverCooldown = new float[2];
        readonly float[] _infantDemoPlayCooldown = new float[2];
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
            for (int p = 0; p < 2; p++)
            {
                _careAssignments[p] = new CareAssignment { InfantSeat = -1, Phase = CaregivingPhase.Idle };
                _caregiverCooldown[p] = 0f;
                _infantDemoPlayCooldown[p] = 1.8f + p * 1.5f;
            }
            _demoCameraOverride = false;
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
                    if (d < 3.6f && Time.unscaledTime < _utteranceEnd[p])
                        caregiverSpeaking = true;
                    if (d < 1.35f && mentor != null && mentor.IsKneelingForInfant)
                        caregiverKneelingNearby = true;
                }

                Vector3 toStim = stimulusPos - babyPos;
                float stimYawRad = Mathf.Atan2(toStim.x, toStim.z) * 0.7f;
                MotorStage stage = _sim.Skeleton != null ? _sim.Skeleton.Walkers[seat].Stage : MotorStage.Lie;
                float skill = _sim.Skeleton != null ? _sim.Skeleton.Walkers[seat].Skill : 0f;

                infant.Step(child.Body, child.State.Emotions, stage, skill,
                    _sim.SimSeconds, dt, night, nearestDist, nearestParent,
                    stimYawRad, caregiverSpeaking, caregiverKneelingNearby, _sim.TickCount, child.Spec.BirthSeed);

                // Gentle natural daytime need emergence during normal real-time play (never harsh, welfare-capped).
                if (!night && !infant.BeingHeld && !infant.NeedsCaregiverAttention && infant.TimeSinceCareSeconds > 14f)
                {
                    if (child.Body.Hunger > 0.36f)
                        infant.ExpressNaturalNeed(InfantNeedKind.Hungry, child.Body, child.State.Emotions, 0.56f);
                    else if (infant.Loneliness > 0.34f)
                        infant.ExpressNaturalNeed(InfantNeedKind.Lonely, child.Body, child.State.Emotions, 0.54f);
                }
            }

            // 2. Assign free parents (Merlin & Marie) to respond physically when Arthur or Alice needs care,
            // or kneel & play/demonstrate when comfortable.
            for (int p = 0; p < 2; p++)
            {
                if (_caregiverCooldown[p] > 0f) _caregiverCooldown[p] -= dt;
                if (_infantDemoPlayCooldown[p] > 0f) _infantDemoPlayCooldown[p] -= dt;
                if (night && _careAssignments[p].Phase != CaregivingPhase.Idle && _careAssignments[p].Phase != CaregivingPhase.ReturningToMat)
                {
                    // Gently finish returning infant before bedtime.
                    _careAssignments[p].Phase = CaregivingPhase.ReturningToMat;
                    _careAssignments[p].PhaseElapsed = 0f;
                    _careAssignments[p].ReleasedOnReturn = false;
                }
            }

            if (night) return;

            // Priority A: Infants actively signaling distress / physiological need (crying, hungry, lonely, startled, tired).
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (infant == null || !infant.NeedsCaregiverAttention) continue;
                if (IsInfantAssignedToAnyParent(seat)) continue;

                int chosenParent = PickAvailableParentForInfant(seat);
                if (chosenParent < 0) continue;

                _careAssignments[chosenParent] = new CareAssignment
                {
                    InfantSeat = seat,
                    Phase = CaregivingPhase.Approaching,
                    PhaseElapsed = 0f,
                    ActiveNeed = infant.PrimaryNeed != InfantNeedKind.None ? infant.PrimaryNeed : InfantNeedKind.Lonely,
                    DiscomfortAtStart = Mathf.Max(infant.Discomfort, infant.LastDiscomfortPeak),
                    HeardVoice = false,
                    ReturnSpot = InfantMatHomePosition(seat),
                    ReleasedOnReturn = false
                };
                infant.CarePhase = CaregivingPhase.Approaching;
            }

            // Priority B: Warm playful parent-infant engagement when an infant is comfortable and awake.
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                int slot = seat - FamilySeats.Son;
                if (_infantDemoPlayCooldown[slot] > 0f) continue;
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (infant == null || infant.BeingHeld || infant.NeedsCaregiverAttention) continue;
                if (IsInfantAssignedToAnyParent(seat)) continue;

                int chosenParent = PickAvailableParentForInfant(seat);
                if (chosenParent < 0) continue;

                _careAssignments[chosenParent] = new CareAssignment
                {
                    InfantSeat = seat,
                    Phase = CaregivingPhase.PlayingDemonstrating,
                    PhaseElapsed = 0f,
                    ActiveNeed = InfantNeedKind.None,
                    DiscomfortAtStart = infant.Discomfort,
                    HeardVoice = false,
                    ReturnSpot = InfantMatHomePosition(seat),
                    ReleasedOnReturn = false
                };
                infant.CarePhase = CaregivingPhase.PlayingDemonstrating;
                _infantDemoPlayCooldown[slot] = 16f;
            }
        }

        bool IsInfantAssignedToAnyParent(int infantSeat)
        {
            for (int p = 0; p < 2; p++)
                if (_careAssignments[p].InfantSeat == infantSeat && _careAssignments[p].Phase != CaregivingPhase.Idle)
                    return true;
            return false;
        }

        int PickAvailableParentForInfant(int infantSeat)
        {
            // Prefer opposite-index or closest free parent so Merlin & Marie share care naturally across Arthur & Alice.
            int preferred = infantSeat == FamilySeats.Son ? FamilySeats.Father : FamilySeats.Mother;
            int alternate = preferred == FamilySeats.Father ? FamilySeats.Mother : FamilySeats.Father;
            if (_careAssignments[preferred].Phase == CaregivingPhase.Idle && _caregiverCooldown[preferred] <= 0f)
                return preferred;
            if (_careAssignments[alternate].Phase == CaregivingPhase.Idle && _caregiverCooldown[alternate] <= 0f)
                return alternate;
            // If an infant is crying and both are merely in casual play, interrupt play immediately to respond!
            for (int p = 0; p < 2; p++)
                if (_careAssignments[p].Phase == CaregivingPhase.PlayingDemonstrating)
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
            Vector3 matSpot = job.ReturnSpot;
            Vector3 babyWorld = driver != null && driver.HasRoot ? driver.WorldPosition : matSpot + Vector3.up * 0.06f;
            // Stand on the SOUTH side of the play mat facing +Z (toward both infant and main living-room camera)
            // so kneading, checking, pickup, cradling, feeding, and facial expressions are clearly visible.
            float sideZ = -0.44f;
            float sideX = job.InfantSeat == FamilySeats.Son ? -0.10f : 0.10f;
            Vector3 approachSpot = new Vector3(matSpot.x + sideX, 0f, matSpot.z + sideZ);
            float distToStand = Vector3.Distance(
                new Vector3(mentor.WorldPosition.x, 0f, mentor.WorldPosition.z),
                new Vector3(approachSpot.x, 0f, approachSpot.z));

            seatedNow = false;
            teaching = false;
            job.PhaseElapsed += dt;

            switch (job.Phase)
            {
                case CaregivingPhase.Approaching:
                    goal = approachSpot;
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = CaregivingPhase.Approaching;
                    if (distToStand < 0.16f || job.PhaseElapsed > 5.0f)
                    {
                        job.Phase = CaregivingPhase.KneelingCheck;
                        job.PhaseElapsed = 0f;
                    }
                    break;

                case CaregivingPhase.KneelingCheck:
                    goal = mentor.WorldPosition;
                    attention = babyWorld + Vector3.up * 0.06f;
                    contact = babyWorld + Vector3.up * 0.04f;
                    mentor.SetCaregivingPose(kneeling: true, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = CaregivingPhase.KneelingCheck;
                    if (!job.HeardVoice)
                    {
                        TriggerCaregiverSpeechBurst(parentSeat, 0.85f);
                        job.HeardVoice = true;
                    }
                    // Begin gentle comfort as parent kneels, speaks softly, and checks the baby.
                    infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, false, true, false, dt * 0.35f);
                    if (job.PhaseElapsed >= 0.85f)
                    {
                        job.Phase = CaregivingPhase.PickingUp;
                        job.PhaseElapsed = 0f;
                    }
                    break;

                case CaregivingPhase.PickingUp:
                {
                    goal = mentor.WorldPosition;
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    bool stillKneeling = job.PhaseElapsed < 0.42f;
                    mentor.SetCaregivingPose(kneeling: stillKneeling, holding: true, rocking: false, feeding: false, babyWorld);
                    infant.BeingHeld = true;
                    infant.HeldBySeat = parentSeat;
                    infant.HeadSupported = true;
                    infant.CarePhase = CaregivingPhase.PickingUp;
                    if (driver != null)
                        driver.SetCaregiverHold(true, mentor.InfantCradleWorldPos, mentor.InfantHeadSupportWorldPos, mentor.InfantCradleWorldRot, headSupported: true);
                    infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, true, true, true, dt * 0.65f);
                    if (job.PhaseElapsed >= 0.95f)
                    {
                        job.Phase = job.ActiveNeed == InfantNeedKind.Hungry
                            ? CaregivingPhase.Feeding
                            : CaregivingPhase.SoothingRocking;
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
                    // Stand calmly beside the play mat facing forward while cradling, rocking, feeding, and soothing!
                    goal = mentor.WorldPosition;
                    attention = mentor.WorldPosition + new Vector3(0f, 1.05f, 1.2f);
                    contact = null;
                    mentor.SetCaregivingPose(kneeling: false, holding: true, rocking: true, feeding: isFeeding, mentor.InfantCradleWorldPos);
                    infant.BeingHeld = true;
                    infant.HeldBySeat = parentSeat;
                    infant.HeadSupported = true;
                    infant.CarePhase = job.Phase;
                    if (driver != null)
                        driver.SetCaregiverHold(true, mentor.InfantCradleWorldPos, mentor.InfantHeadSupportWorldPos, mentor.InfantCradleWorldRot, headSupported: true);
                    infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat,
                        feeding: isFeeding, soothing: true, speaking: true, headSupported: true, dt);

                    if ((int)(job.PhaseElapsed * 10f) == 14)
                        TriggerCaregiverSpeechBurst(parentSeat, 0.75f);

                    bool settled = job.PhaseElapsed >= 1.9f && infant.Discomfort < 0.24f && (!isFeeding || child.Body.Hunger < 0.25f);
                    if (settled || job.PhaseElapsed >= 3.2f)
                    {
                        job.Phase = CaregivingPhase.ReturningToMat;
                        job.PhaseElapsed = 0f;
                        job.ReleasedOnReturn = false;
                    }
                    break;
                }

                case CaregivingPhase.ReturningToMat:
                {
                    goal = approachSpot;
                    attention = matSpot + Vector3.up * 0.08f;
                    contact = null;
                    infant.CarePhase = CaregivingPhase.ReturningToMat;
                    if (!job.ReleasedOnReturn)
                    {
                        // Kneel down safely to lower the infant gently back onto the play mat before releasing!
                        mentor.SetCaregivingPose(kneeling: true, holding: true, rocking: false, feeding: false, matSpot);
                        Vector3 lowerPos = Vector3.Lerp(mentor.InfantCradleWorldPos, matSpot + Vector3.up * 0.075f, Mathf.Clamp01(job.PhaseElapsed / 0.58f));
                        Vector3 lowerHead = Vector3.Lerp(mentor.InfantHeadSupportWorldPos, matSpot + new Vector3(0f, 0.08f, -0.20f), Mathf.Clamp01(job.PhaseElapsed / 0.58f));
                        Quaternion lowerRot = Quaternion.Slerp(mentor.InfantCradleWorldRot, Quaternion.Euler(-88f, 0f, 0f), Mathf.Clamp01(job.PhaseElapsed / 0.58f));
                        if (driver != null)
                            driver.SetCaregiverHold(true, lowerPos, lowerHead, lowerRot, headSupported: true);
                        if (job.PhaseElapsed >= 0.62f)
                        {
                            job.ReleasedOnReturn = true;
                            infant.BeingHeld = false;
                            infant.HeldBySeat = -1;
                            infant.HeadSupported = false;
                            if (driver != null)
                                driver.SetCaregiverHold(false, lowerPos, lowerHead, lowerRot, headSupported: false);
                        }
                    }
                    else
                    {
                        // Stand smoothly back up after safely placing infant on the mat.
                        mentor.SetCaregivingPose(kneeling: false, holding: false, rocking: false, feeding: false, matSpot);
                        if (job.PhaseElapsed >= 1.15f)
                        {
                            string caregiverName = parentSeat == FamilySeats.Father ? "Merlin" : "Marie";
                            string careAction = job.ActiveNeed == InfantNeedKind.Hungry ? "feeding-and-cradling" : "holding-and-soothing";
                            _sim.RecordCaregivingExperience(learnerId, parentSeat, caregiverName, job.ActiveNeed, careAction,
                                job.DiscomfortAtStart, infant.Discomfort, job.HeardVoice, heldWithHeadSupport: true);
                            infant.CarePhase = CaregivingPhase.Idle;
                            job.Phase = CaregivingPhase.Idle;
                            job.InfantSeat = -1;
                            _caregiverCooldown[parentSeat] = 1.6f;
                            mentor.ClearCaregivingPose();
                        }
                    }
                    break;
                }

                case CaregivingPhase.PlayingDemonstrating:
                {
                    goal = approachSpot;
                    attention = babyWorld + Vector3.up * 0.08f;
                    contact = null;
                    bool arrived = distToStand < 0.22f;
                    teaching = arrived;
                    mentor.SetCaregivingPose(kneeling: arrived, holding: false, rocking: false, feeding: false, babyWorld);
                    infant.CarePhase = CaregivingPhase.PlayingDemonstrating;
                    if (arrived && !job.HeardVoice)
                    {
                        TriggerCaregiverSpeechBurst(parentSeat, 0.70f);
                        job.HeardVoice = true;
                    }
                    if (arrived)
                        infant.ApplyCareRelief(child.Body, child.State.Emotions, parentSeat, false, true, true, true, dt * 0.25f);
                    if (infant.NeedsCaregiverAttention)
                    {
                        // Transition seamlessly into physical comforting if the baby becomes uncomfortable!
                        job.ActiveNeed = infant.PrimaryNeed != InfantNeedKind.None ? infant.PrimaryNeed : InfantNeedKind.Lonely;
                        job.DiscomfortAtStart = infant.Discomfort;
                        job.Phase = arrived ? CaregivingPhase.KneelingCheck : CaregivingPhase.Approaching;
                        job.PhaseElapsed = 0f;
                    }
                    else if (job.PhaseElapsed >= 2.8f)
                    {
                        string caregiverName = parentSeat == FamilySeats.Father ? "Merlin" : "Marie";
                        _sim.RecordCaregivingExperience(learnerId, parentSeat, caregiverName, InfantNeedKind.None,
                            "playful-interaction-and-voice", job.DiscomfortAtStart, infant.Discomfort, job.HeardVoice, heldWithHeadSupport: true);
                        infant.CarePhase = CaregivingPhase.Idle;
                        job.Phase = CaregivingPhase.Idle;
                        job.InfantSeat = -1;
                        _caregiverCooldown[parentSeat] = 3.0f;
                        mentor.ClearCaregivingPose();
                    }
                    break;
                }
            }

            return true;
        }

        void TriggerCaregiverSpeechBurst(int parentSeat, float duration)
        {
            if ((uint)parentSeat >= 2u) return;
            float now = Time.unscaledTime;
            StartBurst(parentSeat, now, duration, 2.2f);
        }
    }
}
