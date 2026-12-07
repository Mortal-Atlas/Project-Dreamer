using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    public static class FestivalCommissioningMenu
    {
        [MenuItem("Dream Machine/Commission 18y Arthur Festival (PlayMode)")]
        public static void LaunchFestivalInPlayMode()
        {
            if (!Application.isPlaying)
            {
                EditorUtility.DisplayDialog(
                    "Enter Play Mode First",
                    "Start Play Mode first, then invoke 'Dream Machine/Commission 18y Arthur Festival (PlayMode)' to instantiate the live University Festival scenario with 18y Arthur.",
                    "OK");
                return;
            }

            if (FestivalPlayModeCommissioning.Active != null)
            {
                Selection.activeGameObject = FestivalPlayModeCommissioning.Active.gameObject;
                return;
            }

            var host = new GameObject("S614_UniversityFestivalCommissioning");
            host.AddComponent<FestivalPlayModeCommissioning>();
            Selection.activeGameObject = host;
            MentalCanvasObservatoryWindow.OpenWindow();
        }
    }
}
