using System.Linq;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ConcentrationTests
    {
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
