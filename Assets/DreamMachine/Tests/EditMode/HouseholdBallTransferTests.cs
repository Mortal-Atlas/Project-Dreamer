using System.IO;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdBallTransferTests
    {
        static WorldSimulation Create()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            Assert.That(world.EnableHouseholdLife(), Is.True);
            return world;
        }

        static readonly string Trace = new string('a', 64);

        [TestCase(HouseholdGripPolicy.VisualCoordination, VisualEstimateSource.Predicted, false)]
        [TestCase(HouseholdGripPolicy.VisualCoordination, VisualEstimateSource.GeometryObservation, true)]
        [TestCase(HouseholdGripPolicy.H9Passive, VisualEstimateSource.Predicted, false)]
        [TestCase(HouseholdGripPolicy.H9Reactive, VisualEstimateSource.GeometryObservation, true)]
        [TestCase(HouseholdGripPolicy.H10Passive, VisualEstimateSource.Predicted, false)]
        [TestCase(HouseholdGripPolicy.H10Reactive, VisualEstimateSource.GeometryObservation, true)]
        public void VisualTransferCommitsPhysicsAndOnlyTheActorsMeasuredSighting(HouseholdGripPolicy policy, VisualEstimateSource source, bool seen)
        {
            var world = Create();
            var home = world.Home;
            Assert.That(home.StartBallTransfer(2, policy), Is.True);
            var intent = home.BallIntent.Value;
            var lastSeen = home.ReadBallBelief(2).LastSeen;
            world.Tick();
            var actual = new HouseholdBallPose(intent.TargetX, intent.TargetTop + HouseholdLife.BallRadius, intent.TargetZ);
            var offset = new Vector3(.016f, 0f, .024f);
            var visual = new VisualPoseEstimate(offset, default, 1, 0, 7, .50f, 0f, source);
            var result = home.CompleteBallTransfer(actual, true, 0, "physical-lift-hold-place-release", Trace,
                PlacementObservation.StillAtDestination, visual);
            Assert.That(result.Seen, Is.EqualTo(seen));
            Assert.That(home.ReadBallPose(), Is.EqualTo(actual));
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(intent.X + (seen ? .016f : 0f)).Within(.002f));
            Assert.That(home.ReadBallBelief(2).LastSeen, Is.EqualTo(seen ? intent.Start + 1 : lastSeen));
            Assert.That(home.ReadBallBelief(3).LastSeen, Is.EqualTo(-1));
            var save = world.CaptureCheckpoint();
            Assert.That(WorldSimulation.RestoreCheckpoint(save).CaptureCheckpoint(), Is.EqualTo(save));
        }

        [Test]
        public void SettledNativeResultPersistsAndLeavesAnotherLearnersSightingStale()
        {
            var world = Create();
            var home = world.Home;
            var start = home.ReadBallPose();
            Assert.That(home.StartBallTransfer(2, HouseholdGripPolicy.Fixed), Is.True);
            Assert.That(home.StartBallTransfer(3, HouseholdGripPolicy.Fixed), Is.False);
            Assert.That(world.EnterPhysicalPractice(), Is.False);
            Assert.Throws<InvalidDataException>(() => world.CaptureCheckpoint());
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(start.X).Within(.002f));
            Assert.That(home.ReadBallBelief(3).LastSeen, Is.EqualTo(-1));
            world.Tick();
            var intent = home.BallIntent.Value;
            var onShelf = new HouseholdBallPose(intent.TargetX, intent.TargetTop + HouseholdLife.BallRadius, intent.TargetZ, 0, 1, 0, 0);
            var a = home.CompleteBallTransfer(onShelf, true, 0, "physical-lift-hold-place-release", Trace);
            Assert.That(home.ReadItem(HouseholdLife.BallItem).X, Is.EqualTo(onShelf.X));
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(onShelf.X).Within(.002f));
            Assert.That(home.StartBallTransfer(3, HouseholdGripPolicy.Light), Is.True);
            world.Tick();
            var offTarget = new HouseholdBallPose(onShelf.X + .08f, HouseholdLife.BallRadius, onShelf.Z + .035f);
            var b = home.CompleteBallTransfer(offTarget, false, 0, "hold-gate-failed", Trace);
            Assert.That(home.ReadBallPose(), Is.EqualTo(offTarget));
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(onShelf.X).Within(.002f));
            Assert.That(home.ReadBallBelief(3).X, Is.EqualTo(offTarget.X).Within(.002f));
            Assert.That(world.Find("son").State.Library.GetOrNull(a.MemoryId)?.Source, Is.EqualTo("firsthand-ball-transfer"));
            Assert.That(world.Find("son").State.Library.GetOrNull(b.MemoryId), Is.Null);
            Assert.That(world.Find("daughter").State.Library.GetOrNull(a.MemoryId), Is.Null);
            Assert.That(world.Find("daughter").State.Library.GetOrNull(b.MemoryId)?.Source, Is.EqualTo("firsthand-ball-transfer"));
            var bytes = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(bytes);
            Assert.That(restored.CaptureCheckpoint(), Is.EqualTo(bytes));
            Assert.That(restored.Home.ReadBallPose(), Is.EqualTo(offTarget));
            Assert.That(restored.Home.BallTransfer(0).After, Is.EqualTo(onShelf));
            Assert.That(restored.Home.BallTransfer(1).Intent.Before, Is.EqualTo(onShelf));
        }

        [Test]
        public void MissingObservationKeepsHistoricalPointUntilSearchSucceeds()
        {
            var world = Create();
            var home = world.Home;
            Assert.That(home.StartBallTransfer(2, HouseholdGripPolicy.Light), Is.True);
            world.Tick();
            var prior = home.ReadBallBelief(2);
            var unforeseen = new HouseholdBallPose(prior.X + .38f, HouseholdLife.BallRadius, prior.Z);
            home.CompleteBallTransfer(unforeseen, false, 0, "hold-gate-failed", Trace);
            Assert.That(home.ReadBallBelief(2).Uncertain, Is.True);
            Assert.That(home.ReadBallBelief(2).LastSeen, Is.EqualTo(prior.LastSeen));
            Assert.That(home.InspectBall(2, false), Is.False);
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(prior.X));
            Assert.That(home.InspectBall(2, true), Is.True);
            Assert.That(home.ReadBallBelief(2).X, Is.EqualTo(unforeseen.X).Within(.002f));
        }

        [Test]
        public void ChosenLookUsesPersonalEvidenceAndCorrectsFromSameSettledWorld()
        {
            var world = Create();
            var home = world.Home;
            Assert.That(home.ChooseBallLook(2), Is.Null);
            Assert.That(home.StartBallTransfer(2, HouseholdGripPolicy.Fixed), Is.True);
            Assert.That(home.ChooseBallLook(2), Is.Null);
            var first = home.BallIntent.Value;
            world.Tick();
            var shelf = new HouseholdBallPose(first.TargetX, HouseholdLife.BallRadius + first.TargetTop, first.TargetZ);
            home.CompleteBallTransfer(shelf, true, 0, "physical-lift-hold-place-release", Trace);
            Assert.That(home.ChooseBallLook(2).Value.Seen, Is.False);
            Assert.That(home.ChooseBallLook(2).Value.Site, Is.EqualTo(BallLookSite.Shelf));
            Assert.That(home.StartBallTransfer(3, HouseholdGripPolicy.Fixed), Is.True);
            world.Tick();
            var next = home.BallIntent.Value;
            var floor = new HouseholdBallPose(next.TargetX, HouseholdLife.BallRadius, next.TargetZ);
            home.CompleteBallTransfer(floor, true, 0, "physical-lift-hold-place-release", Trace);
            var checkpoint = world.CaptureCheckpoint();
            var masked = WorldSimulation.RestoreCheckpoint(checkpoint).Home.ChooseBallLook(2, BallLookPolicy.Masked).Value;
            var unified = WorldSimulation.RestoreCheckpoint(checkpoint).Home.ChooseBallLook(2, BallLookPolicy.Unified).Value;
            var contradiction = home.ChooseBallLook(2).Value;
            Assert.That(contradiction.Site, Is.EqualTo(BallLookSite.Shelf));
            Assert.That(contradiction.Seen, Is.False);
            Assert.That(contradiction.Site, Is.EqualTo(unified.Site));
            Assert.That(contradiction.SelectedChance, Is.EqualTo(unified.SelectedChance));
            Assert.That(masked.Site, Is.EqualTo(BallLookSite.Floor));
            Assert.That(masked.Seen, Is.True);
            Assert.That(masked.RetrievedId, Is.Empty);
            var corrected = home.ChooseBallLook(2).Value;
            Assert.That(corrected.Site, Is.EqualTo(BallLookSite.Floor));
            Assert.That(corrected.Seen, Is.True);
            Assert.That(corrected.RetrievedId, Is.EqualTo(contradiction.OutcomeId));
            Assert.That(home.ReadBallPose(), Is.EqualTo(floor));
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            CollectionAssert.AreEqual(world.CaptureCheckpoint(), restored.CaptureCheckpoint());
            var knowledge = restored.Find("son").State.Library;
            Assert.That(knowledge.GetOrNull(contradiction.RetrievedId)?.Statement, Is.EqualTo("Shelf:seen"));
            Assert.That(knowledge.GetOrNull(contradiction.OutcomeId)?.Statement, Is.EqualTo("Shelf:miss"));
            Assert.That(knowledge.GetOrNull(corrected.PredictionId)?.Source, Is.EqualTo("h12-preaction-prediction"));
            Assert.That(restored.Find("daughter").State.Library.GetOrNull(corrected.OutcomeId), Is.Null);
        }

        [Test]
        public void ImpactTriggersPersonalInvestigationAndRestoredAssociation()
        {
            var world = Create();
            var home = world.Home;
            Assert.That(home.StartBallTransfer(2, HouseholdGripPolicy.Fixed, listen: true), Is.True);
            var goal = home.BallIntent.Value;
            world.Tick();
            var impact = new SurfaceImpact(world.TickCount, 2, new Vector3(goal.TargetX, goal.TargetTop, goal.TargetZ),
                Vector3.UnitY, .025f, .4f, ImpactSurface.Shelf);
            home.OfferLiveImpact(impact);
            Assert.That(home.ResolveLiveImpact(2), Is.Null, "The goal waits for the native transfer to settle.");
            var shelf = new HouseholdBallPose(goal.TargetX, HouseholdLife.BallRadius + goal.TargetTop, goal.TargetZ);
            home.CompleteBallTransfer(shelf, true, 0, "physical-lift-hold-place-release", Trace);
            var live = home.ResolveLiveImpact(2).Value;
            Assert.That(live.Assigned, Is.False);
            Assert.That(live.Outcome, Is.EqualTo(ImpactConfirmation.Seen));
            Assert.That(home.ResolveLiveImpact(2), Is.Null);
            var bytes = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(bytes);
            Assert.That(restored.Find("daughter").State.Library.GetOrNull(live.OutcomeId), Is.Null);
            Assert.That(restored.Home.ReviewImpact(2, impact, ImpactExposure.Silent, ImpactMemory.Retained), Is.Null);
            Assert.That(restored.Home.ReviewImpact(2, impact, ImpactExposure.AcousticBarrier, ImpactMemory.Retained), Is.Null);
            CollectionAssert.AreEqual(bytes, restored.CaptureCheckpoint());
            var masked = WorldSimulation.RestoreCheckpoint(bytes).Home.ReviewImpact(2, impact, ImpactExposure.Natural, ImpactMemory.Masked).Value;
            var occluded = restored.Home.ReviewImpact(2, impact, ImpactExposure.OpaqueScreen, ImpactMemory.Retained).Value;
            Assert.That(occluded.Outcome, Is.EqualTo(ImpactConfirmation.Unavailable));
            var retained = restored.Home.ReviewImpact(2, impact, ImpactExposure.Natural, ImpactMemory.Retained).Value;
            Assert.That(retained.RetrievedId, Is.EqualTo(live.OutcomeId));
            Assert.That(retained.Expectation, Is.GreaterThan(masked.Expectation));
            Assert.That(retained.Cue.Tick, Is.EqualTo(impact.Tick));
            Assert.That(restored.Home.ReadBallPose(), Is.EqualTo(shelf));
        }

        [Test]
        public void SettledTransferCheckpointAlsoRetainsExistingSphereAcquisition()
        {
            var world = Create();
            var home = world.Home;
            Assert.That(home.StartBallTransfer(3, HouseholdGripPolicy.Light), Is.True);
            world.Tick();
            var before = home.ReadBallPose();
            var transfer = home.CompleteBallTransfer(before, false, 0, "hold-gate-failed", Trace);
            Assert.That(world.EnterPhysicalPractice(), Is.True);
            Assert.That(world.StartGripAttempt(), Is.True);
            world.Tick();
            world.Tick();
            var grip = world.CompleteGripAttempt(2, 0, .01f, false, "hold-gate-failed", Trace, 0f, .028f, 0f);
            Assert.That(world.LeavePhysicalPractice(), Is.True);

            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            Assert.That(restored.PhysicalPractice.Cap, Is.GreaterThan(.18f));
            Assert.That(restored.PhysicalPractice.Cap, Is.EqualTo(world.PhysicalPractice.Cap));
            Assert.That(restored.Home.BallTransfer(0).Tape, Is.EqualTo(Trace));
            Assert.That(restored.Find("son").State.Library.GetOrNull(grip.MemoryId)?.Source, Is.EqualTo("firsthand-supported-grip"));
            Assert.That(restored.Find("daughter").State.Library.GetOrNull(transfer.MemoryId)?.Source, Is.EqualTo("firsthand-ball-transfer"));
        }
    }
}
