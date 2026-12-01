namespace DreamMachine.Social
{
    /// <summary>True when a location's real geometry is already in the media cache.</summary>
    public interface IPlaceAssets
    {
        bool HasGeometry(string sceneName);
    }

    public sealed class MediaPlaceAssets : IPlaceAssets
    {
        readonly MediaCache _cache;
        public MediaPlaceAssets(MediaCache cache) { _cache = cache; }
        public bool HasGeometry(string sceneName) => _cache != null && _cache.Find(sceneName) != null;
    }

    public sealed class MissingPlaceAssets : IPlaceAssets
    {
        public bool HasGeometry(string sceneName) => false;
    }

    /// <summary>
    /// Loads the next place during the walk and unloads the previous one on arrival.
    /// Missing packs use primitive placeholders. Holiday overlays are optional.
    /// </summary>
    public sealed class LocationLoader
    {
        public LocationId Loaded = LocationId.Home;
        public LocationId Preloaded = LocationId.Home;
        public bool PreloadReady;
        public bool PreviousUnloaded;
        public bool UsingPlaceholder;
        public int HolidayOverlay = -1;
        public string LoadedScene = "TownHome";
        public string PreloadedScene = "";
        public const float DefaultBlendSeconds = 0.6f;
        public float BlendSeconds;
        public bool Blending;
        public string BlendFrom = "";
        public string HandOffSpawn = "";
        public CarriedAgent[] Party = System.Array.Empty<CarriedAgent>();

        public int ResidentCount =>
            PreloadReady && PreloadedScene != LoadedScene ? 2 : (string.IsNullOrEmpty(LoadedScene) ? 0 : 1);

        public static string SetFor(LocationId id)
        {
            switch (id)
            {
                case LocationId.Store: return "store";
                case LocationId.School: return "school";
                case LocationId.Mall: return "mall";
                case LocationId.Woods: return "playground";
                case LocationId.Beach: return "beach";
                case LocationId.Party: return "street";
                default: return "home";
            }
        }

        public void Follow(Outing outing, IPlaceAssets assets, int holidayDecoration)
        {
            HolidayOverlay = holidayDecoration;
            string next = TownLocations.Get(outing.Destination).SceneName;
            bool have = assets != null && assets.HasGeometry(next);
            string setId = SetFor(outing.Destination);
            string spawn = LocationSets.DefaultSpawn(setId);
            if (outing.TicksLeft > 0 || outing.Here != outing.Destination)
            {
                Preloaded = outing.Destination;
                PreloadReady = true;
                UsingPlaceholder = !have;
                HandOff(setId, spawn, DefaultBlendSeconds);
                return;
            }
            PreviousUnloaded = Loaded != outing.Destination;
            Loaded = outing.Destination;
            Preloaded = outing.Destination;
            UsingPlaceholder = !have;
            if (GoTo(setId, spawn, 0f)) PreloadReady = false;
            else
            {
                LoadedScene = setId;
                PreloadedScene = setId;
                PreloadReady = false;
            }
        }

        /// <summary>
        /// Preloads the next set and starts the door blend. The current set stays loaded.
        /// Does not change <see cref="Party"/>.
        /// </summary>
        public bool HandOff(string locationId, string spawnId, float blendSeconds)
        {
            if (!(blendSeconds >= 0f)) return false;
            if (!LocationSets.TrySpawn(locationId, spawnId)) return false;
            BlendFrom = LoadedScene ?? "";
            HandOffSpawn = spawnId;
            BlendSeconds = blendSeconds;
            bool changing = BlendFrom != locationId;
            PreloadedScene = locationId;
            PreloadReady = changing;
            Blending = changing && blendSeconds > 0f;
            AmbienceHook.Notify(locationId, blendSeconds);
            return true;
        }

        /// <summary>Unloads the previous set after the blend. Party tokens stay as they were.</summary>
        public bool FinishHandOff()
        {
            if (string.IsNullOrEmpty(PreloadedScene)) return false;
            PreviousUnloaded = LoadedScene != PreloadedScene;
            LoadedScene = PreloadedScene;
            PreloadReady = false;
            Blending = false;
            return true;
        }

        public bool GoTo(string locationId, string spawnId, float blendSeconds)
        {
            return HandOff(locationId, spawnId, blendSeconds) && FinishHandOff();
        }
    }
}
