using System;
using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Milestone B: Integrates compatible non-combat BattleSummoner island shaders, trees, rocks,
    /// streetlights, and town props into a connected, streamed world outside the Family Home.
    /// Connects Home -> Residential Neighborhood -> Roads/Sidewalks -> Town Center ->
    /// Grocery Store, Playground, Library, and School with distance-based LOD culling.
    /// </summary>
    public sealed partial class DreamMachineApp
    {
        struct CachedDecorEntry
        {
            public GameObject Root;
            public Transform Transform;
            public Renderer[] Renderers;
            public string SectorId;
            public bool CurrentlyVisible;
        }

        Transform _townRoot;
        Material _bsSkyboxMaterial;
        public readonly TownActivityDirector TownActivities = new TownActivityDirector();
        public readonly ResidencyBandConfig ResidencyConfig = new ResidencyBandConfig();
        readonly Dictionary<string, Transform> _townSectors = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Transform> _townResidentVisuals = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, SectorResidencyState> _sectorResidency = new Dictionary<string, SectorResidencyState>(StringComparer.OrdinalIgnoreCase);
        readonly List<CachedDecorEntry> _townLodDecor = new List<CachedDecorEntry>();
        readonly List<ResidencyPoint> _actorInterestPoints = new List<ResidencyPoint>(8);
        readonly List<ResidencyPoint> _spectatorInterestPoints = new List<ResidencyPoint>(4);
        public bool ForceFullResidentMode { get; set; }
        public int MultiObserverActiveDecorCount { get; private set; }
        public int MultiObserverCulledDecorCount { get; private set; }
        public int ActivePhysicalSectorsCount { get; private set; }
        public int ActiveAudioSectorsCount { get; private set; }
        public int PrefetchedSectorsCount { get; private set; }
        public int ResidencyTransitionCount { get; private set; }
        public int WorldCheckpointGeneration { get; private set; }
        public bool LastRestoreUsedBackup { get; private set; }
        public string LastOutingPersistenceError { get; private set; } = "";
        float _nextTownLodCheck;

        void RegisterTownLodDecor(GameObject go, string sectorId)
        {
            if (go == null) return;
            _townLodDecor.Add(new CachedDecorEntry
            {
                Root = go,
                Transform = go.transform,
                Renderers = go.GetComponentsInChildren<Renderer>(true),
                SectorId = sectorId ?? "town_center",
                CurrentlyVisible = true
            });
        }

        readonly TownPedestrianWorld _pedestrianWorld = new TownPedestrianWorld();

        Transform TownSurface(Transform parent, PrimitiveType shape, string name, Vector3 position,
            Vector3 size, string color, PedestrianSurface surface)
        {
            Transform tile = surface == PedestrianSurface.Water
                ? Piece(parent, shape, name, position, size, color)
                : SolidPiece(parent, shape, name, position, size, color);
            _pedestrianWorld.Surface(tile, surface);
            return tile;
        }

        void TownCrossing(Transform parent, string name, Vector2 center, Vector2 size)
        {
            bool alongZ = size.y > size.x;
            Vector2 stripe = alongZ ? new Vector2(.22f, size.y) : new Vector2(size.x, .22f);
            Vector2 step = alongZ ? new Vector2(.4f, 0f) : new Vector2(0f, .4f);
            for (int i = -2; i <= 2; i++)
            {
                Vector2 p = center + step * i;
                Piece(parent, PrimitiveType.Cube, name + "_" + i, new Vector3(p.x, .038f, p.y),
                    new Vector3(stripe.x, .01f, stripe.y), "#ECEBE6");
            }
            _pedestrianWorld.Crossing(new Rect(center - size * .5f, size));
        }

        void BuildBattleSummonerTownWorld()
        {
            if (_townRoot != null) return;
            var rootGo = new GameObject("BattleSummonerTownWorld");
            _townRoot = rootGo.transform;

            SetupBattleSummonerSkybox();
            BuildIslandTerrainAndWater(_townRoot);
            BuildRoadsAndSidewalks(_townRoot);
            BuildResidentialNeighborhoodSector(_townRoot);
            BuildTownCenterSector(_townRoot);
            BuildGroceryStoreSector(_townRoot);
            BuildPlaygroundSector(_townRoot);
            BuildLibrarySector(_townRoot);
            BuildSchoolSector(_townRoot);
            PopulateBattleSummonerTreesAndRocks(_townRoot);
            BuildCoastalExpansionLandmarks(_townRoot);
            foreach (var collider in _townRoot.GetComponentsInChildren<Collider>())
                if (collider.enabled && !_pedestrianWorld.IsSurfaceCollider(collider))
                    _pedestrianWorld.Obstacle(collider);
            BuildTownResidents(_townRoot);

            WorldLocations.SetLoaded("neighborhood", true);
            WorldLocations.SetLoaded("town_center", true);
            WorldLocations.SetLoaded("store", true);
            WorldLocations.SetLoaded("playground", true);
            WorldLocations.SetLoaded("library", true);
            WorldLocations.SetLoaded("school", true);
        }

        void SetupBattleSummonerSkybox()
        {
            Shader skyShader = Shader.Find("Custom/StylizedAnimeSkybox");
            if (skyShader == null) return;
            _bsSkyboxMaterial = new Material(skyShader);
            _bsSkyboxMaterial.SetColor("_ZenithColor", new Color(0.18f, 0.44f, 0.78f, 1f));
            _bsSkyboxMaterial.SetColor("_HorizonColor", new Color(0.76f, 0.87f, 0.96f, 1f));
            _bsSkyboxMaterial.SetColor("_GroundColor", new Color(0.24f, 0.34f, 0.28f, 1f));
            _bsSkyboxMaterial.SetFloat("_Exposure", 1.05f);
            RenderSettings.skybox = _bsSkyboxMaterial;
            if (Camera.main != null) Camera.main.clearFlags = CameraClearFlags.Skybox;
        }

        void BuildIslandTerrainAndWater(Transform root)
        {
            // Expanded walkable island ground seamlessly extending past the household lot (y = 0, top surface at y = 0).
            var island = GameObject.CreatePrimitive(PrimitiveType.Cube);
            island.name = "IslandTerrainBase";
            island.transform.SetParent(root, false);
            island.transform.position = new Vector3(0f, -0.26f, -35f);
            island.transform.localScale = new Vector3(170f, 0.50f, 150f);
            island.GetComponent<Renderer>().sharedMaterial = MakeTownMat("#6E9954");
            _pedestrianWorld.Surface(island.transform, PedestrianSurface.Ground);

            // Coastal sandy shoreline south of the civic avenue.
            TownSurface(root, PrimitiveType.Cube, "IslandBeachStrip", new Vector3(0f, -0.04f, -66f), new Vector3(170f, 0.08f, 22f), "#DEC89A", PedestrianSurface.Park);

            // Shimmering coastal ocean beyond the island shoreline.
            TownSurface(root, PrimitiveType.Cube, "IslandOcean", new Vector3(0f, -0.18f, -110f), new Vector3(320f, 0.12f, 90f), "#2D7FA8", PedestrianSurface.Water);
            TownSurface(root, PrimitiveType.Cube, "IslandRiverEast", new Vector3(52f, -0.10f, -30f), new Vector3(12f, 0.10f, 120f), "#368CB5", PedestrianSurface.Water);
        }

        void BuildRoadsAndSidewalks(Transform root)
        {
            var roads = new GameObject("RoadsAndSidewalks").transform;
            roads.SetParent(root, false);

            // Front walk connecting Family Home South Door (0.2, -2.4) to Neighborhood Sidewalk (z = -6).
            TownSurface(roads, PrimitiveType.Cube, "HomeFrontWalk", new Vector3(0.2f, 0.005f, -4.4f), new Vector3(2.2f, 0.02f, 3.8f), "#CFC4B2", PedestrianSurface.Path);

            // Neighborhood East-West Sidewalk (z = -6.2) & Residential Road (z = -9.5).
            TownSurface(roads, PrimitiveType.Cube, "NeighborhoodSidewalkNorth", new Vector3(0f, 0.012f, -6.2f), new Vector3(52f, 0.03f, 2.2f), "#C8C1B4", PedestrianSurface.Sidewalk);
            TownSurface(roads, PrimitiveType.Cube, "NeighborhoodRoad", new Vector3(0f, 0.004f, -9.6f), new Vector3(56f, 0.02f, 4.6f), "#52575E", PedestrianSurface.Road);
            TownSurface(roads, PrimitiveType.Cube, "NeighborhoodSidewalkSouth", new Vector3(0f, 0.012f, -13.0f), new Vector3(52f, 0.03f, 2.2f), "#C8C1B4", PedestrianSurface.Sidewalk);

            // Main North-South Town Avenue (x = 0, z = -10 to -48) with sidewalks on both sides.
            TownSurface(roads, PrimitiveType.Cube, "MainAvenueRoad", new Vector3(0f, 0.005f, -29f), new Vector3(5.2f, 0.02f, 38f), "#52575E", PedestrianSurface.Road);
            TownSurface(roads, PrimitiveType.Cube, "MainAvenueSidewalkWest", new Vector3(-3.8f, 0.012f, -29f), new Vector3(2.2f, 0.03f, 36f), "#C8C1B4", PedestrianSurface.Sidewalk);
            TownSurface(roads, PrimitiveType.Cube, "MainAvenueSidewalkEast", new Vector3(3.8f, 0.012f, -29f), new Vector3(2.2f, 0.03f, 36f), "#C8C1B4", PedestrianSurface.Sidewalk);

            // East-West Town Boulevard (z = -24) connecting Playground (-16) <-> Town Center (0) <-> Grocery Store (+16).
            TownSurface(roads, PrimitiveType.Cube, "TownBoulevard", new Vector3(0f, 0.006f, -24f), new Vector3(36f, 0.02f, 4.4f), "#585E66", PedestrianSurface.Road);
            TownSurface(roads, PrimitiveType.Cube, "TownBoulevardWalk", new Vector3(0f, 0.014f, -21.2f), new Vector3(34f, 0.03f, 1.8f), "#CFC8BA", PedestrianSurface.Sidewalk);

            // East-West Civic Avenue (z = -40) connecting School (-16) <-> Library (+16).
            TownSurface(roads, PrimitiveType.Cube, "CivicAvenue", new Vector3(0f, 0.006f, -40f), new Vector3(36f, 0.02f, 4.4f), "#585E66", PedestrianSurface.Road);
            TownSurface(roads, PrimitiveType.Cube, "CivicAvenueWalk", new Vector3(0f, 0.014f, -37.2f), new Vector3(34f, 0.03f, 1.8f), "#CFC8BA", PedestrianSurface.Sidewalk);

            TownCrossing(roads, "CrosswalkHome", new Vector2(.2f, -9.6f), new Vector2(2.0f, 5.2f));
            TownCrossing(roads, "CrosswalkPlaza", new Vector2(0f, -21.2f), new Vector2(5.7f, 2.0f));
            TownCrossing(roads, "CrosswalkCivic", new Vector2(0f, -37.2f), new Vector2(5.7f, 2.0f));
            TownCrossing(roads, "CrosswalkStore", new Vector2(11f, -23.9f), new Vector2(2.0f, 5.2f));
            TownCrossing(roads, "CrosswalkPlayground", new Vector2(-11f, -23.9f), new Vector2(2.0f, 5.2f));
            TownCrossing(roads, "CrosswalkLibrary", new Vector2(11f, -39.9f), new Vector2(2.0f, 5.2f));
            TownCrossing(roads, "CrosswalkSchool", new Vector2(-11f, -39.9f), new Vector2(2.0f, 5.2f));

            // BattleSummoner StreetLampPost meshes along sidewalks.
            Vector3[] lampSpots =
            {
                new Vector3(-5.2f, 0f, -6.2f), new Vector3(5.6f, 0f, -6.2f),
                new Vector3(-5.2f, 0f, -21.0f), new Vector3(5.2f, 0f, -21.0f),
                new Vector3(-11.0f, 0f, -21.0f), new Vector3(11.0f, 0f, -21.0f),
                new Vector3(-5.2f, 0f, -37.0f), new Vector3(5.2f, 0f, -37.0f)
            };
            Mesh lampMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Urban_StreetLampPost");
            for (int i = 0; i < lampSpots.Length; i++)
            {
                GameObject lamp = SpawnBsMesh(roads, "StreetLamp_" + i, lampMesh, lampSpots[i], Vector3.one * 0.85f, "#3A424D");
                AddTownFootprint(lamp, new Vector3(.30f, 2.25f, .30f));
                RegisterTownLodDecor(lamp, lampSpots[i].z > -15f ? "neighborhood" : lampSpots[i].z > -31f ? "town_center" : "library");
            }
        }

        void BuildResidentialNeighborhoodSector(Transform root)
        {
            var sec = CreateSector(root, "neighborhood", new Vector3(0f, 0f, -10f));
            // Neighbor houses flanking the Family Home on West (-13, 0) and East (+13, 0).
            BuildHouseExterior(sec, "NeighborHouseWest", new Vector3(-13f, 0f, 1.0f), "#E6D5BE", "#8C4A3A");
            BuildHouseExterior(sec, "NeighborHouseEast", new Vector3(13f, 0f, 1.0f), "#DCE4EA", "#4A617A");
            TownSurface(sec, PrimitiveType.Cube, "NeighborWalkWest", new Vector3(-13f, 0.01f, -4.0f), new Vector3(1.8f, 0.02f, 4.5f), "#CFC4B2", PedestrianSurface.Path);
            TownSurface(sec, PrimitiveType.Cube, "NeighborWalkEast", new Vector3(13f, 0.01f, -4.0f), new Vector3(1.8f, 0.02f, 4.5f), "#CFC4B2", PedestrianSurface.Path);
        }

        void BuildTownCenterSector(Transform root)
        {
            var sec = CreateSector(root, "town_center", new Vector3(0f, 0f, -24f));
            TownSurface(sec, PrimitiveType.Cylinder, "TownPlazaCobble", new Vector3(0f, 0.018f, -24f), new Vector3(11.5f, 0.015f, 11.5f), "#C9C0B0", PedestrianSurface.Plaza);

            Mesh wellMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Medieval_VillageWell");
            GameObject well = SpawnBsMesh(sec, "TownCenterWell", wellMesh, new Vector3(0f, 0f, -24f), Vector3.one * 0.9f, "#9E978B");
            AddTownFootprint(well, new Vector3(1.45f, 1.12f, 1.45f));
            RegisterTownLodDecor(well, "town_center");

            Mesh boardMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Medieval_NoticeBoard");
            GameObject board = SpawnBsMesh(sec, "TownNoticeBoard", boardMesh, new Vector3(3.8f, 0f, -21.8f), Vector3.one * 0.9f, "#8A6240");
            AddTownFootprint(board, new Vector3(1.0f, 1.75f, .28f));
            RegisterTownLodDecor(board, "town_center");

            SolidPiece(sec, PrimitiveType.Cube, "PlazaBenchWest", new Vector3(-3.6f, 0.28f, -24f), new Vector3(0.5f, 0.45f, 1.6f), "#7E563B");
            SolidPiece(sec, PrimitiveType.Cube, "PlazaBenchEast", new Vector3(3.6f, 0.28f, -24f), new Vector3(0.5f, 0.45f, 1.6f), "#7E563B");
        }

        void BuildGroceryStoreSector(Transform root)
        {
            var sec = CreateSector(root, "store", new Vector3(16f, 0f, -24f));
            // Open-front Grocery Store pavilion with porch, shelves, BattleSummoner bakery display & chalkboard.
            TownSurface(sec, PrimitiveType.Cube, "StoreFloor", new Vector3(16f, 0.02f, -24f), new Vector3(7.6f, 0.04f, 6.8f), "#E8DFCF", PedestrianSurface.Interior);
            SolidPiece(sec, PrimitiveType.Cube, "StoreWallBack", new Vector3(19.7f, 1.5f, -24f), new Vector3(0.2f, 3.0f, 6.8f), "#F2E9DA");
            SolidPiece(sec, PrimitiveType.Cube, "StoreWallNorth", new Vector3(16f, 1.5f, -20.6f), new Vector3(7.6f, 3.0f, 0.2f), "#F2E9DA");
            SolidPiece(sec, PrimitiveType.Cube, "StoreWallSouth", new Vector3(16f, 1.5f, -27.4f), new Vector3(7.6f, 3.0f, 0.2f), "#F2E9DA");
            Piece(sec, PrimitiveType.Cube, "StoreAwning", new Vector3(12.0f, 2.65f, -24f), new Vector3(1.6f, 0.14f, 6.6f), "#2E7D5B");
            Piece(sec, PrimitiveType.Cube, "StoreRoof", new Vector3(16f, 3.1f, -24f), new Vector3(8.2f, 0.22f, 7.4f), "#3A6B54");

            // Produce & food shelves + checkout counter + BattleSummoner Bakery props.
            SolidPiece(sec, PrimitiveType.Cube, "GroceryProduceShelf", new Vector3(17.8f, 0.65f, -22.2f), new Vector3(1.4f, 1.3f, 2.2f), "#8B6443");
            SolidPiece(sec, PrimitiveType.Cube, "GroceryCounter", new Vector3(14.5f, 0.50f, -26.0f), new Vector3(2.2f, 1.0f, 0.7f), "#6C4C35");
            Mesh pastryMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Bakery_PastryDisplay");
            GameObject pastry = SpawnBsMesh(sec, "GroceryPastryDisplay", pastryMesh, new Vector3(17.2f, 0f, -25.2f), Vector3.one * 0.9f, "#B5835A");
            AddTownFootprint(pastry, new Vector3(1.03f, 1.25f, .65f));
            RegisterTownLodDecor(pastry, "store");
            Mesh menuMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Bakery_MenuChalkboard");
            GameObject menu = SpawnBsMesh(sec, "GrocerySignBoard", menuMesh, new Vector3(12.2f, 0f, -21.5f), Vector3.one * 0.9f, "#3A4042");
            AddTownFootprint(menu, new Vector3(.42f, 1.02f, .43f));
            RegisterTownLodDecor(menu, "store");
            AddWorldSign(sec, "GROCERY STORE", new Vector3(11.9f, 2.95f, -24f), Quaternion.Euler(0f, -90f, 0f));
        }

        void BuildPlaygroundSector(Transform root)
        {
            var sec = CreateSector(root, "playground", new Vector3(-16f, 0f, -24f));
            TownSurface(sec, PrimitiveType.Cube, "PlaygroundTurf", new Vector3(-16f, 0.02f, -24f), new Vector3(8.8f, 0.04f, 7.6f), "#7BB661", PedestrianSurface.Park);
            Piece(sec, PrimitiveType.Cube, "PlaygroundSandbox", new Vector3(-17.8f, 0.09f, -25.6f), new Vector3(2.8f, 0.16f, 2.6f), "#E2C88D");
            // Low perimeter fence with open east gate facing Town Center.
            SolidPiece(sec, PrimitiveType.Cube, "PlaygroundFenceNorth", new Vector3(-16f, 0.45f, -20.2f), new Vector3(8.8f, 0.9f, 0.12f), "#C68B59");
            SolidPiece(sec, PrimitiveType.Cube, "PlaygroundFenceSouth", new Vector3(-16f, 0.45f, -27.8f), new Vector3(8.8f, 0.9f, 0.12f), "#C68B59");
            SolidPiece(sec, PrimitiveType.Cube, "PlaygroundFenceWest", new Vector3(-20.4f, 0.45f, -24f), new Vector3(0.12f, 0.9f, 7.6f), "#C68B59");
            // Slide & balance beam & parent bench.
            SolidPiece(sec, PrimitiveType.Cube, "SlidePlatform", new Vector3(-17.8f, 0.75f, -22.2f), new Vector3(1.2f, 1.5f, 1.2f), "#D95D39");
            Piece(sec, PrimitiveType.Cube, "SlideChute", new Vector3(-16.1f, 0.62f, -22.2f), new Vector3(2.4f, 0.12f, 0.7f), "#F0A202");
            SolidPiece(sec, PrimitiveType.Cube, "BalanceBeam", new Vector3(-14.6f, 0.18f, -25.8f), new Vector3(2.8f, 0.24f, 0.28f), "#4C86A8");
            SolidPiece(sec, PrimitiveType.Cube, "PlaygroundBench", new Vector3(-13.2f, 0.28f, -21.2f), new Vector3(1.8f, 0.45f, 0.5f), "#7E563B");
            AddWorldSign(sec, "PLAYGROUND", new Vector3(-11.6f, 2.2f, -24f), Quaternion.Euler(0f, 90f, 0f));
        }

        void BuildLibrarySector(Transform root)
        {
            var sec = CreateSector(root, "library", new Vector3(16f, 0f, -40f));
            TownSurface(sec, PrimitiveType.Cube, "LibraryFloor", new Vector3(16f, 0.02f, -40f), new Vector3(8.2f, 0.04f, 7.2f), "#DFD5C5", PedestrianSurface.Interior);
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallBack", new Vector3(20.0f, 1.6f, -40f), new Vector3(0.2f, 3.2f, 7.2f), "#EAE0D0");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallNorth", new Vector3(16f, 1.6f, -36.4f), new Vector3(8.2f, 3.2f, 0.2f), "#EAE0D0");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallSouth", new Vector3(16f, 1.6f, -43.6f), new Vector3(8.2f, 3.2f, 0.2f), "#EAE0D0");
            Piece(sec, PrimitiveType.Cube, "LibraryRoof", new Vector3(16f, 3.3f, -40f), new Vector3(8.8f, 0.25f, 7.8f), "#526582");
            // Bookshelves and BattleSummoner reading table.
            SolidPiece(sec, PrimitiveType.Cube, "LibraryShelfNorth", new Vector3(17.5f, 1.0f, -37.2f), new Vector3(3.6f, 2.0f, 0.45f), "#6B4423");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryShelfSouth", new Vector3(17.5f, 1.0f, -42.8f), new Vector3(3.6f, 2.0f, 0.45f), "#6B4423");
            Mesh tableMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Tavern_DiningTableSet");
            GameObject table = SpawnBsMesh(sec, "LibraryReadingTable", tableMesh, new Vector3(15.6f, 0f, -40f), Vector3.one * 0.9f, "#8C6239");
            AddTownFootprint(table, new Vector3(1.6f, .88f, 1.15f));
            RegisterTownLodDecor(table, "library");
            AddWorldSign(sec, "TOWN LIBRARY", new Vector3(11.9f, 3.1f, -40f), Quaternion.Euler(0f, -90f, 0f));
        }

        void BuildSchoolSector(Transform root)
        {
            var sec = CreateSector(root, "school", new Vector3(-16f, 0f, -40f));
            TownSurface(sec, PrimitiveType.Cube, "SchoolFloor", new Vector3(-16f, 0.02f, -40f), new Vector3(8.6f, 0.04f, 7.6f), "#E6DED0", PedestrianSurface.Interior);
            SolidPiece(sec, PrimitiveType.Cube, "SchoolWallBack", new Vector3(-20.2f, 1.6f, -40f), new Vector3(0.2f, 3.2f, 7.6f), "#F4ECE1");
            SolidPiece(sec, PrimitiveType.Cube, "SchoolWallNorth", new Vector3(-16f, 1.6f, -36.2f), new Vector3(8.6f, 3.2f, 0.2f), "#F4ECE1");
            SolidPiece(sec, PrimitiveType.Cube, "SchoolWallSouth", new Vector3(-16f, 1.6f, -43.8f), new Vector3(8.6f, 3.2f, 0.2f), "#F4ECE1");
            Piece(sec, PrimitiveType.Cube, "SchoolRoof", new Vector3(-16f, 3.3f, -40f), new Vector3(9.2f, 0.25f, 8.2f), "#A64B3A");
            // Chalkboard and classroom desks.
            Piece(sec, PrimitiveType.Cube, "SchoolChalkboard", new Vector3(-19.95f, 1.55f, -40f), new Vector3(0.08f, 1.2f, 3.4f), "#264635");
            for (int r = 0; r < 2; r++)
                for (int c = -1; c <= 1; c++)
                    SolidPiece(sec, PrimitiveType.Cube, $"SchoolDesk_{r}_{c}", new Vector3(-17.4f + r * 2.0f, 0.36f, -40f + c * 1.5f), new Vector3(0.8f, 0.72f, 1.0f), "#A97D51");
            AddWorldSign(sec, "COMMUNITY SCHOOL", new Vector3(-11.6f, 3.1f, -40f), Quaternion.Euler(0f, 90f, 0f));
        }

        void PopulateBattleSummonerTreesAndRocks(Transform root)
        {
            var nature = new GameObject("BattleSummonerNature").transform;
            nature.SetParent(root, false);

            Mesh broadCanopy = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_Broadleaf_Canopy");
            Mesh broadTrunk = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_Broadleaf_Trunk");
            Mesh oakCanopy = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_GrandOak_Canopy");
            Mesh oakTrunk = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_GrandOak_Trunk");
            Mesh pineCanopy = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_TieredPine_Canopy");
            Mesh pineTrunk = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_TieredPine_Trunk");
            Mesh boulderMesh = Resources.Load<Mesh>("BattleSummonerWorld/Rock_BoulderLarge");
            Mesh riverRockMesh = Resources.Load<Mesh>("BattleSummonerWorld/Rock_RiverStoneMedium");

            Vector3[] treeSpots =
            {
                new Vector3(-7.2f, 0f, -4.5f), new Vector3(7.4f, 0f, -4.5f),
                new Vector3(-20f, 0f, -5.0f), new Vector3(20f, 0f, -5.0f),
                new Vector3(-8.5f, 0f, -15.5f), new Vector3(8.5f, 0f, -15.5f),
                new Vector3(-25f, 0f, -18f), new Vector3(25f, 0f, -18f),
                new Vector3(-25f, 0f, -33f), new Vector3(25f, 0f, -33f),
                new Vector3(-8.5f, 0f, -32.5f), new Vector3(8.5f, 0f, -32.5f),
                new Vector3(-12f, 0f, -52f), new Vector3(12f, 0f, -52f),
                new Vector3(-28f, 0f, -48f), new Vector3(28f, 0f, -48f)
            };

            for (int i = 0; i < treeSpots.Length; i++)
            {
                int variant = i % 3;
                Mesh trunk = variant == 0 ? broadTrunk : variant == 1 ? oakTrunk : pineTrunk;
                Mesh canopy = variant == 0 ? broadCanopy : variant == 1 ? oakCanopy : pineCanopy;
                string leafHex = variant == 0 ? "#4D8C42" : variant == 1 ? "#3F7A3B" : "#2F6842";

                var tree = new GameObject("BsTree_" + i);
                tree.transform.SetParent(nature, false);
                tree.transform.position = treeSpots[i];
                tree.transform.rotation = Quaternion.Euler(0f, (i * 57f) % 360f, 0f);
                float scale = 0.85f + (i % 3) * 0.12f;
                tree.transform.localScale = Vector3.one * scale;
                SpawnBsMesh(tree.transform, "Trunk", trunk, Vector3.zero, Vector3.one, "#6E4B32");
                SpawnBsMesh(tree.transform, "Canopy", canopy, Vector3.zero, Vector3.one, leafHex);
                AddTownFootprint(tree, new Vector3(.51f, 2.3f, .52f));
                RegisterTownLodDecor(tree, treeSpots[i].z > -15f ? "neighborhood" : treeSpots[i].z > -32f ? "town_center" : "school");
            }

            Vector3[] rockSpots =
            {
                new Vector3(-24f, 0f, -12f), new Vector3(26f, 0f, -13f),
                new Vector3(-30f, 0f, -30f), new Vector3(31f, 0f, -29f),
                new Vector3(-18f, 0f, -56f), new Vector3(19f, 0f, -57f),
                new Vector3(44f, 0f, -24f), new Vector3(45f, 0f, -40f)
            };
            for (int i = 0; i < rockSpots.Length; i++)
            {
                Mesh rm = (i % 2 == 0) ? boulderMesh : riverRockMesh;
                GameObject rock = SpawnBsMesh(nature, "BsRock_" + i, rm, rockSpots[i], Vector3.one * 0.85f, "#7C8085");
                AddTownFootprint(rock, new Vector3(1f, .62f, .88f));
                RegisterTownLodDecor(rock, rockSpots[i].z < -50f ? "park" : "town_center");
            }
        }

        void BuildCoastalExpansionLandmarks(Transform root)
        {
            var coast = new GameObject("CoastalExpansionLandmarks").transform;
            coast.SetParent(root, false);
            Mesh pineCanopy = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_TieredPine_Canopy");
            Mesh pineTrunk = Resources.Load<Mesh>("BattleSummonerWorld/AnimeTree_TieredPine_Trunk");
            Mesh boulderMesh = Resources.Load<Mesh>("BattleSummonerWorld/Rock_BoulderLarge");

            Vector3[] distantSpots =
            {
                new Vector3(-34f, 0f, -70f), new Vector3(-18f, 0f, -74f), new Vector3(0f, 0f, -72f),
                new Vector3(18f, 0f, -75f), new Vector3(38f, 0f, -72f), new Vector3(54f, 0f, -78f),
                new Vector3(-42f, 0f, -86f), new Vector3(48f, 0f, -90f)
            };
            for (int i = 0; i < distantSpots.Length; i++)
            {
                string secId = distantSpots[i].x > 25f ? "beach" : "park";
                var go = new GameObject("CoastLandmark_" + i);
                go.transform.SetParent(coast, false);
                go.transform.position = distantSpots[i];
                if (i % 2 == 0 && pineTrunk != null && pineCanopy != null)
                {
                    SpawnBsMesh(go.transform, "Trunk", pineTrunk, Vector3.zero, Vector3.one, "#6E4B32");
                    SpawnBsMesh(go.transform, "Canopy", pineCanopy, Vector3.zero, Vector3.one, "#2F6842");
                }
                else if (boulderMesh != null)
                {
                    SpawnBsMesh(go.transform, "CoastalBoulder", boulderMesh, Vector3.zero, Vector3.one * 0.9f, "#7C8085");
                }
                else
                {
                    Piece(go.transform, PrimitiveType.Cube, "CoastMarker", new Vector3(0f, 0.7f, 0f), new Vector3(0.8f, 1.4f, 0.8f), "#7C8085");
                }
                RegisterTownLodDecor(go, secId);
            }
        }

        void BuildHouseExterior(Transform parent, string name, Vector3 pos, string wallHex, string roofHex)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            SolidPiece(go.transform, PrimitiveType.Cube, "Body", new Vector3(0f, 1.5f, 0f), new Vector3(7.4f, 3.0f, 6.2f), wallHex);
            Piece(go.transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 3.25f, 0f), new Vector3(8.0f, 0.5f, 6.8f), roofHex);
            Piece(go.transform, PrimitiveType.Cube, "Door", new Vector3(0f, 1.0f, -3.12f), new Vector3(1.1f, 2.0f, 0.08f), "#6B4423");
            RegisterTownLodDecor(go, "neighborhood");
        }

        Transform CreateSector(Transform root, string id, Vector3 center)
        {
            var go = new GameObject("Sector_" + id);
            go.transform.SetParent(root, false);
            _townSectors[id] = go.transform;
            return go.transform;
        }

        GameObject SpawnBsMesh(Transform parent, string name, Mesh mesh, Vector3 localPos, Vector3 scale, string colorHex)
        {
            if (mesh == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MakeTownMat(colorHex);
            return go;
        }

        static void AddTownFootprint(GameObject item, Vector3 size)
        {
            var box = item.AddComponent<BoxCollider>();
            box.size = size;
            box.center = Vector3.up * size.y * .5f;
        }

        Material MakeTownMat(string hex)
        {
            return CharacterFactory.MakeMaterial(_unlit, CharacterFactory.Hex(hex), 0);
        }

        void AddWorldSign(Transform parent, string label, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("Sign_" + label);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var tm = go.AddComponent<TextMesh>();
            tm.text = label;
            tm.fontSize = 36;
            tm.characterSize = 0.09f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
        }

        void BuildTownResidents(Transform root)
        {
            var resRoot = new GameObject("TownResidents").transform;
            resRoot.SetParent(root, false);
            string[] colors = { "#2E7D5B", "#4C6A92", "#B55D4C", "#8C7355" };
            for (int i = 0; i < TownActivities.Residents.Count; i++)
            {
                var r = TownActivities.Residents[i];
                var go = new GameObject("TownResident_" + r.DisplayName);
                go.transform.SetParent(resRoot, false);
                go.transform.position = new Vector3(r.X, 0f, r.Z);
                Piece(go.transform, PrimitiveType.Capsule, "Body", new Vector3(0f, 0.85f, 0f), new Vector3(0.42f, 0.82f, 0.42f), colors[i % colors.Length]);
                var bodyCollider = go.AddComponent<CapsuleCollider>();
                bodyCollider.height = 1.7f;
                bodyCollider.radius = .22f;
                bodyCollider.center = Vector3.up * .85f;
                _pedestrianWorld.Obstacle(bodyCollider, resident: true);
                Piece(go.transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.58f, 0f), new Vector3(0.30f, 0.30f, 0.30f), "#F3D3B8");
                AddWorldSign(go.transform, $"{r.DisplayName} ({r.Role})", new Vector3(r.X, 2.05f, r.Z), Quaternion.identity);
                _townResidentVisuals[r.Id] = go.transform;
            }
        }

        void UpdateTownWorld(float dt)
        {
            // Step persistent town residents and move their visual figures.
            if (_sim != null)
            {
                TownActivities.StepResidents(_sim.SimSeconds, _sim.IsNight);
                for (int i = 0; i < TownActivities.Residents.Count; i++)
                {
                    var r = TownActivities.Residents[i];
                    if (_townResidentVisuals.TryGetValue(r.Id, out Transform tr) && tr != null)
                        tr.position = new Vector3(r.X, 0f, r.Z);
                }
            }

            // Sync BattleSummoner skybox with day/night cycle.
            if (_bsSkyboxMaterial != null)
            {
                bool night = _sim != null && _sim.IsNight;
                _bsSkyboxMaterial.SetColor("_ZenithColor", night ? new Color(0.03f, 0.05f, 0.14f, 1f) : new Color(0.18f, 0.44f, 0.78f, 1f));
                _bsSkyboxMaterial.SetColor("_HorizonColor", night ? new Color(0.08f, 0.12f, 0.24f, 1f) : new Color(0.76f, 0.87f, 0.96f, 1f));
                _bsSkyboxMaterial.SetFloat("_StarIntensity", night ? 2.4f : 0.0f);
                _bsSkyboxMaterial.SetFloat("_Exposure", night ? 0.65f : 1.05f);
            }

            // Update visited & occupant state across real household actors.
            if (_livingActors != null)
            {
                for (int i = 0; i < WorldLocations.All.Count; i++)
                    WorldLocations.All[i].CurrentOccupants.Clear();

                // Populate persistent town residents into location occupancy lists.
                for (int i = 0; i < TownActivities.Residents.Count; i++)
                {
                    var r = TownActivities.Residents[i];
                    var rLoc = WorldLocations.Find(r.LocationId);
                    if (rLoc != null) rLoc.CurrentOccupants.Add($"{r.DisplayName} ({r.Role})");
                }

                for (int i = 0; i < _livingActors.Length; i++)
                {
                    Actor a = _livingActors[i];
                    if (a == null) continue;
                    WorldLocationInfo loc = WorldLocations.NearestLocation(a.Pos.x, a.Pos.z);
                    if (loc != null)
                    {
                        string displayName = a.Spec != null ? LivingName(a.Spec) : ("Seat " + i);
                        loc.CurrentOccupants.Add(displayName);
                        float dx = a.Pos.x - loc.WorldX;
                        float dz = a.Pos.z - loc.WorldZ;
                        if (loc.Id != "home" && dx * dx + dz * dz <= 6.5f * 6.5f)
                            WorldLocations.MarkVisited(loc.Id);

                        // Trigger meaningful destination activity when a household Squire (carried or walking) is at a destination.
                        if (i >= FamilySeats.Son && _sim != null && dx * dx + dz * dz <= 6.5f * 6.5f)
                        {
                            SimChild child = _sim.Find(a.Spec.Id);
                            string mentorName = i == FamilySeats.Son ? "Merlin" : "Marie";
                            TownActivities.TryPerformDestinationActivity(_sim, loc.Id, mentorName, child);
                        }
                    }
                }
            }

            // PD3.3: Five-category Multi-Observer Residency using cached Renderer[] refs and hysteresis.
            // Never allocates GetComponentsInChildren<Renderer>, never deactivates physics/colliders/audio,
            // and never lets spectator camera alter learner PhysicalInteraction, AudioSensory, or PersistentLogical residency.
            if (Time.unscaledTime >= _nextTownLodCheck)
            {
                _nextTownLodCheck = Time.unscaledTime + 0.25f;
                RefreshResidencyNow();
            }
        }

        public void RefreshResidencyNow()
        {
            _actorInterestPoints.Clear();
            _spectatorInterestPoints.Clear();
            if (_livingActors != null)
            {
                for (int i = 0; i < _livingActors.Length; i++)
                {
                    if (_livingActors[i] != null)
                        _actorInterestPoints.Add(new ResidencyPoint(_livingActors[i].Pos.x, _livingActors[i].Pos.z));
                }
            }
            if (Camera.main != null)
            {
                Vector3 camPos = Camera.main.transform.position;
                _spectatorInterestPoints.Add(new ResidencyPoint(camPos.x, camPos.z));
            }

            string predicted = FamilyOutingActive ? ActiveOutingDestinationId : "";
            int physCount = 0, audioCount = 0, prefetchCount = 0;
            for (int i = 0; i < WorldLocations.All.Count; i++)
            {
                var loc = WorldLocations.All[i];
                bool prevVis = !_sectorResidency.TryGetValue(loc.Id, out var prevState) || prevState.GraphicalVisual;
                var eval = MultiObserverResidencyEvaluator.EvaluateSector(
                    loc, _actorInterestPoints, _spectatorInterestPoints, predicted, ResidencyConfig, prevVis);
                _sectorResidency[loc.Id] = eval;
                if (eval.PhysicalInteraction) physCount++;
                if (eval.AudioSensory) audioCount++;
                if (eval.PredictedPrefetch) prefetchCount++;
            }
            ActivePhysicalSectorsCount = physCount;
            ActiveAudioSectorsCount = audioCount;
            PrefetchedSectorsCount = prefetchCount;

            int shown = 0, culled = 0, transitions = 0;
            int maxTransitions = Math.Max(1, ResidencyConfig.MaxTransitionsPerUpdate);
            for (int i = 0; i < _townLodDecor.Count; i++)
            {
                CachedDecorEntry entry = _townLodDecor[i];
                if (entry.Root == null || entry.Transform == null) continue;

                bool targetVisible = ForceFullResidentMode || (_actorInterestPoints.Count == 0 && _spectatorInterestPoints.Count == 0);
                if (!targetVisible)
                {
                    Vector3 pos = entry.Transform.position;
                    float minDistSq = float.MaxValue;
                    for (int a = 0; a < _actorInterestPoints.Count; a++)
                    {
                        float dx = pos.x - _actorInterestPoints[a].X;
                        float dz = pos.z - _actorInterestPoints[a].Z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < minDistSq) minDistSq = d2;
                    }
                    for (int s = 0; s < _spectatorInterestPoints.Count; s++)
                    {
                        float dx = pos.x - _spectatorInterestPoints[s].X;
                        float dz = pos.z - _spectatorInterestPoints[s].Z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < minDistSq) minDistSq = d2;
                    }
                    targetVisible = MultiObserverResidencyEvaluator.EvaluateGraphicalVisibility(
                        minDistSq, entry.CurrentlyVisible, ResidencyConfig.GraphicalEnterRadius, ResidencyConfig.GraphicalExitRadius);
                }

                if (targetVisible != entry.CurrentlyVisible && transitions < maxTransitions)
                {
                    entry.CurrentlyVisible = targetVisible;
                    _townLodDecor[i] = entry;
                    Renderer[] renderers = entry.Renderers;
                    if (renderers != null)
                    {
                        for (int r = 0; r < renderers.Length; r++)
                            if (renderers[r] != null && renderers[r].enabled != targetVisible) renderers[r].enabled = targetVisible;
                    }
                    transitions++;
                    ResidencyTransitionCount++;
                }

                if (entry.CurrentlyVisible) shown++; else culled++;
            }
            MultiObserverActiveDecorCount = shown;
            MultiObserverCulledDecorCount = culled;
        }

        public string GetResidencySummary() =>
            $"Residency: visualActive={MultiObserverActiveDecorCount} visualCulled={MultiObserverCulledDecorCount} " +
            $"physSectors={ActivePhysicalSectorsCount} audioSectors={ActiveAudioSectorsCount} " +
            $"prefetch={PrefetchedSectorsCount} transitions={ResidencyTransitionCount} fullMode={ForceFullResidentMode}";

        internal MentorEmbodiment TownMentor(int seat) => _livingActors[seat]?.Body?.GetComponent<MentorEmbodiment>();

        string OutingStatePath() => System.IO.Path.Combine(Application.persistentDataPath, "outing_world_state.json");

        public void SaveWorldOutingState() => SaveWorldOutingState(OutingStatePath());

        internal void SaveWorldOutingState(string path)
        {
            LastOutingPersistenceError = "";
            try
            {
                WorldCheckpointGeneration++;
                var payload = new WorldCheckpointPayload
                {
                    SchemaVersion = WorldCheckpointCodec.CurrentSchemaVersion,
                    CheckpointGeneration = WorldCheckpointGeneration,
                    SimTick = _sim != null ? _sim.TickCount : 0,
                    SimDay = _sim != null ? _sim.DayIndex : 0,
                    DestinationId = ActiveOutingDestinationId ?? "home",
                    OutingPhase = (int)_familyOuting,
                    KernelEmbodied = _kernelEmbodied,
                    OutingDwell = _outingDwell,
                    SpeechSequence = _sim?.Conversation != null ? _sim.Conversation.LastUtterance.SequenceId : 0,
                    SpeechGeneration = _mentorSpeech != null ? _mentorSpeech.Queue.SessionGeneration : 1,
                    InventoryData = TownActivities.Inventory.ToData()
                };

                for (int i = 0; i < WorldLocations.All.Count; i++)
                    if (WorldLocations.All[i].VisitedInGameplay) payload.VisitedIds.Add(WorldLocations.All[i].Id);

                if (_livingActors != null)
                {
                    for (int i = 0; i < _livingActors.Length; i++)
                    {
                        var a = _livingActors[i];
                        if (a == null) continue;
                        payload.Actors.Add(new WorldCheckpointActorRow
                        {
                            Seat = i,
                            X = a.Pos.x,
                            Y = a.Pos.y,
                            Z = a.Pos.z,
                            Yaw = a.Yaw
                        });
                    }
                }

                for (int i = 0; i < TownActivities.Residents.Count; i++)
                {
                    var r = TownActivities.Residents[i];
                    payload.Residents.Add(new WorldCheckpointResidentRow
                    {
                        Id = r.Id,
                        LocationId = r.LocationId,
                        X = r.X,
                        Z = r.Z,
                        SocialEncounters = r.SocialEncounters
                    });
                }

                foreach (var kv in TownActivities.LastActivityTickByKey)
                    payload.Cooldowns[kv.Key] = kv.Value;

                string content = WorldCheckpointCodec.SerializeEnvelope(payload);
                WorldCheckpointCodec.AtomicWriteWithBackup(path, content);
            }
            catch (Exception ex)
            {
                LastOutingPersistenceError = "SaveWorldOutingState failed: " + ex.Message;
                Debug.LogWarning("[DreamMachine] " + LastOutingPersistenceError);
            }
        }

        public bool RestoreWorldOutingState(int expectedMinGeneration = 1, bool strictTickMatch = false) =>
            RestoreWorldOutingState(OutingStatePath(), expectedMinGeneration, strictTickMatch);

        internal bool RestoreWorldOutingState(string path, int expectedMinGeneration, bool strictTickMatch = false)
        {
            LastOutingPersistenceError = "";
            LastRestoreUsedBackup = false;
            int? expectedTick = strictTickMatch && _sim != null ? _sim.TickCount : (int?)null;
            int? expectedDay = strictTickMatch && _sim != null ? _sim.DayIndex : (int?)null;

            if (!WorldCheckpointCodec.TryLoadWithBackupFallback(
                    path,
                    expectedMinGeneration,
                    out WorldCheckpointPayload validated,
                    out bool usedBackup,
                    out string error,
                    expectedTick,
                    expectedDay))
            {
                LastOutingPersistenceError = error;
                return false;
            }

            LastRestoreUsedBackup = usedBackup;
            if (!string.IsNullOrEmpty(error)) LastOutingPersistenceError = error;

            // Phase 2: apply only after full schema, checksum, generation, tick/day, and identity validation passed.
            WorldCheckpointGeneration = Math.Max(WorldCheckpointGeneration, validated.CheckpointGeneration);
            ActiveOutingDestinationId = validated.DestinationId;
            _familyOuting = (CarryOutingPhase)validated.OutingPhase;
            _kernelEmbodied = validated.KernelEmbodied;
            _outingDwell = validated.OutingDwell;
            TownActivities.Inventory.LoadData(validated.InventoryData);

            for (int i = 0; i < validated.VisitedIds.Count; i++)
                WorldLocations.MarkVisited(validated.VisitedIds[i]);

            for (int i = 0; i < validated.Residents.Count; i++)
            {
                var row = validated.Residents[i];
                for (int j = 0; j < TownActivities.Residents.Count; j++)
                {
                    if (TownActivities.Residents[j].Id != row.Id) continue;
                    TownActivities.Residents[j].LocationId = row.LocationId;
                    TownActivities.Residents[j].X = row.X;
                    TownActivities.Residents[j].Z = row.Z;
                    TownActivities.Residents[j].SocialEncounters = row.SocialEncounters;
                }
            }

            TownActivities.LastActivityTickByKey.Clear();
            foreach (var kv in validated.Cooldowns)
                TownActivities.LastActivityTickByKey[kv.Key] = kv.Value;

            if (_livingActors != null)
            {
                for (int i = 0; i < validated.Actors.Count; i++)
                {
                    var row = validated.Actors[i];
                    if (row.Seat < 0 || row.Seat >= _livingActors.Length || _livingActors[row.Seat] == null) continue;
                    var pos = new Vector3(row.X, row.Y, row.Z);
                    _livingActors[row.Seat].Pos = pos;
                    _livingActors[row.Seat].Yaw = row.Yaw;
                    if (row.Seat < 2)
                    {
                        var mc = _livingActors[row.Seat].Body?.GetComponent<MentorEmbodiment>();
                        if (mc != null) mc.RestoreSnapshot(new MentorPhysicalSnapshot
                        {
                            Valid = true, PosX = row.X, PosY = row.Y, PosZ = row.Z,
                            YawDeg = row.Yaw, SeatItem = -1
                        });
                    }
                }
            }

            if (FamilyOutingActive)
            {
                bool holdingNow = _familyOuting != CarryOutingPhase.Boarding && _familyOuting != CarryOutingPhase.Unloading;
                for (int p = 0; p < 2; p++)
                {
                    int childSeat = FamilySeats.Son + p;
                    _careAssignments[p] = new CareAssignment
                    {
                        Outing = true,
                        InfantSeat = childSeat,
                        Phase = holdingNow ? CaregivingPhase.HoldingCradling : CaregivingPhase.Approaching,
                        ReturnSpot = new Vector3(p == 0 ? -0.45f : 0.65f, 0f, 1.45f)
                    };
                    var inf = _sim?.GetInfantStateBySeat(childSeat);
                    if (inf != null) inf.BeingHeld = holdingNow;
                }
            }

            return true;
        }
    }
}
