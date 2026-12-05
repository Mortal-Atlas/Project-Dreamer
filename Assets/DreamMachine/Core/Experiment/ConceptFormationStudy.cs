using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Libraries;

namespace DreamMachine.Experiment
{
    public static class ConceptFormationStudy
    {
        public const int FirstSeed = 201, SeedCount = 12, Budget = 16, TargetEffects = 3;

        public sealed class Session
        {
            public string Name, Arm;
            public int Attempts, Effects, Elapsed, HelpRequests;
            public float Cost, Brier;
        }

        public sealed class Decision
        {
            public string Session, Arm, Signals, Concept, Sources, Alternatives, Evidence;
            public int SubmittedAt, CompletedAt, Action;
            public float Forecast, Cost;
            public bool? Effect;
        }

        public sealed class Result
        {
            public readonly List<Session> Sessions = new List<Session>();
            public readonly List<Decision> Timeline = new List<Decision>();
            public readonly List<Decision> HeldOut = new List<Decision>();
            public readonly Dictionary<string, LibraryThree> Histories = new Dictionary<string, LibraryThree>();
        }

        public static Result Run(int seed, ConceptPolicy policy, bool older, InquiryChannels channels,
            bool predictiveIndicator, bool observeIndicator = true)
        {
            var result = new Result();
            var before = Create(seed, policy, channels, older, result, "acquisition");
            var learner = new ConceptLearner(seed, policy, channels, LibraryThree.FromJson(before.Journal.ToJson()))
                { Tick = before.Tick };
            result.Histories["acquisition"] = learner.Journal;
            learner.RestoreStrategy();
            string domain = predictiveIndicator ? "route-predictive" : "route-incidental";
            learner.Begin(domain);
            RunSession(learner, new ConceptRoute(seed, predictiveIndicator), domain, "acquisition", result, observeIndicator);
            Probe(learner, seed, predictiveIndicator, domain, result, observeIndicator: observeIndicator);
            return result;
        }

        public static Result RunRestoration(int seed, bool predictiveIndicator)
        {
            var result = new Result();
            const InquiryChannels access = InquiryChannels.Knowledge | InquiryChannels.Generation |
                InquiryChannels.Communication | InquiryChannels.Autobiography;
            var original = Create(seed, ConceptPolicy.Acquired, InquiryChannels.All, true, result, "before-restriction");
            string domain = predictiveIndicator ? "route-predictive" : "route-incidental";
            original.Begin(domain);
            RunSession(original, new ConceptRoute(seed, predictiveIndicator, 1), domain, "before-restriction", result);
            int recallLimit = Math.Min(result.Sessions.Last().Attempts, result.Sessions.Single(s => s.Name == "apparatus-5").Attempts);
            string checkpoint = original.Journal.ToJson();
            foreach (string arm in new[] { "masked", "relevant", "unrelated" })
            {
                var journal = LibraryThree.FromJson(checkpoint);
                var learner = new ConceptLearner(seed, ConceptPolicy.Acquired, access, journal) { Tick = original.Tick };
                result.Histories.Add(arm, journal);
                learner.Begin(domain, arm == "relevant" ? domain : arm == "unrelated" ? "apparatus-5" : null, recallLimit);
                RunSession(learner, new ConceptRoute(seed, predictiveIndicator), domain, arm, result);
                Probe(learner, seed, predictiveIndicator, domain, result, arm);
            }
            return result;
        }

        static ConceptLearner Create(int seed, ConceptPolicy policy, InquiryChannels channels, bool older, Result result, string arm)
        {
            var learner = new ConceptLearner(seed, policy, channels, new LibraryThree());
            result.Histories.Add(arm, learner.Journal);
            if (!older) return learner;
            for (int session = 0; session < 6; session++)
            {
                string domain = $"apparatus-{session}";
                learner.Begin(domain);
                RunSession(learner, new ConceptApparatus(seed, session), domain, arm, result);
                learner.Consolidate();
            }
            return learner;
        }

        static void RunSession(ConceptLearner learner, ConceptTrial world, string name, string arm, Result result,
            bool observeFirstChannel = true)
        {
            var session = new Session { Name = name, Arm = arm };
            int start = learner.Tick;
            for (int i = 0; i < Budget && session.Effects < TargetEffects; i++)
            {
                var observation = world.Observe();
                if (!observeFirstChannel) observation = observation.WithFirstChannelMasked();
                var choice = learner.Choose(observation, i);
                var act = new Decision
                {
                    Session = name, Arm = arm, SubmittedAt = learner.Tick, Action = choice.Action,
                    Signals = string.Join("/", observation.Signals), Concept = choice.Concept,
                    Forecast = choice.Forecast, Sources = choice.Sources, Alternatives = choice.Alternatives
                };
                result.Timeline.Add(act);
                if (choice.Action < 0)
                {
                    act.CompletedAt = act.SubmittedAt;
                    session.HelpRequests++;
                    break;
                }

                var completion = Execute(world, choice.Action);
                act.CompletedAt = act.SubmittedAt + completion.Delay;
                act.Effect = completion.Effect;
                act.Cost = observation.Costs[choice.Action];
                act.Evidence = learner.Remember(observation, choice.Action, completion.Effect,
                    completion.Delay, choice.Forecast, choice.Concept, choice.Sources);
                float error = choice.Forecast - (completion.Effect ? 1f : 0f);
                session.Brier += error * error;
                session.Attempts++;
                session.Cost += act.Cost;
                if (completion.Effect) session.Effects++;
            }
            if (session.Attempts > 0) session.Brier /= session.Attempts;
            session.Elapsed = learner.Tick - start;
            result.Sessions.Add(session);
        }

        static void Probe(ConceptLearner learner, int seed, bool predictiveIndicator, string domain,
            Result result, string arm = "acquisition", bool observeIndicator = true)
        {
            // Matched interventions are performed by the evaluator after acquisition.
            // They never enter the learner's journal or change its predictions.
            for (int block = 5; block < 17; block++)
            {
                for (int action = 0; action < 3; action++)
                {
                    var world = new ConceptRoute(seed, predictiveIndicator, block);
                    var observation = world.Observe();
                    if (!observeIndicator) observation = observation.WithFirstChannelMasked();
                    var forecast = learner.Forecast(observation, action);
                    var completed = Execute(world, action);
                    result.HeldOut.Add(new Decision
                    {
                        Session = domain, Arm = arm, Signals = string.Join("/", observation.Signals), Action = action,
                        SubmittedAt = block, CompletedAt = block + completed.Delay, Effect = completed.Effect,
                        Forecast = forecast.Probability, Concept = forecast.Concept, Sources = forecast.Sources,
                        Cost = observation.Costs[action]
                    });
                }
            }
        }

        static (bool Effect, int Delay) Execute(ConceptTrial world, int action)
        {
            world.Submit(action);
            int delay = 0;
            bool? completion;
            do
            {
                completion = world.Step();
                delay++;
            } while (!completion.HasValue);
            return (completion.Value, delay);
        }
    }
}
