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
        Transform _townRoot;
        Material _bsSkyboxMaterial;
        public readonly TownActivityDirector TownActivities = new TownActivityDirector();
        readonly Dictionary<string, Transform> _townSectors = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Transform> _townResidentVisuals = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly List<GameObject> _townLodDecor = new List<GameObject>();
        readonly List<Vector3> _observerInterestPoints = new List<Vector3>(8);
        public bool ForceFullResidentMode { get; set; }
        public int MultiObserverActiveDecorCount { get; private set; }
        public int MultiObserverCulledDecorCount { get; private set; }
        public string LastOutingPersistenceError { get; private set; } = "";
        float _nextTownLodCheck;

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

            // Coastal sandy shoreline south of the civic avenue.
            Piece(root, PrimitiveType.Cube, "IslandBeachStrip", new Vector3(0f, -0.04f, -66f), new Vector3(170f, 0.08f, 22f), "#DEC89A");

            // Shimmering coastal ocean beyond the island shoreline.
            Piece(root, PrimitiveType.Cube, "IslandOcean", new Vector3(0f, -0.18f, -110f), new Vector3(320f, 0.12f, 90f), "#2D7FA8");
            Piece(root, PrimitiveType.Cube, "IslandRiverEast", new Vector3(52f, -0.10f, -30f), new Vector3(12f, 0.10f, 120f), "#368CB5");
        }

        void BuildRoadsAndSidewalks(Transform root)
        {
            var roads = new GameObject("RoadsAndSidewalks").transform;
            roads.SetParent(root, false);

            // Front walk connecting Family Home South Door (0.2, -2.4) to Neighborhood Sidewalk (z = -6).
            Piece(roads, PrimitiveType.Cube, "HomeFrontWalk", new Vector3(0.2f, 0.005f, -4.4f), new Vector3(2.2f, 0.02f, 3.8f), "#CFC4B2");

            // Neighborhood East-West Sidewalk (z = -6.2) & Residential Road (z = -9.5).
            Piece(roads, PrimitiveType.Cube, "NeighborhoodSidewalkNorth", new Vector3(0f, 0.012f, -6.2f), new Vector3(52f, 0.03f, 2.2f), "#C8C1B4");
            Piece(roads, PrimitiveType.Cube, "NeighborhoodRoad", new Vector3(0f, 0.004f, -9.6f), new Vector3(56f, 0.02f, 4.6f), "#52575E");
            Piece(roads, PrimitiveType.Cube, "NeighborhoodSidewalkSouth", new Vector3(0f, 0.012f, -13.0f), new Vector3(52f, 0.03f, 2.2f), "#C8C1B4");

            // Main North-South Town Avenue (x = 0, z = -10 to -48) with sidewalks on both sides.
            Piece(roads, PrimitiveType.Cube, "MainAvenueRoad", new Vector3(0f, 0.005f, -29f), new Vector3(5.2f, 0.02f, 38f), "#52575E");
            Piece(roads, PrimitiveType.Cube, "MainAvenueSidewalkWest", new Vector3(-3.8f, 0.012f, -29f), new Vector3(2.2f, 0.03f, 36f), "#C8C1B4");
            Piece(roads, PrimitiveType.Cube, "MainAvenueSidewalkEast", new Vector3(3.8f, 0.012f, -29f), new Vector3(2.2f, 0.03f, 36f), "#C8C1B4");

            // East-West Town Boulevard (z = -24) connecting Playground (-16) <-> Town Center (0) <-> Grocery Store (+16).
            Piece(roads, PrimitiveType.Cube, "TownBoulevard", new Vector3(0f, 0.006f, -24f), new Vector3(36f, 0.02f, 4.4f), "#585E66");
            Piece(roads, PrimitiveType.Cube, "TownBoulevardWalk", new Vector3(0f, 0.014f, -21.2f), new Vector3(34f, 0.03f, 1.8f), "#CFC8BA");

            // East-West Civic Avenue (z = -40) connecting School (-16) <-> Library (+16).
            Piece(roads, PrimitiveType.Cube, "CivicAvenue", new Vector3(0f, 0.006f, -40f), new Vector3(36f, 0.02f, 4.4f), "#585E66");
            Piece(roads, PrimitiveType.Cube, "CivicAvenueWalk", new Vector3(0f, 0.014f, -37.2f), new Vector3(34f, 0.03f, 1.8f), "#CFC8BA");

            // Crosswalk stripes at key pedestrian crossings.
            for (int i = -2; i <= 2; i++)
            {
                Piece(roads, PrimitiveType.Cube, "CrosswalkHome_" + i, new Vector3(0.2f + i * 0.45f, 0.016f, -9.6f), new Vector3(0.22f, 0.01f, 3.6f), "#ECEBE6");
                Piece(roads, PrimitiveType.Cube, "CrosswalkPlaza_" + i, new Vector3(i * 0.45f, 0.016f, -19.5f), new Vector3(0.22f, 0.01f, 2.0f), "#ECEBE6");
            }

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
                if (lamp != null) _townLodDecor.Add(lamp);
            }
        }

        void BuildResidentialNeighborhoodSector(Transform root)
        {
            var sec = CreateSector(root, "neighborhood", new Vector3(0f, 0f, -10f));
            // Neighbor houses flanking the Family Home on West (-13, 0) and East (+13, 0).
            BuildHouseExterior(sec, "NeighborHouseWest", new Vector3(-13f, 0f, 1.0f), "#E6D5BE", "#8C4A3A");
            BuildHouseExterior(sec, "NeighborHouseEast", new Vector3(13f, 0f, 1.0f), "#DCE4EA", "#4A617A");
            Piece(sec, PrimitiveType.Cube, "NeighborWalkWest", new Vector3(-13f, 0.01f, -4.0f), new Vector3(1.8f, 0.02f, 4.5f), "#CFC4B2");
            Piece(sec, PrimitiveType.Cube, "NeighborWalkEast", new Vector3(13f, 0.01f, -4.0f), new Vector3(1.8f, 0.02f, 4.5f), "#CFC4B2");
        }

        void BuildTownCenterSector(Transform root)
        {
            var sec = CreateSector(root, "town_center", new Vector3(0f, 0f, -24f));
            Piece(sec, PrimitiveType.Cylinder, "TownPlazaCobble", new Vector3(0f, 0.018f, -24f), new Vector3(11.5f, 0.015f, 11.5f), "#C9C0B0");

            Mesh wellMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Medieval_VillageWell");
            GameObject well = SpawnBsMesh(sec, "TownCenterWell", wellMesh, new Vector3(0f, 0f, -24f), Vector3.one * 0.9f, "#9E978B");
            if (well != null) _townLodDecor.Add(well);

            Mesh boardMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Medieval_NoticeBoard");
            GameObject board = SpawnBsMesh(sec, "TownNoticeBoard", boardMesh, new Vector3(3.8f, 0f, -21.8f), Vector3.one * 0.9f, "#8A6240");
            if (board != null) _townLodDecor.Add(board);

            SolidPiece(sec, PrimitiveType.Cube, "PlazaBenchWest", new Vector3(-3.6f, 0.28f, -24f), new Vector3(0.5f, 0.45f, 1.6f), "#7E563B");
            SolidPiece(sec, PrimitiveType.Cube, "PlazaBenchEast", new Vector3(3.6f, 0.28f, -24f), new Vector3(0.5f, 0.45f, 1.6f), "#7E563B");
        }

        void BuildGroceryStoreSector(Transform root)
        {
            var sec = CreateSector(root, "store", new Vector3(16f, 0f, -24f));
            // Open-front Grocery Store pavilion with porch, shelves, BattleSummoner bakery display & chalkboard.
            Piece(sec, PrimitiveType.Cube, "StoreFloor", new Vector3(16f, 0.02f, -24f), new Vector3(7.6f, 0.04f, 6.8f), "#E8DFCF");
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
            if (pastry != null) _townLodDecor.Add(pastry);
            Mesh menuMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Bakery_MenuChalkboard");
            GameObject menu = SpawnBsMesh(sec, "GrocerySignBoard", menuMesh, new Vector3(12.2f, 0f, -21.5f), Vector3.one * 0.9f, "#3A4042");
            if (menu != null) _townLodDecor.Add(menu);
            AddWorldSign(sec, "GROCERY STORE", new Vector3(11.9f, 2.95f, -24f), Quaternion.Euler(0f, -90f, 0f));
        }

        void BuildPlaygroundSector(Transform root)
        {
            var sec = CreateSector(root, "playground", new Vector3(-16f, 0f, -24f));
            Piece(sec, PrimitiveType.Cube, "PlaygroundTurf", new Vector3(-16f, 0.02f, -24f), new Vector3(8.8f, 0.04f, 7.6f), "#7BB661");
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
            Piece(sec, PrimitiveType.Cube, "LibraryFloor", new Vector3(16f, 0.02f, -40f), new Vector3(8.2f, 0.04f, 7.2f), "#DFD5C5");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallBack", new Vector3(20.0f, 1.6f, -40f), new Vector3(0.2f, 3.2f, 7.2f), "#EAE0D0");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallNorth", new Vector3(16f, 1.6f, -36.4f), new Vector3(8.2f, 3.2f, 0.2f), "#EAE0D0");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryWallSouth", new Vector3(16f, 1.6f, -43.6f), new Vector3(8.2f, 3.2f, 0.2f), "#EAE0D0");
            Piece(sec, PrimitiveType.Cube, "LibraryRoof", new Vector3(16f, 3.3f, -40f), new Vector3(8.8f, 0.25f, 7.8f), "#526582");
            // Bookshelves and BattleSummoner reading table.
            SolidPiece(sec, PrimitiveType.Cube, "LibraryShelfNorth", new Vector3(17.5f, 1.0f, -37.2f), new Vector3(3.6f, 2.0f, 0.45f), "#6B4423");
            SolidPiece(sec, PrimitiveType.Cube, "LibraryShelfSouth", new Vector3(17.5f, 1.0f, -42.8f), new Vector3(3.6f, 2.0f, 0.45f), "#6B4423");
            Mesh tableMesh = Resources.Load<Mesh>("BattleSummonerWorld/Mesh_Tavern_DiningTableSet");
            GameObject table = SpawnBsMesh(sec, "LibraryReadingTable", tableMesh, new Vector3(15.6f, 0f, -40f), Vector3.one * 0.9f, "#8C6239");
            if (table != null) _townLodDecor.Add(table);
            AddWorldSign(sec, "TOWN LIBRARY", new Vector3(11.9f, 3.1f, -40f), Quaternion.Euler(0f, -90f, 0f));
        }

        void BuildSchoolSector(Transform root)
        {
            var sec = CreateSector(root, "school", new Vector3(-16f, 0f, -40f));
            Piece(sec, PrimitiveType.Cube, "SchoolFloor", new Vector3(-16f, 0.02f, -40f), new Vector3(8.6f, 0.04f, 7.6f), "#E6DED0");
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
                _townLodDecor.Add(tree);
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
                if (rock != null) _townLodDecor.Add(rock);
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
            _townLodDecor.Add(go);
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

            // PD2: Multi-observer union renderer residency (Mentors + Squires + Spectator Camera).
            // Toggles Renderer.enabled only — never deactivates colliders, physics, audio, or simulation state!
            if (Time.unscaledTime >= _nextTownLodCheck)
            {
                _nextTownLodCheck = Time.unscaledTime + 0.5f;
                _observerInterestPoints.Clear();
                if (Camera.main != null) _observerInterestPoints.Add(Camera.main.transform.position);
                if (_livingActors != null)
                {
                    for (int i = 0; i < _livingActors.Length; i++)
                        if (_livingActors[i] != null) _observerInterestPoints.Add(_livingActors[i].Pos);
                }

                const float maxDistSq = 88f * 88f;
                int shown = 0, culled = 0;
                for (int i = 0; i < _townLodDecor.Count; i++)
                {
                    GameObject go = _townLodDecor[i];
                    if (go == null) continue;
                    bool keepRendered = ForceFullResidentMode || _observerInterestPoints.Count == 0;
                    if (!keepRendered)
                    {
                        Vector3 pos = go.transform.position;
                        for (int k = 0; k < _observerInterestPoints.Count; k++)
                        {
                            if ((pos - _observerInterestPoints[k]).sqrMagnitude <= maxDistSq)
                            {
                                keepRendered = true;
                                break;
                            }
                        }
                    }
                    var renderers = go.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < renderers.Length; r++)
                        if (renderers[r].enabled != keepRendered) renderers[r].enabled = keepRendered;
                    if (keepRendered) shown++; else culled++;
                }
                MultiObserverActiveDecorCount = shown;
                MultiObserverCulledDecorCount = culled;
            }
        }

        string OutingStatePath() => System.IO.Path.Combine(Application.persistentDataPath, "outing_world_state.json");

        static string ComputeOutingChecksum(string canonicalPayload)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(canonicalPayload ?? ""));
                var sb = new System.Text.StringBuilder(16);
                for (int i = 0; i < 8 && i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public void SaveWorldOutingState()
        {
            LastOutingPersistenceError = "";
            try
            {
                var visited = new List<object>();
                for (int i = 0; i < WorldLocations.All.Count; i++)
                    if (WorldLocations.All[i].VisitedInGameplay) visited.Add(WorldLocations.All[i].Id);

                var actors = new List<object>();
                if (_livingActors != null)
                {
                    for (int i = 0; i < _livingActors.Length; i++)
                    {
                        var a = _livingActors[i];
                        if (a == null) continue;
                        actors.Add(new Dictionary<string, object>
                        {
                            { "seat", i },
                            { "x", a.Pos.x },
                            { "y", a.Pos.y },
                            { "z", a.Pos.z },
                            { "yaw", a.Yaw }
                        });
                    }
                }

                var residents = new List<object>();
                for (int i = 0; i < TownActivities.Residents.Count; i++)
                {
                    var r = TownActivities.Residents[i];
                    residents.Add(new Dictionary<string, object>
                    {
                        { "id", r.Id },
                        { "loc", r.LocationId },
                        { "x", r.X },
                        { "z", r.Z },
                        { "enc", r.SocialEncounters }
                    });
                }

                var cooldowns = new Dictionary<string, object>();
                foreach (var kv in TownActivities.LastActivityTickByKey)
                    cooldowns[kv.Key] = kv.Value;

                var payload = new Dictionary<string, object>
                {
                    { "schemaVersion", 2 },
                    { "simTick", _sim != null ? _sim.TickCount : 0 },
                    { "simDay", _sim != null ? _sim.DayIndex : 0 },
                    { "dest", ActiveOutingDestinationId ?? "home" },
                    { "phase", (int)_familyOuting },
                    { "kernel", _kernelEmbodied },
                    { "dwell", _outingDwell },
                    { "inventory", TownActivities.Inventory.ToData() },
                    { "visited", visited },
                    { "actors", actors },
                    { "residents", residents },
                    { "cooldowns", cooldowns }
                };

                string payloadJson = DreamMachine.Util.MiniJson.Stringify(payload);
                string checksum = ComputeOutingChecksum(payloadJson);
                var envelope = new Dictionary<string, object>
                {
                    { "schemaVersion", 2 },
                    { "checksum", checksum },
                    { "payload", payload }
                };

                string path = OutingStatePath();
                string tmpPath = path + ".tmp";
                string bakPath = path + ".bak";
                System.IO.File.WriteAllText(tmpPath, DreamMachine.Util.MiniJson.Stringify(envelope));
                if (System.IO.File.Exists(path))
                {
                    try { System.IO.File.Copy(path, bakPath, overwrite: true); } catch { }
                    System.IO.File.Delete(path);
                }
                System.IO.File.Move(tmpPath, path);
            }
            catch (Exception ex)
            {
                LastOutingPersistenceError = "SaveWorldOutingState failed: " + ex.Message;
                Debug.LogWarning("[DreamMachine] " + LastOutingPersistenceError);
            }
        }

        public bool RestoreWorldOutingState()
        {
            LastOutingPersistenceError = "";
            string path = OutingStatePath();
            if (TryRestoreOutingFile(path)) return true;
            string bakPath = path + ".bak";
            if (System.IO.File.Exists(bakPath) && TryRestoreOutingFile(bakPath))
            {
                LastOutingPersistenceError = "Primary outing checkpoint was corrupt; recovered cleanly from .bak.";
                return true;
            }
            return false;
        }

        bool TryRestoreOutingFile(string path)
        {
            if (!System.IO.File.Exists(path)) return false;
            try
            {
                var fileObj = DreamMachine.Util.MiniJson.AsObject(DreamMachine.Util.MiniJson.Parse(System.IO.File.ReadAllText(path)));
                if (fileObj == null) return false;

                Dictionary<string, object> root = fileObj;
                if (fileObj.TryGetValue("schemaVersion", out var verObj) && DreamMachine.Util.MiniJson.AsInt(verObj) >= 2 &&
                    fileObj.TryGetValue("payload", out var payloadObj))
                {
                    var payloadDict = DreamMachine.Util.MiniJson.AsObject(payloadObj);
                    if (payloadDict == null) return false;
                    string expected = fileObj.TryGetValue("checksum", out var csObj) ? DreamMachine.Util.MiniJson.AsString(csObj) : "";
                    string actual = ComputeOutingChecksum(DreamMachine.Util.MiniJson.Stringify(payloadDict));
                    if (!string.IsNullOrEmpty(expected) && !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    {
                        LastOutingPersistenceError = $"Checksum mismatch in {System.IO.Path.GetFileName(path)} (expected={expected}, actual={actual})";
                        return false;
                    }
                    root = payloadDict;
                }

                if (root.TryGetValue("dest", out var d)) ActiveOutingDestinationId = DreamMachine.Util.MiniJson.AsString(d);
                if (root.TryGetValue("phase", out var ph)) _familyOuting = (CarryOutingPhase)DreamMachine.Util.MiniJson.AsInt(ph);
                if (root.TryGetValue("kernel", out var kn)) _kernelEmbodied = DreamMachine.Util.MiniJson.AsBool(kn);
                if (root.TryGetValue("dwell", out var dw)) _outingDwell = DreamMachine.Util.MiniJson.AsFloat(dw);
                if (root.TryGetValue("inventory", out var inv))
                    TownActivities.Inventory.LoadData(DreamMachine.Util.MiniJson.AsObject(inv));
                if (root.TryGetValue("visited", out var vis) && vis is List<object> vList)
                {
                    for (int i = 0; i < vList.Count; i++)
                        WorldLocations.MarkVisited(DreamMachine.Util.MiniJson.AsString(vList[i]));
                }
                if (root.TryGetValue("residents", out var resObj) && resObj is List<object> rList)
                {
                    for (int i = 0; i < rList.Count; i++)
                    {
                        var row = DreamMachine.Util.MiniJson.AsObject(rList[i]);
                        if (row == null) continue;
                        string rid = row.TryGetValue("id", out var idObj) ? DreamMachine.Util.MiniJson.AsString(idObj) : "";
                        for (int j = 0; j < TownActivities.Residents.Count; j++)
                        {
                            if (TownActivities.Residents[j].Id != rid) continue;
                            if (row.TryGetValue("loc", out var lObj)) TownActivities.Residents[j].LocationId = DreamMachine.Util.MiniJson.AsString(lObj);
                            if (row.TryGetValue("x", out var xObj)) TownActivities.Residents[j].X = DreamMachine.Util.MiniJson.AsFloat(xObj);
                            if (row.TryGetValue("z", out var zObj)) TownActivities.Residents[j].Z = DreamMachine.Util.MiniJson.AsFloat(zObj);
                            if (row.TryGetValue("enc", out var eObj)) TownActivities.Residents[j].SocialEncounters = DreamMachine.Util.MiniJson.AsInt(eObj);
                        }
                    }
                }
                if (root.TryGetValue("cooldowns", out var cdObj))
                {
                    var cdDict = DreamMachine.Util.MiniJson.AsObject(cdObj);
                    if (cdDict != null)
                    {
                        TownActivities.LastActivityTickByKey.Clear();
                        foreach (var kv in cdDict)
                            TownActivities.LastActivityTickByKey[kv.Key] = DreamMachine.Util.MiniJson.AsInt(kv.Value);
                    }
                }
                if (root.TryGetValue("actors", out var acts) && acts is List<object> aList && _livingActors != null)
                {
                    for (int i = 0; i < aList.Count; i++)
                    {
                        var row = DreamMachine.Util.MiniJson.AsObject(aList[i]);
                        int seat = DreamMachine.Util.MiniJson.AsInt(row["seat"]);
                        if (seat < 0 || seat >= _livingActors.Length || _livingActors[seat] == null) continue;
                        var pos = new Vector3(
                            DreamMachine.Util.MiniJson.AsFloat(row["x"]),
                            DreamMachine.Util.MiniJson.AsFloat(row["y"]),
                            DreamMachine.Util.MiniJson.AsFloat(row["z"]));
                        float yaw = DreamMachine.Util.MiniJson.AsFloat(row["yaw"]);
                        _livingActors[seat].Pos = pos;
                        _livingActors[seat].Yaw = yaw;
                        if (seat < 2)
                        {
                            var mc = _livingActors[seat].Body?.GetComponent<MentorEmbodiment>();
                            if (mc != null) mc.ResetState(pos, yaw);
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
            catch (Exception ex)
            {
                LastOutingPersistenceError = "RestoreWorldOutingState failed: " + ex.Message;
                return false;
            }
        }
    }
}
