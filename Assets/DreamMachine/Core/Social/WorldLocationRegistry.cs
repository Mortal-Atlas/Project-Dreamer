using System;
using System.Collections.Generic;

namespace DreamMachine.Social
{
    public enum LocationAvailability : byte
    {
        Unfinished = 0,
        Available = 1,
        Loaded = 2
    }

    public sealed class WorldLocationInfo
    {
        public string Id = "";
        public string DisplayName = "";
        public string Category = "";
        public LocationAvailability Status = LocationAvailability.Unfinished;
        public bool HasFunctionalEnvironment;
        public bool VisitedInGameplay;
        public float WorldX;
        public float WorldZ;
        public float EntranceX;
        public float EntranceZ;
        public float SpawnX;
        public float SpawnZ;
        public string EntranceLabel = "";
        public string[] AvailableActivities = Array.Empty<string>();
        public readonly List<string> CurrentOccupants = new List<string>();
    }

    /// <summary>
    /// Pure deterministic doorway-routing and indoor/outdoor boundary geometry shared by
    /// Unity embodiment navigation and .NET unit tests.
    /// Guarantees characters exiting the front door are never snapped back indoors and never
    /// clip through the solid south wall segments.
    /// </summary>
    public static class HouseholdNavigationMath
    {
        public const float HomeMinX = -3.75f;
        public const float HomeMaxX = 3.75f;
        public const float HomeMinZ = -2.05f;
        public const float HomeMaxZ = 4.45f;

        public const float DoorMinX = -0.55f;
        public const float DoorMaxX = 0.95f;
        public const float DoorCenterX = 0.20f;
        public const float DoorWallZ = -2.40f;
        public const float OutdoorThresholdZ = -2.65f;

        public const float HouseOuterMinX = -4.45f;
        public const float HouseOuterMaxX = 4.45f;
        public const float HouseOuterMaxZ = 5.15f;

        public const float WorldMinX = -140f;
        public const float WorldMaxX = 140f;
        public const float WorldMinZ = -140f;
        public const float WorldMaxZ = 80f;

        public static bool IsOutsideHousehold(float posZ) => posZ < OutdoorThresholdZ;

        public static void PlanDoorwayWaypoint(
            float posX, float posZ,
            float goalX, float goalZ,
            bool allowSouthDoor,
            out float waypointX, out float waypointZ)
        {
            waypointX = goalX;
            waypointZ = goalZ;
            if (!allowSouthDoor) return;

            bool startOutside = IsOutsideHousehold(posZ);
            bool goalOutside = goalZ < DoorWallZ;

            // Heading from inside the house out into the neighborhood/town:
            if (!startOutside && goalOutside)
            {
                bool alignedWithDoor = posX >= DoorMinX + 0.10f && posX <= DoorMaxX - 0.10f;
                if (!alignedWithDoor)
                {
                    waypointX = DoorCenterX;
                    waypointZ = -1.55f;
                    return;
                }
                // Walk straight through the open front doorway past the exterior threshold.
                waypointX = DoorCenterX;
                waypointZ = -3.35f;
                return;
            }

            // Returning from outdoors back inside the house:
            if (startOutside && !goalOutside && goalZ > HomeMinZ)
            {
                bool nearExteriorPorch = posZ >= -3.80f && posX >= DoorMinX + 0.10f && posX <= DoorMaxX - 0.10f;
                if (!nearExteriorPorch)
                {
                    waypointX = DoorCenterX;
                    waypointZ = -3.35f;
                    return;
                }
                waypointX = DoorCenterX;
                waypointZ = -1.55f;
            }
        }

