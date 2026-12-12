using DreamMachine.Body;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        static readonly Vector3 ParkPool = new Vector3(-10.1f, 0f, -28.3f);
        static readonly (BodySegment Segment, string Pivot, float Offset)[] ParkPatches =
        {
            (BodySegment.LeftFoot, "leftAnkle", .045f), (BodySegment.RightFoot, "rightAnkle", .045f),
            (BodySegment.LeftHand, "leftHand", .012f), (BodySegment.RightHand, "rightHand", .012f)
        };
        readonly Transform[] _parkReeds = new Transform[8];
        AdaptiveTownLeaf _parkLeaf;
        Rigidbody _parkLeafBody;
        Mesh _parkWater;
        Vector3[] _parkWaterPoints;
        int _parkVisualTick = -1;

        void BuildParkWater(Transform parent)
        {
            var baseRock = Piece(parent, PrimitiveType.Cube, "Shallow pool bed", ParkPool - Vector3.up * .004f,
                new Vector3(2.65f, .015f, 1.95f), "#557C55");
            var water = new GameObject("Playground shallow pool");
            water.transform.SetParent(baseRock.parent, false);
            water.transform.position = ParkPool;
            _parkWater = new Mesh { name = "Shared park wave surface" };
            _parkWater.MarkDynamic();
            const int rings = 5, spokes = 24;
            _parkWaterPoints = new Vector3[rings * spokes + 1];
            var triangles = new int[spokes * (1 + 2 * (rings - 1)) * 3];
            int triangle = 0;
            for (int ring = 0; ring < rings; ring++)
            for (int spoke = 0; spoke < spokes; spoke++)
            {
                int point = 1 + ring * spokes + spoke, next = 1 + ring * spokes + (spoke + 1) % spokes;
                float angle = spoke * Mathf.PI * 2f / spokes, radius = (ring + 1f) / rings;
                _parkWaterPoints[point] = new Vector3(Mathf.Cos(angle) * radius * ParkEnvironment.HalfWidth,
                    .01f, Mathf.Sin(angle) * radius * ParkEnvironment.HalfLength);
                triangles[triangle++] = ring == 0 ? 0 : point - spokes;
                triangles[triangle++] = next;
                triangles[triangle++] = point;
                if (ring == 0) continue;
                triangles[triangle++] = point - spokes;
                triangles[triangle++] = next - spokes;
                triangles[triangle++] = next;
            }
            _parkWater.vertices = _parkWaterPoints;
            _parkWater.triangles = triangles;
            _parkWater.RecalculateNormals();
            _parkWater.bounds = new Bounds(Vector3.up * .05f, new Vector3(2.5f, .25f, 1.8f));
            water.AddComponent<MeshFilter>().sharedMesh = _parkWater;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var surfaceMaterial = shader == null ? MakeTownMat("#3F90A1") : new Material(shader);
            if (shader != null)
            {
                surfaceMaterial.SetColor("_BaseColor", new Color(.13f, .51f, .60f));
                surfaceMaterial.SetFloat("_Smoothness", .84f);
                surfaceMaterial.SetFloat("_Metallic", .12f);
            }
            water.AddComponent<MeshRenderer>().sharedMaterial = surfaceMaterial;
            for (int i = 0; i < _parkReeds.Length; i++)
            {
                float angle = i * Mathf.PI / 4f;
                var position = ParkPool + new Vector3(Mathf.Cos(angle) * 1.32f, .12f, Mathf.Sin(angle) * .96f);
                _parkReeds[i] = Piece(parent, PrimitiveType.Cylinder, "Pool shore reed", position,
                    new Vector3(.028f, .10f + (i % 3) * .03f, .028f), "#637D39");
            }
            var leaf = SolidPiece(parent, PrimitiveType.Sphere, "Pool-side leaf", ParkPool + new Vector3(.72f, .44f, .78f),
                new Vector3(.09f, .022f, .18f), "#7B9A44");
            _parkLeaf = leaf.gameObject.AddComponent<AdaptiveTownLeaf>();
            _parkLeaf.Initialize();
            _parkLeafBody = leaf.GetComponent<Rigidbody>();
        }

        void StepPark(float dt)
        {
            if (_parkWater == null || _sim == null) return;
            float seconds = _sim.SimSeconds;
            if (_parkVisualTick != _sim.TickCount && _sim.TickCount % 3 == 0)
            {
                _parkVisualTick = _sim.TickCount;
                for (int i = 0; i < _parkWaterPoints.Length; i++)
                {
                    ref Vector3 point = ref _parkWaterPoints[i];
                    point.y = ParkEnvironment.Surface(point.x, point.z, seconds);
                }
                _parkWater.vertices = _parkWaterPoints;
                _parkWater.RecalculateNormals();
                foreach (var reed in _parkReeds)
                {
                    var local = reed.position - ParkPool;
                    var wind = ParkEnvironment.Air(local.x, local.z, seconds);
                    reed.localRotation = Quaternion.Euler(wind.Y * 13f, 0f, -wind.X * 13f);
                }
            }
            if (_parkLeaf != null && _parkLeaf.Active)
            {
                var offset = _parkLeafBody.position - ParkPool;
                var wind = ParkEnvironment.Air(offset.x, offset.z, seconds);
                _parkLeafBody.AddForce(new Vector3(wind.X, 0f, wind.Y) * .42f, ForceMode.Acceleration);
            }
            for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
            {
                var actor = _livingActors[seat];
                var body = actor?.Body;
                if (body == null || actor.State == null) continue;
                var moisture = actor.State.Moisture;
                var offset = body.transform.position - ParkPool;
                bool near = offset.x * offset.x + offset.z * offset.z <= 9f;
                if (!near && moisture.ActivePatches == 0) continue;
                var wind = near ? ParkEnvironment.Air(offset.x, offset.z, seconds) : default;
                foreach (var patch in ParkPatches)
                {
                    var pivot = body.RigPivot(patch.Pivot);
                    if (pivot == null) continue;
                    var point = pivot.position - ParkPool;
                    float depth = near ? ParkEnvironment.WetDepth(point.x, point.y - patch.Offset, point.z, seconds) : 0f;
                    float previousWetness = moisture.WetnessOf(patch.Segment);
                    if (moisture.Sample(patch.Segment, depth, wind.Length(), dt))
                    {
                        actor.State.Library.AppendExperience($"park:water:{patch.Segment}", "Sensed water on a skin patch",
                            $"patch {patch.Segment}, depth {depth:F3}m", .72f, _sim.TickCount, "native-park-water");
                        actor.State.EnsureMindCloud().AddObservation(_sim.TickCount, "tactile", patch.Segment.ToString(),
                            "wet skin", 0f, .65f);
                    }
                    float wetness = moisture.WetnessOf(patch.Segment);
                    if (_sim.TickCount % 4 == 0 && (wetness > 0f || previousWetness > 0f))
                        (actor.State.Somatic ??= new SomaticField()).Record(SomaticSite.Skin(patch.Segment),
                            SomaticChannel.Wetness, _sim.CoordinateMilliseconds, wetness, 0f, .20f, .9f, SomaticSource.ParkSkin);
                    if (depth <= 0f || !pivot.TryGetComponent<Rigidbody>(out var limb) || limb.isKinematic) continue;
                    var flow = ParkEnvironment.Flow(point.z, seconds);
                    var motion = limb.linearVelocity;
                    var acceleration = ParkEnvironment.WaterAcceleration(depth, flow,
                        new System.Numerics.Vector3(motion.x, motion.y, motion.z));
                    limb.AddForce(new Vector3(acceleration.X, acceleration.Y, acceleration.Z), ForceMode.Acceleration);
                }
            }
        }
    }
}
