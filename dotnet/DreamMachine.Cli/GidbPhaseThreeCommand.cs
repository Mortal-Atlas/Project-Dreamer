using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Experiment;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class GidbPhaseThreeCommand
    {
        public static int Run(string[] args)
        {
            if (args.Length != 2 || args[0] != "--gidb-phase3" || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine("Usage: --gidb-phase3 <output-directory>");
                return 2;
            }
            var sessions = new List<IList<string>>();
            var timeline = new List<IList<string>>();
            var heldOut = new List<IList<string>>();
            var history = new List<IList<string>>();
            for (int seed = ConceptFormationStudy.FirstSeed; seed < ConceptFormationStudy.FirstSeed + ConceptFormationStudy.SeedCount; seed++)
                foreach (bool indicator in new[] { false, true })
                {
                    for (int mask = 0; mask <= (int)InquiryChannels.All; mask++)
                        Add(seed, "Acquired", true, mask, indicator,
                            ConceptFormationStudy.Run(seed, ConceptPolicy.Acquired, true, (InquiryChannels)mask, indicator));
                    Add(seed, "Acquired", false, 31, indicator,
                        ConceptFormationStudy.Run(seed, ConceptPolicy.Acquired, false, InquiryChannels.All, indicator));
                    foreach (bool older in new[] { false, true })
                        Add(seed, "AcquiredWithoutIndicator", older, 31, indicator,
                            ConceptFormationStudy.Run(seed, ConceptPolicy.Acquired, older, InquiryChannels.All,
                                indicator, observeIndicator: false));
                    foreach (var policy in new[] { ConceptPolicy.Frozen, ConceptPolicy.ActionFrequency, ConceptPolicy.Authored })
                        foreach (bool older in new[] { false, true })
                            Add(seed, policy.ToString(), older, 31, indicator,
                                ConceptFormationStudy.Run(seed, policy, older, InquiryChannels.All, indicator));
                    Add(seed, "Restoration", true, 31, indicator, ConceptFormationStudy.RunRestoration(seed, indicator));
                }

            string[] envelope = { "seed", "policy", "checkpoint", "channel_mask", "indicator", "arm" };
            Write("sessions", new[] { "session", "attempts", "effects", "elapsed_ticks", "help_requests", "cost", "brier" }, sessions);
            string[] decisionHeader = { "session", "submitted", "completed", "signals", "action", "forecast", "effect",
                "cost", "concept", "sources", "alternatives", "evidence" };
            Write("timeline", decisionHeader, timeline);
            Write("heldout", decisionHeader, heldOut);
            Write("history", new[] { "tick", "record", "source", "previous", "statement", "evidence", "confidence" }, history);
            ConceptObservatory.Write(args[1], sessions, timeline, heldOut, history);
            Console.WriteLine($"Phase III exported {sessions.Count} sessions, {timeline.Count} decisions, and {heldOut.Count} held-out interventions.");
            return 0;

            void Write(string table, string[] columns, List<IList<string>> rows) =>
                CsvTable.Write(Path.Combine(args[1], $"phase3_{table}.csv"), envelope.Concat(columns).ToArray(),
                    rows.Select(row => (IList<string>)row.Select(CsvTable.Escape).ToArray()).ToList());

            void Add(int seed, string policy, bool older, int mask, bool indicator, ConceptFormationStudy.Result result)
            {
                string[] individual = { seed.ToString(), policy, older ? "older" : "younger",
                    mask.ToString(), indicator ? "predictive" : "incidental" };
                foreach (var session in result.Sessions)
                    sessions.Add(Row(session.Arm, session.Name, N(session.Attempts), N(session.Effects), N(session.Elapsed),
                        N(session.HelpRequests), F(session.Cost), F(session.Brier)));
                AddDecisions(result.Timeline, timeline);
                AddDecisions(result.HeldOut, heldOut);
                foreach (var arm in result.Histories)
                    foreach (var entry in arm.Value.Beliefs.Values.SelectMany(record => record.Appendices.Select(a => (Record: record, Appendix: a)))
                        .OrderBy(entry => entry.Appendix.Timestamp).ThenBy(entry => entry.Record.Id, StringComparer.Ordinal))
                        history.Add(Row(arm.Key, N(entry.Appendix.Timestamp), entry.Record.Id, entry.Record.Source,
                            entry.Appendix.OldStatement, entry.Appendix.NewStatement, entry.Appendix.Evidence, F(entry.Appendix.NewConfidence)));

                void AddDecisions(List<ConceptFormationStudy.Decision> rows, List<IList<string>> output)
                {
                    foreach (var decision in rows)
                        output.Add(Row(decision.Arm, decision.Session, N(decision.SubmittedAt), N(decision.CompletedAt),
                            decision.Signals, N(decision.Action), F(decision.Forecast),
                            decision.Effect.HasValue ? (decision.Effect.Value ? "1" : "0") : "", F(decision.Cost),
                            decision.Concept, decision.Sources, decision.Alternatives, decision.Evidence));
                }

                string[] Row(params string[] values) => individual.Concat(values).ToArray();
            }
        }

        static string N(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static string F(float value) => CsvTable.Format(value);
    }
}
