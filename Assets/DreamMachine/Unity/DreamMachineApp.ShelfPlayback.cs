using System;
using System.Collections;
using System.IO;
using DreamMachine.Libraries;
using DreamMachine.Vision;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        GameObject _shelfStage;
        Material _shelfScreenMaterial;
        Texture2D _shelfImage;
        TextMesh _shelfPages;
        AudioSource _shelfSpeaker;
        VideoPlayer _shelfVideo;
        Coroutine _shelfLoad;
        EducationalItem _shelfPlaying;
        Sim.WorldSimulation _shelfWorld;
        int _shelfStarted, _shelfPage;
        bool _shelfReady, _shelfRequestedByLearner;
        float[] _shelfAudioWindow;
        string[] _shelfBookPages;
        long _lastShelfVideoFrame = -1;
        float _shelfSeconds;
        readonly RaycastHit[] _shelfObstacles = new RaycastHit[12];

        public Transform ShelfPresentation => _shelfStage == null ? null : _shelfStage.transform;
        public bool ShelfMediaReady => _shelfReady;

        public bool TryPlayShelfTitle(string id)
        {
            var item = _sim?.Home?.LibraryShelf.Find(id);
            if (item?.HasPresentation != true) return false;
            return BeginShelfPlayback(item, learnerSelected: false);
        }

        bool BeginShelfPlayback(EducationalItem item, bool learnerSelected)
        {
            try
            {
                if (item.LocalPath != null && !item.VerifyFile()) return false;
                StopShelfPlayback();
                _shelfWorld = _sim;
                _shelfPlaying = item;
                _shelfRequestedByLearner = learnerSelected;
                _shelfStage = new GameObject("Library I presentation");
                _shelfStage.transform.SetParent(transform, false);
                _shelfStage.transform.position = new Vector3(-.78f, .85f, 1.8f);
                if (item.Medium is EducationalMedium.Book or EducationalMedium.Lesson)
                {
                    string text = item.Excerpt;
                    if (item.LocalPath != null)
                    {
                        using var file = new FileStream(item.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var reader = new StreamReader(file);
                        var buffer = new char[1440];
                        int length = reader.ReadBlock(buffer, 0, buffer.Length);
                        text = new string(buffer, 0, length);
                    }
                    if (string.IsNullOrWhiteSpace(text)) { StopShelfPlayback(); return false; }
                    ShowShelfBook(text);
                    ShelfReady();
                }
                else if (item.Medium == EducationalMedium.Image)
                {
                    if (new FileInfo(item.LocalPath).Length > 4 * 1024 * 1024) { StopShelfPlayback(); return false; }
                    _shelfImage = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!_shelfImage.LoadImage(File.ReadAllBytes(item.LocalPath), true))
                    { StopShelfPlayback(); return false; }
                    BuildShelfScreen(_shelfImage);
                    ShelfReady();
                }
                else if (item.Medium == EducationalMedium.Movie)
                {
                    BuildShelfScreen(null);
                    _shelfVideo = _shelfStage.AddComponent<VideoPlayer>();
                    _shelfVideo.playOnAwake = false;
                    _shelfVideo.source = VideoSource.Url;
                    _shelfVideo.url = new Uri(item.LocalPath).AbsoluteUri;
                    _shelfVideo.renderMode = VideoRenderMode.APIOnly;
                    _shelfVideo.audioOutputMode = VideoAudioOutputMode.None;
                    _shelfVideo.timeReference = VideoTimeReference.ExternalTime;
                    _shelfVideo.skipOnDrop = false;
                    _shelfVideo.sendFrameReadyEvents = true;
                    _shelfVideo.frameReady += OnShelfVideoFrame;
                    _shelfVideo.errorReceived += OnShelfVideoError;
                    _shelfVideo.Prepare();
                    _shelfLoad = StartCoroutine(WaitForShelfVideo());
                }
                else
                    _shelfLoad = StartCoroutine(LoadShelfAudio(item.LocalPath));
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                StopShelfPlayback();
                Debug.LogWarning($"Library I playback: {error.Message}", this);
                return false;
            }
        }

        void BuildShelfScreen(Texture texture)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.transform.SetParent(_shelfStage.transform, false);
            quad.transform.localScale = new Vector3(.52f, .35f, 1f);
            var collider = quad.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            _shelfScreenMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _shelfScreenMaterial.SetFloat("_Cull", 0f);
            _shelfScreenMaterial.mainTexture = texture;
            quad.GetComponent<Renderer>().sharedMaterial = _shelfScreenMaterial;
        }

        void ShowShelfBook(string text)
        {
            var pages = new System.Collections.Generic.List<string>();
            var page = new System.Text.StringBuilder(160);
            int line = 0, lines = 0;
            foreach (string word in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line > 0 && line + word.Length > 26)
                {
                    page.Append('\n'); line = 0;
                    if (++lines == 5) { pages.Add(page.ToString()); page.Clear(); lines = 0; }
                }
                if (line > 0) { page.Append(' '); line++; }
                page.Append(word); line += word.Length;
            }
            if (page.Length > 0) pages.Add(page.ToString());
            _shelfBookPages = pages.ToArray();
            BuildShelfScreen(null);
            var visible = new GameObject("Open book page");
            visible.transform.SetParent(_shelfStage.transform, false);
            visible.transform.localPosition = new Vector3(0f, 0f, -.01f);
            _shelfPages = visible.AddComponent<TextMesh>();
            _shelfPages.font = _font;
            _shelfPages.GetComponent<MeshRenderer>().sharedMaterial = _font.material;
            _shelfPages.anchor = TextAnchor.MiddleCenter;
            _shelfPages.alignment = TextAlignment.Center;
            _shelfPages.fontSize = 44;
            _shelfPages.characterSize = .026f;
            _shelfPages.color = new Color(.09f, .07f, .05f);
            _shelfPages.text = _shelfBookPages[0];
        }

        IEnumerator LoadShelfAudio(string path)
        {
            AudioType type = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".wav" => AudioType.WAV, ".ogg" => AudioType.OGGVORBIS, _ => AudioType.MPEG
            };
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path), type);
            request.timeout = 15;
            yield return request.SendWebRequest();
            _shelfLoad = null;
            if (request.result != UnityWebRequest.Result.Success) { StopShelfPlayback(); yield break; }
            var clip = DownloadHandlerAudioClip.GetContent(request);
            if (clip == null || clip.samples < 256 || clip.channels < 1 || clip.channels > 8)
            {
                if (clip != null) Destroy(clip);
                StopShelfPlayback();
                yield break;
            }
            _shelfSpeaker = _shelfStage.AddComponent<AudioSource>();
            _shelfSpeaker.playOnAwake = false;
            _shelfSpeaker.spatialBlend = 1f;
            _shelfSpeaker.maxDistance = 4f;
            _shelfSpeaker.volume = .35f;
            _shelfSpeaker.clip = clip;
            _shelfAudioWindow = new float[256 * clip.channels];
            ShelfReady();
        }

        IEnumerator WaitForShelfVideo()
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (_shelfVideo != null && !_shelfVideo.isPrepared && Time.realtimeSinceStartup < deadline) yield return null;
            _shelfLoad = null;
            if (_shelfVideo == null || !_shelfVideo.isPrepared) { StopShelfPlayback(); yield break; }
            ShelfReady();
            _shelfVideo.Play();
            if (_governor.Paused) _shelfVideo.Pause();
        }

        void OnShelfVideoFrame(VideoPlayer player, long frame)
        {
            if (player != _shelfVideo || frame < 0) return;
            _lastShelfVideoFrame = frame;
            _shelfScreenMaterial.mainTexture = player.texture;
        }

        void OnShelfVideoError(VideoPlayer player, string error)
        {
            if (player != _shelfVideo) return;
            Debug.LogWarning($"Library I video: {error}", this);
            StopShelfPlayback();
        }

        void ShelfReady()
        {
            _shelfStarted = _sim.TickCount;
            _shelfReady = true;
        }

        void UpdateShelfPlayback(bool livedTick)
        {
            if (_sim.Home == null) return;
            _sim.Home.CanPresentShelfMedia = true;
            if (_shelfPlaying != null && _shelfWorld != _sim) StopShelfPlayback();
            if (_shelfPlaying == null)
            {
                if (!livedTick || _sim.IsNight || _governor.Paused) return;
                foreach (var learner in _babies)
                {
                    string id = learner.State?.Culture?.TakePresentationRequest(_sim.TickCount);
                    if (string.IsNullOrEmpty(id)) continue;
                    var item = _sim.Home.LibraryShelf.Find(id);
                    if (item?.HasPresentation == true && BeginShelfPlayback(item, learnerSelected: true)) break;
                }
            }
            if (!_shelfReady) return;
            if (_governor.Paused)
            {
                if (_shelfVideo != null && _shelfVideo.isPlaying) _shelfVideo.Pause();
                if (_shelfSpeaker != null && _shelfSpeaker.isPlaying) _shelfSpeaker.Pause();
                return;
            }
            if (!livedTick) return;
            int elapsed = _sim.TickCount - _shelfStarted;
            if (elapsed > 240 || _sim.IsNight) { StopShelfPlayback(); return; }
            _shelfSeconds = elapsed * Sim.WorldSimulation.Dt;
            if (_shelfVideo != null)
            {
                _shelfVideo.externalReferenceTime = _shelfSeconds;
                if (_shelfSeconds >= _shelfVideo.length) { StopShelfPlayback(); return; }
                if (!_shelfVideo.isPlaying) _shelfVideo.Play();
            }
            if (_shelfSpeaker == null) return;
            var clip = _shelfSpeaker.clip;
            int sample = (int)(_shelfSeconds * clip.frequency);
            if (sample > clip.samples - 256) { StopShelfPlayback(); return; }
            if (!_shelfSpeaker.isPlaying || Math.Abs(_shelfSpeaker.timeSamples - sample) > clip.frequency / 10)
            {
                _shelfSpeaker.timeSamples = sample;
                if (!_shelfSpeaker.isPlaying) _shelfSpeaker.Play();
            }
            if (!clip.GetData(_shelfAudioWindow, sample)) return;
            float power = 0f;
            foreach (float s in _shelfAudioWindow) power += s * s;
            float rms = Mathf.Sqrt(power / _shelfAudioWindow.Length);
            foreach (var actor in _babies)
            {
                Transform ear = actor.Body.RigPivot("leftEar");
                if (ear == null || !ReceivesShelfSignal(actor, ear.position, out float distance)) continue;
                float heard = rms / (1f + distance * distance);
                if (heard > .008f)
                    RecordShelfExposure(actor, "audio", 0, $"pcmSample={sample}; heardRms={heard:F4}");
            }
        }

        void ObserveShelfImage(Actor actor)
        {
            if (!_shelfReady || _shelfScreenMaterial == null ||
                (_shelfVideo != null && _lastShelfVideoFrame < 0)) return;
            bool left = actor.State.Ocular.LeftOpen;
            Camera eye = left ? _eye : _rightEye;
            var raw = left ? _leftDirect : _rightDirect;
            Vector3 point = eye.WorldToViewportPoint(_shelfStage.transform.position);
            if (point.z <= 0f || point.x is < .05f or > .95f || point.y is < .05f or > .95f ||
                !ReceivesShelfSignal(actor, eye.transform.position, out _)) return;
            int x = (int)(point.x * BinocularVision.Width);
            int y = (int)(point.y * BinocularVision.Height);
            int offset = (y * BinocularVision.Width + x) * 4;
            if (raw[offset + 3] == 0) return;
            RecordShelfExposure(actor, "vision", _shelfPage,
                $"retinalRgb=#{raw[offset]:X2}{raw[offset + 1]:X2}{raw[offset + 2]:X2}; frame={_lastShelfVideoFrame}");
            if (_shelfPages != null && _shelfRequestedByLearner && _shelfPage + 1 < _shelfBookPages.Length &&
                _shelfSeconds >= (_shelfPage + 1) * 1.5f)
            {
                _shelfPage++;
                _shelfPages.text = _shelfBookPages[_shelfPage];
            }
        }

        bool ReceivesShelfSignal(Actor actor, Vector3 origin, out float distance)
        {
            Vector3 towards = _shelfStage.transform.position - origin;
            distance = towards.magnitude;
            if (distance < .04f || distance > 4f) return false;
            int hits = Physics.RaycastNonAlloc(origin, towards / distance, _shelfObstacles, distance - .025f,
                ~0, QueryTriggerInteraction.Ignore);
            if (hits == _shelfObstacles.Length) return false;
            for (int i = 0; i < hits; i++)
                if (_shelfObstacles[i].collider.GetComponentInParent<SegmentedBody>() != actor.Body) return false;
            return true;
        }

        void RecordShelfExposure(Actor actor, string channel, int page, string measurement)
        {
            if (actor.State?.Culture == null) return;
            string key = $"shelf:sensed:{_shelfStarted}:{_shelfPlaying.Id}:{channel}:{page}";
            if (actor.State.Library.GetOrNull(key) != null) return;
            actor.State.Library.AppendExperience(key, "Sensed a local media presentation",
                $"catalog={_shelfPlaying.Id}; kind={_shelfPlaying.Claim}; medium={_shelfPlaying.Medium}; " +
                $"digest={_shelfPlaying.Digest ?? "built-in"}; attribution={_shelfPlaying.Attribution}; claimSource=catalog-declaration; page={page}; selection={(_shelfRequestedByLearner ? "learner" : "researcher")}; {measurement}",
                .5f, _sim.TickCount, "firsthand-media-" + channel);
        }

        void StopShelfPlayback()
        {
            if (_shelfLoad != null) StopCoroutine(_shelfLoad);
            _shelfLoad = null;
            if (_shelfSpeaker != null && _shelfSpeaker.clip != null) Destroy(_shelfSpeaker.clip);
            if (_shelfVideo != null) _shelfVideo.Stop();
            if (_shelfStage != null) Destroy(_shelfStage);
            if (_shelfScreenMaterial != null) Destroy(_shelfScreenMaterial);
            if (_shelfImage != null) Destroy(_shelfImage);
            _shelfStage = null; _shelfVideo = null; _shelfSpeaker = null; _shelfScreenMaterial = null;
            _shelfImage = null; _shelfPages = null; _shelfAudioWindow = null; _shelfBookPages = null;
            _shelfPlaying = null; _shelfReady = false; _lastShelfVideoFrame = -1; _shelfPage = 0;
        }
    }
}
