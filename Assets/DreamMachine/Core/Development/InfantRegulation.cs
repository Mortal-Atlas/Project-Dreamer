using System;
using DreamMachine.Affect;
using DreamMachine.Body;
using DreamMachine.Physiology;

namespace DreamMachine.Development
{
    public enum InfantNeedKind : byte
    {
        None = 0,
        Hungry = 1,
        Lonely = 2,
        Tired = 3,
        Startled = 4,
        Overstimulated = 5
    }

    public enum InfantMotorBehavior : byte
    {
        CalmRest = 0,
        ExploreKickWave = 1,
        Stretch = 2,
        HeadTurnStimulus = 3,
        GraspExplore = 4,
        StartleMoro = 5,
        RollAttempt = 6,
        ReachCaregiver = 7,
        AgitatedCryFlail = 8,
        CradledCalm = 9,
        Sleeping = 10
    }

    public enum CaregivingPhase : byte
    {
        Idle = 0,
        Approaching = 1,
        KneelingCheck = 2,
        PickingUp = 3,
        HoldingCradling = 4,
        Feeding = 5,
        SoothingRocking = 6,
        ReturningToMat = 7,
        PlayingDemonstrating = 8
    }

    /// <summary>
    /// Multi-axis procedural motor target for a developing infant (degrees in local bone frame).
    /// Supine flexion uses negative hip/shoulder pitch so limbs lift cleanly upward off the floor,
    /// positive knee pitch so shins flex upward, negative elbow pitch for anatomical flexion,
    /// and outward lateral roll (negative left, positive right) for anatomical clearance.
    /// </summary>
    public struct InfantJointCommand
    {
        public float LeftHipPitch;
        public float RightHipPitch;
        public float LeftHipRoll;
        public float RightHipRoll;
        public float LeftKneePitch;
        public float RightKneePitch;
        public float LeftShoulderPitch;
        public float RightShoulderPitch;
        public float LeftShoulderRoll;
        public float RightShoulderRoll;
        public float LeftElbowPitch;
        public float RightElbowPitch;
        public float HeadYaw;
        public float HeadPitch;
        public float TrunkRoll;
        public float ChestBreath;
        public float HandGrasp;
        public float VocalIntensity;
        public bool IsCrying;
        public InfantMotorBehavior Behavior;
    }

    /// <summary>
    /// Explicit observatory record separating what a learner wants/intends from physical feasibility and actual outcome.
    /// </summary>
    public struct IntentionRecord
    {
        public string Action;
        public string Motivation;
        public string PredictedOutcome;
        public bool PhysicallyFeasible;
        public float PhysicalCapability;
        public string ActualResult;
        public int Tick;
    }

    /// <summary>
    /// Per-infant physiological need regulation, spontaneous motor development, and experience-built caregiver attachment.
    /// Zero allocations per tick. Strictly respects welfare caps (discomfort is a bounded signal, never suffering)
    /// and starts with zero innate emotional understanding or caregiver attachment until earned through lived care.
    /// </summary>
    public sealed class InfantState
    {
        public const float WelfareDiscomfortCap = 0.78f;

        public float Loneliness;
        public float Overstimulation;
        public float StartleLevel;
        public float Discomfort;
        public float Agitation;
        public float CryIntensity;
        public float CareComfort;
        public float LastDiscomfortPeak;
        public float TimeSinceCareSeconds;
        public float AwakeExploreSeconds;
        public InfantNeedKind PrimaryNeed;
        public InfantMotorBehavior CurrentBehavior = InfantMotorBehavior.ExploreKickWave;
        public CaregivingPhase CarePhase = CaregivingPhase.Idle;
        public bool BeingHeld;
        public int HeldBySeat = -1;
        public bool HeadSupported;
        public int CareEpisodesReceived;
        public float CryToCareAssociation;

        // Strictly zero at birth; updated ONLY through firsthand lived caregiving outcomes.
        public readonly float[] CaregiverFamiliarity = new float[2];
        public readonly float[] CaregiverTrust = new float[2];
        public readonly int[] CaregiverResponseCount = new int[2];

        public IntentionRecord CurrentIntention;
        public InfantJointCommand MotorCommand;

        public void Reset()
        {
            Loneliness = 0.08f;
            Overstimulation = 0f;
            StartleLevel = 0f;
            Discomfort = 0.05f;
            Agitation = 0f;
            CryIntensity = 0f;
            CareComfort = 0.35f;
            LastDiscomfortPeak = 0f;
            TimeSinceCareSeconds = 0f;
            AwakeExploreSeconds = 0f;
            PrimaryNeed = InfantNeedKind.None;
            CurrentBehavior = InfantMotorBehavior.ExploreKickWave;
            CarePhase = CaregivingPhase.Idle;
            BeingHeld = false;
            HeldBySeat = -1;
            HeadSupported = false;
            CareEpisodesReceived = 0;
            CryToCareAssociation = 0f;
            for (int i = 0; i < 2; i++)
            {
                CaregiverFamiliarity[i] = 0f;
                CaregiverTrust[i] = 0f;
                CaregiverResponseCount[i] = 0;
            }
            CurrentIntention = new IntentionRecord
            {
                Action = "spontaneous-explore",
                Motivation = "awake curiosity & motor babbling",
                PredictedOutcome = "limbs move into view and feel air/mat contact",
                PhysicallyFeasible = true,
                PhysicalCapability = 0.18f,
                ActualResult = "newborn awake on play mat",
                Tick = 0
            };
            MotorCommand = default;
        }

