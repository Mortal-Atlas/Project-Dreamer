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
        Transform _lid, _revealed, _stackA, _stackB, _food, _water;
        Transform _lidGrip;
        Transform _storedToys, _boardMark;
        readonly Transform[] _socketMarks = new Transform[3];
        static readonly Vector3[] SocketPositions = { new Vector3(-.16f, .107f, -.03f),
            new Vector3(0, .107f, -.03f), new Vector3(.16f, .107f, -.03f) };
        readonly Transform[] _sortPieces = new Transform[3];
        readonly Transform[] _searchLids = new Transform[HouseholdLife.SearchBoxCount];
        readonly Transform[] _searchLabels = new Transform[HouseholdLife.SearchBoxCount];
        Transform _redBoat, _stripedBoat;
        Text _lifeText;
        int _lifeFocus = 2, _historyDaysBack;
        bool _researchPresentation;
        bool _showDreams = true;
        readonly Transform[] _sleepDreams = new Transform[4];
        readonly TextMesh[] _sleepDreamText = new TextMesh[4];
        readonly int[] _nextPhysicalFeedbackTick = new int[4];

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
            var root = new GameObject("Household play and rest area").transform;
            Transform floor = Piece(root, PrimitiveType.Cube, "Floor", new Vector3(0f, -0.036f, 1.2f), new Vector3(8.4f, 0.08f, 7.4f), "#C4A574");
            // Keep Ground (y=0) as the single authoritative floor collider so feet never step between two offset floor planes.
            var floorCol = floor.GetComponent<Collider>();
            if (floorCol != null) Destroy(floorCol);
            // Cutaway low curb on the camera-facing North wall so the default room view never clips or hides Arthur & Alice.
            Piece(root, PrimitiveType.Cube, "North wall", new Vector3(0f, 0.10f, 4.85f), new Vector3(8.4f, 0.20f, 0.1f), "#E8D4BE");
            Piece(root, PrimitiveType.Cube, "South wall left", new Vector3(-2.5f, 1.2f, -2.4f), new Vector3(3.3f, 2.5f, 0.1f), "#F4E7D6");
            Piece(root, PrimitiveType.Cube, "South wall right", new Vector3(2.7f, 1.2f, -2.4f), new Vector3(2.9f, 2.5f, 0.1f), "#F4E7D6");
            Piece(root, PrimitiveType.Cube, "West wall", new Vector3(-4.15f, 1.2f, 1.2f), new Vector3(0.1f, 2.5f, 7.4f), "#E8D4BE");
            Piece(root, PrimitiveType.Cube, "East wall", new Vector3(4.15f, 1.2f, 1.2f), new Vector3(0.1f, 2.5f, 7.4f), "#E8D4BE");
            Piece(root, PrimitiveType.Cylinder, "Rug", new Vector3(0.15f, 0.006f, 1.45f), new Vector3(2.8f, 0.005f, 2.8f), "#C47B62");
            var sofa = new GameObject("Sofa").transform;
            sofa.SetParent(root, false);
            sofa.localPosition = new Vector3(-1.7f, 0f, 3.15f);
            Piece(sofa, PrimitiveType.Capsule, "Sofa seat", new Vector3(0f, 0.28f, 0f), new Vector3(1.5f, 0.22f, 0.55f), "#8E5A4A");
            Piece(sofa, PrimitiveType.Capsule, "Sofa back", new Vector3(0f, 0.58f, -0.22f), new Vector3(1.5f, 0.36f, 0.16f), "#A56B58");
            Piece(root, PrimitiveType.Capsule, "Terrace", new Vector3(0, -.022f, 1.45f), new Vector3(6.2f, 0.03f, 4.2f), "#D7C4A4");
            // Keep Play mat clearly visible above the rug/terrace without altering the single authoritative Ground collider.
            Transform playMat = Piece(root, PrimitiveType.Cube, "Play mat", new Vector3(0, .014f, 1.44f), new Vector3(2.15f, .006f, 1.32f), "#688C80");
            var matCol = playMat.GetComponent<Collider>();
            if (matCol != null) Destroy(matCol);
            for (int i = 0; i < _livingItems.Length; i++)
            {
                var item = new GameObject(HouseholdLife.ItemName(i)).transform;
                item.SetParent(root, false);
                _livingItems[i] = item;
            }
            Piece(_livingItems[0], PrimitiveType.Cube, "Picture card", new Vector3(0, .045f, 0), new Vector3(.34f, .08f, .23f), "#EBCFA2");
            Piece(_livingItems[0], PrimitiveType.Cylinder, "Printed moon", new Vector3(-.07f, .086f, 0), new Vector3(.10f, .004f, .10f), "#2E535B");
            Piece(_livingItems[0], PrimitiveType.Cube, "Printed house", new Vector3(.07f, .086f, 0), new Vector3(.07f, .004f, .09f), "#C46C55");
            Transform ball = Piece(_livingItems[HouseholdLife.BallItem], PrimitiveType.Sphere, "Ball", Vector3.zero,
                Vector3.one * (2f * HouseholdLife.BallRadius), "#E3A540");
            if (ball.GetComponent<SphereCollider>() == null) ball.gameObject.AddComponent<SphereCollider>();
            if (ball.GetComponent<Rigidbody>() == null)
            {
                var ballBody = ball.gameObject.AddComponent<Rigidbody>();
                ballBody.mass = 0.25f;
                ballBody.linearDamping = 0.2f;
            }
            Piece(_livingItems[HouseholdLife.BallItem], PrimitiveType.Sphere, "Ball seam", Vector3.zero,
                new Vector3(.253f, .05f, .253f), "#F4D09F");
            _ballShelf = Piece(root, PrimitiveType.Cube, "Ball transfer table", Vector3.zero,
                new Vector3(2f * HouseholdLife.BallShelfHalfWidth, HouseholdLife.BallShelfTop, 2f * HouseholdLife.BallShelfHalfDepth),
                "#486E77");
            _ballShelf.gameObject.SetActive(false);
            Piece(_livingItems[2], PrimitiveType.Cube, "Block base", new Vector3(0, .075f, 0), Vector3.one * .15f, "#B77443");
            _stackA = Piece(_livingItems[2], PrimitiveType.Cube, "Block A", Vector3.zero, Vector3.one * .14f, "#BD6151");
            _stackB = Piece(_livingItems[2], PrimitiveType.Cube, "Block B", Vector3.zero, Vector3.one * .135f, "#E6BB73");
            Box(_livingItems[3], .37f, .23f, "#A35E49");
            _lid = new GameObject("Working lid").transform;
            _lid.SetParent(_livingItems[3], false);
            _lid.localPosition = new Vector3(0, .23f, -.16f);
            Piece(_lid, PrimitiveType.Cube, "Lid", new Vector3(0, 0, .16f), new Vector3(.40f, .034f, .35f), "#D19465");
            _lidGrip = Piece(_lid, PrimitiveType.Cube, "Lid handle", new Vector3(0, .037f, .27f),
                new Vector3(.11f, .04f, .055f), "#80513D");
            _revealed = Piece(_livingItems[3], PrimitiveType.Sphere, "Contents", new Vector3(0, .10f, 0), Vector3.one * .14f, "#83B8A4");
            Box(_livingItems[4], .37f, .19f, "#A87857");
            _food = Piece(_livingItems[4], PrimitiveType.Sphere, "Food portions", new Vector3(0, .22f, 0), new Vector3(.25f, .12f, .25f), "#87A95D");
            Piece(_livingItems[5], PrimitiveType.Cylinder, "Cup", new Vector3(0, .105f, 0), new Vector3(.24f, .105f, .24f), "#C8DAD7");
            _water = Piece(_livingItems[5], PrimitiveType.Cylinder, "Water fill", new Vector3(0, .212f, 0), new Vector3(.19f, .007f, .19f), "#6BACC0");
            for (int i = 6; i < 8; i++)
            {
                var seat = _livingItems[i];
                Piece(seat, PrimitiveType.Cube, "Learner seat", new Vector3(0, .05f, 0), new Vector3(.32f, .07f, .31f), "#946451");
                Piece(seat, PrimitiveType.Cube, "Chair back", new Vector3(0, .16f, -.15f), new Vector3(.32f, .21f, .04f), "#B4805D");
            }
            for (int i = 8; i < HouseholdLife.SortingBoard; i++)
            {
                var bed = _livingItems[i];
                if (i >= 10) bed.localScale = new Vector3(.84f, 1f, .72f);
                Piece(bed, PrimitiveType.Cube, "Bed frame", new Vector3(0, .10f, -.69f), new Vector3(.66f, .20f, 1.48f), "#775641");
                Piece(bed, PrimitiveType.Cube, "Linen", new Vector3(0, .22f, -.69f), new Vector3(.64f, .14f, 1.42f), "#8FA9AE");
                Piece(bed, PrimitiveType.Cube, "Pillow", new Vector3(0, .31f, -1.27f), new Vector3(.50f, .09f, .25f), "#E8D8BC");
            }
            Piece(root, PrimitiveType.Cube, "Supply shelf", new Vector3(-2.45f, .34f, 1.38f), new Vector3(.54f, .69f, .85f), "#8A614D");
            Piece(root, PrimitiveType.Cube, "Supply table", new Vector3(2.40f, .27f, 2.90f), new Vector3(.55f, .54f, .61f), "#A77454");
            var sort = _livingItems[HouseholdLife.SortingBoard];
            Piece(sort, PrimitiveType.Cube, "Shape board", new Vector3(0, .05f, 0), new Vector3(.60f, .10f, .35f), "#6A858F");
            _socketMarks[0] = Piece(sort, PrimitiveType.Cylinder, "Round socket", SocketPositions[0], new Vector3(.12f,.002f,.12f), "#F0D491");
            _socketMarks[1] = Piece(sort, PrimitiveType.Cube, "Square socket", SocketPositions[1], new Vector3(.11f,.004f,.11f), "#D78A74");
            _socketMarks[2] = Piece(sort, PrimitiveType.Cube, "Long socket", SocketPositions[2], new Vector3(.064f,.008f,.13f), "#B3CCC3");
            _boardMark = Piece(sort, PrimitiveType.Cube, "Orientation mark", Vector3.zero, new Vector3(.044f, .014f, .045f), "#EFD796");
            var cuePosition = new Vector3(0, .065f, .24f);
            _sortPieces[0] = Piece(sort, PrimitiveType.Cylinder, "Round piece", cuePosition, new Vector3(.10f, .054f, .10f), "#F0D491");
            _sortPieces[1] = Piece(sort, PrimitiveType.Cube, "Square piece", cuePosition, new Vector3(.098f, .11f, .098f), "#D78A74");
            _sortPieces[2] = Piece(sort, PrimitiveType.Cube, "Long piece", cuePosition, new Vector3(.055f, .11f, .12f), "#B3CCC3");
            Box(_livingItems[HouseholdLife.ToyBin], .43f, .15f, "#89756A");
            _storedToys = Piece(_livingItems[HouseholdLife.ToyBin], PrimitiveType.Cube, "Blocks stored in bin", new Vector3(0, .097f, 0), new Vector3(.21f,.12f,.17f), "#BC775B");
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
                var lid = new GameObject("Search container lid").transform;
                lid.SetParent(parent, false);
                lid.localPosition = new Vector3(0, .14f, -.16f);
                Piece(lid, PrimitiveType.Cube, "Lid panel", new Vector3(0, 0, .16f),
                    new Vector3(.37f, .03f, .35f), colors[box]);
                _searchLabels[box] = Piece(lid, PrimitiveType.Cube, "Visible label", new Vector3(0, .019f, .24f),
                    new Vector3(.075f, .006f, .05f), "#EBCB77");
                _searchLids[box] = lid;
            }
            _redBoat = BuildSearchBoat(root, HouseholdLife.TargetToyId, false);
            _stripedBoat = BuildSearchBoat(root, HouseholdLife.SimilarToyId, true);
        }

        Transform BuildSearchBoat(Transform root, string id, bool stripe)
        {
            Transform boat = new GameObject(id).transform;
            boat.SetParent(root, false);
            Piece(boat, PrimitiveType.Cube, "Boat hull", new Vector3(0, .018f, 0),
                new Vector3(.115f, .033f, .19f), "#CC483A");
            Piece(boat, PrimitiveType.Cube, "Cabin", new Vector3(0, .06f, -.018f),
                new Vector3(.063f, .068f, .071f), "#EAA77B");
            if (stripe) Piece(boat, PrimitiveType.Cube, "Ivory stripe", new Vector3(0, .04f, .064f),
                new Vector3(.105f, .009f, .025f), "#EFE0C2");
            return boat;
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
            _sleepDreamText[index].text = replay.Tick == 0 && replay.Target == 0 ? "dreaming" : replay.Activity + "\n" + where;
            if (Camera.main != null) _sleepDreamText[index].transform.rotation = Camera.main.transform.rotation;
        }

        void DrawLivingSearch(HouseholdLife life, float blend)
        {
            int red = -1, striped = -1;
            for (int box = 0; box < _searchLids.Length; box++)
            {
                var visible = life.ReadSearchBox(box);
                var lid = _searchLids[box];
                lid.localRotation = Quaternion.Slerp(lid.localRotation,
                    Quaternion.Euler(visible.Open ? -83f : 0f, 0f, 0f), blend);
                _searchLabels[box].gameObject.SetActive(life.HasSearchLabel(box));
                if (visible.VisibleToy == HouseholdLife.TargetToy) red = box;
                if (visible.VisibleToy == HouseholdLife.SimilarToy) striped = box;
            }
            PlaceSearchBoat(_redBoat, red);
            PlaceSearchBoat(_stripedBoat, striped);
        }

        void PlaceSearchBoat(Transform boat, int box)
        {
            boat.gameObject.SetActive(box >= 0);
            if (box >= 0) boat.position = _livingItems[HouseholdLife.FirstSearchBox + box].position + Vector3.up * .049f;
        }

        void Box(Transform parent, float width, float height, string color)
        {
            Piece(parent, PrimitiveType.Cube, "Base", Vector3.up * .025f, new Vector3(width, .05f, width), color);
            for (int i = -1; i <= 1; i += 2)
            {
                Piece(parent, PrimitiveType.Cube, "Side", new Vector3(i * width * .46f, height * .5f, 0), new Vector3(.025f, height, width), color);
                Piece(parent, PrimitiveType.Cube, "End", new Vector3(0, height * .5f, i * width * .46f), new Vector3(width, height, .025f), color);
            }
        }

        Transform Piece(Transform parent, PrimitiveType shape, string part, Vector3 local, Vector3 scale, string color)
        {
            Transform mesh = CharacterFactory.Primitive(parent, shape, _unlit, CharacterFactory.Hex(color), local, scale, 0);
            mesh.name = part;
            return mesh;
        }

        void DrawLiving(float dt)
        {
            HouseholdLife life = _sim.Home;
            for (int i = 0; i < _livingItems.Length; i++)
            {
                var item = life.ReadItem(i);
                _livingItems[i].position = new Vector3(item.X, i == HouseholdLife.BallItem ? HouseholdLife.BallRadius : 0f, item.Z);
            }
            DrawBall();
            int stack = life.ReadItem(2).Value;
            float blend = 1f - Mathf.Exp(-9f * dt);
            _stackA.localPosition = Vector3.Lerp(_stackA.localPosition, stack > 0 ? new Vector3(0, .22f, 0) : new Vector3(.18f, .07f, 0), blend);
            _stackB.localPosition = Vector3.Lerp(_stackB.localPosition, stack > 1 ? new Vector3(0, .357f, 0) : new Vector3(-.18f, .068f, 0), blend);
            bool open = life.ReadItem(3).Value != 0;
            _lid.localRotation = Quaternion.Slerp(_lid.localRotation, Quaternion.Euler(open ? -73f : 0f, 0f, 0f), blend);
            _revealed.gameObject.SetActive(open);
            _food.gameObject.SetActive(life.ReadItem(4).Value > 0);
            _water.gameObject.SetActive(life.ReadItem(5).Value > 0);
            int sortingState = life.ReadItem(HouseholdLife.SortingBoard).Value;
            int rotation = ShapeBoard.Rotation(sortingState);
            _boardMark.localPosition = new Vector3(SocketPositions[rotation].x, .107f, -.136f);
            for (int i = 0; i < _sortPieces.Length; i++)
            {
                _socketMarks[i].localPosition = SocketPositions[ShapeBoard.Socket(i, rotation)];
                _sortPieces[i].gameObject.SetActive(i == ShapeBoard.Cue(sortingState));
            }
            _storedToys.gameObject.SetActive(life.ReadItem(HouseholdLife.ToyBin).Value > 0);
            DrawLivingSearch(life, blend);
            for (int i = 0; i < _livingActors.Length; i++)
                if (_livingActors[i] == null) _livingActors[i] = _actors[life.PersonId(i)];
            UpdateInfantRegulationAndCareAssignments(dt);
            int ballActor = life.BallIntent?.Actor ?? -1;
            for (int i = 0; i < _livingActors.Length; i++)
            {
                Actor actor = _livingActors[i];
                var state = life.ReadPerson(i);
                bool ballPractice = ballActor == i;
                bool practicing = ballPractice || i == HouseholdLife.SearchActor && _sim.PhysicalPractice?.Active == true;
                bool goingToBed = !practicing && state.Activity == HomeActivity.Sleep;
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
                if (goingToBed) goal = new Vector3(bed.LieX, bed.MattressY, bed.LieZ);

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
                    bool seatedNow = practicing || state.Activity == HomeActivity.Rest && state.Item >= 0 && !mentorCtrl.Walking;
                    bool teaching = state.Reason == HomeReason.Teach || (acting && state.Item >= 0);
                    bool finishingHoldBeforeBed = sleeping && mentorCtrl.IsHoldingInfant;
                    if (!sleeping || finishingHoldBeforeBed)
                        DriveMentorCaregiving(i, mentorCtrl, dt, ref goal, ref attention, ref contact, ref teaching, ref seatedNow);
                    else
                        mentorCtrl.ClearCaregivingPose();
                    int zoneCount = BuildSafetyZonesForParent(i, out InfantSafetyZone[] safetyZones);
                    bool effectiveSleep = sleeping && !finishingHoldBeforeBed;
                    mentorCtrl.StepMentor(goal, attention, contact, teaching, seatedNow, effectiveSleep, bed, _sim.SimSeconds, dt, safetyZones, zoneCount);
                    actor.Pos = mentorCtrl.WorldPosition;
                    actor.Yaw = mentorCtrl.YawDegrees;
                }
                else
                {
                    driver = actor.Body.GetComponent<EmbodimentDriver>();
                    if (driver == null) driver = actor.Body.gameObject.AddComponent<EmbodimentDriver>();
                    driver.SetPaused(_governor.Paused || _awaitingLifeChoice);
                    if (haveGait) driver.Offer(posed, goal, goingToBed);
                    if (infant != null)
                    {
                        driver.OfferInfantCommand(infant.MotorCommand);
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
                    float ageDays = actor.State != null ? actor.State.Physiology.AgeDays : 0f;
                    float development = BodyGrowth.DevelopmentDays(ageDays);
                    actor.Body.ApplyDevelopmentAge(development);
                    actor.Pos = driver.HasRoot ? driver.WorldPosition : actor.Body.transform.position;
                    if (haveGait)
                    {
                        var hands = actor.Body.GetComponentsInChildren<GraspPoint>();
                        for (int h = 0; h < hands.Length; h++) hands[h].Reaching = acting && posed.Hesitation < 0.2f;
                    }
                }

                actor.Body.ShowEarlyClothes(!_researchPresentation);
                float moved = Vector3.Distance(previous, actor.Pos);
                actor.GaitDistance += moved;
                // Intention debug spheres are strictly hidden by default and only shown when explicitly toggled on.
                ShowIntent(actor, _showIntentionMarkers && !isMentor && haveGait && posed.Intent, goal);
                bool seated = practicing || state.Activity == HomeActivity.Rest && state.Item >= 0 && moved < .002f;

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
                    bool succeeded = stable && measuredErr < 0.72f;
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
                    seated, sleeping, acting && (state.Activity == HomeActivity.Eat || state.Activity == HomeActivity.Drink), dt, mentorCtrl);
            }

            // Measure live physical foot-to-infant clearance across all floor infants for safety verification.
            for (int p = 0; p < FamilySeats.Son; p++)
            {
                var mentor = _livingActors[p]?.Body?.GetComponent<MentorEmbodiment>();
                if (mentor == null) continue;
                for (int s = FamilySeats.Son; s <= FamilySeats.Daughter; s++)
                {
                    InfantState infant = _sim.GetInfantStateBySeat(s);
                    if (infant != null && infant.BeingHeld) continue;
                    var babyDriver = _livingActors[s]?.Body?.GetComponent<EmbodimentDriver>();
                    if (babyDriver != null) mentor.ObserveInfantFootClearance(babyDriver);
                }
            }
            DrawPractice();
        }

        Vector3? ContactPoint(HomeActivity activity, int item, Vector3 origin)
        {
            Vector3 center = _livingItems[item].position;
            switch (activity)
            {
                case HomeActivity.Open:
                case HomeActivity.Close: return _lidGrip.position;
                case HomeActivity.Roll: return center + Vector3.up * .065f + (origin - center).normalized * .09f;
                case HomeActivity.Stack: return _stackA.position + Vector3.up * .071f;
                case HomeActivity.Drink: return center + Vector3.up * .19f + (origin - center).normalized * .1f;
                case HomeActivity.Eat: return _food.position + Vector3.up * .05f;
                case HomeActivity.Sort: return center + Vector3.up * .11f;
                case HomeActivity.Tidy: return center + Vector3.up * .17f;
                case HomeActivity.FindToy: return center + Vector3.up * .16f + (origin - center).normalized * .13f;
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
                    _lifeText = NewLabel(parent, "Experience", 20);
                    _lifeText.alignment = TextAnchor.UpperLeft;
                    _lifeText.resizeTextForBestFit = true;
                    _lifeText.resizeTextMinSize = 12;
                    _lifeText.resizeTextMaxSize = 20;
                    _lifeText.rectTransform.anchorMin = new Vector2(.05f, .20f);
                    _lifeText.rectTransform.anchorMax = new Vector2(.95f, .96f);
                    _lifeText.rectTransform.offsetMin = _lifeText.rectTransform.offsetMax = Vector2.zero;
                    var controls = new GameObject("Experience controls", typeof(RectTransform)).GetComponent<RectTransform>();
                    controls.SetParent(parent, false);
                    controls.anchorMin = new Vector2(.03f, .01f); controls.anchorMax = new Vector2(.97f, .20f);
                    controls.offsetMin = controls.offsetMax = Vector2.zero;
                    AddTimeButton(controls, "Next person", 0f, .43f, () => { _lifeFocus = (_lifeFocus + 1) % 4; RefreshLife(); });
                    AddTimeButton(controls, "History day", .43f, .76f, () => { _historyDaysBack = (_historyDaysBack + 1) % (_sim.DayIndex + 1); RefreshLife(); });
                    AddTimeButton(controls, "Close", .76f, 1f, () => _workspace.Toggle(LifeTray));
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
            text.AppendLine($"{LivingName(_pop.Find(id))}  ·  Day {_sim.DayIndex + 1}");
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
                text.AppendLine($"Three Libraries · Lib III {child.State.Library.Count} records ({child.State.Library.AppendixCount} amendments) · accuracy {child.State.BeliefAccuracy:P0}");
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
