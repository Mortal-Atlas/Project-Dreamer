using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace DreamMachine.World
{
    public struct MassProperties
    {
        public float Volume;
        public float Mass;
        public Vector3 CenterOfMass;
        public Vector3 BoundsMin;
        public Vector3 BoundsMax;
    }

    public sealed class ManifoldMesh
    {
        public const float MinValidVolume = 1e-6f;

        public string FragmentId;
        public string ParentFragmentId;
        public string MaterialId;
        public float DensityKgPerM3;
        public int CutDepth;
        public Vector3[] Vertices;
        public int[] Triangles;

        public MassProperties ComputeMassProperties()
        {
            if (Vertices == null || Triangles == null || Triangles.Length < 12 || Triangles.Length % 3 != 0)
                return default;

            Vector3 min = Vertices[0], max = Vertices[0];
            for (int i = 1; i < Vertices.Length; i++)
            {
                min = Vector3.Min(min, Vertices[i]);
                max = Vector3.Max(max, Vertices[i]);
            }

            double signedVolume6 = 0.0;
            double comX = 0.0, comY = 0.0, comZ = 0.0;

            for (int i = 0; i < Triangles.Length; i += 3)
            {
                Vector3 v0 = Vertices[Triangles[i]];
                Vector3 v1 = Vertices[Triangles[i + 1]];
                Vector3 v2 = Vertices[Triangles[i + 2]];

                double v6 = Vector3.Dot(v0, Vector3.Cross(v1, v2));
                signedVolume6 += v6;
                comX += v6 * (v0.X + v1.X + v2.X);
                comY += v6 * (v0.Y + v1.Y + v2.Y);
                comZ += v6 * (v0.Z + v1.Z + v2.Z);
            }

            double volume = Math.Abs(signedVolume6) / 6.0;
            Vector3 com = Math.Abs(signedVolume6) > 1e-12
                ? new Vector3(
                    (float)(comX / (4.0 * signedVolume6)),
                    (float)(comY / (4.0 * signedVolume6)),
                    (float)(comZ / (4.0 * signedVolume6)))
                : (min + max) * 0.5f;

            return new MassProperties
            {
                Volume = (float)volume,
                Mass = (float)(volume * DensityKgPerM3),
                CenterOfMass = com,
                BoundsMin = min,
                BoundsMax = max
            };
        }

        public static ManifoldMesh CreateBox(string id, string materialId, float density, float sizeX, float sizeY, float sizeZ)
        {
            float hx = sizeX * 0.5f, hy = sizeY * 0.5f, hz = sizeZ * 0.5f;
            var v = new[]
            {
                new Vector3(-hx, -hy, -hz), // 0
                new Vector3( hx, -hy, -hz), // 1
                new Vector3( hx,  hy, -hz), // 2
                new Vector3(-hx,  hy, -hz), // 3
                new Vector3(-hx, -hy,  hz), // 4
                new Vector3( hx, -hy,  hz), // 5
                new Vector3( hx,  hy,  hz), // 6
                new Vector3(-hx,  hy,  hz)  // 7
            };
            // Outward counter-clockwise triangles (right-handed cross product points outward)
            var t = new[]
            {
                0, 2, 1,  0, 3, 2, // -Z
                4, 5, 6,  4, 6, 7, // +Z
                0, 4, 7,  0, 7, 3, // -X
                1, 2, 6,  1, 6, 5, // +X
                0, 1, 5,  0, 5, 4, // -Y
                3, 7, 6,  3, 6, 2  // +Y
            };
            return new ManifoldMesh
            {
                FragmentId = id,
                ParentFragmentId = "",
                MaterialId = materialId,
                DensityKgPerM3 = density,
                CutDepth = 0,
                Vertices = v,
                Triangles = t
            };
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(1);
            writer.Write(FragmentId ?? "");
            writer.Write(ParentFragmentId ?? "");
            writer.Write(MaterialId ?? "");
            writer.Write(DensityKgPerM3);
            writer.Write(CutDepth);
            writer.Write(Vertices.Length);
            for (int i = 0; i < Vertices.Length; i++)
            {
                writer.Write(Vertices[i].X);
                writer.Write(Vertices[i].Y);
                writer.Write(Vertices[i].Z);
            }
            writer.Write(Triangles.Length);
            for (int i = 0; i < Triangles.Length; i++) writer.Write(Triangles[i]);
        }

        public static ManifoldMesh Read(BinaryReader reader)
        {
            if (reader.ReadInt32() != 1) throw new InvalidDataException("Unknown ManifoldMesh version.");
            var mesh = new ManifoldMesh
            {
                FragmentId = reader.ReadString(),
                ParentFragmentId = reader.ReadString(),
                MaterialId = reader.ReadString(),
                DensityKgPerM3 = reader.ReadSingle(),
                CutDepth = reader.ReadInt32()
            };
            int vc = reader.ReadInt32();
            if (vc < 4 || vc > 200000) throw new InvalidDataException("Invalid mesh vertex count.");
            mesh.Vertices = new Vector3[vc];
            for (int i = 0; i < vc; i++)
                mesh.Vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int tc = reader.ReadInt32();
            if (tc < 12 || tc % 3 != 0 || tc > 600000) throw new InvalidDataException("Invalid mesh triangle count.");
            mesh.Triangles = new int[tc];
            for (int i = 0; i < tc; i++) mesh.Triangles[i] = reader.ReadInt32();
            return mesh;
        }
    }

    public struct SliceDiagnostics
    {
        public bool Succeeded;
        public string Reason;
        public float SourceVolume;
        public float PositiveVolume;
        public float NegativeVolume;
        public float VolumeConservationError;
        public float MassConservationError;
    }

    /// <summary>
    /// H15 Slice C: Deterministic closed-mesh planar slicer with hull capping,
    /// signed tetrahedral volume/mass/CoM recalculation, and parent-child lineage.
    /// </summary>
    public static class PlanarMeshSlicer
    {
        const float PlaneEps = 1e-6f;

        public static bool Slice(
            ManifoldMesh source,
            Vector3 planePoint,
            Vector3 planeNormal,
            out ManifoldMesh positive,
            out ManifoldMesh negative,
            out SliceDiagnostics diag)
        {
            positive = null;
            negative = null;
            diag = default;

            if (source == null || source.Vertices == null || source.Triangles == null || source.Triangles.Length < 12)
            {
                diag.Reason = "Invalid source mesh.";
                return false;
            }
            float nLen = planeNormal.Length();
            if (float.IsNaN(nLen) || float.IsInfinity(nLen) || nLen < 1e-6f)
            {
                diag.Reason = "Degenerate plane normal.";
                return false;
            }
            Vector3 n = planeNormal / nLen;
            MassProperties srcProps = source.ComputeMassProperties();
            diag.SourceVolume = srcProps.Volume;

            var posVerts = new List<Vector3>();
            var posTris = new List<int>();
            var negVerts = new List<Vector3>();
            var negTris = new List<int>();
            var cutEdgesPos = new List<(Vector3 a, Vector3 b)>();

            for (int i = 0; i < source.Triangles.Length; i += 3)
            {
                Vector3 v0 = source.Vertices[source.Triangles[i]];
                Vector3 v1 = source.Vertices[source.Triangles[i + 1]];
                Vector3 v2 = source.Vertices[source.Triangles[i + 2]];

                float d0 = Vector3.Dot(v0 - planePoint, n);
                float d1 = Vector3.Dot(v1 - planePoint, n);
                float d2 = Vector3.Dot(v2 - planePoint, n);

                bool p0 = d0 >= -PlaneEps;
                bool p1 = d1 >= -PlaneEps;
                bool p2 = d2 >= -PlaneEps;

                if (p0 && p1 && p2)
                {
                    AddTri(posVerts, posTris, v0, v1, v2);
                }
                else if (!p0 && !p1 && !p2)
                {
                    AddTri(negVerts, negTris, v0, v1, v2);
                }
                else
                {
                    ClipStraddlingTriangle(
                        v0, v1, v2, d0, d1, d2, p0, p1, p2,
                        posVerts, posTris, negVerts, negTris, cutEdgesPos);
                }
            }

            if (posTris.Count == 0 || negTris.Count == 0 || cutEdgesPos.Count < 3)
            {
                diag.Reason = "Plane does not properly bisect mesh.";
                return false;
            }

            // Cap exposed cross-section on both fragments with exact outward orientation
            Vector3 capCenter = Vector3.Zero;
            for (int i = 0; i < cutEdgesPos.Count; i++)
                capCenter += cutEdgesPos[i].a + cutEdgesPos[i].b;
            capCenter /= (cutEdgesPos.Count * 2f);

            for (int i = 0; i < cutEdgesPos.Count; i++)
            {
                var (a, b) = cutEdgesPos[i];
                // Positive fragment cap outward normal must point along -n
                Vector3 triN = Vector3.Cross(b - a, capCenter - a);
                if (Vector3.Dot(triN, -n) >= 0f)
                {
                    AddTri(posVerts, posTris, a, b, capCenter);
                    AddTri(negVerts, negTris, b, a, capCenter);
                }
                else
                {
                    AddTri(posVerts, posTris, b, a, capCenter);
                    AddTri(negVerts, negTris, a, b, capCenter);
                }
            }

            var posMesh = new ManifoldMesh
            {
                FragmentId = source.FragmentId + ":pos:" + (source.CutDepth + 1),
                ParentFragmentId = source.FragmentId,
                MaterialId = source.MaterialId,
                DensityKgPerM3 = source.DensityKgPerM3,
                CutDepth = source.CutDepth + 1,
                Vertices = posVerts.ToArray(),
                Triangles = posTris.ToArray()
            };
            var negMesh = new ManifoldMesh
            {
                FragmentId = source.FragmentId + ":neg:" + (source.CutDepth + 1),
                ParentFragmentId = source.FragmentId,
                MaterialId = source.MaterialId,
                DensityKgPerM3 = source.DensityKgPerM3,
                CutDepth = source.CutDepth + 1,
                Vertices = negVerts.ToArray(),
                Triangles = negTris.ToArray()
            };

            MassProperties pProps = posMesh.ComputeMassProperties();
            MassProperties nProps = negMesh.ComputeMassProperties();
            if (pProps.Volume < ManifoldMesh.MinValidVolume || nProps.Volume < ManifoldMesh.MinValidVolume)
            {
                diag.Reason = "Resulting fragment below minimum volume threshold.";
                return false;
            }

            positive = posMesh;
            negative = negMesh;
            diag.Succeeded = true;
            diag.Reason = "OK";
            diag.PositiveVolume = pProps.Volume;
            diag.NegativeVolume = nProps.Volume;
            diag.VolumeConservationError = Math.Abs((pProps.Volume + nProps.Volume) - srcProps.Volume);
            diag.MassConservationError = Math.Abs((pProps.Mass + nProps.Mass) - srcProps.Mass);
            return true;
        }

        static void ClipStraddlingTriangle(
            Vector3 v0, Vector3 v1, Vector3 v2,
            float d0, float d1, float d2,
            bool p0, bool p1, bool p2,
            List<Vector3> posV, List<int> posT,
            List<Vector3> negV, List<int> negT,
            List<(Vector3 a, Vector3 b)> cutEdges)
        {
            // Rotate vertices cyclically so the lone vertex is always 'solo' while preserving CCW winding (solo, b, c)
            int posCount = (p0 ? 1 : 0) + (p1 ? 1 : 0) + (p2 ? 1 : 0);
            bool soloIsPos = posCount == 1;

            Vector3 solo, b, c;
            float dSolo, db, dc;
            if ((p0 == soloIsPos))
            {
                solo = v0; b = v1; c = v2;
                dSolo = d0; db = d1; dc = d2;
            }
            else if ((p1 == soloIsPos))
            {
                solo = v1; b = v2; c = v0;
                dSolo = d1; db = d2; dc = d0;
            }
            else
            {
                solo = v2; b = v0; c = v1;
                dSolo = d2; db = d0; dc = d1;
            }

            Vector3 iAB = Intersect(solo, b, dSolo, db);
            Vector3 iAC = Intersect(solo, c, dSolo, dc);

            if (soloIsPos)
            {
                AddTri(posV, posT, solo, iAB, iAC);
                AddTri(negV, negT, iAB, b, c);
                AddTri(negV, negT, iAB, c, iAC);
                if (Vector3.DistanceSquared(iAB, iAC) > 1e-12f) cutEdges.Add((iAB, iAC));
            }
            else
            {
                AddTri(negV, negT, solo, iAB, iAC);
                AddTri(posV, posT, iAB, b, c);
                AddTri(posV, posT, iAB, c, iAC);
                if (Vector3.DistanceSquared(iAB, iAC) > 1e-12f) cutEdges.Add((iAC, iAB));
            }
        }

        static Vector3 Intersect(Vector3 a, Vector3 b, float da, float db)
        {
            float denom = da - db;
            float t = Math.Abs(denom) > 1e-12f ? da / denom : 0.5f;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return a + (b - a) * t;
        }

        static void AddTri(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }
    }

    public enum AssemblyJointKind : byte
    {
        Fixed = 0,
        Hinge = 1
    }

    public struct AssemblyJoint
    {
        public string JointId;
        public AssemblyJointKind Kind;
        public string BodyA;
        public string BodyB;
        public Vector3 AnchorA;
        public Vector3 AnchorB;
        public Vector3 HingeAxis;
        public float BreakForceNewtons;
        public float BreakTorqueNm;
        public bool Intact;
        public int BrokenAtTick;
        public string Provenance;
    }

    /// <summary>
    /// H15 Slice C: Serializable GMod-style arbitrary-anchor breakable assembly constraint graph
    /// with cut-aware anchor transfer/breakage so slicing an attached body never leaves dangling joints.
    /// </summary>
    public sealed class AssemblyConstraintGraph
    {
        public const float AnchorCutTolerance = 0.005f;
        readonly List<AssemblyJoint> _joints = new List<AssemblyJoint>();
        public IReadOnlyList<AssemblyJoint> Joints => _joints;

        public void AddJoint(AssemblyJoint joint)
        {
            if (string.IsNullOrEmpty(joint.JointId) || string.IsNullOrEmpty(joint.BodyA) || string.IsNullOrEmpty(joint.BodyB))
                throw new ArgumentException("Joint requires valid IDs.");
            _joints.Add(joint);
        }

        public bool ApplyLoad(string jointId, float forceNewtons, float torqueNm, int tick)
        {
            for (int i = 0; i < _joints.Count; i++)
            {
                if (_joints[i].JointId != jointId) continue;
                var j = _joints[i];
                if (!j.Intact) return false;
                if (forceNewtons > j.BreakForceNewtons || torqueNm > j.BreakTorqueNm)
                {
                    j.Intact = false;
                    j.BrokenAtTick = tick;
                    _joints[i] = j;
                    return false;
                }
                return true;
            }
            return false;
        }

        /// <summary>
        /// Reassigns intact anchors attached to a sliced body onto the surviving child fragment,
        /// or breaks the joint cleanly if the cut plane bisects the anchor.
        /// </summary>
        public void OnBodySliced(
            string originalBodyId,
            Vector3 planePoint,
            Vector3 planeNormal,
            string positiveChildId,
            string negativeChildId,
            int tick)
        {
            Vector3 n = Vector3.Normalize(planeNormal);
            for (int i = 0; i < _joints.Count; i++)
            {
                var j = _joints[i];
                if (!j.Intact) continue;
                bool touched = false;

                if (j.BodyA == originalBodyId)
                {
                    float d = Vector3.Dot(j.AnchorA - planePoint, n);
                    if (Math.Abs(d) < AnchorCutTolerance) { j.Intact = false; j.BrokenAtTick = tick; }
                    else j.BodyA = d > 0f ? positiveChildId : negativeChildId;
                    touched = true;
                }
                if (j.Intact && j.BodyB == originalBodyId)
                {
                    float d = Vector3.Dot(j.AnchorB - planePoint, n);
                    if (Math.Abs(d) < AnchorCutTolerance) { j.Intact = false; j.BrokenAtTick = tick; }
                    else j.BodyB = d > 0f ? positiveChildId : negativeChildId;
                    touched = true;
                }

                if (touched) _joints[i] = j;
            }
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(1);
            writer.Write(_joints.Count);
            for (int i = 0; i < _joints.Count; i++)
            {
                var j = _joints[i];
                writer.Write(j.JointId ?? "");
                writer.Write((byte)j.Kind);
                writer.Write(j.BodyA ?? "");
                writer.Write(j.BodyB ?? "");
                WriteVec(writer, j.AnchorA);
                WriteVec(writer, j.AnchorB);
                WriteVec(writer, j.HingeAxis);
                writer.Write(j.BreakForceNewtons);
                writer.Write(j.BreakTorqueNm);
                writer.Write(j.Intact);
                writer.Write(j.BrokenAtTick);
                writer.Write(j.Provenance ?? "");
            }
        }

        public static AssemblyConstraintGraph Read(BinaryReader reader)
        {
            if (reader.ReadInt32() != 1) throw new InvalidDataException("Unknown AssemblyConstraintGraph version.");
            int count = reader.ReadInt32();
            if (count < 0 || count > 100000) throw new InvalidDataException("Invalid joint count.");
            var graph = new AssemblyConstraintGraph();
            for (int i = 0; i < count; i++)
            {
                graph._joints.Add(new AssemblyJoint
                {
                    JointId = reader.ReadString(),
                    Kind = (AssemblyJointKind)reader.ReadByte(),
                    BodyA = reader.ReadString(),
                    BodyB = reader.ReadString(),
                    AnchorA = ReadVec(reader),
                    AnchorB = ReadVec(reader),
                    HingeAxis = ReadVec(reader),
                    BreakForceNewtons = reader.ReadSingle(),
                    BreakTorqueNm = reader.ReadSingle(),
                    Intact = reader.ReadBoolean(),
                    BrokenAtTick = reader.ReadInt32(),
                    Provenance = reader.ReadString()
                });
            }
            return graph;
        }

        static void WriteVec(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static Vector3 ReadVec(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
