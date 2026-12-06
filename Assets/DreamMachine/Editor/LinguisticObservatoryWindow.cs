using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Permanent read-only Unity Linguistic Observatory inspecting each individual's
    /// PersonalLinguisticAtlas (8D embedding projected to navigable 3D word cloud),
    /// learned PinkTrombone pronunciation history, multimodal meanings, and revisions
    /// without mutating learner cognition.
    /// </summary>
    public sealed class LinguisticObservatoryWindow : EditorWindow
    {
        int _selectedChildIdx;
        AtlasVisualizationMetric _metric = AtlasVisualizationMetric.Comprehension;
        float _yaw = 0.45f;
        float _pitch = 0.25f;
        float _zoom = 1.0f;
        string _selectedNodeId = "";
        string _auditionSummary = "";
        string _archiveFilePath = "";
        string _compareFilePath = "";
        AgentPersistentState _loadedState;
        AgentPersistentState _compareState;
        string _loadError = "";
        Vector2 _inspectorScroll;

        [MenuItem("Dream Machine/Linguistic Observatory")]
        public static void Open() => GetWindow<LinguisticObservatoryWindow>("Linguistic Observatory");

        void OnInspectorUpdate()
        {
            if (Application.isPlaying) Repaint();
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Read-Only Personal Linguistic Observatory", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Read-only observatory: rotating the 3D word cloud, changing metric scaling, inspecting meanings, or auditioning learned vocal productions never alters learner cognition.",
                MessageType.None);

            PersonalLinguisticAtlas atlas = null;
            PersonalLinguisticAtlas compareAtlas = null;
            VocalDevelopmentState vocalState = null;
            long nowMs = 0L;

            bool liveAvailable = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            if (liveAvailable)
            {
                WorldSimulation sim = DreamMachineApp.Active.Simulation;
                var children = sim.Children;
                if (children.Count > 0)
                {
                    string[] labels = new string[children.Count];
                    for (int i = 0; i < children.Count; i++)
                        labels[i] = $"{children[i].Spec.DisplayName} ({children[i].Spec.Id})";
                    if (_selectedChildIdx >= children.Count) _selectedChildIdx = 0;
                    _selectedChildIdx = GUILayout.Toolbar(_selectedChildIdx, labels);
                    SimChild child = children[_selectedChildIdx];
                    nowMs = sim.TickCount * 50L;
                    if (child.State != null)
                    {
                        if (child.State.LinguisticAtlas != null)
                            atlas = child.State.LinguisticAtlas.CaptureReadOnlySnapshot();
                        vocalState = child.State.VocalDevelopment;
                    }
                    if (children.Count > 1)
                    {
                        int peerIdx = (_selectedChildIdx + 1) % children.Count;
                        if (children[peerIdx].State?.LinguisticAtlas != null)
                            compareAtlas = children[peerIdx].State.LinguisticAtlas.CaptureReadOnlySnapshot();
                    }
                }
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _archiveFilePath = EditorGUILayout.TextField("Individual JSON", _archiveFilePath);
                    if (GUILayout.Button("Browse...", GUILayout.Width(75)))
                    {
                        string path = EditorUtility.OpenFilePanel("Select Saved Individual JSON", Application.persistentDataPath, "json");
                        if (!string.IsNullOrEmpty(path))
                        {
                            _archiveFilePath = path;
                            _loadedState = LoadReadOnly(path);
                        }
                    }
                }
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _compareFilePath = EditorGUILayout.TextField("Compare JSON", _compareFilePath);
                    if (GUILayout.Button("Browse...", GUILayout.Width(75)))
                    {
                        string path = EditorUtility.OpenFilePanel("Select Comparison Individual JSON", Application.persistentDataPath, "json");
                        if (!string.IsNullOrEmpty(path))
                        {
                            _compareFilePath = path;
                            _compareState = LoadReadOnly(path);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(_loadError))
                    EditorGUILayout.HelpBox(_loadError, MessageType.Warning);

                if (_loadedState != null)
                {
                    atlas = _loadedState.LinguisticAtlas?.CaptureReadOnlySnapshot();
                    vocalState = _loadedState.VocalDevelopment;
                }
                if (_compareState != null)
                {
                    compareAtlas = _compareState.LinguisticAtlas?.CaptureReadOnlySnapshot();
                }
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                _metric = (AtlasVisualizationMetric)EditorGUILayout.EnumPopup("Node Size Metric", _metric, GUILayout.Width(280));
                _zoom = EditorGUILayout.Slider("Zoom", _zoom, 0.4f, 2.5f, GUILayout.Width(200));
                if (GUILayout.Button("Reset View", GUILayout.Width(85)))
                {
                    _yaw = 0.45f;
                    _pitch = 0.25f;
                    _zoom = 1.0f;
                }
            }

            if (atlas == null || atlas.Nodes.Count == 0)
            {
                EditorGUILayout.HelpBox("No PersonalLinguisticAtlas nodes recorded for this individual yet.", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                // Left: Interactive 3D projected word cloud canvas
                Rect cloudRect = GUILayoutUtility.GetRect(360, 320, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                DrawInteractive3DCloud(cloudRect, atlas, nowMs);

                // Right: Selected word details, pronunciation audition, meanings & individual comparison
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(310)))
                {
                    _inspectorScroll = EditorGUILayout.BeginScrollView(_inspectorScroll);
                    EditorGUILayout.LabelField($"Individual: {atlas.OwnerAgentId} ({atlas.Nodes.Count} units)", EditorStyles.boldLabel);
                    if (vocalState != null)
                        EditorGUILayout.LabelField($"Vocal Stage: {vocalState.CurrentStage} · Repertoire: {vocalState.Repertoire.Count}");

                    if (compareAtlas != null)
                    {
                        int shared = atlas.Nodes.Keys.Count(k => compareAtlas.Nodes.ContainsKey(k));
                        EditorGUILayout.LabelField($"Comparison vs {compareAtlas.OwnerAgentId}: {shared} shared / {atlas.Nodes.Count} vs {compareAtlas.Nodes.Count} total");
                    }

                    if (!string.IsNullOrEmpty(_selectedNodeId) && atlas.Nodes.TryGetValue(_selectedNodeId, out LinguisticAtlasNode node))
                    {
                        EditorGUILayout.Space(4);
                        EditorGUILayout.LabelField($"{node.Label} [{node.Kind}]", EditorStyles.boldLabel);
                        EditorGUILayout.LabelField($"Usage: {node.UsageFrequency} · Comprehension: {node.Comprehension:F2}");
                        EditorGUILayout.LabelField($"Pronunciation: {node.PronunciationQuality:F2} · Conf: {node.Confidence:F2} · Unc: {node.Uncertainty:F2}");
                        EditorGUILayout.LabelField($"Origin: {node.LearningProvenance} · Associations: {node.Associations.Count}");

                        if (vocalState != null && !string.IsNullOrEmpty(node.LearnedArticulationKey) &&
                            vocalState.Repertoire.TryGetValue(node.LearnedArticulationKey, out LearnedArticulation art))
                        {
                            if (GUILayout.Button("Audition Learned Production (PinkTrombone)"))
                            {
                                var synth = new VoiceSynth(22050);
                                var buf = new float[2048];
                                AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(synth, art.LearnedMotorParams, buf);
                                _auditionSummary = $"Rendered F0={sig.PitchHz:F1}Hz RMS={sig.RmsLoudness:F3} Nasal={sig.NasalBalance:F2} Sim={art.BestAcousticSimilarity:F2}";
                            }
                        }
                        if (!string.IsNullOrEmpty(_auditionSummary))
                            EditorGUILayout.HelpBox(_auditionSummary, MessageType.None);

                        EditorGUILayout.LabelField("Meanings & Revisions:", EditorStyles.boldLabel);
                        foreach (MeaningHypothesis m in node.Meanings)
                        {
                            string tag = m.Contradicted ? "[CONTRADICTED/REVISED]" : (m.Revised ? "[REVISED]" : "[ACTIVE]");
                            EditorGUILayout.LabelField($"- {tag} {m.MeaningKey} ({m.ContextTag}) w={m.SupportWeight:F2} [{m.MultimodalCueSummary}]", EditorStyles.wordWrappedMiniLabel);
                        }

                        if (node.PronunciationHistory.Count > 0)
                        {
                            EditorGUILayout.LabelField("Pronunciation History:", EditorStyles.boldLabel);
                            for (int i = Math.Max(0, node.PronunciationHistory.Count - 5); i < node.PronunciationHistory.Count; i++)
                                EditorGUILayout.LabelField(node.PronunciationHistory[i], EditorStyles.miniLabel);
                        }
                    }
                    else
                    {
                        EditorGUILayout.LabelField("Click any node in the 3D cloud to inspect details.");
                    }

                    if (atlas.DevelopmentalSnapshots.Count > 0)
                    {
                        EditorGUILayout.Space(4);
                        EditorGUILayout.LabelField("Developmental Snapshots:", EditorStyles.boldLabel);
                        foreach (string snap in atlas.DevelopmentalSnapshots)
                            EditorGUILayout.LabelField(snap, EditorStyles.miniLabel);
                    }
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        void DrawInteractive3DCloud(Rect rect, PersonalLinguisticAtlas atlas, long nowMs)
        {
            EditorGUI.DrawRect(rect, new Color(0.11f, 0.13f, 0.17f, 1f));
            Event e = Event.current;
            if (e.type == EventType.MouseDrag && rect.Contains(e.mousePosition))
            {
                _yaw += e.delta.x * 0.01f;
                _pitch = Mathf.Clamp(_pitch + e.delta.y * 0.01f, -1.4f, 1.4f);
                e.Use();
                Repaint();
            }

            Vector2 center = rect.center;
            float scale = Math.Min(rect.width, rect.height) * 0.34f * _zoom;
            float cosY = Mathf.Cos(_yaw), sinY = Mathf.Sin(_yaw);
            float cosP = Mathf.Cos(_pitch), sinP = Mathf.Sin(_pitch);

            var screenPos = new Dictionary<string, Vector2>(atlas.Nodes.Count);
            var depthMap = new Dictionary<string, float>(atlas.Nodes.Count);
            foreach (LinguisticAtlasNode node in atlas.Nodes.Values)
            {
                float x1 = node.ProjectedX * cosY - node.ProjectedZ * sinY;
                float z1 = node.ProjectedX * sinY + node.ProjectedZ * cosY;
                float y2 = node.ProjectedY * cosP - z1 * sinP;
                float z2 = node.ProjectedY * sinP + z1 * cosP;
                float persp = 1.6f / Math.Max(0.45f, 2.2f - z2 * 0.35f);
                screenPos[node.Id] = center + new Vector2(x1 * scale * persp, -y2 * scale * persp);
                depthMap[node.Id] = z2;
            }

            Handles.BeginGUI();
            Handles.color = new Color(0.45f, 0.65f, 0.85f, 0.35f);
            foreach (LinguisticAtlasNode node in atlas.Nodes.Values)
            {
                if (!screenPos.TryGetValue(node.Id, out Vector2 a)) continue;
                foreach (KeyValuePair<string, float> edge in node.Associations)
                {
                    if (string.CompareOrdinal(node.Id, edge.Key) < 0 && screenPos.TryGetValue(edge.Key, out Vector2 b))
                        Handles.DrawLine(a, b);
                }
            }
            Handles.EndGUI();

            foreach (LinguisticAtlasNode node in atlas.Nodes.Values.OrderBy(n => depthMap[n.Id]))
            {
                Vector2 p = screenPos[node.Id];
                float metricVal = PersonalLinguisticAtlas.MetricValue(node, _metric, nowMs);
                float radius = Mathf.Lerp(6f, 18f, metricVal);
                bool selected = node.Id == _selectedNodeId;
                Color col = selected
                    ? new Color(1.0f, 0.82f, 0.25f, 1f)
                    : Color.Lerp(new Color(0.30f, 0.55f, 0.88f, 0.9f), new Color(0.25f, 0.88f, 0.62f, 0.95f), node.Comprehension);

                Rect nodeRect = new Rect(p.x - radius, p.y - radius, radius * 2f, radius * 2f);
                EditorGUI.DrawRect(nodeRect, col);
                GUI.Label(new Rect(p.x + radius + 3f, p.y - 8f, 120f, 18f), node.Label, EditorStyles.whiteMiniLabel);

                if (e.type == EventType.MouseDown && nodeRect.Contains(e.mousePosition))
                {
                    _selectedNodeId = node.Id;
                    _auditionSummary = "";
                    e.Use();
                    Repaint();
                }
            }
        }

        AgentPersistentState LoadReadOnly(string path)
        {
            _loadError = "";
            try
            {
                return AgentPersistentState.FromJson(File.ReadAllText(path), beginNewSession: false);
            }
            catch (Exception ex)
            {
                _loadError = "Unable to inspect file: " + ex.Message;
                return null;
            }
        }
    }
}
