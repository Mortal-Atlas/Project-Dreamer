using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Human-only playback hook. It writes no samples and does not call Piper.
    /// </summary>
    public sealed class HumanVoiceStub : MonoBehaviour, IHumanVoiceRender, IPiperPlayback
    {
        public void Render(in SourceFilterEvent frame) { }

        public void Speak(int speakerId, int tick, string text) { }
    }
}