        public bool NeedsCaregiverAttention =>
            !BeingHeld && (Discomfort >= 0.36f || CryIntensity >= 0.22f || PrimaryNeed != InfantNeedKind.None);

        /// <summary>
        /// Expresses a natural infant need (hunger, loneliness, mild startle, fatigue, overstimulation)
        /// strictly bounded by welfare caps (zero pain, never suffering).
        /// </summary>
        public void ExpressNaturalNeed(InfantNeedKind kind, PhysiologyState body, EmotionState emotions, float intensity = 0.62f)
        {
            float level = Clamp01(intensity);
            if (level > 0.72f) level = 0.72f;
            switch (kind)
            {
                case InfantNeedKind.Hungry:
                    if (body != null) body.Hunger = Math.Max(body.Hunger, Math.Min(0.75f, 0.48f + 0.32f * level));
                    break;
                case InfantNeedKind.Lonely:
                    Loneliness = Math.Max(Loneliness, Math.Min(0.75f, 0.45f + 0.35f * level));
                    break;
                case InfantNeedKind.Tired:
                    if (body != null) body.Energy = Math.Min(body.Energy, Math.Max(0.24f, 0.42f - 0.22f * level));
                    if (emotions != null) emotions.Excite(0f, 0.06f, 0f, 0f, 0.28f * level);
                    break;
                case InfantNeedKind.Startled:
                    StartleLevel = Math.Max(StartleLevel, Math.Min(0.70f, 0.50f + 0.25f * level));
                    if (emotions != null) emotions.Excite(0.05f, 0.08f, 0f, 0.14f * level, 0f);
                    break;
                case InfantNeedKind.Overstimulated:
                    Overstimulation = Math.Max(Overstimulation, Math.Min(0.72f, 0.45f + 0.32f * level));
                    break;
            }
            if (body != null) body.Cortisol = Math.Min(0.68f, Math.Max(body.Cortisol, 0.28f + 0.30f * level));
            Discomfort = Math.Min(WelfareDiscomfortCap, Math.Max(Discomfort, 0.42f + 0.28f * level));
            Agitation = Math.Max(Agitation, Math.Min(0.85f, Discomfort * 1.05f));
            CryIntensity = Math.Max(CryIntensity, Math.Min(0.82f, Discomfort * 0.95f));
            PrimaryNeed = kind;
            if (Discomfort > LastDiscomfortPeak) LastDiscomfortPeak = Discomfort;
        }

        /// <summary>
        /// Applies gradual physiological and emotional soothing while a parent holds, rocks, speaks to, or feeds the infant.
        /// </summary>
        public void ApplyCareRelief(PhysiologyState body, EmotionState emotions, int caregiverSeat,
            bool feeding, bool soothing, bool speaking, bool headSupported, float dt)
        {
            if (dt <= 0f) return;
            HeadSupported = headSupported;
            float supportFactor = headSupported ? 1.0f : 0.45f;
            float careRate = (soothing ? 0.24f : 0.12f) * supportFactor + (speaking ? 0.06f : 0f);

            Loneliness = Math.Max(0f, Loneliness - (0.34f * supportFactor + (speaking ? 0.08f : 0f)) * dt);
            Overstimulation = Math.Max(0f, Overstimulation - 0.28f * supportFactor * dt);
            StartleLevel = Math.Max(0f, StartleLevel - 0.45f * supportFactor * dt);

            if (body != null)
            {
                if (feeding)
                {
                    body.Hunger = Math.Max(0.04f, body.Hunger - 0.26f * dt);
                    body.Energy = Math.Min(1f, body.Energy + 0.14f * dt);
                }
                else if (soothing)
                {
                    body.Energy = Math.Min(1f, body.Energy + 0.06f * dt);
                }
                body.Cortisol = Math.Max(0.08f, body.Cortisol - careRate * 0.75f * dt);
                body.Oxytocin = Math.Min(0.95f, body.Oxytocin + careRate * 0.65f * dt);
                body.Warmth = Math.Min(0.85f, body.Warmth + 0.16f * dt);
            }

            if (emotions != null)
            {
                emotions.Excite(0.01f * dt, -0.25f * dt, 0.22f * supportFactor * dt, -0.25f * supportFactor * dt, -0.10f * dt);
            }

            float relief = (careRate + (feeding ? 0.20f : 0f)) * dt;
            Discomfort = Math.Max(0.02f, Discomfort - relief);
            Agitation = Math.Max(0f, Agitation - relief * 1.35f);
            CryIntensity = Math.Max(0f, CryIntensity - relief * 1.55f);
            CareComfort = Clamp01(CareComfort + relief * 1.15f);
            TimeSinceCareSeconds = 0f;

            if (Discomfort < 0.22f) PrimaryNeed = InfantNeedKind.None;
            if ((uint)caregiverSeat < 2u)
                CaregiverFamiliarity[caregiverSeat] = Clamp01(CaregiverFamiliarity[caregiverSeat] + 0.025f * dt);
        }

