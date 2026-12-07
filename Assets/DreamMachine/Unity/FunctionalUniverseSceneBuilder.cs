using System;
using System.Collections.Generic;
using DreamMachine.Universe;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Observable Unity scene representation for one FunctionalObject in a dynamic UniverseWorldState.
    /// Preserves object identity across state updates without exposing hidden internal fault codes.
    /// </summary>
    public sealed class FunctionalObjectView : MonoBehaviour
    {
        public string ObjectId;
        public string LocationId;
        public string Category;
        public string LastObservableStatus = "";
        public Renderer StatusRenderer;

        public void RefreshFrom(FunctionalObject obj)
        {
            if (obj == null) return;
            LocationId = obj.LocationId ?? "";
            LastObservableStatus = obj.ObservableAttributes.TryGetValue("status", out string st)
                ? st
                : (obj.ObservableAttributes.TryGetValue("faultSymptom", out string fs) ? fs : "unknown");

            if (StatusRenderer != null)
            {
                Color c = string.Equals(LastObservableStatus, "healthy", StringComparison.OrdinalIgnoreCase)
                    ? new Color(0.22f, 0.78f, 0.42f)
                    : obj.ObservableAttributes.ContainsKey("faultSymptom")
                        ? new Color(0.90f, 0.48f, 0.16f)
                        : new Color(0.32f, 0.56f, 0.85f);
                StatusRenderer.sharedMaterial.color = c;
            }
        }
    }

    /// <summary>
    /// Dynamically instantiates Unity venues, location zones, and functional object representations
    /// from any UniverseWorldState or SceneDirectorSpec (University Festival, Rail Signal Station, etc.)
    /// without scripting outcomes or duplicating simulation truth.
    /// </summary>
    public sealed class FunctionalUniverseSceneBuilder : MonoBehaviour
    {
        readonly Dictionary<string, Transform> _locationRoots = new Dictionary<string, Transform>(StringComparer.Ordinal);
        readonly Dictionary<string, FunctionalObjectView> _objectViews = new Dictionary<string, FunctionalObjectView>(StringComparer.Ordinal);
        Transform _generatedRoot;

        public IReadOnlyDictionary<string, FunctionalObjectView> ObjectViews => _objectViews;
        public IReadOnlyDictionary<string, Transform> LocationRoots => _locationRoots;

        public void BuildFromWorldState(UniverseWorldState world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            ClearGeneratedScene();

            _generatedRoot = new GameObject("FunctionalUniverse_" + (world.WorldId ?? "world")).transform;
            _generatedRoot.SetParent(transform, false);

            var locOffsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            float spacing = 6.5f;
            for (int i = 0; i < world.Locations.Count; i++)
            {
                UniverseLocation loc = world.Locations[i];
                Vector3 pos = new Vector3((i % 3) * spacing, 0f, (i / 3) * spacing);
                locOffsets[loc.Id] = pos;

                GameObject room = new GameObject("Location_" + loc.Id);
                room.transform.SetParent(_generatedRoot, false);
                room.transform.localPosition = pos;
                _locationRoots[loc.Id] = room.transform;

                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Floor_" + loc.Name;
                floor.transform.SetParent(room.transform, false);
                floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
                floor.transform.localScale = new Vector3(5.0f, 0.10f, 5.0f);
                Renderer floorRend = floor.GetComponent<Renderer>();
                if (floorRend != null)
                {
                    Shader unlit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    if (unlit != null) floorRend.material = new Material(unlit) { color = new Color(0.62f, 0.64f, 0.68f) };
                }
            }

            Shader objShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var perLocCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < world.Objects.Count; i++)
            {
                FunctionalObject obj = world.Objects[i];
                string locId = obj.LocationId ?? "";
                if (!_locationRoots.TryGetValue(locId, out Transform locParent))
                {
                    locParent = _generatedRoot;
                }
                perLocCounts.TryGetValue(locId, out int idxInLoc);
                perLocCounts[locId] = idxInLoc + 1;

                PrimitiveType prim = obj.Category != null && obj.Category.Contains("signal")
                    ? PrimitiveType.Cylinder
                    : PrimitiveType.Cube;
                GameObject go = GameObject.CreatePrimitive(prim);
                go.name = "Obj_" + obj.Id;
                go.transform.SetParent(locParent, false);
                go.transform.localPosition = new Vector3(-1.5f + (idxInLoc % 3) * 1.4f, 0.45f, 0.5f + (idxInLoc / 3) * 1.4f);
                go.transform.localScale = new Vector3(0.75f, 0.75f, 0.75f);

                Renderer rend = go.GetComponent<Renderer>();
                if (rend != null && objShader != null)
                    rend.material = new Material(objShader);

                var view = go.AddComponent<FunctionalObjectView>();
                view.ObjectId = obj.Id;
                view.LocationId = locId;
                view.Category = obj.Category;
                view.StatusRenderer = rend;
                view.RefreshFrom(obj);
                _objectViews[obj.Id] = view;
            }
        }

        public void SyncVisuals(UniverseWorldState world)
        {
            if (world == null) return;
            for (int i = 0; i < world.Objects.Count; i++)
            {
                FunctionalObject obj = world.Objects[i];
                if (_objectViews.TryGetValue(obj.Id, out FunctionalObjectView view) && view != null)
                {
                    if (view.LocationId != (obj.LocationId ?? "") &&
                        _locationRoots.TryGetValue(obj.LocationId ?? "", out Transform newLoc))
                    {
                        view.transform.SetParent(newLoc, true);
                    }
                    view.RefreshFrom(obj);
                }
            }
        }

        public void ClearGeneratedScene()
        {
            _locationRoots.Clear();
            _objectViews.Clear();
            if (_generatedRoot != null)
            {
                if (Application.isPlaying) Destroy(_generatedRoot.gameObject);
                else DestroyImmediate(_generatedRoot.gameObject);
                _generatedRoot = null;
            }
        }
    }
}
