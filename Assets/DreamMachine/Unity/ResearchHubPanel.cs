using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// In-game research hub. It displays a readout and a feature map. It does not step the sim.
    /// </summary>
    public sealed class ResearchHubPanel : MonoBehaviour
    {
        public string Page = "Dream";
        public Action<string> PageSelected;
        public Action Closed;
        public Action NextPerson;
        public Action Probe;
        public Action NextPreset;
        public Action QueryChanged;
        public Action TestRender;
        public Action PlayClip;
        public Action PauseClip;
        public Action ReplayClip;
        public Action NextVisualProfile;
        public Action NextObservatoryChannel;
        public Action NextNightMode;

        Text _body;
        Text _title;
        Text _empty;
        RawImage _map;
        AspectRatioFitter _mapAspect;
        InputField _query;
        Slider _scrub;
        Texture2D _texture;

        public string Query => _query != null ? _query.text : "";
        public float TraceCursor => _scrub != null ? _scrub.value : 1f;
        public bool Visible => gameObject.activeSelf;

        public void Build(Font font)
        {
            var canvasGo = new GameObject("ResearchHubCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("Panel");
            panel.transform.SetParent(canvasGo.transform, false);
            var rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.02f, 0.04f);
            rect.anchorMax = new Vector2(0.42f, 0.78f);
            rect.offsetMin = new Vector2(8f, 8f);
            rect.offsetMax = new Vector2(-8f, -8f);
            panel.AddComponent<Image>().color = new Color(0.06f, 0.07f, 0.09f, 0.94f);

            _title = Label(panel.transform, font, "Title", 18, FontStyle.Bold);
            _title.text = "Research workstation";
            var titleRect = _title.rectTransform;
            titleRect.anchorMin = new Vector2(0.03f, 0.93f);
            titleRect.anchorMax = new Vector2(0.97f, 0.99f);
            titleRect.offsetMin = new Vector2(8f, 0f);
            titleRect.offsetMax = new Vector2(-8f, 0f);

            var pages = Row(panel.transform, 0.86f, 0.93f);
            AddButton(pages, font, "Dream", () => Choose("Dream"));
            AddButton(pages, font, "Vision", () => Choose("Vision"));
            AddButton(pages, font, "First person", () => Choose("First person"));
            AddButton(pages, font, "Chain", () => Choose("Chain"));
            AddButton(pages, font, "Libraries", () => Choose("Libraries"));
            AddButton(pages, font, "Canvas", () => Choose("Canvas"));
            AddButton(pages, font, "Bridge", () => Choose("Bridge"));
            AddButton(pages, font, "Performance", () => Choose("Performance"));
            AddButton(pages, font, "Atlas", () => Choose("Atlas"));
            AddButton(pages, font, "Practice", () => Choose("Practice"));
            AddButton(pages, font, "Somatic", () => Choose("Somatic"));
            AddButton(pages, font, "Diagnostics", () => Choose("Diagnostics"));
            AddButton(pages, font, "Experiments", () => Choose("Experiments"));
            AddButton(pages, font, "Wetware", () => Choose("Wetware"));
            Spread(pages);

            var tools = Row(panel.transform, 0.79f, 0.86f);
            AddButton(tools, font, "Next person", () => NextPerson?.Invoke());
            AddButton(tools, font, "Probe render", () => Probe?.Invoke());
            AddButton(tools, font, "Preset", () => NextPreset?.Invoke());
            AddButton(tools, font, "Test render", () => TestRender?.Invoke());
            AddButton(tools, font, "Close", () => Closed?.Invoke());
            Spread(tools);
            var play = Row(panel.transform, 0.72f, 0.79f);
            AddButton(play, font, "Play", () => PlayClip?.Invoke());
            AddButton(play, font, "Pause", () => PauseClip?.Invoke());
            AddButton(play, font, "Replay", () => ReplayClip?.Invoke());
            AddButton(play, font, "Eye Profile", () => NextVisualProfile?.Invoke());
            AddButton(play, font, "Channel", () => NextObservatoryChannel?.Invoke());
            AddButton(play, font, "Night Mode", () => NextNightMode?.Invoke());
            Spread(play);

            var queryGo = new GameObject("Query");
            queryGo.transform.SetParent(panel.transform, false);
            var queryRect = queryGo.AddComponent<RectTransform>();
            queryRect.anchorMin = new Vector2(0.03f, 0.66f);
            queryRect.anchorMax = new Vector2(0.97f, 0.72f);
            queryRect.offsetMin = Vector2.zero;
            queryRect.offsetMax = Vector2.zero;
            queryGo.AddComponent<Image>().color = new Color(0.12f, 0.13f, 0.16f, 1f);
            _query = queryGo.AddComponent<InputField>();
            var queryText = Label(queryGo.transform, font, "QueryText", 18, FontStyle.Normal);
            queryText.rectTransform.anchorMin = Vector2.zero;
            queryText.rectTransform.anchorMax = Vector2.one;
            queryText.rectTransform.offsetMin = new Vector2(12f, 2f);
            queryText.rectTransform.offsetMax = new Vector2(-12f, -2f);
            queryText.supportRichText = false;
            _query.textComponent = queryText;
            _query.onValueChanged.AddListener(_ => QueryChanged?.Invoke());

            var mapGo = new GameObject("FeatureMap");
            mapGo.transform.SetParent(panel.transform, false);
            var mapRect = mapGo.AddComponent<RectTransform>();
            mapRect.anchorMin = new Vector2(0.04f, 0.46f);
            mapRect.anchorMax = new Vector2(0.96f, 0.65f);
            mapRect.offsetMin = Vector2.zero;
            mapRect.offsetMax = Vector2.zero;
            mapGo.AddComponent<Image>().color = new Color(0.09f, 0.10f, 0.12f, 1f);
            var feedGo = new GameObject("Display");
            feedGo.transform.SetParent(mapGo.transform, false);
            var feedRect = feedGo.AddComponent<RectTransform>();
            feedRect.anchorMin = Vector2.zero;
            feedRect.anchorMax = Vector2.one;
            feedRect.offsetMin = Vector2.zero;
            feedRect.offsetMax = Vector2.zero;
            _map = feedGo.AddComponent<RawImage>();
            _map.color = new Color(0.2f, 0.2f, 0.22f, 1f);
            _map.texture = null;
            _mapAspect = feedGo.AddComponent<AspectRatioFitter>();
            _mapAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _mapAspect.aspectRatio = 16f / 9f;
            var scrubGo = new GameObject("Scrub");
            scrubGo.transform.SetParent(panel.transform, false);
            var scrubRect = scrubGo.AddComponent<RectTransform>();
            scrubRect.anchorMin = new Vector2(0.04f, 0.42f);
            scrubRect.anchorMax = new Vector2(0.96f, 0.46f);
            scrubRect.offsetMin = Vector2.zero;
            scrubRect.offsetMax = Vector2.zero;
            scrubGo.AddComponent<Image>().color = new Color(0.15f, 0.16f, 0.18f, 1f);
            _scrub = scrubGo.AddComponent<Slider>();
            _scrub.targetGraphic = scrubGo.GetComponent<Image>();
            var handleRail = new GameObject("Handle rail").AddComponent<RectTransform>();
            handleRail.SetParent(scrubRect, false);
            handleRail.anchorMin = Vector2.zero;
            handleRail.anchorMax = Vector2.one;
            handleRail.offsetMin = new Vector2(6f, 3f);
            handleRail.offsetMax = new Vector2(-6f, -3f);
            var handle = new GameObject("Time cursor").AddComponent<Image>();
            handle.transform.SetParent(handleRail, false);
            handle.rectTransform.sizeDelta = new Vector2(10f, 0f);
            handle.color = new Color(.72f, .85f, .86f);
            _scrub.handleRect = handle.rectTransform;
            _scrub.onValueChanged.AddListener(Scrub);
            _scrub.gameObject.SetActive(false);

            var scrollGo = new GameObject("Scroll");
            scrollGo.transform.SetParent(panel.transform, false);
            var scrollRect = scrollGo.AddComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0.04f, 0.02f);
            scrollRect.anchorMax = new Vector2(0.96f, 0.41f);
            scrollRect.offsetMin = Vector2.zero;
            scrollRect.offsetMax = Vector2.zero;
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 30f;
            var viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            var viewRect = viewport.AddComponent<RectTransform>();
            viewRect.anchorMin = Vector2.zero;
            viewRect.anchorMax = Vector2.one;
            viewRect.offsetMin = Vector2.zero;
            viewRect.offsetMax = Vector2.zero;
            viewport.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            viewport.AddComponent<RectMask2D>();
            var content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            var contentRect = content.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;
            contentRect.anchoredPosition = Vector2.zero;
            var layout = content.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 16, 8, 12);
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            _body = Label(content.transform, font, "Body", 16, FontStyle.Normal);
            _body.alignment = TextAnchor.UpperLeft;
            _body.horizontalOverflow = HorizontalWrapMode.Wrap;
            _body.verticalOverflow = VerticalWrapMode.Overflow;
            _body.supportRichText = false;
            var bodyRect = _body.rectTransform;
            bodyRect.anchorMin = new Vector2(0f, 1f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.pivot = new Vector2(0f, 1f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;
            scroll.viewport = viewRect;
            scroll.content = contentRect;
            gameObject.SetActive(false);
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);

        const int MaxBodyChars = 12000;

        public void SetBody(string title, string body)
        {
            if (_title != null) _title.text = title ?? "";
            if (_body != null)
            {
                string safe = body ?? "";
                if (safe.Length > MaxBodyChars)
                    safe = safe.Substring(0, MaxBodyChars) + "\n...[truncated to fit Unity UI.Text vertex limit]";
                _body.text = safe;
            }
        }

        public string PlaybackError = "";
        VideoPlayer _player;
        RenderTexture _videoRt;
        bool _playWhenPrepared;
        bool _wantsPlay;
        float _stepTimer;

        public void SetDreamVisible(bool visible, bool allowPlayback = true)
        {
            if (_map != null && _map.transform.parent != null)
                _map.transform.parent.gameObject.SetActive(visible);
            if (_scrub != null) _scrub.gameObject.SetActive(visible && allowPlayback);
        }

        public void SetExternalTexture(Texture tex)
        {
            if (_map == null) return;
            _wantsPlay = false;
            _playWhenPrepared = false;
            if (_player != null && _player.isPlaying) _player.Pause();
            _map.texture = tex;
            _map.color = tex != null ? Color.white : new Color(0.2f, 0.2f, 0.22f, 1f);
            if (_mapAspect != null && tex != null && tex.height > 0)
                _mapAspect.aspectRatio = (float)tex.width / tex.height;
        }

        public void LoadClip(string path)
        {
            if (_map == null || string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
            if (_player == null)
            {
                _player = _map.gameObject.AddComponent<VideoPlayer>();
                _player.playOnAwake = false;
                _player.isLooping = false;
                _player.audioOutputMode = VideoAudioOutputMode.None;
                _player.renderMode = VideoRenderMode.RenderTexture;
                _player.waitForFirstFrame = true;
                _player.errorReceived += (_, message) => PlaybackError = message;
                _player.prepareCompleted += vp =>
                {
                    int w = (int)vp.width > 0 ? (int)vp.width : 320;
                    int h = (int)vp.height > 0 ? (int)vp.height : 180;
                    if (_videoRt == null || _videoRt.width != w || _videoRt.height != h)
                    {
                        if (_videoRt != null)
                        {
                            _videoRt.Release();
                            Destroy(_videoRt);
                        }
                        _videoRt = new RenderTexture(w, h, 0) { filterMode = FilterMode.Bilinear };
                    }
                    vp.targetTexture = _videoRt;
                    if (_map != null)
                    {
                        _map.texture = _videoRt;
                        _map.color = Color.white;
                        if (_mapAspect != null && h > 0) _mapAspect.aspectRatio = (float)w / h;
                    }
                    if (_playWhenPrepared)
                    {
                        _playWhenPrepared = false;
                        _wantsPlay = true;
                        _stepTimer = 0f;
                        vp.Play();
                        if (!vp.isPlaying && vp.frame < 0) vp.StepForward();
                    }
                };
                _videoRt = new RenderTexture(320, 180, 0) { filterMode = FilterMode.Bilinear };
                _player.targetTexture = _videoRt;
            }
            _map.texture = _videoRt;
            _map.color = Color.white;
            if (_player.url == path) return;
            _playWhenPrepared = false;
            _wantsPlay = false;
            _player.url = path;
            _player.Prepare();
        }

        public void Play()
        {
            if (_player == null) return;
            if (_map != null && _videoRt != null)
            {
                _map.texture = _videoRt;
                _map.color = Color.white;
            }
            if (!_player.isPrepared)
            {
                _playWhenPrepared = true;
                _wantsPlay = true;
                _player.Prepare();
                return;
            }
            _playWhenPrepared = false;
            _wantsPlay = true;
            _stepTimer = 0f;
            _player.Play();
            if (!_player.isPlaying && _player.frame < 0) _player.StepForward();
        }

        public void Pause()
        {
            _playWhenPrepared = false;
            _wantsPlay = false;
            if (_player != null) _player.Pause();
        }

        public void Replay()
        {
            if (_player == null) return;
            if (!_player.isPrepared)
            {
                _playWhenPrepared = true;
                _wantsPlay = true;
                _player.Prepare();
                return;
            }
            _wantsPlay = true;
            _stepTimer = 0f;
            _player.time = 0;
            _player.Play();
            if (!_player.isPlaying && _player.frame < 0) _player.StepForward();
        }

        void Update()
        {
            if (_player == null || !_player.isPrepared) return;
            if (_scrub != null && _player.frameCount > 1 && _player.frame >= 0)
                _scrub.SetValueWithoutNotify(Mathf.Clamp01((float)_player.frame / (_player.frameCount - 1)));
            if (_wantsPlay && !_player.isPlaying && _player.frameCount > 0)
            {
                float interval = 1f / Mathf.Max(1f, _player.frameRate);
                _stepTimer += Time.unscaledDeltaTime;
                if (_stepTimer >= interval)
                {
                    _stepTimer -= interval;
                    if (_player.frame >= (long)_player.frameCount - 1)
                    {
                        if (_player.isLooping) _player.time = 0;
                        else { _wantsPlay = false; return; }
                    }
                    _player.StepForward();
                }
            }
        }

        public void Scrub(float unit)
        {
            if (Page == "Somatic") { QueryChanged?.Invoke(); return; }
            if (_player == null || _player.length <= 0.01) return;
            _player.time = Mathf.Clamp01(unit) * _player.length;
        }

        RawImage _recalledView;
        RawImage _imaginedView;
        Texture2D _recalledTex;
        Texture2D _imaginedTex;

        public void SetProvenanceFrames(byte[] recalled, int rw, int rh, byte[] imagined, int iw, int ih)
        {
            if (_map == null) return;
            EnsureColumn(_map.transform.parent, ref _recalledView, 0f, "RECALLED");
            EnsureColumn(_map.transform.parent, ref _imaginedView, 0.34f, "IMAGINED");
            ShowColumn(_recalledView, ref _recalledTex, recalled, rw, rh);
            ShowColumn(_imaginedView, ref _imaginedTex, imagined, iw, ih);
        }

        static void EnsureColumn(Transform parent, ref RawImage view, float x, string caption)
        {
            if (view != null || parent == null) return;
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(x, 0f);
            rect.anchorMax = new Vector2(x + 0.32f, 1f);
            rect.offsetMin = new Vector2(4f, 4f);
            rect.offsetMax = new Vector2(-4f, -4f);
            view = go.AddComponent<RawImage>();
            view.color = new Color(0.15f, 0.16f, 0.18f, 1f);
            var labelGo = new GameObject("Caption");
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = labelGo.AddComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(4f, 4f);
            labelRect.offsetMax = new Vector2(-4f, -4f);
            var label = labelGo.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 12;
            label.alignment = TextAnchor.UpperLeft;
            label.color = new Color(0.92f, 0.93f, 0.94f, 1f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = caption;
        }

        static void ShowColumn(RawImage view, ref Texture2D tex, byte[] rgba, int width, int height)
        {
            if (view == null) return;
            var caption = view.transform.Find("Caption");
            var captionText = caption != null ? caption.GetComponent<Text>() : null;
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
            {
                view.texture = null;
                if (captionText != null) captionText.text = view.gameObject.name + "\nNo retained memory available";
                return;
            }
            if (captionText != null) captionText.text = view.gameObject.name + "\n" + width + "×" + height;
            if (tex == null || tex.width != width || tex.height != height)
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            }
            tex.LoadRawTextureData(rgba);
            tex.Apply(false, false);
            view.texture = tex;
            view.color = Color.white;
        }

        public void SetFeatureMap(byte[] rgba, int width, int height, string empty = "No retained memory available",
            bool replacePlayback = false)
        {
            if (_map == null) return;
            if (replacePlayback && _player != null && !string.IsNullOrEmpty(_player.url))
            {
                _wantsPlay = _playWhenPrepared = false;
                _player.Stop();
                _player.url = "";
            }
            if (_player != null && (_player.isPlaying || !string.IsNullOrEmpty(_player.url))) return;
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
            {
                _map.texture = null;
                _map.color = new Color(0.12f, 0.13f, 0.15f, 1f);
                SetEmpty(string.IsNullOrEmpty(empty) ? "No retained memory available" : empty);
                return;
            }
            if (_texture == null || _texture.width != width || _texture.height != height)
            {
                if (_texture != null) Destroy(_texture);
                _texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                _texture.filterMode = FilterMode.Bilinear;
                _texture.wrapMode = TextureWrapMode.Clamp;
            }
            _texture.LoadRawTextureData(rgba);
            _texture.Apply(false, false);
            _map.texture = _texture;
            _map.color = Color.white;
            SetEmpty("");
        }

        public void SetEmpty(string message)
        {
            if (_empty == null && _map != null)
            {
                var go = new GameObject("Empty");
                go.transform.SetParent(_map.transform, false);
                var rect = go.AddComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(8f, 8f);
                rect.offsetMax = new Vector2(-8f, -8f);
                _empty = go.AddComponent<Text>();
                _empty.font = _title != null ? _title.font : null;
                _empty.fontSize = 14;
                _empty.alignment = TextAnchor.MiddleCenter;
                _empty.color = new Color(0.9f, 0.91f, 0.93f, 1f);
                _empty.horizontalOverflow = HorizontalWrapMode.Wrap;
                _empty.verticalOverflow = VerticalWrapMode.Overflow;
                _empty.raycastTarget = false;
            }
            if (_empty == null) return;
            _empty.text = message ?? "";
            _empty.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        void OnDestroy()
        {
            if (_texture != null) Destroy(_texture);
            if (_videoRt != null)
            {
                _videoRt.Release();
                Destroy(_videoRt);
            }
        }

        void Choose(string page)
        {
            Page = page;
            PageSelected?.Invoke(page);
        }

        static RectTransform Row(Transform parent, float y0, float y1)
        {
            var go = new GameObject("Row");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.02f, y0);
            rect.anchorMax = new Vector2(0.98f, y1);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        static void Spread(RectTransform row)
        {
            int n = row.childCount;
            for (int i = 0; i < n; i++)
            {
                var rect = (RectTransform)row.GetChild(i);
                rect.anchorMin = new Vector2(i / (float)n, 0f);
                rect.anchorMax = new Vector2((i + 1) / (float)n, 1f);
                rect.offsetMin = new Vector2(2f, 1f);
                rect.offsetMax = new Vector2(-2f, -1f);
            }
        }

        static void AddButton(RectTransform parent, Font font, string name, UnityEngine.Events.UnityAction act)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = new Color(0.20f, 0.24f, 0.30f, 1f);
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(act);
            var text = Label(go.transform, font, "Caption", 15, FontStyle.Bold);
            text.alignment = TextAnchor.MiddleCenter;
            text.text = name;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = 15;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
        }

        static Text Label(Transform parent, Font font, string name, int size, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(16f, 2f);
            rect.offsetMax = new Vector2(-12f, -2f);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = new Color(0.94f, 0.95f, 0.96f, 1f);
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }
    }
}