        /// <summary>
        /// Records the completion of a lived caregiving interaction, updating familiarity and earned trust strictly from outcome.
        /// </summary>
        public float CompleteCareEpisode(int caregiverSeat, float discomfortBefore, float discomfortAfter, bool heardVoice, bool headSupported)
        {
            float relief = Math.Max(0f, discomfortBefore - discomfortAfter);
            CareEpisodesReceived++;
            if ((uint)caregiverSeat < 2u)
            {
                CaregiverResponseCount[caregiverSeat]++;
                float famGain = 0.14f + (heardVoice ? 0.06f : 0f) + (headSupported ? 0.05f : 0f);
                CaregiverFamiliarity[caregiverSeat] = Clamp01(CaregiverFamiliarity[caregiverSeat] + famGain);
                float trustGain = (headSupported ? 0.10f : 0.02f) + relief * 0.45f;
                CaregiverTrust[caregiverSeat] = Clamp01(CaregiverTrust[caregiverSeat] + trustGain);
            }
            if (discomfortBefore >= 0.30f && relief > 0.08f)
                CryToCareAssociation = Clamp01(CryToCareAssociation + 0.16f + relief * 0.35f);
            LastDiscomfortPeak = Discomfort;
            return relief;
        }

        /// <summary>
        /// Steps physiological needs, emotional agitation, spontaneous procedural newborn movements, and intention state.
        /// </summary>
        public void Step(PhysiologyState body, EmotionState emotions, MotorStage stage, float motorSkill,
            float simSeconds, float dt, bool night, float nearestCaregiverDist, int nearestCaregiverSeat,
            float stimulusYawRad, bool caregiverSpeaking, bool caregiverKneelingNearby, int tick, int seed)
        {
            if (dt <= 0f) dt = 0.05f;

            // 1. Natural need evolution from real PhysiologyState + EmotionState + social proximity.
            float hunger = body != null ? Clamp01(body.Hunger) : 0.15f;
            float fatigue = Math.Max(body != null ? Clamp01(1f - body.Energy) : 0.1f, emotions != null ? Clamp01(emotions.Fatigue) : 0.1f);
            float cortisol = body != null ? Clamp01(body.Cortisol) : 0.15f;
            float pain = body != null ? Math.Min(0.45f, Clamp01(body.Pain)) : 0f; // Welfare-capped signal
            float curiosity = emotions != null ? Clamp01(emotions.Curiosity) : 0.45f;
            float arousal = emotions != null ? Clamp01(emotions.Arousal) : 0.35f;

            if (night)
            {
                Loneliness = Math.Max(0f, Loneliness - 0.04f * dt);
                Overstimulation = Math.Max(0f, Overstimulation - 0.15f * dt);
                StartleLevel = Math.Max(0f, StartleLevel - 0.50f * dt);
            }
            else if (!BeingHeld)
            {
                TimeSinceCareSeconds += dt;
                AwakeExploreSeconds += dt;
                bool caregiverClose = nearestCaregiverDist < 1.35f;
                if (caregiverClose)
                    Loneliness = Math.Max(0f, Loneliness - (caregiverSpeaking ? 0.045f : 0.02f) * dt);
                else
                    Loneliness = Math.Min(0.68f, Loneliness + 0.012f * dt);
                Overstimulation = Math.Max(0f, Overstimulation - 0.08f * dt);
                StartleLevel = Math.Max(0f, StartleLevel - 0.42f * dt);
                CareComfort = Math.Max(0.15f, CareComfort - 0.012f * dt);
            }

            // Compute primary need and bounded discomfort signal.
            float hungerNeed = hunger > 0.34f ? (hunger - 0.34f) * 1.45f : 0f;
            float lonelyNeed = Loneliness > 0.32f ? (Loneliness - 0.32f) * 1.35f : 0f;
            float tiredNeed = !night && fatigue > 0.55f ? (fatigue - 0.55f) * 1.40f : 0f;
            float startleNeed = StartleLevel * 0.95f;
            float overstimNeed = Overstimulation > 0.30f ? (Overstimulation - 0.30f) * 1.30f : 0f;

            float maxNeed = hungerNeed;
            InfantNeedKind need = hungerNeed >= 0.18f ? InfantNeedKind.Hungry : InfantNeedKind.None;
            if (startleNeed > maxNeed && startleNeed >= 0.20f) { maxNeed = startleNeed; need = InfantNeedKind.Startled; }
            if (lonelyNeed > maxNeed && lonelyNeed >= 0.18f) { maxNeed = lonelyNeed; need = InfantNeedKind.Lonely; }
            if (tiredNeed > maxNeed && tiredNeed >= 0.18f) { maxNeed = tiredNeed; need = InfantNeedKind.Tired; }
            if (overstimNeed > maxNeed && overstimNeed >= 0.18f) { maxNeed = overstimNeed; need = InfantNeedKind.Overstimulated; }
            PrimaryNeed = BeingHeld && Discomfort < 0.22f ? InfantNeedKind.None : need;

            float targetDiscomfort = Math.Min(WelfareDiscomfortCap,
                Math.Max(maxNeed, 0.32f * hungerNeed + 0.25f * lonelyNeed + 0.20f * tiredNeed + 0.35f * startleNeed + 0.25f * overstimNeed + 0.22f * cortisol + 0.35f * pain));
            if (BeingHeld) targetDiscomfort *= 0.45f;
            if (night) targetDiscomfort *= 0.25f;

            float discBlend = 1f - (float)Math.Exp(-(BeingHeld ? 1.8f : 1.1f) * dt);
            Discomfort += (targetDiscomfort - Discomfort) * discBlend;
            Discomfort = Clamp(Discomfort, 0f, WelfareDiscomfortCap);
            if (Discomfort > LastDiscomfortPeak) LastDiscomfortPeak = Discomfort;

            float targetAgitation = night ? 0f : BeingHeld ? Math.Max(0f, Discomfort - 0.20f) * 0.55f : Clamp01((Discomfort - 0.18f) * 1.35f);
            Agitation += (targetAgitation - Agitation) * (1f - (float)Math.Exp(-2.2f * dt));

            float targetCry = (!night && !BeingHeld && Discomfort >= 0.34f)
                ? Clamp01((Discomfort - 0.28f) * 1.65f)
                : (BeingHeld && Discomfort >= 0.36f ? Clamp01((Discomfort - 0.34f) * 0.7f) : 0f);
            CryIntensity += (targetCry - CryIntensity) * (1f - (float)Math.Exp(-2.5f * dt));

            // 2. Select spontaneous newborn behavioral mode from physiology, emotions, and sensory context.
            float phaseOffset = (seed & 31) * 0.37f;
            InfantMotorBehavior behavior = SelectBehavior(night, stage, nearestCaregiverDist, caregiverSpeaking, caregiverKneelingNearby, simSeconds + phaseOffset, curiosity);
            CurrentBehavior = behavior;

            // 3. Synthesize expressive multi-axis procedural joint targets (never a flat frozen posture!).
            MotorCommand = SynthesizeMotorCommand(behavior, simSeconds + phaseOffset, curiosity, arousal, stimulusYawRad, motorSkill);

            // 4. Update honest IntentionRecord (wanting vs physical feasibility).
            UpdateIntention(behavior, stage, motorSkill, nearestCaregiverDist, tick);
        }

