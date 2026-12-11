using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Vision;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Complete read-only Unity Dream Observatory supporting:
    /// - Automatic Play Mode individual discovery & spool intake without manual JSON exports,
    /// - Real generated video playback via VideoPlayer + RenderTexture (pause, seek, speed, fullscreen, audio),
    /// - Generated image viewing and 16x12 procedural dream reconstruction fallback,
    /// - Honest local neural backend status, rendering errors, source memories, neural summaries, and waking verification.
    /// </summary>
    public sealed class DreamObservatoryWindow : EditorWindow
    {
        int _selectedMemberIdx;
        int _selectedEpisodeIdx;
        bool _inspectLive = true;
        bool _isPlaying = false;
        bool _fullscreenPreview = false;
        bool _observerAudioMuted = false;
        float _observerAudioVolume = 0.8f;
        float _playbackSpeed = 1f;
        float _seekProgress = 0f;
        double _lastTickTime;
        string _archiveFilePath = "";
        string _spoolDir = "";
        string _spoolScanStatus = "";
        AgentPersistentState _loadedArchivedState;
        string _loadError = "";
        Vector2 _timelineScroll, _detailScroll;

        Texture2D _proceduralTexture;
        Texture2D _imageTexture;
        RenderTexture _videoRt;
        GameObject _playerHost;
        VideoPlayer _videoPlayer;
        AudioSource _audioSource;
        string _loadedVideoEpisodeId = "";
        string _loadedVideoPath = "";
        string _loadedImageEpisodeId = "";
        string _cachedProceduralEpisodeId = "";

        [MenuItem("Dream Machine/Dream Observatory")]
        public static void Open() => GetWindow<DreamObservatoryWindow>("Dream Observatory");

        void OnEnable()
        {
            if (string.IsNullOrEmpty(_spoolDir))
                _spoolDir = Path.Combine(Application.persistentDataPath, "dream-spool");
        }

        void OnDisable()
        {
            ReleaseMediaResources();
        }

        void ReleaseMediaResources()
        {
            if (_videoPlayer != null)
            {
                _videoPlayer.Stop();
                _videoPlayer.targetTexture = null;
            }
            if (_playerHost != null)
            {
                DestroyImmediate(_playerHost);
                _playerHost = null;
                _videoPlayer = null;
                _audioSource = null;
            }
            if (_videoRt != null)
            {
                _videoRt.Release();
                DestroyImmediate(_videoRt);
                _videoRt = null;
            }
            if (_proceduralTexture != null)
            {
                DestroyImmediate(_proceduralTexture);
                _proceduralTexture = null;
            }
            if (_imageTexture != null)
            {
                DestroyImmediate(_imageTexture);
                _imageTexture = null;
            }
            _loadedVideoEpisodeId = "";
            _loadedVideoPath = "";
            _loadedImageEpisodeId = "";
            _cachedProceduralEpisodeId = "";
        }

        void Update()
        {
            if (_videoPlayer != null && !string.IsNullOrEmpty(_loadedVideoPath) && _videoPlayer.isPrepared && _videoPlayer.length > 0.05)
            {
                _videoPlayer.playbackSpeed = _playbackSpeed;
                if (_audioSource != null)
                {
                    _audioSource.mute = _observerAudioMuted;
                    _audioSource.volume = _observerAudioVolume;
                }
                if (_isPlaying && !_videoPlayer.isPlaying)
                    _videoPlayer.Play();
                else if (!_isPlaying && _videoPlayer.isPlaying)
                    _videoPlayer.Pause();

                if (_isPlaying)
                    _seekProgress = (float)(_videoPlayer.time / _videoPlayer.length);
                Repaint();
                return;
            }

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
                "Read-only boundary: inspecting dreams, scanning completed spools, or using video/audio playback controls never alters learner memory, sleep, weights, or simulation time.",
                MessageType.None);

            bool liveAvailable = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            if (liveAvailable)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _inspectLive = GUILayout.Toggle(_inspectLive, "Inspect Live Simulation (Play Mode)", "Button", GUILayout.Width(230));
                    _spoolDir = EditorGUILayout.TextField("Spool Dir", _spoolDir);
                    if (GUILayout.Button("Scan Completed Renders", GUILayout.Width(160)))
                    {
                        DreamMachineApp.Active.Simulation.ScanDreamSpoolDirectory(_spoolDir, out int attached, out int rejected);
                        _spoolScanStatus = $"Scanned spool: attached={attached}, rejected={rejected}";
                    }
                }
                string backendStatus = Directory.Exists(_spoolDir)
                    ? $"Spool directory active ({Directory.GetDirectories(_spoolDir).Length} folders). {_spoolScanStatus}"
                    : "Local neural video spool directory inactive (no generated external requests yet; procedural baseline preserved).";
                EditorGUILayout.LabelField("Local Backend Status", backendStatus, EditorStyles.miniLabel);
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
                        LoadSavedIndividualReadOnly(_archiveFilePath);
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
                    $"No recorded sleep dream episodes for {individualLabel} yet. Episodes populate automatically during sleep consolidation.",
                    MessageType.Info);
                return;
            }

            if (_selectedEpisodeIdx >= readOnlySnapshot.Episodes.Count)
                _selectedEpisodeIdx = readOnlySnapshot.Episodes.Count - 1;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (!_fullscreenPreview)
                {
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
                }

                DreamEpisodeRecord selected = readOnlySnapshot.Episodes[_selectedEpisodeIdx];
                _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);

                EditorGUILayout.LabelField($"Episode: {selected.EpisodeId}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Owner: {selected.OwnerAgentId} · Day {selected.Day} · Sleep #{selected.SleepEpisodeNumber} · Ms [{selected.StartTimestampMs}..{selected.EndTimestampMs}]");

                PrepareEpisodeMedia(selected);
                Texture activeDisplay = SelectDisplayTexture(out string activeMediaTag);
                if (activeDisplay != null)
                {
                    float targetW = _fullscreenPreview ? Math.Max(320f, position.width - 36f) : 340f;
                    float targetH = _fullscreenPreview ? Math.Max(220f, position.height - 230f) : 200f;
                    Rect previewRect = GUILayoutUtility.GetRect(targetW, targetH, GUILayout.ExpandWidth(_fullscreenPreview));
                    EditorGUI.DrawPreviewTexture(previewRect, activeDisplay, null, ScaleMode.ScaleToFit);
                }
                EditorGUILayout.LabelField("Active Playback Layer", activeMediaTag, EditorStyles.miniLabel);

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(_isPlaying ? "Pause" : "Play", GUILayout.Width(64)))
                    {
                        _isPlaying = !_isPlaying;
                        _lastTickTime = EditorApplication.timeSinceStartup;
                        if (_videoPlayer != null && !string.IsNullOrEmpty(_loadedVideoPath))
                        {
                            if (_isPlaying) _videoPlayer.Play();
                            else _videoPlayer.Pause();
                        }
                    }

                    float newSeek = EditorGUILayout.Slider("Seek", _seekProgress, 0f, 1f);
                    if (Math.Abs(newSeek - _seekProgress) > 0.002f)
                    {
                        _seekProgress = newSeek;
                        if (_videoPlayer != null && _videoPlayer.isPrepared && _videoPlayer.length > 0.05)
                            _videoPlayer.time = _seekProgress * _videoPlayer.length;
                    }

                    _playbackSpeed = EditorGUILayout.Slider("Speed", _playbackSpeed, 0.25f, 4f, GUILayout.Width(160));
                    _observerAudioMuted = GUILayout.Toggle(_observerAudioMuted, _observerAudioMuted ? "Obs Muted" : "Obs Audio", "Button", GUILayout.Width(80));
                    _fullscreenPreview = GUILayout.Toggle(_fullscreenPreview, _fullscreenPreview ? "Exit Fullscreen" : "Fullscreen", "Button", GUILayout.Width(100));
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Pipeline & Source Provenance", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Reconstruction", selected.ProceduralReconstructionSummary);
                    EditorGUILayout.LabelField("Input SHA-256", selected.InputChecksumSha256);
                    EditorGUILayout.LabelField("Status", selected.RenderStatus.ToString());
                    if (!string.IsNullOrEmpty(selected.RenderError))
                        EditorGUILayout.LabelField("Render Error", selected.RenderError);
                    EditorGUILayout.LabelField("Source Records", selected.SourceMemoryIds.Count > 0 ? string.Join(", ", selected.SourceMemoryIds) : "(none)");
                    EditorGUILayout.LabelField("L2 Recombinations", selected.LibraryTwoPossibilities.Count > 0 ? string.Join(", ", selected.LibraryTwoPossibilities) : "(none)");
                    EditorGUILayout.LabelField("Acoustic/Music", selected.AcousticOrMusicalFragments.Count > 0 ? string.Join(", ", selected.AcousticOrMusicalFragments) : "(none)");
                }

                if (selected.ConstructedFrames.Count > 0)
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUILayout.LabelField("Dream Timeline", EditorStyles.boldLabel);
                        foreach (DreamSequenceFrame frame in selected.ConstructedFrames)
                        {
                            double seconds = (frame.TimestampMs - selected.StartTimestampMs) / 1000.0;
                            EditorGUILayout.LabelField($"{seconds:0.00}s  {frame.NarrativeSummary}", EditorStyles.wordWrappedLabel);
                            if (frame.VisualEntities.Count > 0)
                                EditorGUILayout.LabelField("Entities", string.Join(", ", frame.VisualEntities));
                            if (frame.SourceMemoryIds.Count > 0)
                                EditorGUILayout.LabelField("Sources", string.Join(", ", frame.SourceMemoryIds));
                            if (frame.Approach is DreamApproach approach)
                                EditorGUILayout.LabelField(approach.Inspected ? "Inspected" : "Approaching",
                                    $"{approach.EntityId}  ·  position ({approach.ActorX:0.00}, {approach.ActorZ:0.00})");
                            if (frame.ImaginedVocalForm != 0)
                                EditorGUILayout.LabelField("Imagined vocal form", frame.ImaginedVocalForm.ToString());
                        }
                    }
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Neural Activity Summary", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Measurement Origin", selected.NeuralSummary.IsMeasured ? "Measured Wetware" : "No Live Wetware (Silicon Baseline)");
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

        void PrepareEpisodeMedia(DreamEpisodeRecord ep)
        {
            UpdateProceduralTexture(ep);

            string videoPath = "";
            string imagePath = "";
            for (int i = ep.Media.Count - 1; i >= 0; i--)
            {
                DreamMediaReference m = ep.Media[i];
                if (string.IsNullOrEmpty(m.RelativePath) || m.RelativePath.StartsWith("memory://", StringComparison.Ordinal))
                    continue;
                if (!File.Exists(m.RelativePath)) continue;

                if (string.IsNullOrEmpty(videoPath) && string.Equals(m.MediaKind, "video", StringComparison.OrdinalIgnoreCase))
                    videoPath = m.RelativePath;
                else if (string.IsNullOrEmpty(imagePath) && string.Equals(m.MediaKind, "image", StringComparison.OrdinalIgnoreCase))
                    imagePath = m.RelativePath;
            }

            if (_loadedVideoEpisodeId != ep.EpisodeId || _loadedVideoPath != videoPath)
            {
                _loadedVideoEpisodeId = ep.EpisodeId;
                _loadedVideoPath = videoPath;
                if (!string.IsNullOrEmpty(videoPath))
                    SetupVideoPlayer(videoPath);
                else if (_videoPlayer != null)
                    _videoPlayer.Stop();
            }

            if (_loadedImageEpisodeId != ep.EpisodeId)
            {
                _loadedImageEpisodeId = ep.EpisodeId;
                if (!string.IsNullOrEmpty(imagePath))
                {
                    if (_imageTexture == null)
                        _imageTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    _imageTexture.LoadImage(File.ReadAllBytes(imagePath));
                }
                else if (_imageTexture != null)
                {
                    DestroyImmediate(_imageTexture);
                    _imageTexture = null;
                }
            }
        }

        void SetupVideoPlayer(string videoPath)
        {
            if (_playerHost == null)
            {
                _playerHost = new GameObject("DreamObservatoryVideoHost") { hideFlags = HideFlags.HideAndDontSave };
                _audioSource = _playerHost.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _videoPlayer = _playerHost.AddComponent<VideoPlayer>();
                _videoPlayer.playOnAwake = false;
                _videoPlayer.isLooping = true;
                _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                _videoPlayer.SetTargetAudioSource(0, _audioSource);
            }
            if (_videoRt == null)
            {
                _videoRt = new RenderTexture(512, 288, 0, RenderTextureFormat.ARGB32);
                _videoRt.Create();
            }
            _videoPlayer.targetTexture = _videoRt;
            _videoPlayer.source = VideoSource.Url;
            _videoPlayer.url = new Uri(Path.GetFullPath(videoPath)).AbsoluteUri;
            _videoPlayer.Prepare();
            if (_isPlaying) _videoPlayer.Play();
        }

        Texture SelectDisplayTexture(out string activeMediaTag)
        {
            if (!string.IsNullOrEmpty(_loadedVideoPath) && _videoPlayer != null && _videoRt != null)
            {
                activeMediaTag = $"Generated Video ({Path.GetFileName(_loadedVideoPath)})" + (_videoPlayer.isPrepared ? "" : " [Preparing...]");
                return _videoRt;
            }
            if (_imageTexture != null)
            {
                activeMediaTag = "Generated Dream Image";
                return _imageTexture;
            }
            activeMediaTag = "16x12 Procedural Dream Reconstruction (No External Video Attached)";
            return _proceduralTexture;
        }

        void UpdateProceduralTexture(DreamEpisodeRecord ep)
        {
            if (ep == null || string.IsNullOrEmpty(ep.ProceduralRgbaBase64)) return;
            if (_proceduralTexture != null && _cachedProceduralEpisodeId == ep.EpisodeId) return;

            byte[] rgba = Convert.FromBase64String(ep.ProceduralRgbaBase64);
            if (rgba.Length != DreamRecombinator.DreamWidth * DreamRecombinator.DreamHeight * 4) return;

            if (_proceduralTexture == null)
            {
                _proceduralTexture = new Texture2D(DreamRecombinator.DreamWidth, DreamRecombinator.DreamHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            _proceduralTexture.LoadRawTextureData(rgba);
            _proceduralTexture.Apply(false, false);
            _cachedProceduralEpisodeId = ep.EpisodeId;
        }

        void LoadSavedIndividualReadOnly(string path)
        {
            _loadError = "";
            try
            {
                _loadedArchivedState = AgentPersistentState.FromJson(File.ReadAllText(path), beginNewSession: false);
            }
            catch (Exception ex)
            {
                _loadedArchivedState = null;
                _loadError = "Unable to load saved individual cleanly: " + ex.Message;
            }
        }
    }
}
