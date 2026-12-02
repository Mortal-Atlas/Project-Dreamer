using System.IO;
using System.Numerics;
using DreamMachine.World;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ProceduralMaterialEngineTests
    {
        [Test]
        public void PlanarSlice_ConservesVolumeAndMassAcrossRepeatedObliqueCuts()
        {
            var plank = ManifoldMesh.CreateBox("plank_0", "wood_pine", 520f, 1.0f, 0.2f, 0.4f);
            var origProps = plank.ComputeMassProperties();
            Assert.AreEqual(0.08f, origProps.Volume, 1e-5f);
            Assert.AreEqual(0.08f * 520f, origProps.Mass, 1e-3f);

            // Cut 1: oblique diagonal plane through origin
            bool ok1 = PlanarMeshSlicer.Slice(
                plank, new Vector3(0.05f, 0f, 0f), new Vector3(1f, 0.35f, 0.15f),
                out var pos1, out var neg1, out var diag1);

            Assert.IsTrue(ok1, diag1.Reason);
            Assert.Less(diag1.VolumeConservationError, 1e-4f);
            Assert.Less(diag1.MassConservationError, 0.05f);
            Assert.AreEqual("plank_0", pos1.ParentFragmentId);
            Assert.AreEqual(1, pos1.CutDepth);
            Assert.AreEqual("wood_pine", neg1.MaterialId);

            // Cut 2: repeated slice on positive fragment
            var pos1Props = pos1.ComputeMassProperties();
            bool ok2 = PlanarMeshSlicer.Slice(
                pos1, pos1Props.CenterOfMass, new Vector3(0f, 1f, 0.25f),
                out var pos2, out var neg2, out var diag2);

            Assert.IsTrue(ok2, diag2.Reason);
            Assert.Less(diag2.VolumeConservationError, 1e-4f);
            Assert.AreEqual(2, pos2.CutDepth);

            float totalVol = neg1.ComputeMassProperties().Volume
                           + pos2.ComputeMassProperties().Volume
                           + neg2.ComputeMassProperties().Volume;
            Assert.AreEqual(origProps.Volume, totalVol, 2e-4f);

            // Invalid / non-intersecting cuts reject safely without altering source
            Assert.IsFalse(PlanarMeshSlicer.Slice(plank, new Vector3(10f, 0f, 0f), Vector3.UnitX, out _, out _, out _));
            Assert.IsFalse(PlanarMeshSlicer.Slice(plank, Vector3.Zero, Vector3.Zero, out _, out _, out _));
        }

        [Test]
        public void AssemblyGraph_ReassignsOrBreaksJointsOnSlice_AndRoundTripsCheckpoint()
        {
            var graph = new AssemblyConstraintGraph();
            graph.AddJoint(new AssemblyJoint
            {
                JointId = "weld_left",
                Kind = AssemblyJointKind.Fixed,
                BodyA = "plank_0",
                BodyB = "leg_a",
                AnchorA = new Vector3(-0.35f, 0f, 0f),
                AnchorB = new Vector3(0f, 0.2f, 0f),
                BreakForceNewtons = 120f,
                BreakTorqueNm = 25f,
                Intact = true,
                Provenance = "researcher_fixture"
            });
            graph.AddJoint(new AssemblyJoint
            {
                JointId = "hinge_center",
                Kind = AssemblyJointKind.Hinge,
                BodyA = "plank_0",
                BodyB = "flap_b",
                AnchorA = new Vector3(0f, 0f, 0f),
                AnchorB = Vector3.Zero,
                HingeAxis = Vector3.UnitZ,
                BreakForceNewtons = 90f,
                BreakTorqueNm = 15f,
                Intact = true,
                Provenance = "researcher_fixture"
            });

            // Safe load keeps weld intact
            Assert.IsTrue(graph.ApplyLoad("weld_left", 60f, 10f, 5));

            // Slicing plank_0 along X = 0 reassigns weld_left to neg child and breaks hinge_center cleanly
            graph.OnBodySliced("plank_0", Vector3.Zero, Vector3.UnitX, "plank_0:pos:1", "plank_0:neg:1", 10);
            Assert.IsTrue(graph.Joints[0].Intact);
            Assert.AreEqual("plank_0:neg:1", graph.Joints[0].BodyA);
            Assert.IsFalse(graph.Joints[1].Intact);
            Assert.AreEqual(10, graph.Joints[1].BrokenAtTick);

            // Overload breaks weld_left
            Assert.IsFalse(graph.ApplyLoad("weld_left", 200f, 5f, 15));
            Assert.IsFalse(graph.Joints[0].Intact);
            Assert.AreEqual(15, graph.Joints[0].BrokenAtTick);

            // Binary checkpoint round-trip of mesh + assembly graph
            var plank = ManifoldMesh.CreateBox("plank_0", "wood_pine", 520f, 1f, 0.2f, 0.4f);
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
            {
                plank.Write(bw);
                graph.Write(bw);
            }
            ms.Position = 0;
            using var br = new BinaryReader(ms);
            var restoredMesh = ManifoldMesh.Read(br);
            var restoredGraph = AssemblyConstraintGraph.Read(br);

            Assert.AreEqual(plank.ComputeMassProperties().Volume, restoredMesh.ComputeMassProperties().Volume, 1e-6f);
            Assert.AreEqual(2, restoredGraph.Joints.Count);
            Assert.AreEqual("plank_0:neg:1", restoredGraph.Joints[0].BodyA);
            Assert.AreEqual(15, restoredGraph.Joints[0].BrokenAtTick);
        }
    }
}
