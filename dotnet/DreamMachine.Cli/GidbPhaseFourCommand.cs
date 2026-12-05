using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Experiment;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class GidbPhaseFourCommand
    {
        internal static int Run(string[] args, bool information = false)
        {
            string command = information ? "--gidb-information" : "--gidb-phase4";
            if (args.Length != 2 || args[0] != command || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine($"Usage: {command} <output-directory>");
                return 2;
            }
            var sessions = new List<IList<string>>();
            var timeline = new List<IList<string>>();
            var history = new List<IList<string>>();
            int first = information ? 401 : RecursiveInquiryStudy.FirstSeed;
            int count = information ? 4 : RecursiveInquiryStudy.SeedCount;
            var strategies = information
                ? new[] { InquiryStrategy.Random, InquiryStrategy.Frequency, InquiryStrategy.Reflective,
                    InquiryStrategy.InformationGain, InquiryStrategy.AdaptiveInformation }
                : new[] { InquiryStrategy.Fixed, InquiryStrategy.Frequency, InquiryStrategy.Reflective };
            for (int seed = first; seed < first + count; seed++)
                foreach (var strategy in strategies)
                {
                    Add(seed, strategy, false, "masked");
                    Add(seed, strategy, true, "masked");
                    if (information || strategy != InquiryStrategy.Reflective) continue;
                    foreach (string condition in new[] { "relevant", "unrelated", "misleading" })
                        Add(seed, strategy, true, condition);
                }
            Write("sessions", sessions, "effects", "attempts", "effort", "duration", "comparisons",
                "composed_rules_used", "help", "brier", "assessor_brier");
            Write("timeline", timeline, "source", "submitted", "completed", "comparison", "cue", "action", "effect",
                "forecast", "pooled", "conditional", "rule", "selected_strategy", "reason", "support", "counterexample", "alternatives");
            Write("history", history, "tick", "record", "source", "statement", "evidence", "uncertainty");
            Console.WriteLine($"{command} exported {sessions.Count} sessions, {timeline.Count} interventions and {history.Count} journal entries.");
            return 0;

            void Write(string name, List<IList<string>> rows, params string[] columns) =>
                CsvTable.Write(Path.Combine(args[1], (information ? "information_" : "phase4_") + name + ".csv"),
                    new[] { "seed", "strategy", "checkpoint", "recall" }.Concat(columns).ToArray(), rows);

            void Add(int seed, InquiryStrategy strategy, bool older, string access)
            {
                var result = RecursiveInquiryStudy.Run(seed, strategy, older, access);
                var applied = result.Timeline.Where(entry => entry.Effect.HasValue).ToArray();
                sessions.Add(Row(N(result.Effects), N(applied.Length), F(applied.Sum(e => e.Decision.Option.Effort)),
                    N(result.Elapsed), N(result.Comparisons), N(applied.Where(e => IsComposed(e.Decision.Rule))
                        .Select(e => (e.Decision.Option.Action, e.Decision.Rule, e.Decision.Option.Evidence & e.Decision.Rule)).Distinct().Count()),
                    N(result.Timeline.Count - applied.Length), F(Brier(applied)), F(Brier(result.Assessor))));
                AddEvents("learner", result.Timeline);
                AddEvents("assessor", result.Assessor);
                foreach (var record in result.Journal.Beliefs.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
                    foreach (var entry in record.Appendices)
                        history.Add(Row(N(entry.Timestamp), record.Id, record.Source, entry.NewStatement,
                            entry.Evidence, F(1f - entry.NewConfidence)));

                void AddEvents(string origin, List<RecursiveInquiryStudy.Event> events)
                {
                    foreach (var entry in events)
                    {
                        var trial = entry.Decision;
                        timeline.Add(Row(origin, N(entry.Start), N(entry.Finish), N(entry.Pair), N(trial.Option.Evidence),
                            trial.SeekHelp ? "" : N(trial.Option.Action),
                            entry.Effect.HasValue ? (entry.Effect.Value ? "1" : "0") : "",
                            F(trial.Forecast), F(trial.Pooled), F(trial.Conditional), N(trial.Rule), trial.Strategy,
                            trial.Reason, trial.Supporting, trial.Contradicting, trial.Alternatives));
                    }
                }

                string[] Row(params string[] columns) => new[] { N(seed), strategy.ToString(), older ? "older" : "younger", access }
                    .Concat(columns).Select(CsvTable.Escape).ToArray();
            }
        }

        static bool IsComposed(int mask) => (mask & (mask - 1)) != 0;
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string F(float value) => CsvTable.Format(value);
        static float Brier(IEnumerable<RecursiveInquiryStudy.Event> events) => events.Select(entry =>
        {
            float error = entry.Decision.Forecast - (entry.Effect == true ? 1f : 0f);
            return error * error;
        }).DefaultIfEmpty().Average();
    }
}
