using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Experiment;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class GidbPhaseTwoCommand
    {
        public static int Run(string[] args)
        {
            if (args.Length != 2 || args[0] != "--gidb-phase2" || string.IsNullOrWhiteSpace(args[1]))
            {
                Console.Error.WriteLine("Usage: --gidb-phase2 <output-directory>");
                return 2;
            }

            var episodes = new List<IList<string>>();
            var decisions = new List<IList<string>>();
            var library = new List<IList<string>>();
            for (int seed = RelationalInquiryStudy.FirstSeed; seed < RelationalInquiryStudy.FirstSeed + RelationalInquiryStudy.SeedCount; seed++)
            {
                for (int mask = 0; mask <= (int)InquiryChannels.All; mask++)
                    Add(seed, mask.ToString(), RelationalInquiryStudy.Run(seed, (InquiryChannels)mask));
                Add(seed, "restoration", RelationalInquiryStudy.Run(seed, InquiryChannels.All, restoration: true));
            }

            CsvTable.Write(Path.Combine(args[1], "phase2_episodes.csv"), new[]
            {
                "seed", "channels", "episode", "feasible_evaluator", "success", "attempts", "distinct_actions",
                "chosen_rollouts", "help_requests", "brier"
            }, episodes);
            CsvTable.Write(Path.Combine(args[1], "phase2_decisions.csv"), new[]
            {
                "seed", "channels", "episode", "attempt", "tick", "observation_before", "candidates", "action", "retrieved",
                "generation", "forecast", "observation_after", "effect", "outcome_record", "requested_help"
            }, decisions);
            CsvTable.Write(Path.Combine(args[1], "phase2_library.csv"), new[]
            {
                "seed", "channels", "history", "record", "source", "tick", "previous", "statement", "evidence"
            }, library);
            GidbObservatory.Write(Path.Combine(args[1], "phase2_observatory.html"), episodes, decisions, library);
            Console.WriteLine($"Phase II reproduced {episodes.Count} episodes and {decisions.Count} decisions.");
            return 0;

            void Add(int seed, string condition, RelationalInquiryStudy.Trial result)
            {
                foreach (var episode in result.Episodes)
                    episodes.Add(new[]
                    {
                        seed.ToString(), condition, episode.Name, Flag(episode.Feasible), Flag(episode.Success),
                        episode.Attempts.ToString(), episode.DistinctActions.ToString(), episode.Hypotheses.ToString(),
                        episode.HelpRequests.ToString(), CsvTable.Format(episode.Brier)
                    });
                foreach (var decision in result.Decisions)
                    decisions.Add(new[]
                    {
                        seed.ToString(), condition, decision.Episode, decision.Attempt.ToString(), decision.Tick.ToString(),
                        decision.Before.ToString(), decision.Candidates, decision.Selected, decision.Retrieved,
                        decision.Generated, decision.Help ? "" : CsvTable.Format(decision.Prediction), decision.Help ? "" : decision.After.ToString(),
                        decision.Help ? "" : Flag(decision.Effect), decision.OutcomeId, Flag(decision.Help)
                    });
                foreach (var history in result.Histories.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    foreach (var record in history.Value.Beliefs.Values.OrderBy(item => item.Id, StringComparer.Ordinal))
                        foreach (var entry in record.Appendices)
                            library.Add(new[]
                            {
                                seed.ToString(), condition, history.Key, record.Id, record.Source, entry.Timestamp.ToString(),
                                entry.OldStatement, entry.NewStatement, entry.Evidence
                            });
            }
        }

        static string Flag(bool value) => value ? "1" : "0";
    }
}