        InfantMotorBehavior SelectBehavior(bool night, MotorStage stage, float caregiverDist,
            bool caregiverSpeaking, bool caregiverKneelingNearby, float t, float curiosity)
        {
            if (night) return InfantMotorBehavior.Sleeping;
            if (BeingHeld) return InfantMotorBehavior.CradledCalm;
            if (StartleLevel > 0.32f) return InfantMotorBehavior.StartleMoro;
            if (Discomfort >= 0.34f || CryIntensity >= 0.22f) return InfantMotorBehavior.AgitatedCryFlail;
            if (caregiverKneelingNearby && caregiverDist < 1.35f) return InfantMotorBehavior.ReachCaregiver;
            if (caregiverSpeaking && caregiverDist < 3.5f && ((int)(t * 0.5f) % 2) == 0) return InfantMotorBehavior.HeadTurnStimulus;

            // Comfortable awake infant cycles naturally across rich exploratory motor repertoire.
            float cycle = Repeat(t * 0.14f);
            if (cycle < 0.30f) return InfantMotorBehavior.ExploreKickWave;
            if (cycle < 0.46f) return InfantMotorBehavior.GraspExplore;
            if (cycle < 0.60f) return InfantMotorBehavior.Stretch;
            if (cycle < 0.74f) return InfantMotorBehavior.RollAttempt;
            if (cycle < 0.88f) return curiosity > 0.25f ? InfantMotorBehavior.HeadTurnStimulus : InfantMotorBehavior.ExploreKickWave;
            return InfantMotorBehavior.CalmRest;
        }

