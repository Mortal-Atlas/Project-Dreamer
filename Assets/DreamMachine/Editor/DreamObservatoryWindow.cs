using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Vision;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Permanent read-only Unity Dream Observatory for browsing individual dream timelines,
    /// procedural reconstructions, neural media attachments, neural measurements, and waking verification
    /// without mutating learner memory, sleep, or simulation time.
    /// </summary>
    public sealed class DreamObservatoryWindow : EditorWindow
    {
        int _selectedMemberIdx;
        int _selectedEpisodeIdx;
        bool _inspectLive = true;
        bool _isPlaying = false;
        float _playbackSpeed = 1f;
        float _seekProgress = 0f;
        double _lastTickTime;
        string _archiveFilePath = "";
        AgentPersistentState _loadedArchivedState;
        string _loadError = "";
        Vector2 _timelineScroll, _detailScroll;
        Texture2D _previewTexture;
        string _cachedPreviewEpisodeId = "";

        [MenuItem("Dream Machine/Dream Observatory")]
        public static void Open() => GetWindow<DreamObservatoryWindow>("Dream Observatory");

        void OnDisable()
        {
            if (_previewTexture != null)
            {
                DestroyImmediate(_previewTexture);
                _previewTexture = null;
            }
        }

        void Update()
        {
            if (!_isPlaying) return;
            double now = EditorApplication.timeSinceStartup;
            double dt = Math.Max(0.0, now - _lastTickTime);
            _lastTickTime = now;
            _seekProgress += (float)(dt * _playbackSpeed * 0.25);
            if (_seekProgress > 1f) _seekProgress -= 1f;
            Repaint();
        }

        void OnInspectorUpdate()
        {
            if (Application.isPlaying && _inspectLive) Repaint();
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Read-Only Individual Dream Observatory", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Read-only boundary: inspecting dreams, playback controls, or timelines never alters learner memory, sleep, neural weights, or simulation time.",
                MessageType.None);

            bool liveAvailable = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            if (liveAvailable)
            {
                _inspectLive = GUILayout.Toggle(_inspectLive, "Inspect Live Simulation (Play Mode)", "Button");
            }
            else
            {
                _inspectLive = false;
            }

            DreamArchive readOnlySnapshot = null;
            string individualLabel = "(none)";

            if (_inspectLive && liveAvailable)
            {
                WorldSimulation sim = DreamMachineApp.Active.Simulation;
                var children = sim.Children;
                if (children.Count == 0)
                {
                    EditorGUILayout.HelpBox("No learners active in current simulation.", MessageType.Info);
                    return;
                }

                string[] names = new string[children.Count];
                for (int i = 0; i < children.Count; i++)
                    names[i] = $"{children[i].Spec.DisplayName} ({children[i].Spec.Id})";
                if (_selectedMemberIdx >= children.Count) _selectedMemberIdx = 0;

                _selectedMemberIdx = GUILayout.Toolbar(_selectedMemberIdx, names);
                SimChild child = children[_selectedMemberIdx];
                individualLabel = names[_selectedMemberIdx];

                if (child.State != null && child.State.Dreams != null)
                    readOnlySnapshot = child.State.Dreams.CaptureReadOnlySnapshot();
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _archiveFilePath = EditorGUILayout.TextField("Saved Agent JSON", _archiveFilePath);
                    if (GUILayout.Button("Browse...", GUILayout.Width(80)))
                    {
                        string chosen = EditorUtility.OpenFilePanel("Select Saved Individual JSON", Application.persistentDataPath, "json");
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            _archiveFilePath = chosen;
                            LoadSavedIndividualReadOnly(chosen);
                        }
                    }
                    if (GUILayout.Button("Reload", GUILayout.Width(65)) && !string.IsNullOrEmpty(_archiveFilePath))
                    {
                        LoadSavedIndividualReadOnly(_archiveFilePath);
                    }
                }

                if (!string.IsNullOrEmpty(_loadError))
                    EditorGUILayout.HelpBox(_loadError, MessageType.Warning);

                if (_loadedArchivedState != null)
                {
                    individualLabel = $"{_loadedArchivedState.DisplayName} ({_loadedArchivedState.AgentId})";
                    if (_loadedArchivedState.Dreams != null)
                        readOnlySnapshot = _loadedArchivedState.Dreams.CaptureReadOnlySnapshot();
                }
            }

            if (readOnlySnapshot == null || readOnlySnapshot.Episodes.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    $"No recorded sleep dream episodes for {individualLabel} yet. Episodes appear here once a sleep/dream consolidation step records a DreamArchive entry.",
                    MessageType.Info);
                return;
            }

            if (_selectedEpisodeIdx >= readOnlySnapshot.Episodes.Count)
                _selectedEpisodeIdx = readOnlySnapshot.Episodes.Count - 1;

            using (new EditorGUILayout.HorizontalScope())
            {
                // Left column: chronological timeline
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(240)))
                {
                    EditorGUILayout.LabelField($"Dream Timeline ({readOnlySnapshot.Episodes.Count})", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"Queued: {readOnlySnapshot.PendingRequestCount}/{readOnlySnapshot.MaxPendingRenderRequests} · Used: {readOnlySnapshot.TotalStoredMediaBytes / 1024} KB");
                    _timelineScroll = EditorGUILayout.BeginScrollView(_timelineScroll);
                    for (int i = 0; i < readOnlySnapshot.Episodes.Count; i++)
                    {
                        DreamEpisodeRecord ep = readOnlySnapshot.Episodes[i];
                        string verifyTag = !ep.WakingVerificationRun ? "unverified" : (ep.WakingVerificationAgreed ? "agreed" : "null/div");
                        string label = $"Day {ep.Day} · #{ep.SleepEpisodeNumber} [{ep.RenderStatus}] ({verifyTag})";
                        GUIStyle style = i == _selectedEpisodeIdx ? EditorStyles.toolbarButton : GUI.skin.button;
                        if (GUILayout.Button(label, style))
                            _selectedEpisodeIdx = i;
                    }
                    EditorGUILayout.EndScrollView();
                }

                // Right column: episode playback, procedural reconstruction, media, neural activity & waking influence
                DreamEpisodeRecord selected = readOnlySnapshot.Episodes[_selectedEpisodeIdx];
                _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);

                EditorGUILayout.LabelField($"Episode: {selected.EpisodeId}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Owner: {selected.OwnerAgentId} · Day {selected.Day} · Sleep #{selected.SleepEpisodeNumber} · Ms [{selected.StartTimestampMs}..{selected.EndTimestampMs}]");

                // Procedural 16x12 reconstruction + playback controls
                UpdatePreviewTexture(selected);
                if (_previewTexture != null)
                {
                    Rect previewRect = GUILayoutUtility.GetRect(256, 192, GUILayout.ExpandWidth(false));
                    EditorGUI.DrawPreviewTexture(previewRect, _previewTexture, null, ScaleMode.ScaleToFit);
                }

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(_isPlaying ? "Pause" : "Play", GUILayout.Width(64)))
                    {
                        _isPlaying = !_isPlaying;
                        _lastTickTime = EditorApplication.timeSinceStartup;
                    }
                    _seekProgress = EditorGUILayout.Slider("Seek", _seekProgress, 0f, 1f);
                    _playbackSpeed = EditorGUILayout.Slider("Speed", _playbackSpeed, 0.25f, 4f, GUILayout.Width(170));
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Pipeline & Source Provenance", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Reconstruction", selected.ProceduralReconstructionSummary);
                    EditorGUILayout.LabelField("Input SHA-256", selected.InputChecksumSha256);
                    EditorGUILayout.LabelField("Status", selected.RenderStatus.ToString());
                    if (!string.IsNullOrEmpty(selected.RenderError))
                        EditorGUILayout.LabelField("Error", selected.RenderError);
                    EditorGUILayout.LabelField("L3 Sources", selected.SourceMemoryIds.Count > 0 ? string.Join(", ", selected.SourceMemoryIds) : "(none)");
                    EditorGUILayout.LabelField("L2 Recombinations", selected.LibraryTwoPossibilities.Count > 0 ? string.Join(", ", selected.LibraryTwoPossibilities) : "(none)");
                    EditorGUILayout.LabelField("Acoustic/Music", selected.AcousticOrMusicalFragments.Count > 0 ? string.Join(", ", selected.AcousticOrMusicalFragments) : "(none)");
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Neural Activity Summary", EditorStyles.boldLabel);
                    string originTag = selected.NeuralSummary.IsMeasured ? "Measured Wetware" : "No Live Wetware (Silicon Baseline)";
                    EditorGUILayout.LabelField("Measurement Origin", originTag);
                    EditorGUILayout.LabelField("Backend", selected.NeuralSummary.BackendKind);
                    EditorGUILayout.LabelField("Recorded Spikes / Rate", $"{selected.NeuralSummary.WetwareSpikes} spikes · mean rate {selected.NeuralSummary.MeanPopulationRate:F4}");
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"Attached Media ({selected.Media.Count})", EditorStyles.boldLabel);
                    for (int m = 0; m < selected.Media.Count; m++)
                    {
                        DreamMediaReference med = selected.Media[m];
                        EditorGUILayout.LabelField($"{med.MediaKind} [{med.BackendName} {med.ModelVersion}] seed={med.GenerationSeed} ({med.ByteSize} B)");
                        EditorGUILayout.LabelField("Path / SHA", $"{med.RelativePath} · sha={med.ContentSha256}");
                    }
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Waking Verification & Influence", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Verified", selected.WakingVerificationRun ? (selected.WakingVerificationAgreed ? "Yes (Agreed)" : "Yes (Null / Contradicted)") : "Pending waking test");
                    if (!string.IsNullOrEmpty(selected.WakingInfluenceSummary))
                        EditorGUILayout.LabelField("Summary", selected.WakingInfluenceSummary);
                }

                EditorGUILayout.EndScrollView();
            }
        }

        void LoadSavedIndividualReadOnly(string path)
        {
            _loadError = "";
            try
            {
                // beginNewSession: false strictly prevents incrementing Generation on read-only inspection!
                string json = File.ReadAllText(path);
                _loadedArchivedState = AgentPersistentState.FromJson(json, beginNewSession: false);
            }
            catch (Exception ex)
            {
                _loadedArchivedState = null;
                _loadError = "Unable to load saved individual cleanly: " + ex.Message;
            }
        }

        void UpdatePreviewTexture(DreamEpisodeRecord ep)
        {
            if (ep == null || string.IsNullOrEmpty(ep.ProceduralRgbaBase64)) return;
            if (_previewTexture != null && _cachedPreviewEpisodeId == ep.EpisodeId) return;

            byte[] rgba = Convert.FromBase64String(ep.ProceduralRgbaBase64);
            if (rgba.Length != DreamRecombinator.DreamWidth * DreamRecombinator.DreamHeight * 4) return;

            if (_previewTexture == null)
            {
                _previewTexture = new Texture2D(DreamRecombinator.DreamWidth, DreamRecombinator.DreamHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            _previewTexture.LoadRawTextureData(rgba);
            _previewTexture.Apply(false, false);
            _cachedPreviewEpisodeId = ep.EpisodeId;
        }
    }
}
