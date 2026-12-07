using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Libraries;

namespace DreamMachine.Experiment
{
    public enum ConceptPolicy { Frozen, ActionFrequency, Acquired, Authored }

    internal sealed class ConceptLearner
    {
        internal const string EventSource = "phase3:firsthand", ConsolidationSource = "phase3:consolidated-strategy";
        readonly InquiryChannels _channels;
        readonly ConceptPolicy _policy;
        readonly int _seed;
        readonly List<Rule> _rules = new List<Rule>();
        readonly float[] _strategy = new float[4];
        readonly int[] _actionDuration = new int[3];
        int _exposure, _misses, _duration;
        float _typicalDuration = 2f;
        string _domain, _lastConcept;
        internal int Tick;
        internal readonly LibraryThree Journal;

        internal ConceptLearner(int seed, ConceptPolicy policy, InquiryChannels channels, LibraryThree journal)
        {
            _seed = seed;
            _policy = policy;
            _channels = channels;
            Journal = journal;
        }

        bool Has(InquiryChannels channels) => (_channels & channels) == channels;
        bool UsesModels => (_policy == ConceptPolicy.Acquired || _policy == ConceptPolicy.Authored) &&
            Has(InquiryChannels.Generation);
        bool SharesEvidence => Has(InquiryChannels.Communication);

        // The generic operators are available to every learner. Experience selects useful conditions.
        enum Form { Constant, Value, Equal, Order }

        sealed class Rule
        {
            readonly Dictionary<(int Action, int Category), (int Seen, int Positive, string Latest)> _counts =
                new Dictionary<(int Action, int Category), (int Seen, int Positive, string Latest)>();
            internal readonly Form Kind;
            readonly int _first, _second;
            internal float Loss;

            internal Rule(Form kind, int first = 0, int second = 0)
            {
                Kind = kind;
                _first = first;
                _second = second;
            }

            internal string Label => Kind switch
            {
                Form.Value => $"value({_first})",
                Form.Equal => $"equal({_first},{_second})",
                Form.Order => $"order({_first},{_second})",
                _ => "action-frequency"
            };

            int Category(int[] signals) => Kind switch
            {
                Form.Value => signals[_first],
                Form.Equal => signals[_first] == signals[_second] ? 1 : 0,
                Form.Order => signals[_first].CompareTo(signals[_second]),
                _ => 0
            };

            internal (float Probability, int Seen, string Latest) Predict(int[] signals, int action)
            {
                _counts.TryGetValue((action, Category(signals)), out var observation);
                return ((1f + observation.Positive) / (2f + observation.Seen), observation.Seen, observation.Latest);
            }

            internal void Observe(int[] signals, int action, bool positive, string id)
            {
                var key = (action, Category(signals));
                _counts.TryGetValue(key, out var observation);
                float error = (1f + observation.Positive) / (2f + observation.Seen) - (positive ? 1f : 0f);
                Loss += error * error;
                _counts[key] = (observation.Seen + 1, observation.Positive + (positive ? 1 : 0), id);
            }
        }

        internal void Begin(string domain, string allowedRecall = null, int recallLimit = 0)
        {
            _domain = domain;
            _misses = _exposure = _duration = 0;
            Array.Clear(_actionDuration, 0, _actionDuration.Length);
            _lastConcept = null;
            _rules.Clear();
            _rules.Add(new Rule(Form.Constant));
            if (UsesModels)
            {
                for (int channel = 0; channel < 4; channel++) _rules.Add(new Rule(Form.Value, channel));
                foreach (var pair in LibraryTwo.ComparisonPairs(4))
                {
                    _rules.Add(new Rule(Form.Equal, pair.First, pair.Second));
                    _rules.Add(new Rule(Form.Order, pair.First, pair.Second));
                }
            }
            if (_policy == ConceptPolicy.Frozen || !Has(InquiryChannels.Autobiography) || allowedRecall == null) return;
            foreach (var record in Journal.Beliefs.Values
                .Where(record => record.Source == EventSource && record.Id.StartsWith("phase3:" + allowedRecall + ":", StringComparison.Ordinal))
                .OrderByDescending(record => record.Appendices[0].Timestamp)
                .Take(recallLimit)
                .OrderBy(record => record.Appendices[0].Timestamp))
            {
                string[] fields = record.Appendices[0].Evidence.Split(',');
                int[] signals = Array.ConvertAll(fields[0].Split('/'), Parse);
                Learn(signals, Parse(fields[1]), fields[2] == "1", Parse(fields[3]), record.Id);
            }
        }

        internal void Consolidate()
        {
            if (!Has(InquiryChannels.Consolidation | InquiryChannels.Autobiography | InquiryChannels.Communication) ||
                !UsesModels || _exposure == 0) return;
            float baseline = _rules[0].Loss;
            foreach (var rule in _rules)
                _strategy[(int)rule.Kind] = Math.Max(_strategy[(int)rule.Kind], (baseline - rule.Loss) / _exposure);
            _typicalDuration = _duration / (float)_exposure;
            string values = string.Join(",", _strategy.Append(_typicalDuration)
                .Select(value => value.ToString("R", CultureInfo.InvariantCulture)));
            Journal.AppendExperience("phase3:strategy", "Forecast gains by comparison operator", values, .5f, ++Tick, ConsolidationSource);
        }

