using DreamMachine.Brain;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Large timeline buttons for mouse and touch. The actions only record which one was pressed.
    /// </summary>
    public sealed class MemoryReplayView : MonoBehaviour
    {
        public string LastAction = "";
        public ReplayFilter Filter = ReplayFilter.Any();
        public int ScrubDay;
        static readonly string[] Chips = { "Person", "Place", "Holiday", "Feeling", "Pinned", "I", "II", "III" };

        void OnGUI()
        {
            float width = Mathf.Min(Screen.width - 40f, 720f);
            float x = 20f;
            float y = 20f;
            GUI.Box(new Rect(x, y, width, 420f), "Memory replay");
            y += 48f;
            GUI.Label(new Rect(x + 16f, y, width - 32f, 36f), "Day " + ScrubDay);
            y += 40f;
            ScrubDay = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(x + 16f, y, width - 32f, 40f), ScrubDay, 0f, 360f));
            y += 48f;
            float button = (width - 48f) / 4f;
            if (GUI.Button(new Rect(x + 16f, y, button, 72f), "Read")) LastAction = "read";
            if (GUI.Button(new Rect(x + 20f + button, y, button, 72f), "Listen")) LastAction = "listen";
            if (GUI.Button(new Rect(x + 24f + button * 2f, y, button, 72f), "Revisit")) LastAction = "revisit";
            if (GUI.Button(new Rect(x + 28f + button * 3f, y, button, 72f), "See")) LastAction = "see";
            y += 88f;
            for (int i = 0; i < Chips.Length; i++)
            {
                float cx = x + 16f + (i % 4) * 160f;
                float cy = y + (i / 4) * 64f;
                if (GUI.Button(new Rect(cx, cy, 148f, 56f), Chips[i])) LastAction = "chip:" + Chips[i];
            }
        }
    }
}
