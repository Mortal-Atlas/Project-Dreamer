using System.Collections.Generic;
using System.Text;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        const string LifeTray = "household.experience";
        [SerializeField] bool LegacyHouseholdPresentation;
        readonly Transform[] _livingItems = new Transform[HouseholdLife.ItemCount];
        readonly Actor[] _livingActors = new Actor[4];
        Transform _lid, _revealed, _food, _water;
        Transform _lidGrip;
        Transform _boardMark;
        readonly Transform[] _socketMarks = new Transform[3];
        static readonly Vector3[] SocketPositions = { new Vector3(-.16f, .107f, -.03f),
            new Vector3(0, .107f, -.03f), new Vector3(.16f, .107f, -.03f) };
        readonly Transform[] _searchLids = new Transform[HouseholdLife.SearchBoxCount];
        readonly Transform[] _searchLabels = new Transform[HouseholdLife.SearchBoxCount];
        Text _lifeText;
        int _lifeFocus = 2, _historyDaysBack;
        bool _researchPresentation;
        bool _showDreams = true;
        readonly Transform[] _sleepDreams = new Transform[4];
        readonly TextMesh[] _sleepDreamText = new TextMesh[4];
        readonly int[] _nextPhysicalFeedbackTick = new int[4];
        readonly bool[] _learnerWasSleeping = new bool[4];
        readonly int[] _forcedMentorSeat = { -1, -1 };
        readonly List<FurnitureObstacle> _furnitureObstacles = new List<FurnitureObstacle>();
        readonly Transform[] _drawingSheets = new Transform[2];
        readonly Rigidbody[] _drawingTools = new Rigidbody[2];
        readonly NativeDrawingTool[] _drawingTips = new NativeDrawingTool[2];

        public IReadOnlyList<FurnitureObstacle> FurnitureObstacles => _furnitureObstacles;

        public bool TrySeatMentor(string mentorId, int seatItem)
        {
            int seat = mentorId == "father" ? 0 : mentorId == "mother" ? 1 : -1;
            if (seat < 0) return false;
            _forcedMentorSeat[seat] = seatItem;
            return true;
        }

        public bool TryGetAvatarPostureMetrics(string personId, out Vector3 hipsWorld, out Vector3 headWorld,
            out Vector3 leftFootWorld, out Vector3 rightFootWorld, out Vector3 torsoUp)
        {
            hipsWorld = headWorld = leftFootWorld = rightFootWorld = Vector3.zero;
            torsoUp = Vector3.up;
            if (!_actors.TryGetValue(personId, out Actor actor) || actor == null || actor.LocalAvatar == null || !actor.LocalAvatar.IsVisible)
                return false;
            hipsWorld = actor.LocalAvatar.HipsWorldPosition;
            headWorld = actor.LocalAvatar.HeadWorldPosition;
            leftFootWorld = actor.LocalAvatar.LeftFootWorldPosition;
            rightFootWorld = actor.LocalAvatar.RightFootWorldPosition;
            torsoUp = actor.LocalAvatar.TorsoUpWorld;
            return true;
        }

        void EnableLivingPresentation()
        {
            bool wasLegacy = _sim.Home == null;
            if (!LegacyHouseholdPresentation && _sim.EnableHouseholdLife() && wasLegacy && System.IO.File.Exists(WorldPath()))
                _archiveHouseholdBaseline = true;
        }

        static string LivingName(PersonSpec spec) => spec.DisplayName == "Father" ? "Merlin" : spec.DisplayName == "Mother" ? "Marie" :
            spec.DisplayName == "Son" ? "Arthur" : spec.DisplayName == "Daughter" ? "Alice" : spec.DisplayName;

        void BuildLivingRoom()
        {
            _furnitureObstacles.Clear();
            var root = new GameObject("Household play and rest area").transform;
            root.SetParent(transform, false);
            // These surfaces tile the same top of the Ground collider without overlapping.
            Piece(root, PrimitiveType.Cube, "Floor", new Vector3(0f, -.10f, 1.2f), new Vector3(8.4f, .20f, 7.4f), "#C4A574");
            for (int slot = 0; slot < _drawingSheets.Length; slot++)
            {
                Vector3 position = new Vector3(slot == 0 ? -.45f : .45f, .009f, 1.87f);
                _drawingSheets[slot] = SolidPiece(root, PrimitiveType.Cube, "Drawing paper", position,
                    new Vector3(.32f, .004f, .25f), "#F9F5E2");
                BuildDrawingTool(root, slot, position + new Vector3(.11f, .024f, -.074f));
            }
            Piece(root, PrimitiveType.Cube, "West yard", new Vector3(-10.1f, -.10f, 0f), new Vector3(11.8f, .20f, 32f), "#5C7A54");
            Piece(root, PrimitiveType.Cube, "East yard", new Vector3(10.1f, -.10f, 0f), new Vector3(11.8f, .20f, 32f), "#5C7A54");
            Piece(root, PrimitiveType.Cube, "South yard", new Vector3(0f, -.10f, -9.25f), new Vector3(8.4f, .20f, 13.5f), "#5C7A54");
            Piece(root, PrimitiveType.Cube, "North yard", new Vector3(0f, -.10f, 10.45f), new Vector3(8.4f, .20f, 11.1f), "#5C7A54");

            _householdWood = new PhysicsMaterial("Household wood") { dynamicFriction = .42f, staticFriction = .55f };
            _householdRubber = new PhysicsMaterial("Household ball rubber")
            {
                dynamicFriction = HouseholdLife.BallFriction, staticFriction = HouseholdLife.BallFriction,
                bounciness = .58f, bounceCombine = PhysicsMaterialCombine.Maximum
            };
            // Open the south, east, and west lot edges directly into the connected BattleSummoner neighborhood & town;
            // keep only the back north perimeter curb behind the home.
            SolidPiece(root, PrimitiveType.Cube, "North yard boundary", new Vector3(0f, .55f, 15.85f), new Vector3(31.52f, 1.1f, .18f), "#8F8A72");

            // A small outdoor stop on the same terrain, clear of the doorway route.
            Piece(root, PrimitiveType.Cube, "Town green path", new Vector3(.15f, -.025f, -4.10f),
                new Vector3(2.1f, .05f, 3.3f), "#C6B28A");
            SolidPiece(root, PrimitiveType.Cube, "Town green seat", new Vector3(1.8f, .32f, -5.10f),
                new Vector3(.42f, .18f, 1.52f), "#94684B");

            // Cutaway low curb on the camera-facing North wall so the default room view never clips or hides Arthur & Alice.
            SolidPiece(root, PrimitiveType.Cube, "North wall", new Vector3(0f, 0.10f, 4.85f), new Vector3(8.4f, 0.20f, 0.1f), "#E8D4BE");
            SolidPiece(root, PrimitiveType.Cube, "South wall left", new Vector3(-2.5f, 1.25f, -2.4f), new Vector3(3.3f, 2.5f, 0.1f), "#F4E7D6");
            SolidPiece(root, PrimitiveType.Cube, "South wall right", new Vector3(2.7f, 1.25f, -2.4f), new Vector3(2.9f, 2.5f, 0.1f), "#F4E7D6");
            // Hinged front door (visual only, swings open smoothly when any character approaches — never traps mentors).
            var doorPivot = new GameObject("FrontDoorPivot").transform;
            doorPivot.SetParent(root, false);
            doorPivot.localPosition = new Vector3(-0.85f, 0f, -2.4f);
            Piece(doorPivot, PrimitiveType.Cube, "Front door leaf", new Vector3(1.05f, 1.05f, 0f), new Vector3(2.06f, 2.10f, 0.07f), "#8B5E3C");
            Piece(doorPivot, PrimitiveType.Sphere, "Front door handle", new Vector3(1.88f, 1.00f, -0.06f), new Vector3(0.08f, 0.08f, 0.08f), "#D4AF37");
            _frontDoorPivot = doorPivot;
            _frontDoorAngle = 0f;
            SolidPiece(root, PrimitiveType.Cube, "West wall", new Vector3(-4.15f, 1.25f, 1.2f), new Vector3(0.1f, 2.5f, 7.4f), "#E8D4BE");
            SolidPiece(root, PrimitiveType.Cube, "East wall", new Vector3(4.15f, 1.25f, 1.2f), new Vector3(0.1f, 2.5f, 7.4f), "#E8D4BE");
            Piece(root, PrimitiveType.Cylinder, "Rug", new Vector3(0.15f, 0.006f, 1.45f), new Vector3(2.8f, 0.005f, 2.8f), "#C47B62");
            var sofa = new GameObject("Sofa").transform;
            sofa.SetParent(root, false);
            sofa.localPosition = new Vector3(-1.7f, 0f, 3.15f);
            sofa.localRotation = Quaternion.Euler(0f, 180f, 0f);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    SolidPiece(sofa, PrimitiveType.Cube, "Sofa leg", new Vector3(sx * 0.68f, 0.06f, sz * 0.24f), new Vector3(0.08f, 0.12f, 0.08f), "#5B3A2E");
            SolidPiece(sofa, PrimitiveType.Cube, "Sofa base", new Vector3(0f, 0.19f, 0f), new Vector3(1.54f, 0.14f, 0.66f), "#6D4438");
            SolidPiece(sofa, PrimitiveType.Cube, "Sofa seat", new Vector3(0f, 0.34f, 0.03f), new Vector3(1.44f, 0.16f, 0.58f), "#8E5A4A");
            SolidPiece(sofa, PrimitiveType.Cube, "Sofa back", new Vector3(0f, 0.58f, -0.26f), new Vector3(1.54f, 0.42f, 0.14f), "#A56B58");
            for (int sx = -1; sx <= 1; sx += 2)
                SolidPiece(sofa, PrimitiveType.Cube, "Sofa armrest", new Vector3(sx * 0.71f, 0.41f, 0f), new Vector3(0.12f, 0.32f, 0.64f), "#7D4E40");
            _furnitureObstacles.Add(new FurnitureObstacle
            {
                Name = "Sofa",
                HorizontalBounds = new Bounds(new Vector3(-1.7f, 0.4f, 3.15f), new Vector3(1.54f, 0.8f, 0.66f)),
                BedPerson = -1,
                SeatItem = -2
            });
            // Thin textile covers share the underlying floor support.
            Piece(root, PrimitiveType.Cube, "Play mat", new Vector3(0, .010f, 1.44f), new Vector3(2.15f, .006f, 1.32f), "#688C80");
            BuildInvestigationWorkshop(root);
            for (int i = 0; i < _livingItems.Length; i++)
            {
                var item = new GameObject(HouseholdLife.ItemName(i)).transform;
                item.SetParent(root, false);
                var initial = _sim.Home.ReadItem(i);
                item.localPosition = new Vector3(initial.X, i == HouseholdLife.BallItem ? HouseholdLife.BallRadius : 0f, initial.Z);
                _livingItems[i] = item;
            }
            SolidPiece(_livingItems[0], PrimitiveType.Cube, "Picture card", new Vector3(0, .045f, 0), new Vector3(.34f, .08f, .23f), "#EBCFA2");
            RegisterHouseholdBody(HouseholdBody.Cards, _livingItems[0], .16f);
            Piece(_livingItems[0], PrimitiveType.Cylinder, "Printed moon", new Vector3(-.07f, .086f, 0), new Vector3(.10f, .004f, .10f), "#2E535B");
            Piece(_livingItems[0], PrimitiveType.Cube, "Printed house", new Vector3(.07f, .086f, 0), new Vector3(.07f, .004f, .09f), "#C46C55");
            Transform ball = _livingItems[HouseholdLife.BallItem];
            Piece(ball, PrimitiveType.Sphere, "Ball shell", Vector3.zero,
                Vector3.one * (2f * HouseholdLife.BallRadius), "#E3A540");
            // A narrow, curved band on the same sphere follows the physical body's rotation.
            BuildBallSeam(ball, HouseholdLife.BallRadius);
            var sphere = ball.gameObject.AddComponent<SphereCollider>();
            sphere.radius = HouseholdLife.BallRadius;
            sphere.sharedMaterial = _householdRubber;
            RegisterHouseholdBody(HouseholdBody.Ball, ball, HouseholdLife.BallMass);
            _ballShelf = SolidPiece(root, PrimitiveType.Cube, "Ball transfer table", Vector3.zero,
                new Vector3(2f * HouseholdLife.BallShelfHalfWidth, HouseholdLife.BallShelfTop, 2f * HouseholdLife.BallShelfHalfDepth),
                "#486E77");
            _ballShelf.gameObject.SetActive(false);
            var blockBase = _livingItems[2];
            SolidPiece(blockBase, PrimitiveType.Cube, "Block base", new Vector3(0, .075f, 0), Vector3.one * .15f, "#B77443");
            RegisterHouseholdBody(HouseholdBody.BlockBase, blockBase, .23f);
            BuildLoosePiece(root, HouseholdBody.BlockA, PrimitiveType.Cube, "Block A",
                blockBase.position + new Vector3(.18f, .071f, 0), Vector3.one * .14f, "#BD6151", .19f);
            BuildLoosePiece(root, HouseholdBody.BlockB, PrimitiveType.Cube, "Block B",
                blockBase.position + new Vector3(-.18f, .069f, 0), Vector3.one * .135f, "#E6BB73", .17f);
            Box(_livingItems[3], .37f, .23f, "#A35E49");
            RegisterHouseholdBody(HouseholdBody.Box, _livingItems[3], .45f);
            _lid = new GameObject("Working lid").transform;
            _lid.SetParent(root, false);
            var hingeOffset = new Vector3(0, .248f, -.17f);
            _lid.position = _livingItems[3].position + hingeOffset;
            SolidPiece(_lid, PrimitiveType.Cube, "Lid", new Vector3(0, 0, .16f), new Vector3(.40f, .034f, .35f), "#D19465");
            _lidGrip = SolidPiece(_lid, PrimitiveType.Cube, "Lid handle", new Vector3(0, .037f, .27f),
                new Vector3(.11f, .04f, .055f), "#80513D");
            RegisterHouseholdBody(HouseholdBody.BoxLid, _lid, .10f);
            var hinge = _lid.gameObject.AddComponent<HingeJoint>();
            hinge.connectedBody = _householdBodies[(int)HouseholdBody.Box];
            hinge.autoConfigureConnectedAnchor = false;
            hinge.connectedAnchor = hingeOffset;
            hinge.axis = Vector3.right;
            hinge.useLimits = true;
            hinge.limits = new JointLimits { min = -105f, max = 0f };
            _revealed = Piece(_livingItems[3], PrimitiveType.Sphere, "Contents", new Vector3(0, .10f, 0), Vector3.one * .14f, "#83B8A4");
            Box(_livingItems[4], .37f, .19f, "#A87857");
            RegisterHouseholdBody(HouseholdBody.FoodContainer, _livingItems[4], .40f);
            _food = Piece(_livingItems[4], PrimitiveType.Sphere, "Food portions", new Vector3(0, .22f, 0), new Vector3(.25f, .12f, .25f), "#87A95D");
            ConvexPiece(_livingItems[5], PrimitiveType.Cylinder, "Cup", new Vector3(0, .105f, 0), new Vector3(.24f, .105f, .24f), "#C8DAD7");
            RegisterHouseholdBody(HouseholdBody.Cup, _livingItems[5], .24f);
            _water = Piece(_livingItems[5], PrimitiveType.Cylinder, "Water fill", new Vector3(0, .212f, 0), new Vector3(.19f, .007f, .19f), "#6BACC0");
            for (int i = 6; i < 8; i++)
            {
                Transform seat = _livingItems[i];
                float seatX = i == 6 ? -1.85f : 1.87f;
                float seatYaw = i == 6 ? 120f : -120f;
                seat.localPosition = new Vector3(seatX, 0f, 2.50f);
                seat.localRotation = Quaternion.Euler(0f, seatYaw, 0f);
                for (int cx = -1; cx <= 1; cx += 2)
                    for (int cz = -1; cz <= 1; cz += 2)
                        SolidPiece(seat, PrimitiveType.Cube, "Chair leg", new Vector3(cx * 0.19f, 0.17f, cz * 0.18f), new Vector3(0.05f, 0.34f, 0.05f), "#77513D");
                SolidPiece(seat, PrimitiveType.Cube, "Learner seat", new Vector3(0f, 0.37f, 0f), new Vector3(0.46f, 0.06f, 0.44f), "#946451");
                SolidPiece(seat, PrimitiveType.Cube, "Chair back", new Vector3(0f, 0.61f, -0.20f), new Vector3(0.46f, 0.42f, 0.05f), "#B4805D");
                _furnitureObstacles.Add(new FurnitureObstacle
                {
                    Name = HouseholdLife.ItemName(i),
                    HorizontalBounds = new Bounds(new Vector3(seatX, 0.4f, 2.50f), new Vector3(0.48f, 0.8f, 0.48f)),
                    BedPerson = -1,
                    SeatItem = i
                });
            }
            for (int i = 8; i < HouseholdLife.SortingBoard; i++)
            {
                Transform bed = _livingItems[i];
                int person = i - 8;
                BedSlot slot = BedRest.Select(person);
                bed.localPosition = new Vector3(slot.AnchorX, 0f, slot.AnchorZ);
                if (i >= 10)
                {
                    bed.localScale = new Vector3(.84f, 1f, .72f);
                    for (int bx = -1; bx <= 1; bx += 2)
                    {
                        SolidPiece(bed, PrimitiveType.Cube, "Bed leg", new Vector3(bx * 0.28f, 0.04f, 0.00f), new Vector3(0.06f, 0.08f, 0.06f), "#5E4332");
                        SolidPiece(bed, PrimitiveType.Cube, "Bed leg", new Vector3(bx * 0.28f, 0.04f, -1.38f), new Vector3(0.06f, 0.08f, 0.06f), "#5E4332");
                    }
                    SolidPiece(bed, PrimitiveType.Cube, "Bed frame", new Vector3(0f, 0.13f, -0.69f), new Vector3(0.66f, 0.12f, 1.48f), "#775641");
                    SolidPiece(bed, PrimitiveType.Cube, "Headboard", new Vector3(0f, 0.30f, -1.41f), new Vector3(0.66f, 0.44f, 0.06f), "#654735");
                    SolidPiece(bed, PrimitiveType.Cube, "Linen", new Vector3(0f, 0.23f, -0.69f), new Vector3(0.64f, 0.12f, 1.42f), "#8FA9AE");
                    SolidPiece(bed, PrimitiveType.Cube, "Pillow", new Vector3(0f, 0.32f, -1.24f), new Vector3(0.50f, 0.08f, 0.26f), "#E8D8BC");
                    _furnitureObstacles.Add(new FurnitureObstacle
                    {
                        Name = HouseholdLife.ItemName(i),
                        HorizontalBounds = new Bounds(new Vector3(slot.AnchorX, 0.2f, slot.AnchorZ - 0.69f * 0.72f), new Vector3(0.68f * 0.84f, 0.6f, 1.50f * 0.72f)),
                        BedPerson = person,
                        SeatItem = i
                    });
                }
                else
                {
                    for (int bx = -1; bx <= 1; bx += 2)
                    {
                        SolidPiece(bed, PrimitiveType.Cube, "Bed leg", new Vector3(bx * 0.37f, 0.04f, 0.42f), new Vector3(0.07f, 0.08f, 0.07f), "#5E4332");
                        SolidPiece(bed, PrimitiveType.Cube, "Bed leg", new Vector3(bx * 0.37f, 0.04f, -1.62f), new Vector3(0.07f, 0.08f, 0.07f), "#5E4332");
                    }
                    SolidPiece(bed, PrimitiveType.Cube, "Bed frame", new Vector3(0f, 0.13f, -.60f), new Vector3(.86f, .12f, 2.22f), "#775641");
                    SolidPiece(bed, PrimitiveType.Cube, "Headboard", new Vector3(0f, .36f, -1.68f), new Vector3(.86f, .56f, .06f), "#654735");
                    SolidPiece(bed, PrimitiveType.Cube, "Linen", new Vector3(0f, .24f, -.60f), new Vector3(.82f, .12f, 2.10f), "#8FA9AE");
                    SolidPiece(bed, PrimitiveType.Cube, "Pillow", new Vector3(0f, .32f, -1.43f), new Vector3(.58f, .05f, .30f), "#E8D8BC");
                    _furnitureObstacles.Add(new FurnitureObstacle
                    {
                        Name = HouseholdLife.ItemName(i),
                        HorizontalBounds = new Bounds(new Vector3(slot.AnchorX, 0.2f, slot.AnchorZ - .60f), new Vector3(.88f, .60f, 2.24f)),
                        BedPerson = person,
                        SeatItem = i
                    });
                }
            }
            SolidPiece(root, PrimitiveType.Cube, "Supply shelf", new Vector3(-2.45f, 0.345f, 1.38f), new Vector3(0.54f, 0.69f, 0.85f), "#8A614D");
            _furnitureObstacles.Add(new FurnitureObstacle
            {
                Name = "Supply shelf",
                HorizontalBounds = new Bounds(new Vector3(-2.45f, 0.35f, 1.38f), new Vector3(0.56f, 0.7f, 0.86f)),
                BedPerson = -1,
                SeatItem = -1
            });
            var table = new GameObject("Supply table").transform;
            table.SetParent(root, false);
            table.localPosition = new Vector3(2.40f, 0f, 2.90f);
            for (int tx = -1; tx <= 1; tx += 2)
                for (int tz = -1; tz <= 1; tz += 2)
                    SolidPiece(table, PrimitiveType.Cube, "Table leg", new Vector3(tx * 0.24f, 0.25f, tz * 0.26f), new Vector3(0.05f, 0.50f, 0.05f), "#7E563E");
            SolidPiece(table, PrimitiveType.Cube, "Supply table top", new Vector3(0f, 0.52f, 0f), new Vector3(0.58f, 0.04f, 0.64f), "#A77454");
            _furnitureObstacles.Add(new FurnitureObstacle
            {
                Name = "Supply table",
                HorizontalBounds = new Bounds(new Vector3(2.40f, 0.27f, 2.90f), new Vector3(0.58f, 0.54f, 0.64f)),
                BedPerson = -1,
                SeatItem = -1
            });
            _walkingEquipmentRoom = root;
            BuildBattleSummonerTownWorld();
            var sort = _livingItems[HouseholdLife.SortingBoard];
            SolidPiece(sort, PrimitiveType.Cube, "Shape board", new Vector3(0, .05f, 0), new Vector3(.60f, .10f, .35f), "#6A858F");
            _socketMarks[0] = Piece(sort, PrimitiveType.Cylinder, "Round socket", SocketPositions[0], new Vector3(.12f,.002f,.12f), "#F0D491");
            _socketMarks[1] = Piece(sort, PrimitiveType.Cube, "Square socket", SocketPositions[1], new Vector3(.11f,.004f,.11f), "#D78A74");
            _socketMarks[2] = Piece(sort, PrimitiveType.Cube, "Long socket", SocketPositions[2], new Vector3(.064f,.008f,.13f), "#B3CCC3");
            _boardMark = Piece(sort, PrimitiveType.Cube, "Orientation mark", Vector3.zero, new Vector3(.044f, .014f, .045f), "#EFD796");
            var cuePosition = new Vector3(0, .065f, .24f);
            Vector3 pieceRow = sort.position + new Vector3(cuePosition.x, .056f, -.30f);
            BuildLoosePiece(root, HouseholdBody.RoundPiece, PrimitiveType.Cylinder, "Round piece",
                pieceRow, new Vector3(.10f, .054f, .10f), "#F0D491", .06f);
            BuildLoosePiece(root, HouseholdBody.SquarePiece, PrimitiveType.Cube, "Square piece",
                pieceRow + Vector3.right * .13f, new Vector3(.098f, .11f, .098f), "#D78A74", .06f);
            BuildLoosePiece(root, HouseholdBody.LongPiece, PrimitiveType.Cube, "Long piece",
                pieceRow + Vector3.right * .26f, new Vector3(.055f, .11f, .12f), "#B3CCC3", .06f);
            Box(_livingItems[HouseholdLife.ToyBin], .43f, .15f, "#89756A");
            BuildLivingSearchProps(root);
            _zoom = 3.9f;
            _orbitYaw = 172f;
            _orbitPitch = 26f;
        }

        void BuildLivingSearchProps(Transform root)
        {
            string[] colors = { "#AD764D", "#658BA1", "#66896C" };
            for (int box = 0; box < _searchLids.Length; box++)
            {
                var parent = _livingItems[HouseholdLife.FirstSearchBox + box];
                Box(parent, .35f, .14f, colors[box]);
                var lid = new GameObject(HouseholdLife.ItemName(HouseholdLife.FirstSearchBox + box) + " lid").transform;
                lid.SetParent(root, false);
                lid.position = parent.position + new Vector3(0, .160f, -.17f);
                SolidPiece(lid, PrimitiveType.Cube, "Lid panel", new Vector3(0, 0, .17f),
                    new Vector3(.37f, .028f, .35f), colors[box]);
                SolidPiece(lid, PrimitiveType.Cube, "Lid grasp rail", new Vector3(0f, .026f, .29f),
                    new Vector3(.11f, .022f, .03f), "#806047");
                RegisterHouseholdBody(HouseholdLife.SearchLid(box), lid, .09f);
                var axle = new GameObject("Lid hinge anchor").transform;
                axle.SetParent(parent, false);
                axle.position = lid.position;
                var fixedBody = axle.gameObject.AddComponent<Rigidbody>();
                fixedBody.isKinematic = true;
                fixedBody.useGravity = false;
                var hinge = lid.gameObject.AddComponent<ConfigurableJoint>();
                hinge.connectedBody = fixedBody;
                hinge.autoConfigureConnectedAnchor = false;
                hinge.connectedAnchor = Vector3.zero;
                hinge.axis = Vector3.right;
                hinge.xMotion = ConfigurableJointMotion.Locked;
                hinge.yMotion = ConfigurableJointMotion.Locked;
                hinge.zMotion = ConfigurableJointMotion.Locked;
                hinge.angularXMotion = ConfigurableJointMotion.Limited;
                hinge.angularYMotion = ConfigurableJointMotion.Locked;
                hinge.angularZMotion = ConfigurableJointMotion.Locked;
                hinge.enablePreprocessing = false;
                // The joint's X coordinate is inverted relative to the lid's local rotation.
                hinge.lowAngularXLimit = new SoftJointLimit { limit = 0f };
                hinge.highAngularXLimit = new SoftJointLimit { limit = 108f };
                _searchLabels[box] = Piece(lid, PrimitiveType.Cube, "Visible label", new Vector3(0, .019f, .24f),
                    new Vector3(.075f, .006f, .05f), "#EBCB77");
                _searchLids[box] = lid;
            }
            BuildSearchBoat(root, HouseholdLife.TargetToyId, HouseholdBody.RedBoat, false);
            BuildSearchBoat(root, HouseholdLife.SimilarToyId, HouseholdBody.StripedBoat, true);
        }

        void BuildSearchBoat(Transform root, string id, HouseholdBody body, bool stripe)
        {
            Transform boat = new GameObject(id).transform;
            boat.SetParent(root, false);
            int box = stripe ? 1 : 0;
            boat.position = _livingItems[HouseholdLife.FirstSearchBox + box].position + Vector3.up * .054f;
            SolidPiece(boat, PrimitiveType.Cube, "Boat hull", new Vector3(0, .018f, 0),
                new Vector3(.115f, .033f, .19f), "#CC483A");
            SolidPiece(boat, PrimitiveType.Cube, "Cabin", new Vector3(0, .06f, -.018f),
                new Vector3(.063f, .068f, .071f), "#EAA77B");
            if (stripe) Piece(boat, PrimitiveType.Cube, "Ivory stripe", new Vector3(0, .04f, .064f),
                new Vector3(.105f, .009f, .025f), "#EFE0C2");
            RegisterHouseholdBody(body, boat, .066f);
        }

        void ShowIntent(Actor actor, bool visible, Vector3 goal)
        {
            Transform mark = actor.Body.transform.Find("Intent");
            if (mark == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Intent";
                go.transform.SetParent(actor.Body.transform, false);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                go.transform.localScale = Vector3.one * 0.06f;
                var rend = go.GetComponent<Renderer>();
                var mat = new Material(_unlit);
                mat.color = new Color(1f, 0.85f, 0.35f, 0.7f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", mat.color);
                rend.material = mat;
                mark = go.transform;
            }
            mark.gameObject.SetActive(visible);
            if (visible) mark.position = goal + Vector3.up * 0.15f;
        }

        void ShowDream(int index, Actor actor, bool visible, HomeExperience replay)
        {
            if (_sleepDreams[index] == null)
            {
                var root = new GameObject("Dream").transform;
                root.SetParent(actor.Body.transform, false);
                root.localPosition = new Vector3(0f, 1.35f, 0f);
                var bubble = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bubble.name = "Dream bubble";
                bubble.transform.SetParent(root, false);
                bubble.transform.localScale = new Vector3(0.42f, 0.28f, 0.08f);
                var col = bubble.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var rend = bubble.GetComponent<Renderer>();
                var mat = new Material(_unlit);
                mat.color = new Color(0.62f, 0.55f, 0.85f, 0.55f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", mat.color);
                rend.material = mat;
                var caption = new GameObject("Dream caption").AddComponent<TextMesh>();
                caption.transform.SetParent(root, false);
                caption.transform.localPosition = new Vector3(0f, -0.22f, 0f);
                caption.characterSize = 0.02f;
                caption.fontSize = 48;
                caption.anchor = TextAnchor.MiddleCenter;
                caption.alignment = TextAlignment.Center;
                caption.color = new Color(0.95f, 0.9f, 1f);
                _sleepDreams[index] = root;
                _sleepDreamText[index] = caption;
            }
            _sleepDreams[index].gameObject.SetActive(visible);
            if (!visible) return;
            float drift = Mathf.Sin(_sim.SimSeconds * 0.7f + index) * 0.06f;
            _sleepDreams[index].localPosition = new Vector3(drift, 1.35f + Mathf.Sin(_sim.SimSeconds * 0.4f) * 0.04f, 0f);
            string where = replay.Target >= 0 && replay.Target < HouseholdLife.ItemCount ? HouseholdLife.ItemName(replay.Target) : "a memory";
            string readout = actor.State == null ? "No dream frame yet" : ImageryLine(actor.State);
            if (replay.Tick != 0 || replay.Target != 0)
                readout = replay.Activity + "\n" + where + "\n" + readout;
            _sleepDreamText[index].text = readout;
            if (Camera.main != null) _sleepDreamText[index].transform.rotation = Camera.main.transform.rotation;
        }

        void DrawLivingSearch(HouseholdLife life)
        {
            for (int box = 0; box < _searchLabels.Length; box++)
                _searchLabels[box].gameObject.SetActive(life.HasSearchLabel(box));
        }

        void Box(Transform parent, float width, float height, string color)
        {
            SolidPiece(parent, PrimitiveType.Cube, "Base", Vector3.up * .025f, new Vector3(width, .05f, width), color);
            for (int i = -1; i <= 1; i += 2)
            {
                SolidPiece(parent, PrimitiveType.Cube, "Side", new Vector3(i * width * .46f, height * .5f, 0), new Vector3(.025f, height, width), color);
                SolidPiece(parent, PrimitiveType.Cube, "End", new Vector3(0, height * .5f, i * width * .46f), new Vector3(width, height, .025f), color);
            }
        }

        Transform Piece(Transform parent, PrimitiveType shape, string part, Vector3 local, Vector3 scale, string color)
        {
            Transform mesh = CharacterFactory.Primitive(parent, shape, _unlit, CharacterFactory.Hex(color), local, scale, 0);
            mesh.name = part;
            return mesh;
        }

        void BuildDrawingTool(Transform root, int slot, Vector3 position)
        {
            var tool = new GameObject("Wax drawing stick");
            tool.layer = HouseholdPropLayer;
            tool.transform.SetParent(root, false);
            tool.transform.localPosition = position;
            Piece(tool.transform, PrimitiveType.Cylinder, "Wax", Vector3.zero,
                new Vector3(.014f, .044f, .014f), "#5E453C").localRotation = Quaternion.Euler(0f, 0f, 90f);
            var shaft = tool.AddComponent<CapsuleCollider>();
            shaft.direction = 0;
            shaft.radius = .007f;
            shaft.height = .08f;
            var point = new GameObject("Writing tip");
            point.layer = HouseholdPropLayer;
            point.transform.SetParent(tool.transform, false);
            point.transform.localPosition = new Vector3(-.041f, -.002f, 0f);
            var tip = point.AddComponent<SphereCollider>();
            tip.radius = .005f;
            var body = tool.AddComponent<Rigidbody>();
            body.mass = .018f;
            body.linearDamping = .35f;
            body.angularDamping = 2f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var grip = tool.AddComponent<HouseholdPropContact>();
            var contact = tool.AddComponent<NativeDrawingTool>();
            int seat = FamilySeats.Son + slot;
            contact.Configure(_drawingSheets[slot].GetComponent<BoxCollider>(), tip,
                (x, y, pressure) => !_governor.Paused && _sim.RecordDrawingContact(seat, x, y, pressure), grip);
            _drawingTools[slot] = body;
            _drawingTips[slot] = contact;
        }

        Transform SolidPiece(Transform parent, PrimitiveType shape, string part, Vector3 local, Vector3 scale, string color)
        {
            Transform mesh = CharacterFactory.Primitive(parent, shape, _unlit, CharacterFactory.Hex(color), local, scale, 0,
                anatomyEnvelope: false, keepCollider: true);
            mesh.name = part;
            mesh.GetComponent<Collider>().sharedMaterial = _householdWood;
            return mesh;
        }

        void BuildLoosePiece(Transform parent, HouseholdBody id, PrimitiveType shape, string name, Vector3 position,
            Vector3 scale, string color, float mass)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = position;
            if (shape == PrimitiveType.Cube) SolidPiece(root, shape, "Mesh", Vector3.zero, scale, color);
            else ConvexPiece(root, shape, "Mesh", Vector3.zero, scale, color);
            RegisterHouseholdBody(id, root, mass);
        }

        Transform ConvexPiece(Transform parent, PrimitiveType shape, string part, Vector3 local, Vector3 scale, string color)
        {
            Transform mesh = Piece(parent, shape, part, local, scale, color);
            var collider = mesh.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
            collider.sharedMaterial = _householdWood;
            return mesh;
        }

        void DrawLiving(float dt, float motionDt = 0f)
        {
            HouseholdLife life = _sim.Home;
            if (motionDt <= 0f) motionDt = dt;
            for (int i = 0; i < _livingItems.Length; i++)
            {
                if (i <= 5) continue; // Movable bodies are owned by PhysX.
                var item = life.ReadItem(i);
                _livingItems[i].position = new Vector3(item.X, 0f, item.Z);
            }
            DrawBall();
            _revealed.gameObject.SetActive(Quaternion.Angle(_livingItems[3].rotation, _lid.rotation) > 25f);
            _food.gameObject.SetActive(life.ReadItem(4).Value > 0);
            _water.gameObject.SetActive(life.ReadItem(5).Value > 0);
            int sortingState = life.ReadItem(HouseholdLife.SortingBoard).Value;
            int rotation = ShapeBoard.Rotation(sortingState);
            _boardMark.localPosition = new Vector3(SocketPositions[rotation].x, .107f, -.136f);
            for (int i = 0; i < _socketMarks.Length; i++)
            {
                _socketMarks[i].localPosition = SocketPositions[ShapeBoard.Socket(i, rotation)];
            }
            DrawLivingSearch(life);
            for (int i = 0; i < _livingActors.Length; i++)
                if (_livingActors[i] == null) _livingActors[i] = _actors[life.PersonId(i)];
            {
                bool hold0 = _livingActors[0]?.Body?.GetComponent<MentorEmbodiment>()?.IsHoldingInfant == true;
                bool hold1 = _livingActors[1]?.Body?.GetComponent<MentorEmbodiment>()?.IsHoldingInfant == true;
                bool ch0Held = _sim.GetInfantStateBySeat(FamilySeats.Son)?.BeingHeld == true;
                bool ch1Held = _sim.GetInfantStateBySeat(FamilySeats.Daughter)?.BeingHeld == true;
                bool atBed0 = IsActorNearBed(0);
                bool atBed1 = IsActorNearBed(1);
                bool inBed0 = !ch0Held && IsActorNearBed(FamilySeats.Son);
                bool inBed1 = !ch1Held && IsActorNearBed(FamilySeats.Daughter);
                life.SetEmbodiedOutingContext(FamilyOutingActive, hold0, hold1, ch0Held, ch1Held, atBed0, atBed1, inBed0, inBed1);
            }
            int ballActor = life.BallIntent?.Actor ?? -1;
            if (!FamilyOutingActive) UpdateLearnerBedTransitions(ballActor);
            UpdateInfantRegulationAndCareAssignments(dt);
            AdvanceFamilyOuting(motionDt);
            UpdateFrontDoor(motionDt);
            UpdateTownWorld(motionDt);
            if (!FamilyOutingActive) StepActiveTeaching(dt);
            for (int i = 0; i < _livingActors.Length; i++)
            {
                Actor actor = _livingActors[i];
                var state = life.ReadPerson(i);
                bool ballPractice = ballActor == i;
                bool practicing = ballPractice || i == HouseholdLife.SearchActor && _sim.PhysicalPractice?.Active == true;
                bool goingToBed = !FamilyOutingActive && !practicing && (i < FamilySeats.Son
                    ? state.Activity == HomeActivity.Sleep && !_careAssignments[i].BedTransfer
                    : _learnerWasSleeping[i] && _sim.GetInfantStateBySeat(i)?.BeingHeld != true);
                bool sleeping = goingToBed && state.Phase == HomePhase.Act;
                Vector3 previous = actor.Pos;
                Vector3 gait = Vector3.zero;
                LocomotionSample posed = default;
                bool haveGait = false;
                BedSlot bed = BedRest.Select(i);
                if (_sim.Skeleton != null && i < _sim.Skeleton.Walkers.Length && _sim.Skeleton.Walkers[i] != null)
                {
                    posed = _sim.Skeleton.Walkers[i].Pose;
                    haveGait = true;
                    if (!goingToBed) gait = new Vector3(posed.OffsetX, 0f, posed.OffsetZ);
                }
                bool isMentor = i < FamilySeats.Son;
                InfantState infant = !isMentor ? _sim.GetInfantStateBySeat(i) : null;
                Vector3 goal;
                if (!isMentor && !goingToBed && infant != null)
                {
                    var preDriver = actor.Body != null ? actor.Body.GetComponent<EmbodimentDriver>() : null;
                    goal = GetSensoryGoalWorld(i, infant, preDriver);
                }
                else
                {
                    bool lyingNewborn = !isMentor && !goingToBed && (!haveGait || posed.Stage <= MotorStage.Roll);
                    goal = lyingNewborn ? InfantMatHomePosition(i) : new Vector3(state.X, 0f, state.Z);
                    if (!isMentor && !lyingNewborn && haveGait && !goingToBed) goal += gait;
                }
                if (goingToBed && !isMentor) goal = new Vector3(bed.LieX, bed.MattressY, bed.LieZ);
                else if (goingToBed && isMentor)
                {
                    float bSign = bed.AnchorX < 0f ? 1f : -1f;
                    goal = new Vector3(bed.AnchorX + bSign * 0.68f, 0f, bed.LieZ);
                }

                Vector3? attention = null;
                if (state.Person >= 0)
                {
                    var other = life.ReadPerson(state.Person);
                    attention = new Vector3(other.X, state.Person < 2 ? 1.25f : .35f, other.Z);
                }
                else if (state.Item >= 0)
                    attention = _livingItems[state.Item].position + Vector3.up * (state.Item == 3 ? .18f : .13f);
                else if (state.Last >= 0)
                {
                    var last = life.Experience(state.Last);
                    if (_sim.TickCount - last.Tick <= 20 && last.Evidence != HomeEvidence.Replay)
                        attention = _livingItems[last.Target].position + Vector3.up * .13f;
                }
                if (ballPractice) attention = _livingItems[HouseholdLife.BallItem].position;
                bool acting = state.Phase == HomePhase.Act && state.Activity != HomeActivity.Sleep && state.Activity != HomeActivity.Rest &&
                    state.Activity != HomeActivity.Inspect;
                Vector3? contact = acting ? ContactPoint(state.Activity, state.Item, actor.Pos) : null;
                int scan = life.ActiveSocketDecision(i);
                if (acting && state.Activity == HomeActivity.Sort && scan >= 0)
                    contact = _livingItems[HouseholdLife.SortingBoard].TransformPoint(SocketPositions[new SocketDecision(life.Experience(scan).Details).Choice]);

                MentorEmbodiment mentorCtrl = null;
                EmbodimentDriver driver = null;
                if (isMentor)
                {
                    mentorCtrl = actor.Body.GetComponent<MentorEmbodiment>();
                    if (mentorCtrl == null) mentorCtrl = actor.Body.gameObject.AddComponent<MentorEmbodiment>();
                    actor.Body.ApplyDevelopmentAge(HumanoidAnatomy.AdultAgeDays);
                    bool finishingHoldBeforeBed = goingToBed && mentorCtrl.IsHoldingInfant;
                    bool teaching = state.Reason == HomeReason.Teach || (acting && state.Item >= 0);
                    float seatSurfaceY = 0.40f;
                    float seatYawDeg = 180f;
                    int activeSeatItem = -1;
                    bool seatedNow = false;
                    if (!goingToBed && !finishingHoldBeforeBed)
                    {
                        if (_forcedMentorSeat[i] == -2)
                        {
                            goal = new Vector3(i == 0 ? -1.95f : -1.45f, 0f, 3.12f);
                            seatSurfaceY = 0.42f;
                            seatYawDeg = 180f;
                            activeSeatItem = -2;
                            seatedNow = true;
                        }
                        else if (_forcedMentorSeat[i] == 6 || _forcedMentorSeat[i] == 7)
                        {
                            int sIdx = _forcedMentorSeat[i];
                            goal = _livingItems[sIdx].position;
                            seatSurfaceY = 0.40f;
                            seatYawDeg = sIdx == 6 ? 120f : -120f;
                            activeSeatItem = sIdx;
                            seatedNow = true;
                        }
                        else if (practicing || (state.Activity == HomeActivity.Rest && (state.Item == 6 || state.Item == 7)))
                        {
                            if (state.Item == 6 || state.Item == 7)
                            {
                                goal = _livingItems[state.Item].position;
                                seatSurfaceY = 0.40f;
                                seatYawDeg = state.Item == 6 ? 120f : -120f;
                                activeSeatItem = state.Item;
                            }
                            seatedNow = practicing || !mentorCtrl.Walking;
                        }
                    }
                    if (_forcedMentorSeat[i] != -1)
                        mentorCtrl.ClearCaregivingPose();
                    else if (!sleeping || finishingHoldBeforeBed)
                    {
                        if (!DriveMentorCaregiving(i, mentorCtrl, dt, ref goal, ref attention, ref contact, ref teaching, ref seatedNow))
                        {
                            if (i == FamilySeats.Father && _neighbor != null &&
                                (_sim.Skeleton.Visit.Present || _sim.SimSeconds < _neighborConversationUntil))
                            {
                                goal = NeighborHostSpot;
                                attention = _neighbor.WorldPosition + Vector3.up * 1.35f;
                                contact = null;
                                seatedNow = teaching = false;
                            }
                            else
                                DriveActiveTeachingMentor(i, mentorCtrl, dt, ref goal, ref attention, ref contact, ref teaching, ref seatedNow);
                        }
                    }
                    else
                        mentorCtrl.ClearCaregivingPose();
                    if (mentorCtrl.IsHoldingInfant) seatedNow = false;
                    mentorCtrl.AllowSouthDoorPassage = FamilyOutingActive || mentorCtrl.IsOutsideHousehold || goal.z < -2.2f;
                    mentorCtrl.SouthDoorTravelLimit = HouseholdNavigationMath.WorldMinZ;
                    int zoneCount = BuildSafetyZonesForParent(i, out InfantSafetyZone[] safetyZones);
                    bool effectiveSleep = sleeping && !finishingHoldBeforeBed && !FamilyOutingActive &&
                        !mentorCtrl.IsOutsideHousehold && state.SleepStage == SleepStage.Sleeping;
                    mentorCtrl.StepMentor(goal, attention, contact, teaching, seatedNow, effectiveSleep, bed, _sim.SimSeconds, motionDt,
                        safetyZones, zoneCount, goingToBed && !finishingHoldBeforeBed, seatSurfaceY, seatYawDeg,
                        _furnitureObstacles, i, activeSeatItem);
                    if (!mentorCtrl.HasHouseholdContacts)
                    {
                        BuildMentorContacts(actor);
                        mentorCtrl.HasHouseholdContacts = true;
                    }
                    actor.Pos = mentorCtrl.WorldPosition;
                    actor.Yaw = mentorCtrl.YawDegrees;
                    _sim.SyncCaregiverScentPosition(i, actor.Pos.x, actor.Pos.z);
                }
                else
                {
                    driver = actor.Body.GetComponent<EmbodimentDriver>();
                    if (driver == null) driver = actor.Body.gameObject.AddComponent<EmbodimentDriver>();
                    driver.SetPaused(_governor.Paused || _awaitingLifeChoice);
                    float ageDays = actor.State != null ? actor.State.Physiology.AgeDays : 0f;
                    if (haveGait) driver.Offer(posed, goal, goingToBed);
                    if (infant != null)
                    {
                        driver.OfferInfantCommand(infant.MotorCommand);
                        if (actor.State != null)
                        {
                            actor.State.Development.GetEmbodiedStimMotion(out float ha, out float ta, out float fa);
                            driver.OfferStimState(ha, ta, fa);
                            driver.BindSkinPainMap(_sim.Skeleton.UseNativeSkinSource(i));
                            driver.OfferLocomotorPolicy(
                                actor.State.LocomotorExperiment.StrideCadenceBias,
                                actor.State.LocomotorExperiment.StanceWidthBias,
                                actor.State.LocomotorExperiment.PushForceScale);
                        }
                        bool hasActiveHolder = infant.BeingHeld && GetActiveCaregiverSeatForInfant(life.PersonId(i)) >= 0;
                        if (driver.IsHeldByCaregiver && !hasActiveHolder)
                        {
                            driver.SetCaregiverHold(false, 0f, driver.WorldPosition, driver.WorldPosition,
                                driver.WorldPosition, driver.transform.rotation, false);
                        }
                        if (driver.HasRoot && !infant.BeingHeld && !goingToBed)
                        {
                            infant.LastPhysicalPosX = driver.WorldPosition.x;
                            infant.LastPhysicalPosZ = driver.WorldPosition.z;
                            infant.LastPhysicalYawDeg = driver.WorldYawDeg;
                            infant.HasSavedPhysicalPose = true;
                        }
                    }
                    else if (driver.IsHeldByCaregiver)
                    {
                        driver.SetCaregiverHold(false, 0f, driver.WorldPosition, driver.WorldPosition,
                            driver.WorldPosition, driver.transform.rotation, false);
                    }
                    float development = BodyGrowth.DevelopmentDays(ageDays);
                    actor.Body.ApplyDevelopmentAge(development);
                    actor.Pos = driver.HasRoot ? driver.WorldPosition : actor.Body.transform.position;
                    ObserveManipulationOpportunity(i, driver, infant, state, practicing);
                }

                actor.Body.ShowEarlyClothes(!_researchPresentation);
                float moved = Vector3.Distance(previous, actor.Pos);
                actor.GaitDistance += moved;
                // Intention debug spheres are strictly hidden by default and only shown when explicitly toggled on.
                ShowIntent(actor, _showIntentionMarkers && !isMentor && haveGait && posed.Intent, goal);
                bool seated = isMentor && mentorCtrl != null
                    ? mentorCtrl.IsSeatedNow
                    : (practicing || state.Activity == HomeActivity.Rest && state.Item >= 0 && moved < .002f);
                bool sleepingAvatar = isMentor && mentorCtrl != null
                    ? mentorCtrl.IsActivelySleepingOrLying
                    : sleeping;

                // Closed-loop physical learning: Arthur/Alice observe Merlin/Marie's external joint radians
                // and adapt strictly from their own measured Unity PhysX outcomes.
                if (!isMentor && driver != null && !_governor.Paused && !_awaitingLifeChoice && !_sim.IsNight && _sim.TickCount >= _nextPhysicalFeedbackTick[i])
                {
                    _nextPhysicalFeedbackTick[i] = _sim.TickCount + 20;
                    int mentorSeat = i - 2;
                    MentorEmbodiment mentorSource = _livingActors[mentorSeat] != null && _livingActors[mentorSeat].Body != null
                        ? _livingActors[mentorSeat].Body.GetComponent<MentorEmbodiment>()
                        : null;
                    float[] observedMentorPose = null;
                    bool observedMentor = state.Observed > 0 || state.Phase == HomePhase.Observe;
                    if (mentorSource != null && Vector3.Distance(driver.WorldPosition, mentorSource.WorldPosition) <= 5.5f)
                    {
                        observedMentor = true;
                        observedMentorPose = mentorSource.MeasureExternalJointAngles();
                    }
                    string targetName = state.Item >= 0 ? HouseholdLife.ItemName(state.Item) : "play-mat";
                    float targetDist = state.Item >= 0 ? Vector3.Distance(driver.WorldPosition, _livingItems[state.Item].position) : 0.35f;
                    string skillKey = state.Activity == HomeActivity.Rest
                        ? (haveGait ? posed.Stage.ToString().ToLowerInvariant() + "-posture" : "posture")
                        : state.Activity.ToString().ToLowerInvariant();
                    float measuredErr = driver.CurrentMeanJointErrorRad;
                    bool stable = driver.IsPhysicallyStable && (driver.HasGroundContact || driver.IsHeldByCaregiver);
                    bool manipulates = state.Activity is HomeActivity.Roll or HomeActivity.Stack or HomeActivity.Sort
                        or HomeActivity.Tidy or HomeActivity.Open or HomeActivity.Close;
                    bool succeeded = stable && measuredErr < 0.72f && !manipulates;
                    _sim.RecordPhysicalLearningOutcome(life.PersonId(i), skillKey, targetName,
                        measuredErr, targetDist, stable, observedMentor, succeeded, observedMentorPose);
                    SimChild childRecord = _sim.Find(life.PersonId(i));
                    if (infant != null && childRecord != null)
                    {
                        driver.ConsumeCrawlWindow(out float crawlDistM, out float crawlGoalM,
                            out int altCycles, out float crawlSec, out bool hadQuad, out bool hadTraction);
                        if (infant.RecordFunctionalPhysicalOutcome(
                            childRecord.Body.AgeDays,
                            driver.MeasuredRollAngleDeg,
                            driver.MeasuredChestLiftM,
                            driver.HasQuadrupedHandKneeContact || hadQuad,
                            crawlDistM,
                            crawlGoalM,
                            altCycles,
                            crawlSec,
                            driver.PeakCrawlSpeedMps,
                            driver.BalancedQuadrupedNow || hadQuad,
                            hadTraction,
                            driver.MeasuredHeadMotionDeg,
                            driver.PeakHandLiftAbovePelvisM,
                            stable,
                            !infant.BeingHeld,
                            _sim.DayIndex,
                            out string unlockedMilestone))
                        {
                            _sim.RecordFunctionalMilestone(
                                life.PersonId(i),
                                unlockedMilestone,
                                $"day={_sim.DayIndex + 1}, roll={driver.MeasuredRollAngleDeg:0.0}deg, lift={driver.MeasuredChestLiftM:0.000}m, dist={crawlDistM:0.000}m, goal={crawlGoalM:0.000}m, alt={altCycles}, posture={infant.PostureMode}");
                        }
                    }
                }

                ShowDream(i, actor, sleeping && _showDreams, state.Replay >= 0 ? life.Experience(state.Replay) : default);
                UpdateLocalAvatar(actor, attention, contact,
                    seated, sleepingAvatar, (isMentor && Time.unscaledTime < _utteranceEnd[i]) ||
                        acting && (state.Activity == HomeActivity.Eat || state.Activity == HomeActivity.Drink), motionDt, mentorCtrl);
            }

            // Measure live physical foot-to-infant clearance across all floor infants for safety verification.
            for (int p = 0; p < FamilySeats.Son; p++)
            {
                var mentor = _livingActors[p]?.Body?.GetComponent<MentorEmbodiment>();
                if (mentor == null) continue;
                int zoneCount = BuildSafetyZonesForParent(p, out var zones);
                _livingActors[p].Pos = mentor.ProtectFinalSupport(zones, zoneCount);
                for (int s = FamilySeats.Son; s <= FamilySeats.Daughter; s++)
                {
                    InfantState infant = _sim.GetInfantStateBySeat(s);
                    if (infant != null && infant.BeingHeld) continue;
                    var babyDriver = _livingActors[s]?.Body?.GetComponent<EmbodimentDriver>();
                    if (babyDriver != null) mentor.ObserveInfantFootClearance(babyDriver);
                }
            }
            StepNeighbor(motionDt);
            DrawPractice();
        }

        public readonly WorldLocationRegistry WorldLocations = new WorldLocationRegistry();
        Transform _frontDoorPivot;
        float _frontDoorAngle;

        void UpdateFrontDoor(float dt)
        {
            if (_frontDoorPivot == null) return;
            Vector3 doorCenter = new Vector3(HouseholdNavigationMath.DoorCenterX, 0f, HouseholdNavigationMath.DoorWallZ);
            bool nearDoor = FamilyOutingActive;
            if (!nearDoor && _livingActors != null)
            {
                for (int i = 0; i < _livingActors.Length; i++)
                {
                    if (_livingActors[i] == null) continue;
                    Vector3 p = _livingActors[i].Pos;
                    float dx = p.x - doorCenter.x;
                    float dz = p.z - doorCenter.z;
                    if (dx * dx + dz * dz < 2.3f * 2.3f) { nearDoor = true; break; }
                }
            }
            if (!nearDoor && _neighbor != null)
            {
                Vector3 np = _neighbor.WorldPosition;
                float dx = np.x - doorCenter.x;
                float dz = np.z - doorCenter.z;
                if (dx * dx + dz * dz < 2.5f * 2.5f) nearDoor = true;
            }
            float targetAngle = nearDoor ? 95f : 0f;
            _frontDoorAngle = Mathf.MoveTowards(_frontDoorAngle, targetAngle, 180f * Mathf.Max(0.01f, dt));
            _frontDoorPivot.localRotation = Quaternion.Euler(0f, _frontDoorAngle, 0f);
        }

        enum CarryOutingPhase { Idle, Boarding, Foyer, Outbound, Outdoors, Returning, Unloading }
        CarryOutingPhase _familyOuting;
        float _outingDwell;
        bool _kernelEmbodied;
        public string ActiveOutingDestinationId { get; private set; } = "home";
        public bool FamilyOutingActive => _familyOuting != CarryOutingPhase.Idle;
        public bool FamilyAtTownGreen => _familyOuting == CarryOutingPhase.Outdoors ||
            (_kernelEmbodied && _sim != null && _sim.Skeleton.Travel.Place != "home");

        public bool RequestOutingToLocation(string locationId)
        {
            WorldLocationInfo loc = WorldLocations.Find(locationId);
            if (loc == null || !loc.HasFunctionalEnvironment) return false;
            if (loc.Id == "home")
            {
                if (FamilyOutingActive) _familyOuting = CarryOutingPhase.Returning;
                ActiveOutingDestinationId = "home";
                if (_sim?.Skeleton?.Travel != null) _sim.Skeleton.Travel.ReturnHomeNow = true;
                return true;
            }
            ActiveOutingDestinationId = loc.Id;
            if (_sim?.Skeleton?.Outing != null) _sim.Skeleton.Outing.RequestForce();
            return StartEmbodiedOutingTo(loc.Id, forcedResearch: false);
        }

        public bool ResearchForceOutingToLocation(string locationId)
        {
            WorldLocationInfo loc = WorldLocations.Find(locationId);
            if (loc == null || !loc.HasFunctionalEnvironment) return false;
            if (loc.Id == "home")
            {
                ActiveOutingDestinationId = "home";
                if (FamilyOutingActive) _familyOuting = CarryOutingPhase.Returning;
                if (_sim?.Skeleton?.Travel != null) _sim.Skeleton.Travel.Place = "home";
                return true;
            }
            ActiveOutingDestinationId = loc.Id;
            if (_sim?.Skeleton?.Travel != null) _sim.Skeleton.Travel.Place = loc.Id;
            return StartEmbodiedOutingTo(loc.Id, forcedResearch: true);
        }

        bool StartEmbodiedOutingTo(string destinationId, bool forcedResearch)
        {
            if (!_ready || _sim?.Home == null || _awaitingLifeChoice) return false;
            if (!forcedResearch && (_sim.IsNight || Paused)) return false;
            if (FamilyOutingActive)
            {
                ActiveOutingDestinationId = destinationId;
                if (_familyOuting == CarryOutingPhase.Outdoors || _familyOuting == CarryOutingPhase.Returning)
                    _familyOuting = CarryOutingPhase.Outbound;
                return true;
            }
            for (int p = 0; p < 2; p++)
            {
                int seat = FamilySeats.Son + p;
                if (_livingActors[seat] == null) return false;
                _careAssignments[p] = new CareAssignment
                {
                    Outing = true, InfantSeat = seat, Phase = CaregivingPhase.Approaching,
                    ReturnSpot = _livingActors[seat].Pos
                };
            }
            _kernelEmbodied = false;
            ActiveOutingDestinationId = destinationId;
            _familyOuting = CarryOutingPhase.Boarding;
            _outingDwell = 3.0f;
            return true;
        }

        public bool TryStartFamilyOuting()
        {
            if (!_ready || _sim?.Home == null || Paused || _awaitingLifeChoice || FamilyOutingActive ||
                _sim.IsNight || _sim.SimSeconds % WorldSimulation.DayLength > 11f ||
                _sim.Home.BallTransferRunning || _sim.Home.ActiveLookRunning ||
                _sim.PhysicalPractice?.Active == true || _neighbor != null || _governor.TargetScale > 1f)
                return false;
            for (int p = 0; p < 2; p++)
            {
                var infant = _sim.GetInfantStateBySeat(FamilySeats.Son + p);
                if (_careAssignments[p].Phase != CaregivingPhase.Idle || _forcedMentorSeat[p] != -1 ||
                    infant == null || infant.BeingHeld || infant.NeedsCaregiverAttention || _squireAttempts[p] != null ||
                    _livingActors[FamilySeats.Son + p]?.Body?.GetComponent<EmbodimentDriver>()?.HasRoot != true)
                    return false;
            }
            for (int p = 0; p < 2; p++)
            {
                int seat = FamilySeats.Son + p;
                _careAssignments[p] = new CareAssignment
                {
                    Outing = true, InfantSeat = seat, Phase = CaregivingPhase.Approaching,
                    ReturnSpot = _livingActors[seat].Pos
                };
            }
            _familyOuting = CarryOutingPhase.Boarding;
            return true;
        }

        Vector3 FamilyOutingFinalGoal(int parent, Vector3 position)
        {
            float lane = parent == FamilySeats.Father ? -.5f : .9f;
            if (_familyOuting == CarryOutingPhase.Outbound || _familyOuting == CarryOutingPhase.Outdoors)
            {
                string place = _kernelEmbodied && _sim?.Skeleton?.Travel != null
                    ? _sim.Skeleton.Travel.Place
                    : ActiveOutingDestinationId;
                WorldLocationInfo loc = WorldLocations.Find(place);
                if (loc != null && loc.Id != "home")
                {
                    float offsetX = parent == FamilySeats.Father ? -0.7f : 0.7f;
                    return new Vector3(loc.SpawnX + offsetX, 0f, loc.SpawnZ);
                }
                return new Vector3(lane, 0f, -8.5f);
            }
            return _familyOuting switch
            {
                CarryOutingPhase.Foyer => new Vector3(HouseholdNavigationMath.DoorCenterX + (parent == FamilySeats.Father ? -0.35f : 0.35f), 0f, -1.2f),
                CarryOutingPhase.Returning => new Vector3(HouseholdNavigationMath.DoorCenterX + (parent == FamilySeats.Father ? -0.35f : 0.35f), 0f, -1.2f),
                _ => position
            };
        }

        Vector3 FamilyOutingGoal(int parent, Vector3 position)
        {
            if (_familyOuting == CarryOutingPhase.Outbound || _familyOuting == CarryOutingPhase.Outdoors)
            {
                string place = _kernelEmbodied && _sim?.Skeleton?.Travel != null
                    ? _sim.Skeleton.Travel.Place
                    : ActiveOutingDestinationId;
                WorldLocationInfo loc = WorldLocations.Find(place);
                if (loc != null && loc.Id != "home" && Mathf.Abs(loc.EntranceX - loc.SpawnX) > 1.0f)
                {
                    // Approach open entrance from avenue/boulevard side before stepping past exterior side walls.
                    if (Mathf.Abs(position.z - loc.EntranceZ) > 2.2f)
                    {
                        float approachX = loc.EntranceX - Mathf.Sign(loc.EntranceX) * 1.2f;
                        float laneZ = loc.EntranceZ + (parent == FamilySeats.Father ? -0.55f : 0.55f);
                        return new Vector3(approachX, 0f, laneZ);
                    }
                }
            }
            else if (_familyOuting == CarryOutingPhase.Returning)
            {
                // Exit open pavilion entrance onto the main avenue before turning north toward Family Home.
                if (Mathf.Abs(position.x) > 10.8f && position.z < -18.0f)
                    return new Vector3(Mathf.Sign(position.x) * 9.5f, 0f, position.z);
            }
            return FamilyOutingFinalGoal(parent, position);
        }

        void ConsiderKernelOuting()
        {
            if (_kernelEmbodied || FamilyOutingActive || Paused || _awaitingLifeChoice || _sim?.Skeleton == null) return;
            var phase = _sim.Skeleton.Outing.Phase;
            if (phase != HouseholdOutingPhase.Leaving && phase != HouseholdOutingPhase.Traveling &&
                phase != HouseholdOutingPhase.AtLocation) return;
            if (_sim.IsNight || _sim.Home.BallTransferRunning || _sim.Home.ActiveLookRunning ||
                _sim.PhysicalPractice?.Active == true || _neighbor != null) return;
            for (int p = 0; p < 2; p++)
            {
                var infant = _sim.GetInfantStateBySeat(FamilySeats.Son + p);
                if (_careAssignments[p].Phase != CaregivingPhase.Idle || _forcedMentorSeat[p] != -1 ||
                    infant == null || infant.BeingHeld || _squireAttempts[p] != null ||
                    _livingActors[FamilySeats.Son + p]?.Body?.GetComponent<EmbodimentDriver>()?.HasRoot != true)
                    return;
            }
            for (int p = 0; p < 2; p++)
            {
                int seat = FamilySeats.Son + p;
                _careAssignments[p] = new CareAssignment
                {
                    Outing = true, InfantSeat = seat, Phase = CaregivingPhase.Approaching,
                    ReturnSpot = _livingActors[seat].Pos
                };
            }
            _kernelEmbodied = true;
            _familyOuting = CarryOutingPhase.Boarding;
        }

        bool IsActorNearBed(int seat)
        {
            if (_livingActors == null || seat < 0 || seat >= _livingActors.Length || _livingActors[seat] == null) return false;
            BedSlot bed = BedRest.Select(seat);
            Vector3 p = _livingActors[seat].Pos;
            if (seat < FamilySeats.Son)
            {
                float bSign = bed.AnchorX < 0f ? 1f : -1f;
                float standX = bed.AnchorX + bSign * 0.68f;
                float dStandSq = (p.x - standX) * (p.x - standX) + (p.z - bed.LieZ) * (p.z - bed.LieZ);
                float dLieSq = (p.x - bed.AnchorX) * (p.x - bed.AnchorX) + (p.z - bed.LieZ) * (p.z - bed.LieZ);
                return Mathf.Min(dStandSq, dLieSq) <= 0.90f * 0.90f;
            }
            float dChildSq = (p.x - bed.LieX) * (p.x - bed.LieX) + (p.z - bed.LieZ) * (p.z - bed.LieZ);
            return dChildSq <= 0.65f * 0.65f;
        }

        void AdvanceFamilyOuting(float dt)
        {
            if (!FamilyOutingActive || Paused)
            {
                ConsiderKernelOuting();
                if (!FamilyOutingActive || Paused) return;
            }
            bool shouldReturnForRest = _sim != null && (_sim.IsNight || (_sim.Home != null &&
                (_sim.Home.ReadPerson(0).SleepStage >= SleepStage.SeekingRest ||
                 _sim.Home.ReadPerson(1).SleepStage >= SleepStage.SeekingRest)));
            if (shouldReturnForRest)
            {
                if (_familyOuting == CarryOutingPhase.Boarding)
                {
                    // Cancel boarding before stepping outdoors if bedtime/fatigue arrives, or unload if already held.
                    bool anyHeld = _careAssignments[0].Phase == CaregivingPhase.HoldingCradling ||
                                   _careAssignments[1].Phase == CaregivingPhase.HoldingCradling;
                    if (!anyHeld)
                    {
                        for (int p = 0; p < 2; p++)
                        {
                            _careAssignments[p] = new CareAssignment { InfantSeat = -1, Phase = CaregivingPhase.Idle };
                            var inf = _sim?.GetInfantStateBySeat(FamilySeats.Son + p);
                            if (inf != null) { inf.BeingHeld = false; inf.CarePhase = CaregivingPhase.Idle; }
                        }
                        _familyOuting = CarryOutingPhase.Idle;
                        _kernelEmbodied = false;
                        ActiveOutingDestinationId = "home";
                        return;
                    }
                    _familyOuting = CarryOutingPhase.Unloading;
                    for (int p = 0; p < 2; p++)
                    {
                        _careAssignments[p].Phase = CaregivingPhase.ReturningToMat;
                        _careAssignments[p].PhaseElapsed = 0f;
                        _careAssignments[p].LandingSpot = ComputeClearLandingSpot(FamilySeats.Son + p, _careAssignments[p].ReturnSpot);
                        _careAssignments[p].HasLandingSpot = true;
                    }
                    ActiveOutingDestinationId = "home";
                    return;
                }
                if (_familyOuting == CarryOutingPhase.Foyer || _familyOuting == CarryOutingPhase.Outbound || _familyOuting == CarryOutingPhase.Outdoors)
                {
                    _familyOuting = CarryOutingPhase.Returning;
                    ActiveOutingDestinationId = "home";
                    if (_sim?.Skeleton?.Travel != null) _sim.Skeleton.Travel.ReturnHomeNow = true;
                }
            }
            if (_kernelEmbodied)
            {
                AdvanceKernelEmbodiment();
                return;
            }
            if (_familyOuting == CarryOutingPhase.Unloading)
            {
                if (_careAssignments[0].Phase == CaregivingPhase.Idle && _careAssignments[1].Phase == CaregivingPhase.Idle)
                {
                    _familyOuting = CarryOutingPhase.Idle;
                    ActiveOutingDestinationId = "home";
                }
                return;
            }

            bool BothAtGoal()
            {
                float tol = _familyOuting == CarryOutingPhase.Outbound ? 1.85f :
                    _familyOuting == CarryOutingPhase.Returning ? 1.15f : 0.85f;
                for (int p = 0; p < 2; p++)
                {
                    Vector3 pos = _livingActors[p].Pos;
                    Vector3 goal = FamilyOutingFinalGoal(p, pos);
                    if ((new Vector2(pos.x - goal.x, pos.z - goal.z)).sqrMagnitude > tol * tol)
                        return false;
                }
                return true;
            }

            if (_familyOuting == CarryOutingPhase.Boarding &&
                _careAssignments[0].Phase == CaregivingPhase.HoldingCradling &&
                _careAssignments[1].Phase == CaregivingPhase.HoldingCradling)
                _familyOuting = CarryOutingPhase.Outbound;
            else if (_familyOuting == CarryOutingPhase.Foyer && BothAtGoal())
                _familyOuting = CarryOutingPhase.Outbound;
            else if (_familyOuting == CarryOutingPhase.Outbound && BothAtGoal())
            {
                _familyOuting = CarryOutingPhase.Outdoors;
                _outingDwell = 1.4f;
            }
            else if (_familyOuting == CarryOutingPhase.Outdoors && (_outingDwell -= dt) <= 0f)
                _familyOuting = CarryOutingPhase.Returning;
            else if (_familyOuting == CarryOutingPhase.Returning && BothAtGoal())
            {
                _familyOuting = CarryOutingPhase.Unloading;
                for (int p = 0; p < 2; p++)
                {
                    _careAssignments[p].Phase = CaregivingPhase.ReturningToMat;
                    _careAssignments[p].PhaseElapsed = 0f;
                    _careAssignments[p].LandingSpot = ComputeClearLandingSpot(FamilySeats.Son + p,
                        _careAssignments[p].ReturnSpot);
                    _careAssignments[p].HasLandingSpot = true;
                }
            }
        }

        void AdvanceKernelEmbodiment()
        {
            string place = _sim.Skeleton.Travel.Place;
            var phase = _sim.Skeleton.Outing.Phase;
            bool shouldReturnForRest = _sim != null && (_sim.IsNight || (_sim.Home != null &&
                (_sim.Home.ReadPerson(0).SleepStage >= SleepStage.SeekingRest ||
                 _sim.Home.ReadPerson(1).SleepStage >= SleepStage.SeekingRest)));
            bool away = !shouldReturnForRest && place != "home" && phase != HouseholdOutingPhase.Home && phase != HouseholdOutingPhase.Returning;
            if (_familyOuting == CarryOutingPhase.Unloading)
            {
                if (_careAssignments[0].Phase == CaregivingPhase.Idle && _careAssignments[1].Phase == CaregivingPhase.Idle)
                {
                    _familyOuting = CarryOutingPhase.Idle;
                    _kernelEmbodied = false;
                    ActiveOutingDestinationId = "home";
                }
                return;
            }
            bool Holding() =>
                _careAssignments[0].Phase == CaregivingPhase.HoldingCradling &&
                _careAssignments[1].Phase == CaregivingPhase.HoldingCradling;
            if (_familyOuting == CarryOutingPhase.Boarding && Holding())
                _familyOuting = away ? CarryOutingPhase.Outdoors : CarryOutingPhase.Foyer;
            if (!away && _familyOuting != CarryOutingPhase.Returning && _familyOuting != CarryOutingPhase.Boarding)
                _familyOuting = CarryOutingPhase.Returning;
            if (_familyOuting != CarryOutingPhase.Returning) return;
            for (int p = 0; p < 2; p++)
            {
                Vector3 pos = _livingActors[p].Pos;
                Vector3 goal = FamilyOutingFinalGoal(p, pos);
                if ((new Vector2(pos.x - goal.x, pos.z - goal.z)).sqrMagnitude > 1.15f * 1.15f) return;
            }
            _familyOuting = CarryOutingPhase.Unloading;
            for (int p = 0; p < 2; p++)
            {
                _careAssignments[p].Phase = CaregivingPhase.ReturningToMat;
                _careAssignments[p].PhaseElapsed = 0f;
                _careAssignments[p].LandingSpot = ComputeClearLandingSpot(FamilySeats.Son + p, _careAssignments[p].ReturnSpot);
                _careAssignments[p].HasLandingSpot = true;
            }
        }

        const int NeighborSpeechSeat = FamilySeats.Count;
        static readonly Vector3 NeighborEntry = new Vector3(.16f, 0f, -3.1f);
        static readonly Vector3 NeighborThreshold = new Vector3(.16f, 0f, -1.75f);
        static readonly Vector3 NeighborHostSpot = new Vector3(.16f, 0f, -.95f);
        MentorEmbodiment _neighbor;
        WorldSimulation _neighborWorld;
        int _neighborArrivalTick;
        SpeechUtterance _neighborReply;
        float _neighborConversationUntil;
        bool _neighborReplyPending;
        int _neighborReplySampleTick = -1;

        void StepNeighbor(float dt)
        {
            if (_neighborWorld != _sim)
            {
                if (_neighbor != null) Destroy(_neighbor.gameObject);
                _neighbor = null;
                _neighborReplyPending = false;
                _neighborConversationUntil = 0f;
                _neighborWorld = _sim;
            }
            var skeleton = _sim.Skeleton;
            if (_neighbor == null && skeleton.Visit.Present && !FamilyOutingActive)
            {
                var persona = VisitorRoster.All[0];
                var spec = new PersonSpec
                {
                    Id = "neighbor-" + persona.NameId,
                    DisplayName = "Robin",
                    Sex = Sex.Female,
                    Role = MemberRole.Mentor,
                    BirthSeed = 8100 + persona.NameId
                };
                var body = CharacterFactory.Build(transform, AppearanceCatalog.For(spec), _unlit,
                    new HumanoidAnatomy(spec.BirthSeed), HumanoidAnatomy.AdultAgeDays);
                _neighbor = body.gameObject.AddComponent<MentorEmbodiment>();
                _neighbor.AllowSouthDoorPassage = true;
                _neighbor.ResetState(skeleton.Visit.ParentGreeted ? NeighborThreshold : NeighborEntry, 0f);
                _neighborArrivalTick = skeleton.Visit.ArriveTick;
            }
            if (_neighbor == null || _governor.Paused || _awaitingLifeChoice) return;

            bool sameVisit = _neighborArrivalTick == skeleton.Visit.ArriveTick;
            bool staying = sameVisit && (skeleton.Visit.Present || _sim.SimSeconds < _neighborConversationUntil);
            Vector3 host = _livingActors[FamilySeats.Father].Pos;
            var goal = staying ? NeighborThreshold : NeighborEntry;
            int count = BuildSafetyZonesForParent(FamilySeats.Father, out var zones);
            _neighbor.StepMentor(goal, staying ? host + Vector3.up * 1.35f : null, null,
                false, false, false, default, _sim.SimSeconds, dt, zones, count, false, .4f, 0f,
                _furnitureObstacles, -1, -1);

            if (!staying)
            {
                if (_neighborArrivalTick == skeleton.Visit.ArriveTick && skeleton.Visit.ParentGreeted &&
                    !skeleton.Visit.SaidGoodbye && Vector3.Distance(_neighbor.WorldPosition, host) <= 1.3f)
                {
                    _sim.Conversation.Emit(_sim.TickCount, _sim.SimSeconds, NeighborSpeechSeat,
                        FamilySeats.Father, UtteranceKind.MentorToMentor, SpeechProsody.Warm, "See you soon.", .6f);
                    skeleton.Visit.SaidGoodbye = true;
                }
                // Once across the exterior side of the doorway, finish the visit.
                if (_neighbor.WorldPosition.z > -2.7f) return;
                if (_neighborArrivalTick == skeleton.Visit.ArriveTick && skeleton.Visit.ParentGreeted)
                    skeleton.Visit.LeaveTick = _sim.TickCount;
                Destroy(_neighbor.gameObject);
                _neighbor = null;
                _neighborReplyPending = false;
                return;
            }

            if (!skeleton.Visit.ParentGreeted)
            {
                if (Vector3.Distance(_neighbor.WorldPosition, host) > 1.15f ||
                    Vector3.Distance(_neighbor.WorldPosition, NeighborThreshold) > .3f ||
                    _careAssignments[FamilySeats.Father].Phase != CaregivingPhase.Idle)
                    return;
                skeleton.Visit.ParentGreeted = true;
                _sim.Conversation.Emit(_sim.TickCount, _sim.SimSeconds,
                    FamilySeats.Father, NeighborSpeechSeat, UtteranceKind.MentorToMentor,
                    SpeechProsody.Warm, "Hello, Robin.", .6f);
                _neighborReply = _sim.Conversation.Emit(_sim.TickCount, _sim.SimSeconds,
                    NeighborSpeechSeat, FamilySeats.Father, UtteranceKind.MentorToMentor,
                    SpeechProsody.Warm, "Good to see you.", .6f);
                _neighborReplyPending = true;
                _neighborReplySampleTick = -1;
                _neighborConversationUntil = _neighborReply.StartSimSeconds + _neighborReply.DurationSec;
            }
            else if (_neighborReplyPending && _sim.SimSeconds >= _neighborConversationUntil)
            {
                _neighborReplyPending = false;
            }
            else if (_neighborReplyPending && _neighborReplySampleTick != _sim.TickCount &&
                _sim.Conversation.TryGetActive(_sim.SimSeconds, out var reply) &&
                reply.SequenceId == _neighborReply.SequenceId)
            {
                _neighborReplySampleTick = _sim.TickCount;
                for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
                {
                    var driver = _livingActors[seat].Body.GetComponent<EmbodimentDriver>();
                    if (driver == null || !driver.HasRoot) continue;
                    Vector3 ear = driver.WorldPosition;
                    Vector3 speaker = _neighbor.WorldPosition;
                    _sim.ObserveVisitorSpeech(reply, skeleton.Visit.VisitorNameId, seat, speaker.x, speaker.z, ear.x, ear.z);
                }
            }
        }

        public int NativePositionDiscontinuities { get; private set; }
        public string LastNativePositionDiscontinuity { get; private set; }

        public const float BedtimePreparationSeconds = 9f;

        static Vector3 ChildBedside(BedSlot bed) =>
            new Vector3(bed.AnchorX + Mathf.Sign(bed.AnchorX) * .66f, 0f, bed.LieZ);

        void UpdateLearnerBedTransitions(int ballActor)
        {
            bool bedtime = _sim.SimSeconds % WorldSimulation.DayLength >= WorldSimulation.AwakeLength - BedtimePreparationSeconds;
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                int parent = seat - FamilySeats.Son;
                bool waking = !bedtime && _learnerWasSleeping[seat];
                if ((!waking && (!bedtime || _learnerWasSleeping[seat])) || _sim.TickCount < _nextBedTransferTick[seat] ||
                    ballActor == seat || (seat == HouseholdLife.SearchActor && _sim.PhysicalPractice?.Active == true) ||
                    _forcedMentorSeat[parent] != -1 || _careAssignments[parent].Phase != CaregivingPhase.Idle ||
                    IsInfantAssignedToAnyParent(seat))
                    continue;
                var actor = _livingActors[seat];
                var driver = actor.Body.GetComponent<EmbodimentDriver>();
                var infant = _sim.GetInfantStateBySeat(seat);
                if (driver == null || !driver.HasRoot || infant == null || infant.BeingHeld) continue;
                _careAssignments[parent] = new CareAssignment
                {
                    InfantSeat = seat, BedTransfer = true, WakeTransfer = waking,
                    Phase = CaregivingPhase.Approaching, ReturnSpot = driver.WorldPosition
                };
            }
        }

        Vector3? ContactPoint(HomeActivity activity, int item, Vector3 origin)
        {
            Vector3 center = _livingItems[item].position;
            switch (activity)
            {
                case HomeActivity.Open:
                case HomeActivity.Close: return _lidGrip.position;
                case HomeActivity.Roll: return center + Vector3.up * .065f + (origin - center).normalized * .09f;
                case HomeActivity.Stack: return _householdBodies[(int)HouseholdBody.BlockA].position + Vector3.up * .071f;
                case HomeActivity.Drink: return center + Vector3.up * .19f + (origin - center).normalized * .1f;
                case HomeActivity.Eat: return _food.position + Vector3.up * .05f;
                case HomeActivity.Sort: return center + Vector3.up * .11f;
                case HomeActivity.Tidy: return center + Vector3.up * .17f;
                case HomeActivity.FindToy:
                    return _searchLids[item - HouseholdLife.FirstSearchBox].TransformPoint(new Vector3(0f, .026f, .29f));
                default: return null;
            }
        }

        void UpdateLocalAvatar(Actor actor, Vector3? attention, Vector3? contact, bool seated, bool sleeping, bool consuming, float dt, MentorEmbodiment mentor = null)
        {
            // The supplied learner meshes have mature proportions. Infant and child anatomy retains its own view.
            bool ageAppropriate = HasAgeAppropriateAvatar(actor);
            if (ageAppropriate && !actor.LocalAvatarChecked)
            {
                actor.LocalAvatarChecked = true;
                actor.LocalAvatar = HouseholdAvatar.Load(actor.Body);
            }
            if (actor.LocalAvatar == null) return;
            bool visible = ageAppropriate;
            actor.LocalAvatar.SetVisible(visible);
            if (visible) actor.LocalAvatar.Follow(attention, contact, seated, sleeping, consuming, _sim.SimSeconds, dt, mentor);
        }

        static bool HasAgeAppropriateAvatar(Actor actor) =>
            actor.State == null || actor.Body.SampledDevelopmentDays >= HumanoidAnatomy.AdultAgeDays;

        void ToggleResearchPresentation()
        {
            _researchPresentation = !_researchPresentation;
            _showDreams = !_researchPresentation;
            foreach (var actor in _livingActors)
                if (actor != null)
                {
                    bool visible = (_remote == null || !_remote.Active) && HasAgeAppropriateAvatar(actor);
                    actor.Body.ShowEarlyClothes(!_researchPresentation && (_remote == null || !_remote.Active));
                    actor.LocalAvatar?.SetVisible(visible);
                }
            _hud.ShowResearch(_researchPresentation);
        }

        void RegisterLivingTray()
        {
            _workspace.Register(LifeTray, "Life and experience", new Vector2(248f, 286f),
                new TrayWorkspace.Layout { AnchorMin = new Vector2(.73f, .045f), AnchorMax = new Vector2(.98f, .73f), Visible = false },
                parent =>
                {
                    var scrollGo = new GameObject("Experience scroll");
                    scrollGo.transform.SetParent(parent, false);
                    var scrollRect = scrollGo.AddComponent<RectTransform>();
                    scrollRect.anchorMin = new Vector2(.03f, .40f);
                    scrollRect.anchorMax = new Vector2(.97f, .98f);
                    scrollRect.offsetMin = scrollRect.offsetMax = Vector2.zero;
                    var scroll = scrollGo.AddComponent<ScrollRect>();
                    scroll.horizontal = false;
                    scroll.scrollSensitivity = 24f;
                    var viewport = new GameObject("Viewport");
                    viewport.transform.SetParent(scrollGo.transform, false);
                    var viewRect = viewport.AddComponent<RectTransform>();
                    viewRect.anchorMin = Vector2.zero;
                    viewRect.anchorMax = Vector2.one;
                    viewRect.offsetMin = viewRect.offsetMax = Vector2.zero;
                    viewport.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
                    viewport.AddComponent<Mask>().showMaskGraphic = false;
                    _lifeText = NewLabel(viewport.transform, "Experience", 16);
                    _lifeText.alignment = TextAnchor.UpperLeft;
                    _lifeText.supportRichText = false;
                    _lifeText.verticalOverflow = VerticalWrapMode.Overflow;
                    var lifeRect = _lifeText.rectTransform;
                    lifeRect.anchorMin = new Vector2(0f, 1f);
                    lifeRect.anchorMax = new Vector2(1f, 1f);
                    lifeRect.pivot = new Vector2(0.5f, 1f);
                    lifeRect.offsetMin = lifeRect.offsetMax = Vector2.zero;
                    var fitter = _lifeText.gameObject.AddComponent<ContentSizeFitter>();
                    fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                    fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                    scroll.viewport = viewRect;
                    scroll.content = lifeRect;
                    var controls = new GameObject("Experience controls", typeof(RectTransform)).GetComponent<RectTransform>();
                    controls.SetParent(parent, false);
                    controls.anchorMin = new Vector2(.03f, .01f); controls.anchorMax = new Vector2(.97f, .15f);
                    controls.offsetMin = controls.offsetMax = Vector2.zero;
                    AddTimeButton(controls, "Next person", 0f, .28f, () => { _lifeFocus = (_lifeFocus + 1) % 4; RefreshLife(); });
                    AddTimeButton(controls, "History day", .28f, .57f, () => { _historyDaysBack = (_historyDaysBack + 1) % (_sim.DayIndex + 1); RefreshLife(); });
                    AddTimeButton(controls, "Outing", .57f, .79f, () =>
                    {
                        var outing = _sim.Skeleton.Outing;
                        bool away = _sim.Skeleton.Travel.Place != "home" || FamilyOutingActive;
                        if (away) outing.RequestCancel(_sim.SimSeconds);
                        else outing.RequestForce();
                        RefreshLife();
                    });
                    AddTimeButton(controls, "Close", .79f, 1f, () => _workspace.Toggle(LifeTray));
                    var eyes = new GameObject("Eye research controls", typeof(RectTransform)).GetComponent<RectTransform>();
                    eyes.SetParent(parent, false);
                    eyes.anchorMin = new Vector2(.03f, .16f); eyes.anchorMax = new Vector2(.97f, .30f);
                    eyes.offsetMin = eyes.offsetMax = Vector2.zero;
                    AddTimeButton(eyes, "Eye view", 0f, .30f, () =>
                        SelectLearnerVisionView((LearnerVisionView)(((int)VisionView + 1) % 7)));
                    AddTimeButton(eyes, "Eye experiment", .30f, .67f, () =>
                    {
                        if (_babies.Count == 0) return;
                        var learner = _babies[_focus];
                        int mode = (int)(learner.State.Ocular?.Mode ?? DreamMachine.Vision.OcularMode.Adaptive);
                        SetLearnerOcularMode(learner.Spec.Id, (DreamMachine.Vision.OcularMode)((mode + 1) % 8));
                        RefreshLife();
                    });
                    AddTimeButton(eyes, "Focus study", .67f, 1f, () =>
                    {
                        if (!_researchPresentation || _babies.Count == 0) return;
                        var state = _babies[_focus].State;
                        int mode = (int)(state.Concentration?.Mode ?? Mind.ResistanceMode.None);
                        state.Concentration ??= new Mind.Concentration(Mind.ResistanceMode.None);
                        state.Concentration.SetMode((Mind.ResistanceMode)((mode + 1) % 3));
                        RefreshLife();
                    });
                    var shelf = new GameObject("Library I controls", typeof(RectTransform)).GetComponent<RectTransform>();
                    shelf.SetParent(parent, false);
                    shelf.anchorMin = new Vector2(.03f, .30f); shelf.anchorMax = new Vector2(.97f, .39f);
                    shelf.offsetMin = shelf.offsetMax = Vector2.zero;
                    AddTimeButton(shelf, "Shelf study", 0f, .34f, ToggleShelfStudy);
                    AddTimeButton(shelf, "Next title", .34f, .67f, NextShelfTitle);
                    AddTimeButton(shelf, "Play title", .67f, 1f, PlaySelectedShelfTitle);
                }, () => _lifeText = null, RefreshLife);
        }

        void RefreshLife()
        {
            if (_lifeText == null) return;
            if (_remote != null && _remote.Active)
            {
                _lifeText.text = "The remote stream provides learner pose and age. Household activity records are available in local mode.";
                return;
            }
            var home = _sim.Home;
            var p = home.ReadPerson(_lifeFocus);
            string id = home.PersonId(_lifeFocus);
            var child = _sim.Find(id);
            var text = new StringBuilder(600);
            if (_researchPresentation && _babies.Count > 0 && _babies[_focus].State.Concentration is { } focus)
            {
                text.AppendLine($"{_babies[_focus].Spec.DisplayName} focus | {focus.Mode} | {focus.Interruptions} interruptions");
                if (focus.Interruptions > 0)
                    text.AppendLine($"{focus.LastThought} / {focus.LastResponse} | {focus.SuccessfulOutcomes}/{focus.ActionOutcomes} outcomes");
            }
            if (_researchPresentation && _shelfVisible)
            {
                var entry = home.LibraryShelf.Items[_shelfCursor % home.LibraryShelf.Items.Count];
                var learner = _babies.Count == 0 ? null : _babies[_focus];
                var study = learner?.State.Culture;
                text.AppendLine($"Library I | {entry.Title} | {entry.Medium}, {entry.Claim}");
                if (entry.Excerpt.Length > 0) text.AppendLine(entry.Excerpt);
                if (learner != null)
                    text.AppendLine($"{learner.Spec.DisplayName} | {(study == null ? "study off" : study.PendingItem.Length > 0 ? study.PendingItem : study.LatestItem)}");
            }
            if (_researchPresentation && _babies.Count > 0 && _babies[_focus].State.Ocular is { } ocular)
            {
                text.AppendLine($"{VisionCaption()} | {_babies[_focus].Spec.DisplayName} | {ocular.Mode}");
                text.AppendLine($"L {ocular.LeftYaw:F0}°, {ocular.LeftPitch:F0}°  R {ocular.RightYaw:F0}°, {ocular.RightPitch:F0}°");
                text.AppendLine($"Focus {1f / Mathf.Max(.01f, ocular.FocusDiopters):F2} m | fixation {ocular.FixationConfidence:P0}");
                text.AppendLine($"Fusion {ocular.FusionConfidence:P0} | unmatched {1f - ocular.FusionConfidence:P0}");
                if (ocular.MonocularProbeEye != 0)
                    text.AppendLine(ocular.MonocularProbeEye < 0 ? "Comparing with left eye alone" : "Comparing with right eye alone");
                if (ocular.LastMonocularDetailChange.HasValue)
                    text.AppendLine($"Monocular detail change {ocular.LastMonocularDetailChange.Value:+0.000;-0.000;0.000}");
            }
            text.AppendLine($"{LivingName(_pop.Find(id))}  ·  Day {_sim.DayIndex + 1}");
            if (_researchPresentation && NativeMotionEventCount > 0)
            {
                var motion = ReadNativeMotionEvent(NativeMotionEventCount - 1);
                text.AppendLine($"Motion audit  {motion.Subject} · {motion.Change} · {motion.Context} · tick {motion.Tick}");
            }
            var outing = _sim.Skeleton.Outing;
            string outingLine = $"Outing {outing.Phase} → {outing.Destination} · {outing.Activity}";
            if (outing.Phase == HouseholdOutingPhase.Delayed)
                outingLine += " · " + outing.Reason + " (" + outing.DelaySeconds.ToString("0.0") + "s)";
            text.AppendLine(outingLine);
            if (outing.Phase != HouseholdOutingPhase.Delayed && outing.Reason.Length > 0)
                text.AppendLine(outing.Reason);
            if (outing.TracePerceive.Length > 0) text.AppendLine(outing.TracePerceive);
            if (outing.TraceCanvas.Length > 0) text.AppendLine(outing.TraceCanvas);
            if (outing.TraceCallosum.Length > 0) text.AppendLine(outing.TraceCallosum);
            if (outing.TraceLibraryI.Length > 0) text.AppendLine(outing.TraceLibraryI);
            if (outing.TraceLibraryII.Length > 0) text.AppendLine(outing.TraceLibraryII);
            if (outing.TraceLibraryIII.Length > 0) text.AppendLine(outing.TraceLibraryIII);
            if (outing.TraceDream.Length > 0) text.AppendLine(outing.TraceDream);
            if (outing.TraceWake.Length > 0) text.AppendLine(outing.TraceWake);
            if (outing.TraceControl.Length > 0) text.AppendLine(outing.TraceControl);
            if (FamilyOutingActive)
                text.AppendLine(_kernelEmbodied ? "Bodies are on the town walk." : "Researcher carry-outing in progress.");
            if (!string.IsNullOrEmpty(_sim.Skeleton.LastLine))
                text.AppendLine("Mentor: " + _sim.Skeleton.LastLine);
            int logStart = Mathf.Max(0, outing.Log.Count - 4);
            for (int i = logStart; i < outing.Log.Count; i++)
                text.AppendLine("Log " + outing.Log[i]);
            if (_sim.Skeleton.Visit.Present && !_sim.Skeleton.Visit.ParentGreeted)
                text.AppendLine("Neighbor visit scheduled");
            string target = p.Item >= 0 ? HouseholdLife.ItemName(p.Item) : p.Person >= 0 ? LivingName(_pop.Find(home.PersonId(p.Person))) : "—";
            text.AppendLine($"{p.Activity}  ·  {p.Phase}");
            text.AppendLine($"Attention  {target}\nSelection  {p.Reason}");
            if (child != null) text.AppendLine($"Energy {child.Body.Energy:P0}  ·  Hunger {child.Body.Hunger:P0}");
            text.AppendLine($"Thirst {p.Thirst:P0}  ·  Planned {p.Prediction}");
            if (_sim.Skeleton != null && _lifeFocus < _sim.Skeleton.Walkers.Length && _sim.Skeleton.Walkers[_lifeFocus] != null)
            {
                var walker = _sim.Skeleton.Walkers[_lifeFocus];
                var motor = walker.Pose;
                text.AppendLine($"Motor {motor.Stage} · scale {motor.HeightScale:0.00} · overlaps {motor.Overlaps}");
                if (_lifeFocus >= FamilySeats.Son)
                    text.AppendLine($"Physical attempts {walker.PhysicalSuccesses}/{walker.PhysicalAttempts} · err {walker.InitialAttemptError:0.00} → {walker.LastAttemptError:0.00} rad · nights {walker.ConsolidatedDays}");
                if (motor.Intent) text.AppendLine($"Intent  hesitation {motor.Hesitation:0.00}s");
            }
            if (child != null)
            {
                if (_researchPresentation && child.State.CameraModel != null)
                    foreach (var track in child.State.CameraModel.Tracks)
                        text.AppendLine($"Image track {track.Id} · {track.Confidence:P0} · " +
                            (track.MissedViews == 0 ? "visible" : $"unseen for {track.MissedViews} samples"));
                var dream = child.State.Library.GetOrNull($"dream:camera:day{_sim.DayIndex + 1}") ??
                    child.State.Library.GetOrNull($"dream:camera:day{_sim.DayIndex}");
                if (dream != null && dream.Appendices.Count > 0)
                    text.AppendLine(ImageryLine(child.State));
                text.AppendLine($"Three Libraries · Lib III {child.State.Library.Count} records ({child.State.Library.AppendixCount} amendments) · accuracy {child.State.BeliefAccuracy:P0}");
                var dreamTrip = child.State.Library.GetOrNull("dream:outing:day" + (_sim.DayIndex + 1))
                    ?? child.State.Library.GetOrNull("dream:outing:day" + _sim.DayIndex);
                if (dreamTrip != null) text.AppendLine("Dream replay · " + dreamTrip.Statement);
                InfantState infant = _sim.GetInfantState(id);
                if (infant != null)
                {
                    text.AppendLine($"Posture {infant.PostureMode} · Milestone {infant.Milestones.HighestDemonstratedStage()} · Quad={infant.Milestones.QuadrupedSupport} Crawl={infant.Milestones.Crawling} ({infant.Milestones.TotalCrawlDistanceM:0.00}m, alt={infant.Milestones.AlternatingLimbCycles}) · Curiosity {infant.PersistentCuriosity:0.00}");
                    text.AppendLine($"Need {infant.PrimaryNeed} · Discomfort {infant.Discomfort:0.00} · Agitation {infant.Agitation:0.00} · Cry {infant.CryIntensity:0.00}");
                    text.AppendLine($"Behavior {infant.CurrentBehavior} · Care {infant.CarePhase}{(infant.BeingHeld ? $" (held by {SeatDisplayName(infant.HeldBySeat)}, headSupport={infant.HeadSupported})" : "")}");
                    text.AppendLine($"Sensory {infant.AttentionTargetLabel} (obs={infant.Milestones.SensoryObservations}, exp={infant.Milestones.ExploratoryActions})");
                    text.AppendLine($"Earned Trust · Merlin {infant.CaregiverTrust[0]:0.00} (fam {infant.CaregiverFamiliarity[0]:0.00}) · Marie {infant.CaregiverTrust[1]:0.00} (fam {infant.CaregiverFamiliarity[1]:0.00})");
                    var intent = infant.CurrentIntention;
                    text.AppendLine($"Intention  {intent.Action} · feasible={intent.PhysicallyFeasible} (cap {intent.PhysicalCapability:P0})");
                    text.AppendLine($"  Why: {intent.Motivation} -> {intent.PredictedOutcome}");
                    text.AppendLine($"  Result: {intent.ActualResult}");
                }
            }
            if (p.KnowledgeEvidence >= 0) text.AppendLine($"Learned affordance  {p.Knowledge}  ·  evidence {p.KnowledgeEvidence}");
            text.AppendLine($"Attempts {p.Attempts}  ·  Outcomes {p.Successes}\nWitnessed {p.Observed}  ·  Imitated {p.Imitated}");
            if (_lifeFocus == HouseholdLife.SearchActor) AppendSpatialSearch(text, home);
            var sort = home.ReadCompetence(_lifeFocus, HouseholdLife.SortingBoard);
            text.AppendLine($"Shape board  ·  independent {sort.IndependentSuccesses}/{sort.IndependentAttempts}  ·  failed {sort.Failures}");
            if (sort.LastIndependentSuccess >= 0)
            {
                var evidence = home.Experience(sort.LastIndependentSuccess);
                text.AppendLine(evidence.Source >= 0 ? $"Last fit  ·  source {evidence.Source}" : $"Last fit  ·  tick {evidence.Tick}");
            }
            int scan = home.LastSocketDecision(_lifeFocus);
            if (scan >= 0)
            {
                var record = home.Experience(scan);
                var decision = new SocketDecision(record.Details);
                text.AppendLine($"Socket {decision.Choice + 1}  ·  {decision.Observations} inspections");
                text.AppendLine($"Uncertainty {decision.UncertaintyBefore} → {decision.UncertaintyAfter}{(decision.Contradiction ? "  ·  context changed" : "")}");
                if (record.Source >= 0) text.AppendLine($"Prior fit  ·  episode {record.Source}");
                for (int slot = 0; slot < 3; slot++)
                    if ((decision.ObservedSlots & (1 << slot)) != 0)
                    {
                        SocketFeatures visible = decision.Observed(slot);
                        text.AppendLine($"Socket {slot + 1}  ·  aspect {visible.Aspect}  ·  edge {visible.Edge}");
                    }
            }
            if (p.Replay >= 0)
            {
                var dream = home.Experience(p.Replay);
                string where = dream.Target >= 0 && dream.Target < HouseholdLife.ItemCount ? HouseholdLife.ItemName(dream.Target) : "home";
                text.AppendLine(_showDreams ? $"Dreaming now  {dream.Activity} at {where}  ·  tick {dream.Tick}" : $"Night replay  {dream.Activity}  ·  tick {dream.Tick}");
            }
            int historyDay = Mathf.Max(0, _sim.DayIndex - _historyDaysBack);
            int dayStart = Mathf.FloorToInt(historyDay * WorldSimulation.DayLength / WorldSimulation.Dt);
            int dayEnd = Mathf.FloorToInt((historyDay + 1) * WorldSimulation.DayLength / WorldSimulation.Dt);
            int start = LowerExperienceBound(home, dayStart), end = LowerExperienceBound(home, dayEnd);
            int count = 0, shown = 0;
            for (int i = start; i < end; i++) if (home.Experience(i).Actor == _lifeFocus) count++;
            text.AppendLine($"Tick day {historyDay + 1}  ·  {count} records");
            for (int i = end - 1; i >= start && shown < 4; i--)
            {
                var e = home.Experience(i);
                if (e.Actor != _lifeFocus) continue;
                text.AppendLine($"{e.Tick}  {e.Evidence}  ·  {e.Activity}{(e.Changed ? "  ·  changed state" : "")}");
                shown++;
            }
            _lifeText.text = text.ToString();
        }

        static void AppendSpatialSearch(StringBuilder text, HouseholdLife home)
        {
            var search = home.ReadSpatialSearch();
            if (search.Sighting < 0) return;
            var knowledge = home.ReadSupportedToyLocation();
            text.AppendLine($"Red boat search | {search.Stage}");
            text.AppendLine($"Last seen {SearchBoxName(knowledge.Box)} | tick {knowledge.Tick} | episode {knowledge.Evidence}");
            if (search.Stage == SpatialStage.Introduction || search.Stage == SpatialStage.Waiting) return;
            text.AppendLine($"Expected {SearchBoxName(search.Expected)} | {search.Confidence}");
            text.AppendLine($"Observed {SearchBoxName(search.Observed)} | {search.Remaining} checks left");
            bool approaching = home.ReadPerson(HouseholdLife.SearchActor).Activity == HomeActivity.FindToy;
            if (search.Stage == SpatialStage.Searching && search.Selected >= 0)
                text.AppendLine($"{(approaching ? "Selected" : "Last checked")} {SearchBoxName(search.Selected)} | {search.Selection}");
            for (int box = 0; box < HouseholdLife.SearchBoxCount; box++)
            {
                int flag = 1 << box;
                if ((search.Negative & flag) != 0) text.AppendLine($"Boat absent at {SearchBoxName(box)}");
                else if ((search.Candidates & flag) != 0 && box != search.Selected)
                    text.AppendLine($"Possible {SearchBoxName(box)}");
            }
        }

        static string SearchBoxName(int box) => box < 0 ? "unknown" : HouseholdLife.ItemName(HouseholdLife.FirstSearchBox + box);

        static int LowerExperienceBound(HouseholdLife home, int tick)
        {
            int first = 0, end = home.ExperienceCount;
            while (first < end)
            {
                int middle = first + (end - first) / 2;
                if (home.Experience(middle).Tick < tick) first = middle + 1;
                else end = middle;
            }
            return first;
        }
    }
}
