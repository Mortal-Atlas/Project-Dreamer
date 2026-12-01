using System.IO;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        HumanVoiceStub _familyVoice;

        void ShowFamilyRigs()
        {
            if (_sim == null || _sim.Skeleton == null) return;
            _sim.Skeleton.TryLoadTraining(Path.Combine(Application.dataPath, "..", "docs", "training-sources.json"));
            if (_familyVoice == null) _familyVoice = gameObject.AddComponent<HumanVoiceStub>();
        }

        void RefreshFamilyRigs()
        {
            if (_sim == null || _sim.Skeleton == null) return;
            var skeleton = _sim.Skeleton;
            if (_familyVoice != null)
                _familyVoice.SelectHeard(skeleton.ListenerDistance, skeleton.ListenerDistance.Length, skeleton.RenderMark);
            for (int i = 0; i < _livingActors.Length && i < skeleton.Walkers.Length; i++)
            {
                if (_livingActors[i] == null || _livingActors[i].Body == null || skeleton.Walkers[i] == null) continue;
                if (_sim.IsNight) continue;
                _livingActors[i].Body.ApplyAgeGait(skeleton.Walkers[i].Pose);
            }
        }

        void EndFamilyRun()
        {
            _governor.Paused = true;
            if (_sim != null && _sim.Skeleton != null) _sim.Skeleton.EndRun();
        }
    }
}
