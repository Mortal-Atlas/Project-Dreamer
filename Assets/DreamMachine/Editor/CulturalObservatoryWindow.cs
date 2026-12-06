using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.UnityBridge;
using DreamMachine.Universe;
using DreamMachine.Util;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    /// <summary>
    /// Permanent read-only Unity Cultural Observatory browsing emergent cultural artifacts,
    /// authorship/lineage, reinterpretations, and voluntary-participation annual Top 100 rankings
    /// automatically in Play Mode or from archived exports.
    /// </summary>
    public sealed class CulturalObservatoryWindow : EditorWindow
    {
        CulturalDomain _domainFilter = CulturalDomain.Music;
        int _yearFilter = 1;
        bool _showAnnualTop = true;
        bool _inspectLive = true;
        string _archiveFilePath = "";
        CulturalArchive _loadedArchive;
        string _loadError = "";
        Vector2 _scroll;

        [MenuItem("Dream Machine/Cultural Observatory")]
        public static void Open() => GetWindow<CulturalObservatoryWindow>("Cultural Observatory");

        void OnInspectorUpdate()
        {
            if (Application.isPlaying && _inspectLive) Repaint();
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Read-Only Emergent Cultural Observatory", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Read-only observatory: browsing cultural works, lineages, and voluntary Top 100 rankings never alters live agent state.",
                MessageType.None);

            bool liveAvailable = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            if (liveAvailable)
                _inspectLive = GUILayout.Toggle(_inspectLive, "Inspect Live Simulation Culture (Play Mode)", "Button");
            else
                _inspectLive = false;

            if (!_inspectLive)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _archiveFilePath = EditorGUILayout.TextField("Culture Archive JSON", _archiveFilePath);
                    if (GUILayout.Button("Browse...", GUILayout.Width(80)))
                    {
                        string chosen = EditorUtility.OpenFilePanel("Select CulturalArchive JSON", Application.persistentDataPath, "json");
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            _archiveFilePath = chosen;
                            LoadArchiveReadOnly(chosen);
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(_loadError))
                EditorGUILayout.HelpBox(_loadError, MessageType.Warning);

            CulturalArchive snap = _inspectLive && liveAvailable
                ? DreamMachineApp.Active.Simulation.CultureArchive.CaptureReadOnlySnapshot()
                : (_loadedArchive != null ? _loadedArchive.CaptureReadOnlySnapshot() : null);

            if (snap == null || snap.Artifacts.Count == 0)
            {
                EditorGUILayout.HelpBox("No emergent cultural artifacts recorded yet. Works appear automatically as individuals perform executed cultural activities.", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                _domainFilter = (CulturalDomain)EditorGUILayout.EnumPopup("Domain", _domainFilter, GUILayout.Width(260));
                _yearFilter = EditorGUILayout.IntField("Year", _yearFilter, GUILayout.Width(160));
                _showAnnualTop = GUILayout.Toggle(_showAnnualTop, "Annual Top 100 View", "Button", GUILayout.Width(160));
            }

            List<CulturalArtifact> items = _showAnnualTop
                ? snap.ComputeAnnualTopRankings(_domainFilter, _yearFilter, 100)
                : snap.Artifacts.Values.Where(a => a.Domain == _domainFilter).OrderBy(a => a.CreatedTimestampMs).ToList();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < items.Count; i++)
            {
                CulturalArtifact art = items[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"#{i + 1} [{art.Domain} · Y{art.Year} · Gen {art.Generation}] {art.Title}", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"Authors: {string.Join(", ", art.AuthorAgentIds)} · ActionId={art.ExecutedActionId} · Score={art.EngagementScore} (L={art.VoluntaryListens}, P={art.VoluntaryParticipations}, S={art.VoluntaryShares}, R={art.Rejections})");
                    if (art.ParentArtifactIds.Count > 0)
                        EditorGUILayout.LabelField($"Lineage Parents: {string.Join(", ", art.ParentArtifactIds)} · Revisions={art.Revisions}");
                    if (!string.IsNullOrEmpty(art.ContentSummary))
                        EditorGUILayout.LabelField(art.ContentSummary, EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void LoadArchiveReadOnly(string path)
        {
            _loadError = "";
            try
            {
                string json = File.ReadAllText(path);
                _loadedArchive = CulturalArchive.FromData(MiniJson.AsObject(MiniJson.Parse(json)));
            }
            catch (Exception ex)
            {
                _loadedArchive = null;
                _loadError = "Unable to read cultural archive: " + ex.Message;
            }
        }
    }
}
