using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class PedestrianRoutingTests
    {
        [Test]
        public void PrefersMarkedCrossingAndRoutesAroundAnObstructedApproach()
        {
            var path = new List<Vector2>();
            bool Blocked(Vector2 p) => p.X >= 3f && p.X <= 4f && p.Y >= 0f && p.Y <= .5f;
            PedestrianSurface Surface(Vector2 p)
            {
                if (p.X < -2f || p.X > 10f || p.Y < -3f || p.Y > 9f) return PedestrianSurface.Water;
                if (p.Y > 1f && p.Y < 5f)
                    return p.X >= 5.5f && p.X <= 6.5f ? PedestrianSurface.Crossing : PedestrianSurface.Road;
                return p.Y >= 6f ? PedestrianSurface.Sidewalk : PedestrianSurface.Path;
            }

            Assert.That(PedestrianRouting.TryPlan(Vector2.Zero, new Vector2(0f, 7f), Surface, Blocked, path), Is.True);
            Assert.That(path.Exists(p => Surface(p) == PedestrianSurface.Crossing), Is.True);
            Assert.That(path.Exists(p => Surface(p) == PedestrianSurface.Road || Blocked(p)), Is.False);
            Assert.That(path[path.Count - 1], Is.EqualTo(new Vector2(0f, 7f)));
            Assert.That(PedestrianRouting.TryPlan(Vector2.Zero, new Vector2(0f, 11f), Surface, Blocked, path), Is.False);
            Assert.That(path, Is.Empty);
        }

        [Test]
        public void KeepsEndpointsAndTurnsWhenCompactingStraightLegs()
        {
            var start = new Vector2(1f, -8f);
            var corner = new Vector2(1f, -10f);
            var last = new Vector2(4f, -10f);
            var path = new List<Vector2>
            {
                start, new Vector2(1f, -8.5f), new Vector2(1f, -9f), corner,
                new Vector2(2f, -10f), new Vector2(3f, -10f), last
            };
            PedestrianRouting.KeepRouteCorners(path);
            Assert.That(path, Is.EqualTo(new[] { start, corner, last }));
        }

        [Test]
        public void PaceRespondsToLoadFatigueAndSurface()
        {
            float OpenPace(bool carrying, float energy, float surfaceLimit = 2f) =>
                MentorPace.SpeedLimit(true, carrying, energy, 0f, 8f, surfaceLimit, 2f);
            Assert.That(OpenPace(false, 1f), Is.GreaterThan(OpenPace(true, 1f)));
            Assert.That(OpenPace(false, 1f), Is.GreaterThan(OpenPace(false, .45f)));
            Assert.That(OpenPace(false, 1f, .65f), Is.EqualTo(.65f));
            Assert.That(MentorPace.SpeedLimit(true, false, 1f, 0f, 8f, 2f, .35f), Is.EqualTo(.35f));
        }
    }
}
