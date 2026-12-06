using System.Linq;
using DreamMachine.Experiment;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ConceptFormationTests
    {
        [Test]
        public void TheLearnerWaitsForCompletionBeforeSelectingAnotherIntervention()
        {
            var run = ConceptFormationStudy.Run(201, ConceptPolicy.Acquired, true, InquiryChannels.All, false);
            var actions = run.Timeline.Where(d => d.Session == "apparatus-0" && d.Effect.HasValue).ToArray();
            Assert.That(actions.Length, Is.GreaterThan(1));
            Assert.That(actions.All(d => d.CompletedAt - d.SubmittedAt >= 2), Is.True);
            Assert.That(actions.Skip(1).Select(d => d.SubmittedAt),
                Is.EqualTo(actions.Take(actions.Length - 1).Select(d => d.CompletedAt)));
        }

        [Test]
        public void EvaluatorOutcomesStayPairedWhenAnObservedChannelIsMasked()
        {
            var full = ConceptFormationStudy.Run(201, ConceptPolicy.Acquired, false, InquiryChannels.All, true);
            var masked = ConceptFormationStudy.Run(201, ConceptPolicy.Acquired, false, InquiryChannels.All, true, false);
            Assert.That(full.HeldOut.Count, Is.EqualTo(36));
            Assert.That(masked.HeldOut.Select(d => (d.Action, d.Effect, d.CompletedAt)),
                Is.EqualTo(full.HeldOut.Select(d => (d.Action, d.Effect, d.CompletedAt))));
            Assert.That(masked.HeldOut.All(d => d.Signals.StartsWith(int.MinValue.ToString() + "/")), Is.True);
            var matched = full.HeldOut.GroupBy(d => d.SubmittedAt);
            Assert.That(matched.All(block => block.Select(d => d.Signals).Distinct().Count() == 1), Is.True);
            Assert.That(full.HeldOut.Any(d => d.Action != 2 && d.Effect == true), Is.True);
            Assert.That(full.HeldOut.All(d => d.Action != 2 || d.Effect == false), Is.True);
            Assert.That(full.HeldOut.All(d => d.Evidence == null), Is.True);
            Assert.That(full.Histories["acquisition"].Beliefs.Values
                .Count(d => d.Source == "phase3:firsthand"), Is.EqualTo(full.Sessions[0].Attempts));
        }

        [Test]
        public void RetrievedRulesAndFrozenForecastsRemainSeparateAcrossCheckpoints()
        {
            var learned = ConceptFormationStudy.Run(201, ConceptPolicy.Acquired, true, InquiryChannels.All, false);
            var journal = learned.Histories["acquisition"];
            Assert.That(journal.Beliefs.Values.Any(d => d.Source == "phase3:acquired-hypothesis"), Is.True);
            Assert.That(journal.Beliefs.Values.Any(d => d.Source == "phase3:consolidated-strategy"), Is.True);
            Assert.That(learned.Timeline.Where(d => d.Effect.HasValue).All(d =>
                d.CompletedAt > d.SubmittedAt && journal.Beliefs.ContainsKey(d.Evidence)), Is.True);
            var frozen = ConceptFormationStudy.Run(201, ConceptPolicy.Frozen, true, InquiryChannels.All, false);
            Assert.That(frozen.Timeline.All(d => d.Forecast == .5f), Is.True);
            Assert.That(frozen.Histories["acquisition"].Beliefs.Values.All(d => d.Source == "phase3:firsthand"), Is.True);
        }

        [Test]
        public void RestorationArmsRetainTheSameOriginalAppendices()
        {
            var study = ConceptFormationStudy.RunRestoration(201, false);
            var original = study.Histories["before-restriction"];
            foreach (string arm in new[] { "masked", "relevant", "unrelated" })
                foreach (var record in original.Beliefs.Values)
                {
                    var fork = study.Histories[arm].Beliefs[record.Id];
                    Assert.That(fork.Appendices.Take(record.Appendices.Count).Select(a => (a.Timestamp, a.Evidence)),
                        Is.EqualTo(record.Appendices.Select(a => (a.Timestamp, a.Evidence))));
                }
            Assert.That(study.Timeline.Any(d => d.Arm == "relevant" && d.Sources.Contains("phase3:route-incidental:")), Is.True);
            Assert.That(study.Timeline.Any(d => d.Arm == "unrelated" && d.Sources.Contains("phase3:apparatus-5:")), Is.True);
        }
    }
}
