using System;
using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Libraries;
using DreamMachine.Util;
using DreamMachine.Vision;

namespace DreamMachine.Mind
{
    public readonly struct ReachPrediction
    {
        public readonly int Track, SampleTick, Context;
        public readonly float Probability, Uncertainty;
        public ReachPrediction(int track, int sampleTick, int context, float probability, float uncertainty)
        {
            Track = track; SampleTick = sampleTick; Context = context;
            Probability = probability; Uncertainty = uncertainty;
        }
    }

    /// <summary>One learner's expectations for contacting a recently seen region with their own hand.</summary>
    public sealed class ReachSelfModel
    {
        readonly int[] _attempts = new int[3];
        readonly int[] _contacts = new int[3];
        int _lastConsolidated;

        static int Context(CameraWorldModel.ImageTrack track) =>
            track.DepthConfidence < .15f || !track.EstimatedDepth.HasValue ? 0 : track.EstimatedDepth.Value < .35f ? 1 : 2;

        public ReachPrediction Predict(CameraWorldModel.ImageTrack track)
        {
            int context = Context(track);
            return new ReachPrediction(track.Id, track.Tick, context, (_contacts[context] + 1f) / (_attempts[context] + 2f),
                1f / MathF.Sqrt(_attempts[context] + 1f));
        }

        public bool Observe(LibraryThree history, ReachPrediction prediction, HouseholdManipulation action, int contacts, int tick)
        {
            if (action?.Completed != true || action.Initiation != ManipulationInitiation.SelfInitiated ||
                prediction.Track <= 0 || prediction.SampleTick > tick || (uint)prediction.Context >= _attempts.Length)
                return false;
            string id = $"reach-self:{tick}:{prediction.Track}";
            if (history.GetOrNull(id) != null) return false;
            bool touched = contacts > 0 || action.Grasped;
            int context = prediction.Context;
            _attempts[context]++;
            if (touched) _contacts[context]++;
            float revised = (_contacts[context] + 1f) / (_attempts[context] + 2f);
            history.AppendExperience(id, touched ? "My hand made contact" : "My hand did not make contact",
                FormattableString.Invariant($"imageTrack={prediction.Track}; observedAt={prediction.SampleTick}; depthContext={context}; expectedContact={prediction.Probability:F3}; uncertainty={prediction.Uncertainty:F3}; contact={touched}; revisedContact={revised:F3}; elapsed={action.Elapsed:F3}; motorOutcome={action.Outcome}"),
                1f - 1f / (_attempts[context] + 1f), tick, "self-observed-native-reach");
            return true;
        }

        public void Consolidate(LibraryThree history, int day, int tick)
        {
            int total = _attempts[0] + _attempts[1] + _attempts[2];
            if (total <= _lastConsolidated) return;
            _lastConsolidated = total;
            history.AppendExperience($"reach-self:review:{day}", "Reviewed my recent reaching outcomes",
                $"unknownDepth={_contacts[0]}/{_attempts[0]}; near={_contacts[1]}/{_attempts[1]}; farther={_contacts[2]}/{_attempts[2]}",
                .4f, tick, "overnight-native-reach-review");
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["attempts"] = _attempts, ["contacts"] = _contacts, ["reviewed"] = _lastConsolidated
        };

        internal static ReachSelfModel FromData(Dictionary<string, object> data)
        {
            var model = new ReachSelfModel { _lastConsolidated = MiniJson.AsInt(data["reviewed"]) };
            var attempts = MiniJson.AsArray(data["attempts"]);
            var contacts = MiniJson.AsArray(data["contacts"]);
            for (int i = 0; i < model._attempts.Length; i++)
            {
                model._attempts[i] = MiniJson.AsInt(attempts[i]);
                model._contacts[i] = MiniJson.AsInt(contacts[i]);
            }
            return model;
        }
    }
}
