using System;

namespace DreamMachine.Libraries
{
    // A caller supplies a sensory context and admissible action labels, never the evaluator's answer.
    internal static class ExperienceInquiry
    {
        const int RecallBudgetPerSource = 12;
        internal const string Firsthand = "inquiry-firsthand-outcome";
        internal const string Demonstration = "inquiry-observed-demonstration";

        internal readonly struct Forecast
        {
            public readonly float Probability;
            public readonly int Count;
            public readonly string FirsthandId, DemonstrationId;

            public Forecast(float probability, int count, string firsthandId, string demonstrationId)
            {
                Probability = probability;
                Count = count;
                FirsthandId = firsthandId;
                DemonstrationId = demonstrationId;
            }
        }

        internal static Forecast Retrieve(LibraryThree history, string context, string action, float knowledgePrior,
            bool allowFirsthand, bool allowDemonstration)
        {
            int trials = 0, effects = 0;
            string firsthand = Read(Firsthand, allowFirsthand);
            string demonstration = Read(Demonstration, allowDemonstration);
            return new Forecast((2f * knowledgePrior + effects) / (2f + trials), trials, firsthand, demonstration);

            string Read(string source, bool allowed)
            {
                if (!allowed) return "";
                var record = history.GetOrNull(Key(context, action, source));
                if (record?.Source != source) return "";
                int first = Math.Max(0, record.Appendices.Count - RecallBudgetPerSource);
                for (int i = first; i < record.Appendices.Count; i++)
                {
                    string observed = record.Appendices[i].NewStatement;
                    if (observed != "effect" && observed != "no effect") continue;
                    trials++;
                    if (observed == "effect") effects++;
                }
                return record.Id;
            }
        }

        internal static void Remember(LibraryThree history, string context, string action, bool effect,
            int tick, string source, string evidence)
        {
            history.AppendExperience(Key(context, action, source), effect ? "effect" : "no effect",
                evidence, 1f, tick, source);
        }

        static string Key(string context, string action, string source) => $"inquiry:{context}:{action}:{source}";
    }
}
