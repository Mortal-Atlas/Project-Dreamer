using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        NativeActivePerception _activeLook;
        NativeHeadSkin _activeLookSkin;
        Material _activeLookMaterial, _activeLookObjectMaterial;
        Transform _activeLookRoot, _activeLookObject, _activeLookTorso;
        string _activeLookStatus;
        float _activeLookYaw;

        void BeginActiveLook(ImpactMaterial material)
        {
            if (_remote?.Active == true || _sim.Home == null || _sim.Home.ActiveLookRunning ||
                _sim.Home.BallTransferRunning || _sim.PhysicalPractice?.Active == true) return;
            ClearPracticeNative();
            bool arthur = _ballActor == 2;
            // These are arranged releases. The learner receives no requested direction or object identity.
            var setup = new ActivePerceptionSetup(arthur ? -23f : 23f, .90f, arthur ? 8f : -8f, material);
            try { _activeLook = new NativeActivePerception(_sim, _ballActor, setup); }
            catch (System.InvalidOperationException error)
            {
                _practiceStatus = error.Message;
                RefreshPractice();
                return;
            }
            _activeLookRoot = new GameObject("Supported impact investigation").transform;
            _activeLookRoot.position = new Vector3(_sim.Home.BallBenchX, 0f, _sim.Home.BallBenchZ);
            _activeLookMaterial = CharacterFactory.MakeMaterial(_unlit, new Color(.66f, .46f, .32f), 0);
            _activeLookSkin = new NativeHeadSkin(_activeLookRoot, _activeLook, _activeLookMaterial);
            _activeLookTorso = Piece(_activeLookRoot, PrimitiveType.Cube, "Native thorax",
                Vector3.zero, new Vector3(.228f, .319f, .15f), "#468988");
            bool wood = material == ImpactMaterial.Wood;
            _activeLookObject = Piece(_activeLookRoot, wood ? PrimitiveType.Cube : PrimitiveType.Sphere, "Native impact object",
                Vector3.zero, _activeLook.ObjectSize, wood ? "#935D39" : "#EBB164");
            _activeLookObjectMaterial = _activeLookObject.GetComponent<Renderer>().sharedMaterial;
            _activeLookStatus = null;
            DrawActiveLook();
            RefreshPractice();
        }

        void AdvanceActiveLook()
        {
            _activeLook.Step();
            UpdateActiveLookPose();
            if (_activeLook.Complete)
            {
                _governor.Paused = true;
                _activeLookStatus = $"Recorded firsthand outcome  {_activeLook.Outcome}";
                _activeLook.Dispose();
            }
            RefreshPractice();
        }

        void DrawActiveLook()
        {
            if (_activeLookRoot == null || _activeLook.Complete) return;
            UpdateActiveLookPose();
        }

        void UpdateActiveLookPose()
        {
            _activeLookSkin.Update(_activeLook);
            _activeLookObject.SetLocalPositionAndRotation(_activeLook.ObjectPosition, _activeLook.ObjectRotation);
            var thorax = _activeLook.ReadFrame(BodySegment.Torso).Value;
            _activeLookTorso.SetLocalPositionAndRotation(new Vector3(thorax.Position.X, thorax.Position.Y, thorax.Position.Z),
                new Quaternion(thorax.Rotation.X, thorax.Rotation.Y, thorax.Rotation.Z, thorax.Rotation.W));
            _activeLookYaw = _activeLook.ActualYaw;
        }

        void RefreshActiveLook()
        {
            string name = LivingName(_sim.Population.Find(_activeLook.Individual));
            string observation = _activeLook.Cue is AuditoryCue cue ? $"Heard bearing {cue.Bearing:+0;-0;0}° ±{cue.Uncertainty:0}°" :
                "Awaiting audible contact";
            string request = _activeLook.Plan?.RequestedYaw.ToString("F1") ?? "—";
            _practiceText.text = $"{name} | Supported impact investigation\n{observation}\n" +
                $"Request {request}°  •  Physical head {_activeLookYaw:F1}°\n" +
                (_activeLookStatus ?? "Use the Simulation clock to resume or single-step.");
        }

        void ClearActiveLookPreview()
        {
            if (_activeLook?.Complete != true) return;
            ClearActiveLook();
            RefreshPractice();
        }

        void ClearActiveLook()
        {
            _activeLook?.Dispose();
            _activeLook = null;
            _activeLookSkin?.Dispose();
            _activeLookSkin = null;
            if (_activeLookRoot != null) Destroy(_activeLookRoot.gameObject);
            if (_activeLookMaterial != null) Destroy(_activeLookMaterial);
            if (_activeLookObjectMaterial != null) Destroy(_activeLookObjectMaterial);
            if (_activeLookTorso != null) Destroy(_activeLookTorso.GetComponent<Renderer>().sharedMaterial);
            _activeLookRoot = _activeLookObject = _activeLookTorso = null;
            _activeLookMaterial = _activeLookObjectMaterial = null;
        }
    }
}
