using System;
using System.IO;
using DreamMachine.Sim;

namespace DreamMachine.Body
{
    public enum AgeGait : byte
    {
        Crawl = 0,
        Cruise = 1,
        Walk = 2
    }

    /// <summary>One posed frame of age-based locomotion. The view only plays it.</summary>
    public struct LocomotionSample
    {
        public AgeGait Gait;
        public float Distance;
        public float OffsetX;
        public float OffsetZ;
        public float Yaw;
        public float Breath;
        public float HeadYaw;
        public float HeadPitch;
        public float LeftHip;
        public float LeftKnee;
        public float RightHip;
        public float RightKnee;
        public float LeftShoulder;
        public float RightShoulder;
        public float PelvisDrop;
        public float HipHeight;
        public bool Traveling;
        public MotorStage Stage;
        public float HeightScale;
        public float Strength;
        public float Hesitation;
        public bool Intent;
        public bool Scripted;
        public int Overlaps;
        public bool LeftStance;
        public bool RightStance;
        public float LeftPlantX;
        public float LeftPlantZ;
        public float RightPlantX;
        public float RightPlantZ;
    }

    public static class AgeLocomotion
    {
        public const float MaxTurnRadians = 2.1f;

        public static AgeGait Select(float ageDays)
        {
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Toddler)) return AgeGait.Crawl;
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Child)) return AgeGait.Cruise;
            return AgeGait.Walk;
        }

        public static float Stride(AgeGait gait)
        {
            if (gait == AgeGait.Crawl) return 0.16f;
            if (gait == AgeGait.Cruise) return 0.20f;
            return 0.30f;
        }

        public static float Cadence(AgeGait gait)
        {
            if (gait == AgeGait.Crawl) return 1f;
            if (gait == AgeGait.Cruise) return 1.4f;
            return 1.6f;
        }

        public static float Speed(AgeGait gait) => Stride(gait) * Cadence(gait);

        public static AgeGait FromStage(MotorStage stage)
        {
            if (stage == MotorStage.Walk) return AgeGait.Walk;
            if (stage == MotorStage.Stand) return AgeGait.Cruise;
            return AgeGait.Crawl;
        }

        public static float TurnToward(float heading, float desired, float maxStep)
        {
            if (maxStep < 0f) maxStep = 0f;
            float delta = desired - heading;
            delta = (float)Math.IEEERemainder(delta, Math.PI * 2.0);
            if (delta > maxStep) delta = maxStep;
            if (delta < -maxStep) delta = -maxStep;
            return heading + delta;
        }

        public static void SolveLeg(float thigh, float shin, float forward, float down, out float hip, out float knee)
        {
            var leg = GroundedGait.FitLeg(thigh, shin, down, forward);
            hip = leg.Hip;
            knee = leg.Knee;
        }

        public static float HipHeightForFoot(float thigh, float shin, float horizontal, float groundY)
        {
            float reach = (thigh + shin) * 0.94f;
            if (horizontal < 0f) horizontal = 0f;
            if (horizontal > reach) horizontal = reach;
            float drop = (float)Math.Sqrt(reach * reach - horizontal * horizontal);
            return groundY + drop * 0.72f + thigh * 0.15f;
        }
    }

    /// <summary>Newborn height is about 0.3 of adult height. Growth is slow across sim days.</summary>
    public static class BodyGrowth
    {
        public const float NewbornFraction = 0.30f;
        public const float DaysToNearAdult = 900f;

        public static float HeightFraction(float ageDays)
        {
            if (ageDays < 0f) ageDays = 0f;
            float grown = 1f - (float)Math.Exp(-ageDays / DaysToNearAdult);
            return NewbornFraction + (1f - NewbornFraction) * grown;
        }

        public static float DevelopmentDays(float ageDays)
        {
            float t = (HeightFraction(ageDays) - NewbornFraction) / (1f - NewbornFraction);
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return t * HumanoidAnatomy.AdultAgeDays;
        }

        public static float MassScale(float heightFraction)
        {
            float s = heightFraction < 0.05f ? 0.05f : heightFraction;
            return s * s * s;
        }
    }

    /// <summary>
    /// Per-person locomotor. Stance feet stay planted. Speed is stride times cadence.
    /// Infants are untrained. A scripted gait is only the adult and mentor fallback.
    /// </summary>
    public sealed class FamilyWalker
    {
        public float Distance;
        public float Phase;
        public float Heading;
        public float RootX;
        public float RootZ;
        public LocomotionSample Pose;
        public bool GaitDriver;
        public bool BreathDriver;
        public bool LookDriver;
        public bool SpringHair;
        public bool SpringCloth;
        public bool Driven;
        public bool ScriptedFallback;
        public MotorStage Stage = MotorStage.Lie;
        public float Skill;
        public float RollSkill, CrawlSkill, StandSkill, WalkSkill;
        public float RollAge = -1f, CrawlAge = -1f, StandAge = -1f, WalkAge = -1f;
        public int PracticeCount;
        public bool UseExternalPhysicalFeedback;
        public float InitialAttemptError;
        public float LastAttemptError;
        public float ExplorationNoise = 0.28f;
        public int ConsolidatedDays;
        public int PhysicalAttempts;
        public int PhysicalSuccesses;
        bool _resumed;
        bool _leftHeld;
        bool _rightHeld;
        float _leftX, _leftZ, _rightX, _rightZ;

        public void AddLocomotionComponents()
        {
            GaitDriver = true;
            BreathDriver = true;
            LookDriver = true;
            SpringHair = true;
            SpringCloth = true;
        }

        public MotorStage ShownStage => Pose.Stage;

        public void ResumeLivedAge(float ageDays)
        {
            if (_resumed) return;
            _resumed = true;
            int gifts = (int)(ageDays / 40f);
            if (gifts > 16) gifts = 16;
            for (int i = 0; i < gifts; i++) PracticeContact(ageDays);
        }

        public void PracticeContact(float ageDays)
        {
            MotorStage next = Stage + 1;
            if (next > MotorStage.Walk) return;
            AddSkill(next, MotorStages.PracticeStep, ageDays);
            Stage = MotorStages.Unlocked(new MotorSkills
            {
                Roll = RollSkill,
                Crawl = CrawlSkill,
                Stand = StandSkill,
                Walk = WalkSkill
            });
            Skill = SkillOf(Stage);
            PracticeCount++;
        }

        public void Step(float ageDays, float dt, float time, bool awake, float lookX, float lookZ)
        {
            if (!GaitDriver) AddLocomotionComponents();
            if (dt < 0f) dt = 0f;
            bool scripted = ScriptedFallback;
            if (!scripted)
            {
                Learn(ageDays, dt, time, awake, lookX, lookZ);
                Driven = true;
                return;
            }
            AgeGait gait = AgeLocomotion.Select(ageDays < 1f ? 2f : ageDays);
            float stride = AgeLocomotion.Stride(gait);
            float speed = awake ? AgeLocomotion.Speed(gait) : 0f;
            float desired = Heading;
            float away = RootX * RootX + RootZ * RootZ;
            if (speed > 0f && away > 0.81f)
                desired = (float)Math.Atan2(-RootX, -RootZ);
            else if (speed > 0f)
            {
                float ahead = Phase + (float)Math.PI * 0.5f;
                desired = gait == AgeGait.Cruise ? ahead + 0.22f * (float)Math.Sin(Distance * 6f) : ahead;
            }
            Heading = AgeLocomotion.TurnToward(Heading, desired, AgeLocomotion.MaxTurnRadians * dt);
            if (speed > 0f)
            {
                Distance += speed * dt;
                RootX += (float)Math.Sin(Heading) * speed * dt;
                RootZ += (float)Math.Cos(Heading) * speed * dt;
                Phase += speed / (gait == AgeGait.Crawl ? 0.34f : gait == AgeGait.Cruise ? 0.5f : 0.72f) * dt;
            }
            bool crawl = gait == AgeGait.Crawl;
            float thigh = crawl ? 0.22f : 0.4f;
            float shin = crawl ? 0.2f : 0.38f;
            float leftPhase = Repeat(Distance / stride);
            float rightPhase = Repeat(Distance / stride + 0.5f);
            bool leftStance = leftPhase < 0.5f;
            bool rightStance = rightPhase < 0.5f;
            Hold(leftStance, ref _leftHeld, ref _leftX, ref _leftZ, -0.09f);
            Hold(rightStance, ref _rightHeld, ref _rightX, ref _rightZ, 0.09f);
            float ground = 0f;
            float hip = crawl ? 0.22f : 0.78f;
            if (leftStance) hip = Lower(hip, AgeLocomotion.HipHeightForFoot(thigh, shin, Horiz(_leftX, _leftZ), ground));
            if (rightStance) hip = Lower(hip, AgeLocomotion.HipHeightForFoot(thigh, shin, Horiz(_rightX, _rightZ), ground));
            float localLeft = ForwardOf(_leftX, _leftZ);
            float localRight = ForwardOf(_rightX, _rightZ);
            AgeLocomotion.SolveLeg(thigh, shin, localLeft, hip - ground, out float leftHip, out float leftKnee);
            AgeLocomotion.SolveLeg(thigh, shin, localRight, hip - ground, out float rightHip, out float rightKnee);
            float swing = (float)Math.Sin(leftPhase * Math.PI * 2.0);
            Pose = new LocomotionSample
            {
                Gait = gait,
                Distance = Distance,
                OffsetX = RootX,
                OffsetZ = RootZ,
                Yaw = Heading + (gait == AgeGait.Cruise ? 0.22f * (float)Math.Sin(Distance * 6f) : 0.04f * (float)Math.Sin(time * 0.7f)),
                Breath = (float)Math.Sin(time * 1.7f) * 0.05f,
                LeftHip = crawl ? 1.2f + 0.38f * (leftPhase < 0.5f ? leftPhase : 1f - leftPhase) : leftHip,
                LeftKnee = crawl ? 1.45f : leftKnee,
                RightHip = crawl ? 1.05f + 0.38f * rightPhase : rightHip,
                RightKnee = crawl ? 1.45f : rightKnee,
                LeftShoulder = crawl ? -0.9f - 0.4f * swing : 0.45f * swing,
                RightShoulder = crawl ? -0.9f + 0.4f * swing : -0.45f * swing,
                PelvisDrop = crawl ? 0.42f : gait == AgeGait.Cruise ? 0.06f : 0f,
                HipHeight = hip,
                Traveling = speed > 0f,
                LeftStance = leftStance,
                RightStance = rightStance,
                LeftPlantX = _leftX,
                LeftPlantZ = _leftZ,
                RightPlantX = _rightX,
                RightPlantZ = _rightZ,
                HeadPitch = 0.08f * (float)Math.Sin(time * 0.6f),
                Stage = gait == AgeGait.Crawl ? MotorStage.Crawl : gait == AgeGait.Cruise ? MotorStage.Stand : MotorStage.Walk,
                HeightScale = 1f,
                Strength = 1f,
                Scripted = true
            };
            Stage = Pose.Stage;
            float dx = lookX - RootX;
            float dz = lookZ - RootZ;
            float look = (float)Math.Atan2(dx, dz) - Heading;
            look = (float)Math.IEEERemainder(look, Math.PI * 2.0);
            if (look > 0.9f) look = 0.9f;
            if (look < -0.9f) look = -0.9f;
            Pose.HeadYaw = look;
            Driven = true;
        }

        void Learn(float ageDays, float dt, float time, bool awake, float lookX, float lookZ)
        {
            float scale = BodyGrowth.HeightFraction(ageDays);
            float noiseAmp = UseExternalPhysicalFeedback ? ExplorationNoise : 1f;
            float freqA = UseExternalPhysicalFeedback ? 1.55f : 6.5f;
            float freqB = UseExternalPhysicalFeedback ? 1.15f : 4.1f;
            float babble = (float)Math.Sin(time * freqA + PracticeCount * 0.7f);
            float other = (float)Math.Sin(time * freqB + 1.7f);
            float amp = UseExternalPhysicalFeedback ? (0.45f + 0.55f * noiseAmp) : 1f;
            bool earned = awake && Stage >= MotorStage.Crawl && Skill >= MotorStages.OpenAt;
            if (earned && (float)Math.Sin(time * 0.35f) > 0.2f)
            {
                AgeGait gait = AgeLocomotion.FromStage(Stage);
                float speed = AgeLocomotion.Speed(gait) * Skill;
                Distance += speed * dt;
                Heading = AgeLocomotion.TurnToward(Heading, (float)Math.Atan2(lookX - RootX, lookZ - RootZ), AgeLocomotion.MaxTurnRadians * dt);
                RootX += (float)Math.Sin(Heading) * speed * dt;
                RootZ += (float)Math.Cos(Heading) * speed * dt;
            }
            float hesitation = earned ? 0.05f : 0.45f;
            float headYaw = (float)Math.Atan2(lookX, lookZ) * 0.4f;
            if (headYaw > 0.8f) headYaw = 0.8f;
            if (headYaw < -0.8f) headYaw = -0.8f;
            Pose = new LocomotionSample
            {
                Gait = earned ? AgeLocomotion.FromStage(Stage) : AgeGait.Crawl,
                Stage = Stage,
                Distance = Distance,
                OffsetX = RootX,
                OffsetZ = RootZ,
                Yaw = Heading,
                Breath = (float)Math.Sin(time * 1.4f) * 0.04f,
                LeftHip = earned ? 0.75f + 0.25f * babble : 0.25f * amp * babble,
                RightHip = earned ? 0.75f - 0.25f * babble : -0.20f * amp * other,
                LeftKnee = earned ? 0.95f : 0.15f * amp * (0.5f + 0.5f * other),
                RightKnee = earned ? 0.90f : 0.12f * amp * (0.5f + 0.5f * babble),
                LeftShoulder = 0.32f * amp * babble,
                RightShoulder = -0.28f * amp * other,
                PelvisDrop = earned && Stage == MotorStage.Crawl ? 0.42f : 0.04f,
                HipHeight = scale * (earned && Stage >= MotorStage.Stand ? 0.7f : 0.25f),
                Traveling = earned,
                HeightScale = scale,
                Strength = Skill < 0.15f ? 0.15f : Skill,
                Hesitation = hesitation,
                Intent = true,
                Scripted = false,
                HeadYaw = headYaw,
                HeadPitch = 0.08f
            };
            if (!UseExternalPhysicalFeedback && !earned && awake && contactReady(time)) PracticeContact(ageDays);
        }

        /// <summary>
        /// Advances motor control precision strictly from a real measured Unity PhysX physical attempt.
        /// Note: motor precision rises smoothly WITHOUT extinguishing exploratory curiosity (`ExplorationNoise >= 0.14`),
        /// and in Unity Play Mode (`UseExternalPhysicalFeedback == true`) Crawl/Stand/Walk stages unlock ONLY
        /// through demonstrated functional competence via `AdvanceStageFromFunctionalMilestone`.
        /// </summary>
        public bool RecordMeasuredPractice(float ageDays, float meanJointErrorRad, bool stable, bool targetProgress)
        {
            if (meanJointErrorRad < 0f || !float.IsFinite(meanJointErrorRad)) meanJointErrorRad = 0f;
            PhysicalAttempts++;
            if (PhysicalAttempts == 1) InitialAttemptError = meanJointErrorRad;
            bool lowerError = PhysicalAttempts > 1 && meanJointErrorRad < LastAttemptError;
            LastAttemptError = meanJointErrorRad;
            if (!stable || meanJointErrorRad > 1.05f) return false;

            float accuracy = 1f - Math.Min(1f, meanJointErrorRad / 1.15f);
            MotorStage next = Stage + 1;
            float gain = next <= MotorStage.Roll
                ? (0.05f + 0.12f * accuracy + (targetProgress ? 0.04f : 0f))
                : (0.015f + 0.025f * accuracy + (targetProgress ? 0.008f : 0f));
            if (gain > MotorStages.PracticeStep) gain = MotorStages.PracticeStep;

            // Only Roll (floor posture exploration) advances directly here; Crawl/Stand/Walk require demonstrated
            // functional milestones when physical feedback is active.
            bool allowUnlockHere = next <= MotorStage.Roll
                || (!UseExternalPhysicalFeedback && ((next == MotorStage.Crawl && ageDays >= WorldSimulation.AgeOf(LifeStage.Toddler) * 0.5f)
                    || (next >= MotorStage.Stand && ageDays >= WorldSimulation.AgeOf(LifeStage.Toddler))));

            if (next <= MotorStage.Walk && allowUnlockHere)
            {
                AddSkill(next, gain, ageDays);
                Stage = MotorStages.Unlocked(new MotorSkills
                {
                    Roll = RollSkill,
                    Crawl = CrawlSkill,
                    Stand = StandSkill,
                    Walk = WalkSkill
                });
                Skill = SkillOf(Stage);
                if (Skill < gain) Skill = gain;
            }
            else if (next <= MotorStage.Walk)
            {
                AddSkill(Stage == MotorStage.Lie ? MotorStage.Roll : Stage, gain * 0.30f, ageDays);
                Skill = Math.Max(Skill, SkillOf(Stage));
            }
            else
            {
                Skill = Clamp01(Skill + gain * 0.25f);
            }
            PracticeCount++;
            if (targetProgress || accuracy >= 0.45f)
            {
                PhysicalSuccesses++;
                // Separate precision from curiosity: preserve a generous exploration floor across days!
                ExplorationNoise = Math.Max(0.14f, ExplorationNoise * 0.94f);
            }
            return lowerError || targetProgress || accuracy >= 0.45f;
        }

        /// <summary>
        /// Unlocks a developmental motor stage strictly when the learner has demonstrated the corresponding
        /// physical functional milestone (rolling, crawling, standing, walking), never merely because a night passed.
        /// </summary>
        public bool AdvanceStageFromFunctionalMilestone(MotorStage demonstratedStage, float ageDays)
        {
            if (demonstratedStage <= Stage || demonstratedStage > MotorStage.Walk) return false;
            AddSkill(demonstratedStage, Math.Max(MotorStages.OpenAt + 0.05f, 0.70f), ageDays);
            MotorStage updated = MotorStages.Unlocked(new MotorSkills
            {
                Roll = RollSkill,
                Crawl = CrawlSkill,
                Stand = StandSkill,
                Walk = WalkSkill
            });
            if (updated > Stage)
            {
                Stage = updated;
                Skill = Math.Max(Skill, SkillOf(Stage));
                return true;
            }
            return false;
        }

        /// <summary>
        /// Applies overnight sleep consolidation: tightens motor control precision slightly while preserving
        /// exploratory drive (`>= 0.14f`). NEVER arbitrarily unlocks or rewards unpracticed developmental stages!
        /// </summary>
        public void ApplyOvernightConsolidation()
        {
            ConsolidatedDays++;
            if (PracticeCount <= 0 && PhysicalAttempts <= 0) return;
            ExplorationNoise = Math.Max(0.14f, ExplorationNoise * 0.90f);
        }

        static bool contactReady(float time) => (float)Math.Sin(time * 3f) > 0.85f;

        void AddSkill(MotorStage stage, float gain, float ageDays)
        {
            if (gain < 0f) gain = 0f;
            if (stage == MotorStage.Roll) RollSkill = Clamp01(RollSkill + gain);
            else if (stage == MotorStage.Crawl) CrawlSkill = Clamp01(CrawlSkill + gain);
            else if (stage == MotorStage.Stand) StandSkill = Clamp01(StandSkill + gain);
            else if (stage == MotorStage.Walk) WalkSkill = Clamp01(WalkSkill + gain);
            NoteMilestone(stage, ageDays);
        }

        void NoteMilestone(MotorStage stage, float ageDays)
        {
            if (stage == MotorStage.Roll && RollSkill >= MotorStages.OpenAt && RollAge < 0f) RollAge = ageDays;
            if (stage == MotorStage.Crawl && CrawlSkill >= MotorStages.OpenAt && CrawlAge < 0f) CrawlAge = ageDays;
            if (stage == MotorStage.Stand && StandSkill >= MotorStages.OpenAt && StandAge < 0f) StandAge = ageDays;
            if (stage == MotorStage.Walk && WalkSkill >= MotorStages.OpenAt && WalkAge < 0f) WalkAge = ageDays;
        }

        float SkillOf(MotorStage stage)
        {
            if (stage == MotorStage.Roll) return RollSkill;
            if (stage == MotorStage.Crawl) return CrawlSkill;
            if (stage == MotorStage.Stand) return StandSkill;
            if (stage == MotorStage.Walk) return WalkSkill;
            return 0f;
        }

        static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        void Hold(bool stance, ref bool held, ref float plantX, ref float plantZ, float side)
        {
            if (!stance)
            {
                held = false;
                float forward = 0.12f;
                plantX = RootX + (float)Math.Sin(Heading) * forward + (float)Math.Cos(Heading) * side;
                plantZ = RootZ + (float)Math.Cos(Heading) * forward - (float)Math.Sin(Heading) * side;
                return;
            }
            if (!held)
            {
                plantX = RootX + (float)Math.Cos(Heading) * side;
                plantZ = RootZ - (float)Math.Sin(Heading) * side;
                held = true;
            }
        }

        float Horiz(float plantX, float plantZ)
        {
            float dx = plantX - RootX;
            float dz = plantZ - RootZ;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        float ForwardOf(float plantX, float plantZ)
        {
            float dx = plantX - RootX;
            float dz = plantZ - RootZ;
            return dx * (float)Math.Sin(Heading) + dz * (float)Math.Cos(Heading);
        }

        static float Lower(float a, float b) => a < b ? a : b;

        static float Repeat(float value)
        {
            value = value - (float)Math.Floor(value);
            if (value < 0f) value += 1f;
            return value;
        }

        public const int CheckpointRecordBytes = 18 * 4 + 4 + 2;

        internal void WriteCheckpoint(BinaryWriter writer)
        {
            writer.Write(Distance);
            writer.Write(Phase);
            writer.Write(Heading);
            writer.Write(RootX);
            writer.Write(RootZ);
            writer.Write(Skill);
            writer.Write(RollSkill);
            writer.Write(CrawlSkill);
            writer.Write(StandSkill);
            writer.Write(WalkSkill);
            writer.Write(RollAge);
            writer.Write(CrawlAge);
            writer.Write(StandAge);
            writer.Write(WalkAge);
            writer.Write(_leftX);
            writer.Write(_leftZ);
            writer.Write(_rightX);
            writer.Write(_rightZ);
            writer.Write(PracticeCount);
            writer.Write((byte)Stage);
            byte flags = 0;
            if (ScriptedFallback) flags |= 1 << 0;
            if (_resumed) flags |= 1 << 1;
            if (_leftHeld) flags |= 1 << 2;
            if (_rightHeld) flags |= 1 << 3;
            if (Driven) flags |= 1 << 4;
            writer.Write(flags);
        }

        internal void ReadCheckpoint(BinaryReader reader)
        {
            Distance = ReadFinite(reader, "distance");
            Phase = ReadFinite(reader, "phase");
            Heading = ReadFinite(reader, "heading");
            RootX = ReadFinite(reader, "rootX");
            RootZ = ReadFinite(reader, "rootZ");
            Skill = ReadSkill(reader, "skill");
            RollSkill = ReadSkill(reader, "rollSkill");
            CrawlSkill = ReadSkill(reader, "crawlSkill");
            StandSkill = ReadSkill(reader, "standSkill");
            WalkSkill = ReadSkill(reader, "walkSkill");
            RollAge = ReadFinite(reader, "rollAge");
            CrawlAge = ReadFinite(reader, "crawlAge");
            StandAge = ReadFinite(reader, "standAge");
            WalkAge = ReadFinite(reader, "walkAge");
            _leftX = ReadFinite(reader, "leftX");
            _leftZ = ReadFinite(reader, "leftZ");
            _rightX = ReadFinite(reader, "rightX");
            _rightZ = ReadFinite(reader, "rightZ");
            int count = reader.ReadInt32();
            if (count < 0) throw new InvalidDataException("Invalid walker practice count.");
            PracticeCount = count;
            byte stage = reader.ReadByte();
            if (!Enum.IsDefined(typeof(MotorStage), stage))
                throw new InvalidDataException("Invalid walker stage.");
            Stage = (MotorStage)stage;
            byte flags = reader.ReadByte();
            ScriptedFallback = (flags & (1 << 0)) != 0;
            _resumed = (flags & (1 << 1)) != 0;
            _leftHeld = (flags & (1 << 2)) != 0;
            _rightHeld = (flags & (1 << 3)) != 0;
            Driven = (flags & (1 << 4)) != 0;
        }

        static float ReadFinite(BinaryReader reader, string label)
        {
            float v = reader.ReadSingle();
            if (float.IsNaN(v) || float.IsInfinity(v))
                throw new InvalidDataException("Invalid walker " + label + ".");
            return v;
        }

        static float ReadSkill(BinaryReader reader, string label)
        {
            float v = ReadFinite(reader, label);
            if (v < 0f || v > 1f) throw new InvalidDataException("Invalid walker " + label + ".");
            return v;
        }
    }
}
