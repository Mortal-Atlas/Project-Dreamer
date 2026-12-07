using System.Collections.Generic;
using System.IO;
using System.Text;
using DreamMachine.Util;
using UnityEngine;
using UnityEngine.Rendering;

namespace DreamMachine.UnityBridge
{
    /// <summary>Reads a glTF binary and draws it with one shared toon material. Textures are not used.</summary>
    public static class GlbToon
    {
        struct Part
        {
            public Vector3[] Vertices;
            public int[] Indices;
            public Matrix4x4 Transform;
        }

        public static Transform Place(Transform parent, string path, Material material, Vector3 position, float yawDegrees, float scale)
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            root.transform.SetParent(parent, false);
            root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            root.transform.localScale = Vector3.one * scale;
            if (!File.Exists(path)) return root.transform;
            Part[] parts = Read(File.ReadAllBytes(path));
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int p = 0; p < parts.Length; p++)
            {
                int start = verts.Count;
                Vector3[] source = parts[p].Vertices;
                for (int i = 0; i < source.Length; i++)
                    verts.Add(parts[p].Transform.MultiplyPoint3x4(source[i]));
                int[] indices = parts[p].Indices;
                for (int i = 0; i < indices.Length; i++)
                    tris.Add(start + indices[i]);
            }
            if (verts.Count == 0) return root.transform;
            var mesh = new Mesh { name = root.name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var child = new GameObject("mesh");
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return root.transform;
        }

        static Part[] Read(byte[] data)
        {
            if (data.Length < 20 || data[0] != 'g' || data[1] != 'l' || data[2] != 'T' || data[3] != 'F')
                return new Part[0];
            int jsonLength = System.BitConverter.ToInt32(data, 12);
            string json = Encoding.UTF8.GetString(data, 20, jsonLength).TrimEnd('\0', ' ');
            int binStart = 20 + jsonLength;
            int binLength = System.BitConverter.ToInt32(data, binStart);
            int binAt = binStart + 8;
            var root = MiniJson.AsObject(MiniJson.Parse(json));
            var accessors = MiniJson.AsArray(root["accessors"]);
            var views = MiniJson.AsArray(root["bufferViews"]);
            var meshes = MiniJson.AsArray(root["meshes"]);
            var nodes = MiniJson.AsArray(root["nodes"]);
            var scenes = MiniJson.AsArray(root["scenes"]);
            int scene = root.ContainsKey("scene") ? MiniJson.AsInt(root["scene"]) : 0;
            var sceneNodes = MiniJson.AsArray(MiniJson.AsObject(scenes[scene])["nodes"]);
            var parts = new List<Part>();
            var seen = new bool[nodes.Count];
            for (int i = 0; i < sceneNodes.Count; i++)
                Walk(MiniJson.AsInt(sceneNodes[i]), Matrix4x4.identity, nodes, meshes, accessors, views, data, binAt, binLength, seen, parts);
            return parts.ToArray();
        }

        static void Walk(int index, Matrix4x4 parent, List<object> nodes, List<object> meshes, List<object> accessors,
            List<object> views, byte[] data, int binAt, int binLength, bool[] seen, List<Part> parts)
        {
            if ((uint)index >= (uint)nodes.Count || seen[index]) return;
            seen[index] = true;
            var node = MiniJson.AsObject(nodes[index]);
            Matrix4x4 local = NodeMatrix(node);
            Matrix4x4 here = parent * local;
            if (node.ContainsKey("mesh"))
            {
                var mesh = MiniJson.AsObject(meshes[MiniJson.AsInt(node["mesh"])]);
                var prims = MiniJson.AsArray(mesh["primitives"]);
                for (int p = 0; p < prims.Count; p++)
                {
                    var prim = MiniJson.AsObject(prims[p]);
                    if (prim.ContainsKey("mode") && MiniJson.AsInt(prim["mode"]) != 4) continue;
                    var attrs = MiniJson.AsObject(prim["attributes"]);
                    if (!attrs.ContainsKey("POSITION")) continue;
                    Vector3[] verts = ReadVec3(MiniJson.AsInt(attrs["POSITION"]), accessors, views, data, binAt, binLength);
                    int[] indices = prim.ContainsKey("indices")
                        ? ReadIndices(MiniJson.AsInt(prim["indices"]), accessors, views, data, binAt, binLength)
                        : Sequence(verts.Length);
                    if (verts.Length == 0 || indices.Length == 0) continue;
                    parts.Add(new Part { Vertices = verts, Indices = indices, Transform = here });
                }
            }
            if (!node.ContainsKey("children")) return;
            var children = MiniJson.AsArray(node["children"]);
            for (int i = 0; i < children.Count; i++)
                Walk(MiniJson.AsInt(children[i]), here, nodes, meshes, accessors, views, data, binAt, binLength, seen, parts);
        }