        public static void ClampMovementPreservingOutdoorFreedom(
            float prevX, float prevZ,
            float candX, float candZ,
            bool allowSouthDoor,
            float southTravelLimit,
            out float resX, out float resZ)
        {
            float effectiveSouthLimit = Math.Min(WorldMinZ, southTravelLimit);
            bool wasOutside = IsOutsideHousehold(prevZ);

            if (wasOutside)
            {
                // Outside the home: never apply indoor room wall clamps (prevents outdoor-to-indoor snap-back).
                resX = Math.Clamp(candX, WorldMinX, WorldMaxX);
                resZ = Math.Clamp(candZ, effectiveSouthLimit, WorldMaxZ);

                // Prevent walking straight through the exterior shell of the house except via the open south doorway.
                bool insideHouseFootprint =
                    resX > HouseOuterMinX && resX < HouseOuterMaxX &&
                    resZ > OutdoorThresholdZ && resZ < HouseOuterMaxZ;
                if (insideHouseFootprint)
                {
                    bool throughDoor = allowSouthDoor && resX >= DoorMinX && resX <= DoorMaxX;
                    if (!throughDoor)
                    {
                        if (prevZ <= OutdoorThresholdZ)
                            resZ = OutdoorThresholdZ - 0.02f;
                        else if (prevX <= HouseOuterMinX)
                            resX = HouseOuterMinX;
                        else if (prevX >= HouseOuterMaxX)
                            resX = HouseOuterMaxX;
                        else
                            resZ = OutdoorThresholdZ - 0.02f;
                    }
                }
                return;
            }

            // Inside the home: keep within interior walls except through the open south doorway.
            resX = Math.Clamp(candX, HomeMinX, HomeMaxX);
            bool usingDoor = allowSouthDoor &&
                prevX >= DoorMinX && prevX <= DoorMaxX &&
                resX >= DoorMinX && resX <= DoorMaxX;
            float minZ = usingDoor ? effectiveSouthLimit : HomeMinZ;
            resZ = Math.Clamp(candZ, minZ, HomeMaxZ);
        }
    }

    /// <summary>
    /// Authoritative registry of connected Dreamer world locations, tracking real accessibility,
    /// loaded/available/unfinished state, entrances, spawns, activities, and actual gameplay visits.
    /// </summary>
    public sealed class WorldLocationRegistry
    {
        readonly List<WorldLocationInfo> _locations = new List<WorldLocationInfo>();
        readonly Dictionary<string, WorldLocationInfo> _byId = new Dictionary<string, WorldLocationInfo>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<WorldLocationInfo> All => _locations;

        public WorldLocationRegistry()
        {
            Register(new WorldLocationInfo
            {
                Id = "home",
                DisplayName = "Family Home",
                Category = "Residential",
                Status = LocationAvailability.Loaded,
                HasFunctionalEnvironment = true,
                VisitedInGameplay = true,
                WorldX = 0f, WorldZ = 0.8f,
                EntranceX = HouseholdNavigationMath.DoorCenterX, EntranceZ = HouseholdNavigationMath.DoorWallZ,
                SpawnX = HouseholdNavigationMath.DoorCenterX, SpawnZ = -1.2f,
                EntranceLabel = "South Front Door",
                AvailableActivities = new[] { "Caregiving", "Feeding", "Play", "Reading", "Sleep" }
            });
            Register(new WorldLocationInfo
            {
                Id = "neighborhood",
                DisplayName = "Residential Neighborhood",
                Category = "Residential",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = 0.2f, WorldZ = -10f,
                EntranceX = 0.2f, EntranceZ = -5.5f,
                SpawnX = 0.2f, SpawnZ = -8.5f,
                EntranceLabel = "Front Walk & Sidewalk",
                AvailableActivities = new[] { "Stroll", "Neighbor Encounters", "Outdoor Observation" }
            });
            Register(new WorldLocationInfo
            {
                Id = "town_center",
                DisplayName = "Town Center",
                Category = "Civic",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = 0f, WorldZ = -24f,
                EntranceX = 0f, EntranceZ = -18f,
                SpawnX = 0f, SpawnZ = -22f,
                EntranceLabel = "Main Plaza Crosswalk",
                AvailableActivities = new[] { "Pedestrian Activity", "Social Encounters", "Exploration" }
            });
            Register(new WorldLocationInfo
            {
                Id = "store",
                DisplayName = "Grocery Store",
                Category = "Commerce",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = 16f, WorldZ = -24f,
                EntranceX = 11.5f, EntranceZ = -24f,
                SpawnX = 14.5f, SpawnZ = -24f,
                EntranceLabel = "East Market Porch",
                AvailableActivities = new[] { "Browse Products", "Obtain Food", "Return Home" }
            });
            Register(new WorldLocationInfo
            {
                Id = "playground",
                DisplayName = "Neighborhood Playground",
                Category = "Recreation",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = -16f, WorldZ = -24f,
                EntranceX = -11.5f, EntranceZ = -24f,
                SpawnX = -14.5f, SpawnZ = -24f,
                EntranceLabel = "West Playground Gate",
                AvailableActivities = new[] { "Exploration", "Social Interaction", "Physical Development" }
            });
            Register(new WorldLocationInfo
            {
                Id = "library",
                DisplayName = "Town Library",
                Category = "Culture",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = 16f, WorldZ = -40f,
                EntranceX = 11.5f, EntranceZ = -40f,
                SpawnX = 14.5f, SpawnZ = -40f,
                EntranceLabel = "Library Reading Steps",
                AvailableActivities = new[] { "Reading", "Cultural Exposure", "Knowledge Acquisition" }
            });
            Register(new WorldLocationInfo
            {
                Id = "school",
                DisplayName = "Community School",
                Category = "Education",
                Status = LocationAvailability.Available,
                HasFunctionalEnvironment = true,
                WorldX = -16f, WorldZ = -40f,
                EntranceX = -11.5f, EntranceZ = -40f,
                SpawnX = -14.5f, SpawnZ = -40f,
                EntranceLabel = "School Courtyard Entry",
                AvailableActivities = new[] { "Instruction", "Practice", "Curiosity", "Social Development" }
            });
            Register(new WorldLocationInfo
            {
                Id = "park",
                DisplayName = "Coastal Park",
                Category = "Planned Expansion",
                Status = LocationAvailability.Unfinished,
                HasFunctionalEnvironment = false,
                WorldX = 0f, WorldZ = -58f,
                EntranceX = 0f, EntranceZ = -50f,
                SpawnX = 0f, SpawnZ = -56f,
                EntranceLabel = "South Park Trail (Unfinished)",
                AvailableActivities = new[] { "Planned: Nature Walk" }
            });
            Register(new WorldLocationInfo
            {
                Id = "beach",
                DisplayName = "Island Shoreline",
                Category = "Planned Expansion",
                Status = LocationAvailability.Unfinished,
                HasFunctionalEnvironment = false,
                WorldX = 42f, WorldZ = -58f,
                EntranceX = 34f, EntranceZ = -52f,
                SpawnX = 40f, SpawnZ = -56f,
                EntranceLabel = "Coastal Path (Unfinished)",
                AvailableActivities = new[] { "Planned: Shoreline Exploration" }
            });
        }

