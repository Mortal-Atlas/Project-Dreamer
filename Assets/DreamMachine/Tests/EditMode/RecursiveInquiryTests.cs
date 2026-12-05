using System.Linq;
using DreamMachine.Experiment;
using DreamMachine.Libraries;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class RecursiveInquiryTests
    {
        [Test]
        public void ConjunctionWinsAgainstSingletonsAndKeepsItsCounterexample()
        {
            var journal = new LibraryThree();
            for (int tick = 0; tick < 24; tick++)
            {
                int cues = tick % 4;
                var prediction = Plan(journal, "compound", cues);
                ReflectiveInquiry.Complete(journal, "compound", prediction, cues == 3, tick, "observed fixture outcome");
            }
            var learned = Plan(journal, "compound", 3);
            Assert.AreEqual(3, learned.Rule);
            Assert.Greater(learned.Forecast, learned.Pooled);
            ReflectiveInquiry.Complete(journal, "compound", learned, false, 25, "tested exception");
            Assert.That(journal.Beliefs.Values.Any(r => r.Source == "phase4:acquired-composition" &&
                r.Appendices.Any(entry => entry.NewStatement == "counterexample")), Is.True);
            var masked = ReflectiveInquiry.Plan(journal, "compound", new[] { new InquiryOption(0, 3, .1f) },
                InquiryStrategy.Reflective, ReflectiveAccess.All & ~ReflectiveAccess.Generation, 0);
            Assert.AreEqual(0, masked.Rule);
        }

        [Test]
        public void ContraryLocalEvidenceRevisesRecallWithoutChangingArchivedEpisodes()
        {
            var journal = new LibraryThree();
            for (int tick = 1; tick <= 5; tick++)
                ReflectiveInquiry.Complete(journal, "archive", Plan(journal, "archive", 3), true, tick, "earlier mechanism");
            var prior = Plan(journal, "current", 3, "archive");
            Assert.Greater(prior.Forecast, .65f);
            for (int tick = 6; tick <= 9; tick++)
                ReflectiveInquiry.Complete(journal, "current", Plan(journal, "current", 3, "archive"), false, tick, "changed mechanism");
            var revised = Plan(journal, "current", 3, "archive");
            Assert.Less(revised.Forecast, .35f);
            StringAssert.Contains("contradict", revised.Reason);
            Assert.That(journal.GetOrNull("phase4:effects:archive").Appendices.All(a => a.NewStatement == "effect"), Is.True);
        }

        [Test]
        public void LearnerSelectedComparisonsMatchCueAndWaitForCompletion()
        {
            var result = RecursiveInquiryStudy.Run(301, InquiryStrategy.Reflective, true, "masked");
            var pairs = result.Timeline.Where(e => e.Pair > 0).GroupBy(e => e.Pair).ToArray();
            Assert.That(pairs.Length, Is.GreaterThan(0));
            foreach (var pair in pairs)
            {
                var events = pair.ToArray();
                Assert.That(events.Length, Is.EqualTo(2));
                Assert.AreEqual(events[0].Decision.Option.Evidence, events[1].Decision.Option.Evidence);
                Assert.AreNotEqual(events[0].Decision.Option.Action, events[1].Decision.Option.Action);
                Assert.GreaterOrEqual(events[1].Start, events[0].Finish);
            }
            Assert.That(pairs[0].Any(e => e.Decision.Option.Action == 2), Is.True);
            Assert.That(result.Timeline.Count, Is.LessThanOrEqualTo(RecursiveInquiryStudy.Attempts));
            Assert.That(result.Elapsed, Is.LessThanOrEqualTo(RecursiveInquiryStudy.TimeBudget));
            Assert.That(result.Assessor.Count, Is.EqualTo(24));
            int recorded = result.Journal.GetOrNull("phase4:effects:gate").Appendices.Count;
            Assert.AreEqual(result.Timeline.Count(e => e.Effect.HasValue), recorded);
        }

        static InquiryDecision Plan(LibraryThree journal, string scope, int cues, string recall = null) =>
            ReflectiveInquiry.Plan(journal, scope, new[] { new InquiryOption(0, cues, .1f) },
                InquiryStrategy.Reflective, ReflectiveAccess.All, 0, recall);
    }
}
