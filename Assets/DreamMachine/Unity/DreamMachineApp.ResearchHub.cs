using System;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Sim;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        ResearchHubPanel _hub;
        readonly PlayRateWindow _playRate = new PlayRateWindow();
        PlayRateReport _playRateReport;
        int _nativeStepsThisFrame;
        int _hubPerson;
        float _nextHubRefresh;
        int _presetIndex;
        bool _backendReachable;
        string _backendNote = "not probed";
        const string RenderProbeUrl = "http://127.0.0.1:8197";

        void BuildResearchHub()
        {
            var go = new GameObject("ResearchHub");
            _hub = go.AddComponent<ResearchHubPanel>();
            _hub.Build(_font);
            _hub.Closed = () => _hub.SetVisible(false);
            _hub.NextPerson = () =>
            {
                if (_sim == null || _sim.Children.Count == 0) return;
                _hubPerson = (_hubPerson + 1) % _sim.Children.Count;
                RefreshResearchHub();
            };
            _hub.Probe = ProbeRenderBackend;
            _hub.NextPreset = () =>
            {
                _presetIndex = (_presetIndex + 1) % DreamRenderPresets.Names.Length;
                RefreshResearchHub();
            };
            _hub.PageSelected = _ => RefreshResearchHub();
            _hub.QueryChanged = RefreshResearchHub;
        }

        void ToggleResearchHub()
        {
            if (_hub == null) return;
            _hub.SetVisible(!_hub.Visible);
            if (_hub.Visible) RefreshResearchHub();
        }

        void ProbeRenderBackend()
        {
            ComfyUiProbeResult probe = DreamMediaVerifier.ProbeLocalComfyUiStatus(RenderProbeUrl, 250);
            _backendReachable = probe.Reachable;
            _backendNote = probe.Reachable ? probe.DiagnosticMessage : "unavailable. " + probe.DiagnosticMessage;
            RefreshResearchHub();
        }

        void RefreshResearchHub()
        {
            if (_hub == null || !_hub.Visible || _sim == null) return;
            if (_sim.Children.Count == 0)
            {
                _hub.SetBody("Research hub", "No individuals in this world.");
                _hub.SetFeatureMap(null, 0, 0);
                return;
            }
            if (_hubPerson >= _sim.Children.Count) _hubPerson = 0;
            SimChild child = _sim.Children[_hubPerson];
            IndividualMindView mind = AgentInterfaceReader.Read(child.State, _sim.CoordinateMilliseconds);
            ContentImage image = DreamContentImage.From(mind);
            string preset = DreamRenderPresets.Names[_presetIndex];
            string page = string.IsNullOrEmpty(_hub.Page) ? "Dream" : _hub.Page;
            var outing = _sim.Skeleton != null ? _sim.Skeleton.Outing : null;
            string body = ResearchHubReadout.Page(page, mind, image, _playRateReport, preset, _backendReachable, _backendNote, _hub.Query, outing);
            string name = child.Spec != null ? child.Spec.DisplayName : mind.AgentId;
            _hub.SetBody(name + "  ·  " + page + "  ·  preset " + preset, body);
            if (image.HasVisualFeatures) _hub.SetFeatureMap(image.Rgba, image.Width, image.Height);
            else _hub.SetFeatureMap(null, 0, 0);
        }

        void ObservePlayRate(int worldTicks, float wallSeconds, bool scriptClock, bool budgetHit)
        {
            int queue = 0;
            int neural = 0;
            int renders = 0;
            for (int i = 0; i < _sim.Children.Count; i++)
            {
                AgentPersistentState state = _sim.Children[i].State;
                if (state == null) continue;
                if (state.ExperienceQueue != null) queue += state.ExperienceQueue.PendingQueue.Count;
                if (state.Callosum != null)
                {
                    queue += state.Callosum.InFlightCount;
                    neural += state.Callosum.TotalPacketsCompleted;
                }
                if (state.Dreams != null) renders += state.Dreams.PendingRequestCount;
            }
            string hardware = SystemInfo.graphicsDeviceName + " / " + SystemInfo.processorType;
            _playRateReport = _playRate.Observe(new PlayRateSample
            {
                WallSeconds = wallSeconds,
                WorldTicks = worldTicks,
                PhysicsSteps = scriptClock ? _nativeStepsThisFrame : 0,
                RequestedScale = _governor.TargetScale,
                Paused = _governor.Paused,
                FrameBudgetHit = budgetHit,
                NativeClock = scriptClock,
                SchedulerBackpressure = _sim.Scheduler != null && _sim.Scheduler.BackpressureActive,
                QueueDepth = queue,
                PendingDreamRenders = renders,
                NeuralPacketsCompleted = neural,
                ManagedBytes = GC.GetTotalMemory(false),
                HardwareNote = hardware
            });
            _ticksPerSec = _playRateReport.WorldTicksPerSecond;
            if (!_governor.Paused)
                _achieved = Mathf.Lerp(_achieved, _playRateReport.AchievedScale, 1f - Mathf.Exp(-6f * Mathf.Max(0.0001f, wallSeconds)));
        }

        string ImageryLine(AgentPersistentState state)
        {
            if (state == null) return "Recalled imagery: missing individual.";
            IndividualMindView mind = AgentInterfaceReader.Read(state, _sim != null ? _sim.CoordinateMilliseconds : 0L);
            ContentImage image = DreamContentImage.From(mind);
            if (!image.HasVisualFeatures)
                return "Recalled imagery: missing visual-features. No picture is drawn. " + image.Note;
            return "Recalled imagery: " + image.Note + " Open Research hub to see the feature map.";
        }
    }
}
