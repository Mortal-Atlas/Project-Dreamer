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

        public void Follow(Outing outing, IPlaceAssets assets, int holidayDecoration)
        {
            HolidayOverlay = holidayDecoration;
            string next = TownLocations.Get(outing.Destination).SceneName;
            bool have = assets != null && assets.HasGeometry(next);
            if (outing.TicksLeft > 0 || outing.Here != outing.Destination)
            {
                Preloaded = outing.Destination;
                PreloadedScene = next;
                PreloadReady = true;
                UsingPlaceholder = !have;
                return;
            }
            PreviousUnloaded = Loaded != outing.Destination;
            Loaded = outing.Destination;
            LoadedScene = next;
            Preloaded = outing.Destination;
            PreloadReady = false;
            UsingPlaceholder = !have;
        }
    }
}
