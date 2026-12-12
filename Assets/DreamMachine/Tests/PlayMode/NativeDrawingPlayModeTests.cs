using System.Collections;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.UnityBridge;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DreamMachine.PlayModeTests
{
    public sealed class NativeDrawingPlayModeTests
    {
        Scene _scene;
        PhysicsMaterial _material;

        [UnityTearDown]
        public IEnumerator CloseIsolatedPhysicsScene()
        {
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
            if (_material != null) Object.Destroy(_material);
        }

        [UnityTest]
        public IEnumerator NativeDrawingRecordsMovingTipContactAndRestoresPaper()
        {
            const int seat = FamilySeats.Son;
            const float dt = .02f;
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 712);
            Assert.IsTrue(world.EnableHouseholdLife());
            _scene = SceneManager.CreateScene("Isolated drawing contacts", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = _scene.GetPhysicsScene();
            var plane = new GameObject("Paper");
            SceneManager.MoveGameObjectToScene(plane, _scene);
            var paper = plane.AddComponent<BoxCollider>();
            paper.size = new Vector3(.32f, .004f, .25f);
            _material = new PhysicsMaterial("Fixture paper") { dynamicFriction = .12f, staticFriction = .15f };
            paper.sharedMaterial = _material;
            var pencil = new GameObject("Instrumented tip");
            SceneManager.MoveGameObjectToScene(pencil, _scene);
            pencil.transform.position = plane.transform.position + new Vector3(-.1f, .05f, 0f);
            var tip = pencil.AddComponent<SphereCollider>();
            tip.radius = .005f;
            tip.sharedMaterial = _material;
            var body = pencil.AddComponent<Rigidbody>();
            body.mass = .018f;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.useGravity = false;
            var recorder = pencil.AddComponent<NativeDrawingTool>();
            recorder.Configure(paper, tip, (x, y, force) => world.RecordDrawingContact(seat, x, y, force));
            var sketch = world.Find("son").State.Sketch;
            Physics.SyncTransforms();
            for (int tick = 0; tick < 8; tick++)
            {
                body.linearVelocity = new Vector3(.08f, 0f, 0f);
                physics.Simulate(dt);
            }
            Assert.AreEqual(0, sketch.NativeMarks.Count, "Horizontal tool movement above the sheet leaves no marks.");
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            for (int tick = 0; tick < 15; tick++) physics.Simulate(dt);
            Assert.That(body.position.y, Is.InRange(.003f, .015f), "The tip must settle on the paper.");
            Assert.AreEqual(0, sketch.NativeMarks.Count, "A resting tip leaves no stroke.");
            for (int tick = 0; tick < 36; tick++)
            {
                body.linearVelocity = new Vector3(.11f, body.linearVelocity.y, 0f);
                physics.Simulate(dt);
            }
            int contactMarks = sketch.NativeMarks.Count;
            Assert.Greater(contactMarks, 5);
            Assert.Greater(sketch.NativeMarks[contactMarks - 1].X - sketch.NativeMarks[0].X, .12f);
            body.useGravity = false;
            body.linearVelocity = new Vector3(0f, .35f, 0f);
            for (int tick = 0; tick < 8; tick++) physics.Simulate(dt);
            Assert.AreEqual(contactMarks, sketch.NativeMarks.Count);
            Assert.AreEqual(0, sketch.Marks.Count);
            var restored = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            var recovered = restored.Find("son").State.Sketch;
            CollectionAssert.AreEqual(sketch.NativeMarks, recovered.NativeMarks);
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cognitive-milestone-seven"));
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output, "native-tool-trace.png"),
                DreamMachine.Vision.DreamMediaVerifier.EncodeValidRgbaPng(288, 224, recovered.RenderPaper(288, 224, native: true)));
            File.WriteAllText(Path.Combine(output, "native-tool-trace.csv"), "marks,span,pressure_at_first_contact,fixture_actuation\n" +
                System.FormattableString.Invariant($"{contactMarks},{sketch.NativeMarks[contactMarks - 1].X - sketch.NativeMarks[0].X},{sketch.NativeMarks[0].Pressure},rigidbody-velocity\n"));
            yield return null;
        }

    }
}
