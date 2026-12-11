using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamMachine.Social
{
    public enum PedestrianSurface : byte
    {
        Ground, Road, Sidewalk, Crossing, Plaza, Path, Park, Interior, Water
    }

    /// <summary>Plans known-world travel. The route is a motor reference, never a position update.</summary>
    public static class PedestrianRouting
    {
        public const float CellSize = .5f;
        const int SearchLimit = 16000;
        static readonly (int X, int Y)[] Directions =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)
        };

        public static bool TryPlan(Vector2 from, Vector2 to, Func<Vector2, PedestrianSurface> surface,
            Func<Vector2, bool> blocked, List<Vector2> path)
        {
            path.Clear();
            if (surface(to) == PedestrianSurface.Water || blocked(to)) return false;
            var start = Cell(from);
            var goal = Cell(to);
            var previous = new Dictionary<(int X, int Y), (int X, int Y)>();
            var costs = new Dictionary<(int X, int Y), float> { [start] = 0f };
            var frontier = new SortedSet<(float Score, float Cost, int X, int Y)>();
            frontier.Add((Vector2.Distance(Point(start), to), 0f, start.X, start.Y));
            for (int explored = 0; frontier.Count > 0 && explored < SearchLimit; explored++)
            {
                var entry = frontier.Min;
                frontier.Remove(entry);
                var current = (entry.X, entry.Y);
                if (entry.Cost != costs[current]) continue;
                if (current == goal)
                {
                    path.Add(to);
                    for (var cell = current; cell != start; cell = previous[cell])
                        if (Vector2.DistanceSquared(Point(cell), to) > .0064f) path.Add(Point(cell));
                    path.Reverse();
                    return true;
                }
                foreach (var direction in Directions)
                {
                    var next = (current.X + direction.X, current.Y + direction.Y);
                    Vector2 point = Point(next);
                    if (Math.Abs(point.X - from.X) > 105f || Math.Abs(point.Y - from.Y) > 105f) continue;
                    PedestrianSurface kind = surface(point);
                    if (kind == PedestrianSurface.Water || blocked(point)) continue;
                    bool diagonal = direction.X != 0 && direction.Y != 0;
                    if (diagonal && (Unavailable((next.Item1, current.Y)) || Unavailable((current.X, next.Item2))))
                        continue;
                    float cost = entry.Cost + (diagonal ? CellSize * 1.414214f : CellSize) * Cost(kind);
                    if (costs.TryGetValue(next, out float old) && old <= cost) continue;
                    costs[next] = cost;
                    previous[next] = current;
                    frontier.Add((cost + Vector2.Distance(point, to), cost, next.Item1, next.Item2));
                }
            }
            return false;

            bool Unavailable((int, int) cell) => surface(Point(cell)) == PedestrianSurface.Water || blocked(Point(cell));
        }

        static (int X, int Y) Cell(Vector2 point) =>
            ((int)Math.Round(point.X / CellSize), (int)Math.Round(point.Y / CellSize));

        static Vector2 Point((int X, int Y) cell) => new Vector2(cell.X * CellSize, cell.Y * CellSize);

        public static void KeepRouteCorners(List<Vector2> path)
        {
            if (path.Count < 3) return;
            int kept = 1;
            for (int i = 1; i < path.Count - 1; i++)
            {
                Vector2 incoming = path[i] - path[kept - 1];
                Vector2 outgoing = path[i + 1] - path[i];
                float cross = incoming.X * outgoing.Y - incoming.Y * outgoing.X;
                if (Math.Abs(cross) > .0001f || Vector2.Dot(incoming, outgoing) <= 0f)
                    path[kept++] = path[i];
            }
            path[kept++] = path[path.Count - 1];
            path.RemoveRange(kept, path.Count - kept);
        }

        static float Cost(PedestrianSurface surface) => surface switch
        {
            PedestrianSurface.Road => 18f,
            PedestrianSurface.Ground => 3.5f,
            PedestrianSurface.Park => 1.6f,
            _ => 1f
        };
    }
}
