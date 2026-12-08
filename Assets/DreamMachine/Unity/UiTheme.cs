using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public static class UiTheme
    {
        public static readonly Color Bar = new Color(0.137f, 0.188f, 0.243f, 0.96f);
        public static readonly Color Card = new Color(0.208f, 0.267f, 0.329f, 0.94f);
        public static readonly Color TabOn = new Color(0.322f, 0.420f, 0.514f, 1f);
        public static readonly Color TabOff = new Color(0.208f, 0.267f, 0.329f, 1f);
        public static readonly Color Ink = new Color(0.93f, 0.94f, 0.95f, 1f);
        public static readonly Color Muted = new Color(0.75f, 0.78f, 0.82f, 1f);
        public const float BarHeight = 52f;
        public const float Portrait = 72f;
        public const float InspectorWidth = 300f;
        public const int Title = 18;
        public const int Body = 15;
        public const int Button = 14;
    }
}