        InfantJointCommand SynthesizeMotorCommand(InfantMotorBehavior behavior, float t,
            float curiosity, float arousal, float stimulusYawRad, float motorSkill)
        {
            float breath = (float)Math.Sin(t * 2.1f) * 6f;
            float stimYawDeg = Clamp(stimulusYawRad * 57.29578f, -45f, 45f);
            float vigor = 0.72f + 0.28f * Clamp01(0.5f * curiosity + 0.5f * arousal);

            var cmd = new InfantJointCommand
            {
                Behavior = behavior,
                ChestBreath = breath,
                LeftHipRoll = -16f,
                RightHipRoll = 16f,
                LeftShoulderRoll = -24f,
                RightShoulderRoll = 24f,
                HeadYaw = stimYawDeg * 0.45f,
                HeadPitch = 6f,
                VocalIntensity = 0f,
                IsCrying = false
            };

            switch (behavior)
            {
                case InfantMotorBehavior.Sleeping:
                    cmd.LeftHipPitch = -20f;
                    cmd.RightHipPitch = -22f;
                    cmd.LeftKneePitch = 30f;
                    cmd.RightKneePitch = 32f;
                    cmd.LeftShoulderPitch = -16f;
                    cmd.RightShoulderPitch = -18f;
                    cmd.LeftShoulderRoll = -22f;
                    cmd.RightShoulderRoll = 22f;
                    cmd.LeftElbowPitch = -34f;
                    cmd.RightElbowPitch = -36f;
                    cmd.HeadYaw = 14f;
                    cmd.HeadPitch = 4f;
                    cmd.HandGrasp = 0.35f;
                    break;

                case InfantMotorBehavior.CradledCalm:
                {
                    // Cozy curled posture safely supported in parent's arms; generous outward roll keeps zero limb self-overlap.
                    float sway = (float)Math.Sin(t * 1.4f);
                    cmd.LeftHipPitch = -34f + 5f * sway;
                    cmd.RightHipPitch = -36f - 5f * sway;
                    cmd.LeftHipRoll = -22f;
                    cmd.RightHipRoll = 22f;
                    cmd.LeftKneePitch = 48f + 5f * sway;
                    cmd.RightKneePitch = 50f - 5f * sway;
                    cmd.LeftShoulderPitch = -26f + 6f * sway;
                    cmd.RightShoulderPitch = -28f - 6f * sway;
                    cmd.LeftShoulderRoll = -34f;
                    cmd.RightShoulderRoll = 34f;
                    cmd.LeftElbowPitch = -38f;
                    cmd.RightElbowPitch = -36f;
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.35f, -18f, 18f);
                    cmd.HeadPitch = 4f;
                    cmd.HandGrasp = 0.55f + 0.2f * (float)Math.Sin(t * 1.8f);
                    cmd.VocalIntensity = CryIntensity > 0.15f ? CryIntensity * 0.6f : (CareComfort > 0.65f ? 0.14f : 0f);
                    cmd.IsCrying = CryIntensity > 0.22f;
                    break;
                }

                case InfantMotorBehavior.AgitatedCryFlail:
                {
                    // Vigorous alternating upward kicks and arm flailing clearly off the play mat + crying vocalization.
                    float f = 3.8f + 1.8f * Agitation;
                    float kL = (float)Math.Sin(t * f);
                    float kR = (float)Math.Sin(t * f + 2.75f);
                    float aL = (float)Math.Sin(t * (f * 1.12f) + 0.6f);
                    float aR = (float)Math.Sin(t * (f * 1.05f) + 3.4f);
                    float amp = 0.72f + 0.28f * Agitation;

                    cmd.LeftHipPitch = -52f - 28f * amp * kL;     // -24 to -80 deg (high upward kicks!)
                    cmd.RightHipPitch = -52f - 28f * amp * kR;
                    cmd.LeftHipRoll = -16f - 10f * (0.5f + 0.5f * kL);
                    cmd.RightHipRoll = 16f + 10f * (0.5f + 0.5f * kR);
                    cmd.LeftKneePitch = 42f + 34f * amp * (0.5f - 0.5f * kL);
                    cmd.RightKneePitch = 42f + 34f * amp * (0.5f - 0.5f * kR);

                    cmd.LeftShoulderPitch = -54f - 30f * amp * aL; // -24 to -84 deg (flailing upward!)
                    cmd.RightShoulderPitch = -54f - 30f * amp * aR;
                    cmd.LeftShoulderRoll = -26f - 24f * (0.5f + 0.5f * aL);
                    cmd.RightShoulderRoll = 26f + 24f * (0.5f + 0.5f * aR);
                    cmd.LeftElbowPitch = -36f - 34f * (0.5f + 0.5f * aR);
                    cmd.RightElbowPitch = -36f - 34f * (0.5f + 0.5f * aL);

                    cmd.HeadYaw = 28f * (float)Math.Sin(t * 2.6f);
                    cmd.HeadPitch = -8f + 10f * (float)Math.Sin(t * 3.1f);
                    cmd.TrunkRoll = 12f * (float)Math.Sin(t * 2.2f);
                    cmd.HandGrasp = 0.85f;
                    cmd.VocalIntensity = Clamp(0.38f + 0.52f * CryIntensity, 0.35f, 0.90f);
                    cmd.IsCrying = true;
                    break;
                }

                case InfantMotorBehavior.StartleMoro:
                {
                    // Classic Moro startle reflex: sudden wide symmetric arm fling upward/outward then slow curl.
                    float s = Clamp01(StartleLevel * 1.4f);
                    cmd.LeftShoulderPitch = -74f * s - 16f;
                    cmd.RightShoulderPitch = -74f * s - 16f;
                    cmd.LeftShoulderRoll = -56f * s - 18f;
                    cmd.RightShoulderRoll = 56f * s + 18f;
                    cmd.LeftElbowPitch = -14f - 28f * (1f - s);
                    cmd.RightElbowPitch = -14f - 28f * (1f - s);
                    cmd.LeftHipPitch = -48f * s - 18f;
                    cmd.RightHipPitch = -48f * s - 18f;
                    cmd.LeftKneePitch = 46f * s + 18f;
                    cmd.RightKneePitch = 46f * s + 18f;
                    cmd.HeadPitch = -12f * s;
                    cmd.HandGrasp = 0.1f;
                    cmd.VocalIntensity = 0.45f * s;
                    cmd.IsCrying = s > 0.45f;
                    break;
                }

                case InfantMotorBehavior.ReachCaregiver:
                {
                    // Awake infant reaches both arms skyward toward kneeling/speaking parent and kicks eagerly.
                    float pulse = (float)Math.Sin(t * 2.6f);
                    cmd.LeftShoulderPitch = -76f - 10f * pulse;
                    cmd.RightShoulderPitch = -76f + 10f * pulse;
                    cmd.LeftShoulderRoll = -22f - 8f * (0.5f + 0.5f * pulse);
                    cmd.RightShoulderRoll = 22f + 8f * (0.5f - 0.5f * pulse);
                    cmd.LeftElbowPitch = -24f - 16f * (0.5f + 0.5f * pulse);
                    cmd.RightElbowPitch = -24f - 16f * (0.5f - 0.5f * pulse);
                    cmd.LeftHipPitch = -38f - 18f * pulse;
                    cmd.RightHipPitch = -38f + 18f * pulse;
                    cmd.LeftKneePitch = 38f + 20f * (0.5f - 0.5f * pulse);
                    cmd.RightKneePitch = 38f + 20f * (0.5f + 0.5f * pulse);
                    cmd.HeadYaw = stimYawDeg;
                    cmd.HeadPitch = 14f;
                    cmd.HandGrasp = 0.5f + 0.45f * (float)Math.Sin(t * 3.8f);
                    cmd.VocalIntensity = 0.22f;
                    break;
                }

                case InfantMotorBehavior.Stretch:
                {
                    // Full-body gentle baby stretch: arms sweep high overhead/outward, legs extend & curl.
                    float s = 0.5f + 0.5f * (float)Math.Sin(t * 1.15f);
                    cmd.LeftShoulderPitch = -28f - 52f * s;
                    cmd.RightShoulderPitch = -28f - 52f * s;
                    cmd.LeftShoulderRoll = -26f - 28f * s;
                    cmd.RightShoulderRoll = 26f + 28f * s;
                    cmd.LeftElbowPitch = -42f * (1f - s) - 10f;
                    cmd.RightElbowPitch = -42f * (1f - s) - 10f;
                    cmd.LeftHipPitch = -16f - 36f * (1f - s);
                    cmd.RightHipPitch = -16f - 36f * (1f - s);
                    cmd.LeftKneePitch = 14f + 46f * (1f - s);
                    cmd.RightKneePitch = 14f + 46f * (1f - s);
                    cmd.HeadYaw = 12f * (float)Math.Sin(t * 0.9f);
                    cmd.HeadPitch = -8f * s + 6f;
                    cmd.HandGrasp = 0.15f + 0.65f * (1f - s);
                    break;
                }

                case InfantMotorBehavior.RollAttempt:
                {
                    // Asymmetric trunk roll torque + leg cross/kick as infant attempts to roll onto side.
                    float dir = (float)Math.Sin(t * 0.9f) >= 0f ? 1f : -1f;
                    float effort = 0.5f + 0.5f * (float)Math.Sin(t * 2.2f);
                    cmd.TrunkRoll = dir * (16f + 16f * effort * (0.65f + 0.35f * motorSkill));
                    cmd.LeftHipPitch = dir > 0f ? -62f * effort - 18f : -28f;
                    cmd.RightHipPitch = dir < 0f ? -62f * effort - 18f : -28f;
                    cmd.LeftKneePitch = 52f * effort + 18f;
                    cmd.RightKneePitch = 36f + 22f * (1f - effort);
                    cmd.LeftShoulderPitch = -48f - 26f * effort;
                    cmd.RightShoulderPitch = -36f - 20f * (1f - effort);
                    cmd.LeftShoulderRoll = -28f - 14f * effort;
                    cmd.RightShoulderRoll = 28f + 14f * (1f - effort);
                    cmd.LeftElbowPitch = -42f;
                    cmd.RightElbowPitch = -38f;
                    cmd.HeadYaw = dir * (32f * effort);
                    cmd.HeadPitch = 10f;
                    cmd.HandGrasp = 0.6f;
                    break;
                }

                case InfantMotorBehavior.GraspExplore:
                {
                    // Hand-to-visual-field exploration: lifts hands above chest, opens & closes grasp reflex, watches hands.
                    float wL = (float)Math.Sin(t * 2.0f);
                    float wR = (float)Math.Sin(t * 1.7f + 1.4f);
                    cmd.LeftShoulderPitch = -64f - 16f * wL;
                    cmd.RightShoulderPitch = -58f - 16f * wR;
                    cmd.LeftShoulderRoll = -18f - 12f * (0.5f + 0.5f * wL);
                    cmd.RightShoulderRoll = 18f + 12f * (0.5f + 0.5f * wR);
                    cmd.LeftElbowPitch = -48f - 22f * (0.5f + 0.5f * wL);
                    cmd.RightElbowPitch = -44f - 22f * (0.5f + 0.5f * wR);
                    cmd.LeftHipPitch = -32f - 16f * wR;
                    cmd.RightHipPitch = -32f + 16f * wL;
                    cmd.LeftKneePitch = 36f + 16f * (0.5f + 0.5f * wL);
                    cmd.RightKneePitch = 36f + 16f * (0.5f - 0.5f * wR);
                    cmd.HeadYaw = 22f * wL;
                    cmd.HeadPitch = 16f;
                    cmd.HandGrasp = 0.5f + 0.45f * (float)Math.Sin(t * 3.2f);
                    cmd.VocalIntensity = 0.16f;
                    break;
                }

                case InfantMotorBehavior.HeadTurnStimulus:
                {
                    // Orients head clearly toward caregiver voice or moving object while softly kicking.
                    float kick = (float)Math.Sin(t * 2.1f);
                    cmd.HeadYaw = stimYawDeg;
                    cmd.HeadPitch = 12f;
                    cmd.LeftHipPitch = -34f - 18f * kick;
                    cmd.RightHipPitch = -34f + 18f * kick;
                    cmd.LeftKneePitch = 36f + 22f * (0.5f - 0.5f * kick);
                    cmd.RightKneePitch = 36f + 22f * (0.5f + 0.5f * kick);
                    cmd.LeftShoulderPitch = -42f - 16f * kick;
                    cmd.RightShoulderPitch = -42f + 16f * kick;
                    cmd.LeftShoulderRoll = -24f;
                    cmd.RightShoulderRoll = 24f;
                    cmd.LeftElbowPitch = -34f;
                    cmd.RightElbowPitch = -34f;
                    cmd.HandGrasp = 0.4f;
                    cmd.VocalIntensity = 0.15f;
                    break;
                }

                case InfantMotorBehavior.CalmRest:
                {
                    // Calm awake resting: gentle breathing, soft froggy limb flexion, occasional small wiggle.
                    float w = (float)Math.Sin(t * 1.1f);
                    cmd.LeftHipPitch = -26f - 8f * w;
                    cmd.RightHipPitch = -26f + 8f * w;
                    cmd.LeftKneePitch = 34f + 8f * w;
                    cmd.RightKneePitch = 34f - 8f * w;
                    cmd.LeftShoulderPitch = -24f - 8f * w;
                    cmd.RightShoulderPitch = -24f + 8f * w;
                    cmd.LeftShoulderRoll = -22f;
                    cmd.RightShoulderRoll = 22f;
                    cmd.LeftElbowPitch = -38f;
                    cmd.RightElbowPitch = -38f;
                    cmd.HeadYaw = stimYawDeg * 0.35f + 8f * (float)Math.Sin(t * 0.6f);
                    cmd.HeadPitch = 6f;
                    cmd.HandGrasp = 0.35f;
                    break;
                }

                default: // ExploreKickWave
                {
                    // Clearly visible spontaneous alternating infant leg kicking + arm waving off the play mat!
                    float kL = (float)Math.Sin(t * 2.65f);
                    float kR = (float)Math.Sin(t * 2.65f + 3.0f);
                    float aL = (float)Math.Sin(t * 2.15f + 0.8f);
                    float aR = (float)Math.Sin(t * 1.95f + 2.4f);

                    cmd.LeftHipPitch = -44f - 28f * vigor * kL;     // -16 to -72 deg (clearly visible kicks!)
                    cmd.RightHipPitch = -44f - 28f * vigor * kR;
                    cmd.LeftHipRoll = -16f - 10f * (0.5f + 0.5f * kL);
                    cmd.RightHipRoll = 16f + 10f * (0.5f + 0.5f * kR);
                    cmd.LeftKneePitch = 38f + 32f * vigor * (0.5f - 0.5f * kL);
                    cmd.RightKneePitch = 38f + 32f * vigor * (0.5f - 0.5f * kR);

                    cmd.LeftShoulderPitch = -46f - 28f * vigor * aL; // -18 to -74 deg (clearly visible arm waves!)
                    cmd.RightShoulderPitch = -46f - 28f * vigor * aR;
                    cmd.LeftShoulderRoll = -24f - 18f * (0.5f + 0.5f * aL);
                    cmd.RightShoulderRoll = 24f + 18f * (0.5f + 0.5f * aR);
                    cmd.LeftElbowPitch = -30f - 28f * (0.5f + 0.5f * aR);
                    cmd.RightElbowPitch = -30f - 28f * (0.5f + 0.5f * aL);

                    cmd.HeadYaw = Clamp(stimYawDeg * 0.55f + 18f * (float)Math.Sin(t * 1.1f), -42f, 42f);
                    cmd.HeadPitch = 10f + 6f * (float)Math.Sin(t * 1.5f);
                    cmd.TrunkRoll = 8f * (float)Math.Sin(t * 1.3f);
                    cmd.HandGrasp = 0.35f + 0.45f * (0.5f + 0.5f * aL);
                    cmd.VocalIntensity = 0.14f;
                    break;
                }
            }