        internal void RestoreStrategy()
        {
            if (!Has(InquiryChannels.Consolidation | InquiryChannels.Autobiography | InquiryChannels.Communication) ||
                !Journal.Beliefs.TryGetValue("phase3:strategy", out var record)) return;
            string[] values = record.Appendices[record.Appendices.Count - 1].Evidence.Split(',');
            for (int i = 0; i < _strategy.Length; i++)
                _strategy[i] = float.Parse(values[i], CultureInfo.InvariantCulture);
            _typicalDuration = float.Parse(values[_strategy.Length], CultureInfo.InvariantCulture);
        }

        internal (float Probability, string Concept, string Sources, float Disagreement) Forecast(ConceptObservation observation, int action)
        {
            Rule best = _rules[0];
            var simpler = best.Predict(observation.Signals, action);
            float bestPenalty = 0f;
            float min = simpler.Probability, max = min;
            bool knowledge = Has(InquiryChannels.Knowledge) && UsesModels && SharesEvidence;
            bool suppliedRule = _policy == ConceptPolicy.Authored && _domain.StartsWith("route", StringComparison.Ordinal);
            foreach (var model in _rules.Skip(1))
            {
                var estimate = model.Predict(observation.Signals, action);
                if (SharesEvidence && estimate.Seen > 0)
                {
                    min = Math.Min(min, estimate.Probability);
                    max = Math.Max(max, estimate.Probability);
                }
                float prior = SharesEvidence ? _strategy[(int)model.Kind] : 0f;
                float complexity = knowledge ? StatisticalLibraryOne.ConceptPrior(suppliedRule, model.Label).ComplexityCost : .12f;
                float penalty = model.Loss - _rules[0].Loss + complexity - prior * 2f;
                if (estimate.Seen < 2 || penalty >= bestPenalty || !SharesEvidence) continue;
                bestPenalty = penalty;
                best = model;
            }
            var chosen = best.Predict(observation.Signals, action);
            string source = chosen.Latest ?? "";
            if (knowledge)
                source += (source == "" ? "" : " + ") + StatisticalLibraryOne.ConceptPrior(suppliedRule, best.Label).Attribution;
            if (SharesEvidence && _strategy[(int)best.Kind] > 0) source += " + " + ConsolidationSource;
            return (chosen.Probability, best.Label, source, max - min);
        }

        internal (int Action, float Forecast, string Concept, string Sources, string Alternatives) Choose(ConceptObservation sense, int attempt)
        {
            if (_policy == ConceptPolicy.Frozen)
                return ((_seed + attempt) % sense.Costs.Length, .5f, "action-frequency", "", "fixed balanced schedule");
            float bestValue = float.NegativeInfinity;
            var choice = (Action: 0, Forecast: .5f, Concept: "", Sources: "", Alternatives: "");
            var alternatives = new string[sense.Costs.Length];
            for (int offset = 0; offset < sense.Costs.Length; offset++)
            {
                int action = (_seed + offset + attempt) % sense.Costs.Length;
                var forecast = Forecast(sense, action);
                int evidenceCount = _rules[0].Predict(sense.Signals, action).Seen;
                // A distinguishing intervention is worth more when the competing models disagree.
                float information = UsesModels && SharesEvidence
                    ? (.04f + .25f * forecast.Disagreement) / (1f + .18f * evidenceCount) : 0f;
                float expectedDelay = (_typicalDuration * 2f + _actionDuration[action]) / (2f + evidenceCount);
                float value = forecast.Probability - sense.Costs[action] - .015f * expectedDelay + information;
                alternatives[action] = FormattableString.Invariant(
                    $"{action}/{forecast.Concept}/{forecast.Probability:F3}/{forecast.Disagreement:F3}/{expectedDelay:F2}/{value:F3}");
                if (value <= bestValue) continue;
                bestValue = value;
                choice = (action, forecast.Probability, forecast.Concept, forecast.Sources, "");
            }
            choice.Alternatives = string.Join(" | ", alternatives);
            if (_misses >= 9 && choice.Forecast < .32f) choice.Action = -1;
            return choice;
        }

        internal string Remember(ConceptObservation observation, int action, bool effect, int delay,
            float forecast, string concept, string sources)
        {
            Tick += delay;
            _misses = effect ? 0 : _misses + 1;
            string id = $"phase3:{_domain}:{Tick}";
            string evidence = $"{string.Join("/", observation.Signals)},{action},{(effect ? 1 : 0)},{delay}";
            Journal.AppendExperience(id, effect ? "Observed target effect" : "Observed completion without target effect",
                evidence, 1f, Tick, EventSource);
            if (concept != _lastConcept && concept != "action-frequency")
            {
                bool guided = concept == "order(1,3)" && sources.Contains(StatisticalLibraryOne.ResearcherComparison);
                string origin = guided ? "phase3:researcher-guided-hypothesis" : "phase3:acquired-hypothesis";
                Journal.AppendExperience($"phase3:concept:{_domain}:{origin}", concept, id, forecast, Tick, origin);
            }
            _lastConcept = concept;
            if (Has(InquiryChannels.Autobiography) && _policy != ConceptPolicy.Frozen)
                Learn(observation.Signals, action, effect, delay, id);
            return id;
        }

        void Learn(int[] signals, int action, bool effect, int delay, string id)
        {
            _exposure++;
            _duration += delay;
            _actionDuration[action] += delay;
            foreach (var rule in _rules) rule.Observe(signals, action, effect, id);
        }

        static int Parse(string token) => int.Parse(token, CultureInfo.InvariantCulture);
    }
}
