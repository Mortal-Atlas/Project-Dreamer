using System.IO;
using DreamMachine.Body;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        void ShowFamilyRigs()
        {
            if (_sim == null || _sim.Skeleton == null) return;
            _sim.Skeleton.TryLoadTraining(Path.Combine(Application.dataPath, "..", "docs", "training-sources.json"));
            // In Unity Play Mode, learners advance motor skills strictly from measured PhysX outcomes.
            for (int i = FamilySeats.Son; i < _sim.Skeleton.Walkers.Length; i++)
            {
                if (_sim.Skeleton.Walkers[i] != null)
                    _sim.Skeleton.Walkers[i].UseExternalPhysicalFeedback = true;
            }
        }

        void RefreshFamilyRigs()
        {
            if (_sim == null || _sim.Skeleton == null) return;
            var skeleton = _sim.Skeleton;
            VoiceRenderGate.MarkNearest(skeleton.ListenerDistance, skeleton.ListenerDistance.Length, skeleton.RenderMark, VoiceRenderGate.DefaultNearest);
            for (int i = 0; i < _livingActors.Length && i < skeleton.Walkers.Length; i++)
            {
                if (_livingActors[i] == null || _livingActors[i].Body == null || skeleton.Walkers[i] == null) continue;
                // Never overwrite transforms owned by MentorEmbodiment (Merlin/Marie) or EmbodimentDriver (Arthur/Alice).
                if (_livingActors[i].Body.GetComponent<MentorEmbodiment>() != null) continue;
                if (_livingActors[i].Body.GetComponent<EmbodimentDriver>() != null) continue;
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