        void Register(WorldLocationInfo info)
        {
            _locations.Add(info);
            _byId[info.Id] = info;
        }

        public static string NormalizeId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "home";
            string k = raw.Trim().ToLowerInvariant();
            if (k == "street") return "neighborhood";
            if (k == "town") return "town_center";
            if (k == "grocery") return "store";
            return k;
        }

        public WorldLocationInfo Find(string id)
        {
            string norm = NormalizeId(id);
            return _byId.TryGetValue(norm, out var info) ? info : null;
        }

        public void SetLoaded(string id, bool loaded)
        {
            var info = Find(id);
            if (info == null || !info.HasFunctionalEnvironment) return;
            info.Status = loaded ? LocationAvailability.Loaded : LocationAvailability.Available;
        }

        public void MarkVisited(string id)
        {
            var info = Find(id);
            if (info == null || !info.HasFunctionalEnvironment) return;
            info.VisitedInGameplay = true;
            info.Status = LocationAvailability.Loaded;
        }

        public WorldLocationInfo NearestLocation(float x, float z)
        {
            if (z >= HouseholdNavigationMath.OutdoorThresholdZ &&
                x >= HouseholdNavigationMath.HouseOuterMinX && x <= HouseholdNavigationMath.HouseOuterMaxX)
                return Find("home");

            WorldLocationInfo best = Find("neighborhood");
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _locations.Count; i++)
            {
                var loc = _locations[i];
                if (!loc.HasFunctionalEnvironment || loc.Id == "home") continue;
                float dx = x - loc.WorldX;
                float dz = z - loc.WorldZ;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = loc;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// PD3.3: Explicit five-category world residency tiers separating graphical visibility
    /// from learner physical, sensory, persistent logical, and predicted prefetch state.
    /// </summary>
    public enum WorldResidencyCategory : byte
    {
        GraphicalVisual = 1,
        PhysicalInteraction = 2,
        AudioSensory = 3,
        PersistentLogical = 4,
        PredictedPrefetch = 5
    }

    public readonly struct ResidencyPoint
    {
        public readonly float X;
        public readonly float Z;

        public ResidencyPoint(float x, float z)
        {
            X = x;
            Z = z;
        }
    }

    public sealed class ResidencyBandConfig
    {
        public float GraphicalEnterRadius { get; set; } = 55f;
        public float GraphicalExitRadius { get; set; } = 64f;
        public float PhysicalRadius { get; set; } = 42f;
        public float AudioSensoryRadius { get; set; } = 38f;
        public float PrefetchRadius { get; set; } = 85f;
        public int MaxTransitionsPerUpdate { get; set; } = 64;
    }

    public sealed class SectorResidencyState
    {
        public string SectorId = "";
        public bool GraphicalVisual;
        public bool PhysicalInteraction;
        public bool AudioSensory;
        public bool PersistentLogical = true;
        public bool PredictedPrefetch;
        public float NearestObserverDist = float.MaxValue;
        public float NearestActorDist = float.MaxValue;
    }

    /// <summary>
    /// Deterministic multi-observer residency evaluator with hysteresis.
    /// Spectator cameras may only widen GraphicalVisual and PredictedPrefetch visibility;
    /// they never grant or remove learner PhysicalInteraction, AudioSensory, or PersistentLogical access.
    /// </summary>
    public static class MultiObserverResidencyEvaluator
    {
        public static bool EvaluateGraphicalVisibility(float minDistSq, bool wasVisible, float enterRadius, float exitRadius)
        {
            float safeEnter = Math.Max(1f, enterRadius);
            float safeExit = Math.Max(safeEnter, exitRadius);
            if (wasVisible)
                return minDistSq <= safeExit * safeExit;
            return minDistSq <= safeEnter * safeEnter;
        }

        public static SectorResidencyState EvaluateSector(
            WorldLocationInfo loc,
            IReadOnlyList<ResidencyPoint> actorPoints,
            IReadOnlyList<ResidencyPoint> spectatorPoints,
            string predictedDestId,
            ResidencyBandConfig cfg,
            bool prevGraphicalVisible)
        {
            if (loc == null) return new SectorResidencyState();
            cfg = cfg ?? new ResidencyBandConfig();

            float minActorDistSq = float.MaxValue;
            if (actorPoints != null)
            {
                for (int i = 0; i < actorPoints.Count; i++)
                {
                    float dx = loc.WorldX - actorPoints[i].X;
                    float dz = loc.WorldZ - actorPoints[i].Z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < minActorDistSq) minActorDistSq = d2;
                }
            }

            float minObserverDistSq = minActorDistSq;
            if (spectatorPoints != null)
            {
                for (int i = 0; i < spectatorPoints.Count; i++)
                {
                    float dx = loc.WorldX - spectatorPoints[i].X;
                    float dz = loc.WorldZ - spectatorPoints[i].Z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < minObserverDistSq) minObserverDistSq = d2;
                }
            }

            float minActorDist = minActorDistSq < float.MaxValue ? (float)Math.Sqrt(minActorDistSq) : float.MaxValue;
            float minObsDist = minObserverDistSq < float.MaxValue ? (float)Math.Sqrt(minObserverDistSq) : float.MaxValue;
            bool predicted = !string.IsNullOrEmpty(predictedDestId) &&
                string.Equals(WorldLocationRegistry.NormalizeId(predictedDestId), loc.Id, StringComparison.OrdinalIgnoreCase);

            return new SectorResidencyState
            {
                SectorId = loc.Id,
                GraphicalVisual = minObserverDistSq < float.MaxValue &&
                    EvaluateGraphicalVisibility(minObserverDistSq, prevGraphicalVisible, cfg.GraphicalEnterRadius, cfg.GraphicalExitRadius),
                PhysicalInteraction = minActorDistSq <= cfg.PhysicalRadius * cfg.PhysicalRadius,
                AudioSensory = minActorDistSq <= cfg.AudioSensoryRadius * cfg.AudioSensoryRadius,
                PersistentLogical = true,
                PredictedPrefetch = predicted || minObserverDistSq <= cfg.PrefetchRadius * cfg.PrefetchRadius,
                NearestObserverDist = minObsDist,
                NearestActorDist = minActorDist
            };
        }
    }
}
