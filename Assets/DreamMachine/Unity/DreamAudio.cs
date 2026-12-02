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
            Player.Director.Fill(Slot, data, channels);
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
            _outgoing = Bed("Bed A", 0);
            _incoming = Bed("Bed B", 1);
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
            source.volume = 1f;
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
                source.spatialBlend = 1f;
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

    /// <summary>Eight live voices. Everyone else stays an event.</summary>
    public sealed class DreamAudioRig : MonoBehaviour
    {
        public static DreamAudioRig Instance { get; private set; }
        public AmbiencePlayer Ambience { get; private set; }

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
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000) rate = 44100;
            Ambience = AmbiencePlayer.Ensure(rate);
            for (int i = 0; i < _stubs.Length; i++)
            {
                var go = new GameObject("Voice " + i);
                go.transform.SetParent(transform, false);
                _stubs[i] = go.AddComponent<HumanVoiceStub>();
                _stubs[i].Agent = -1;
                _stubs[i].SetLive(false);
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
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
            for (int i = 0; i < count; i++)
            {
                Vector3 delta = _points[i] - ear;
                _distance[i] = delta.magnitude;
            }
            VoiceRenderGate.MarkNearest(_distance, count, _mark, VoiceRenderGate.DefaultNearest);
            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                if (_mark[i] == 0) continue;
                HumanVoiceStub voice = _stubs[slot];
                if (voice.Agent != i)
                {
                    voice.Agent = i;
                    voice.FadeIn();
                }
                voice.transform.position = _points[i];
                voice.Publish(_frames[i]);
                voice.SetLive(true);
                slot++;
            }
            for (; slot < _stubs.Length; slot++)
            {
                _stubs[slot].Agent = -1;
                _stubs[slot].SetLive(false);
            }
        }
    }
}
