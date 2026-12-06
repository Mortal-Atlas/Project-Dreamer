using System;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Permanent read-only Unity Editor observatory inspecting the Artificial Corpus Callosum,
    /// Reciprocal Wetware Bridge, ParallelCognitiveExecutor telemetry, and honest ComfyUI backend reachability.
    /// Zero mutation or cognitive override controls.
    /// </summary>
    public sealed class CognitiveBridgeObservatoryWindow : EditorWindow
    {
        int _selectedChildIdx;
        Vector2 _scroll;
        ComfyUiProbeResult _lastProbe;

        [MenuItem("Dream Machine/Cognitive Bridge Observatory")]
        public static void OpenWindow()
        {
            GetWindow<CognitiveBridgeObservatoryWindow>("Cognitive Bridge Observatory");
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("S6.12 Deep Cognitive Bridge & Parallelism Observatory", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Read-only observatory: inspects 16D callosum channels, causal packet horizons, reconstruction MSE, parallel worker telemetry, and local neural renderer reachability without altering learner state.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                if (GUILayout.Button("Probe Local ComfyUI/LTX Backend", GUILayout.Width(220)))
                    _lastProbe = DreamMediaVerifier.ProbeLocalComfyUiStatus();
                string probeMsg = _lastProbe == null
                    ? "Not probed yet (click to check http://127.0.0.1:8188/system_stats)."
                    : _lastProbe.DiagnosticMessage;
                EditorGUILayout.LabelField(probeMsg, EditorStyles.miniLabel);
            }

            if (!Application.isPlaying || DreamMachineApp.Active == null || DreamMachineApp.Active.Simulation == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to observe live Artificial Corpus Callosum and ParallelCognitiveExecutor telemetry.", MessageType.Info);
                return;
            }

            WorldSimulation sim = DreamMachineApp.Active.Simulation;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            CognitiveExecutionTelemetry exec = sim.ParallelExecutor.LastTelemetry;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Parallel Cognitive Executor (Read-Only Telemetry)", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    $"Mode={exec.Mode} | Workers={exec.EffectiveWorkers}/{exec.RequestedWorkers} | QueueDepth={exec.QueueDepth} | WallMs={exec.WallMs:F3} ms | Throughput={exec.ThroughputPerSec:F1} agents/s");
                if (exec.CommitOrder != null && exec.CommitOrder.Length > 0)
                    EditorGUILayout.LabelField("Deterministic Commit Order: " + string.Join(" -> ", exec.CommitOrder), EditorStyles.miniLabel);
            }

            if (sim.Children.Count == 0)
            {
                EditorGUILayout.HelpBox("No learners registered.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            string[] labels = new string[sim.Children.Count];
            for (int i = 0; i < sim.Children.Count; i++)
                labels[i] = $"{sim.Children[i].Spec.DisplayName} ({sim.Children[i].Spec.Id})";
            if (_selectedChildIdx >= sim.Children.Count) _selectedChildIdx = 0;
            _selectedChildIdx = GUILayout.Toolbar(_selectedChildIdx, labels);

            SimChild child = sim.Children[_selectedChildIdx];
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool asleep = sim.IsIndividualSleeping(child.Spec.Id) || sim.IsNight;
                EditorGUILayout.LabelField($"Individual: {child.Spec.DisplayName} | Tick={sim.TickCount} | Sleeping={asleep}", EditorStyles.boldLabel);

                if (child.State.HybridWetware != null)
                {
                    var w = child.State.HybridWetware;
                    EditorGUILayout.LabelField($"HybridWetware: Mode={w.Mode}, Backend={w.BackendKind}, Spikes={w.TotalSpikes}, ElapsedMs={w.ElapsedMilliseconds}");
                }
                else
                {
                    EditorGUILayout.LabelField("HybridWetware: Not enabled on this individual.");
                }

                if (child.State.Callosum != null)
                {
                    CallosumReadOnlySnapshot snap = child.State.Callosum.CaptureReadOnlySnapshot();
                    EditorGUILayout.Space(4);
                    EditorGUILayout.LabelField("Artificial Corpus Callosum (16D Progressive Bridge)", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"ControlMode={snap.Mode} | Latency={snap.LatencyMs} ms | Bandwidth={snap.BandwidthFloatsPerStep} floats/step | InFlight={snap.InFlightCount}");
                    EditorGUILayout.LabelField($"Packets Sent={snap.TotalPacketsSent} | Completed={snap.TotalPacketsCompleted} | PrematureReadsBlocked={snap.BlockedPrematureAccessCount}");
                    EditorGUILayout.LabelField($"Completeness: S->W={snap.LastSiliconCompleteness:P0} | W->S={snap.LastWetwareCompleteness:P0} | ReconMSE={snap.ReconstructionMse:F4} (Initial={snap.InitialReconstructionMse:F4})");

                    DrawBand("Sensory [0..3]", snap.ActiveWetwareToSilicon, 0);
                    DrawBand("Memory [4..7]", snap.ActiveWetwareToSilicon, 4);
                    DrawBand("Lang/Affect [8..11]", snap.ActiveWetwareToSilicon, 8);
                    DrawBand("Exec/Motor [12..15]", snap.ActiveWetwareToSilicon, 12);
                }
                else
                {
                    EditorGUILayout.LabelField("Artificial Corpus Callosum: Not enabled on this individual.");
                }
            }

            EditorGUILayout.EndScrollView();
        }

        static void DrawBand(string title, float[] vec, int offset)
        {
            EditorGUILayout.LabelField(
                $"{title}: [{vec[offset]:F2}, {vec[offset + 1]:F2}, {vec[offset + 2]:F2}, {vec[offset + 3]:F2}]",
                EditorStyles.miniLabel);
        }
    }
}
