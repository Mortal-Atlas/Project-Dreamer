using DreamMachine.Sim;
using UnityEngine;
using UnityEngine.EventSystems;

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

    public sealed class ShellWindowHandle : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        public RectTransform Target;
        public bool Resize;

        public void OnBeginDrag(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData)
        {
            if (Target == null) return;
            float scale = 1f;
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.scaleFactor > 0.01f) scale = canvas.scaleFactor;
            Vector2 delta = eventData.delta / scale;
            if (Resize)
            {
                HouseholdShellText.Resize(Target.sizeDelta.x, Target.sizeDelta.y, delta.x, -delta.y, 220f, 180f, 720f, 900f, out float w, out float h);
                Target.sizeDelta = new Vector2(w, h);
            }
            else
            {
                HouseholdShellText.Move(Target.anchoredPosition.x, Target.anchoredPosition.y, delta.x, delta.y, -1600f, 40f, -900f, 40f, out float x, out float y);
                Target.anchoredPosition = new Vector2(x, y);
            }
        }
    }
}
