using System;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Permanent read-only Unity Editor observatory for SharedMentalCanvas, ExperienceBuffer
    /// timelines & priority queues, ArtificialCorpusCallosum FIFO buffers/credits, AdaptiveSimulationScheduler,
    /// multimodal dreams, reused developmental competence artifacts, and composed history provenance.
    /// Zero state-modifying controls.
    /// </summary>
    public sealed class MentalCanvasObservatoryWindow : EditorWindow
    {
        int _selectedChildIdx;
        Vector2 _scroll;
        ComfyUiProbeResult _comfyProbe;

        [MenuItem("Dream Machine/Mental Canvas & Development Observatory")]
        public static void OpenWindow()
        {
            GetWindow<MentalCanvasObservatoryWindow>("Mental Canvas & Dev Observatory");
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("S6.13 Shared Mental Canvas, Buffers & Compositional Development", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Read-only observatory: displays SharedMentalCanvas vs internal reconstructions, ExperienceBuffer chronological/priority queues, Callosum FIFO backpressure, scheduler metrics, dream status, and Library provenance without modifying any agent.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                if (GUILayout.Button("Probe ComfyUI / LTX Worker", GUILayout.Width(210)))
                    _comfyProbe = DreamMediaVerifier.ProbeLocalComfyUiStatus();
                EditorGUILayout.LabelField(
                    _comfyProbe == null ? "Not probed yet (local HTTP 8188)." : _comfyProbe.DiagnosticMessage,
                    EditorStyles.miniLabel);
            }

            bool hasSim = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            bool hasFest = Application.isPlaying && FestivalPlayModeCommissioning.Active != null && FestivalPlayModeCommissioning.Active.Arthur != null;
            if (!hasSim && !hasFest)
            {
                EditorGUILayout.HelpBox("Enter Play Mode (main scene or 'Dream Machine/Commission 18y Arthur Festival (PlayMode)') to observe live telemetry.", MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            if (hasFest)
            {
                FestivalPlayModeCommissioning fest = FestivalPlayModeCommissioning.Active;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"S6.15 Continuous Embodied Festival [{fest.PhaseLabel}]", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"Ticks={fest.SimulationTicks} | Decisions={fest.DecisionsExecuted} | AmplifierRepaired={fest.AmplifierRepaired} (Unscripted)");
                    EditorGUILayout.LabelField($"Embodied PhysX (Arthur): GRF={fest.ArthurGroundReactionN:F1}N | Steps={fest.ArthurPhysicalSteps} | NativeDisp={fest.ArthurNativeDisplacementM:F3}m | ThresholdMet={fest.ArthurVerification?.NativePhysics?.MeetsUnsupportedWalkThreshold ?? false}");
                    EditorGUILayout.LabelField($"Scheduler: Speed={fest.Scheduler.EffectiveSpeedMultiplier:F2}/{fest.Scheduler.TargetSpeedMultiplier:F2}x | Thermal={fest.ThermalThrottleFactor:F2} | Backpressure={fest.Scheduler.BackpressureActive} | AllowGPU={fest.Scheduler.AllowAsyncGpuRenderNow}");
                    if (fest.ArthurVerification != null)
                        EditorGUILayout.LabelField($"Verification ({fest.ArthurVerification.PrimaryOrigin}, Passed={fest.ArthurVerification.Passed}): {fest.ArthurVerification.DiagnosticSummary}", EditorStyles.miniLabel);
                    if (fest.ArthurHistoryReport != null)
                        EditorGUILayout.LabelField($"History Composer: Age={fest.ArthurHistoryReport.ComposedAgeYears:F1}y | Prov={fest.ArthurHistoryReport.Provenances.Count} | LivedPreserved={fest.ArthurHistoryReport.PostComposeLivedRecords} | ArtifactsTransferred={fest.ArthurHistoryReport.TransferredArtifactIds.Count}", EditorStyles.miniLabel);
                    if (fest.Arthur?.ActiveDreamSession != null)
                        EditorGUILayout.LabelField($"Progressive Dream: {fest.Arthur.ActiveDreamSession.ConstructedFrames.Count}/{fest.Arthur.ActiveDreamSession.TargetFrameCount} frames (complete={fest.Arthur.ActiveDreamSession.IsComplete}, nextAvail={fest.Arthur.ActiveDreamSession.NextFrameAvailableAtMs}ms)", EditorStyles.miniLabel);
                }

                DrawAgentInspection(fest.Arthur, "Arthur (Mature 18y Festival)");
                if (fest.Alice != null)
                    DrawAgentInspection(fest.Alice, "Alice (Mature 18y Festival)");
                if (fest.NewbornControl != null)
                    DrawAgentInspection(fest.NewbornControl, "Matched Newborn Control (0 Lived)");
            }

            if (!hasSim)
            {
                EditorGUILayout.EndScrollView();
                return;
            }

            WorldSimulation sim = DreamMachineApp.Active.Simulation;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                CognitiveExecutionTelemetry ex = sim.ParallelExecutor.LastTelemetry;
                AdaptiveSimulationScheduler sc = sim.Scheduler;
                EditorGUILayout.LabelField("Adaptive Scheduler & Worker Telemetry (Read-Only)", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    $"TargetSpeed={sc.TargetSpeedMultiplier:F1}x | EffectiveSpeed={sc.EffectiveSpeedMultiplier:F1}x | Backpressure={sc.BackpressureActive} (Events={sc.BackpressureEventsCount}) | BioTimeUnaltered=True");
                EditorGUILayout.LabelField(
                    $"Workers={ex.EffectiveWorkers}/{ex.RequestedWorkers} ({ex.Mode}) | Wall={ex.WallMs:F3}ms | CPUUtil={ex.EstimatedCpuUtilization:P0} | QueuePressure={ex.QueuePressure:P0} | Throughput={ex.ThroughputPerSec:F1}/s");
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
            DrawAgentInspection(child.State, child.Spec.DisplayName);

            EditorGUILayout.EndScrollView();
        }

        static void DrawAgentInspection(AgentPersistentState st, string titleLabel)
        {
            if (st == null) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"Individual: {titleLabel} | AgeDays={st.Physiology?.AgeDays ?? 0f:F1} | Energy={st.Physiology?.Energy ?? 0f:F2} | Melatonin={st.Physiology?.Melatonin ?? 0f:F2} | WalkBest={st.Walker?.BestDistance ?? 0f:F3}", EditorStyles.boldLabel);

                int lived = st.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived);
                int recon = st.Library.All().Count(r => r.Origin == ExperienceOrigin.Reconstructed);
                int inh = st.Library.All().Count(r => r.Origin == ExperienceOrigin.Inherited);
                int atlasNodes = st.LinguisticAtlas?.Nodes.Count ?? 0;
                EditorGUILayout.LabelField($"Library III Provenance: Lived={lived} | Composed={recon} | Inherited={inh} | LinguisticAtlas={atlasNodes} nodes");
            }

            if (st.MentalCanvas != null)
            {
                SharedMentalCanvasReadOnlySnapshot snap = st.MentalCanvas.CaptureReadOnlySnapshot();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Shared Mental Canvas", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"Focus={snap.FocusSourceKind} | Entities={snap.EntityCount} | Relations={snap.RelationCount} | Frames={snap.TemporalFrameCount} | MeanUnc={snap.MeanUncertainty:F2}");
                    EditorGUILayout.LabelField($"Callosum Sync: Rep={snap.LastCallosumRepresentationId} | Completeness={snap.LastCallosumCompleteness:P0}");
                    for (int i = Math.Max(0, snap.Entities.Count - 6); i < snap.Entities.Count; i++)
                    {
                        var e = snap.Entities[i];
                        bool structured = e.Sensory != null && e.Sensory.HasStructuredContent;
                        EditorGUILayout.LabelField($"[{e.SourceKind}] {e.Label} @({e.X:F1},{e.Y:F1},{e.Z:F1}) sal={e.Salience:F2} unc={e.Uncertainty:F2} sensory={structured} prov={e.ProvenanceNote}", EditorStyles.miniLabel);
                    }
                }
            }

            if (st.ExperienceQueue != null)
            {
                ExperienceBufferReadOnlySnapshot qSnap = st.ExperienceQueue.CaptureReadOnlySnapshot();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Experience Buffer (Chronological Timeline & Priority Queue)", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"TimelineTotal={qSnap.TimelineCount} | Pending={qSnap.PendingCount} | DeferredOverflow={qSnap.DeferredOverflowCount} | Completed={qSnap.TotalCompleted} | Reactivated={qSnap.TotalReactivated}");
                    for (int i = 0; i < Math.Min(6, qSnap.RankedPendingQueue.Count); i++)
                    {
                        var q = qSnap.RankedPendingQueue[i];
                        EditorGUILayout.LabelField($"Prio={q.PriorityScore:F2} [{q.Kind}/{q.SourceKind}] t={q.TimestampMs}ms prog={q.ProcessingProgress:P0} : {q.Summary}", EditorStyles.miniLabel);
                    }
                }
            }

            if (st.Callosum != null)
            {
                CallosumReadOnlySnapshot cSnap = st.Callosum.CaptureReadOnlySnapshot();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"Callosum Queues ({cSnap.Profile})", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"S2W Depth={cSnap.S2WQueueDepth}/{cSnap.MaxQueueDepth} (cred={cSnap.AvailableS2WCredit:F1}) | W2S Depth={cSnap.W2SQueueDepth}/{cSnap.MaxQueueDepth} (cred={cSnap.AvailableW2SCredit:F1})");
                    EditorGUILayout.LabelField($"BackpressureDrops={cSnap.BackpressureDropCount} | PrematureBlocked={cSnap.BlockedPrematureAccessCount} | MSE={cSnap.ReconstructionMse:F4}");
                }
            }

            if (st.Dreams != null)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"Dream Archive ({st.Dreams.Episodes.Count} episodes)", EditorStyles.boldLabel);
                    int start = Math.Max(0, st.Dreams.Episodes.Count - 4);
                    for (int i = start; i < st.Dreams.Episodes.Count; i++)
                    {
                        var ep = st.Dreams.Episodes[i];
                        EditorGUILayout.LabelField($"Day {ep.Day} ({ep.RenderStatus}) | Media={ep.Media.Count} | {ep.ProceduralReconstructionSummary}", EditorStyles.miniLabel);
                    }
                }
            }
        }
    }
}
