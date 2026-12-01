using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Applies a LocationLoader choice. Missing scenes get a few primitive cubes.
    /// This does not edit the home scene.
    /// </summary>
    public sealed class LocationSceneLoader : MonoBehaviour
    {
        public string Shown = "";
        public bool Placeholder;

        public void Apply(LocationLoader loader)
        {
            if (loader == null) return;
            Shown = loader.LoadedScene;
            Placeholder = loader.UsingPlaceholder;
            if (!loader.UsingPlaceholder) return;
            if (transform.childCount > 0) return;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "placeholder-ground";
            ground.transform.SetParent(transform, false);
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "placeholder-block";
            block.transform.SetParent(transform, false);
            block.transform.localPosition = new Vector3(0f, 0.5f, 2f);
        }
    }
}
