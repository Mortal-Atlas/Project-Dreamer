using DreamMachine.Audio;
using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Plays one agent through the tract on the audio thread. Piper playback stays empty.
    /// The callback does not allocate. Far agents are left silent by the rig.
    /// </summary>
    public sealed class HumanVoiceStub : MonoBehaviour, IHumanVoiceRender, IPiperPlayback
    {
        public int NearestCap = VoiceRenderGate.DefaultNearest;
        public int Agent = -1;

        VoiceSynth _synth;
        VoiceSnapshot _snapshot;
        bool _live;

        public VoiceSnapshot Snapshot => _snapshot;

        void Awake()
        {
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000) rate = 44100;
            _synth = new VoiceSynth(rate);
            _snapshot = new VoiceSnapshot();
            var source = GetComponent<AudioSource>();
            if (source == null) source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1.2f;
            source.maxDistance = 28f;
            source.priority = 64;
            if (source.clip == null)
            {
                var clip = AudioClip.Create("voice-carrier", rate, 1, rate, false);
                clip.SetData(new float[rate], 0);
                source.clip = clip;
            }
            source.Play();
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
            _live = frame.Loudness > 0.01f;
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

        public void FadeIn()
        {
            if (_synth != null) _synth.FadeIn();
        }

        public void Speak(int speakerId, int tick, string text) { }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (data == null) return;
            if (_synth == null || _snapshot == null || !_live)
            {
                for (int i = 0; i < data.Length; i++) data[i] = 0f;
                return;
            }
            _synth.Filter(_snapshot, data, channels);
        }
    }
}
