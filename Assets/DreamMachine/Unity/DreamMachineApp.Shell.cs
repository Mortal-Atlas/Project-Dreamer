using System.Collections.Generic;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        static readonly string[] ShellTabs = { "Overview", "Life & experience", "Memories", "Physical development", "Mind", "Senses", "Dreams", "Relationships" };
        static readonly string[] ShellIds = { "father", "mother", "son", "daughter" };
        int _shellSeat;
        int _shellTab;
        string _shellCamera = "Follow";
        bool _shellMap;
        bool _shellSettings;
        bool _inspectorHidden;
        bool _inspectorCollapsed;
        Vector3 _shellLook;
        Vector3 _freeLook;
        string _shellLastPlace = "";
        Text _shellClock;
        Text _shellPlace;
        Text _shellBody;
        Text _shellTitle;
        Text _shellSub;
        Image[] _shellCards;
        Text[] _shellNames;
        Text[] _shellActs;
        Transform _shellRing;
        Mesh _shellRingMesh;
        Material _shellRingMaterial;
        readonly RaycastHit[] _shellGroundHits = new RaycastHit[32];
        GameObject _shellInspector;
        GameObject _shellMapPanel;
        GameObject _shellSettingsPanel;
        string _selectedMapLocationId = "store";
        string _mapActionNote = "";
        Text _shellMapBody;
        readonly List<Image> _mapLocButtonImages = new List<Image>();
        readonly List<string> _mapLocIds = new List<string>();

        void BuildHouseholdShell()
        {
            if (_sim == null || _sim.Home == null || _font == null) return;
            _hud?.UseUnifiedShell();
            if (_banner != null) _banner.text = "";
            var canvasGo = new GameObject("HouseholdShell");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var bar = Panel(canvasGo.transform, "Top", UiTheme.Bar);
            var barRect = bar.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.sizeDelta = new Vector2(0f, UiTheme.BarHeight);
            _shellClock = UiText(bar.transform, "Clock", UiTheme.Title, FontStyle.Bold);
            Place(_shellClock.rectTransform, 0.01f, 0.22f, 0.32f, 1f);
            _shellPlace = UiText(bar.transform, "Place", UiTheme.Body, FontStyle.Normal);
            Place(_shellPlace.rectTransform, 0.01f, 0.02f, 0.32f, 0.48f);
            SpeedButton(bar.transform, "1x", 0.42f, () => SetSimulationSpeed(1f));
            SpeedButton(bar.transform, "2x", 0.48f, () => SetSimulationSpeed(2f));
            SpeedButton(bar.transform, "5x", 0.54f, () => SetSimulationSpeed(5f));
            SpeedButton(bar.transform, "Pause", 0.34f, ToggleShellPause);
            TextButton(bar.transform, "Cam", 0.605f, 0.655f, CycleShellCamera);
            TextButton(bar.transform, "Map", 0.66f, 0.72f, () => _shellMap = !_shellMap);
            TextButton(bar.transform, "Research", 0.725f, 0.83f, ToggleResearchHub);
            TextButton(bar.transform, "Settings", 0.835f, 0.92f, () => _shellSettings = !_shellSettings);
            TextButton(bar.transform, "Save", 0.925f, 1f, () => { SaveAll(); EndFamilyRun(); });

            _shellCards = new Image[4];
            _shellNames = new Text[4];
            _shellActs = new Text[4];
            for (int i = 0; i < 4; i++)
            {
                int seat = i;
                var card = Panel(canvasGo.transform, ShellIds[i], UiTheme.Card);
                var rect = card.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0f, 0f);
                rect.anchoredPosition = new Vector2(12f + i * (UiTheme.Portrait + 8f), 12f);
                rect.sizeDelta = new Vector2(UiTheme.Portrait, 86f);
                _shellCards[i] = card.GetComponent<Image>();
                var button = card.AddComponent<Button>();
                button.targetGraphic = _shellCards[i];
                button.onClick.AddListener(() => SelectShellSeat(seat));
                _shellNames[i] = UiText(card.transform, "Name", UiTheme.Button, FontStyle.Bold);
                Place(_shellNames[i].rectTransform, 0.05f, 0.42f, 0.95f, 0.95f);
                _shellActs[i] = UiText(card.transform, "Act", 12, FontStyle.Normal);
                Place(_shellActs[i].rectTransform, 0.05f, 0.05f, 0.95f, 0.42f);
            }

            _shellInspector = Panel(canvasGo.transform, "Inspector", UiTheme.Bar);
            var insp = _shellInspector.GetComponent<RectTransform>();
            insp.anchorMin = insp.anchorMax = new Vector2(1f, 1f);
            insp.pivot = new Vector2(1f, 1f);
            insp.sizeDelta = new Vector2(UiTheme.InspectorWidth, 640f);
            insp.anchoredPosition = new Vector2(-16f, -64f);
            var grip = new GameObject("TitleBar");
            grip.transform.SetParent(_shellInspector.transform, false);
            var gripRect = grip.AddComponent<RectTransform>();
            gripRect.anchorMin = new Vector2(0f, 0.90f);
            gripRect.anchorMax = new Vector2(0.56f, 1f);
            gripRect.offsetMin = Vector2.zero;
            gripRect.offsetMax = Vector2.zero;
            grip.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            var titleDrag = grip.AddComponent<ShellWindowHandle>();
            titleDrag.Target = insp;
            _shellTitle = UiText(_shellInspector.transform, "Who", UiTheme.Title, FontStyle.Bold);
            Place(_shellTitle.rectTransform, 0.04f, 0.90f, 0.75f, 0.98f);
            _shellSub = UiText(_shellInspector.transform, "Role", UiTheme.Body, FontStyle.Normal);
            Place(_shellSub.rectTransform, 0.04f, 0.84f, 0.96f, 0.91f);
            var hide = new GameObject("Hide");
            hide.transform.SetParent(_shellInspector.transform, false);
            var hideRect = hide.AddComponent<RectTransform>();
            hideRect.anchorMin = new Vector2(0.78f, 0.92f);
            hideRect.anchorMax = new Vector2(0.98f, 0.99f);
            hideRect.offsetMin = Vector2.zero;
            hideRect.offsetMax = Vector2.zero;
            var hideImage = hide.AddComponent<Image>();
            hideImage.color = UiTheme.TabOn;
            var hideButton = hide.AddComponent<Button>();
            hideButton.targetGraphic = hideImage;
            hideButton.onClick.AddListener(() => { _inspectorHidden = !_inspectorHidden; RefreshHouseholdShell(); });
            var collapse = new GameObject("Collapse");
            collapse.transform.SetParent(_shellInspector.transform, false);
            var collapseRect = collapse.AddComponent<RectTransform>();
            collapseRect.anchorMin = new Vector2(0.58f, 0.92f);
            collapseRect.anchorMax = new Vector2(0.76f, 0.99f);
            collapseRect.offsetMin = Vector2.zero;
            collapseRect.offsetMax = Vector2.zero;
            var collapseImage = collapse.AddComponent<Image>();
            collapseImage.color = UiTheme.TabOff;
            var collapseButton = collapse.AddComponent<Button>();
            collapseButton.targetGraphic = collapseImage;
            collapseButton.onClick.AddListener(() => { _inspectorCollapsed = !_inspectorCollapsed; RefreshHouseholdShell(); });
            var collapseLabel = UiText(collapse.transform, "C", UiTheme.Button, FontStyle.Bold);
            collapseLabel.alignment = TextAnchor.MiddleCenter;
            collapseLabel.text = "Fold";
            Place(collapseLabel.rectTransform, 0f, 0f, 1f, 1f);
            var resize = new GameObject("Resize");
            resize.transform.SetParent(_shellInspector.transform, false);
            var resizeRect = resize.AddComponent<RectTransform>();
            resizeRect.anchorMin = new Vector2(0f, 0f);
            resizeRect.anchorMax = new Vector2(0f, 0f);
            resizeRect.pivot = new Vector2(0f, 0f);
            resizeRect.sizeDelta = new Vector2(22f, 22f);
            resize.AddComponent<Image>().color = UiTheme.TabOn;
            var resizeHandle = resize.AddComponent<ShellWindowHandle>();
            resizeHandle.Target = insp;
            resizeHandle.Resize = true;
            var hideLabel = UiText(hide.transform, "H", UiTheme.Button, FontStyle.Bold);
            hideLabel.alignment = TextAnchor.MiddleCenter;
            hideLabel.text = "Hide";
            Place(hideLabel.rectTransform, 0f, 0f, 1f, 1f);
            for (int i = 0; i < ShellTabs.Length; i++)
            {
                int tab = i;
                var tabGo = new GameObject(ShellTabs[i]);
                tabGo.transform.SetParent(_shellInspector.transform, false);
                var tabRect = tabGo.AddComponent<RectTransform>();
                float y1 = 0.82f - i * 0.045f;
                tabRect.anchorMin = new Vector2(0.03f, y1 - 0.04f);
                tabRect.anchorMax = new Vector2(0.97f, y1);
                tabRect.offsetMin = Vector2.zero;
                tabRect.offsetMax = Vector2.zero;
                var image = tabGo.AddComponent<Image>();
                image.color = UiTheme.TabOff;
                var tabButton = tabGo.AddComponent<Button>();
                tabButton.targetGraphic = image;
                tabButton.onClick.AddListener(() => { _shellTab = tab; RefreshHouseholdShell(); });
                var label = UiText(tabGo.transform, "T", UiTheme.Button, FontStyle.Normal);
                label.text = ShellTabs[i];
                Place(label.rectTransform, 0.06f, 0f, 1f, 1f);
            }
            var scroll = new GameObject("BodyScroll");
            scroll.transform.SetParent(_shellInspector.transform, false);
            var scrollRect = scroll.AddComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0.03f, 0.02f);
            scrollRect.anchorMax = new Vector2(0.97f, 0.44f);
            scrollRect.offsetMin = Vector2.zero;
            scrollRect.offsetMax = Vector2.zero;
            var scroller = scroll.AddComponent<ScrollRect>();
            scroller.horizontal = false;
            var view = new GameObject("View");
            view.transform.SetParent(scroll.transform, false);
            var viewRect = view.AddComponent<RectTransform>();
            viewRect.anchorMin = Vector2.zero;
            viewRect.anchorMax = Vector2.one;
            viewRect.offsetMin = new Vector2(8f, 4f);
            viewRect.offsetMax = new Vector2(-8f, -4f);
            view.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            view.AddComponent<Mask>().showMaskGraphic = false;
            _shellBody = UiText(view.transform, "Body", UiTheme.Body, FontStyle.Normal);
            _shellBody.alignment = TextAnchor.UpperLeft;
            _shellBody.verticalOverflow = VerticalWrapMode.Overflow;
            var bodyRect = _shellBody.rectTransform;
            bodyRect.anchorMin = new Vector2(0f, 1f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.pivot = new Vector2(0.5f, 1f);
            var fit = _shellBody.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroller.viewport = viewRect;
            scroller.content = bodyRect;

            _shellMapPanel = SidePanel(canvasGo.transform, "Map panel");
            var mapRect = _shellMapPanel.GetComponent<RectTransform>();
            mapRect.anchorMin = new Vector2(0.015f, 0.14f);
            mapRect.anchorMax = new Vector2(0.36f, 0.90f);
            BuildInteractiveWorldMap(_shellMapPanel.transform);
            _shellSettingsPanel = SidePanel(canvasGo.transform, "Settings panel");
            var settings = UiText(_shellSettingsPanel.transform, "SettingsText", UiTheme.Body, FontStyle.Normal);
            settings.alignment = TextAnchor.UpperLeft;
            settings.text = "Audio and the simulation clock stay here.\nPractice is in the research workstation and does not start by itself.";
            Place(settings.rectTransform, 0.05f, 0.45f, 0.95f, 0.95f);
            TextButton(_shellSettingsPanel.transform, "Audio", 0.05f, 0.35f, ToggleAudioTray);
            TextButton(_shellSettingsPanel.transform, "Clock", 0.36f, 0.66f, ToggleSimulationTray);
            TextButton(_shellSettingsPanel.transform, "Cam", 0.67f, 0.95f, CycleShellCamera);

            var ring = new GameObject("Selection ring");
            var mf = ring.AddComponent<MeshFilter>();
            _shellRingMesh = BuildSelectionRingMesh(0.27f, 0.34f, 48);
            mf.sharedMesh = _shellRingMesh;
            var rend = ring.AddComponent<MeshRenderer>();
            _shellRingMaterial = _unlit != null ? new Material(_unlit) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _shellRingMaterial.color = new Color(1f, 1f, 1f, 0.92f);
            rend.sharedMaterial = _shellRingMaterial;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            ring.SetActive(false);
            _shellRing = ring.transform;
            RefreshHouseholdShell();
        }

        void ToggleShellPause()
        {
            if (_governor.Paused) ResumeSimulation();
            else PauseSimulation();
        }

        void SelectShellSeat(int seat)
        {
            _shellSeat = Mathf.Clamp(seat, 0, 3);
            if (seat >= 2 && _babies.Count > seat - 2) SelectBaby(seat - 2);
            RefreshHouseholdShell();
        }

        void RefreshHouseholdShell()
        {
            if (_shellClock == null || _sim == null || _sim.Home == null) return;
            _shellClock.text = "DREAMER\n" + HouseholdShellText.Clock(_sim.DayIndex, _sim.SimSeconds, _sim.ActiveDayLength) + "  " + (_sim.IsNight ? "Night" : "Day");
            string place = _sim.Skeleton != null ? _sim.Skeleton.Travel.Place : "";
            _shellPlace.text = string.IsNullOrEmpty(place) ? "Location: No data yet" : place;
            var home = _sim.Home;
            for (int i = 0; i < 4; i++)
            {
                var person = home.ReadPerson(i);
                string id = ShellIds[i];
                var spec = _pop != null ? _pop.Find(id) : null;
                string name = spec != null ? LivingName(spec) : id;
                _shellNames[i].text = name;
                _shellActs[i].text = FormatCoordinatedActivityLabel(i, person);
                _shellCards[i].color = i == _shellSeat ? Color.white : UiTheme.Card;
                if (_shellNames[i] != null) _shellNames[i].color = i == _shellSeat ? new Color(0.12f, 0.14f, 0.16f, 1f) : UiTheme.Ink;
            }
            var selected = home.ReadPerson(_shellSeat);
            string selectedId = ShellIds[_shellSeat];
            var selectedSpec = _pop != null ? _pop.Find(selectedId) : null;
            string selectedName = selectedSpec != null ? LivingName(selectedSpec) : selectedId;
            var child = _sim.Find(selectedId);
            _shellTitle.text = selectedName;
            _shellSub.text = (_shellSeat < 2 ? "Mentor" : "Squire") + " · " + FormatCoordinatedActivityLabel(_shellSeat, selected);
            _shellBody.text = ShellTab(selectedName, selected, child);
            if (_shellInspector != null)
            {
                _shellInspector.SetActive(!_inspectorHidden);
                var inspRect = _shellInspector.GetComponent<RectTransform>();
                if (_inspectorCollapsed) inspRect.sizeDelta = new Vector2(inspRect.sizeDelta.x, 56f);
                else if (inspRect.sizeDelta.y < 80f) inspRect.sizeDelta = new Vector2(inspRect.sizeDelta.x, 640f);
                var scroll = _shellInspector.transform.Find("BodyScroll");
                if (scroll != null) scroll.gameObject.SetActive(!_inspectorCollapsed);
            }
            if (_shellMapPanel != null)
            {
                _shellMapPanel.SetActive(_shellMap);
                if (_shellMap) RefreshInteractiveWorldMap();
            }
            if (_shellSettingsPanel != null) _shellSettingsPanel.SetActive(_shellSettings);
            for (int i = 0; i < ShellTabs.Length; i++)
            {
                var tab = _shellInspector.transform.Find(ShellTabs[i]);
                if (tab != null)
                {
                    tab.gameObject.SetActive(!_inspectorCollapsed);
                    tab.GetComponent<Image>().color = i == _shellTab ? UiTheme.TabOn : UiTheme.TabOff;
                }
            }
            UpdateSelectionRing();
        }

        string FormatCoordinatedActivityLabel(int seat, HomePersonView person)
        {
            if (person.SleepingWhileCarried) return "Sleeping (carried)";
            if (seat < FamilySeats.Son && FamilyOutingActive && person.SleepStage == SleepStage.SeekingRest)
                return "Returning home to rest";
            return person.SleepStage switch
            {
                SleepStage.Tired => $"{person.Activity} (tired)",
                SleepStage.SeekingRest => "Seeking rest",
                SleepStage.PreparingToSleep => "Going to bed",
                SleepStage.Sleeping => "Sleeping",
                SleepStage.Waking => "Waking",
                _ => person.Activity.ToString()
            };
        }

        void UpdateSelectionRing()
        {
            if (_shellRing == null) return;
            if (_livingActors == null || _shellSeat < 0 || _shellSeat >= _livingActors.Length || _livingActors[_shellSeat] == null)
            {
                if (_shellRing.gameObject.activeSelf) _shellRing.gameObject.SetActive(false);
                return;
            }
            Actor selectedActor = _livingActors[_shellSeat];
            Vector3 anchor = selectedActor.Pos;
            if (selectedActor.Body != null)
            {
                Transform pelvis = selectedActor.Body.RigPivot("pelvis");
                anchor = pelvis != null ? pelvis.position : selectedActor.Body.transform.position;
            }
            if (TryProjectSelectionGround(anchor, out RaycastHit groundHit))
            {
                _shellRing.position = groundHit.point + groundHit.normal * 0.015f;
                _shellRing.rotation = Quaternion.FromToRotation(Vector3.up, groundHit.normal);
                if (!_shellRing.gameObject.activeSelf) _shellRing.gameObject.SetActive(true);
            }
            else if (_shellRing.gameObject.activeSelf)
            {
                _shellRing.gameObject.SetActive(false);
            }
        }

        bool TryProjectSelectionGround(Vector3 characterPosition, out RaycastHit bestHit)
        {
            bestHit = default;
            Vector3 origin = new Vector3(characterPosition.x, characterPosition.y + 0.15f, characterPosition.z);
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _shellGroundHits, 12f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _shellGroundHits[i];
                Collider col = hit.collider;
                if (col == null || col.isTrigger) continue;
                if (hit.normal.y < 0.45f) continue;
                if (IsIgnoredSelectionCollider(col)) continue;
                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }
            return found;
        }

        bool IsIgnoredSelectionCollider(Collider col)
        {
            Transform tr = col.transform;
            if (_peopleRoot != null && tr.IsChildOf(_peopleRoot)) return true;
            if (col.GetComponentInParent<SegmentedBody>() != null) return true;
            if (col.GetComponentInParent<ArticulationBody>() != null) return true;
            if (col.GetComponentInParent<Animator>() != null) return true;
            if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) return true;
            if (_livingActors != null)
            {
                for (int i = 0; i < _livingActors.Length; i++)
                {
                    Actor a = _livingActors[i];
                    if (a?.Body != null && tr.IsChildOf(a.Body.transform)) return true;
                }
            }
            foreach (Transform prop in _props.Values)
            {
                if (prop != null && (tr == prop || tr.IsChildOf(prop))) return true;
            }
            return false;
        }

        static Mesh BuildSelectionRingMesh(float innerRadius, float outerRadius, int segments)
        {
            int count = Mathf.Max(12, segments);
            var verts = new Vector3[count * 2];
            var normals = new Vector3[count * 2];
            var tris = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int v = i * 2;
                verts[v] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                verts[v + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                normals[v] = Vector3.up;
                normals[v + 1] = Vector3.up;

                int next = ((i + 1) % count) * 2;
                int t = i * 6;
                tris[t] = v;
                tris[t + 1] = next + 1;
                tris[t + 2] = v + 1;
                tris[t + 3] = v;
                tris[t + 4] = next;
                tris[t + 5] = next + 1;
            }
            var mesh = new Mesh { name = "SelectionRingMesh" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        string ShellTab(string name, HomePersonView person, SimChild child)
        {
            float? age = child?.Body != null ? child.Body.AgeDays : (float?)null;
            float? hunger = child?.Body != null ? child.Body.Hunger : (float?)null;
            float? energy = child?.Body != null ? child.Body.Energy : (float?)null;
            switch (_shellTab)
            {
                case 0:
                    return HouseholdShellText.Overview(name, _shellSeat < 2 ? "Mentor" : "Squire", person.Activity.ToString(), age, hunger, energy, person.Thirst);
                case 2:
                    var lines = new System.Collections.Generic.List<string>();
                    if (child?.State?.Library != null)
                    {
                        var all = child.State.Library.All();
                        for (int i = all.Count - 1; i >= 0 && lines.Count < 12; i--)
                            lines.Add(all[i].Id + "  " + all[i].Statement);
                    }
                    int keys = child?.State?.VisualKeyframes != null ? child.State.VisualKeyframes.Keyframes.Count : 0;
                    return HouseholdShellText.Memories(lines, keys);
                case 6:
                    int kf = child?.State?.VisualKeyframes != null ? child.State.VisualKeyframes.Keyframes.Count : 0;
                    var seq = child?.State != null ? MemoryGroundedDream.Build(child.State.VisualKeyframes, null, null) : null;
                    string status = "No data yet";
                    if (child?.State?.Dreams != null && child.State.Dreams.Episodes.Count > 0)
                        status = child.State.Dreams.Episodes[child.State.Dreams.Episodes.Count - 1].RenderStatus.ToString();
                    return HouseholdShellText.Dreams(kf, seq == null ? 0 : seq.Imagined.Count, status, _backendReachable);
                case 3:
                    return name + "\nPhysical development for this person.\n" +
                        (child?.State?.Infant != null ? "Posture " + child.State.Infant.PostureMode : "No data yet") +
                        "\nPractice stations are in the research workstation and do not run until a station button is pressed.";
                default:
                    return HouseholdShellText.MissingTab(ShellTabs[_shellTab]);
            }
        }

        void ShellClick()
        {
            if (Camera.main == null || EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            if (!DreamInput.PointerPressed) return;
            Ray ray = Camera.main.ScreenPointToRay(DreamInput.PointerPosition);
            float best = 1.2f;
            int seat = -1;
            for (int i = 0; i < _livingActors.Length; i++)
            {
                if (_livingActors[i] == null) continue;
                float dist = Vector3.Cross(ray.direction, _livingActors[i].Pos - ray.origin).magnitude;
                if (dist < best) { best = dist; seat = i; }
            }
            if (seat >= 0) SelectShellSeat(seat);
        }

        void CycleShellCamera()
        {
            if (_shellCamera == "Follow") _shellCamera = "Orbit";
            else if (_shellCamera == "Orbit") _shellCamera = "Free";
            else if (_shellCamera == "Free") _shellCamera = "Eyes";
            else _shellCamera = "Follow";
            if (Camera.main != null && _shellCamera == "Free") _freeLook = Camera.main.transform.position;
        }

        void ApplyShellCamera()
        {
            if (Camera.main == null || _sim == null || _sim.Home == null || _shellClock == null) return;
            if (_shellSeat < 0 || _shellSeat >= _livingActors.Length || _livingActors[_shellSeat] == null) return;
            Vector3 actor = _livingActors[_shellSeat].Pos;
            if (_shellCamera == "Orbit")
            {
                Vector3 orbitLook = actor + Vector3.up * 0.9f;
                Quaternion spin = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
                Camera.main.transform.position = orbitLook + spin * (Vector3.back * _zoom);
                Camera.main.transform.LookAt(orbitLook);
                return;
            }
            string place = _sim.Skeleton != null ? _sim.Skeleton.Travel.Place : "";
            bool movedPlace = place != _shellLastPlace;
            _shellLastPlace = place;
            if (_shellCamera == "Eyes")
            {
                Camera.main.transform.position = actor + Vector3.up * 1.35f;
                Camera.main.transform.rotation = Quaternion.Euler(8f, _livingActors[_shellSeat].Yaw, 0f);
                return;
            }
            if (_shellCamera == "Free")
            {
                if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
                {
                    if (DreamInput.PointerHeld)
                        _freeLook += new Vector3(DreamInput.PointerDelta.x, 0f, DreamInput.PointerDelta.y) * 0.04f;
                }
                Vector3 desiredCam = _freeLook + new Vector3(0f, 8.5f, 10.5f);
                Camera.main.transform.position = Vector3.Lerp(Camera.main.transform.position, desiredCam, 0.2f);
                Camera.main.transform.LookAt(_freeLook + Vector3.up * 0.9f);
                return;
            }
            Vector3 target = actor + Vector3.up * 0.9f;
            if (_shellLook == Vector3.zero || movedPlace) _shellLook = target;
            _shellLook = Vector3.Lerp(_shellLook, target, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
            Quaternion orbit = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
            Camera.main.transform.position = _shellLook + orbit * (Vector3.back * _zoom);
            Camera.main.transform.LookAt(_shellLook);
        }

        static GameObject Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var image = go.AddComponent<Image>();
            image.color = color;
            return go;
        }

        GameObject SidePanel(Transform parent, string name)
        {
            var go = Panel(parent, name, UiTheme.Bar);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.02f, 0.16f);
            rect.anchorMax = new Vector2(0.28f, 0.84f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.SetActive(false);
            return go;
        }

        Text UiText(Transform parent, string name, int size, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.offsetMin = new Vector2(8f, 2f);
            rect.offsetMax = new Vector2(-8f, -2f);
            var text = go.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = UiTheme.Ink;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        void TextButton(Transform parent, string label, float x0, float x1, UnityEngine.Events.UnityAction act)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(x0, 0.18f);
            rect.anchorMax = new Vector2(x1, 0.82f);
            rect.offsetMin = new Vector2(2f, 0f);
            rect.offsetMax = new Vector2(-2f, 0f);
            var image = go.AddComponent<Image>();
            image.color = UiTheme.TabOn;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(act);
            var text = UiText(go.transform, "L", UiTheme.Button, FontStyle.Bold);
            text.alignment = TextAnchor.MiddleCenter;
            text.text = label;
            Place(text.rectTransform, 0f, 0f, 1f, 1f);
        }

        void SpeedButton(Transform parent, string label, float x, UnityEngine.Events.UnityAction act)
        {
            TextButton(parent, label, x, x + 0.055f, act);
        }

        void BuildInteractiveWorldMap(Transform panel)
        {
            _mapLocButtonImages.Clear();
            _mapLocIds.Clear();
            var title = UiText(panel, "MapTitle", UiTheme.Title, FontStyle.Bold);
            title.text = "World Map — Interactive Locations";
            Place(title.rectTransform, 0.03f, 0.92f, 0.97f, 0.99f);

            var all = WorldLocations.All;
            int cols = 3;
            int rows = Mathf.CeilToInt(all.Count / (float)cols);
            float topY = 0.91f;
            float gridH = 0.34f;
            float cellH = gridH / Mathf.Max(1, rows);
            float cellW = 0.94f / cols;
            for (int i = 0; i < all.Count; i++)
            {
                var loc = all[i];
                int r = i / cols;
                int c = i % cols;
                float x0 = 0.03f + c * cellW;
                float x1 = x0 + cellW - 0.01f;
                float y1 = topY - r * cellH;
                float y0 = y1 - cellH + 0.01f;
                string id = loc.Id;
                var go = new GameObject("MapLoc_" + id);
                go.transform.SetParent(panel, false);
                var rect = go.AddComponent<RectTransform>();
                Place(rect, x0, y0, x1, y1);
                var img = go.AddComponent<Image>();
                img.color = id == _selectedMapLocationId ? UiTheme.TabOn : UiTheme.TabOff;
                var btn = go.AddComponent<Button>();
                btn.targetGraphic = img;
                btn.onClick.AddListener(() => { _selectedMapLocationId = id; _mapActionNote = ""; RefreshInteractiveWorldMap(); });
                var lbl = UiText(go.transform, "Lbl", 12, FontStyle.Bold);
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.text = loc.DisplayName;
                Place(lbl.rectTransform, 0f, 0f, 1f, 1f);
                _mapLocButtonImages.Add(img);
                _mapLocIds.Add(id);
            }

            // 4 Distinct Actions: Observe, Follow Resident, Request Outing, [Research] Force Travel
            var actRow1 = new GameObject("MapActions1");
            actRow1.transform.SetParent(panel, false);
            Place(actRow1.AddComponent<RectTransform>(), 0.03f, 0.48f, 0.97f, 0.56f);
            TextButton(actRow1.transform, "Observe location", 0.00f, 0.49f, () => ObserveMapLocation(_selectedMapLocationId));
            TextButton(actRow1.transform, "Follow resident", 0.51f, 1.00f, () => FollowResidentAtLocation(_selectedMapLocationId));

            var actRow2 = new GameObject("MapActions2");
            actRow2.transform.SetParent(panel, false);
            Place(actRow2.AddComponent<RectTransform>(), 0.03f, 0.39f, 0.97f, 0.47f);
            TextButton(actRow2.transform, "Request outing", 0.00f, 0.49f, () =>
            {
                bool ok = RequestOutingToLocation(_selectedMapLocationId);
                _mapActionNote = ok ? $"Outing requested to {_selectedMapLocationId} via scheduler." : $"Could not schedule outing to {_selectedMapLocationId} right now.";
                RefreshInteractiveWorldMap();
            });
            TextButton(actRow2.transform, "[Research] Force", 0.51f, 1.00f, () =>
            {
                bool ok = ResearchForceOutingToLocation(_selectedMapLocationId);
                _mapActionNote = ok ? $"[Research Intervention] Forced travel to {_selectedMapLocationId}." : $"Location '{_selectedMapLocationId}' is unfinished or unavailable.";
                RefreshInteractiveWorldMap();
            });

            _shellMapBody = UiText(panel, "MapBody", 13, FontStyle.Normal);
            _shellMapBody.alignment = TextAnchor.UpperLeft;
            _shellMapBody.verticalOverflow = VerticalWrapMode.Overflow;
            Place(_shellMapBody.rectTransform, 0.03f, 0.02f, 0.97f, 0.38f);
        }

        void RefreshInteractiveWorldMap()
        {
            if (_shellMapBody == null) return;
            for (int i = 0; i < _mapLocIds.Count && i < _mapLocButtonImages.Count; i++)
                _mapLocButtonImages[i].color = _mapLocIds[i] == _selectedMapLocationId ? UiTheme.TabOn : UiTheme.TabOff;

            WorldLocationInfo loc = WorldLocations.Find(_selectedMapLocationId) ?? WorldLocations.Find("home");
            var sb = new System.Text.StringBuilder(400);
            if (loc != null)
            {
                sb.Append(loc.DisplayName).Append("  [").Append(loc.Status).Append("]\n");
                sb.Append("Accessible: ").Append(loc.HasFunctionalEnvironment ? "Yes" : "No (Unfinished)");
                sb.Append("  ·  Visited in gameplay: ").Append(loc.VisitedInGameplay ? "Yes" : "No").Append('\n');
                sb.Append("Entrance: ").Append(loc.EntranceLabel).Append('\n');
                sb.Append("Residents/Visitors: ").Append(loc.CurrentOccupants.Count > 0 ? string.Join(", ", loc.CurrentOccupants) : "None currently").Append('\n');
                sb.Append("Activities: ").Append(string.Join(", ", loc.AvailableActivities)).Append('\n');
            }
            string travelPhase = _sim?.Skeleton?.Outing != null ? _sim.Skeleton.Outing.Phase.ToString() : "Idle";
            sb.Append("Travel status: ").Append(_familyOuting).Append(" (target=").Append(ActiveOutingDestinationId).Append(", director=").Append(travelPhase).Append(")\n");
            sb.Append("Pantry: ").Append(TownActivities.Inventory.HomePantryStock)
              .Append(" at home · Carrying: ").Append(TownActivities.Inventory.GroceriesCarried)
              .Append(" · Trips: ").Append(TownActivities.Inventory.TotalGroceryTripsCompleted).Append('\n');
            if (!string.IsNullOrEmpty(TownActivities.LastActivitySummary))
                sb.Append("Last activity: ").Append(TownActivities.LastActivitySummary).Append('\n');
            if (!string.IsNullOrEmpty(_mapActionNote))
                sb.Append(_mapActionNote).Append('\n');
            _shellMapBody.text = sb.ToString();
        }

        public void ObserveMapLocation(string locationId)
        {
            WorldLocationInfo loc = WorldLocations.Find(locationId);
            if (loc == null) return;
            _selectedMapLocationId = loc.Id;
            // Observer camera only — never moves characters.
            _shellCamera = "Free";
            _freeLook = new Vector3(loc.WorldX, 0f, loc.WorldZ);
            _mapActionNote = $"Observing {loc.DisplayName} (spectator camera only; no character moved).";
            RefreshInteractiveWorldMap();
        }

        public void FollowResidentAtLocation(string locationId)
        {
            WorldLocationInfo loc = WorldLocations.Find(locationId);
            if (loc == null || _livingActors == null) return;
            int bestSeat = _shellSeat;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _livingActors.Length; i++)
            {
                if (_livingActors[i] == null) continue;
                float d = Vector2.Distance(new Vector2(_livingActors[i].Pos.x, _livingActors[i].Pos.z), new Vector2(loc.WorldX, loc.WorldZ));
                if (d < bestDist) { bestDist = d; bestSeat = i; }
            }
            _shellCamera = "Follow";
            SelectShellSeat(bestSeat);
            _mapActionNote = $"Following resident seat {bestSeat} (camera tracks across doors & town sectors).";
            RefreshInteractiveWorldMap();
        }

        static void Place(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
