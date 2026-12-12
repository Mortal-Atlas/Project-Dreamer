using System;
using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum TeachingStrategy : byte
    {
        VisualDemo = 0,
        GentleVerbalCue = 1,
        GuidedScaffold = 2,
        QuietIndependentSpace = 3
    }

    public enum LessonPhase : byte
    {
        Idle = 0,
        Invite = 1,
        Demonstrate = 2,
        WaitForProcessing = 3,
        LearnerAttempt = 4,
        ObserveFeedback = 5
    }

    /// <summary>
    /// Individualized functional learning dimensions (processing pace, sensory tolerance,
    /// attention window, visual vs verbal vs scaffold responsiveness, autonomy spacing).
    /// Mentors never read this private profile directly; they adapt from observed interactions.
    /// </summary>
    public readonly struct LearningProfile
    {
        public readonly float ProcessingDelaySec;
        public readonly float SensoryLoadThreshold;
        public readonly float AttentionSpanSec;
        public readonly float VisualDemoAffinity;
        public readonly float VerbalCueAffinity;
        public readonly float ScaffoldAffinity;
        public readonly float AutonomyPreferenceSec;

        public LearningProfile(float processingDelaySec, float sensoryLoadThreshold, float attentionSpanSec,
            float visualAffinity, float verbalAffinity, float scaffoldAffinity, float autonomyPreferenceSec)
        {
            ProcessingDelaySec = processingDelaySec;
            SensoryLoadThreshold = sensoryLoadThreshold;
            AttentionSpanSec = attentionSpanSec;
            VisualDemoAffinity = visualAffinity;
            VerbalCueAffinity = verbalAffinity;
            ScaffoldAffinity = scaffoldAffinity;
            AutonomyPreferenceSec = autonomyPreferenceSec;
        }

        public static LearningProfile FromBirthSeed(int birthSeed)
        {
            var rng = new SeededRandom(birthSeed ^ 0x51A7);
            float proc = 0.65f + rng.NextFloat() * 0.75f;
            float load = 0.55f + rng.NextFloat() * 0.40f;
            float attn = 4.5f + rng.NextFloat() * 4.5f;
            float vis = 0.55f + rng.NextFloat() * 0.45f;
            float verb = 0.45f + rng.NextFloat() * 0.50f;
            float scaf = 0.50f + rng.NextFloat() * 0.45f;
            float auto = 8.0f + rng.NextFloat() * 5.0f;
            return new LearningProfile(proc, load, attn, vis, verb, scaf, auto);
        }

        public float AffinityFor(TeachingStrategy strategy) => strategy switch
        {
            TeachingStrategy.VisualDemo => VisualDemoAffinity,
            TeachingStrategy.GentleVerbalCue => VerbalCueAffinity,
            TeachingStrategy.GuidedScaffold => ScaffoldAffinity,
            _ => 0.70f
        };
    }

    /// <summary>
    /// Per-(mentor, learner) empirical memory tracking which pedagogical approach engages cleanly
    /// without overwhelming or provoking learner withdrawal.
    /// </summary>
    public sealed class MentorTeachingMemory
    {
        public const int StrategyCount = 4;
        readonly int[] _attempts = new int[StrategyCount];
        readonly int[] _declines = new int[StrategyCount];
        readonly float[] _effectiveness = { 0.55f, 0.50f, 0.50f, 0.45f };

        public int AttemptsFor(TeachingStrategy s) => _attempts[(int)s];
        public int DeclinesFor(TeachingStrategy s) => _declines[(int)s];
        public float EffectivenessFor(TeachingStrategy s) => _effectiveness[(int)s];

        public TeachingStrategy SelectStrategy(int tick, float learnerFatigue, float learnerCuriosity, bool recentDecline)
        {
            if (recentDecline || learnerFatigue > 0.68f)
                return TeachingStrategy.QuietIndependentSpace;

            TeachingStrategy best = TeachingStrategy.VisualDemo;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < StrategyCount; i++)
            {
                if ((TeachingStrategy)i == TeachingStrategy.QuietIndependentSpace && learnerCuriosity > 0.45f && !recentDecline)
                    continue;
                int n = _attempts[i];
                float exploreBonus = n < 2 ? 0.35f / (1f + n) : (float)Math.Sqrt(0.12 / n);
                float fatiguePenalty = (TeachingStrategy)i == TeachingStrategy.GuidedScaffold ? learnerFatigue * 0.20f : 0f;
                float declinePenalty = _declines[i] * 0.18f;
                float score = _effectiveness[i] + exploreBonus - fatiguePenalty - declinePenalty;
                if ((tick & 3) == i && n < 2) score += 0.05f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = (TeachingStrategy)i;
                }
            }
            return best;
        }

        public void RecordOutcome(TeachingStrategy strategy, bool engaged, bool succeeded, bool declined, bool observedOnly = false)
        {
            int idx = (int)strategy;
            _attempts[idx]++;
            if (declined) _declines[idx]++;
            float target = declined ? 0.05f : succeeded ? 0.95f : engaged ? 0.65f : observedOnly ? 0.52f : 0.25f;
            _effectiveness[idx] = _effectiveness[idx] * 0.65f + target * 0.35f;
        }
    }

    /// <summary>
    /// Learner-owned competence self-evaluation and bounded parameter adaptation policy.
    /// Operates solely on sensory progress, stability, and effort feedback without hidden state leakage.
    /// </summary>
    public sealed class LearnerCompetenceTracker
    {
        public bool FrozenPolicy;
        public float GripPressureOffset;
        public float ApproachSpeedScale = 1f;
        public float LiftClearanceBias;
        public float RollingCompetence;
        public float PreSleepCompetence;
        public float PostSleepRetention;
        public float LastPredictionError;
        public int IndependentAttempts;
        public int IndependentSuccesses;
        public int NovelObjectSuccesses;

        public float EvaluateAndAdapt(int tick, bool isNovelObject, float perceivedProgress,
            float stabilityCost, float effortCost, bool slipped, bool succeeded,
            out float selfScore, out float predictionError)
        {
            float p = Math.Max(0f, Math.Min(1f, perceivedProgress));
            float st = Math.Max(0f, Math.Min(1f, stabilityCost));
            float ef = Math.Max(0f, Math.Min(1f, effortCost));
            selfScore = Math.Max(0f, Math.Min(1f, p - 0.25f * st - 0.15f * ef));
            predictionError = Math.Abs(RollingCompetence - selfScore);
            LastPredictionError = predictionError;

            IndependentAttempts++;
            if (succeeded)
            {
                IndependentSuccesses++;
                if (isNovelObject) NovelObjectSuccesses++;
            }

            float alpha = IndependentAttempts <= 3 ? 0.45f : 0.28f;
            RollingCompetence = RollingCompetence * (1f - alpha) + selfScore * alpha;
            PreSleepCompetence = RollingCompetence;

            if (!FrozenPolicy)
            {
                if (slipped)
                    GripPressureOffset = Math.Min(0.30f, GripPressureOffset + 0.06f);
                else if (succeeded && ef > 0.70f)
                    GripPressureOffset = Math.Max(-0.08f, GripPressureOffset - 0.02f);

                if (st > 0.45f || (!succeeded && !slipped))
                    ApproachSpeedScale = Math.Max(0.68f, ApproachSpeedScale - 0.06f);
                else if (succeeded && st < 0.25f)
                    ApproachSpeedScale = Math.Min(1.20f, ApproachSpeedScale + 0.04f);

                if (!succeeded && p < 0.35f)
                    LiftClearanceBias = Math.Min(0.05f, LiftClearanceBias + 0.01f);
            }

            return selfScore;
        }

        public void RecordPostSleepCheck(bool succeeded, float perceivedProgress)
        {
            float p = Math.Max(0f, Math.Min(1f, perceivedProgress));
            PostSleepRetention = succeeded ? Math.Max(0.55f, p) : p * 0.5f;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "frozen", FrozenPolicy },
            { "gripOffset", GripPressureOffset },
            { "speedScale", ApproachSpeedScale },
            { "liftBias", LiftClearanceBias },
            { "comp", RollingCompetence },
            { "preSleep", PreSleepCompetence },
            { "postSleep", PostSleepRetention },
            { "predErr", LastPredictionError },
            { "att", IndependentAttempts },
            { "succ", IndependentSuccesses },
            { "novel", NovelObjectSuccesses }
        };

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            FrozenPolicy = data.TryGetValue("frozen", out object fr) && MiniJson.AsBool(fr);
            GripPressureOffset = data.TryGetValue("gripOffset", out object go) ? MiniJson.AsFloat(go) : 0f;
            ApproachSpeedScale = data.TryGetValue("speedScale", out object ss) ? MiniJson.AsFloat(ss) : 1f;
            LiftClearanceBias = data.TryGetValue("liftBias", out object lb) ? MiniJson.AsFloat(lb) : 0f;
            RollingCompetence = data.TryGetValue("comp", out object cp) ? MiniJson.AsFloat(cp) : 0f;
            PreSleepCompetence = data.TryGetValue("preSleep", out object ps) ? MiniJson.AsFloat(ps) : 0f;
            PostSleepRetention = data.TryGetValue("postSleep", out object pr) ? MiniJson.AsFloat(pr) : 0f;
            LastPredictionError = data.TryGetValue("predErr", out object pe) ? MiniJson.AsFloat(pe) : 0f;
            IndependentAttempts = data.TryGetValue("att", out object at) ? MiniJson.AsInt(at) : 0;
            IndependentSuccesses = data.TryGetValue("succ", out object sc) ? MiniJson.AsInt(sc) : 0;
            NovelObjectSuccesses = data.TryGetValue("novel", out object nv) ? MiniJson.AsInt(nv) : 0;
        }
    }

    public sealed class TeachingFollowUp
    {
        public string Concept { get; private set; } = "";
        public int OriginalExemplar { get; private set; } = -1;
        public int Exposures { get; private set; }
        public int RetentionChecks { get; private set; }
        public int TransferChecks { get; private set; }
        public int CorrectRetention { get; private set; }
        public int CorrectTransfer { get; private set; }
        public int DueDay { get; private set; }
        public bool PracticeDue { get; private set; }
        public bool IsDue(int day) => Exposures > 0 && day >= DueDay;

        public void ObserveTeaching(string concept, int exemplar, int day)
        {
            // Protect the pending follow-up from an unrelated new lesson.
            if (Exposures > 0 && Concept != concept && (PracticeDue || CorrectRetention + CorrectTransfer == 0)) return;
            if (Concept != concept)
            {
                Concept = concept;
                OriginalExemplar = exemplar;
                Exposures = 0;
                RetentionChecks = TransferChecks = CorrectRetention = CorrectTransfer = 0;
                DueDay = day + 1;
            }
            if (PracticeDue) DueDay = day + 1;
            Exposures++;
            PracticeDue = false;
        }

        public bool ObserveAssessment(int day, int exemplar, bool correct)
        {
            if (!IsDue(day) || PracticeDue) return false;
            if (exemplar == OriginalExemplar)
            {
                RetentionChecks++;
                if (correct) CorrectRetention++;
            }
            else
            {
                TransferChecks++;
                if (correct) CorrectTransfer++;
            }
            PracticeDue = !correct;
            DueDay = correct ? day + Math.Min(5, 1 + CorrectRetention + CorrectTransfer) : day;
            return true;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["concept"] = Concept, ["example"] = OriginalExemplar, ["exposures"] = Exposures, ["due"] = DueDay,
            ["retention"] = RetentionChecks, ["transfer"] = TransferChecks, ["correctRetention"] = CorrectRetention,
            ["correctTransfer"] = CorrectTransfer, ["practice"] = PracticeDue
        };

        internal static TeachingFollowUp FromData(Dictionary<string, object> data) => new TeachingFollowUp
        {
            Concept = MiniJson.AsString(data["concept"]), OriginalExemplar = MiniJson.AsInt(data["example"]),
            Exposures = MiniJson.AsInt(data["exposures"]), DueDay = MiniJson.AsInt(data["due"]),
            RetentionChecks = MiniJson.AsInt(data["retention"]), TransferChecks = MiniJson.AsInt(data["transfer"]),
            CorrectRetention = MiniJson.AsInt(data["correctRetention"]), CorrectTransfer = MiniJson.AsInt(data["correctTransfer"]),
            PracticeDue = MiniJson.AsBool(data["practice"])
        };
    }

    /// <summary>
    /// Stateful active teaching episode linking mentor demonstration, processing delay,
    /// independent learner attempt, and observable physical feedback.
    /// Completion of a lesson never directly grants language or motor milestones.
    /// </summary>
    public sealed class ActiveLessonSession
    {
        public LessonPhase Phase = LessonPhase.Idle;
        public int MentorSeat = -1;
        public int LearnerSeat = -1;
        public TeachingStrategy Strategy;
        public HouseholdBody TargetProp;
        public string SpokenConcept = "";
        public float PhaseElapsed;
        public float AutonomyCooldownSec = 6.0f;
        public bool DemoContactedProp;
        public bool DemoSpoken;
        public bool LearnerDeclined;
        public bool LearnerObservedOnly;
        public bool AttemptStarted;
        public bool OutcomeObserved;
        public bool FeedbackSpoken;
        public ManipulationOutcome LastObservedOutcome;
        public float ObservedProgress;
        public int CompletedLessons;

        public bool IsActive => Phase != LessonPhase.Idle;

        public bool BeginLesson(int mentorSeat, int learnerSeat, TeachingStrategy strategy,
            HouseholdBody prop, string concept)
        {
            if (IsActive || AutonomyCooldownSec > 0f) return false;
            Phase = LessonPhase.Invite;
            MentorSeat = mentorSeat;
            LearnerSeat = learnerSeat;
            Strategy = strategy;
            TargetProp = prop;
            SpokenConcept = concept ?? "block";
            PhaseElapsed = 0f;
            DemoContactedProp = false;
            DemoSpoken = false;
            LearnerDeclined = false;
            LearnerObservedOnly = false;
            AttemptStarted = false;
            OutcomeObserved = false;
            FeedbackSpoken = false;
            LastObservedOutcome = ManipulationOutcome.None;
            ObservedProgress = 0f;
            return true;
        }

        public void MarkDemoPhysicalContact() => DemoContactedProp = true;

        public void RecordLearnerDecline()
        {
            LearnerDeclined = true;
            Phase = LessonPhase.ObserveFeedback;
            PhaseElapsed = 0f;
        }

        public void RecordObserveOnly()
        {
            LearnerObservedOnly = true;
            Phase = LessonPhase.ObserveFeedback;
            PhaseElapsed = 0f;
        }

        public void RecordObservedAttempt(ManipulationOutcome outcome, float progress)
        {
            LastObservedOutcome = outcome;
            ObservedProgress = progress;
            OutcomeObserved = true;
            Phase = LessonPhase.ObserveFeedback;
            PhaseElapsed = 0f;
        }

        public void FinishSession(float autonomyCooldownSec)
        {
            if (IsActive) CompletedLessons++;
            Phase = LessonPhase.Idle;
            MentorSeat = -1;
            PhaseElapsed = 0f;
            AutonomyCooldownSec = Math.Max(4.0f, autonomyCooldownSec);
        }

        public void TickCooldown(float dt)
        {
            if (!IsActive && AutonomyCooldownSec > 0f)
                AutonomyCooldownSec = Math.Max(0f, AutonomyCooldownSec - dt);
        }
    }
}
