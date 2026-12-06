using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Experiment
{
    public static class RecursiveInquiryStudy
    {
        public const int FirstSeed = 301, SeedCount = 12, Attempts = 18, TimeBudget = 56, Completion = 4;

        public sealed class Event
        {
            public int Start, Finish, Pair;
            public bool? Effect;
            public InquiryDecision Decision;
        }

        public sealed class Session
        {
            public string Name;
            public readonly List<Event> Timeline = new List<Event>();
            public readonly List<Event> Assessor = new List<Event>();
            public LibraryThree Journal;
            public int Effects, Elapsed, Comparisons;
        }

        public static Session Run(int seed, InquiryStrategy strategy, bool older, string access)
        {
            var history = new LibraryThree();
            int tick = 0;
            string recall = null;
            if (older)
            {
                for (int day = 0; day < 3; day++)
                {
                    Execute(seed + day * 31, "apparatus", 0, strategy, history, ref tick, null);
                    Execute(seed + day * 31, "related", 1, strategy, history, ref tick, null);
                    Execute(seed + day * 31, "old-rule", 2, strategy, history, ref tick, null);
                }
                recall = access switch
                {
                    "relevant" => "related",
                    "unrelated" => "apparatus",
                    "misleading" => "old-rule",
                    "masked" => null,
                    _ => throw new ArgumentException("Unknown recall condition.", nameof(access))
                };
            }
            var restored = LibraryThree.FromJson(history.ToJson());
            string experience = older ? "apparatus" : null;
            var test = Execute(seed, "gate", 1, strategy, restored, ref tick, recall, experience);
            for (int frame = 28; frame < 36; frame++)
            {
                int evidence = Observe(seed, frame);
                foreach (var option in Offers(evidence))
                {
                    var forecast = ReflectiveInquiry.Plan(restored, "gate", new[] { option }, strategy,
                        ReflectiveAccess.All, 0, recall, recallLimit: 8, strategyExperience: experience);
                    var (effect, delay) = Effect(seed, frame, 1, option.Action, evidence);
                    test.Assessor.Add(new Event { Start = frame, Finish = frame + delay, Decision = forecast, Effect = effect });
                }
            }
            return test;
        }

        static Session Execute(int seed, string name, int rule, InquiryStrategy strategy, LibraryThree journal,
            ref int tick, string recall, string experience = null)
        {
            var session = new Session { Name = name, Journal = journal };
            int start = tick, misses = 0, frame = 0;
            while (session.Timeline.Count < Attempts && tick - start <= TimeBudget - 4 && session.Effects < Completion)
            {
                int evidence = Observe(seed, frame);
                var options = Offers(evidence);
                bool pairBudget = session.Timeline.Count <= Attempts - 2 && tick - start <= TimeBudget - 8 &&
                    session.Effects < Completion - 1;
                var plan = ReflectiveInquiry.Plan(journal, name, options, strategy, ReflectiveAccess.All,
                    seed + frame, recall, pairBudget ? 2 : -1, session.Comparisons, misses, recallLimit: 8,
                    strategyExperience: experience, expectedTicks: 3f, opportunityCost: .03f * (tick - start) / TimeBudget);
                if (plan.SeekHelp)
                {
                    ReflectiveInquiry.RecordDecision(journal, name, plan, tick, "learner requested further evidence");
                    session.Timeline.Add(new Event { Start = tick, Finish = tick, Decision = plan });
                    break;
                }
                InquiryDecision? control = null;
                int pair = 0;
                if (plan.Comparison >= 0)
                {
                    pair = ++session.Comparisons;
                    var alternative = options.Single(o => o.Action == plan.Comparison);
                    control = ReflectiveInquiry.Plan(journal, name, new[] { alternative }, strategy, ReflectiveAccess.All,
                        0, recall, recallLimit: 8, strategyExperience: experience);
                }
                bool counted = false;
                tick = Act(plan, pair, tick);
                if (control.HasValue) tick = Act(control.Value, pair, tick);
                frame++;

                int Act(InquiryDecision decision, int comparison, int submitted)
                {
                    string origin = comparison == 0 ? "learner-selected action" : $"learner matched comparison {comparison}";
                    ReflectiveInquiry.RecordDecision(journal, name, decision, submitted, origin);
                    var (effect, delay) = Effect(seed, frame, rule, decision.Option.Action, evidence);
                    int completed = submitted + delay;
                    ReflectiveInquiry.Complete(journal, name, decision, effect, completed, origin);
                    session.Timeline.Add(new Event { Start = submitted, Finish = completed, Pair = comparison, Decision = decision, Effect = effect });
                    if (effect && !counted && decision.Option.Action != 2)
                    {
                        session.Effects++;
                        counted = true;
                    }
                    misses = effect ? 0 : misses + 1;
                    return completed;
                }
            }
            session.Elapsed = tick - start;
            return session;
        }

        static InquiryOption[] Offers(int cues) =>
            new[] { new InquiryOption(0, cues, .08f), new InquiryOption(1, cues, .10f), new InquiryOption(2, cues, .13f) };

        static int Observe(int seed, int frame)
        {
            var random = new SeededRandom(seed * 599 + frame * 3011);
            int left = random.NextInt(3), right = random.NextInt(3);
            return (left == right ? 1 : 0) | (random.NextInt(2) == 0 ? 2 : 0) |
                (right == 2 ? 4 : 0) | (left == 0 ? 8 : 0) | (random.NextInt(3) == 0 ? 16 : 0);
        }

        static (bool Effect, int Delay) Effect(int seed, int frame, int setting, int action, int cues)
        {
            var disturbance = new SeededRandom(9821 * seed + 191 * frame);
            bool incident = disturbance.NextInt(8) == 0;
            bool first = (cues & 1) != 0, second = (cues & 2) != 0;
            bool when = setting == 0 ? (cues & 4) != 0 && (cues & 8) == 0 : first && second;
            int available = setting == 0 ? 1 : (cues & 4) != 0 ? 1 : 0;
            bool follows = action != 2 && (setting == 2 ? !when : when) && action == available;
            return (incident || follows, 2 + disturbance.NextInt(3));
        }
    }
}
