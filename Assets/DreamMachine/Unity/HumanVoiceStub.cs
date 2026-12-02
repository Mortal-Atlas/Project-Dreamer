using DreamMachine.Audio;
using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Plays one agent through the articulatory vocal tract on the audio thread.
    /// Silence is the default when not actively vocalizing, with smooth de-click ramping and soft limiting.
    /// </summary>
    public sealed class HumanVoiceStub : MonoBehaviour, IHumanVoiceRender, IPiperPlayback
    {
        public int NearestCap = VoiceRenderGate.DefaultNearest;
        public int Agent = -1;

        VoiceSynth _synth;
        VoiceSnapshot _snapshot;
        AudioSource _source;
        volatile bool _live;
        volatile float _gain;
        float _env;

        public VoiceSnapshot Snapshot => _snapshot;
        public bool IsLive => _live;

        void Awake()
        {
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000) rate = 44100;
            _synth = new VoiceSynth(rate);
            _snapshot = new VoiceSnapshot();
            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 1f;
            _source.dopplerLevel = 0f;
            _source.rolloffMode = AudioRolloffMode.Logarithmic;
            _source.minDistance = 1.5f;
            _source.maxDistance = 24f;
            _source.priority = 64;
            _source.volume = 0f;
            if (_source.clip == null)
            {
                var clip = AudioClip.Create("voice-carrier", rate, 1, rate, false);
                clip.SetData(new float[rate], 0);
                _source.clip = clip;
            }
            _source.Play();
        }

        public int SelectHeard(float[] distance, int count, byte[] render)
        {
            int cap = NearestCap > 0 ? NearestCap : VoiceRenderGate.DefaultNearest;
            return VoiceRenderGate.MarkNearest(distance, count, render, cap);
        }

        public void Render(in SourceFilterEvent frame)
        {
            if (_snapshot == null) return;
            var scale = frame.Scale;
            var shape = frame.Tract;
            MouthState mouth = default;
            mouth.TonguePosition = shape.TonguePosition;
            mouth.TongueDiameter = shape.TongueDiameter;
            mouth.LipOpening = shape.Lips;
            mouth.Jaw = shape.Lips;
            mouth.Velum = shape.Velum;
            var voice = VoiceParams.From(mouth, shape, scale, frame.Loudness);
            voice.Glottal = frame.Source.Glottal;
            voice.Oscillator = frame.Source.Oscillator;
            voice.Noise = frame.Source.Noise;
            if (frame.Source.PitchHz > 1f) voice.PitchHz = frame.Source.PitchHz;
            _snapshot.Publish(voice);
            _live = frame.Loudness > 0.02f;
        }

        public void Publish(in VoiceParams frame)
        {
            if (_snapshot == null) return;
            _snapshot.Publish(frame);
        }

        public void SetLive(bool live)
        {
            _live = live;
        }

        public void SetGain(float gain)
        {
            float clamped = Mathf.Clamp(gain, 0f, 0.65f);
            _gain = clamped;
            if (_source != null) _source.volume = clamped;
        }

        public void FadeIn()
        {
            if (_synth != null) _synth.FadeIn();
        }

        public void Speak(int speakerId, int tick, string text) { }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (data == null || channels <= 0) return;
            bool want = _live && _gain > 0.0005f;
            if (_synth == null || _snapshot == null || (!want && _env <= 0.0005f))
            {
                _env = 0f;
                for (int i = 0; i < data.Length; i++) data[i] = 0f;
                return;
            }
            _synth.Filter(_snapshot, data, channels);
            float target = want ? 1f : 0f;
            int frames = data.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                _env += (target - _env) * (want ? 0.004f : 0.006f);
                float g = _env;
                int at = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    float s = data[at + c] * g;
                    if (!float.IsFinite(s)) s = 0f;
                    // Soft safety clamp to eliminate any possibility of harsh clipping.
                    if (s > 0.7f) s = 0.7f;
                    else if (s < -0.7f) s = -0.7f;
                    data[at + c] = s;
                }
            }
        }
    }
}
