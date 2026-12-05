using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DreamMachine.Libraries
{
    [Flags]
    public enum ReflectiveAccess { Knowledge = 1, Generation = 2, Autobiography = 4, All = 7 }
    public enum InquiryStrategy { Fixed, Frequency, Reflective }

    public readonly struct InquiryOption
    {
        public readonly int Action, Evidence;
        public readonly float Effort, Prior;
        public readonly string Attribution;

        public InquiryOption(int action, int evidence, float effort, float prior = .5f, string attribution = "")
        {
            Action = action; Evidence = evidence; Effort = effort; Prior = prior; Attribution = attribution;
        }
    }

    public readonly struct InquiryDecision
    {
        public readonly InquiryOption Option;
        public readonly float Forecast, Pooled, Conditional, Uncertainty;
        public readonly int Rule, Comparison;
        public readonly string Strategy, Reason, Supporting, Contradicting, Alternatives;
        public readonly bool SeekHelp;

        internal InquiryDecision(InquiryOption option, float forecast, float pooled, float conditional, float uncertainty,
            int rule, int comparison, string strategy, string reason, string supporting, string contradicting,
            string alternatives, bool seekHelp = false)
        {
            Option = option; Forecast = forecast; Pooled = pooled; Conditional = conditional; Uncertainty = uncertainty;
            Rule = rule; Comparison = comparison; Strategy = strategy; Reason = reason; Supporting = supporting;
            Contradicting = contradicting; Alternatives = alternatives; SeekHelp = seekHelp;
        }
    }

    /// <summary>One bounded reasoning policy over admissible controls and sensed evidence.</summary>
    public static class ReflectiveInquiry
    {
        const int RecallLimit = 24, EvidenceBits = 5;
        const string OutcomeSource = "phase4:observed-completion";
        const string StrategySource = "phase4:strategy-evaluation";
        const string ConceptSource = "phase4:acquired-composition";

        readonly struct Sample
        {
            internal readonly int Action, Evidence;
            internal readonly bool Effect;
            internal readonly float Pooled, Conditional;
            internal readonly string Link;

            internal Sample(string[] fields, string link)
            {
                Action = int.Parse(fields[0], CultureInfo.InvariantCulture);
                Evidence = int.Parse(fields[1], CultureInfo.InvariantCulture);
                Effect = fields[2] == "1";
                Pooled = float.Parse(fields[3], CultureInfo.InvariantCulture);
                Conditional = float.Parse(fields[4], CultureInfo.InvariantCulture);
                Link = link;
            }
        }

        readonly struct Model
        {
            internal readonly int Mask, Seen;
            internal readonly float Value;
            internal readonly string For, Against;

            internal Model(int mask, int seen, float value, string supporting, string contradicting)
            {
                Mask = mask; Seen = seen; Value = value; For = supporting; Against = contradicting;
            }
        }

        public static InquiryDecision Plan(LibraryThree history, string question, IReadOnlyList<InquiryOption> options,
            InquiryStrategy strategy, ReflectiveAccess access, int opportunity, string recall = null,
            int holdControl = -1, int comparisons = 0, int misses = 0, int recallLimit = RecallLimit,
            string strategyExperience = null)
        {
            if (options.Count == 0) throw new ArgumentException("An inquiry needs an available option.", nameof(options));
            if (strategy == InquiryStrategy.Fixed)
            {
                var choice = options[opportunity % options.Count];
                return new InquiryDecision(choice, .5f, .5f, .5f, 1f, 0, -1, "fixed",
                    "balanced schedule", "", "", "");
            }
            bool autobiographical = Has(ReflectiveAccess.Autobiography);
            var current = autobiographical ? Read(history, question, RecallLimit) : Array.Empty<Sample>();
            var older = autobiographical && recall != null ? Read(history, recall, Math.Clamp(recallLimit, 0, RecallLimit)) :
                Array.Empty<Sample>();
            bool compose = strategy == InquiryStrategy.Reflective && Has(ReflectiveAccess.Generation);
            float pastChange = compose && autobiographical && strategyExperience != null
                ? Math.Clamp(-ForecastDifference(Read(history, strategyExperience, 8)), -.16f, .16f) : 0f;
            float recentChange = ForecastDifference(current);
            float allowedLoss = .40f + pastChange;
            var decisions = new InquiryDecision[options.Count];
            int best = 0;
            float bestUtility = float.NegativeInfinity;
            for (int offset = 0; offset < options.Count; offset++)
            {
                int i = (offset + opportunity) % options.Count;
                InquiryOption option = options[i];
                float prior = Has(ReflectiveAccess.Knowledge) ? option.Prior : .5f;
                var local = current.Where(row => row.Action == option.Action).ToArray();
                var retrieved = older.Where(row => row.Action == option.Action && row.Evidence == option.Evidence).ToArray();
                var pooled = Fit(local, option.Evidence, 0, prior);
                var familiar = Fit(retrieved, option.Evidence, 0, prior);
                bool contradiction = local.Length >= 2 && retrieved.Length > 0 &&
                    Math.Abs(pooled.Value - familiar.Value) > .24f;
                // Archive evidence has bounded influence and yields to repeated contradictory local outcomes.
                var source = contradiction ? local : retrieved.TakeLast(3).Concat(local).ToArray();
                var context = compose ? SelectModel(source, option.Evidence, prior) : pooled;
                bool useConditional = compose && (context.Mask != 0 ||
                    (!contradiction && retrieved.Length > 0 && source.Length > local.Length)) && recentChange < allowedLoss;
                float probability = useConditional ? context.Value : pooled.Value;
                string origin = Has(ReflectiveAccess.Knowledge) ? option.Attribution : "";
                string supporting = useConditional ? context.For : pooled.For;
                string counterexample = useConditional ? context.Against : pooled.Against;
                if (origin.Length != 0) supporting = supporting.Length == 0 ? origin : supporting + " + " + origin;
                string reason = contradiction ? "local outcomes contradict retrieved experience" :
                    recentChange >= allowedLoss ? "recent forecast errors favor the simpler model" :
                    useConditional ? "matched context supports a conditional forecast" :
                    pooled.Seen < 3 ? "insufficient local outcomes for a conditional forecast" : "no conditional model improved the forecast";
                if (pastChange != 0f)
                    reason += FormattableString.Invariant($"; threshold revised by {pastChange:F3} from phase4:effects:{strategyExperience}");
                float uncertainty = 2f / (2f + (useConditional ? context.Seen : pooled.Seen));
                decisions[i] = new InquiryDecision(option, probability, pooled.Value, context.Value, uncertainty,
                    useConditional ? context.Mask : 0, -1, useConditional ? "conditional" : "frequency",
                    reason, supporting, counterexample, "");
                float disagreement = Math.Abs(context.Value - pooled.Value);
                float utility = probability - option.Effort + (compose ? .12f * disagreement : 0f);
                if (utility <= bestUtility) continue;
                best = i;
                bestUtility = utility;
            }
            var selected = decisions[best];
            int comparison = -1;
            if (compose && holdControl >= 0 && comparisons < 3 && selected.Option.Action != holdControl)
            {
                int matching = current.Count(row => row.Evidence == selected.Option.Evidence);
                var alternate = decisions
                    .Where(d => d.Option.Action != selected.Option.Action)
                    .OrderByDescending(d => Math.Abs(d.Pooled - d.Conditional) + .2f * d.Uncertainty)
                    .Select(d => (int?)d.Option.Action).FirstOrDefault();
                if (matching < 2 && alternate.HasValue &&
                    (selected.Uncertainty >= .50f || Math.Abs(selected.Pooled - selected.Conditional) >= .12f))
                    comparison = comparisons == 0 && decisions.Any(d => d.Option.Action == holdControl) ? holdControl : alternate.Value;
            }
            bool help = misses >= 7 && selected.Forecast < .40f;
            string alternatives = string.Join(" | ", decisions.Select(d => FormattableString.Invariant(
                $"{d.Option.Action}:p={d.Pooled:F3}/{d.Conditional:F3};mask={d.Rule};uncertainty={d.Uncertainty:F3}")));
            return new InquiryDecision(selected.Option, selected.Forecast, selected.Pooled, selected.Conditional,
                selected.Uncertainty, selected.Rule, comparison, selected.Strategy,
                help ? "repeated failed attempts and weak forecasts" : selected.Reason,
                selected.Supporting, selected.Contradicting, alternatives, help);

            bool Has(ReflectiveAccess bit) => (access & bit) == bit;
        }

        static Sample[] Read(LibraryThree history, string question, int limit)
        {
            var record = history.GetOrNull("phase4:effects:" + question);
            if (record?.Source != OutcomeSource) return Array.Empty<Sample>();
            int start = Math.Max(0, record.Appendices.Count - limit);
            var samples = new Sample[record.Appendices.Count - start];
            for (int i = start; i < record.Appendices.Count; i++)
            {
                var entry = record.Appendices[i];
                samples[i - start] = new Sample(entry.Evidence.Split(','), record.Id + "@" + i);
            }
            return samples;
        }

        static Model SelectModel(Sample[] source, int evidence, float prior)
        {
            var best = Fit(source, evidence, 0, prior);
            if (source.Length < 4) return best;
            float bestLoss = ForwardLoss(source, 0, prior);
            foreach (int mask in LibraryTwo.ComposeConditions(EvidenceBits))
            {
                var candidate = Fit(source, evidence, mask, prior);
                if (candidate.Seen < 2 || candidate.Seen == source.Length) continue;
                float complexity = (mask & (mask - 1)) != 0 ? .08f : .04f;
                float loss = ForwardLoss(source, mask, prior) + complexity;
                if (loss >= bestLoss) continue;
                best = candidate;
                bestLoss = loss;
            }
            return best;
        }

        static float ForwardLoss(Sample[] source, int mask, float prior)
        {
            float loss = 0f;
            for (int i = 2; i < source.Length; i++)
            {
                int seen = 0, successes = 0;
                for (int j = 0; j < i; j++)
                {
                    if ((source[j].Evidence & mask) != (source[i].Evidence & mask)) continue;
                    seen++;
                    if (source[j].Effect) successes++;
                }
                loss += Loss((2f * prior + successes) / (2f + seen), source[i].Effect);
            }
            return loss / (source.Length - 2);
        }

        static Model Fit(Sample[] source, int evidence, int mask, float prior)
        {
            int seen = 0, successes = 0;
            string positive = "", negative = "";
            foreach (var row in source)
            {
                if ((row.Evidence & mask) != (evidence & mask)) continue;
                seen++;
                if (row.Effect) { successes++; positive = row.Link; }
                else negative = row.Link;
            }
            float probability = (2f * prior + successes) / (2f + seen);
            return new Model(mask, seen, probability, probability >= .5f ? positive : negative,
                probability >= .5f ? negative : positive);
        }

        static float Loss(float probability, bool effect)
        {
            float difference = probability - (effect ? 1f : 0f);
            return difference * difference;
        }

        static float ForecastDifference(Sample[] history) =>
            history.TakeLast(8).Sum(row => Loss(row.Conditional, row.Effect) - Loss(row.Pooled, row.Effect));

        public static void RecordDecision(LibraryThree history, string question, InquiryDecision decision, int tick, string origin)
        {
            string evidence = FormattableString.Invariant(
                $"{origin}; action {decision.Option.Action}; observed {decision.Option.Evidence}; forecast {decision.Forecast:F3}; rule {decision.Rule}; comparison {decision.Comparison}; supporting {decision.Supporting}; contradicting {decision.Contradicting}; {decision.Reason}; alternatives {decision.Alternatives}.");
            history.AppendExperience("phase4:decisions:" + question, decision.Strategy, evidence,
                1f - decision.Uncertainty, tick, StrategySource);
        }

        public static void Complete(LibraryThree history, string question, InquiryDecision decision, bool effect,
            int tick, string observed)
        {
            string key = "phase4:effects:" + question;
            string payload = FormattableString.Invariant(
                $"{decision.Option.Action},{decision.Option.Evidence},{(effect ? 1 : 0)},{decision.Pooled:R},{decision.Conditional:R},{observed}");
            var record = history.AppendExperience(key, effect ? "effect" : "no effect", payload, 1f, tick, OutcomeSource);
            if (decision.Rule == 0) return;
            string concept = $"{decision.Option.Action} when evidence & {decision.Rule} = {decision.Option.Evidence & decision.Rule}";
            history.AppendExperience("phase4:concept:" + question + ":" + concept,
                (decision.Forecast >= .5f) == effect ? "forecast supported" : "counterexample",
                $"{record.Id}@{record.Appendices.Count - 1}; supporting {decision.Supporting}; contradicting {decision.Contradicting}",
                1f - decision.Uncertainty, tick, ConceptSource);
        }
    }
}
