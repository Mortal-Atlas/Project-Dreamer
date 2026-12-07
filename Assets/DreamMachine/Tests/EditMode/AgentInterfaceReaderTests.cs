using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class AgentInterfaceReaderTests
    {
        [Test]
        public void ReadCopiesCanvasAndDoesNotInventMissingSenses()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 3 });
            var payload = new SensoryCanvasPayload();
            payload.VisualPatch[0] = 0.25f;
            payload.VisualPatch[3] = -0.5f;
            payload.AuditorySpectrum[1] = 0.8f;
            payload.TactileForces[0] = 0.4f;
            payload.ProprioceptivePose[2] = 0.15f;
            payload.SpatialOccupancy[0] = 0.3f;
            state.EnsureMentalCanvas().ObserveMultimodalReality(
                "door", "door", "place", 0.2f, 0f, 1.4f, 0.5f, 0.2f, 0f, 50L, payload, "lived:door");
            int before = state.MentalCanvas.CaptureReadOnlySnapshot().EntityCount;
            IndividualMindView view = AgentInterfaceReader.Read(state, 50L);
            Assert.AreEqual(before, state.MentalCanvas.CaptureReadOnlySnapshot().EntityCount);
            Assert.AreEqual(1, view.Entities.Count);
            Assert.AreEqual("door", view.Entities[0].EntityId);
            Assert.AreEqual("lived:door", view.Entities[0].SourceRecordId);
            Assert.AreEqual(0.25f, view.Entities[0].VisualFeatures[0], 1e-5f);
            Assert.AreEqual(0.8f, view.Entities[0].AuditorySpectrum[1], 1e-5f);
            Assert.AreEqual(0.4f, view.Entities[0].TactileForces[0], 1e-5f);
            Assert.AreEqual(0.15f, view.Entities[0].JointAngles[2], 1e-5f);
            Assert.AreEqual(1, view.SensoryFrames.Count);
            Assert.AreEqual(0.25f, view.SensoryFrames[0].VisualFeatures[0], 1e-5f);
            Assert.IsFalse(view.SensoryFrames[0].Missing.Contains("visual-features"));
            Assert.AreEqual("son", view.AgentId);
            Assert.IsTrue(view.Checkpoint.Canvas);
            Assert.IsTrue(view.Checkpoint.LibraryThree);
            Assert.IsFalse(view.Callosum.Present);
            CollectionAssert.Contains(view.Callosum.Missing, "callosum");
            Assert.AreEqual("unavailable", view.Dream.RenderStatus);
            CollectionAssert.Contains(view.Dream.Missing, "active-dream");
            Assert.AreEqual("pending", AgentInterfaceReader.MapRender(DreamRenderStatus.Queued));
            Assert.AreEqual("complete", AgentInterfaceReader.MapRender(DreamRenderStatus.Completed));
            Assert.AreEqual("failed", AgentInterfaceReader.MapRender(DreamRenderStatus.Failed));
            Assert.AreEqual("unavailable", AgentInterfaceReader.MapRender(DreamRenderStatus.ProceduralOnly));
        }
    }
}
