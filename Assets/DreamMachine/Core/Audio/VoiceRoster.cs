using DreamMachine.Body;

namespace DreamMachine.Audio
{
    /// <summary>
    /// Sample playback for the nearest voices only. Every talker can still emit an utterance.
    /// The sim does not read this type.
    /// </summary>
    public sealed class VoiceRoster
    {
        public const int Cap = VoiceRenderGate.DefaultNearest;

        readonly VoiceSynth[] _synths;
        readonly byte[] _mark;
        readonly float[] _scratch;

        public int SamplesRendered { get; private set; }

        public VoiceRoster(int sampleRate, int capacity)
        {
            if (capacity < Cap) capacity = Cap;
            _mark = new byte[capacity];
            _scratch = new float[2048];
            _synths = new VoiceSynth[Cap];
            int rate = sampleRate < 8000 ? 44100 : sampleRate;
            for (int i = 0; i < Cap; i++) _synths[i] = new VoiceSynth(rate);
        }

        public int RenderNearest(float[] distance, VoiceParams[] agents, int count, float[] mix, int frames, IUtteranceSink sink)
        {
            SamplesRendered = 0;
            if (distance == null || agents == null || mix == null || count <= 0 || frames <= 0) return 0;
            if (count > distance.Length) count = distance.Length;
            if (count > agents.Length) count = agents.Length;
            if (count > _mark.Length) count = _mark.Length;
            if (frames > mix.Length) frames = mix.Length;
            int marked = VoiceRenderGate.MarkNearest(distance, count, _mark, Cap);
            if (sink != null)
            {
                for (int i = 0; i < count; i++)
                {
                    var heard = new UtteranceEvent(i, 0, (byte)PhonemeClass.Vowel, agents[i].PitchHz, agents[i].Loudness);
                    sink.Offer(heard);
                }
            }
            for (int i = 0; i < frames; i++) mix[i] = 0f;
            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                if (_mark[i] == 0) continue;
                int done = 0;
                while (done < frames)
                {
                    int n = frames - done;
                    if (n > _scratch.Length) n = _scratch.Length;
                    _synths[slot].Render(agents[i], _scratch, 0, n);
                    for (int s = 0; s < n; s++) mix[done + s] += _scratch[s];
                    done += n;
                    SamplesRendered += n;
                }
                slot++;
                if (slot >= _synths.Length) break;
            }
            return marked;
        }
    }
}
