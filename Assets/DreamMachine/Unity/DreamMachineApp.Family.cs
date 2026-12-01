using System.IO;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        ProceduralRigView[] _familyRigs;
        HumanVoiceStub _familyVoice;

        void ShowFamilyRigs()
        {
            if (_sim == null || _sim.Skeleton == null || _familyRigs != null) return;
            _sim.Skeleton.TryLoadTraining(Path.Combine(Application.dataPath, "..", "docs", "training-sources.json"));
            _familyVoice = gameObject.AddComponent<HumanVoiceStub>();
            _familyRigs = new ProceduralRigView[4];
            Color[] colors =
            {
                new Color(0.35f, 0.48f, 0.75f),
                new Color(0.75f, 0.42f, 0.48f),
                new Color(0.86f, 0.72f, 0.52f),
                new Color(0.90f, 0.78f, 0.42f)
            };
            float[] x = { -1.6f, -0.6f, 0.5f, 1.4f };
            float[] z = { 0.4f, 0.4f, 1.1f, 1.1f };
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject(i < 2 ? "Parent rig" : "Baby rig");
                go.name = go.name + " " + i;
                go.transform.position = new Vector3(x[i], 0f, z[i]);
                var view = go.AddComponent<ProceduralRigView>();
                view.SetColor(colors[i]);
                _familyRigs[i] = view;
            }
            RefreshFamilyRigs();
        }

        void RefreshFamilyRigs()
        {
            if (_familyRigs == null || _sim == null || _sim.Skeleton == null) return;
            var skeleton = _sim.Skeleton;
            for (int i = 0; i < _familyRigs.Length; i++)
                _familyRigs[i].Show(skeleton.Motors[i]);
            if (_familyVoice != null)
                _familyVoice.SelectHeard(skeleton.ListenerDistance, skeleton.ListenerDistance.Length, skeleton.RenderMark);
        }

        void EndFamilyRun()
        {
            _governor.Paused = true;
            if (_sim != null && _sim.Skeleton != null) _sim.Skeleton.EndRun();
        }
    }
}
