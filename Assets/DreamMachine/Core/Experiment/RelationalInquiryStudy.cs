using System;
using System.Collections.Generic;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Experiment
{
    public static class RelationalInquiryStudy
    {
        public const int FirstSeed = 101, SeedCount = 12, DecisionBudget = 14;
        const string EvidenceSource = "phase2-firsthand-transition";
        const string OvernightSource = "phase2-overnight-generalization";
        const string KnowledgeId = "library-I:guide:establish-a-reference";
        static readonly Affordance[] Actions = (Affordance[])Enum.GetValues(typeof(Affordance));

        public sealed class Decision
        {
            public string Episode, Candidates, Selected, Retrieved, Generated, OutcomeId;
            public int Attempt, Tick, Before, After;
            public float Prediction;
            public bool Effect, Help;
        }

        public sealed class Episode
        {
            public string Name;
            public bool Feasible, Success;
            public int Attempts, DistinctActions, Hypotheses, HelpRequests;
            public float Brier;
        }

        public sealed class Trial
        {
            public readonly List<Episode> Episodes = new List<Episode>();
            public readonly List<Decision> Decisions = new List<Decision>();
            public readonly Dictionary<string, LibraryThree> Histories = new Dictionary<string, LibraryThree>();
        }

        public static Trial Run(int seed, InquiryChannels channels, bool restoration = false)
        {
            var result = new Trial();
            var trained = new Learner(seed, channels, new LibraryThree());
            var fresh = new Learner(seed, channels, new LibraryThree());
            result.Histories.Add("trained", trained.History);
            result.Histories.Add("fresh", fresh.History);
            RunEpisode(trained, new RelayMechanism(seed, false), "relay-1", true, result);
            RunEpisode(trained, new RelayMechanism(seed, false), "relay-2", true, result);
            trained.Consolidate();
            if (restoration)
            {
                // Independent exposure supplies real comparison records at the same cutoff.
                var auxiliary = new Learner(seed, 0, trained.History, trained.Tick) { WriteContext = "unrelated" };
                RunEpisode(auxiliary, new CrossingRoute(seed, true), "restoration-control-material", false, result);
                trained.Tick = auxiliary.Tick;
                // Reversibly restrict access on matched copies. Histories are never deleted or rewritten.
                foreach (string name in new[] { "restore-masked", "restore-relevant", "restore-unrelated" })
                {
                    var clone = LibraryThree.FromData(MiniJson.AsObject(MiniJson.Parse(MiniJson.Stringify(trained.History.ToData()))));
                    var learner = new Learner(seed, InquiryChannels.Generation | InquiryChannels.Communication, clone, trained.Tick);
                    if (name != "restore-masked")
                    {
                        learner.Channels |= InquiryChannels.Autobiography;
                        if (name == "restore-unrelated") learner.RecallContext = "unrelated";
                    }
                    result.Histories.Add(name, clone);
                    RunEpisode(learner, new CrossingRoute(seed, false), name, true, result);
                }
                return result;
            }

            RunEpisode(fresh, new CrossingRoute(seed, false), "spatial-fresh", true, result);
            RunEpisode(trained, new CrossingRoute(seed, false), "spatial-experienced", true, result);
            RunEpisode(trained, new CrossingRoute(seed, false), "spatial-repeat", true, result);
            RunEpisode(trained, new RelayMechanism(seed, true), "changed-tool", true, result);
            RunEpisode(trained, new CrossingRoute(seed, true), "infeasible", false, result);
            return result;
        }

        static void RunEpisode(Learner learner, IRelationalWorld world, string name, bool feasible, Trial trial)
        {
            var episode = new Episode { Name = name, Feasible = feasible };
            var chosen = new HashSet<Affordance>();
            for (int i = 0; i < DecisionBudget; i++)
            {
                var before = world.Observe();
                var choice = learner.Choose(before, i);
                var action = choice.Action;
                if (choice.Help)
                {
                    episode.HelpRequests++;
                    trial.Decisions.Add(new Decision { Episode = name, Attempt = i + 1, Tick = learner.Tick, Before = (int)before, After = (int)before,
                        Selected = "request observation", Retrieved = choice.Source, Candidates = choice.Candidates, Help = true });
                    break;
                }
                chosen.Add(action);
                if (choice.Generated) episode.Hypotheses++;
                bool effect = world.Act(action);
                var after = world.Observe();
                string outcome = learner.Remember(before, action, after, effect, choice.Probability);
                trial.Decisions.Add(new Decision
                {
                    Episode = name, Attempt = i + 1, Tick = learner.Tick, Before = (int)before, After = (int)after,
                    Selected = action.ToString(), Retrieved = choice.Source, Candidates = choice.Candidates,
                    Generated = choice.Generated ? "bounded transition rollout" : "", OutcomeId = outcome,
                    Prediction = choice.Probability, Effect = effect
                });
                episode.Attempts++;
                float error = choice.Probability - (effect ? 1f : 0f);
                episode.Brier += error * error;
                if (effect) { episode.Success = true; break; }
            }
            if (episode.Attempts != 0) episode.Brier /= episode.Attempts;
            episode.DistinctActions = chosen.Count;
            trial.Episodes.Add(episode);
        }

        readonly struct Candidate
        {
            internal readonly Affordance Action;
            internal readonly float Probability, Score;
            internal readonly int Samples;
            internal readonly bool Generated;
            internal readonly string Source;
            internal Candidate(Affordance action, float probability, float score, int samples, string source, bool generated)
            { Action = action; Probability = probability; Score = score; Samples = samples; Source = source; Generated = generated; }
        }

        sealed class Learner
        {
            readonly int _seed;
            internal InquiryChannels Channels;
            internal readonly LibraryThree History;
            internal int Tick;
            internal string RecallContext = "relations", WriteContext = "relations";

            internal Learner(int seed, InquiryChannels channels, LibraryThree history, int tick = 0)
            { _seed = seed; Channels = channels; History = history; Tick = tick; }

            bool Has(InquiryChannels channel) => (Channels & channel) == channel;
            static Relations Context(Relations state) => state & ~Relations.Warning;
            static string Key(string context, Relations state, Affordance action) => $"phase2:{context}:{(int)Context(state)}:{action}";
            static string SummaryKey(Affordance action) => $"phase2:overnight:{action}";

            internal (Affordance Action, float Probability, string Source, string Candidates, bool Generated, bool Help)
                Choose(Relations state, int attempt)
            {
                bool generate = Has(InquiryChannels.Generation);
                bool share = Has(InquiryChannels.Generation | InquiryChannels.Communication);
                int start = (int)((uint)(_seed + attempt) % Actions.Length);
                Candidate best = default;
                bool explored = true;
                var alternatives = new string[Actions.Length];
                for (int i = 0; i < Actions.Length; i++)
                {
                    var action = Actions[(start + i) % Actions.Length];
                    var candidate = Estimate(state, action, share, generate);
                    alternatives[i] = FormattableString.Invariant($"{action}:{candidate.Probability:F3}/{candidate.Score:F3}@{candidate.Source}");
                    if (candidate.Samples < 2) explored = false;
                    if (i == 0 || candidate.Score > best.Score) best = candidate;
                }
                bool stuck = attempt >= 10 && explored && best.Probability < .40f;
                return (best.Action, best.Probability, best.Source, string.Join(" | ", alternatives), best.Generated, stuck);
            }

            Candidate Estimate(Relations state, Affordance action, bool share, bool generate, int depth = 0)
            {
                bool recall = Has(InquiryChannels.Autobiography) && RecallContext == "relations";
                var row = Has(InquiryChannels.Autobiography) ? History.GetOrNull(Key(RecallContext, state, action)) : null;
                int count = 0, effects = 0, progress = 0;
                Relations next = Context(state);
                var frequencies = new int[16];
                if (row?.Source == EvidenceSource && recall)
                {
                    for (int i = Math.Max(0, row.Appendices.Count - 8); i < row.Appendices.Count; i++)
                    {
                        string observed = row.Appendices[i].NewStatement;
                        int bits = observed[0] - 'A';
                        if (bits < 0 || bits >= frequencies.Length) continue;
                        if (++frequencies[bits] > frequencies[(int)next]) next = (Relations)bits;
                        count++;
                        if (observed[1] == '+') effects++;
                        if ((bits & (int)(Relations.Reference | Relations.Progress)) > ((int)state & 3)) progress++;
                    }
                }
                bool knowledge = Has(InquiryChannels.Knowledge) &&
                    (share || row == null) && !state.HasFlag(Relations.Reference) && action == Affordance.Reference;
                float probability = (1f + effects) / (2f + count);
                float score = probability + .38f / (1f + count) + .20f * progress / (1f + count);
                string source = row == null ? "" : recall ? row.Id : "unrelated omitted " + row.Id;
                if (knowledge) { score += .20f; source += " " + KnowledgeId; }
                if (Has(InquiryChannels.Consolidation) && (share || row == null) && recall)
                {
                    var summary = History.GetOrNull(SummaryKey(action));
                    if (summary?.Source == OvernightSource)
                    {
                        score += .11f * summary.Confidence;
                        source += " " + summary.Id;
                    }
                }
                bool generated = generate && share && depth == 0 && count > 0 && next != Context(state) && effects == 0;
                if (generated)
                    score += .35f * LibraryTwo.BestFollowUp(Actions, alternative => Estimate(next, alternative, true, false, 1).Probability);
                return new Candidate(action, probability, score, count, source.Trim(), generated);
            }

            internal string Remember(Relations before, Affordance action, Relations after, bool effect, float probability)
            {
                Tick++;
                string key = Key(WriteContext, before, action);
                string outcome = $"{(char)('A' + (int)Context(after))}{(effect ? '+' : '-')}";
                History.AppendExperience(key, outcome,
                    FormattableString.Invariant($"state={(int)before}; action={action}; next={(int)after}; forecast={probability:F3}; error={(effect ? 1f : 0f) - probability:F3}"),
                    1f, Tick, EvidenceSource);
                return key;
            }

            internal void Consolidate()
            {
                if (!Has(InquiryChannels.Consolidation | InquiryChannels.Autobiography)) return;
                foreach (var action in Actions)
                {
                    // Generalize from resolving the same relational move under two observable states.
                    var anchor = History.GetOrNull(Key("relations", Relations.None, action));
                    var grounded = History.GetOrNull(Key("relations", Relations.Reference, action));
                    int count = (anchor?.Appendices.Count ?? 0) + (grounded?.Appendices.Count ?? 0);
                    if (count == 0) continue;
                    History.AppendExperience(SummaryKey(action), $"Review of {action}",
                        $"Sources {anchor?.Id} {grounded?.Id}.", count / (count + 2f), ++Tick, OvernightSource);
                }
            }
        }
    }
}
