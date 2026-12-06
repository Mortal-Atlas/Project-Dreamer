using System.IO;
using DreamMachine.Social;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Builds one enclosed set. Street, store, and playground place CC0 models.
    /// The other sets are grey boxes. Home is not a scene.
    /// </summary>
    public sealed class LocationSetView : MonoBehaviour
    {
        public string LocationId = "street";
        Material _toon;
        Material _shell;

        void Awake()
        {
            if (transform.childCount > 0) return;
            _toon = Toon(new Color(0.93f, 0.86f, 0.74f));
            _shell = Toon(ShellColor(LocationId));
            BuildShell(LocationId);
            PlaceSpawns(LocationId);
            PlaceDoors(LocationId);
            PlaceSlots(LocationId);
            PlaceProps(LocationId);
            PlaceAmbience(LocationId);
            PlaceLook(LocationId);
        }

        void Start()
        {
            LocationSceneLoader host = FindFirstObjectByType<LocationSceneLoader>();
            if (host == null)
            {
                var go = new GameObject("Location scenes");
                host = go.AddComponent<LocationSceneLoader>();
            }
            host.NoteCurrent(LocationId);
        }

        void BuildShell(string id)
        {
            Size(id, out float hx, out float hz, out float height, out bool ceiling);
            Cube("floor", Vector3.zero, new Vector3(hx * 2f, 0.2f, hz * 2f), -0.1f, _shell, true);
            Wall(new Vector3(0f, height * 0.5f, hz), new Vector3(hx * 2f, height, 0.3f));
            Wall(new Vector3(0f, height * 0.5f, -hz), new Vector3(hx * 2f, height, 0.3f));
            Wall(new Vector3(hx, height * 0.5f, 0f), new Vector3(0.3f, height, hz * 2f));
            Wall(new Vector3(-hx, height * 0.5f, 0f), new Vector3(0.3f, height, hz * 2f));
            if (ceiling) Cube("ceiling", new Vector3(0f, height, 0f), new Vector3(hx * 2f, 0.2f, hz * 2f), 0f, _shell, true);
            if (id == "bus")
            {
                Cube("seat-a", new Vector3(-0.55f, 0.45f, 0.2f), new Vector3(0.7f, 0.5f, 0.7f), 0f, _shell, true);
                Cube("seat-b", new Vector3(-0.55f, 0.45f, -1.1f), new Vector3(0.7f, 0.5f, 0.7f), 0f, _shell, true);
                Cube("seat-c", new Vector3(0.55f, 0.45f, 0.2f), new Vector3(0.7f, 0.5f, 0.7f), 0f, _shell, true);
            }
            if (id == "school")
            {
                Cube("class-wall", new Vector3(3f, 1.4f, -2.2f), new Vector3(0.2f, 2.8f, 3.2f), 0f, _shell, true);
                Cube("class-wall-b", new Vector3(3f, 1.4f, 3.4f), new Vector3(0.2f, 2.8f, 2.2f), 0f, _shell, true);
                Cube("desk", new Vector3(6f, 0.4f, 2f), new Vector3(1.2f, 0.7f, 0.6f), 0f, _shell, true);
            }
            if (id == "beach")
                Cube("water", new Vector3(0f, -0.05f, 4f), new Vector3(hx * 2f, 0.1f, 6f), 0f, Toon(new Color(0.45f, 0.7f, 0.85f)), false);
            if (id == "mall")
                Cube("storefront", new Vector3(0f, 1.4f, 4f), new Vector3(10f, 2.8f, 0.3f), 0f, _shell, true);
        }

        void Wall(Vector3 position, Vector3 scale)
        {
            Cube("wall", position, scale, 0f, _shell, true);
        }

        void PlaceSpawns(string id)
        {
            for (int i = 0; i < LocationSets.Spawns.Length; i++)
            {
                LocationSets.Spawn spawn = LocationSets.Spawns[i];
                if (spawn.Location != id) continue;
                var mark = new GameObject("spawn-" + spawn.Id);
                mark.transform.SetParent(transform, false);
                mark.transform.localPosition = SpawnLocal(spawn.Id);
            }
        }

        void PlaceDoors(string id)
        {
            for (int i = 0; i < LocationSets.Doors.Length; i++)
            {
                LocationSets.Door door = LocationSets.Doors[i];
                if (door.From != id) continue;
                var go = new GameObject("door-to-" + door.Target + "-" + door.Spawn);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = DoorLocal(door.From, door.Spawn);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(0.7f, 2.2f, 0.8f);
                var link = go.AddComponent<SetDoor>();
                link.Target = door.Target;
                link.Spawn = door.Spawn;
            }
        }

        void PlaceSlots(string id)
        {
            if (id == "street")
            {
                Slot("ArtSlot_Tree", new Vector3(-6f, 0f, 4f));
                Slot("ArtSlot_Balloons", new Vector3(2f, 0f, -2f));
                Slot("ArtSlot_Banners", new Vector3(2f, 1.6f, -2f));
                Slot("ArtSlot_PartyHats", new Vector3(2.6f, 0.4f, -2f));
            }
            else if (id == "alley") Slot("ArtSlot_TrashBags", new Vector3(0.8f, 0.2f, 1f));
            else if (id == "mall") Slot("ArtSlot_Atrium", new Vector3(0f, 0f, 0f));
            else if (id == "bus") Slot("ArtSlot_BusInterior", new Vector3(0f, 0.2f, 0f));
        }

        void Slot(string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position;
        }

        void PlaceProps(string id)
        {
            if (id == "street")
            {
                Prop("street/road-straight.glb", new Vector3(0f, 0f, -4f), 0f, 8f);
                Prop("street/road-straight.glb", new Vector3(0f, 0f, 4f), 0f, 8f);
                Prop("street/road-intersection.glb", new Vector3(0f, 0f, 0f), 0f, 8f);
                Prop("street/building-a.glb", new Vector3(7f, 0f, 2f), 180f, 1f);
                Prop("street/building-b.glb", new Vector3(-7f, 0f, -2f), 0f, 1f);
                Prop("street/sedan.glb", new Vector3(3.2f, 0f, 1.5f), 90f, 1f);
                Prop("street/light-curved.glb", new Vector3(4.5f, 0f, -5f), 0f, 1f);
                Prop("street/light-curved.glb", new Vector3(-4.5f, 0f, 5f), 180f, 1f);
            }
            else if (id == "store")
            {
                Prop("store/shelf-boxes.glb", new Vector3(-2.2f, 0f, 1.5f), 0f, 1f);
                Prop("store/shelf-boxes.glb", new Vector3(2.2f, 0f, 1.5f), 0f, 1f);
                Prop("store/freezer.glb", new Vector3(-4.2f, 0f, -1f), 90f, 1f);
                Prop("store/cash-register.glb", new Vector3(0.4f, 0f, 2.4f), 180f, 1f);
                Prop("store/shopping-cart.glb", new Vector3(3f, 0f, -2f), 20f, 1f);
            }
            else if (id == "playground")
                Prop("playground/playground.glb", new Vector3(6.7f, 0f, 0.15f), 0f, 0.5f);
        }

        void Prop(string file, Vector3 position, float yaw, float scale)
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Sets", file);
            GlbToon.Place(transform, path, _toon, position, yaw, scale);
        }

        void PlaceAmbience(string id)
        {
            var marker = new GameObject(id);
            marker.transform.SetParent(transform, false);
            marker.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var zoneGo = new GameObject("Reverb");
            zoneGo.transform.SetParent(transform, false);
            zoneGo.transform.localPosition = marker.transform.localPosition + new Vector3(0.5f, 0f, 0f);
            var zone = zoneGo.AddComponent<AudioReverbZone>();
            Size(id, out float hx, out float hz, out _, out _);
            zone.minDistance = 1.5f;
            zone.maxDistance = Mathf.Sqrt(hx * hx + hz * hz);
            if (id == "store" || id == "bus") zone.reverbPreset = AudioReverbPreset.Room;
            else if (id == "school") zone.reverbPreset = AudioReverbPreset.Hallway;
            else if (id == "mall") zone.reverbPreset = AudioReverbPreset.Auditorium;
            else if (id == "alley") zone.reverbPreset = AudioReverbPreset.Alley;
            else
            {
                zone.reverbPreset = AudioReverbPreset.Plain;
                zone.decayTime = 0.35f;
            }
        }

        void PlaceLook(string id)
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.rotation = Quaternion.Euler(50f, -28f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.78f, 0.7f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.28f, 0.24f);

            var volumeGo = new GameObject("Look");
            volumeGo.transform.SetParent(transform, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            Tonemapping tone = profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
            Bloom bloom = profile.Add<Bloom>();
            bloom.intensity.Override(0.3f);
            bloom.threshold.Override(1.1f);
            Vignette vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.2f);

            Size(id, out float hx, out float hz, out float height, out _);
            var probeGo = new GameObject("Reflection");
            probeGo.transform.SetParent(transform, false);
            probeGo.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.resolution = 128;
            probe.size = new Vector3(hx * 2f, height, hz * 2f);
        }

        void Cube(string name, Vector3 position, Vector3 scale, float yBias, Material material, bool solid)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position + new Vector3(0f, yBias, 0f);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Destroy(go.GetComponent<Collider>());
        }

        Material Toon(Color color)
        {
            Shader shader = Shader.Find("DreamMachine/Toon");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            return material;
        }

        static Color ShellColor(string id)
        {
            if (id == "bus") return new Color(0.95f, 0.78f, 0.15f);
            if (id == "beach") return new Color(0.86f, 0.78f, 0.55f);
            if (id == "store") return new Color(0.82f, 0.8f, 0.74f);
            if (id == "playground") return new Color(0.55f, 0.72f, 0.45f);
            return new Color(0.72f, 0.7f, 0.66f);
        }

        static void Size(string id, out float hx, out float hz, out float height, out bool ceiling)
        {
            ceiling = id == "store" || id == "school" || id == "bus" || id == "mall" || id == "alley";
            height = id == "bus" ? 2.3f : 4f;
            if (id == "street") { hx = 12f; hz = 10f; }
            else if (id == "store") { hx = 6f; hz = 5f; }
            else if (id == "playground") { hx = 18f; hz = 12f; }
            else if (id == "school") { hx = 9f; hz = 7f; }
            else if (id == "bus") { hx = 1.3f; hz = 4f; }
            else if (id == "beach") { hx = 12f; hz = 10f; }
            else if (id == "alley") { hx = 2.2f; hz = 7f; }
            else { hx = 11f; hz = 8f; }
        }

        static Vector3 SpawnLocal(string id)
        {
            switch (id)
            {
                case "street-hub": return Vector3.zero;
                case "street-from-store": return new Vector3(8f, 0f, 0f);
                case "street-from-playground": return new Vector3(-8f, 0f, 0f);
                case "street-from-school": return new Vector3(0f, 0f, 7f);
                case "street-from-bus": return new Vector3(8f, 0f, 6f);
                case "street-from-beach": return new Vector3(0f, 0f, -7f);
                case "street-from-alley": return new Vector3(-8f, 0f, -6f);
                case "street-from-mall": return new Vector3(6f, 0f, 7f);
                case "street-from-home": return new Vector3(-8f, 0f, 6f);
                case "store-door": return new Vector3(0f, 0f, -2.4f);
                case "playground-gate": return new Vector3(0f, 0f, -8f);
                case "school-hall": return new Vector3(-2f, 0f, -4f);
                case "school-class": return new Vector3(6f, 0f, 2f);
                case "bus-door": return new Vector3(0f, 0f, -1.4f);
                case "beach-path": return new Vector3(0f, 0f, -6f);
                case "alley-mouth": return new Vector3(0f, 0f, -4f);
                case "mall-concourse": return new Vector3(0f, 0f, -4f);
                default: return Vector3.zero;
            }
        }

        static Vector3 DoorLocal(string from, string spawn)
        {
            if (from == "street")
            {
                switch (spawn)
                {
                    case "store-door": return new Vector3(10.4f, 1.1f, 0f);
                    case "playground-gate": return new Vector3(-10.4f, 1.1f, 0f);
                    case "school-hall": return new Vector3(0f, 1.1f, 8.6f);
                    case "bus-door": return new Vector3(10.4f, 1.1f, 6f);
                    case "beach-path": return new Vector3(0f, 1.1f, -8.6f);
                    case "alley-mouth": return new Vector3(-10.4f, 1.1f, -6f);
                    case "mall-concourse": return new Vector3(6f, 1.1f, 8.6f);
                    default: return new Vector3(-10.4f, 1.1f, 6f);
                }
            }
            if (from == "school" && spawn == "school-class") return new Vector3(3.1f, 1.1f, 1.2f);
            if (from == "school" && spawn == "school-hall") return new Vector3(2.5f, 1.1f, 1.2f);
            if (from == "store") return new Vector3(0f, 1.1f, -4.2f);
            if (from == "playground") return new Vector3(0f, 1.1f, -10.6f);
            if (from == "bus") return new Vector3(0f, 1.1f, -3.4f);
            if (from == "beach") return new Vector3(0f, 1.1f, -8.6f);
            if (from == "alley") return new Vector3(0f, 1.1f, -6.2f);
            if (from == "mall") return new Vector3(0f, 1.1f, -6.8f);
            if (from == "school") return new Vector3(0f, 1.1f, -6.2f);
            return new Vector3(0f, 1.1f, 0f);
        }
    }
}
