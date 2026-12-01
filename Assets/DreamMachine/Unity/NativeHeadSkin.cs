using System;
using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    // An original research mesh. Its two bones follow the registered thorax and head frames.
    public sealed class NativeHeadSkin : IDisposable
    {
        static readonly (float Height, float Width, float Depth)[] Rings =
        {
            (-1.53f, .44f, .40f), (-1.18f, .40f, .38f), (-.83f, .53f, .60f),
            (-.59f, .76f, .76f), (-.20f, .94f, .89f), (.24f, 1f, .87f),
            (.61f, .82f, .76f), (.85f, .51f, .50f), (.99f, .018f, .018f)
        };
        const int Sides = 24;
        readonly Transform _root, _neck, _head;
        readonly Mesh _mesh;
        public SkinnedMeshRenderer Renderer { get; }

        public NativeHeadSkin(Transform parent, NativeActivePerception trial, Material material)
        {
            _root = new GameObject("Skinned physical head and neck").transform;
            _root.SetParent(parent, false);
            _neck = Bone("body.torso");
            _head = Bone("body.head");
            Update(trial);
            float radius = trial.Posture.HeadDiameter * .5f;
            _mesh = MakeMesh(radius, _root, _head);
            _mesh.bindposes = new[]
            {
                _neck.worldToLocalMatrix * _root.localToWorldMatrix,
                _head.worldToLocalMatrix * _root.localToWorldMatrix
            };
            Renderer = _root.gameObject.AddComponent<SkinnedMeshRenderer>();
            Renderer.bones = new[] { _neck, _head };
            Renderer.sharedMesh = _mesh;
            Renderer.sharedMaterial = material;
            Renderer.localBounds = new Bounds(_head.localPosition, Vector3.one * .8f);
        }

        Transform Bone(string name)
        {
            var bone = new GameObject(name).transform;
            bone.SetParent(_root, false);
            return bone;
        }

        public void Update(NativeActivePerception trial)
        {
            Bind(_neck, trial.ReadFrame(BodySegment.Torso).Value);
            Bind(_head, trial.ReadFrame(BodySegment.Head).Value);
        }

        static void Bind(Transform bone, AnatomicalFrame frame)
        {
            var p = frame.Position;
            var q = frame.Rotation;
            bone.SetLocalPositionAndRotation(new Vector3(p.X, p.Y, p.Z), new Quaternion(q.X, q.Y, q.Z, q.W));
        }

        static Mesh MakeMesh(float radius, Transform root, Transform head)
        {
            var vertices = new Vector3[Rings.Length * Sides];
            var weights = new BoneWeight[vertices.Length];
            var triangles = new int[(Rings.Length - 1) * Sides * 6];
            for (int ring = 0; ring < Rings.Length; ring++)
            for (int side = 0; side < Sides; side++)
            {
                int v = ring * Sides + side;
                float angle = 2f * Mathf.PI * side / Sides;
                var section = Rings[ring];
                vertices[v] = root.InverseTransformPoint(head.TransformPoint(radius *
                    new Vector3(Mathf.Cos(angle) * section.Width, section.Height, Mathf.Sin(angle) * section.Depth)));
                float headWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.4f, -.56f, section.Height));
                weights[v] = new BoneWeight { boneIndex0 = 1, weight0 = headWeight, boneIndex1 = 0, weight1 = 1f - headWeight };
                if (ring == Rings.Length - 1) continue;
                int next = ring * Sides + (side + 1) % Sides;
                int i = v * 6;
                triangles[i] = v; triangles[i + 1] = v + Sides; triangles[i + 2] = next;
                triangles[i + 3] = next; triangles[i + 4] = v + Sides; triangles[i + 5] = next + Sides;
            }
            var mesh = new Mesh { name = "Head-neck shared anatomical frames", vertices = vertices, triangles = triangles, boneWeights = weights };
            mesh.RecalculateNormals();
            return mesh;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root.gameObject);
            UnityEngine.Object.Destroy(_mesh);
        }
    }
}
