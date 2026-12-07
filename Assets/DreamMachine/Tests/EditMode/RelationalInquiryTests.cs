using System.Linq;
using DreamMachine.Experiment;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class RelationalInquiryTests
    {
        [Test]
        public void PhaseTwoKeepsComparableBudgetsAndReportsInfeasibilityFromTheEvaluator()
        {
            var tested = RelationalInquiryStudy.Run(101, InquiryChannels.All);
            var frozen = RelationalInquiryStudy.Run(101, 0);
            Assert.IsTrue(tested.Episodes.All(x => x.Attempts <= RelationalInquiryStudy.DecisionBudget));
            Assert.IsTrue(frozen.Episodes.All(x => x.Attempts <= RelationalInquiryStudy.DecisionBudget));
            Assert.IsFalse(tested.Episodes.Single(x => x.Name == "infeasible").Success);
            Assert.IsFalse(tested.Episodes.Single(x => x.Name == "infeasible").Feasible);
            Assert.IsTrue(tested.Decisions.Any(x => !string.IsNullOrEmpty(x.Generated)));
            Assert.IsTrue(frozen.Decisions.Where(x => !x.Help).All(x => x.Prediction == .5f));
            Assert.IsTrue(frozen.Histories["trained"].Beliefs.Count > 0);
        }

        [Test]
        public void PhaseTwoRestorationChangesTheExperiencedSearchAndKeepsUnrelatedEvidenceSeparate()
        {
            var result = RelationalInquiryStudy.Run(101, InquiryChannels.All, restoration: true);
            var masked = Decisions("restore-masked");
            var relevant = Decisions("restore-relevant");
            var unrelated = Decisions("restore-unrelated");
            CollectionAssert.AreEqual(masked.Select(x => x.Selected), unrelated.Select(x => x.Selected));
            CollectionAssert.AreEqual(masked.Select(x => x.Prediction), unrelated.Select(x => x.Prediction));
            Assert.IsFalse(masked.Select(x => x.Selected).SequenceEqual(relevant.Select(x => x.Selected)));
            Assert.IsTrue(relevant.Any(x => x.Retrieved.Contains("phase2:relations:")));
            Assert.IsTrue(unrelated.Any(x => x.Retrieved.Contains("unrelated omitted")));
            Assert.IsTrue(result.Histories["restore-masked"].Beliefs.Keys.Any(key => key.StartsWith("phase2:unrelated:")));

            RelationalInquiryStudy.Decision[] Decisions(string episode) =>
                result.Decisions.Where(x => x.Episode == episode).ToArray();
        }
    }
}
