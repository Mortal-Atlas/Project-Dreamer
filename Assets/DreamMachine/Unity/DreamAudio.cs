using DreamMachine.Audio;
using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>One half of a bed crossfade. The fade itself lives on <see cref="AmbienceDirector"/>.</summary>
    public sealed class AmbienceBedAudio : MonoBehaviour
    {
        public AmbiencePlayer Player;
        public int Slot;

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (Player == null || Player.Director == null || data == null) return;
            if (Player.CurrentGain <= 0.0005f)
            {
                for (int i = 0; i < data.Length; i++) data[i] = 0f;
                return;
            }
            Player.Director.Fill(Slot, data, channels);
            float gain = Player.CurrentGain;
            for (int i = 0; i < data.Length; i++)
            {
                float s = data[i] * gain;
                if (!float.IsFinite(s)) s = 0f;
                if (s > 0.35f) s = 0.35f;
                else if (s < -0.35f) s = -0.35f;
                data[i] = s;
            }
        }
    }

    /// <summary>
    /// Positions each bed on the GameObject named for its location id.
    /// A scene AudioReverbZone supplies the room. Synthetic room is only the fallback.
    /// </summary>
    public sealed class AmbiencePlayer : MonoBehaviour
    {
        public static AmbiencePlayer Instance { get; private set; }
        public AmbienceDirector Director { get; private set; }
        public float CurrentGain { get; private set; }

        AudioSource _outgoing;
        AudioSource _incoming;
        Transform _mark0;
        Transform _mark1;
        string _name0 = "";
        string _name1 = "";
        int _retry;

        public static AmbiencePlayer Ensure(int sampleRate)
        {
            if (Instance != null) return Instance;
            var root = new GameObject("Ambience");
            DontDestroyOnLoad(root);
            var player = root.AddComponent<AmbiencePlayer>();
            player.Boot(sampleRate);
            return player;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Boot(int sampleRate)
        {
            Director = new AmbienceDirector(sampleRate);
            CurrentGain = 0f;
            _outgoing = Bed("Bed A", 0);
            _incoming = Bed("Bed B", 1);
        }

        public void SetGain(float gain)
        {
            CurrentGain = Mathf.Clamp(gain, 0f, 0.5f);
            if (_outgoing != null) _outgoing.volume = CurrentGain > 0.0005f ? 1f : 0f;
            if (_incoming != null) _incoming.volume = CurrentGain > 0.0005f ? 1f : 0f;
        }

        AudioSource Bed(string name, int slot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.priority = 32;
            source.volume = 0f;
            int rate = Director.SampleRate;
            var clip = AudioClip.Create(name, rate, 1, rate, false);
            clip.SetData(new float[rate], 0);
            source.clip = clip;
            var filter = go.AddComponent<AmbienceBedAudio>();
            filter.Player = this;
            filter.Slot = slot;
            source.Play();
            return source;
        }

        /// <summary>Forwards to <see cref="AmbienceDirector.TransitionTo"/> and moves the beds onto the markers.</summary>
        public void TransitionTo(string locationId, float blendSeconds)
        {
            if (Director == null) return;
            Director.TransitionTo(locationId, blendSeconds);
            PlaceNow();
        }

        void Update()
        {
            if (Director == null) return;
            if (++_retry < 20) return;
            _retry = 0;
            PlaceNow();
        }

        void PlaceNow()
        {
            Place(_outgoing, 0, ref _mark0, ref _name0);
            Place(_incoming, 1, ref _mark1, ref _name1);
        }

        void Place(AudioSource source, int slot, ref Transform marker, ref string cached)
        {
            string id = Director.SlotLocation(slot);
            if (cached != id)
            {
                cached = id;
                marker = null;
            }
            if (marker == null) marker = FindMarker(id);
            bool zone = HasZone(marker);
            Director.SetSceneZone(id, zone);
            if (marker != null)
            {
                source.transform.position = marker.position;
                source.spatialBlend = 0.35f;
            }
            else source.spatialBlend = 0f;
        }

        static Transform FindMarker(string locationId)
        {
            if (string.IsNullOrEmpty(locationId) || locationId == AmbienceDirector.Neutral) return null;
            var named = GameObject.Find(locationId);
            if (named != null) return named.transform;
            string want = AmbienceDirector.Normalize(locationId);
            var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (AmbienceDirector.Normalize(transforms[i].name) == want) return transforms[i];
            }
            return null;
        }

        static bool HasZone(Transform marker)
        {
            if (marker == null) return false;
            if (marker.GetComponentInChildren<AudioReverbZone>(true) != null) return true;
            var scene = marker.gameObject.scene;
            if (!scene.IsValid()) return false;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].GetComponentInChildren<AudioReverbZone>(true) != null) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Managed vocal & ambience audio rig with independent Master, Voice, Ambience, and Music controls.
    /// Silence is strictly the default when no agent is actively vocalizing.
    /// </summary>
    public sealed class DreamAudioRig : MonoBehaviour
    {
        public const int MaxSimultaneousVoices = 2;
        const string PrefPrefix = "DreamMachine.Audio.v1.";

        public static DreamAudioRig Instance { get; private set; }
        public AmbiencePlayer Ambience { get; private set; }

        public float MasterVolume { get; private set; } = 0.55f;
        public float VoiceVolume { get; private set; } = 0.45f;
        public float AmbienceVolume { get; private set; } = 0.08f;
        public float MusicVolume { get; private set; } = 0.0f;
        public bool Muted { get; private set; }
        public int ActiveVoiceCount { get; private set; }

        public float EffectiveVoiceGain => Muted ? 0f : Mathf.Clamp01(MasterVolume) * Mathf.Clamp01(VoiceVolume) * 0.48f;
        public float EffectiveAmbienceGain => Muted ? 0f : Mathf.Clamp01(MasterVolume) * Mathf.Clamp01(AmbienceVolume) * 0.25f;
        public float EffectiveMusicGain => Muted ? 0f : Mathf.Clamp01(MasterVolume) * Mathf.Clamp01(MusicVolume) * 0.35f;

        readonly HumanVoiceStub[] _stubs = new HumanVoiceStub[VoiceRenderGate.DefaultNearest];
        readonly VoiceParams[] _frames = new VoiceParams[8];
        readonly Vector3[] _points = new Vector3[8];
        readonly float[] _distance = new float[8];
        readonly byte[] _mark = new byte[8];
        int _count;

        public static DreamAudioRig Ensure()
        {
            if (Instance != null) return Instance;
            var root = new GameObject("DreamAudio");
            DontDestroyOnLoad(root);
            return root.AddComponent<DreamAudioRig>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadVolumes();
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000) rate = 44100;
            Ambience = AmbiencePlayer.Ensure(rate);
            Ambience.SetGain(EffectiveAmbienceGain);
            for (int i = 0; i < _stubs.Length; i++)
            {
                var go = new GameObject("Voice " + i);
                go.transform.SetParent(transform, false);
                _stubs[i] = go.AddComponent<HumanVoiceStub>();
                _stubs[i].Agent = -1;
                _stubs[i].SetGain(0f);
                _stubs[i].SetLive(false);
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void LoadVolumes()
        {
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Master", 0.55f));
            VoiceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Voice", 0.45f));
            AmbienceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Ambience", 0.08f));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Music", 0.0f));
            Muted = PlayerPrefs.GetInt(PrefPrefix + "Muted", 0) != 0;
        }

        public void SetMasterVolume(float v) { MasterVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(PrefPrefix + "Master", MasterVolume); ApplyAmbienceGain(); }
        public void SetVoiceVolume(float v) { VoiceVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(PrefPrefix + "Voice", VoiceVolume); }
        public void SetAmbienceVolume(float v) { AmbienceVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(PrefPrefix + "Ambience", AmbienceVolume); ApplyAmbienceGain(); }
        public void SetMusicVolume(float v) { MusicVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(PrefPrefix + "Music", MusicVolume); }
        public void SetMuted(bool muted) { Muted = muted; PlayerPrefs.SetInt(PrefPrefix + "Muted", Muted ? 1 : 0); ApplyAmbienceGain(); if (Muted) SilenceAllVoices(); }

        void ApplyAmbienceGain()
        {
            if (Ambience != null) Ambience.SetGain(EffectiveAmbienceGain);
        }

        public void SilenceAllVoices()
        {
            ActiveVoiceCount = 0;
            for (int i = 0; i < _stubs.Length; i++)
            {
                if (_stubs[i] == null) continue;
                _stubs[i].Agent = -1;
                _stubs[i].SetGain(0f);
                _stubs[i].SetLive(false);
            }
        }

        public void SetVoice(int index, in VoiceParams frame, Vector3 point)
        {
            if ((uint)index >= (uint)_frames.Length) return;
            _frames[index] = frame;
            _points[index] = point;
            if (index + 1 > _count) _count = index + 1;
        }

        public void PlayNearest(int count, Vector3 ear)
        {
            if (count > _frames.Length) count = _frames.Length;
            if (count < 0) count = 0;
            ApplyAmbienceGain();

            float voiceGain = EffectiveVoiceGain;
            if (Muted || voiceGain <= 0.001f)
            {
                SilenceAllVoices();
                return;
            }

            int activeCandidates = 0;
            for (int i = 0; i < count; i++)
            {
                bool speaking = _frames[i].Loudness > 0.02f;
                if (speaking)
                {
                    Vector3 delta = _points[i] - ear;
                    _distance[i] = delta.magnitude;
                    activeCandidates++;
                }
                else
                {
                    _distance[i] = float.MaxValue;
                }
            }

            if (activeCandidates == 0)
            {
                SilenceAllVoices();
                return;
            }

            int cap = Mathf.Min(MaxSimultaneousVoices, activeCandidates);
            VoiceRenderGate.MarkNearest(_distance, count, _mark, cap);
            float perVoiceGain = voiceGain / Mathf.Sqrt(cap);
            int slot = 0;
            for (int i = 0; i < count && slot < cap; i++)
            {
                if (_mark[i] == 0 || _frames[i].Loudness <= 0.02f) continue;
                HumanVoiceStub voice = _stubs[slot];
                if (voice.Agent != i)
                {
                    voice.Agent = i;
                    voice.FadeIn();
                }
                voice.transform.position = _points[i];
                voice.Publish(_frames[i]);
                voice.SetGain(perVoiceGain);
                voice.SetLive(true);
                slot++;
            }
            ActiveVoiceCount = slot;
            for (; slot < _stubs.Length; slot++)
            {
                _stubs[slot].Agent = -1;
                _stubs[slot].SetGain(0f);
                _stubs[slot].SetLive(false);
            }
        }
    }
}
