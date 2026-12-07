using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    public static class EmbodimentValidator
    {
        [MenuItem("Dream Machine/Count body overlaps")]
        public static void Count()
        {
            int total = 0;
            EmbodimentDriver[] bodies = Object.FindObjectsByType<EmbodimentDriver>(FindObjectsSortMode.None);
            for (int i = 0; i < bodies.Length; i++)
            {
                int n = bodies[i].CountOverlaps();
                total += n;
                Debug.Log(bodies[i].name + " overlaps " + n + " stage " + bodies[i].ShownStage, bodies[i]);
            }
            Debug.Log("Embodiment overlap total " + total + " (target 0)");
        }
    }
}
