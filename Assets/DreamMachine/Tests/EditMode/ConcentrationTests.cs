using System.Linq;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ConcentrationTests
    {
        [TestCase(41, 1)]
        [TestCase(59, 0)]
        [TestCase(73, 2)]
        public void WithdrawalStudyPreservesRecoveryHistoryAndReportsTransferAcrossUnfamiliarSearches(int seed, int origin)
        {
            foreach (var scenario in new[] { SpatialScenario.Familiar, SpatialScenario.Delayed, SpatialScenario.MisleadingCue,
                SpatialScenario.SimilarToy, SpatialScenario.Unavailable })
            foreach (var mode in new[] { ResistanceMode.None, ResistanceMode.Fixed, ResistanceMode.Adaptive })
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
                Assert.IsTrue(world.EnableHouseholdLife());
                world.Home.ConfigureSpatialScenario(scenario, origin);
                var child = world.Find("son");
                child.State.Concentration = new Concentration(mode);
                world.RunTicks(290);
                world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                child = world.Find("son");
                var focus = child.State.Concentration;
                int interruptionCount = focus.Interruptions;
                focus.SetMode(ResistanceMode.None);
                int from = world.Home.ExperienceCount;
                world.RunTicks(3600);
                Assert.AreEqual(interruptionCount, focus.Interruptions);
                var view = world.Home.ReadSpatialSearch();
                int eliminated = 0, decisions = 0, outcomeTick = -1;
                for (int i = from; i < world.Home.ExperienceCount; i++)
                {
                    var evidence = world.Home.Experience(i);
                    if (evidence.Evidence == HomeEvidence.SearchCandidate) decisions++;
                    if (evidence.Evidence == HomeEvidence.ToyAbsent) eliminated++;
                    if (evidence.Evidence == HomeEvidence.SearchOutcome) outcomeTick = evidence.Tick;
                }
                Assert.Greater(decisions, 0);
                Assert.AreEqual(scenario == SpatialScenario.Unavailable ? SpatialStage.Exhausted : SpatialStage.Found, view.Stage);
                Assert.Greater(outcomeTick, 290);
                TestContext.WriteLine($"{seed},{origin},{scenario},{mode},{view.Stage},{decisions},{eliminated},{outcomeTick},{focus.DelayTicks}");
            }
        }

        [Test]
        public void VerificationComparesAllVisibleAlternativesEvenIfTheFirstLooksCorrect()
        {
            var feature = SocketFeatures.Shape(0);
            var result = SocketInspection.Choose(SocketPolicy.Verify, feature, 1, 0, 1, -1, 0, SocketFeatures.Shape);
            Assert.AreEqual(3, result.Observations);
            Assert.AreEqual(7, result.ObservedSlots);
            Assert.AreEqual(0, result.Choice);
        }

        [Test]
        public void MatchedHouseholdsReportConcentrationOutcomesInThreeConditions()
        {
            foreach (ResistanceMode mode in new[] { ResistanceMode.None, ResistanceMode.Fixed, ResistanceMode.Adaptive })
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
                Assert.IsTrue(world.EnableHouseholdLife());
                world.Find("son").State.Concentration = new Concentration(mode);
                world.Find("daughter").State.Concentration = new Concentration(mode);
                world.RunTicks(800);
                world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                world.RunTicks(2400);
                int attempts = 0, successes = 0, interrupted = 0, outcomes = 0, delayed = 0;
                foreach (string id in new[] { "son", "daughter" })
                {
                    var focus = world.Find(id).State.Concentration;
                    var person = world.Home.ReadPerson(world.Home.FindPerson(id));
                    attempts += person.Attempts;
                    successes += person.Successes;
                    interrupted += focus.Interruptions;
                    outcomes += focus.ActionOutcomes;
                    delayed += focus.DelayTicks;
                    Assert.AreEqual(mode, focus.Mode);
                    Assert.LessOrEqual(focus.SuccessfulOutcomes, person.Successes);
                }
                TestContext.WriteLine($"{mode} trials={attempts} successes={successes} interruptions={interrupted} " +
                    $"trackedOutcomes={outcomes} delayTicks={delayed}");
                Assert.Greater(attempts, 0);
                if (mode == ResistanceMode.None)
                {
                    Assert.AreEqual(0, interrupted);
                    Assert.AreEqual(0, outcomes);
                }
                else
                {
                    Assert.Greater(interrupted, 0);
                    Assert.Greater(outcomes, 0);
                    Assert.LessOrEqual(outcomes, interrupted);
                    Assert.LessOrEqual(delayed, interrupted * 10);
                }
                Assert.IsTrue(world.Children.Select(child => child.State.Infant).All(infant => !infant.Milestones.Walking));
            }
        }
    }
}