            return cmd;
        }

        void UpdateIntention(InfantMotorBehavior behavior, MotorStage stage, float motorSkill, float caregiverDist, int tick)
        {
            float capability = Clamp(0.15f + 0.22f * (int)stage + 0.25f * motorSkill, 0.15f, 1f);
            string action, motivation, predicted, result;
            bool feasible;

            switch (behavior)
            {
                case InfantMotorBehavior.AgitatedCryFlail:
                    action = PrimaryNeed == InfantNeedKind.Hungry ? "cry-for-feeding"
                        : PrimaryNeed == InfantNeedKind.Lonely ? "cry-for-holding"
                        : PrimaryNeed == InfantNeedKind.Tired ? "cry-for-rest"
                        : "cry-for-comfort";
                    motivation = $"{PrimaryNeed} discomfort ({Discomfort:0.00})";
                    predicted = CryToCareAssociation > 0.15f
                        ? $"caregiver responds and eases discomfort (learned assoc {CryToCareAssociation:0.00})"
                        : "express distress vocally and physically (no learned expectation yet)";
                    feasible = true;
                    result = BeingHeld ? "being held and comforted" : $"crying & kicking (intensity {CryIntensity:0.00})";
                    break;

                case InfantMotorBehavior.CradledCalm:
                    action = CarePhase == CaregivingPhase.Feeding ? "feed-and-settle" : "settle-in-arms";
                    motivation = "warmth, support, and caregiver proximity";
                    predicted = "discomfort decreases while supported";
                    feasible = true;
                    result = $"held with head support={HeadSupported}, discomfort {Discomfort:0.00}, comfort {CareComfort:0.00}";
                    break;

                case InfantMotorBehavior.RollAttempt:
                    action = "attempt-roll-over";
                    motivation = "spontaneous motor exploration";
                    predicted = "rotate torso onto side";
                    feasible = stage >= MotorStage.Roll || motorSkill >= 0.35f;
                    result = feasible ? "rolling torque shifting trunk" : "partial trunk tilt; newborn strength still developing";
                    break;

                case InfantMotorBehavior.ReachCaregiver:
                    action = "reach-toward-caregiver";
                    motivation = "social curiosity & comfort seeking";
                    predicted = "make hand/eye contact with parent";
                    feasible = caregiverDist < 0.85f || stage >= MotorStage.Crawl;
                    result = feasible ? "arms lifted toward nearby parent" : $"arms lifted skyward; parent {caregiverDist:0.00}m away (cannot crawl yet)";
                    break;

                case InfantMotorBehavior.GraspExplore:
                    action = "inspect-and-grasp-hands";
                    motivation = "curiosity & sensorimotor discovery";
                    predicted = "bring hands into field of view";
                    feasible = true;
                    result = "lifting forearms and flexing fingers";
                    break;

                case InfantMotorBehavior.HeadTurnStimulus:
                    action = "orient-toward-voice-or-motion";
                    motivation = "auditory/visual attention";
                    predicted = "face nearby caregiver or toy";
                    feasible = true;
                    result = "turning head toward sensory cue";
                    break;

                case InfantMotorBehavior.StartleMoro:
                    action = "moro-startle-reflex";
                    motivation = "sudden sensory change";
                    predicted = "stabilize posture";
                    feasible = true;
                    result = $"reflexive arm extension (startle {StartleLevel:0.00})";
                    break;

                case InfantMotorBehavior.Sleeping:
                    action = "sleep-and-consolidate";
                    motivation = "night rest & memory replay";
                    predicted = "restore energy and consolidate day's associations";
                    feasible = true;
                    result = "resting calmly";
                    break;

                default:
                    action = behavior == InfantMotorBehavior.Stretch ? "stretch-body" : "kick-and-wave-explore";
                    motivation = "comfortable spontaneous motor exploration";
                    predicted = "discover limb range and floor feedback";
                    feasible = true;
                    result = "active supine kicks and arm waves";
                    break;
            }

            CurrentIntention = new IntentionRecord
            {
                Action = action,
                Motivation = motivation,
                PredictedOutcome = predicted,
                PhysicallyFeasible = feasible,
                PhysicalCapability = capability,
                ActualResult = result,
                Tick = tick
            };
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        static float Repeat(float v)
        {
            v -= (float)Math.Floor(v);
            return v < 0f ? v + 1f : v;
        }
    }
}
