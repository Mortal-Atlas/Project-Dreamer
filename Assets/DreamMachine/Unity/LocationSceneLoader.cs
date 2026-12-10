using System.Collections;
using DreamMachine.Social;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Applies a LocationLoader choice. Set trips preload the next additive scene,
    /// fade the camera through white, then unload the previous scene.
    /// This does not edit the home scene and does not play audio.
    /// </summary>
    public sealed class LocationSceneLoader : MonoBehaviour
    {
        public string Shown = "";
        public bool Placeholder;
        public LocationLoader Loader = new LocationLoader();

        SetPreviewWalker _walker;
        Transform[] _householdActors;
        Image _fade;
        bool _busy;
        bool _loadDone;
        float _elapsed;
        float _fadeSeconds;

        public void BindHouseholdActors(Transform[] actors)
        {
            _householdActors = actors;
        }

        void Awake()
        {
            if (GetComponent<LocationSceneLoader>() != null)
                DontDestroyOnLoad(gameObject);
        }

        public void NoteCurrent(string locationId)
        {
            if (!LocationSets.IsId(Loader.LoadedScene))
                Loader.LoadedScene = locationId;
            // Integrate real household actors when DreamMachineApp is active; never substitute SetPreviewWalker.
            if (DreamMachineApp.Active != null || (_householdActors != null && _householdActors.Length > 0))
                return;
            if (_walker == null)
                _walker = SetPreviewWalker.Create(SpawnPoint(LocationSets.DefaultSpawn(locationId)));
        }

        public void WalkTo(string target, string spawn)
        {
            if (_busy) return;
            if (!LocationSets.HasBuiltScene(target))
            {
                Debug.Log("The " + target + " door is a target only. This branch does not build that room.");
                return;
            }
            if (!Loader.HandOff(target, spawn, LocationLoader.DefaultBlendSeconds)) return;
            _busy = true;
            _loadDone = false;
            _elapsed = 0f;
            _fadeSeconds = Loader.BlendSeconds;
            EnsureFade();
            StartCoroutine(LoadThenWait(target));
        }

        /// <summary>
        /// PD3.3: Non-blocking asynchronous prefetch for predicted outing destinations with duplicate-manager stripping.
        /// </summary>
        public bool PrefetchDestination(string target)
        {
            if (string.IsNullOrWhiteSpace(target) || !LocationSets.HasBuiltScene(target)) return false;
            Scene loaded = SceneManager.GetSceneByName(target);
            if (loaded.isLoaded) return true;
            StartCoroutine(PrefetchAsync(target));
            return true;
        }

        IEnumerator PrefetchAsync(string target)
        {
            Scene loaded = SceneManager.GetSceneByName(target);
            if (loaded.isLoaded) yield break;
            AsyncOperation op = SceneManager.LoadSceneAsync(target, LoadSceneMode.Additive);
            while (op != null && !op.isDone) yield return null;
            loaded = SceneManager.GetSceneByName(target);
            if (loaded.isLoaded && DreamMachineApp.Active != null)
                StripDuplicateSceneManagers(loaded);
        }

        public Vector3 SpawnPoint(string spawnId)
        {
            var marks = FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < marks.Length; i++)
                if (marks[i].name == "spawn-" + spawnId) return marks[i].position;
            return _walker != null ? _walker.transform.position : Vector3.zero;
        }

        public void Apply(LocationLoader loader)
        {
            if (loader == null) return;
            Loader = loader;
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

        IEnumerator LoadThenWait(string target)
        {
            if (LocationSets.HasBuiltScene(target))
            {
                Scene loaded = SceneManager.GetSceneByName(target);
                if (!loaded.isLoaded)
                {
                    AsyncOperation op = SceneManager.LoadSceneAsync(target, LoadSceneMode.Additive);
                    while (op != null && !op.isDone) yield return null;
                    loaded = SceneManager.GetSceneByName(target);
                }
                if (loaded.isLoaded && DreamMachineApp.Active != null)
                    StripDuplicateSceneManagers(loaded);
            }
            _loadDone = true;
        }

        static void StripDuplicateSceneManagers(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                // Role-aware camera check: preserve explicit SensorCamera / learner eye cameras; disable duplicate MainCameras only.
                var cams = roots[i].GetComponentsInChildren<Camera>(true);
                for (int c = 0; c < cams.Length; c++)
                {
                    if (cams[c] == Camera.main) continue;
                    if (cams[c].CompareTag("MainCamera"))
                        cams[c].gameObject.SetActive(false);
                }
                // Keep single observer AudioListener; actor-local AudioSources remain intact.
                var listeners = roots[i].GetComponentsInChildren<AudioListener>(true);
                for (int l = 0; l < listeners.Length; l++)
                    listeners[l].enabled = false;
                var events = roots[i].GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true);
                for (int e = 0; e < events.Length; e++)
                    events[e].gameObject.SetActive(false);
            }
        }

        bool IsAnyHouseholdActorInScene(Scene scene)
        {
            if (_householdActors == null || !scene.IsValid()) return false;
            for (int i = 0; i < _householdActors.Length; i++)
            {
                if (_householdActors[i] != null && _householdActors[i].gameObject.scene == scene)
                    return true;
            }
            return false;
        }

        void Update()
        {
            if (!_busy) return;
            _elapsed += Time.unscaledDeltaTime;
            float u = _fadeSeconds <= 0.0001f ? 1f : Mathf.Clamp01(_elapsed / _fadeSeconds);
            float alpha = u < 0.5f ? u * 2f : (1f - u) * 2f;
            if (_fade != null) _fade.color = new Color(1f, 1f, 1f, alpha);
            if (!_loadDone || _elapsed < _fadeSeconds) return;
            string previous = Loader.BlendFrom;
            Loader.FinishHandOff();
            if (_walker != null)
                _walker.transform.position = SpawnPoint(Loader.HandOffSpawn) + Vector3.up * 0.1f;
            if (Loader.PreviousUnloaded && LocationSets.HasBuiltScene(previous))
            {
                Scene old = SceneManager.GetSceneByName(previous);
                if (old.isLoaded && !IsAnyHouseholdActorInScene(old)) SceneManager.UnloadSceneAsync(previous);
            }
            if (_fade != null) _fade.color = new Color(1f, 1f, 1f, 0f);
            _busy = false;
        }

        void EnsureFade()
        {
            if (_fade != null) return;
            var canvasGo = new GameObject("Set fade");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            var imageGo = new GameObject("White");
            imageGo.transform.SetParent(canvasGo.transform, false);
            _fade = imageGo.AddComponent<Image>();
            _fade.color = new Color(1f, 1f, 1f, 0f);
            _fade.rectTransform.anchorMin = Vector2.zero;
            _fade.rectTransform.anchorMax = Vector2.one;
            _fade.rectTransform.offsetMin = Vector2.zero;
            _fade.rectTransform.offsetMax = Vector2.zero;
        }
    }

    public sealed class SetPreviewWalker : MonoBehaviour
    {
        float _yaw;

        public static SetPreviewWalker Create(Vector3 position)
        {
            var go = new GameObject("Set walker");
            go.transform.position = position + Vector3.up * 0.1f;
            var body = go.AddComponent<SetPreviewWalker>();
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "body";
            capsule.transform.SetParent(go.transform, false);
            capsule.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            Object.Destroy(capsule.GetComponent<Collider>());
            var sphere = go.AddComponent<SphereCollider>();
            sphere.center = new Vector3(0f, 0.9f, 0f);
            sphere.radius = 0.35f;
            var bodyRb = go.AddComponent<Rigidbody>();
            bodyRb.isKinematic = true;
            bodyRb.useGravity = false;
            var eye = new GameObject("Eye");
            eye.transform.SetParent(go.transform, false);
            eye.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            var camera = eye.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.tag = "MainCamera";
            Object.DontDestroyOnLoad(go);
            return body;
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (keys.qKey.isPressed) _yaw -= 80f * Time.unscaledDeltaTime;
            if (keys.eKey.isPressed) _yaw += 80f * Time.unscaledDeltaTime;
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
                _yaw += mouse.delta.x.ReadValue() * 0.12f;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 move = Vector3.zero;
            if (keys.wKey.isPressed) move += transform.forward;
            if (keys.sKey.isPressed) move -= transform.forward;
            if (keys.dKey.isPressed) move += transform.right;
            if (keys.aKey.isPressed) move -= transform.right;
            if (move.sqrMagnitude > 0f)
                transform.position += move.normalized * (4f * Time.unscaledDeltaTime);
        }
    }

    public sealed class SetDoor : MonoBehaviour
    {
        public string Target;
        public string Spawn;

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent<SetPreviewWalker>() == null) return;
            LocationSceneLoader host = FindFirstObjectByType<LocationSceneLoader>();
            if (host != null) host.WalkTo(Target, Spawn);
        }
    }
}
