using System;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Vision;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Nine-channel Visual Perception Observatory inspecting natural eye cameras,
    /// stereo disparity, diagnostic Object-ID segmentation, recalled sensory keyframes,
    /// SharedMentalCanvas internal visual imagery, internal reconstructed dreams,
    /// and external ComfyUI/LTX visualization separately, plus visual/nighttime pacing controls.
    /// </summary>
    public sealed class VisualPerceptionObservatoryWindow : EditorWindow
    {
        Vector2 _scroll;
        ObservatoryChannel _selected = ObservatoryChannel.LeftEye;
        bool _showAllNine = true;
        float _customNightSeconds = 300f;

        [MenuItem("Dream Machine/Visual Perception Observatory")]
        public static void Open() => GetWindow<VisualPerceptionObservatoryWindow>("Visual Observatory");

        void OnInspectorUpdate()
        {
            if (Application.isPlaying) Repaint();
        }

        void OnGUI()
        {
            DreamMachineApp app = DreamMachineApp.Active;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("Project Dreamer — Visual Perception & Sleep Observatory", EditorStyles.boldLabel);
            if (!Application.isPlaying || app == null || app.Simulation == null)
            {
                EditorGUILayout.HelpBox(
                    "Enter PlayMode with DreamMachine loaded to inspect live eye cameras, visual keyframe memory, " +
                    "visual performance governance, and independent daytime/nighttime sleep pacing.",
                    MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            DrawVisualControls(app);
            EditorGUILayout.Space(6f);
            DrawNightPacingControls(app);
            EditorGUILayout.Space(6f);
            DrawObservatoryChannels(app);

            EditorGUILayout.EndScrollView();
        }

        static void DrawVisualControls(DreamMachineApp app)
        {
            EditorGUILayout.LabelField("Visual Perception Pipeline", EditorStyles.boldLabel);
            VisualPerceptionSettings settings = app.VisualSettings;
            VisualPerformanceGovernor gov = app.VisualGovernor;

            var reqProfile = (VisualQualityProfile)EditorGUILayout.EnumPopup("Quality Profile", settings.RequestedProfile);
            if (reqProfile != settings.RequestedProfile)
                app.SetVisualQualityProfile(reqProfile);

            float reqInterval = EditorGUILayout.Slider(
                "Sampling Interval (s)",
                settings.RequestedSamplingIntervalSeconds,
                settings.MinSamplingIntervalSeconds,
                settings.MaxSamplingIntervalSeconds);
            if (Math.Abs(reqInterval - settings.RequestedSamplingIntervalSeconds) > 0.005f)
                app.SetVisualSamplingInterval(reqInterval);

            settings.AutoPerformanceProtection = EditorGUILayout.Toggle("Auto Performance Protection", settings.AutoPerformanceProtection);
            settings.ReduceDuringLtxGeneration = EditorGUILayout.Toggle("Conserve GPU During LTX", settings.ReduceDuringLtxGeneration);
            settings.PauseEyeCaptureDuringSleep = EditorGUILayout.Toggle("Reduce Eye Cameras When Asleep", settings.PauseEyeCaptureDuringSleep);

            VisualQualityProfiles.Dimensions(gov.EffectiveProfile, out int ew, out int eh);
            string summary =
                $"Effective: {gov.EffectiveProfile} ({ew}x{eh})  Interval: {gov.EffectiveSamplingIntervalSeconds:F2}s\n" +
                $"Degraded: {gov.AdaptiveDegraded} (count={gov.AdaptiveDegradationCount})  SleepConserve: {gov.SleepReducedRendering}\n" +
                $"Reason: {gov.DegradationReason}\n" +
                $"CamRender: {gov.LastCameraRenderMs:F2} ms  WallFrame: {gov.LastWallFrameMs:F1} ms";
            EditorGUILayout.HelpBox(summary, gov.AdaptiveDegraded ? MessageType.Warning : MessageType.None);
        }

        void DrawNightPacingControls(DreamMachineApp app)
        {
            EditorGUILayout.LabelField("Independent Day / Night Pacing", EditorStyles.boldLabel);
            NightProcessingTelemetry telemetry = app.GetNightTelemetry();
            if (telemetry == null) return;

            NightPacingMode mode = (NightPacingMode)EditorGUILayout.EnumPopup("Night Pacing Mode", telemetry.Mode);
            if (mode == NightPacingMode.Custom)
            {
                _customNightSeconds = EditorGUILayout.Slider("Custom Night Duration (s)", _customNightSeconds, 16f, 1800f);
                if (GUILayout.Button("Apply Custom Night Duration"))
                    app.SetNightPacingMode(NightPacingMode.Custom, _customNightSeconds);
            }
            else if (mode != telemetry.Mode)
            {
                app.SetNightPacingMode(mode);
            }

            string nightInfo =
                $"Day #{telemetry.DayIndex + 1}  Phase: {(telemetry.IsNight ? "NIGHT (Active Sleep Processing)" : "DAY (Awake)")}\n" +
                $"Day Duration: {telemetry.ConfiguredDaySeconds:F0}s  Night Base: {telemetry.ConfiguredNightSeconds:F0}s  Max: {telemetry.MaxNightSeconds:F0}s\n" +
                $"Sleep Elapsed: {telemetry.ElapsedNightSeconds:F1}s  Remaining: {telemetry.RemainingNightSeconds:F1}s  " +
                $"Cognition: {telemetry.CognitiveProgress * 100f:F0}%  Complete: {telemetry.InternalProcessingComplete}\n" +
                $"Consolidation: {telemetry.ConsolidationCompletedThisNight}  Plasticity: {telemetry.ActivePlasticitySteps}  " +
                $"Replay: {telemetry.ExperienceReplaySteps}  DreamFrames: {telemetry.DreamFramesCompleted}/{telemetry.DreamFramesTarget}\n" +
                $"External ComfyUI/LTX Queue Active: {telemetry.ExternalRenderQueueActive} (never blocks waking)";
            EditorGUILayout.HelpBox(nightInfo, MessageType.None);
        }

        void DrawObservatoryChannels(DreamMachineApp app)
        {
            EditorGUILayout.LabelField("9-Channel Visual Observatory", EditorStyles.boldLabel);
            _showAllNine = EditorGUILayout.Toggle("Show All 9 Channels Grid", _showAllNine);

            if (!_showAllNine)
            {
                _selected = (ObservatoryChannel)EditorGUILayout.EnumPopup("Channel", _selected);
                DrawSingleChannel(app, _selected, 480f, 270f);
                return;
            }

            for (int row = 0; row < 3; row++)
            {
                EditorGUILayout.BeginHorizontal();
                for (int col = 0; col < 3; col++)
                {
                    ObservatoryChannel ch = (ObservatoryChannel)(row * 3 + col);
                    EditorGUILayout.BeginVertical("box");
                    DrawSingleChannel(app, ch, 260f, 146f);
                    EditorGUILayout.EndVertical();
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        static void DrawSingleChannel(DreamMachineApp app, ObservatoryChannel channel, float width, float height)
        {
            EditorGUILayout.LabelField(ChannelLabel(channel), EditorStyles.miniBoldLabel);
            Texture tex = app.GetObservatoryChannelTexture(channel);
            Rect rect = GUILayoutUtility.GetRect(width, height, GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
            if (tex != null)
            {
                EditorGUI.DrawPreviewTexture(rect, tex, null, ScaleMode.ScaleToFit);
                EditorGUILayout.LabelField($"{tex.width}x{tex.height}  Filter={tex.filterMode}", EditorStyles.miniLabel);
            }
            else
            {
                EditorGUI.DrawRect(rect, new Color(0.14f, 0.15f, 0.18f, 1f));
                string msg = channel == ObservatoryChannel.ExternalLtxDream
                    ? "External LTX clip (Research Hub / VideoPlayer)"
                    : "No frame captured yet";
                EditorGUI.LabelField(rect, msg, EditorStyles.centeredGreyMiniLabel);
            }
        }

        static string ChannelLabel(ObservatoryChannel ch) => ch switch
        {
            ObservatoryChannel.LeftEye => "1. Left Eye (Natural RGB, Bilinear)",
            ObservatoryChannel.RightEye => "2. Right Eye (Natural RGB, Bilinear)",
            ObservatoryChannel.BinocularStereo => "3. Binocular Stereo (L|R)",
            ObservatoryChannel.ObjectId => "4. Diagnostic Object-ID (Point, Non-Cognitive)",
            ObservatoryChannel.DepthMap => "5. Disparity / Depth Map",
            ObservatoryChannel.RecalledKeyframe => "6. Recalled Sensory Keyframe (Lib III)",
            ObservatoryChannel.ImaginedCanvas => "7. Imagined SharedMentalCanvas",
            ObservatoryChannel.InternalDream => "8. Internal Reconstructed Dream",
            ObservatoryChannel.ExternalLtxDream => "9. External ComfyUI/LTX Visualization",
            _ => ch.ToString()
        };
    }
}
