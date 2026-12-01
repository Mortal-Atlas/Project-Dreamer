using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Human-only playback hook. It writes no samples and does not call Piper.
    /// </summary>
    public sealed class HumanVoiceStub : MonoBehaviour, IHumanVoiceRender, IPiperPlayback
    {
        public int NearestCap = VoiceRenderGate.DefaultNearest;

        public int SelectHeard(float[] distance, int count, byte[] render)
        {
            int cap = NearestCap > 0 ? NearestCap : VoiceRenderGate.DefaultNearest;
            return VoiceRenderGate.MarkNearest(distance, count, render, cap);
        }

        public void Render(in SourceFilterEvent frame) { }

        public void Speak(int speakerId, int tick, string text) { }
    }
}
