using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Util;

namespace DreamMachine.Sim
{
    public enum InquiryProgress : byte { Noticed, Question, Exploring, Deferred, Reviewed }

    /// <summary>Prospective state for the learner's current question. Observed results remain in Library III.</summary>
    public sealed class MotionInquiry
    {
        public const string Topic = "motion-after-release";
        public InquiryProgress Progress { get; internal set; }
        public int LastObservation { get; internal set; } = -1;
        public int NextOpportunity { get; internal set; }
        public int Attempts { get; internal set; }
        public int Comparisons { get; internal set; }
        public int LastKind { get; internal set; } = -1;
        public float LastForecast { get; internal set; } = .5f;
        public float LastPredictionError { get; internal set; }
        internal int ObservedKinds, ObservedEffects;

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["progress"] = (int)Progress, ["last"] = LastObservation, ["next"] = NextOpportunity,
            ["attempts"] = Attempts, ["comparisons"] = Comparisons, ["kind"] = LastKind,
            ["forecast"] = LastForecast, ["error"] = LastPredictionError,
            ["kinds"] = ObservedKinds, ["effects"] = ObservedEffects
        };

        internal static MotionInquiry FromData(Dictionary<string, object> data)
        {
            var progress = (InquiryProgress)MiniJson.AsInt(data["progress"]);
            return new MotionInquiry
            {
                // The native action is transient. Keep its question due for another opportunity.
                Progress = progress == InquiryProgress.Exploring ? InquiryProgress.Deferred : progress,
                LastObservation = MiniJson.AsInt(data["last"]), NextOpportunity = MiniJson.AsInt(data["next"]),
                Attempts = MiniJson.AsInt(data["attempts"]), Comparisons = MiniJson.AsInt(data["comparisons"]),
                LastKind = MiniJson.AsInt(data["kind"]), LastForecast = MiniJson.AsFloat(data["forecast"]),
                LastPredictionError = MiniJson.AsFloat(data["error"]),
                ObservedKinds = MiniJson.AsInt(data["kinds"]), ObservedEffects = MiniJson.AsInt(data["effects"])
            };
        }
    }

    public sealed partial class WorldSimulation
    {
        public InquiryStrategy MotionInquiryStrategy { get; set; } = InquiryStrategy.AdaptiveInformation;

        public bool CanConsiderMotionInquiry(int seat)
        {
            var study = ExpressionChild(seat)?.State.MotionStudy;
            return study != null && !IsNight && study.Progress is not (InquiryProgress.Noticed or InquiryProgress.Exploring) &&
                TickCount >= study.NextOpportunity;
        }

        public InquiryDecision ForecastReleaseMotion(int seat, in SensoryFeatureCue cue)
        {
            var state = ExpressionChild(seat)?.State;
            if (state == null) return default;
            var access = ReflectiveAccess.All;
            if ((state.LibraryMasks & LibraryAblationMask.MaskLibraryTwo) != 0) access &= ~ReflectiveAccess.Generation;
            if ((state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) != 0) access &= ~ReflectiveAccess.Autobiography;
            int kind = cue.Roundness >= .65f ? 1 : 0;
            var option = new InquiryOption(kind, kind, .08f + (1f - cue.VisualSalience) * .12f);
            return ReflectiveInquiry.Plan(state.Library, MotionInquiry.Topic, new[] { option }, MotionInquiryStrategy,
                access, state.MotionStudy.Attempts);
        }

        public int ChooseMotionInvestigation(int seat, IReadOnlyList<SensoryFeatureCue> visible, out InquiryDecision decision)
        {
            decision = default;
            if (!CanConsiderMotionInquiry(seat)) return -1;
            var child = ExpressionChild(seat);
            var study = child.State.MotionStudy;
            var affect = child.State.Emotions;
            var infant = GetInfantStateBySeat(seat);
            float motivation = .55f * (infant?.PersistentCuriosity ?? affect.Curiosity) +
                .45f * affect.Curiosity - .12f * affect.FearOfFalling;
            if (child.Body.Energy < .32f || motivation < .37f)
            {
                study.Progress = InquiryProgress.Deferred;
                study.NextOpportunity = TickCount + 24;
                return -1;
            }
            int choice = -1;
            float utility = float.NegativeInfinity;
            for (int offset = 0; offset < visible.Count; offset++)
            {
                int i = (study.Attempts + offset) % visible.Count;
                var cue = visible[i];
                if (cue.VisualSalience < .35f) continue;
                var candidate = ForecastReleaseMotion(seat, cue);
                float value = candidate.Uncertainty - candidate.Option.Effort;
                if (choice >= 0 && value <= utility) continue;
                utility = value;
                choice = i;
                decision = candidate;
            }
            if (choice < 0) study.NextOpportunity = TickCount + 16;
            return choice;
        }

        public void BeginMotionInvestigation(int seat, in InquiryDecision decision, bool mentorGuided = false)
        {
            if (!CanConsiderMotionInquiry(seat)) return;
            var state = ExpressionChild(seat).State;
            var study = state.MotionStudy;
            if (study.LastKind >= 0 && study.LastKind != decision.Option.Evidence) study.Comparisons++;
            study.LastKind = decision.Option.Evidence;
            study.LastForecast = decision.Forecast;
            study.Attempts++;
            study.Progress = InquiryProgress.Exploring;
            study.NextOpportunity = TickCount + 36;
            ReflectiveInquiry.RecordDecision(state.Library, MotionInquiry.Topic, decision, TickCount,
                mentorGuided ? "mentor-guided comparison" : "self-selected physical comparison");
            var cloud = state.EnsureMindCloud();
            if (!cloud.Questions.Exists(question => question.Target == MotionInquiry.Topic && !question.Resolved))
                cloud.GenerateQuestion(TickCount, MotionInquiry.Topic, decision.Uncertainty, "resumed open motion inquiry");
            cloud.SetHypothesis("Observed motion may recur after release", MotionInquiry.Topic, decision.Forecast, TickCount);
            var related = state.Library.GetOrNull("phase4:effects:" + MotionInquiry.Topic);
            if (related == null || (state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) != 0) return;
            cloud.AddRetrievedCue("LibraryIII", related.Id, related.Source, related.Statement, related.Confidence, TickCount);
            var canvas = state.EnsureMentalCanvas();
            canvas.ProjectInternalExperience(CanvasSourceKind.RememberedLived, related.Id, "Earlier observed motion",
                "A possible comparison after release", 0f, 0f, 0f, .55f, .4f, state.Emotions.Valence,
                CoordinateMilliseconds, related.Id, "motion-investigation-retrieval");
            if (state.Callosum != null && state.HybridWetware != null)
                state.Callosum.StepBidirectional(state.HybridWetware, CoordinateMilliseconds,
                    canvas.EncodeToCallosumVector(state.Callosum.Dim), Dt, related.Id);
        }

        public void InterruptMotionInvestigation(int seat)
        {
            var study = ExpressionChild(seat)?.State.MotionStudy;
            if (study == null || study.Progress == InquiryProgress.Noticed) return;
            if (study.Progress == InquiryProgress.Exploring) study.Progress = InquiryProgress.Deferred;
            study.NextOpportunity = Math.Max(study.NextOpportunity, TickCount + 16);
        }

        public void ObserveReleaseMotion(int seat, in SensoryFeatureCue cue, float displacement, float visibility,
            InquiryDecision? prediction = null, bool mentorGuided = false)
        {
            var child = ExpressionChild(seat);
            if (child == null || IsNight || !float.IsFinite(displacement) || displacement < 0f ||
                !(visibility >= .65f) || cue.VisualSalience < .35f) return;
            var state = child.State;
            var study = state.MotionStudy;
            if (study.LastObservation == TickCount) return;
            bool moved = displacement >= .10f;
            var appraisal = prediction ?? ForecastReleaseMotion(seat, cue);
            ReflectiveInquiry.Complete(state.Library, MotionInquiry.Topic, appraisal, moved, TickCount,
                FormattableString.Invariant($"perceived displacement {displacement:F3}m; visibility {visibility:F2}; mentorGuided={mentorGuided}"));
            study.LastObservation = TickCount;
            study.ObservedKinds |= 1 << appraisal.Option.Evidence;
            study.ObservedEffects |= moved ? 2 : 1;
            study.LastPredictionError = (moved ? 1f : 0f) - appraisal.Forecast;
            if (study.ObservedKinds != 3 || study.ObservedEffects != 3) return;
            if (study.Progress == InquiryProgress.Noticed)
                state.Emotions.Excite(.12f * visibility, 0f, 0f, 0f, 0f);
            study.Progress = prediction.HasValue ? InquiryProgress.Reviewed : InquiryProgress.Question;
            if (prediction.HasValue && Math.Abs(study.LastPredictionError) < .25f)
                study.NextOpportunity = Math.Max(study.NextOpportunity, TickCount + 120);
            var cloud = state.EnsureMindCloud();
            cloud.AddObservation(TickCount, "visual", MotionInquiry.Topic,
                moved ? "object traveled after release" : "object stayed near its release", 0f, visibility);
            cloud.GenerateQuestion(TickCount, MotionInquiry.Topic, appraisal.Uncertainty, "different observed release motions");
        }
    }
}
