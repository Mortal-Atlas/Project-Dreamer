using DreamMachine.Sim;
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
        Text _shellClock;
        Text _shellPlace;
        Text _shellBody;
        Text _shellTitle;
        Text _shellSub;
        Image[] _shellCards;
        Text[] _shellNames;
        Text[] _shellActs;
        Transform _shellRing;
        GameObject _shellInspector;
        GameObject _shellMapPanel;
        GameObject _shellSettingsPanel;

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
            TextButton(bar.transform, "Map", 0.62f, 0.72f, () => _shellMap = !_shellMap);
            TextButton(bar.transform, "Research", 0.72f, 0.84f, ToggleResearchHub);
            TextButton(bar.transform, "Settings", 0.84f, 0.93f, () => _shellSettings = !_shellSettings);
            TextButton(bar.transform, "Save", 0.93f, 1f, () => { SaveAll(); EndFamilyRun(); });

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
            insp.anchorMin = new Vector2(1f, 0.08f);
            insp.anchorMax = new Vector2(1f, 0.92f);
            insp.pivot = new Vector2(1f, 0.5f);
            insp.sizeDelta = new Vector2(UiTheme.InspectorWidth, 0f);
            insp.anchoredPosition = new Vector2(-12f, 0f);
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
            _shellSettingsPanel = SidePanel(canvasGo.transform, "Settings panel");
            var mapText = UiText(_shellMapPanel.transform, "MapText", UiTheme.Body, FontStyle.Normal);
            mapText.alignment = TextAnchor.UpperLeft;
            mapText.rectTransform.anchorMin = Vector2.zero;
            mapText.rectTransform.anchorMax = Vector2.one;
            mapText.name = "MapBody";
            var settings = UiText(_shellSettingsPanel.transform, "SettingsText", UiTheme.Body, FontStyle.Normal);
            settings.alignment = TextAnchor.UpperLeft;
            settings.text = "Audio, the simulation clock, and practice stay available.\nOpening them does not start an experiment.";
            Place(settings.rectTransform, 0.05f, 0.45f, 0.95f, 0.95f);
            TextButton(_shellSettingsPanel.transform, "Audio", 0.05f, 0.35f, ToggleAudioTray);
            TextButton(_shellSettingsPanel.transform, "Clock", 0.36f, 0.66f, ToggleSimulationTray);
            TextButton(_shellSettingsPanel.transform, "Practice", 0.67f, 0.95f, OpenPracticeTray);

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Selection ring";
            var col = ring.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ring.transform.localScale = new Vector3(0.7f, 0.02f, 0.7f);
            var rend = ring.GetComponent<Renderer>();
            rend.material = new Material(_unlit != null ? _unlit : Shader.Find("Universal Render Pipeline/Unlit"));
            rend.material.color = Color.white;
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
            _shellClock.text = "DREAMER\n" + HouseholdShellText.Clock(_sim.DayIndex, _sim.SimSeconds, _sim.IsNight);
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
                _shellActs[i].text = person.Activity.ToString();
                _shellCards[i].color = i == _shellSeat ? Color.white : UiTheme.Card;
                if (_shellNames[i] != null) _shellNames[i].color = i == _shellSeat ? new Color(0.12f, 0.14f, 0.16f, 1f) : UiTheme.Ink;
            }
            var selected = home.ReadPerson(_shellSeat);
            string selectedId = ShellIds[_shellSeat];
            var selectedSpec = _pop != null ? _pop.Find(selectedId) : null;
            string selectedName = selectedSpec != null ? LivingName(selectedSpec) : selectedId;
            var child = _sim.Find(selectedId);
            _shellTitle.text = selectedName;
            _shellSub.text = (_shellSeat < 2 ? "Mentor" : "Squire") + " · " + selected.Activity;
            _shellBody.text = ShellTab(selectedName, selected, child);
            if (_shellInspector != null) _shellInspector.SetActive(!_inspectorHidden);
            if (_shellMapPanel != null)
            {
                _shellMapPanel.SetActive(_shellMap);
                var mapBody = _shellMapPanel.transform.Find("MapBody");
                if (mapBody != null) mapBody.GetComponent<Text>().text = HouseholdShellText.Map(place);
            }
            if (_shellSettingsPanel != null) _shellSettingsPanel.SetActive(_shellSettings);
            for (int i = 0; i < ShellTabs.Length; i++)
            {
                var tab = _shellInspector.transform.Find(ShellTabs[i]);
                if (tab != null) tab.GetComponent<Image>().color = i == _shellTab ? UiTheme.TabOn : UiTheme.TabOff;
            }
            if (_shellRing != null && _livingActors != null && _shellSeat < _livingActors.Length && _livingActors[_shellSeat] != null)
            {
                Vector3 feet = _livingActors[_shellSeat].Pos;
                _shellRing.position = feet + Vector3.up * 0.03f;
                _shellRing.gameObject.SetActive(true);
            }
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
                        "\nPractice stations stay in Settings and do not run until opened.";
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

        void ApplyShellCamera()
        {
            if (_shellCamera != "Follow" || Camera.main == null || _sim == null || _sim.Home == null) return;
            if (_shellSeat < 0 || _shellSeat >= _livingActors.Length || _livingActors[_shellSeat] == null) return;
            Vector3 look = _livingActors[_shellSeat].Pos + Vector3.up * 0.9f;
            Quaternion orbit = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
            Camera.main.transform.position = look + orbit * (Vector3.back * _zoom);
            Camera.main.transform.LookAt(look);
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

        static void Place(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
