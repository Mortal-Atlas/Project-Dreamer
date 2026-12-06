using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DreamMachine.Development;
using DreamMachine.Experiment;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using DreamMachine.Util;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    public sealed class LibraryObservatoryWindow : EditorWindow
    {
        static readonly string[] Shelves = { "I  Knowledge", "II  Possibility Space", "III  Lived Memory", "Archive" };
        readonly Stack<int> _previous = new Stack<int>();
        int _shelf, _volumePage, _after;
        int _liveChild;
        bool _inspectLive = true;
        int _seed = 12, _tick = LatchRoomSimulation.EndTick, _budgetMiB = 64;
        bool _curiosity = true, _replay = true;
        string _query = "", _status = "", _body;
        PilotVolume _volume;
        LibraryBook _book;
        IReadOnlyList<PilotVolume> _volumes = Array.Empty<PilotVolume>();
        IReadOnlyList<LibraryBook> _books = Array.Empty<LibraryBook>();
        IReadOnlyList<LibraryBook> _incoming = Array.Empty<LibraryBook>();
        LibraryStorage? _storage;
        Vector2 _scroll, _detailScroll;
        Task<Action> _work;

        [MenuItem("Dream Machine/Library Observatory")]
        public static void Open() => GetWindow<LibraryObservatoryWindow>("Library Observatory");

        [MenuItem("Dream Machine/Archive Manager")]
        static void OpenArchive() => GetWindow<LibraryObservatoryWindow>("Library Observatory")._shelf = 3;

        void OnEnable()
        {
            minSize = new Vector2(625, 385);
            Try(RefreshVolumes);
        }

        PilotLibraryArchive Archive() => new PilotLibraryArchive(
            Path.Combine(Application.persistentDataPath, "library-observatory-v1"),
            Math.Max(1, _budgetMiB) * 1024L * 1024L);

        void OnInspectorUpdate()
        {
            if (Application.isPlaying && _inspectLive) Repaint();
        }

        void OnGUI()
        {
            bool liveAvailable = Application.isPlaying && DreamMachineApp.Active != null && DreamMachineApp.Active.Simulation != null;
            if (liveAvailable)
            {
                WorldSimulation liveSim = DreamMachineApp.Active.Simulation;
                var children = liveSim.Children;
                var labels = new string[children.Count];
                for (int i = 0; i < children.Count; i++)
                    labels[i] = $"{children[i].Spec.DisplayName} ({children[i].Spec.Id})";
                if (_liveChild >= children.Count) _liveChild = 0;

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    _inspectLive = GUILayout.Toggle(_inspectLive, "Live Society (Play Mode)", "Button");
                    if (_inspectLive && labels.Length > 0)
                        _liveChild = GUILayout.Toolbar(_liveChild, labels);
                }
            }
            if (liveAvailable && _inspectLive)
            {
                _shelf = GUILayout.Toolbar(_shelf, Shelves);
                DrawLiveHousehold(DreamMachineApp.Active.Simulation);
                return;
            }
            using (new EditorGUI.DisabledScope(_work != null))
            {
                DrawVolumes();
                int shelf = GUILayout.Toolbar(_shelf, Shelves);
                if (shelf != _shelf)
                {
                    _shelf = shelf;
                    UnloadBook();
                    Try(ResetPage);
                }
                if (_shelf == 3) DrawStorage();
                else if (_volume == null)
                    EditorGUILayout.HelpBox("Select an archived individual or capture a latch pilot.", MessageType.Info);
                else DrawBooks();
            }
            if (_work != null) EditorGUILayout.LabelField("Working…");
            if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.Info);
        }

        void DrawLiveHousehold(WorldSimulation sim)
        {
            if (sim.Children == null || sim.Children.Count == 0 || _liveChild < 0 || _liveChild >= sim.Children.Count)
            {
                EditorGUILayout.HelpBox("Selected learner is not active in the current simulation.", MessageType.Info);
                return;
            }
            SimChild child = sim.Children[_liveChild];
            string id = child.Spec.Id;
            int seat = _liveChild;
            {
                EditorGUILayout.HelpBox("Selected learner is not active in the current simulation.", MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField(
                $"Day {sim.DayIndex + 1} · Tick {sim.TickCount} · {(sim.IsNight ? "Night (consolidation)" : "Awake")} · Age {child.Body.AgeDays:F2} d",
                EditorStyles.boldLabel);
            if (sim.Skeleton != null && seat < sim.Skeleton.Walkers.Length)
            {
                var w = sim.Skeleton.Walkers[seat];
                EditorGUILayout.LabelField(
                    $"Physical stage: {w.Stage} · attempts {w.PhysicalAttempts} · successes {w.PhysicalSuccesses} · err {w.InitialAttemptError:F2} -> {w.LastAttemptError:F2} rad · consolidated days {w.ConsolidatedDays}");
            }
            InfantState infant = sim.GetInfantState(id);
            if (infant != null)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Infant Physiology, Needs, Caregiving & Explicit Intention", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Need & state",
                        $"{infant.PrimaryNeed} · discomfort {infant.Discomfort:F2} · agitation {infant.Agitation:F2} · cry {infant.CryIntensity:F2} · behavior {infant.CurrentBehavior}");
                    string heldInfo = infant.BeingHeld
                        ? $"Held by {(infant.HeldBySeat == 0 ? "Merlin" : "Marie")} (head/neck support={infant.HeadSupported})"
                        : "On floor/mat";
                    EditorGUILayout.LabelField("Caregiving", $"{infant.CarePhase} · {heldInfo} · episodes {infant.CareEpisodesReceived}");
                    EditorGUILayout.LabelField("Earned trust (0 at birth)",
                        $"Merlin: trust {infant.CaregiverTrust[0]:F2} (fam {infant.CaregiverFamiliarity[0]:F2}) · Marie: trust {infant.CaregiverTrust[1]:F2} (fam {infant.CaregiverFamiliarity[1]:F2}) · cry->care {infant.CryToCareAssociation:F2}");
                    var intent = infant.CurrentIntention;
                    EditorGUILayout.LabelField("Intended action", $"{intent.Action}  [feasible={intent.PhysicallyFeasible}, capability={intent.PhysicalCapability:P0}]");
                    EditorGUILayout.LabelField("Motivation -> predicted", $"{intent.Motivation} -> {intent.PredictedOutcome}", EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("Actual outcome", intent.ActualResult ?? "—", EditorStyles.wordWrappedMiniLabel);
                }
            }
            var beliefs = child.State.Library.All();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_shelf == 0) // Library I: Priors, anatomy & affordance knowledge
            {
                EditorGUILayout.LabelField("Library I — Developmental Priors & Known Affordances", EditorStyles.boldLabel);
                var dims = child.State.Anatomy.AtAge(WorldSimulation.AnatomyAge(child.Body.AgeDays));
                EditorGUILayout.LabelField("Standing height", $"{dims.Height:F3} m");
                EditorGUILayout.LabelField("Head / height share", $"{(dims.Height > 0.01f ? dims.Head / dims.Height : 0f):P1}");
                EditorGUILayout.LabelField("Heart rate / Energy / Hunger", $"{child.Body.HeartRate:F0} bpm · {child.Body.Energy:P0} · {child.Body.Hunger:P0}");
                if (sim.Home != null)
                {
                    var p = sim.Home.ReadPerson(seat);
                    EditorGUILayout.LabelField("Current activity & reason", $"{p.Activity} ({p.Phase}) · {p.Reason}");
                    EditorGUILayout.LabelField("Witnessed / Imitated / Solo", $"{p.Observed} / {p.Imitated} / {p.Successes} of {p.Attempts}");
                }
                if (sim.Skeleton != null)
                {
                    var mind = sim.Skeleton.Memory.Minds[seat];
                    int activeHabits = mind.Habits.Active.Count(h => h.SituationId != 0);
                    EditorGUILayout.LabelField("Habit loops & memory bytes", $"{activeHabits} habits · {mind.BytesUsed} B");
                }
            }
            else if (_shelf == 1) // Library II: Hypotheses & Dreams
            {
                EditorGUILayout.LabelField("Library II — Hypotheses & Overnight Dream Consolidation", EditorStyles.boldLabel);
                int shown = 0;
                for (int i = beliefs.Count - 1; i >= 0; i--)
                {
                    var b = beliefs[i];
                    if (b.Source == null || (!b.Source.Contains("library-II") && !b.Id.StartsWith("hyp:") && !b.Id.StartsWith("dream:")))
                        continue;
                    EditorGUILayout.LabelField($"{b.Id} ({b.Confidence:F2}) · {b.Statement}", EditorStyles.wordWrappedLabel);
                    shown++;
                }
                if (shown == 0) EditorGUILayout.HelpBox("No hypotheses or dream records yet — let Day 1 run to observe physical exploration.", MessageType.Info);
            }
            else if (_shelf == 2) // Library III: Append-Only Lived Memory
            {
                EditorGUILayout.LabelField($"Library III — Append-Only Lived Memory ({child.State.Library.Count} records, {child.State.Library.AppendixCount} appendices)", EditorStyles.boldLabel);
                int shown = 0;
                for (int i = beliefs.Count - 1; i >= 0; i--)
                {
                    var b = beliefs[i];
                    if (b.Source != null && b.Source.Contains("library-II")) continue;
                    EditorGUILayout.LabelField($"{b.Id} [{b.Kind}] conf={b.Confidence:F2} · {b.Statement}", EditorStyles.boldLabel);
                    int start = Math.Max(0, b.Appendices.Count - 3);
                    for (int a = start; a < b.Appendices.Count; a++)
                    {
                        var app = b.Appendices[a];
                        EditorGUILayout.LabelField($"   t={app.Timestamp} [{app.Reason}] {app.Evidence}", EditorStyles.wordWrappedMiniLabel);
                    }
                    shown++;
                }
                if (shown == 0) EditorGUILayout.HelpBox("No firsthand lived records yet (fresh Day 1 newborn).", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("Switch off 'Live Household' above to manage archived Latch Room snapshots.", MessageType.Info);
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawVolumes()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _seed = EditorGUILayout.IntField("Birth seed", _seed);
                _curiosity = EditorGUILayout.ToggleLeft("Curiosity", _curiosity, GUILayout.Width(70));
                _replay = EditorGUILayout.ToggleLeft("Replay", _replay, GUILayout.Width(65));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _tick = EditorGUILayout.IntSlider("Checkpoint tick", _tick, 0, LatchRoomSimulation.EndTick);
                if (GUILayout.Button("Capture pilot", GUILayout.Width(108)))
                {
                    var archive = Archive();
                    int seed = _seed, tick = _tick;
                    bool curiosity = _curiosity, replay = _replay;
                    QueueWork(() =>
                    {
                        PilotVolume volume = archive.Capture(seed, curiosity, replay, tick);
                        return () => { RefreshVolumes(); Select(volume); _storage = null; _status = "Pilot snapshot archived."; };
                    });
                }
            }
            string[] options = new[] { "Choose an archived individual" }.Concat(_volumes.Select(Label)).ToArray();
            int selection = _volume == null ? 0 : _volumes.ToList().FindIndex(v => v.Id == _volume.Id) + 1;
            using (new EditorGUILayout.HorizontalScope())
            {
                int next = EditorGUILayout.Popup(selection, options);
                if (next != selection && next > 0) Try(() => Select(_volumes[next - 1]));
                if (GUILayout.Button("Previous", GUILayout.Width(65)) && _volumePage > 0)
                    Try(() => { _volumePage--; RefreshVolumes(); });
                if (GUILayout.Button("More", GUILayout.Width(55)) && _volumes.Count == PilotLibraryArchive.PageSize)
                    Try(() => { _volumePage++; RefreshVolumes(); });
                if (GUILayout.Button("Refresh", GUILayout.Width(65))) Try(RefreshVolumes);
            }
            if (_volume != null) EditorGUILayout.LabelField("Captured (UTC)", _volume.CapturedUtc);
        }

        void DrawBooks()
        {
            string query = EditorGUILayout.TextField("Search titles and sources", _query);
            if (query != _query) Try(() => { _query = query; ResetPage(); });
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * 0.43f)))
                {
                    _scroll = EditorGUILayout.BeginScrollView(_scroll);
                    foreach (LibraryBook book in _books)
                        if (GUILayout.Button($"{book.Id}  {book.Title}")) Try(() => OpenBook(book.Id));
                    if (_books.Count == 0) EditorGUILayout.HelpBox("No recorded books match this shelf and search.", MessageType.Info);
                    EditorGUILayout.EndScrollView();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Previous page") && _previous.Count > 0)
                            Try(() => { _after = _previous.Pop(); RefreshBooks(); });
                        if (GUILayout.Button("Next page") && _books.Count == PilotLibraryArchive.PageSize)
                            Try(() => { _previous.Push(_after); _after = _books[_books.Count - 1].Id; RefreshBooks(); });
                    }
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
                    if (_book != null)
                    {
                        EditorGUILayout.LabelField(_book.Title, EditorStyles.boldLabel);
                        EditorGUILayout.LabelField("Source", _book.Source);
                        EditorGUILayout.LabelField("Time", $"Tick {_book.Tick} · {_book.Tick * WorldSimulation.Dt:0.00} s");
                        foreach (var field in MiniJson.AsObject(MiniJson.Parse(_body)))
                            if (field.Value != null) EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(field.Key), field.Value.ToString());
                        foreach (int link in _book.Links)
                            if (GUILayout.Button($"Source book {link}")) { Try(() => OpenBook(link)); break; }
                        foreach (LibraryBook related in _incoming)
                            if (GUILayout.Button($"Referenced by {related.Id} · {related.Title}")) { Try(() => OpenBook(related.Id)); break; }
                        if (GUILayout.Button("Unload book from view")) UnloadBook();
                    }
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        void DrawStorage()
        {
            _budgetMiB = EditorGUILayout.IntField("Capture budget (MiB)", _budgetMiB);
            EditorGUILayout.LabelField("Free-space reserve", "256 MiB");
            if (GUILayout.Button("Measure archive storage"))
            {
                var archive = Archive();
                QueueWork(() => { LibraryStorage data = archive.Storage(); return () => _storage = data; });
            }
            if (_storage.HasValue)
            {
                LibraryStorage data = _storage.Value;
                EditorGUILayout.LabelField("Volumes / books / blobs", $"{data.Volumes} / {data.Books} / {data.Blobs}");
                EditorGUILayout.LabelField("Archive file bytes", data.PhysicalBytes.ToString("N0"));
                EditorGUILayout.LabelField("Logical book body bytes", data.LogicalContentBytes.ToString("N0"));
                EditorGUILayout.LabelField("Available disk bytes", data.AvailableBytes.ToString("N0"));
                EditorGUILayout.LabelField("Loaded book bodies", _body == null ? "0" : "1");
            }
            if (_volume != null && GUILayout.Button("Verify checkpoint restoration"))
            {
                var archive = Archive();
                string id = _volume.Id;
                QueueWork(() =>
                {
                    var restored = archive.Restore(id);
                    return () => _status = $"Checkpoint restored at tick {restored.TickCount} with {restored.Trace.Count} verified events.";
                });
            }
        }

        static string Label(PilotVolume v) => $"Seed {v.Seed} · tick {v.Tick} · curiosity {(v.Curiosity ? "on" : "off")} · replay {(v.Replay ? "on" : "off")}";
        void RefreshVolumes() => _volumes = Archive().Volumes(_volumePage * PilotLibraryArchive.PageSize);
        void Select(PilotVolume volume) { _volume = volume; UnloadBook(); ResetPage(); }
        void ResetPage() { _previous.Clear(); _after = 0; RefreshBooks(); }
        void RefreshBooks()
        {
            if (_volume != null && _shelf < 3) _books = Archive().Search(_volume.Id, (LibraryShelf)(_shelf + 1), _query, _after);
        }
        void OpenBook(int id)
        {
            var archive = Archive();
            LibraryBook book = archive.GetBook(_volume.Id, id);
            string body = archive.Read(_volume.Id, id);
            var incoming = archive.ReferencedBy(_volume.Id, id);
            _book = book;
            _body = body;
            _incoming = incoming;
            _detailScroll = Vector2.zero;
        }
        void UnloadBook() { _book = null; _body = null; _incoming = Array.Empty<LibraryBook>(); }

        void QueueWork(Func<Action> operation)
        {
            _status = "";
            _work = Task.Run(operation);
        }
        void Update()
        {
            if (_work == null || !_work.IsCompleted) return;
            Task<Action> completed = _work;
            _work = null;
            Try(() => completed.GetAwaiter().GetResult()());
            Repaint();
        }
        void Try(Action action)
        {
            try { action(); }
            catch (Exception error) { _status = error.Message; }
        }
    }
}
