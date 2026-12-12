using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum ExchangeStrategy : byte { None, Initial, RepeatDelivery, DescribeProperty, DeferJudgment }
    public enum ExchangeReflectionMode : byte { Adaptive, Frozen, Disconnected, NoRepair }

    /// <summary>A bounded ARK appraisal of the learner's latest exchange. Its evidence remains in Library III.</summary>
    public sealed class ReflectiveExchange
    {
        public string Source { get; private set; } = "";
        public string Evidence { get; private set; } = "";
        public int Peer { get; private set; } = -1;
        public uint Form { get; private set; }
        public float PredictedMatch { get; private set; } = .5f;
        public ResponseEvidence Outcome { get; private set; }
        public ExchangeStrategy Strategy { get; private set; }
        public int ScoredPredictions { get; private set; }
        public float MeanSquaredError { get; private set; }
        internal SensoryFeatureCue ObservedAlternative { get; private set; }

        internal bool CanDisambiguate(string source, int peer) =>
            Outcome == ResponseEvidence.Different && Source == source && Peer == peer && Evidence.Length > 0;

        internal void Predict(string source, int peer, uint form, float confidence, ExchangeStrategy strategy)
        {
            if (Source == source && Peer == peer && Form == form &&
                Outcome is ResponseEvidence.Matching or ResponseEvidence.Different)
            {
                float observedSuccess = Outcome == ResponseEvidence.Matching ? .75f : .25f;
                confidence = .7f * confidence + .3f * observedSuccess;
            }
            Source = source;
            Peer = peer;
            Form = form;
            PredictedMatch = Math.Clamp(confidence, .05f, .95f);
            Strategy = strategy;
            Outcome = ResponseEvidence.Awaiting;
            Evidence = "";
        }

        internal void Evaluate(ResponseEvidence outcome, string evidence, in SensoryFeatureCue observed)
        {
            if (Outcome != ResponseEvidence.Awaiting) return;
            Outcome = outcome;
            Evidence = evidence;
            ObservedAlternative = observed;
            if (outcome is ResponseEvidence.Matching or ResponseEvidence.Different)
            {
                float error = PredictedMatch - (outcome == ResponseEvidence.Matching ? 1f : 0f);
                MeanSquaredError += (error * error - MeanSquaredError) / ++ScoredPredictions;
            }
            else if (outcome == ResponseEvidence.Unobservable) Strategy = ExchangeStrategy.DeferJudgment;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["source"] = Source, ["evidence"] = Evidence, ["peer"] = Peer,
            ["form"] = Form.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["prediction"] = PredictedMatch, ["outcome"] = (int)Outcome, ["strategy"] = (int)Strategy,
            ["count"] = ScoredPredictions, ["meanError"] = MeanSquaredError,
            ["observed"] = ExpressiveDevelopment.CueData(ObservedAlternative)
        };

        internal static ReflectiveExchange FromData(Dictionary<string, object> data)
        {
            uint.TryParse(MiniJson.AsString(data["form"]), out uint form);
            return new ReflectiveExchange
            {
                Source = MiniJson.AsString(data["source"]), Evidence = MiniJson.AsString(data["evidence"]),
                Peer = MiniJson.AsInt(data["peer"]), Form = form, PredictedMatch = MiniJson.AsFloat(data["prediction"]),
                Outcome = (ResponseEvidence)MiniJson.AsInt(data["outcome"]),
                Strategy = (ExchangeStrategy)MiniJson.AsInt(data["strategy"]),
                ScoredPredictions = MiniJson.AsInt(data["count"]), MeanSquaredError = MiniJson.AsFloat(data["meanError"]),
                ObservedAlternative = ExpressiveDevelopment.ReadCue(data["observed"])
            };
        }
    }
}