        static Matrix4x4 NodeMatrix(Dictionary<string, object> node)
        {
            if (node.ContainsKey("matrix"))
            {
                var raw = MiniJson.AsArray(node["matrix"]);
                var m = new Matrix4x4();
                m.m00 = MiniJson.AsFloat(raw[0]); m.m10 = MiniJson.AsFloat(raw[1]); m.m20 = MiniJson.AsFloat(raw[2]); m.m30 = MiniJson.AsFloat(raw[3]);
                m.m01 = MiniJson.AsFloat(raw[4]); m.m11 = MiniJson.AsFloat(raw[5]); m.m21 = MiniJson.AsFloat(raw[6]); m.m31 = MiniJson.AsFloat(raw[7]);
                m.m02 = MiniJson.AsFloat(raw[8]); m.m12 = MiniJson.AsFloat(raw[9]); m.m22 = MiniJson.AsFloat(raw[10]); m.m32 = MiniJson.AsFloat(raw[11]);
                m.m03 = MiniJson.AsFloat(raw[12]); m.m13 = MiniJson.AsFloat(raw[13]); m.m23 = MiniJson.AsFloat(raw[14]); m.m33 = MiniJson.AsFloat(raw[15]);
                return m;
            }
            Vector3 t = node.ContainsKey("translation") ? Vec3(node, "translation") : Vector3.zero;
            Vector3 s = node.ContainsKey("scale") ? Vec3(node, "scale") : Vector3.one;
            Quaternion r = Quaternion.identity;
            if (node.ContainsKey("rotation"))
            {
                var raw = MiniJson.AsArray(node["rotation"]);
                r = new Quaternion(MiniJson.AsFloat(raw[0]), MiniJson.AsFloat(raw[1]), MiniJson.AsFloat(raw[2]), MiniJson.AsFloat(raw[3]));
            }
            return Matrix4x4.TRS(t, r, s);
        }

        static Vector3 Vec3(Dictionary<string, object> node, string key)
        {
            var raw = MiniJson.AsArray(node[key]);
            return new Vector3(MiniJson.AsFloat(raw[0]), MiniJson.AsFloat(raw[1]), MiniJson.AsFloat(raw[2]));
        }

        static int[] Sequence(int count)
        {
            var indices = new int[count];
            for (int i = 0; i < count; i++) indices[i] = i;
            return indices;
        }

        static Vector3[] ReadVec3(int accessor, List<object> accessors, List<object> views, byte[] data, int binAt, int binLength)
        {
            if (!TrySpan(accessor, accessors, views, 3, out int at, out int count, out int stride, out int component, out bool normalized))
                return new Vector3[0];
            var verts = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int o = binAt + at + i * stride;
                if (o < binAt || o + ComponentBytes(component) * 3 > binAt + binLength) return new Vector3[0];
                verts[i] = new Vector3(ReadComponent(data, o, component, normalized),
                    ReadComponent(data, o + ComponentBytes(component), component, normalized),
                    ReadComponent(data, o + ComponentBytes(component) * 2, component, normalized));
            }
            return verts;
        }

        static int[] ReadIndices(int accessor, List<object> accessors, List<object> views, byte[] data, int binAt, int binLength)
        {
            if (!TrySpan(accessor, accessors, views, 1, out int at, out int count, out int stride, out int component, out _))
                return new int[0];
            var indices = new int[count];
            for (int i = 0; i < count; i++)
            {
                int o = binAt + at + i * stride;
                if (o < binAt || o + ComponentBytes(component) > binAt + binLength) return new int[0];
                indices[i] = (int)ReadComponent(data, o, component, false);
            }
            return indices;
        }

        static bool TrySpan(int accessor, List<object> accessors, List<object> views, int components, out int at, out int count, out int stride, out int component, out bool normalized)
        {
            at = count = stride = component = 0;
            normalized = false;
            if ((uint)accessor >= (uint)accessors.Count) return false;
            var acc = MiniJson.AsObject(accessors[accessor]);
            if (!acc.ContainsKey("bufferView")) return false;
            component = MiniJson.AsInt(acc["componentType"]);
            count = MiniJson.AsInt(acc["count"]);
            normalized = acc.ContainsKey("normalized") && MiniJson.AsBool(acc["normalized"]);
            int accOffset = acc.ContainsKey("byteOffset") ? MiniJson.AsInt(acc["byteOffset"]) : 0;
            var view = MiniJson.AsObject(views[MiniJson.AsInt(acc["bufferView"])]);
            int viewOffset = view.ContainsKey("byteOffset") ? MiniJson.AsInt(view["byteOffset"]) : 0;
            int packed = ComponentBytes(component) * components;
            stride = view.ContainsKey("byteStride") ? MiniJson.AsInt(view["byteStride"]) : 0;
            if (stride < packed) stride = packed;
            at = viewOffset + accOffset;
            return count > 0 && packed > 0;
        }

        static int ComponentBytes(int componentType)
        {
            if (componentType == 5120 || componentType == 5121) return 1;
            if (componentType == 5122 || componentType == 5123) return 2;
            return 4;
        }

        static float ReadComponent(byte[] data, int offset, int componentType, bool normalized)
        {
            if (componentType == 5126) return System.BitConverter.ToSingle(data, offset);
            if (componentType == 5122)
            {
                short value = System.BitConverter.ToInt16(data, offset);
                return normalized ? value / 32767f : value;
            }
            if (componentType == 5123) return System.BitConverter.ToUInt16(data, offset);
            if (componentType == 5125) return System.BitConverter.ToUInt32(data, offset);
            if (componentType == 5121) return data[offset];
            return (sbyte)data[offset];
        }
    }
}
