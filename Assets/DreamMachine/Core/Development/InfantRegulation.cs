using System;
using System.Collections.Generic;
using DreamMachine.Affect;
using DreamMachine.Body;
using DreamMachine.Physiology;
using DreamMachine.Util;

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

    public enum InfantPostureMode : byte
    {
        Supine = 0,
        SideLeft = 1,
        SideRight = 2,
        ProneTummyTime = 3,
        QuadrupedCrawl = 4,
        Sitting = 5,
        Standing = 6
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
        Sleeping = 10,
        TummyTimeProp = 11,
        CrawlExplore = 12,
        SitBalance = 13,
        PullToStand = 14,
        PlayExploreToy = 15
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
        PlayingDemonstrating = 8,
        TeachingMovement = 9
    }

    public enum CareTeachingMode : byte
    {
        ComfortOnly = 0,
        PresentToy = 1,
        EncourageRollingAndTummyTime = 2,
        EncourageCrawling = 3,
        AllowRest = 4
    }

    /// <summary>
    /// Functional developmental milestones demonstrated strictly through measured physical consequences.
    /// Developmental age never automatically grants any milestone without real physical competence.
    /// </summary>
    public struct FunctionalMilestoneState
    {
        public bool HeadControl;
        public bool ReachGrasp;
        public bool RollToSide;
        public bool RollToProne;
        public bool ProneArmProp;
        public bool QuadrupedSupport;
        public bool Crawling;
        public bool Sitting;
        public bool Standing;
        public bool Walking;

        public float HeadControlProgress;
        public float ReachGraspProgress;
        public float RollSideProgress;
        public float RollProneProgress;
        public float PronePropProgress;
        public float QuadrupedProgress;
        public float CrawlProgress;
        public float SitProgress;
        public float StandProgress;
        public float WalkProgress;

        public int HeadControlDay;
        public int ReachGraspDay;
        public int RollToSideDay;
        public int RollToProneDay;
        public int ProneArmPropDay;
        public int QuadrupedSupportDay;
        public int CrawlingDay;
        public int SittingDay;
        public int StandingDay;
        public int WalkingDay;

        public int RollAttempts;
        public int SuccessfulRolls;
        public int CrawlAttempts;
        public float TotalCrawlDistanceM;
        public float ForwardGoalProgressM;
        public int AlternatingLimbCycles;
        public float SustainedCrawlSeconds;
        public float PeakCrawlSpeedMps;
        public float MaxMeasuredRollDeg;
        public float MaxMeasuredChestLiftM;
        public int SensoryObservations;
        public int ExploratoryActions;

        public int EarnedCount =>
            (HeadControl ? 1 : 0) + (ReachGrasp ? 1 : 0) + (RollToSide ? 1 : 0) +
            (RollToProne ? 1 : 0) + (ProneArmProp ? 1 : 0) + (QuadrupedSupport ? 1 : 0) +
            (Crawling ? 1 : 0) + (Sitting ? 1 : 0) + (Standing ? 1 : 0) + (Walking ? 1 : 0);

        public MotorStage HighestDemonstratedStage()
        {
            if (Walking) return MotorStage.Walk;
            if (Standing) return MotorStage.Stand;
            if (Crawling) return MotorStage.Crawl;
            if (RollToSide || RollToProne) return MotorStage.Roll;
            return MotorStage.Lie;
        }
    }

    /// <summary>
    /// Multi-axis procedural motor target for a developing infant/toddler (degrees in local bone frame).
    /// Supports supine flexion (-X pitch lifts skyward), side/prone rolling, tummy-time arm propping,
    /// quadruped crawling, sitting, and active head/eye engagement even while cradled.
    /// </summary>
    public struct InfantJointCommand
    {
        public InfantPostureMode PostureMode;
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
        public float EyeYawDeg;
        public float EyePitchDeg;
        public float BlinkOpenness;
        public float TrunkRoll;
        public float TargetRollAngleDeg;
        public float ChestBreath;
        public float HandGrasp;
        public float VocalIntensity;
        public float CrawlDrive;
        public float CrawlCyclePhaseRad;
        public bool LeftArmStance;
        public bool RightArmStance;
        public bool LeftLegStance;
        public bool RightLegStance;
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
    /// Pure-C# serializable snapshot of an articulated learner's complete physical state (root + 15 bones),
    /// velocities, smoothed joint drives, scale, caregiver support/hold state, and grasped object.
    /// Enables atomic checkpoint restore without limb deformation or joint explosion.
    /// </summary>
    public sealed class InfantPhysicalSnapshot
    {
        public const int ExpectedBoneCount = 15;
        public bool Valid;
        public float AppliedScale;
        public float RootPosX, RootPosY, RootPosZ;
        public float RootRotX, RootRotY, RootRotZ, RootRotW = 1f;
        public float RootLinVelX, RootLinVelY, RootLinVelZ;
        public float RootAngVelX, RootAngVelY, RootAngVelZ;
        public int BoneCount;
        public float[] BoneRelRot;
        public float[] BoneSmooth;
        public float[] BoneLinVel;
        public float[] BoneAngVel;
        public bool HeldByCaregiver, HeadSupported, Sleeping;
        public int HeldBySeat = -1;
        public float CareSupportWeight;
        public string GraspedObjectId = "";
        public int GraspHand = -1;

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "valid", Valid ? 1 : 0 },
                { "scale", SafeFloat(AppliedScale, 0.30f) },
                { "rx", SafeFloat(RootPosX) },
                { "ry", SafeFloat(RootPosY) },
                { "rz", SafeFloat(RootPosZ) },
                { "qx", SafeFloat(RootRotX) },
                { "qy", SafeFloat(RootRotY) },
                { "qz", SafeFloat(RootRotZ) },
                { "qw", SafeFloat(RootRotW, 1f) },
                { "vx", SafeFloat(RootLinVelX) },
                { "vy", SafeFloat(RootLinVelY) },
                { "vz", SafeFloat(RootLinVelZ) },
                { "wx", SafeFloat(RootAngVelX) },
                { "wy", SafeFloat(RootAngVelY) },
                { "wz", SafeFloat(RootAngVelZ) },
                { "bones", BoneCount },
                { "relRot", ToFloatList(BoneRelRot) },
                { "smooth", ToFloatList(BoneSmooth) },
                { "linVel", ToFloatList(BoneLinVel) },
                { "angVel", ToFloatList(BoneAngVel) },
                { "held", HeldByCaregiver ? 1 : 0 },
                { "headSup", HeadSupported ? 1 : 0 },
                { "sleep", Sleeping ? 1 : 0 },
                { "heldSeat", HeldBySeat },
                { "careW", SafeFloat(CareSupportWeight) },
                { "grasp", GraspedObjectId ?? "" },
                { "graspHand", GraspHand }
            };
        }

        public static InfantPhysicalSnapshot FromData(Dictionary<string, object> data)
        {
            if (data == null) return null;
            var snap = new InfantPhysicalSnapshot();
            if (data.ContainsKey("valid")) snap.Valid = MiniJson.AsInt(data["valid"]) != 0;
            if (data.ContainsKey("scale")) snap.AppliedScale = SafeFloat(MiniJson.AsFloat(data["scale"]), 0.30f);
            if (data.ContainsKey("rx")) snap.RootPosX = SafeFloat(MiniJson.AsFloat(data["rx"]));
            if (data.ContainsKey("ry")) snap.RootPosY = SafeFloat(MiniJson.AsFloat(data["ry"]));
            if (data.ContainsKey("rz")) snap.RootPosZ = SafeFloat(MiniJson.AsFloat(data["rz"]));
            if (data.ContainsKey("qx")) snap.RootRotX = SafeFloat(MiniJson.AsFloat(data["qx"]));
            if (data.ContainsKey("qy")) snap.RootRotY = SafeFloat(MiniJson.AsFloat(data["qy"]));
            if (data.ContainsKey("qz")) snap.RootRotZ = SafeFloat(MiniJson.AsFloat(data["qz"]));
            if (data.ContainsKey("qw")) snap.RootRotW = SafeFloat(MiniJson.AsFloat(data["qw"]), 1f);
            if (data.ContainsKey("vx")) snap.RootLinVelX = SafeFloat(MiniJson.AsFloat(data["vx"]));
            if (data.ContainsKey("vy")) snap.RootLinVelY = SafeFloat(MiniJson.AsFloat(data["vy"]));
            if (data.ContainsKey("vz")) snap.RootLinVelZ = SafeFloat(MiniJson.AsFloat(data["vz"]));
            if (data.ContainsKey("wx")) snap.RootAngVelX = SafeFloat(MiniJson.AsFloat(data["wx"]));
            if (data.ContainsKey("wy")) snap.RootAngVelY = SafeFloat(MiniJson.AsFloat(data["wy"]));
            if (data.ContainsKey("wz")) snap.RootAngVelZ = SafeFloat(MiniJson.AsFloat(data["wz"]));
            if (data.ContainsKey("bones")) snap.BoneCount = MiniJson.AsInt(data["bones"]);
            if (data.ContainsKey("relRot")) snap.BoneRelRot = FromFloatList(data["relRot"], ExpectedBoneCount * 4);
            if (data.ContainsKey("smooth")) snap.BoneSmooth = FromFloatList(data["smooth"], ExpectedBoneCount * 3);
            if (data.ContainsKey("linVel")) snap.BoneLinVel = FromFloatList(data["linVel"], ExpectedBoneCount * 3);
            if (data.ContainsKey("angVel")) snap.BoneAngVel = FromFloatList(data["angVel"], ExpectedBoneCount * 3);
            if (data.ContainsKey("held")) snap.HeldByCaregiver = MiniJson.AsInt(data["held"]) != 0;
            if (data.ContainsKey("headSup")) snap.HeadSupported = MiniJson.AsInt(data["headSup"]) != 0;
            if (data.ContainsKey("sleep")) snap.Sleeping = MiniJson.AsInt(data["sleep"]) != 0;
            if (data.ContainsKey("heldSeat")) snap.HeldBySeat = MiniJson.AsInt(data["heldSeat"]);
            if (data.ContainsKey("careW"))
            {
                float cw = SafeFloat(MiniJson.AsFloat(data["careW"]));
                snap.CareSupportWeight = cw < 0f ? 0f : cw > 1f ? 1f : cw;
            }
            if (data.ContainsKey("grasp")) snap.GraspedObjectId = MiniJson.AsString(data["grasp"]);
            if (data.ContainsKey("graspHand")) snap.GraspHand = MiniJson.AsInt(data["graspHand"]);
            if (snap.BoneCount != ExpectedBoneCount || snap.BoneRelRot == null || snap.BoneRelRot.Length != ExpectedBoneCount * 4)
                snap.Valid = false;
            return snap;
        }

        static List<object> ToFloatList(float[] src)
        {
            if (src == null) return new List<object>(0);
            var list = new List<object>(src.Length);
            for (int i = 0; i < src.Length; i++)
                list.Add(SafeFloat(src[i]));
            return list;
        }

        static float[] FromFloatList(object raw, int maxLen)
        {
            var arr = MiniJson.AsArray(raw);
            if (arr.Count == 0) return null;
            int n = arr.Count > maxLen ? maxLen : arr.Count;
            var result = new float[n];
            for (int i = 0; i < n; i++)
                result[i] = SafeFloat(MiniJson.AsFloat(arr[i]));
            return result;
        }

        static float SafeFloat(float v, float fallback = 0f) =>
            float.IsNaN(v) || float.IsInfinity(v) ? fallback : v;
    }

    /// <summary>
    /// Per-infant physiological need regulation, persistent curiosity, functional developmental milestones,
    /// and experience-built caregiver attachment. Zero allocations per tick.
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
        public float PersistentCuriosity = 0.58f;
        public float MotorPrecision;
        public InfantNeedKind PrimaryNeed;
        public InfantPostureMode PostureMode = InfantPostureMode.Supine;
        public InfantMotorBehavior CurrentBehavior = InfantMotorBehavior.ExploreKickWave;
        public CaregivingPhase CarePhase = CaregivingPhase.Idle;
        public CareTeachingMode ActiveTeachingMode = CareTeachingMode.ComfortOnly;
        public bool BeingHeld;
        public int HeldBySeat = -1;
        public bool HeadSupported;
        public int CareEpisodesReceived;
        public float CryToCareAssociation;
        public float BlinkOpenness = 1f;
        public float AttentionYawRad;
        public float AttentionPitchRad;
        public string AttentionTargetLabel = "surroundings";
        public float LastPhysicalPosX;
        public float LastPhysicalPosZ;
        public float LastPhysicalYawDeg;
        public bool HasSavedPhysicalPose;

        // Strictly zero at birth; updated ONLY through firsthand lived caregiving outcomes.
        public readonly float[] CaregiverFamiliarity = new float[2];
        public readonly float[] CaregiverTrust = new float[2];
        public readonly int[] CaregiverResponseCount = new int[2];

        public FunctionalMilestoneState Milestones;
        public IntentionRecord CurrentIntention;
        public InfantJointCommand MotorCommand;
        public InfantPhysicalSnapshot PhysicalSnapshot;

        InfantMotorBehavior _prevBehavior;
        float _motorPhaseSec;
        float _behaviorLockRemaining;
        InfantMotorBehavior _lockedBehavior;
        bool _hasLockedBehavior;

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
            PersistentCuriosity = 0.58f;
            MotorPrecision = 0.05f;
            PrimaryNeed = InfantNeedKind.None;
            PostureMode = InfantPostureMode.Supine;
            CurrentBehavior = InfantMotorBehavior.ExploreKickWave;
            _prevBehavior = InfantMotorBehavior.ExploreKickWave;
            CarePhase = CaregivingPhase.Idle;
            ActiveTeachingMode = CareTeachingMode.ComfortOnly;
            BeingHeld = false;
            HeldBySeat = -1;
            HeadSupported = false;
            CareEpisodesReceived = 0;
            CryToCareAssociation = 0f;
            BlinkOpenness = 1f;
            AttentionYawRad = 0f;
            AttentionPitchRad = 0.1f;
            AttentionTargetLabel = "surroundings";
            LastPhysicalPosX = 0f;
            LastPhysicalPosZ = 0f;
            LastPhysicalYawDeg = 0f;
            HasSavedPhysicalPose = false;
            Milestones = default;
            _motorPhaseSec = 0f;
            _behaviorLockRemaining = 0f;
            _lockedBehavior = InfantMotorBehavior.ExploreKickWave;
            _hasLockedBehavior = false;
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
            PhysicalSnapshot = null;
        }

        public bool NeedsCaregiverAttention =>
            !BeingHeld && (Discomfort >= 0.36f || CryIntensity >= 0.22f || PrimaryNeed != InfantNeedKind.None);

        /// <summary>
        /// Restores awake physiological & exploratory vitality at morning wake-up without erasing learned
        /// abilities, earned caregiver trust, or arbitrarily granting unearned developmental milestones.
        /// </summary>
        public void OnMorningWake(PhysiologyState body, EmotionState emotions)
        {
            BeingHeld = false;
            HeldBySeat = -1;
            HeadSupported = false;
            if (CarePhase != CaregivingPhase.Idle) CarePhase = CaregivingPhase.Idle;
            StartleLevel = 0f;
            Overstimulation = 0f;
            Loneliness = Math.Min(Loneliness, 0.14f);
            Discomfort = Math.Min(Discomfort, 0.12f);
            Agitation = 0f;
            CryIntensity = 0f;
            PrimaryNeed = InfantNeedKind.None;

            // Choose an energized waking floor posture consistent with demonstrated competence.
            if (Milestones.Crawling || Milestones.QuadrupedSupport)
                PostureMode = InfantPostureMode.QuadrupedCrawl;
            else if (Milestones.ProneArmProp || Milestones.RollToProne)
                PostureMode = InfantPostureMode.ProneTummyTime;
            else
                PostureMode = InfantPostureMode.Supine;

            _behaviorLockRemaining = Milestones.Crawling || Milestones.QuadrupedSupport ? 4.0f : 0f;
            _lockedBehavior = Milestones.Crawling || Milestones.QuadrupedSupport ? InfantMotorBehavior.CrawlExplore : InfantMotorBehavior.ExploreKickWave;
            _hasLockedBehavior = Milestones.Crawling || Milestones.QuadrupedSupport;

            PersistentCuriosity = Clamp(Math.Max(PersistentCuriosity, 0.62f), 0.50f, 0.95f);

            if (body != null)
            {
                body.Energy = Math.Max(body.Energy, 0.84f);
                body.Hunger = Math.Min(body.Hunger, 0.22f);
                body.Cortisol = Math.Min(body.Cortisol, 0.16f);
                body.Melatonin = Math.Min(body.Melatonin, 0.12f);
                for (int j = 0; j < body.Fatigue.Length; j++) body.Fatigue[j] *= 0.1f;
                body.MeanFatigue *= 0.1f;
            }
            if (emotions != null)
            {
                float needC = Math.Max(0f, PersistentCuriosity - emotions.Curiosity);
                emotions.Excite(needC + 0.18f, -0.35f, 0.10f, -0.25f, -0.85f);
            }
        }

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
                    // Feeding replenishes caloric energy as well as hunger so PhysiologyState (coupled to 1 - Energy) stays satisfied after return.
                    body.Hunger = Math.Max(0.04f, body.Hunger - 0.65f * dt);
                    body.Energy = Math.Min(1f, body.Energy + 0.78f * dt);
                }
                else if (soothing)
                {
                    body.Energy = Math.Min(1f, body.Energy + 0.14f * dt);
                }
                body.Cortisol = Math.Max(0.08f, body.Cortisol - careRate * 0.75f * dt);
                body.Oxytocin = Math.Min(0.95f, body.Oxytocin + careRate * 0.65f * dt);
                body.Warmth = Math.Min(0.85f, body.Warmth + 0.16f * dt);
            }

            if (emotions != null)
                emotions.Excite(0.04f * dt, -0.25f * dt, 0.22f * supportFactor * dt, -0.25f * supportFactor * dt, -0.14f * dt);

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
        /// Advances functional milestones ONLY when actual physical consequences in Unity PhysX match the milestone.
        /// Never awards milestones from commands or elapsed simulation days.
        /// </summary>
        public bool RecordFunctionalPhysicalOutcome(float ageDays, float measuredRollDeg, float measuredChestLiftM,
            bool hasHandAndKneeSupport, float measuredCrawlDistM, float measuredForwardGoalProgressM,
            int alternatingCyclesDelta, float crawlSecondsDelta, float peakCrawlSpeedMps,
            bool balancedQuadruped, bool hasLimbTraction,
            float measuredHeadTrackDeg, float measuredHandLiftM, bool stable, bool independent,
            int dayIndex, out string newlyEarnedMilestone)
        {
            newlyEarnedMilestone = null;
            if (!stable) return false;

            float absRoll = Math.Abs(measuredRollDeg);
            if (absRoll > Milestones.MaxMeasuredRollDeg) Milestones.MaxMeasuredRollDeg = absRoll;
            if (measuredChestLiftM > Milestones.MaxMeasuredChestLiftM) Milestones.MaxMeasuredChestLiftM = measuredChestLiftM;

            // 1. Head & neck control (steady tracking/lifting during awake look/tummy time).
            if (measuredHeadTrackDeg >= 8f)
            {
                Milestones.HeadControlProgress = Clamp01(Milestones.HeadControlProgress + 0.22f);
                if (!Milestones.HeadControl && Milestones.HeadControlProgress >= 0.85f)
                {
                    Milestones.HeadControl = true;
                    Milestones.HeadControlDay = dayIndex + 1;
                    newlyEarnedMilestone = "head-control";
                }
            }

            // 2. Reaching & hand-eye coordination.
            if (measuredHandLiftM >= 0.045f)
            {
                Milestones.ReachGraspProgress = Clamp01(Milestones.ReachGraspProgress + 0.20f);
                if (!Milestones.ReachGrasp && Milestones.ReachGraspProgress >= 0.90f)
                {
                    Milestones.ReachGrasp = true;
                    Milestones.ReachGraspDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "reach-and-grasp";
                }
            }

            // 3. Rolling onto side -> rolling onto stomach/prone (requires actual measured torso roll >= 52 / 112 deg).
            if (CurrentBehavior == InfantMotorBehavior.RollAttempt || PostureMode == InfantPostureMode.SideLeft || PostureMode == InfantPostureMode.SideRight)
                Milestones.RollAttempts++;

            if (absRoll >= 52f)
            {
                Milestones.RollSideProgress = Clamp01(Milestones.RollSideProgress + 0.28f);
                Milestones.SuccessfulRolls++;
                if (!Milestones.RollToSide && Milestones.RollSideProgress >= 0.85f)
                {
                    Milestones.RollToSide = true;
                    Milestones.RollToSideDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "roll-to-side";
                }
            }
            if (absRoll >= 112f && (ageDays >= 0.35f || Milestones.RollToSide))
            {
                Milestones.RollProneProgress = Clamp01(Milestones.RollProneProgress + 0.30f);
                if (!Milestones.RollToProne && Milestones.RollProneProgress >= 0.85f)
                {
                    Milestones.RollToProne = true;
                    Milestones.RollToProneDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "roll-to-prone";
                }
            }

            // 4. Prone tummy-time upper-body arm prop.
            if ((PostureMode == InfantPostureMode.ProneTummyTime || absRoll >= 105f) && measuredChestLiftM >= 0.045f)
            {
                Milestones.PronePropProgress = Clamp01(Milestones.PronePropProgress + 0.25f);
                if (!Milestones.ProneArmProp && Milestones.PronePropProgress >= 0.85f)
                {
                    Milestones.ProneArmProp = true;
                    Milestones.ProneArmPropDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "prone-arm-prop";
                }
            }

            // 5. Quadruped hand-and-knee support (distinct prerequisite; does NOT grant Crawling).
            if (independent && hasHandAndKneeSupport && balancedQuadruped && (Milestones.RollToProne || Milestones.ProneArmProp || ageDays >= 1.1f))
            {
                Milestones.QuadrupedProgress = Clamp01(Milestones.QuadrupedProgress + 0.24f);
                if (!Milestones.QuadrupedSupport && Milestones.QuadrupedProgress >= 0.85f)
                {
                    Milestones.QuadrupedSupport = true;
                    Milestones.QuadrupedSupportDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "quadruped-support";
                }
            }

            // 6. Independent sustained crawling (accumulates even small real limb-driven displacements >= 0.002 m;
            // requires quadruped support + alternating limb cycles + forward goal progress + sustained travel).
            if (CurrentBehavior == InfantMotorBehavior.CrawlExplore) Milestones.CrawlAttempts++;
            if (independent && balancedQuadruped && hasLimbTraction && measuredCrawlDistM >= 0.002f)
            {
                Milestones.TotalCrawlDistanceM += measuredCrawlDistM;
                Milestones.ForwardGoalProgressM += Math.Max(0f, measuredForwardGoalProgressM);
                Milestones.AlternatingLimbCycles += Math.Max(0, alternatingCyclesDelta);
                Milestones.SustainedCrawlSeconds += Math.Max(0f, crawlSecondsDelta);
                if (peakCrawlSpeedMps > Milestones.PeakCrawlSpeedMps) Milestones.PeakCrawlSpeedMps = peakCrawlSpeedMps;

                float distFrac = Clamp01(Milestones.TotalCrawlDistanceM / 0.30f);
                float goalFrac = Clamp01(Milestones.ForwardGoalProgressM / 0.20f);
                float altFrac = Clamp01(Milestones.AlternatingLimbCycles / 3f);
                Milestones.CrawlProgress = Math.Max(Milestones.CrawlProgress, Math.Min(distFrac, Math.Min(goalFrac, altFrac)));

                if (!Milestones.Crawling && Milestones.QuadrupedSupport &&
                    Milestones.TotalCrawlDistanceM >= 0.30f &&
                    Milestones.ForwardGoalProgressM >= 0.20f &&
                    Milestones.AlternatingLimbCycles >= 3)
                {
                    Milestones.Crawling = true;
                    Milestones.CrawlingDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "crawling";
                }
            }

            // 7. Later milestones: sitting, standing, walking (require prior crawling + age readiness + real balance).
            if (independent && PostureMode == InfantPostureMode.Sitting && Milestones.Crawling && ageDays >= 3.2f)
            {
                Milestones.SitProgress = Clamp01(Milestones.SitProgress + 0.18f);
                if (!Milestones.Sitting && Milestones.SitProgress >= 0.90f)
                {
                    Milestones.Sitting = true;
                    Milestones.SittingDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "sitting";
                }
            }
            if (independent && PostureMode == InfantPostureMode.Standing && Milestones.Sitting && ageDays >= 4.5f)
            {
                Milestones.StandProgress = Clamp01(Milestones.StandProgress + 0.14f);
                if (!Milestones.Standing && Milestones.StandProgress >= 0.90f)
                {
                    Milestones.Standing = true;
                    Milestones.StandingDay = dayIndex + 1;
                    newlyEarnedMilestone = newlyEarnedMilestone ?? "standing";
                }
            }

            if (newlyEarnedMilestone != null)
            {
                MotorPrecision = Clamp01(MotorPrecision + 0.08f);
                return true;
            }
            return false;
        }

        public void SetSensoryAttention(float yawRad, float pitchRad, string targetLabel, bool novelOrSocial)
        {
            AttentionYawRad = Clamp(yawRad, -0.95f, 0.95f);
            AttentionPitchRad = Clamp(pitchRad, -0.45f, 0.55f);
            AttentionTargetLabel = string.IsNullOrEmpty(targetLabel) ? "surroundings" : targetLabel;
            if (novelOrSocial)
                PersistentCuriosity = Clamp(PersistentCuriosity + 0.008f, 0.42f, 0.95f);
        }

        /// <summary>
        /// Steps physiological needs, persistent curiosity, posture development, active behaviors (on mat AND held),
        /// head/eye engagement, and honest IntentionRecord.
        /// </summary>
        public void Step(PhysiologyState body, EmotionState emotions, MotorStage stage, float motorSkill,
            float ageDays, float simSeconds, float dt, bool night, float nearestCaregiverDist, int nearestCaregiverSeat,
            float stimulusYawRad, bool caregiverSpeaking, bool caregiverKneelingNearby, int tick, int seed)
        {
            if (dt <= 0f) dt = 0.05f;

            // Keep persistent curiosity healthy and alive across days (precision does NOT extinguish exploration!).
            float emotionCur = emotions != null ? Clamp01(emotions.Curiosity) : 0.50f;
            float baseCur = 0.52f + ((seed & 7) * 0.025f);
            PersistentCuriosity += (Math.Max(baseCur, emotionCur) - PersistentCuriosity) * (1f - (float)Math.Exp(-0.45f * dt));
            PersistentCuriosity = Clamp(PersistentCuriosity, 0.42f, 0.96f);

            float hunger = body != null ? Clamp01(body.Hunger) : 0.15f;
            float fatigue = Math.Max(body != null ? Clamp01(1f - body.Energy) : 0.1f, emotions != null ? Clamp01(emotions.Fatigue) : 0.1f);
            float cortisol = body != null ? Clamp01(body.Cortisol) : 0.15f;
            float pain = body != null ? Math.Min(0.45f, Clamp01(body.Pain)) : 0f;
            float curiosity = Math.Max(PersistentCuriosity, emotionCur);
            float arousal = emotions != null ? Clamp01(emotions.Arousal) : 0.35f;

            if (night)
            {
                Loneliness = Math.Max(0f, Loneliness - 0.05f * dt);
                Overstimulation = Math.Max(0f, Overstimulation - 0.18f * dt);
                StartleLevel = Math.Max(0f, StartleLevel - 0.55f * dt);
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
                CareComfort = Math.Max(0.20f, CareComfort - 0.010f * dt);

                // Replenish gentle daytime energy drift when comfortable & rested so Squires never flatline mid-week.
                if (emotions != null && emotions.Curiosity < PersistentCuriosity)
                    emotions.Excite((PersistentCuriosity - emotions.Curiosity) * 0.25f * dt, 0f, 0f, 0f, -0.05f * dt);
            }

            // Compute primary need and welfare-capped discomfort signal.
            float hungerNeed = hunger > 0.56f ? (hunger - 0.56f) * 1.65f : 0f;
            float lonelyNeed = Loneliness > 0.34f ? (Loneliness - 0.34f) * 1.35f : 0f;
            float tiredNeed = !night && fatigue > 0.72f ? (fatigue - 0.72f) * 1.45f : 0f;
            float startleNeed = StartleLevel * 0.95f;
            float overstimNeed = Overstimulation > 0.30f ? (Overstimulation - 0.30f) * 1.30f : 0f;

            float maxNeed = hungerNeed;
            InfantNeedKind need = hungerNeed >= 0.18f ? InfantNeedKind.Hungry : InfantNeedKind.None;
            if (startleNeed > maxNeed && startleNeed >= 0.20f) { maxNeed = startleNeed; need = InfantNeedKind.Startled; }
            if (lonelyNeed > maxNeed && lonelyNeed >= 0.18f) { maxNeed = lonelyNeed; need = InfantNeedKind.Lonely; }
            if (tiredNeed > maxNeed && tiredNeed >= 0.20f) { maxNeed = tiredNeed; need = InfantNeedKind.Tired; }
            if (overstimNeed > maxNeed && overstimNeed >= 0.18f) { maxNeed = overstimNeed; need = InfantNeedKind.Overstimulated; }
            PrimaryNeed = BeingHeld && Discomfort < 0.22f ? InfantNeedKind.None : need;

            float targetDiscomfort = Math.Min(WelfareDiscomfortCap,
                Math.Max(maxNeed, 0.32f * hungerNeed + 0.25f * lonelyNeed + 0.20f * tiredNeed + 0.35f * startleNeed + 0.25f * overstimNeed + 0.20f * cortisol + 0.35f * pain));
            if (BeingHeld) targetDiscomfort *= 0.42f;
            if (night) targetDiscomfort *= 0.20f;

            float discBlend = 1f - (float)Math.Exp(-(BeingHeld ? 1.8f : 1.1f) * dt);
            Discomfort += (targetDiscomfort - Discomfort) * discBlend;
            Discomfort = Clamp(Discomfort, 0f, WelfareDiscomfortCap);
            if (Discomfort > LastDiscomfortPeak) LastDiscomfortPeak = Discomfort;

            float targetAgitation = night ? 0f : BeingHeld ? Math.Max(0f, Discomfort - 0.20f) * 0.55f : Clamp01((Discomfort - 0.18f) * 1.35f);
            Agitation += (targetAgitation - Agitation) * (1f - (float)Math.Exp(-2.2f * dt));

            float targetCry = (!night && !BeingHeld && Discomfort >= 0.34f)
                ? Clamp01((Discomfort - 0.28f) * 1.65f)
                : (BeingHeld && Discomfort >= 0.38f ? Clamp01((Discomfort - 0.35f) * 0.65f) : 0f);
            CryIntensity += (targetCry - CryIntensity) * (1f - (float)Math.Exp(-2.5f * dt));

            float phaseOffset = (seed & 31) * 0.43f;
            float animDt = Math.Min(dt, 0.12f);
            _motorPhaseSec += animDt;
            _behaviorLockRemaining = Math.Max(0f, _behaviorLockRemaining - animDt);
            float tLocal = _motorPhaseSec + phaseOffset;

            // Natural blink rhythm (both on mat and while cradled, slower during sleep).
            float blinkPeriod = night ? 5.8f : 3.4f + (seed % 5) * 0.3f;
            float blinkPhase = Repeat(tLocal / blinkPeriod);
            BlinkOpenness = night ? 0.12f : (blinkPhase < 0.055f ? 0.14f : 1.0f);

            // Select behavior and posture mode from real physiology + sensory context + earned milestones.
            bool urgentInterrupt = night || BeingHeld || StartleLevel > 0.32f || Discomfort >= 0.34f || CryIntensity >= 0.22f;
            InfantMotorBehavior behavior;
            if (urgentInterrupt)
            {
                _hasLockedBehavior = false;
                _behaviorLockRemaining = 0f;
                behavior = SelectBehavior(night, ageDays, nearestCaregiverDist, caregiverSpeaking, caregiverKneelingNearby, tLocal, curiosity);
            }
            else if (_hasLockedBehavior && _behaviorLockRemaining > 0f)
            {
                behavior = _lockedBehavior;
            }
            else
            {
                behavior = SelectBehavior(false, ageDays, nearestCaregiverDist, caregiverSpeaking, caregiverKneelingNearby, tLocal, curiosity);
                if (behavior == InfantMotorBehavior.CrawlExplore)
                {
                    _lockedBehavior = behavior;
                    _hasLockedBehavior = true;
                    _behaviorLockRemaining = 4.5f;
                }
                else if (behavior == InfantMotorBehavior.TummyTimeProp)
                {
                    _lockedBehavior = behavior;
                    _hasLockedBehavior = true;
                    _behaviorLockRemaining = 2.6f;
                }
                else if (behavior == InfantMotorBehavior.RollAttempt)
                {
                    _lockedBehavior = behavior;
                    _hasLockedBehavior = true;
                    _behaviorLockRemaining = 2.4f;
                }
                else
                {
                    _lockedBehavior = behavior;
                    _hasLockedBehavior = true;
                    _behaviorLockRemaining = 1.2f;
                }
            }
            if (behavior != _prevBehavior)
            {
                _prevBehavior = behavior;
                if (!night && behavior != InfantMotorBehavior.Sleeping)
                    Milestones.ExploratoryActions++;
            }
            CurrentBehavior = behavior;
            UpdatePostureMode(night, behavior, ageDays, tLocal, seed);

            // Synthesize rich multi-axis motor command (stays physically active while cradled too!).
            float effectiveYaw = Math.Abs(AttentionYawRad) > 0.03f ? AttentionYawRad : stimulusYawRad;
            MotorCommand = SynthesizeMotorCommand(behavior, PostureMode, tLocal, curiosity, arousal,
                effectiveYaw, AttentionPitchRad, BlinkOpenness, motorSkill, seed);

            UpdateIntention(behavior, stage, motorSkill, nearestCaregiverDist, tick);
        }

        void UpdatePostureMode(bool night, InfantMotorBehavior behavior, float ageDays, float t, int seed)
        {
            if (night || BeingHeld)
            {
                PostureMode = InfantPostureMode.Supine;
                return;
            }
            if (behavior == InfantMotorBehavior.CrawlExplore)
            {
                PostureMode = InfantPostureMode.QuadrupedCrawl;
                return;
            }
            if (behavior == InfantMotorBehavior.TummyTimeProp)
            {
                PostureMode = InfantPostureMode.ProneTummyTime;
                return;
            }
            if ((behavior == InfantMotorBehavior.SitBalance ||
                (Milestones.Sitting && (behavior == InfantMotorBehavior.PlayExploreToy || behavior == InfantMotorBehavior.GraspExplore)))
                && Milestones.Crawling)
            {
                PostureMode = InfantPostureMode.Sitting;
                return;
            }
            if (behavior == InfantMotorBehavior.PullToStand && Milestones.Sitting)
            {
                PostureMode = InfantPostureMode.Standing;
                return;
            }
            if (behavior == InfantMotorBehavior.RollAttempt)
            {
                bool sideRight = ((int)(t * 0.25f) + seed) % 2 == 0;
                PostureMode = sideRight ? InfantPostureMode.SideRight : InfantPostureMode.SideLeft;
                return;
            }
            if ((Milestones.RollToProne || Milestones.ProneArmProp) && Repeat(t * 0.09f) > 0.52f)
            {
                PostureMode = Milestones.QuadrupedSupport && Repeat(t * 0.11f) > 0.65f
                    ? InfantPostureMode.QuadrupedCrawl
                    : InfantPostureMode.ProneTummyTime;
                return;
            }
            PostureMode = InfantPostureMode.Supine;
        }

        InfantMotorBehavior SelectBehavior(bool night, float ageDays, float caregiverDist,
            bool caregiverSpeaking, bool caregiverKneelingNearby, float t, float curiosity)
        {
            if (night) return InfantMotorBehavior.Sleeping;
            if (BeingHeld) return InfantMotorBehavior.CradledCalm;
            if (StartleLevel > 0.32f) return InfantMotorBehavior.StartleMoro;
            if (Discomfort >= 0.34f || CryIntensity >= 0.22f) return InfantMotorBehavior.AgitatedCryFlail;

            // Active caregiver engagement invites social reaching, tummy time, or crawling practice!
            if (caregiverKneelingNearby && caregiverDist < 1.55f)
            {
                if ((Milestones.QuadrupedSupport || Milestones.Crawling || (Milestones.ProneArmProp && ageDays >= 1.5f)) && caregiverDist > 0.65f)
                    return InfantMotorBehavior.CrawlExplore;
                if (ActiveTeachingMode == CareTeachingMode.EncourageCrawling && (Milestones.RollToProne || ageDays >= 1.4f))
                    return InfantMotorBehavior.CrawlExplore;
                if (ActiveTeachingMode == CareTeachingMode.EncourageRollingAndTummyTime)
                    return Milestones.RollToSide ? InfantMotorBehavior.TummyTimeProp : InfantMotorBehavior.RollAttempt;
                if (caregiverDist < 1.15f)
                    return InfantMotorBehavior.ReachCaregiver;
            }

            if (caregiverSpeaking && caregiverDist < 3.6f && Repeat(t * 0.18f) < 0.22f)
                return InfantMotorBehavior.HeadTurnStimulus;

            // Diverse age- & competence-modulated exploratory repertoire (NO endless static resting!).
            float slot = Repeat(t * 0.115f);
            bool readyForCrawlPlay = Milestones.RollToProne || Milestones.ProneArmProp || Milestones.QuadrupedSupport || Milestones.Crawling || ageDays >= 1.1f;
            bool readyForTummyTime = Milestones.RollToSide || Milestones.RollToProne || Milestones.ProneArmProp || ageDays >= 0.45f;

            if (readyForCrawlPlay && slot >= 0.36f && slot < 0.84f)
                return InfantMotorBehavior.CrawlExplore;
            if (Milestones.Sitting && ageDays >= 3.2f && slot >= 0.84f && slot < 0.90f)
                return InfantMotorBehavior.SitBalance;
            if (Milestones.Sitting && ageDays >= 4.5f && slot >= 0.90f && slot < 0.95f)
                return InfantMotorBehavior.PullToStand;

            if (slot < 0.14f) return InfantMotorBehavior.ExploreKickWave;
            if (slot < 0.24f) return InfantMotorBehavior.GraspExplore;
            if (slot < 0.36f) return InfantMotorBehavior.RollAttempt;
            if (slot < 0.56f) return readyForTummyTime ? InfantMotorBehavior.TummyTimeProp : InfantMotorBehavior.Stretch;
            if (slot < 0.86f) return readyForCrawlPlay ? InfantMotorBehavior.CrawlExplore : InfantMotorBehavior.PlayExploreToy;
            if (slot < 0.94f) return curiosity > 0.30f ? InfantMotorBehavior.HeadTurnStimulus : InfantMotorBehavior.PlayExploreToy;
            return InfantMotorBehavior.PlayExploreToy;
        }

        InfantJointCommand SynthesizeMotorCommand(InfantMotorBehavior behavior, InfantPostureMode posture, float t,
            float curiosity, float arousal, float stimYawRad, float stimPitchRad, float blink, float motorSkill, int seed)
        {
            float breath = (float)Math.Sin(t * 2.15f) * 6.5f;
            float stimYawDeg = Clamp(stimYawRad * 57.29578f, -44f, 44f);
            float stimPitchDeg = Clamp(stimPitchRad * 57.29578f, -18f, 26f);
            float vigor = 0.75f + 0.25f * Clamp01(0.6f * curiosity + 0.4f * arousal);

            var cmd = new InfantJointCommand
            {
                PostureMode = posture,
                Behavior = behavior,
                ChestBreath = breath,
                LeftHipRoll = -18f,
                RightHipRoll = 18f,
                LeftShoulderRoll = -24f,
                RightShoulderRoll = 24f,
                HeadYaw = stimYawDeg * 0.65f,
                HeadPitch = stimPitchDeg * 0.55f + 6f,
                EyeYawDeg = Clamp(stimYawDeg * 0.45f, -22f, 22f),
                EyePitchDeg = Clamp(stimPitchDeg * 0.45f, -14f, 14f),
                BlinkOpenness = blink,
                TargetRollAngleDeg = posture == InfantPostureMode.SideRight ? 78f
                    : posture == InfantPostureMode.SideLeft ? -78f
                    : (posture == InfantPostureMode.ProneTummyTime || posture == InfantPostureMode.QuadrupedCrawl) ? 168f : 0f
            };

            switch (behavior)
            {
                case InfantMotorBehavior.Sleeping:
                    cmd.LeftHipPitch = -22f + 3f * (float)Math.Sin(t * 0.8f);
                    cmd.RightHipPitch = -24f - 3f * (float)Math.Sin(t * 0.8f);
                    cmd.LeftKneePitch = 32f;
                    cmd.RightKneePitch = 34f;
                    cmd.LeftShoulderPitch = -18f + 3f * (float)Math.Sin(t * 0.7f);
                    cmd.RightShoulderPitch = -20f - 3f * (float)Math.Sin(t * 0.7f);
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
                    // Held infants remain ALIVE and responsive: breathe, blink, look around toward caregiver & room,
                    // wave/reach hands toward caregiver's face/collar, and kick gently!
                    float sway = (float)Math.Sin(t * 1.55f);
                    float handWave = (float)Math.Sin(t * 2.1f + 0.7f);
                    float kick = (float)Math.Sin(t * 2.4f);

                    cmd.LeftHipPitch = -38f - 14f * kick;
                    cmd.RightHipPitch = -38f + 14f * kick;
                    cmd.LeftHipRoll = -22f;
                    cmd.RightHipRoll = 22f;
                    cmd.LeftKneePitch = 46f + 18f * (0.5f - 0.5f * kick);
                    cmd.RightKneePitch = 46f + 18f * (0.5f + 0.5f * kick);

                    // Left arm gently curls/waves upward; right arm actively reaches/explores!
                    cmd.LeftShoulderPitch = -36f - 18f * handWave;
                    cmd.RightShoulderPitch = -46f - 22f * sway;
                    cmd.LeftShoulderRoll = -32f - 10f * (0.5f + 0.5f * handWave);
                    cmd.RightShoulderRoll = 32f + 10f * (0.5f + 0.5f * sway);
                    cmd.LeftElbowPitch = -48f - 22f * (0.5f + 0.5f * sway);
                    cmd.RightElbowPitch = -42f - 26f * (0.5f - 0.5f * handWave);

                    // Active head turning & visual tracking while cradled!
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.72f + 16f * (float)Math.Sin(t * 1.25f), -32f, 32f);
                    cmd.HeadPitch = Clamp(8f + stimPitchDeg * 0.5f + 5f * (float)Math.Sin(t * 1.4f), -14f, 22f);
                    cmd.HandGrasp = 0.45f + 0.40f * (0.5f + 0.5f * (float)Math.Sin(t * 2.6f));
                    cmd.VocalIntensity = CryIntensity > 0.16f ? CryIntensity * 0.58f : (CareComfort > 0.55f ? 0.16f : 0.08f);
                    cmd.IsCrying = CryIntensity > 0.24f;
                    break;
                }

                case InfantMotorBehavior.AgitatedCryFlail:
                {
                    float f = 3.8f + 1.8f * Agitation;
                    float kL = (float)Math.Sin(t * f);
                    float kR = (float)Math.Sin(t * f + 2.75f);
                    float aL = (float)Math.Sin(t * (f * 1.12f) + 0.6f);
                    float aR = (float)Math.Sin(t * (f * 1.05f) + 3.4f);
                    float amp = 0.75f + 0.25f * Agitation;

                    cmd.LeftHipPitch = -52f - 28f * amp * kL;
                    cmd.RightHipPitch = -52f - 28f * amp * kR;
                    cmd.LeftHipRoll = -18f - 10f * (0.5f + 0.5f * kL);
                    cmd.RightHipRoll = 18f + 10f * (0.5f + 0.5f * kR);
                    cmd.LeftKneePitch = 42f + 34f * amp * (0.5f - 0.5f * kL);
                    cmd.RightKneePitch = 42f + 34f * amp * (0.5f - 0.5f * kR);

                    cmd.LeftShoulderPitch = -54f - 30f * amp * aL;
                    cmd.RightShoulderPitch = -54f - 30f * amp * aR;
                    cmd.LeftShoulderRoll = -26f - 24f * (0.5f + 0.5f * aL);
                    cmd.RightShoulderRoll = 26f + 24f * (0.5f + 0.5f * aR);
                    cmd.LeftElbowPitch = -36f - 34f * (0.5f + 0.5f * aR);
                    cmd.RightElbowPitch = -36f - 34f * (0.5f + 0.5f * aL);

                    cmd.HeadYaw = 28f * (float)Math.Sin(t * 2.6f);
                    cmd.HeadPitch = -8f + 10f * (float)Math.Sin(t * 3.1f);
                    cmd.TrunkRoll = 16f * (float)Math.Sin(t * 2.2f);
                    cmd.HandGrasp = 0.85f;
                    cmd.VocalIntensity = Clamp(0.38f + 0.52f * CryIntensity, 0.35f, 0.90f);
                    cmd.IsCrying = true;
                    break;
                }

                case InfantMotorBehavior.StartleMoro:
                {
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
                    cmd.VocalIntensity = 0.45f * s;
                    cmd.IsCrying = s > 0.45f;
                    break;
                }

                case InfantMotorBehavior.RollAttempt:
                {
                    // Full dynamic roll torque across side -> stomach! No artificial 26-deg ceiling.
                    float dir = posture == InfantPostureMode.SideLeft ? -1f : 1f;
                    float effort = 0.55f + 0.45f * (0.5f + 0.5f * (float)Math.Sin(t * 2.3f));
                    bool pushToProne = Milestones.RollToSide;
                    float targetRoll = pushToProne ? dir * 165f : dir * 92f;

                    cmd.TargetRollAngleDeg = targetRoll * effort;
                    cmd.TrunkRoll = dir * (65f + 95f * (pushToProne ? 1f : 0.35f)) * effort;
                    cmd.LeftHipPitch = dir > 0f ? -74f * effort : -22f;
                    cmd.RightHipPitch = dir < 0f ? -74f * effort : -22f;
                    cmd.LeftKneePitch = dir > 0f ? 68f * effort : 24f;
                    cmd.RightKneePitch = dir < 0f ? 68f * effort : 24f;
                    cmd.LeftShoulderPitch = dir > 0f ? -68f * effort : -34f;
                    cmd.RightShoulderPitch = dir < 0f ? -68f * effort : -34f;
                    cmd.LeftShoulderRoll = dir > 0f ? -14f : -26f;
                    cmd.RightShoulderRoll = dir < 0f ? 14f : 26f;
                    cmd.LeftElbowPitch = dir > 0f ? -62f : -42f;
                    cmd.RightElbowPitch = dir < 0f ? -62f : -42f;
                    cmd.HeadYaw = dir * 32f * effort;
                    cmd.HeadPitch = 14f;
                    cmd.HandGrasp = 0.55f;
                    break;
                }

                case InfantMotorBehavior.TummyTimeProp:
                {
                    // Prone tummy time: supports upper chest off mat using forearms/hands, lifts head, looks & reaches!
                    float sway = (float)Math.Sin(t * 1.6f);
                    float reachL = (float)Math.Sin(t * 2.1f);
                    cmd.TargetRollAngleDeg = 172f;
                    cmd.LeftShoulderPitch = -56f - 14f * Math.Max(0f, reachL);
                    cmd.RightShoulderPitch = -56f - 14f * Math.Max(0f, -reachL);
                    cmd.LeftShoulderRoll = -24f;
                    cmd.RightShoulderRoll = 24f;
                    cmd.LeftElbowPitch = -32f - 18f * (0.5f + 0.5f * sway);
                    cmd.RightElbowPitch = -32f - 18f * (0.5f - 0.5f * sway);
                    cmd.LeftHipPitch = -18f + 12f * sway;
                    cmd.RightHipPitch = -18f - 12f * sway;
                    cmd.LeftKneePitch = 28f + 22f * (0.5f + 0.5f * sway);
                    cmd.RightKneePitch = 28f + 22f * (0.5f - 0.5f * sway);
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.7f + 20f * sway, -42f, 42f);
                    cmd.HeadPitch = -22f; // Lift head up off tummy toward horizon/caregiver!
                    cmd.HandGrasp = 0.5f;
                    cmd.VocalIntensity = 0.14f;
                    break;
                }

                case InfantMotorBehavior.CrawlExplore:
                {
                    // Quadruped alternating diagonal limb crawling toward object / person of interest!
                    float phase = t * (Milestones.Crawling ? 4.8f : 4.4f);
                    float sA = (float)Math.Sin(phase); // Pair A: Left arm + Right leg
                    float sB = -sA;                    // Pair B: Right arm + Left leg

                    cmd.TargetRollAngleDeg = 180f;
                    cmd.CrawlDrive = 1.0f;
                    cmd.CrawlCyclePhaseRad = phase;
                    cmd.LeftArmStance = sA >= 0f;
                    cmd.RightLegStance = sA >= 0f;
                    cmd.RightArmStance = sB >= 0f;
                    cmd.LeftLegStance = sB >= 0f;

                    // Stance limbs extend & sweep back against mat; swing limbs flex slightly & reach forward.
                    cmd.LeftShoulderPitch = sA >= 0f ? (-62f + 16f * sA) : (-88f + 6f * sA);
                    cmd.RightShoulderPitch = sB >= 0f ? (-62f + 16f * sB) : (-88f + 6f * sB);
                    cmd.LeftShoulderRoll = -18f;
                    cmd.RightShoulderRoll = 18f;
                    cmd.LeftElbowPitch = sA >= 0f ? -8f : -48f;
                    cmd.RightElbowPitch = sB >= 0f ? -8f : -48f;

                    cmd.LeftHipPitch = sB >= 0f ? (-64f + 16f * sB) : (-88f + 6f * sB);
                    cmd.RightHipPitch = sA >= 0f ? (-64f + 16f * sA) : (-88f + 6f * sA);
                    cmd.LeftKneePitch = sB >= 0f ? 74f : 94f;
                    cmd.RightKneePitch = sA >= 0f ? 74f : 94f;

                    cmd.HeadYaw = Clamp(stimYawDeg * 0.75f, -38f, 38f);
                    cmd.HeadPitch = -24f;
                    cmd.HandGrasp = 0.35f;
                    cmd.VocalIntensity = 0.15f;
                    break;
                }

                case InfantMotorBehavior.SitBalance:
                {
                    float sway = (float)Math.Sin(t * 1.4f);
                    float armL = (float)Math.Sin(t * 2.2f);
                    cmd.LeftHipPitch = -78f;
                    cmd.RightHipPitch = -78f;
                    cmd.LeftKneePitch = 42f;
                    cmd.RightKneePitch = 42f;
                    cmd.LeftShoulderPitch = -48f - 22f * armL;
                    cmd.RightShoulderPitch = -48f + 22f * sway;
                    cmd.LeftShoulderRoll = -24f;
                    cmd.RightShoulderRoll = 24f;
                    cmd.LeftElbowPitch = -36f;
                    cmd.RightElbowPitch = -36f;
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.75f + 15f * sway, -42f, 42f);
                    cmd.HeadPitch = stimPitchDeg * 0.5f;
                    cmd.HandGrasp = 0.6f;
                    break;
                }

                case InfantMotorBehavior.PullToStand:
                {
                    float bal = (float)Math.Sin(t * 2.0f);
                    cmd.LeftHipPitch = -14f + 12f * bal;
                    cmd.RightHipPitch = -14f - 12f * bal;
                    cmd.LeftKneePitch = 18f + 14f * Math.Abs(bal);
                    cmd.RightKneePitch = 18f + 14f * Math.Abs(bal);
                    cmd.LeftShoulderPitch = -52f + 16f * bal;
                    cmd.RightShoulderPitch = -52f - 16f * bal;
                    cmd.LeftShoulderRoll = -28f;
                    cmd.RightShoulderRoll = 28f;
                    cmd.LeftElbowPitch = -28f;
                    cmd.RightElbowPitch = -28f;
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.7f, -36f, 36f);
                    break;
                }

                case InfantMotorBehavior.PlayExploreToy:
                case InfantMotorBehavior.ReachCaregiver:
                {
                    float pulse = (float)Math.Sin(t * 2.5f);
                    bool rightArmBias = ((seed + (int)(t * 0.2f)) & 1) == 0;
                    cmd.LeftShoulderPitch = -64f - (rightArmBias ? 10f : 22f) * pulse;
                    cmd.RightShoulderPitch = -64f + (rightArmBias ? 22f : 10f) * pulse;
                    cmd.LeftShoulderRoll = -22f - 12f * (0.5f + 0.5f * pulse);
                    cmd.RightShoulderRoll = 22f + 12f * (0.5f - 0.5f * pulse);
                    cmd.LeftElbowPitch = -26f - 22f * (0.5f + 0.5f * pulse);
                    cmd.RightElbowPitch = -26f - 22f * (0.5f - 0.5f * pulse);
                    cmd.LeftHipPitch = -42f - 18f * pulse;
                    cmd.RightHipPitch = -42f + 18f * pulse;
                    cmd.LeftKneePitch = 40f + 22f * (0.5f - 0.5f * pulse);
                    cmd.RightKneePitch = 40f + 22f * (0.5f + 0.5f * pulse);
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.8f, -42f, 42f);
                    cmd.HeadPitch = 12f;
                    cmd.HandGrasp = 0.5f + 0.45f * (float)Math.Sin(t * 3.5f);
                    cmd.VocalIntensity = 0.18f;
                    break;
                }

                case InfantMotorBehavior.Stretch:
                {
                    float s = 0.5f + 0.5f * (float)Math.Sin(t * 1.25f);
                    cmd.LeftShoulderPitch = -28f - 52f * s;
                    cmd.RightShoulderPitch = -28f - 52f * s;
                    cmd.LeftShoulderRoll = -26f - 28f * s;
                    cmd.RightShoulderRoll = 26f + 28f * s;
                    cmd.LeftElbowPitch = -42f * (1f - s) - 10f;
                    cmd.RightElbowPitch = -42f * (1f - s) - 10f;
                    cmd.LeftHipPitch = -18f - 38f * (1f - s);
                    cmd.RightHipPitch = -18f - 38f * (1f - s);
                    cmd.LeftKneePitch = 16f + 46f * (1f - s);
                    cmd.RightKneePitch = 16f + 46f * (1f - s);
                    cmd.HeadYaw = 14f * (float)Math.Sin(t * 0.9f);
                    cmd.HeadPitch = -8f * s + 6f;
                    cmd.HandGrasp = 0.15f + 0.65f * (1f - s);
                    break;
                }

                case InfantMotorBehavior.GraspExplore:
                {
                    float wL = (float)Math.Sin(t * 2.1f);
                    float wR = (float)Math.Sin(t * 1.8f + 1.4f);
                    cmd.LeftShoulderPitch = -64f - 16f * wL;
                    cmd.RightShoulderPitch = -58f - 16f * wR;
                    cmd.LeftShoulderRoll = -20f - 12f * (0.5f + 0.5f * wL);
                    cmd.RightShoulderRoll = 20f + 12f * (0.5f + 0.5f * wR);
                    cmd.LeftElbowPitch = -48f - 22f * (0.5f + 0.5f * wL);
                    cmd.RightElbowPitch = -44f - 22f * (0.5f + 0.5f * wR);
                    cmd.LeftHipPitch = -36f - 18f * wR;
                    cmd.RightHipPitch = -36f + 18f * wL;
                    cmd.LeftKneePitch = 38f + 18f * (0.5f + 0.5f * wL);
                    cmd.RightKneePitch = 38f + 18f * (0.5f - 0.5f * wR);
                    cmd.HeadYaw = 24f * wL;
                    cmd.HeadPitch = 16f;
                    cmd.HandGrasp = 0.5f + 0.45f * (float)Math.Sin(t * 3.2f);
                    cmd.VocalIntensity = 0.16f;
                    break;
                }

                case InfantMotorBehavior.HeadTurnStimulus:
                {
                    float kick = (float)Math.Sin(t * 2.2f);
                    cmd.HeadYaw = stimYawDeg;
                    cmd.HeadPitch = 12f;
                    cmd.LeftHipPitch = -38f - 20f * kick;
                    cmd.RightHipPitch = -38f + 20f * kick;
                    cmd.LeftKneePitch = 38f + 22f * (0.5f - 0.5f * kick);
                    cmd.RightKneePitch = 38f + 22f * (0.5f + 0.5f * kick);
                    cmd.LeftShoulderPitch = -46f - 18f * kick;
                    cmd.RightShoulderPitch = -46f + 18f * kick;
                    cmd.LeftShoulderRoll = -24f;
                    cmd.RightShoulderRoll = 24f;
                    cmd.LeftElbowPitch = -36f;
                    cmd.RightElbowPitch = -36f;
                    cmd.HandGrasp = 0.45f;
                    cmd.VocalIntensity = 0.15f;
                    break;
                }

                case InfantMotorBehavior.CalmRest:
                {
                    float w = (float)Math.Sin(t * 1.4f);
                    cmd.LeftHipPitch = -32f - 12f * w;
                    cmd.RightHipPitch = -32f + 12f * w;
                    cmd.LeftKneePitch = 36f + 12f * w;
                    cmd.RightKneePitch = 36f - 12f * w;
                    cmd.LeftShoulderPitch = -30f - 12f * w;
                    cmd.RightShoulderPitch = -30f + 12f * w;
                    cmd.LeftShoulderRoll = -22f;
                    cmd.RightShoulderRoll = 22f;
                    cmd.LeftElbowPitch = -38f;
                    cmd.RightElbowPitch = -38f;
                    cmd.HeadYaw = Clamp(stimYawDeg * 0.45f + 12f * (float)Math.Sin(t * 0.8f), -35f, 35f);
                    cmd.HeadPitch = 8f;
                    cmd.HandGrasp = 0.4f;
                    break;
                }

                default: // ExploreKickWave
                {
                    float kL = (float)Math.Sin(t * 2.65f);
                    float kR = (float)Math.Sin(t * 2.65f + 3.0f);
                    float aL = (float)Math.Sin(t * 2.15f + 0.8f);
                    float aR = (float)Math.Sin(t * 1.95f + 2.4f);

                    cmd.LeftHipPitch = -44f - 28f * vigor * kL;
                    cmd.RightHipPitch = -44f - 28f * vigor * kR;
                    cmd.LeftHipRoll = -18f - 10f * (0.5f + 0.5f * kL);
                    cmd.RightHipRoll = 18f + 10f * (0.5f + 0.5f * kR);
                    cmd.LeftKneePitch = 38f + 32f * vigor * (0.5f - 0.5f * kL);
                    cmd.RightKneePitch = 38f + 32f * vigor * (0.5f - 0.5f * kR);

                    cmd.LeftShoulderPitch = -46f - 28f * vigor * aL;
                    cmd.RightShoulderPitch = -46f - 28f * vigor * aR;
                    cmd.LeftShoulderRoll = -24f - 18f * (0.5f + 0.5f * aL);
                    cmd.RightShoulderRoll = 24f + 18f * (0.5f + 0.5f * aR);
                    cmd.LeftElbowPitch = -30f - 28f * (0.5f + 0.5f * aR);
                    cmd.RightElbowPitch = -30f - 28f * (0.5f + 0.5f * aL);

                    cmd.HeadYaw = Clamp(stimYawDeg * 0.65f + 18f * (float)Math.Sin(t * 1.15f), -42f, 42f);
                    cmd.HeadPitch = 10f + 6f * (float)Math.Sin(t * 1.5f);
                    cmd.TrunkRoll = 12f * (float)Math.Sin(t * 1.3f);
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
                        : "express distress vocally and physically";
                    feasible = true;
                    result = BeingHeld ? "being held and comforted" : $"crying & kicking (intensity {CryIntensity:0.00})";
                    break;

                case InfantMotorBehavior.CradledCalm:
                    action = CarePhase == CaregivingPhase.Feeding ? "feed-and-observe" : "bond-look-and-move-in-arms";
                    motivation = $"warmth & curiosity toward {AttentionTargetLabel}";
                    predicted = "stay supported while tracking caregiver face/voice and flexing limbs";
                    feasible = true;
                    result = $"held cleanly (headSupport={HeadSupported}), looking & moving arms/legs";
                    break;

                case InfantMotorBehavior.RollAttempt:
                    action = "attempt-roll-over";
                    motivation = "curiosity & postural weight-shift exploration";
                    predicted = "rotate torso onto side or stomach";
                    feasible = Milestones.RollToSide || stage >= MotorStage.Roll || motorSkill >= 0.25f;
                    result = $"max roll {Milestones.MaxMeasuredRollDeg:0.0} deg (side={Milestones.RollToSide}, prone={Milestones.RollToProne})";
                    break;

                case InfantMotorBehavior.TummyTimeProp:
                    action = "tummy-time-arm-prop";
                    motivation = $"lift chest to see {AttentionTargetLabel}";
                    predicted = "push upper body off mat with forearms";
                    feasible = Milestones.RollToSide || Milestones.RollToProne || stage >= MotorStage.Roll;
                    result = $"max chest lift {Milestones.MaxMeasuredChestLiftM:0.000} m (prop={Milestones.ProneArmProp})";
                    break;

                case InfantMotorBehavior.CrawlExplore:
                    action = $"crawl-toward-{AttentionTargetLabel}";
                    motivation = $"curiosity ({PersistentCuriosity:0.00}) toward {AttentionTargetLabel}";
                    predicted = "coordinate alternating hands and knees to travel across mat";
                    feasible = Milestones.QuadrupedSupport || Milestones.ProneArmProp || stage >= MotorStage.Crawl;
                    result = $"quadruped={Milestones.QuadrupedSupport}, totalCrawl={Milestones.TotalCrawlDistanceM:0.00} m";
                    break;

                case InfantMotorBehavior.SitBalance:
                    action = "balance-upright-sitting";
                    motivation = "free hands to explore toys while upright";
                    predicted = "maintain trunk balance over hips";
                    feasible = Milestones.Crawling;
                    result = $"sit progress {Milestones.SitProgress:P0}";
                    break;

                case InfantMotorBehavior.PullToStand:
                    action = "attempt-upright-stand";
                    motivation = "curiosity about higher view & caregiver height";
                    predicted = "shift weight over feet";
                    feasible = Milestones.Sitting;
                    result = $"stand progress {Milestones.StandProgress:P0}";
                    break;

                case InfantMotorBehavior.ReachCaregiver:
                case InfantMotorBehavior.PlayExploreToy:
                    action = $"reach-for-{AttentionTargetLabel}";
                    motivation = $"curiosity toward {AttentionTargetLabel}";
                    predicted = "extend hands and track visually";
                    feasible = caregiverDist < 0.95f || Milestones.Crawling || behavior == InfantMotorBehavior.PlayExploreToy;
                    result = feasible ? $"reaching toward {AttentionTargetLabel}" : $"arms lifted; {AttentionTargetLabel} {caregiverDist:0.00}m away";
                    break;

                case InfantMotorBehavior.GraspExplore:
                    action = "inspect-and-grasp-hands";
                    motivation = "curiosity & sensorimotor discovery";
                    predicted = "bring hands into field of view";
                    feasible = true;
                    result = "lifting forearms and flexing fingers";
                    break;

                case InfantMotorBehavior.HeadTurnStimulus:
                    action = $"orient-toward-{AttentionTargetLabel}";
                    motivation = "auditory/visual attention";
                    predicted = $"look toward {AttentionTargetLabel}";
                    feasible = true;
                    result = "turning head and eyes toward sensory cue";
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
                    predicted = "recover energy and consolidate day's experiences";
                    feasible = true;
                    result = "sleeping calmly";
                    break;

                default:
                    action = behavior == InfantMotorBehavior.Stretch ? "stretch-body" : "kick-and-wave-explore";
                    motivation = $"comfortable curiosity ({PersistentCuriosity:0.00})";
                    predicted = "discover limb range and floor feedback";
                    feasible = true;
                    result = "active kicks, arm waves, and looking around";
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

        public Dictionary<string, object> ToData()
        {
            var dict = new Dictionary<string, object>
            {
                { "loneliness", Loneliness },
                { "discomfort", Discomfort },
                { "careComfort", CareComfort },
                { "persistentCuriosity", PersistentCuriosity },
                { "motorPrecision", MotorPrecision },
                { "postureMode", (int)PostureMode },
                { "careEpisodes", CareEpisodesReceived },
                { "cryAssoc", CryToCareAssociation },
                { "fam0", CaregiverFamiliarity[0] },
                { "fam1", CaregiverFamiliarity[1] },
                { "trust0", CaregiverTrust[0] },
                { "trust1", CaregiverTrust[1] },
                { "resp0", CaregiverResponseCount[0] },
                { "resp1", CaregiverResponseCount[1] },
                { "posX", LastPhysicalPosX },
                { "posZ", LastPhysicalPosZ },
                { "yawDeg", LastPhysicalYawDeg },
                { "hasPose", HasSavedPhysicalPose ? 1 : 0 },
                { "beingHeld", BeingHeld ? 1 : 0 },
                { "heldBySeat", HeldBySeat },
                { "headSup", HeadSupported ? 1 : 0 },
                { "carePhase", (int)CarePhase },
                { "msMask", EncodeMilestoneMask() },
                { "msRollDeg", Milestones.MaxMeasuredRollDeg },
                { "msChestLift", Milestones.MaxMeasuredChestLiftM },
                { "msCrawlM", Milestones.TotalCrawlDistanceM },
                { "msAltCycles", Milestones.AlternatingLimbCycles },
                { "msGoalProgM", Milestones.ForwardGoalProgressM },
                { "msCrawlSec", Milestones.SustainedCrawlSeconds },
                { "msCrawlSpd", Milestones.PeakCrawlSpeedMps },
                { "msHeadP", Milestones.HeadControlProgress },
                { "msReachP", Milestones.ReachGraspProgress },
                { "msRollSP", Milestones.RollSideProgress },
                { "msRollPP", Milestones.RollProneProgress },
                { "msPropP", Milestones.PronePropProgress },
                { "msQuadP", Milestones.QuadrupedProgress },
                { "msCrawlP", Milestones.CrawlProgress },
                { "msSitP", Milestones.SitProgress },
                { "msStandP", Milestones.StandProgress }
            };
            if (PhysicalSnapshot != null && PhysicalSnapshot.Valid)
                dict["physSnap"] = PhysicalSnapshot.ToData();
            return dict;
        }

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            Reset();
            if (data.ContainsKey("loneliness")) Loneliness = MiniJson.AsFloat(data["loneliness"]);
            if (data.ContainsKey("discomfort")) Discomfort = MiniJson.AsFloat(data["discomfort"]);
            if (data.ContainsKey("careComfort")) CareComfort = MiniJson.AsFloat(data["careComfort"]);
            if (data.ContainsKey("persistentCuriosity")) PersistentCuriosity = Clamp(MiniJson.AsFloat(data["persistentCuriosity"]), 0.42f, 0.96f);
            if (data.ContainsKey("motorPrecision")) MotorPrecision = Clamp01(MiniJson.AsFloat(data["motorPrecision"]));
            if (data.ContainsKey("postureMode"))
            {
                int pm = MiniJson.AsInt(data["postureMode"]);
                if (Enum.IsDefined(typeof(InfantPostureMode), (byte)pm)) PostureMode = (InfantPostureMode)pm;
            }
            if (data.ContainsKey("careEpisodes")) CareEpisodesReceived = MiniJson.AsInt(data["careEpisodes"]);
            if (data.ContainsKey("cryAssoc")) CryToCareAssociation = Clamp01(MiniJson.AsFloat(data["cryAssoc"]));
            if (data.ContainsKey("fam0")) CaregiverFamiliarity[0] = Clamp01(MiniJson.AsFloat(data["fam0"]));
            if (data.ContainsKey("fam1")) CaregiverFamiliarity[1] = Clamp01(MiniJson.AsFloat(data["fam1"]));
            if (data.ContainsKey("trust0")) CaregiverTrust[0] = Clamp01(MiniJson.AsFloat(data["trust0"]));
            if (data.ContainsKey("trust1")) CaregiverTrust[1] = Clamp01(MiniJson.AsFloat(data["trust1"]));
            if (data.ContainsKey("resp0")) CaregiverResponseCount[0] = MiniJson.AsInt(data["resp0"]);
            if (data.ContainsKey("resp1")) CaregiverResponseCount[1] = MiniJson.AsInt(data["resp1"]);
            if (data.ContainsKey("posX")) LastPhysicalPosX = MiniJson.AsFloat(data["posX"]);
            if (data.ContainsKey("posZ")) LastPhysicalPosZ = MiniJson.AsFloat(data["posZ"]);
            if (data.ContainsKey("yawDeg")) LastPhysicalYawDeg = MiniJson.AsFloat(data["yawDeg"]);
            if (data.ContainsKey("hasPose")) HasSavedPhysicalPose = MiniJson.AsInt(data["hasPose"]) != 0;
            if (data.ContainsKey("beingHeld")) BeingHeld = MiniJson.AsInt(data["beingHeld"]) != 0;
            if (data.ContainsKey("heldBySeat")) HeldBySeat = MiniJson.AsInt(data["heldBySeat"]);
            if (data.ContainsKey("headSup")) HeadSupported = MiniJson.AsInt(data["headSup"]) != 0;
            if (data.ContainsKey("carePhase"))
            {
                int cp = MiniJson.AsInt(data["carePhase"]);
                if (Enum.IsDefined(typeof(CaregivingPhase), (byte)cp)) CarePhase = (CaregivingPhase)cp;
            }
            if (data.ContainsKey("physSnap") && data["physSnap"] is Dictionary<string, object> psDict)
                PhysicalSnapshot = InfantPhysicalSnapshot.FromData(psDict);
            if (data.ContainsKey("msMask")) DecodeMilestoneMask(MiniJson.AsInt(data["msMask"]));
            if (data.ContainsKey("msRollDeg")) Milestones.MaxMeasuredRollDeg = MiniJson.AsFloat(data["msRollDeg"]);
            if (data.ContainsKey("msChestLift")) Milestones.MaxMeasuredChestLiftM = MiniJson.AsFloat(data["msChestLift"]);
            if (data.ContainsKey("msCrawlM")) Milestones.TotalCrawlDistanceM = MiniJson.AsFloat(data["msCrawlM"]);
            if (data.ContainsKey("msAltCycles")) Milestones.AlternatingLimbCycles = MiniJson.AsInt(data["msAltCycles"]);
            if (data.ContainsKey("msGoalProgM")) Milestones.ForwardGoalProgressM = MiniJson.AsFloat(data["msGoalProgM"]);
            if (data.ContainsKey("msCrawlSec")) Milestones.SustainedCrawlSeconds = MiniJson.AsFloat(data["msCrawlSec"]);
            if (data.ContainsKey("msCrawlSpd")) Milestones.PeakCrawlSpeedMps = MiniJson.AsFloat(data["msCrawlSpd"]);
            if (data.ContainsKey("msHeadP")) Milestones.HeadControlProgress = Clamp01(MiniJson.AsFloat(data["msHeadP"]));
            if (data.ContainsKey("msReachP")) Milestones.ReachGraspProgress = Clamp01(MiniJson.AsFloat(data["msReachP"]));
            if (data.ContainsKey("msRollSP")) Milestones.RollSideProgress = Clamp01(MiniJson.AsFloat(data["msRollSP"]));
            if (data.ContainsKey("msRollPP")) Milestones.RollProneProgress = Clamp01(MiniJson.AsFloat(data["msRollPP"]));
            if (data.ContainsKey("msPropP")) Milestones.PronePropProgress = Clamp01(MiniJson.AsFloat(data["msPropP"]));
            if (data.ContainsKey("msQuadP")) Milestones.QuadrupedProgress = Clamp01(MiniJson.AsFloat(data["msQuadP"]));
            if (data.ContainsKey("msCrawlP")) Milestones.CrawlProgress = Clamp01(MiniJson.AsFloat(data["msCrawlP"]));
            if (data.ContainsKey("msSitP")) Milestones.SitProgress = Clamp01(MiniJson.AsFloat(data["msSitP"]));
            if (data.ContainsKey("msStandP")) Milestones.StandProgress = Clamp01(MiniJson.AsFloat(data["msStandP"]));
        }

        int EncodeMilestoneMask()
        {
            int mask = 0;
            if (Milestones.HeadControl) mask |= 1 << 0;
            if (Milestones.ReachGrasp) mask |= 1 << 1;
            if (Milestones.RollToSide) mask |= 1 << 2;
            if (Milestones.RollToProne) mask |= 1 << 3;
            if (Milestones.ProneArmProp) mask |= 1 << 4;
            if (Milestones.QuadrupedSupport) mask |= 1 << 5;
            if (Milestones.Crawling) mask |= 1 << 6;
            if (Milestones.Sitting) mask |= 1 << 7;
            if (Milestones.Standing) mask |= 1 << 8;
            if (Milestones.Walking) mask |= 1 << 9;
            return mask;
        }

        void DecodeMilestoneMask(int mask)
        {
            Milestones.HeadControl = (mask & (1 << 0)) != 0;
            Milestones.ReachGrasp = (mask & (1 << 1)) != 0;
            Milestones.RollToSide = (mask & (1 << 2)) != 0;
            Milestones.RollToProne = (mask & (1 << 3)) != 0;
            Milestones.ProneArmProp = (mask & (1 << 4)) != 0;
            Milestones.QuadrupedSupport = (mask & (1 << 5)) != 0;
            Milestones.Crawling = (mask & (1 << 6)) != 0;
            Milestones.Sitting = (mask & (1 << 7)) != 0;
            Milestones.Standing = (mask & (1 << 8)) != 0;
            Milestones.Walking = (mask & (1 << 9)) != 0;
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
