using DreamMachine.Development;
using DreamMachine.Interfaces;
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
            state.EnsureMentalCanvas().ObserveReality("door", "door", "place", 0f, 0f, 1f, 0.5f, 0.2f, 0f, 50L);
            int before = state.MentalCanvas.CaptureReadOnlySnapshot().EntityCount;
            IndividualMindView view = AgentInterfaceReader.Read(state, 50L);
            Assert.AreEqual(before, state.MentalCanvas.CaptureReadOnlySnapshot().EntityCount);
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
