using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum SocialPlayForm : byte
    {
        Unoccupied = 0,
        Solitary = 1,
        Onlooker = 2,
        Parallel = 3,
        Associative = 4,
        Cooperative = 5
    }

    public enum StimBehavior : byte
    {
        None = 0,
        HandFlap = 1,
        GentleRock = 2,
        PaceMove = 3,
        RhythmicTap = 4,
        HumRepeat = 5
    }

    public enum RoutineKind : byte
    {
        MorningPlay = 0,
        QuietRest = 1,
        TidyUp = 2,
        Bedtime = 3
    }

    [Flags]
    public enum AccommodationFlags
    {
        None = 0,
        ShortChunkedSteps = 1 << 0,
        AdvanceTransitionNotice = 1 << 1,
        QuietLowStimEnvironment = 1 << 2,
        MovementBreakAllowed = 1 << 3,
        VisualSupportCue = 1 << 4,
        ParallelCompanionship = 1 << 5,
        ExtraProcessingTime = 1 << 6
    }

    /// <summary>
    /// Independently varied continuous developmental dimensions (ADHD-inspired, autism-inspired,
    /// and sensory preferences) — never a rigid clinical stereotype or forced conformity metric.
    /// </summary>
    public struct NeurodevelopmentalProfile
    {
        public float SustainedAttentionSpan;
        public float Distractibility;
        public float TaskInitiationThreshold;
        public float ActivityNeed;
        public float InterestHyperfocusGain;

        public float AuditorySensitivity;
        public float VisualSensorySensitivity;
        public float PredictabilityPreference;
        public float CommunicationProcessingSec;
        public float SocialInitiationThreshold;
        public float RoutineComfortGain;

        public float PreferredRoundness;
        public float PreferredColorWarmth;
        public float PreferredAcousticLevel;
        public float PreferredPersonalSpaceM;

        public static NeurodevelopmentalProfile FromBirthSeed(int birthSeed)
        {
            var rng = new SeededRandom(birthSeed ^ 0x6D1B);
            return new NeurodevelopmentalProfile
            {
                SustainedAttentionSpan = 0.25f + rng.NextFloat() * 0.70f,
                Distractibility = 0.15f + rng.NextFloat() * 0.75f,
                TaskInitiationThreshold = 0.20f + rng.NextFloat() * 0.65f,
                ActivityNeed = 0.20f + rng.NextFloat() * 0.75f,
                InterestHyperfocusGain = 0.25f + rng.NextFloat() * 0.70f,

                AuditorySensitivity = 0.20f + rng.NextFloat() * 0.75f,
                VisualSensorySensitivity = 0.20f + rng.NextFloat() * 0.70f,
                PredictabilityPreference = 0.20f + rng.NextFloat() * 0.75f,
                CommunicationProcessingSec = 0.55f + rng.NextFloat() * 1.10f,
                SocialInitiationThreshold = 0.20f + rng.NextFloat() * 0.70f,
                RoutineComfortGain = 0.25f + rng.NextFloat() * 0.65f,

                PreferredRoundness = rng.NextFloat(),
                PreferredColorWarmth = rng.NextFloat(),
                PreferredAcousticLevel = 0.22f + rng.NextFloat() * 0.50f,
                PreferredPersonalSpaceM = 0.45f + rng.NextFloat() * 0.65f
            };
        }
    }

    public enum PlayObservationProvenance : byte
    {
        Autonomous = 0,
        ResearcherCondition = 1
    }

    public struct PlayEpisodeSummary
    {
        public SocialPlayForm Form;
        public PlayObservationProvenance Provenance;
        public int Tick;
        public float DurationSec;
        public bool PeerNearby;
        public bool ReciprocalParticipation;
        public bool CommunicatedIntent;
        public bool SharedMaterials;
        public bool SharedGoal;
        public bool SelfSelected;
        public float GoalProgress;
        public float WellBeingDelta;
    }

    /// <summary>
    /// Learner-owned regulation, sensory load, harmless stimming, routine adaptation, emergent
    /// perceptual interests, and voluntary participation across Parten's six social forms of play.
    /// </summary>
    public sealed class AdaptiveDevelopmentState
    {
        public const int PlayFormCount = 6;
        public const int StimCount = 6;

        public NeurodevelopmentalProfile Profile;
        public SocialPlayForm CurrentPlayForm = SocialPlayForm.Unoccupied;
        public StimBehavior ActiveStim = StimBehavior.None;
        public RoutineKind CurrentRoutine = RoutineKind.MorningPlay;
        public AccommodationFlags ActiveAccommodations = AccommodationFlags.None;

        public float SensoryLoad = 0.18f;
        public float WellBeing = 0.78f;
        public float AutonomyIndex = 0.72f;
        public float RoutineFamiliarity = 0.35f;

        public readonly int[] PlayFormCounts = new int[PlayFormCount];
        public readonly float[] StimEffectiveness = { 0f, 0.48f, 0.52f, 0.45f, 0.44f, 0.46f };
        public readonly Dictionary<int, float> PersonalInterests = new Dictionary<int, float>();

        public int IndependentGoalsAttempted;
        public int IndependentGoalsAchieved;
        public int AccommodatedAttempts;
        public int AccommodatedSuccesses;
        public int UnaccommodatedAttempts;
        public int UnaccommodatedSuccesses;
        public int AdvanceNoticesReceived;
        public int AbruptTransitionsExperienced;
        public int StimRegulationEpisodes;
        public PlayEpisodeSummary LastPlayEpisode;
        readonly List<int> _prunedInterests = new List<int>(8);

        public void InitializeFromSeed(int birthSeed)
        {
            Profile = NeurodevelopmentalProfile.FromBirthSeed(birthSeed);
        }

        public void StepRegulationAndPlay(int tick, float dt, float ambientNoise, float visualClutter,
            bool peerNearby, bool peerSharingMaterials, bool sharedGoalAvailable,
            float energy, float curiosity, in SensoryFeatureCue? focusedCue = null,
            bool advanceNoticeGiven = false,
            bool reciprocalParticipation = false,
            bool communicatedIntent = false,
            PlayObservationProvenance provenance = PlayObservationProvenance.Autonomous)
        {
            if (dt <= 0f) return;

            bool quietEnv = (ActiveAccommodations & AccommodationFlags.QuietLowStimEnvironment) != 0;
            bool parallelAllowed = (ActiveAccommodations & AccommodationFlags.ParallelCompanionship) != 0;

            float noiseExcess = Math.Max(0f, ambientNoise - Profile.PreferredAcousticLevel * (quietEnv ? 1.25f : 1f));
            float stimInput = noiseExcess * (0.65f + Profile.AuditorySensitivity * 0.85f)
                            + Math.Max(0f, visualClutter - 0.35f) * (0.45f + Profile.VisualSensorySensitivity * 0.70f);
            if (quietEnv) stimInput *= 0.55f;
            if (advanceNoticeGiven)
            {
                RoutineFamiliarity = Math.Min(1f, RoutineFamiliarity + 0.04f * dt);
                stimInput *= 0.85f;
            }

            float recovery = (quietEnv ? 0.24f : 0.14f) * dt;
            SensoryLoad = Clamp01(SensoryLoad + (stimInput * 0.42f * dt) - recovery);

            // Safe self-regulatory stimming emerges naturally when sensory load or activity need climbs.
            if (SensoryLoad > 0.54f || (Profile.ActivityNeed > 0.70f && energy > 0.45f && (tick % 80) < 16))
            {
                if (ActiveStim == StimBehavior.None)
                {
                    ActiveStim = SelectMostEffectiveStim(tick);
                    StimRegulationEpisodes++;
                }
                float before = SensoryLoad;
                float relief = (0.18f + 0.22f * StimEffectiveness[(int)ActiveStim]) * dt;
                SensoryLoad = Math.Max(0.12f, SensoryLoad - relief);
                RecordObservedStimConsequence(ActiveStim, before, SensoryLoad, 0f, 0f);
            }
            else if (SensoryLoad < 0.36f)
            {
                ActiveStim = StimBehavior.None;
            }

            // Select voluntary Parten play form from current regulation, curiosity, and social context.
            SocialPlayForm chosen = SelectVoluntaryPlayForm(peerNearby, peerSharingMaterials, sharedGoalAvailable,
                reciprocalParticipation, communicatedIntent, energy, curiosity, parallelAllowed);
            CurrentPlayForm = chosen;
            PlayFormCounts[(int)chosen]++;

            DecayUnusedInterests(dt * 0.05f, focusedCue.HasValue ? focusedCue.Value.FeatureKey() : (int?)null);
            if (focusedCue.HasValue && focusedCue.Value.VisualSalience > 0.20f)
            {
                var cue = focusedCue.Value;
                UpdatePersonalInterest(cue, WellBeing * 0.5f, curiosity, 0f);
            }

            float wbDelta = (SensoryLoad < 0.50f ? 0.04f : -0.05f * (SensoryLoad - 0.50f)) * dt;
            WellBeing = Clamp01(WellBeing + wbDelta);
            LastPlayEpisode = new PlayEpisodeSummary
            {
                Form = chosen,
                Provenance = provenance,
                Tick = tick,
                DurationSec = dt,
                PeerNearby = peerNearby,
                ReciprocalParticipation = reciprocalParticipation,
                CommunicatedIntent = communicatedIntent,
                SharedMaterials = peerSharingMaterials,
                SharedGoal = sharedGoalAvailable,
                SelfSelected = true,
                GoalProgress = curiosity * (1f - SensoryLoad * 0.4f),
                WellBeingDelta = wbDelta
            };
        }

        public void GetEmbodiedStimMotion(out float handWaveAmp, out float trunkRockAmp, out float footTapAmp)
        {
            handWaveAmp = ActiveStim == StimBehavior.HandFlap ? 0.85f : ActiveStim == StimBehavior.RhythmicTap ? 0.45f : 0f;
            trunkRockAmp = ActiveStim == StimBehavior.GentleRock ? 0.80f : ActiveStim == StimBehavior.PaceMove ? 0.55f : 0f;
            footTapAmp = ActiveStim == StimBehavior.RhythmicTap || ActiveStim == StimBehavior.PaceMove ? 0.65f : 0f;
        }

        public void RecordObservedStimConsequence(StimBehavior stim, float sensoryLoadBefore, float sensoryLoadAfter,
            float cortisolBefore, float cortisolAfter)
        {
            if (stim == StimBehavior.None || (uint)stim >= StimCount) return;
            float loadDrop = Math.Max(0f, sensoryLoadBefore - sensoryLoadAfter);
            float stressDrop = Math.Max(0f, cortisolBefore - cortisolAfter);
            float observedRelief = loadDrop + stressDrop;
            if (observedRelief > 0.005f)
            {
                WellBeing = Clamp01(WellBeing + observedRelief * 0.40f);
                float target = Math.Min(1f, 0.55f + observedRelief * 3.2f);
                StimEffectiveness[(int)stim] = Clamp01(StimEffectiveness[(int)stim] * 0.82f + target * 0.18f);
            }
            else
            {
                StimEffectiveness[(int)stim] = Math.Max(0.10f, StimEffectiveness[(int)stim] * 0.90f);
            }
        }

        public void UpdatePersonalInterest(in SensoryFeatureCue cue, float pleasureSignal, float noveltySignal, float boredomDelta)
        {
            int key = cue.FeatureKey();
            float affinity = 1f - Math.Abs(cue.Roundness - Profile.PreferredRoundness) * 0.45f
                                - Math.Abs(cue.ColorR - Profile.PreferredColorWarmth) * 0.30f;
            float delta = (0.08f * pleasureSignal + 0.10f * noveltySignal) * Math.Max(0.25f, affinity) - boredomDelta;
            float prev = PersonalInterests.TryGetValue(key, out float p) ? p : 0f;
            float next = prev == 0f && delta > 0f ? Clamp01(0.18f + delta) : Clamp01(prev + delta);
            if (next < 0.05f) PersonalInterests.Remove(key);
            else PersonalInterests[key] = next;
        }

        public void DecayUnusedInterests(float decayAmount, int? excludeKey = null)
        {
            if (decayAmount <= 0f || PersonalInterests.Count == 0) return;
            _prunedInterests.Clear();
            foreach (var kv in PersonalInterests) _prunedInterests.Add(kv.Key);
            for (int i = 0; i < _prunedInterests.Count; i++)
            {
                int key = _prunedInterests[i];
                if (excludeKey.HasValue && key == excludeKey.Value) continue;
                float next = PersonalInterests[key] - decayAmount;
                if (next < 0.05f) PersonalInterests.Remove(key);
                else PersonalInterests[key] = next;
            }
        }

        public void RecordActualTaskPerformance(bool succeeded, float measuredProgress, float sensoryLoadObserved,
            AccommodationFlags supportsUsed)
        {
            IndependentGoalsAttempted++;
            if (succeeded) IndependentGoalsAchieved++;
            if (supportsUsed != AccommodationFlags.None)
            {
                AccommodatedAttempts++;
                if (succeeded) AccommodatedSuccesses++;
            }
            else
            {
                UnaccommodatedAttempts++;
                if (succeeded) UnaccommodatedSuccesses++;
            }
            float wbShift = (succeeded ? 0.08f : -0.04f) - Math.Max(0f, sensoryLoadObserved - 0.50f) * 0.12f
                + (supportsUsed != AccommodationFlags.None ? 0.03f : 0f);
            WellBeing = Clamp01(WellBeing + wbShift);
            if (supportsUsed != AccommodationFlags.None) AutonomyIndex = Clamp01(AutonomyIndex + 0.03f);
        }

        public float ReadInterestFor(in SensoryFeatureCue cue)
        {
            return PersonalInterests.TryGetValue(cue.FeatureKey(), out float val) ? val : 0f;
        }

        public void HandleRoutineTransition(RoutineKind nextRoutine, bool advanceNoticeGiven)
        {
            if (advanceNoticeGiven || (ActiveAccommodations & AccommodationFlags.AdvanceTransitionNotice) != 0)
            {
                AdvanceNoticesReceived++;
                RoutineFamiliarity = Clamp01(RoutineFamiliarity + 0.06f * (0.5f + Profile.RoutineComfortGain));
                SensoryLoad = Clamp01(SensoryLoad + 0.03f * Profile.PredictabilityPreference);
                WellBeing = Clamp01(WellBeing + 0.03f);
            }
            else
            {
                AbruptTransitionsExperienced++;
                float shock = 0.22f * (0.4f + Profile.PredictabilityPreference);
                SensoryLoad = Clamp01(SensoryLoad + shock);
                WellBeing = Clamp01(WellBeing - shock * 0.45f);
            }
            CurrentRoutine = nextRoutine;
        }

        /// <summary>
        /// Evaluates a learner-selected activity under specific environmental/pedagogical accommodations.
        /// Measured strictly by learner goal progress, well-being, and autonomy (never conformity/obedience).
        /// </summary>
        public bool EvaluateSelfSelectedGoal(float taskComplexity, float elapsedSec, bool alignedWithInterest,
            AccommodationFlags supports, out float goalProgress, out float wellBeingAfter)
        {
            float attnPenalty = Math.Max(0f, elapsedSec * 0.14f - Profile.SustainedAttentionSpan * 0.65f)
                              * (0.4f + Profile.Distractibility);
            if ((supports & AccommodationFlags.ShortChunkedSteps) != 0) attnPenalty *= 0.35f;
            if ((supports & AccommodationFlags.MovementBreakAllowed) != 0 && Profile.ActivityNeed > 0.55f)
                attnPenalty *= 0.45f;

            float sensoryDrag = Math.Max(0f, SensoryLoad - 0.30f) * (0.5f + Math.Max(Profile.AuditorySensitivity, Profile.VisualSensorySensitivity));
            if ((supports & AccommodationFlags.QuietLowStimEnvironment) != 0) sensoryDrag *= 0.30f;

            float processingFit = 1f;
            if ((supports & AccommodationFlags.ExtraProcessingTime) != 0 && elapsedSec >= Profile.CommunicationProcessingSec * 0.6f)
                processingFit += 0.22f;
            if ((supports & AccommodationFlags.VisualSupportCue) != 0)
                processingFit += 0.18f;

            float interestBoost = alignedWithInterest ? (0.18f + 0.28f * Profile.InterestHyperfocusGain) : 0f;
            float baseCap = Math.Max(0.15f, 0.92f - taskComplexity * 0.42f);
            goalProgress = Clamp01((baseCap * processingFit + interestBoost) - attnPenalty - sensoryDrag);

            bool achieved = goalProgress >= 0.58f;
            RecordActualTaskPerformance(achieved, goalProgress, SensoryLoad, supports);
            wellBeingAfter = WellBeing;
            return achieved;
        }

        SocialPlayForm SelectVoluntaryPlayForm(bool peerNearby, bool peerSharingMaterials, bool sharedGoalAvailable,
            bool reciprocalParticipation, bool communicatedIntent, float energy, float curiosity, bool parallelAllowed)
        {
            if (energy < 0.22f || SensoryLoad > 0.78f || curiosity < 0.22f)
                return SocialPlayForm.Unoccupied;

            if (!peerNearby)
                return SocialPlayForm.Solitary;

            float socialComfort = (1f - SensoryLoad) - Profile.SocialInitiationThreshold * 0.70f;
            if (sharedGoalAvailable && peerSharingMaterials && reciprocalParticipation && communicatedIntent && socialComfort >= 0.48f)
                return SocialPlayForm.Cooperative;
            if (peerSharingMaterials && socialComfort >= 0.32f)
                return SocialPlayForm.Associative;
            if (parallelAllowed || socialComfort >= 0.15f)
                return SocialPlayForm.Parallel;
            return curiosity >= 0.45f ? SocialPlayForm.Onlooker : SocialPlayForm.Solitary;
        }

        StimBehavior SelectMostEffectiveStim(int tick)
        {
            StimBehavior best = StimBehavior.GentleRock;
            float bestVal = -1f;
            for (int i = 1; i < StimCount; i++)
            {
                float tie = ((tick + i) & 3) * 0.01f;
                if (StimEffectiveness[i] + tie > bestVal)
                {
                    bestVal = StimEffectiveness[i] + tie;
                    best = (StimBehavior)i;
                }
            }
            return best;
        }

        public Dictionary<string, object> ToData()
        {
            var counts = new List<object>(PlayFormCount);
            for (int i = 0; i < PlayFormCount; i++) counts.Add(PlayFormCounts[i]);
            var stimEff = new List<object>(StimCount);
            for (int i = 0; i < StimCount; i++) stimEff.Add(StimEffectiveness[i]);
            var interests = new List<object>(PersonalInterests.Count);
            foreach (var kv in PersonalInterests)
            {
                interests.Add(new Dictionary<string, object> { { "k", kv.Key }, { "v", kv.Value } });
            }

            return new Dictionary<string, object>
            {
                { "playForm", (int)CurrentPlayForm },
                { "stim", (int)ActiveStim },
                { "routine", (int)CurrentRoutine },
                { "accomm", (int)ActiveAccommodations },
                { "sensory", SensoryLoad },
                { "wellBeing", WellBeing },
                { "autonomy", AutonomyIndex },
                { "routineFam", RoutineFamiliarity },
                { "counts", counts },
                { "stimEff", stimEff },
                { "interests", interests },
                { "goalsAtt", IndependentGoalsAttempted },
                { "goalsAch", IndependentGoalsAchieved },
                { "accAtt", AccommodatedAttempts },
                { "accSuc", AccommodatedSuccesses },
                { "unaAtt", UnaccommodatedAttempts },
                { "unaSuc", UnaccommodatedSuccesses },
                { "notices", AdvanceNoticesReceived },
                { "abrupt", AbruptTransitionsExperienced },
                { "stimEps", StimRegulationEpisodes }
            };
        }

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            CurrentPlayForm = (SocialPlayForm)(data.TryGetValue("playForm", out object pf) ? MiniJson.AsInt(pf) : 0);
            ActiveStim = (StimBehavior)(data.TryGetValue("stim", out object st) ? MiniJson.AsInt(st) : 0);
            CurrentRoutine = (RoutineKind)(data.TryGetValue("routine", out object rt) ? MiniJson.AsInt(rt) : 0);
            ActiveAccommodations = (AccommodationFlags)(data.TryGetValue("accomm", out object ac) ? MiniJson.AsInt(ac) : 0);
            SensoryLoad = data.TryGetValue("sensory", out object sn) ? MiniJson.AsFloat(sn) : 0.18f;
            WellBeing = data.TryGetValue("wellBeing", out object wb) ? MiniJson.AsFloat(wb) : 0.78f;
            AutonomyIndex = data.TryGetValue("autonomy", out object au) ? MiniJson.AsFloat(au) : 0.72f;
            RoutineFamiliarity = data.TryGetValue("routineFam", out object rf) ? MiniJson.AsFloat(rf) : 0.35f;
            IndependentGoalsAttempted = data.TryGetValue("goalsAtt", out object ga) ? MiniJson.AsInt(ga) : 0;
            IndependentGoalsAchieved = data.TryGetValue("goalsAch", out object gc) ? MiniJson.AsInt(gc) : 0;
            AccommodatedAttempts = data.TryGetValue("accAtt", out object aa) ? MiniJson.AsInt(aa) : 0;
            AccommodatedSuccesses = data.TryGetValue("accSuc", out object asc) ? MiniJson.AsInt(asc) : 0;
            UnaccommodatedAttempts = data.TryGetValue("unaAtt", out object ua) ? MiniJson.AsInt(ua) : 0;
            UnaccommodatedSuccesses = data.TryGetValue("unaSuc", out object us) ? MiniJson.AsInt(us) : 0;
            AdvanceNoticesReceived = data.TryGetValue("notices", out object nt) ? MiniJson.AsInt(nt) : 0;
            AbruptTransitionsExperienced = data.TryGetValue("abrupt", out object ab) ? MiniJson.AsInt(ab) : 0;
            StimRegulationEpisodes = data.TryGetValue("stimEps", out object se) ? MiniJson.AsInt(se) : 0;

            if (data.TryGetValue("counts", out object coObj) && coObj != null)
            {
                var arr = MiniJson.AsArray(coObj);
                for (int i = 0; i < PlayFormCount && i < arr.Count; i++) PlayFormCounts[i] = MiniJson.AsInt(arr[i]);
            }
            if (data.TryGetValue("stimEff", out object seObj) && seObj != null)
            {
                var arr = MiniJson.AsArray(seObj);
                for (int i = 0; i < StimCount && i < arr.Count; i++) StimEffectiveness[i] = MiniJson.AsFloat(arr[i]);
            }
            PersonalInterests.Clear();
            if (data.TryGetValue("interests", out object inObj) && inObj != null)
            {
                var arr = MiniJson.AsArray(inObj);
                for (int i = 0; i < arr.Count; i++)
                {
                    var row = MiniJson.AsObject(arr[i]);
                    if (row.TryGetValue("k", out object ko) && row.TryGetValue("v", out object vo))
                        PersonalInterests[MiniJson.AsInt(ko)] = MiniJson.AsFloat(vo);
                }
            }
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
