using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum IntentSelection : byte { Observe, Rest, Postponed, Share, Abandoned }

    public sealed class SpontaneousIntention
    {
        public string Source { get; private set; } = "";
        public SensoryFeatureCue Cue { get; private set; }
        public int ObservedAt { get; private set; } = -1;
        public int EvaluatedAt { get; private set; } = -1;
        public int SharedAt { get; private set; } = -1;
        public int Emissions { get; private set; }
        public int Revisions { get; private set; }
        public int Gestures { get; private set; }
        public int ReachPractices { get; private set; }
        public float ExperiencedCadence => .86f + .28f * _expectation;
        public bool Repairing => _revised && !_consumed;
        public IntentSelection Selection { get; private set; }
        public float SharePriority { get; private set; }
        public float ObservePriority { get; private set; }
        public float RestPriority { get; private set; }
        public bool HasEvidence => ObservedAt >= 0;
        bool _revised;
        bool _consumed;
        float _expectation = .5f;

        internal void Notice(string source, in SensoryFeatureCue cue, int tick)
        {
            if (HasEvidence && Cue.Similarity(cue) >= .96f && tick - ObservedAt < 600) return;
            Source = source;
            Cue = cue;
            ObservedAt = tick;
            _consumed = _revised = false;
        }

        internal bool Deliberate(int tick, float energy, float curiosity, float valence, float confidence,
            bool memoryAvailable, bool peerAvailable, bool reflecting, float neuralBias)
        {
            if (!HasEvidence || EvaluatedAt == tick) return false;
            EvaluatedAt = tick;
            float novelty = Math.Clamp(1f - (tick - ObservedAt) / 900f, 0f, 1f);
            float significance = Math.Clamp(.5f + valence, 0f, 1f);
            SharePriority = Math.Clamp(.29f * curiosity + .19f * Cue.VisualSalience + .15f * novelty +
                .12f * confidence + .09f * significance + .09f * _expectation + (reflecting ? .06f : 0f) +
                .10f * neuralBias + (Repairing ? .08f : 0f), 0f, 1f);
            ObservePriority = .31f + .16f * curiosity + .07f * (1f - confidence);
            RestPriority = .22f + .64f * (1f - energy);
            Selection = IntentSelection.Observe;
            if (!memoryAvailable || novelty <= 0f) Selection = IntentSelection.Abandoned;
            else if (energy < .27f || RestPriority >= Math.Max(SharePriority, ObservePriority)) Selection = IntentSelection.Rest;
            else if (!_consumed && confidence > 0f && SharePriority >= .52f && SharePriority > ObservePriority)
                Selection = peerAvailable ? IntentSelection.Share : IntentSelection.Postponed;
            return Selection == IntentSelection.Share;
        }

        internal void Shared(int tick)
        {
            SharedAt = tick;
            Emissions++;
            _consumed = true;
        }

        internal void PracticedReach() => ReachPractices = Math.Min(255, ReachPractices + 1);

        internal void Gestured(int tick)
        {
            SharedAt = tick;
            Gestures++;
            _consumed = true;
        }

        internal void Reflect(bool matched, int tick)
        {
            _expectation = .8f * _expectation + .2f * (matched ? 1f : 0f);
            if (matched || _revised || ObservedAt < 0 || tick - ObservedAt >= 900) return;
            _revised = true;
            _consumed = false;
            Revisions++;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["source"] = Source, ["observed"] = ObservedAt, ["evaluated"] = EvaluatedAt,
            ["shared"] = SharedAt, ["emissions"] = Emissions, ["revisions"] = Revisions,
            ["gestures"] = Gestures, ["reachPractices"] = ReachPractices,
            ["selection"] = (int)Selection, ["sharePriority"] = SharePriority,
            ["observePriority"] = ObservePriority, ["restPriority"] = RestPriority,
            ["revised"] = _revised, ["consumed"] = _consumed, ["expectation"] = _expectation,
            ["cue"] = new List<object> { Cue.ColorR, Cue.ColorG, Cue.ColorB, Cue.SizeBucket,
                Cue.Roundness, Cue.MotionDeltaY, Cue.VisualSalience }
        };

        internal static SpontaneousIntention FromData(Dictionary<string, object> data)
        {
            var cue = MiniJson.AsArray(data["cue"]);
            return new SpontaneousIntention
            {
                Source = MiniJson.AsString(data["source"]), ObservedAt = MiniJson.AsInt(data["observed"]),
                EvaluatedAt = MiniJson.AsInt(data["evaluated"]), SharedAt = MiniJson.AsInt(data["shared"]),
                Emissions = MiniJson.AsInt(data["emissions"]), Revisions = MiniJson.AsInt(data["revisions"]),
                Gestures = data.TryGetValue("gestures", out var gestures) ? MiniJson.AsInt(gestures) : 0,
                ReachPractices = data.TryGetValue("reachPractices", out var practices) ? MiniJson.AsInt(practices) : 0,
                Selection = (IntentSelection)MiniJson.AsInt(data["selection"]), SharePriority = MiniJson.AsFloat(data["sharePriority"]),
                ObservePriority = MiniJson.AsFloat(data["observePriority"]), RestPriority = MiniJson.AsFloat(data["restPriority"]),
                _revised = MiniJson.AsBool(data["revised"]), _consumed = MiniJson.AsBool(data["consumed"]),
                _expectation = MiniJson.AsFloat(data["expectation"]),
                Cue = new SensoryFeatureCue(MiniJson.AsFloat(cue[0]), MiniJson.AsFloat(cue[1]), MiniJson.AsFloat(cue[2]),
                    MiniJson.AsFloat(cue[3]), MiniJson.AsFloat(cue[4]), MiniJson.AsFloat(cue[5]), salience: MiniJson.AsFloat(cue[6]))
            };
        }
    }

    public static class VisualDeixis
    {
        public static int Interpret(System.Numerics.Vector3 armOrigin, System.Numerics.Vector3 visibleHand,
            IReadOnlyList<System.Numerics.Vector3> visibleObjects)
        {
            var arm = visibleHand - armOrigin;
            if (arm.LengthSquared() < .0064f) return -1;
            arm = System.Numerics.Vector3.Normalize(arm);
            int selected = -1;
            float best = 0f, second = 0f;
            for (int i = 0; i < visibleObjects.Count; i++)
            {
                var direction = visibleObjects[i] - armOrigin;
                float gap = (visibleObjects[i] - visibleHand).Length();
                if (direction.LengthSquared() < .001f || gap > .20f) continue;
                float alignment = System.Numerics.Vector3.Dot(arm, System.Numerics.Vector3.Normalize(direction));
                if (alignment < .84f) continue;
                float score = alignment - 1.5f * gap;
                if (score > best) { second = best; best = score; selected = i; }
                else second = Math.Max(second, score);
            }
            return best - second >= .075f ? selected : -1;
        }
    }
}
