using System.Collections.Generic;
using DreamMachine.Social;
using UnityEngine;
using Point = System.Numerics.Vector2;

namespace DreamMachine.UnityBridge
{
    internal sealed class TownPedestrianWorld
    {
        internal const float AdultRadius = .25f;
        internal const float CarryRadius = .34f;
        const float Skin = .025f;
        readonly List<(Rect Bounds, PedestrianSurface Kind, float Top)> _surfaces = new();
        readonly HashSet<Collider> _surfaceColliders = new();
        readonly HashSet<Collider> _obstacles = new();
        readonly HashSet<Collider> _residents = new();
        readonly Collider[] _overlaps = new Collider[48];
        readonly RaycastHit[] _casts = new RaycastHit[48];

        internal void Surface(Transform tile, PedestrianSurface kind)
        {
            var collider = tile.GetComponent<Collider>();
            Bounds bounds = tile.GetComponent<Renderer>().bounds;
            _surfaces.Add((Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z), kind, bounds.max.y));
            // Crosswalk paint and water markings are presentation surfaces.
            if (kind != PedestrianSurface.Crossing && kind != PedestrianSurface.Water)
            {
                collider.enabled = true;
                _surfaceColliders.Add(collider);
            }
        }

        internal bool IsSurfaceCollider(Collider collider) => _surfaceColliders.Contains(collider);
        internal void Crossing(Rect bounds) => _surfaces.Add((bounds, PedestrianSurface.Crossing, 0f));

        internal void Obstacle(Collider collider, bool resident = false)
        {
            (resident ? _residents : _obstacles).Add(collider);
        }

        internal PedestrianSurface SurfaceAt(Point point)
        {
            var p = new Vector2(point.X, point.Y);
            if (p.x < -85f || p.x > 85f || p.y < -76.5f || p.y > -2.65f)
                return PedestrianSurface.Water;
            var best = PedestrianSurface.Ground;
            foreach (var surface in _surfaces)
            {
                if (!surface.Bounds.Contains(p, true)) continue;
                if (surface.Kind == PedestrianSurface.Water || surface.Kind == PedestrianSurface.Crossing)
                    return surface.Kind;
                if (Priority(surface.Kind) > Priority(best)) best = surface.Kind;
            }
            return best;
        }

        static int Priority(PedestrianSurface kind) => kind switch
        {
            PedestrianSurface.Interior => 5,
            PedestrianSurface.Sidewalk or PedestrianSurface.Path => 4,
            PedestrianSurface.Road => 3,
            PedestrianSurface.Plaza or PedestrianSurface.Park => 2,
            _ => 0
        };

        internal float GroundHeight(float x, float z, float fallback)
        {
            if (z > -2.6f) return fallback;
            var p = new Vector2(x, z);
            foreach (var surface in _surfaces)
                if (surface.Kind != PedestrianSurface.Water && surface.Kind != PedestrianSurface.Crossing &&
                    surface.Bounds.Contains(p, true))
                    fallback = Mathf.Max(fallback, surface.Top);
            return fallback;
        }

        internal float SpeedLimit(Vector3 position) => SurfaceAt(Flat(position)) switch
        {
            PedestrianSurface.Crossing => .98f,
            PedestrianSurface.Ground or PedestrianSurface.Park => .85f,
            _ => 1.75f
        };

        internal bool TryPlan(Vector3 start, Vector3 goal, float radius, bool includeResidents, List<Point> path)
        {
            Physics.SyncTransforms();
            var occupancy = new Dictionary<Point, bool>();
            return PedestrianRouting.TryPlan(Flat(start), Flat(goal), SurfaceAt, Blocked, path);

            bool Blocked(Point cell)
            {
                if (occupancy.TryGetValue(cell, out bool blocked)) return blocked;
                var p = new Vector3(cell.X, GroundHeight(cell.X, cell.Y, 0f), cell.Y);
                // Extra space protects diagonal segments between grid samples.
                Capsule(p, radius + .13f, out Vector3 low, out Vector3 high);
                int count = Physics.OverlapCapsuleNonAlloc(low, high, radius + .13f, _overlaps,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                blocked = count == _overlaps.Length;
                for (int i = 0; i < count && !blocked; i++)
                    blocked = IsObstacle(_overlaps[i], includeResidents);
                occupancy.Add(cell, blocked);
                return blocked;
            }
        }

        internal float FreeDistance(Vector3 position, Vector3 direction, float distance, float radius)
        {
            Capsule(position, radius, out Vector3 low, out Vector3 high);
            int count = Physics.CapsuleCastNonAlloc(low, high, radius, direction, _casts, distance + Skin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == _casts.Length) return 0f;
            float free = distance;
            for (int i = 0; i < count; i++)
                if (IsObstacle(_casts[i].collider, true))
                    free = Mathf.Min(free, Mathf.Max(0f, _casts[i].distance - Skin));
            if (SurfaceAt(Flat(position + direction * free)) == PedestrianSurface.Water) return 0f;
            return free;
        }

        bool IsObstacle(Collider collider, bool includeResidents) =>
            _obstacles.Contains(collider) || (includeResidents && _residents.Contains(collider));

        static void Capsule(Vector3 position, float radius, out Vector3 low, out Vector3 high)
        {
            low = position + Vector3.up * (radius + .09f);
            high = position + Vector3.up * (1.68f - radius);
        }

        internal static Point Flat(Vector3 v) => new Point(v.x, v.z);
    }
}
