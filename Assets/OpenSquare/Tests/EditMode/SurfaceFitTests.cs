using System;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A road on the ground has its curve near the ground, and its lanes know they lie on it (#1329).</summary>
    public class SurfaceFitTests
    {
        static float3[] Profile(Bezier3 c, Func<float, float> ground)
        {
            int n = (int)math.ceil(c.Length() / 4f) + 1;
            var p = new float3[n];
            for (int k = 0; k < n; k++)
            {
                p[k] = c.Position(k / (float)(n - 1));
                p[k].y = ground(p[k].x);
            }

            return p;
        }

        static float WorstGap(Bezier3 c, float3[] p)
        {
            float worst = 0f;
            for (int k = 0; k < p.Length; k++) worst = math.max(worst, math.abs(c.Position(k / (float)(p.Length - 1)).y - p[k].y));
            return worst;
        }

        static float Steepest(Bezier3 c)
        {
            float worst = 0f;
            for (int i = 0; i < 200; i++)
            {
                float3 a = c.Position(i / 200f), b = c.Position((i + 1) / 200f);
                worst = math.max(worst, math.abs(b.y - a.y) / math.distance(a.xz, b.xz));
            }

            return worst;
        }

        [Test]
        public void ACurveOverAHillComesNearItsTop()
        {
            // 460 m over a rounded hill, 16 m high: the control points at the ground's heights left the curve far below it.
            Bezier3 road = Bezier3.Line(float3.zero, new float3(460f, 0f, 0f));
            float3[] hill = Profile(road, x => 8f * (1f - math.cos(x / 460f * 2f * math.PI)));
            Bezier3 old = road;
            old.B.y = hill[hill.Length / 3].y;
            old.C.y = hill[hill.Length * 2 / 3].y;
            Bezier3 fitted = SurfaceFit.Heights(road, hill);
            Assert.That(WorstGap(old, hill), Is.GreaterThan(5f));
            Assert.That(WorstGap(fitted, hill), Is.LessThan(0.75f * WorstGap(old, hill)));
            Assert.That(Steepest(fitted), Is.LessThanOrEqualTo(0.1101f), "no steeper than the hill");
            Assert.That(math.distance(fitted.A, road.A) + math.distance(fitted.D, road.D), Is.EqualTo(0f));
        }

        [Test]
        public void ACubicsOwnHeightsComeBack()
        {
            var road = new Bezier3(new float3(0f, 10f, 0f), new float3(60f, 14f, 0f), new float3(120f, 9f, 40f), new float3(180f, 12f, 60f));
            var profile = new float3[41];
            for (int k = 0; k < profile.Length; k++) profile[k] = road.Position(k / 40f);
            Bezier3 flat = road;
            flat.B.y = flat.C.y = 0f;
            Bezier3 fitted = SurfaceFit.Heights(flat, profile);
            // Nearly: the steps of the profile are a little less steep than the cubic itself is at its ends, and it keeps to them.
            Assert.That(fitted.B.y, Is.EqualTo(14f).Within(0.3f));
            Assert.That(fitted.C.y, Is.EqualTo(9f).Within(0.3f));
            Assert.That(fitted.B.xz.x, Is.EqualTo(60f));
        }

        [Test]
        public void AnEvenSlopeAndAShortRoadStayStraight()
        {
            Bezier3 road = Bezier3.Line(new float3(0f, 5f, 0f), new float3(200f, 15f, 0f));
            Bezier3 fitted = SurfaceFit.Heights(road, Profile(road, x => 5f + x * 0.05f));
            Assert.That(fitted.B.y, Is.EqualTo(road.B.y).Within(1e-3f));
            Assert.That(fitted.C.y, Is.EqualTo(road.C.y).Within(1e-3f));
            fitted = SurfaceFit.Heights(road, new[] { road.A, road.D });
            Assert.That(fitted.B.y, Is.EqualTo(road.B.y).Within(1e-3f));
            Assert.That(float.IsNaN(SurfaceFit.Heights(road, null).B.y), Is.False);
        }

        [Test]
        public void BumpsDoNotMakeItSteep()
        {
            Bezier3 road = Bezier3.Line(float3.zero, new float3(120f, 0f, 0f));
            float3[] bumpy = Profile(road, x => 3f * math.sin(x / 120f * 2f * math.PI) + 0.2f * math.sin(x));
            bumpy[0].y = bumpy[bumpy.Length - 1].y = 0f;
            float steepest = 0f;
            for (int k = 1; k < bumpy.Length; k++) steepest = math.max(steepest, math.abs(bumpy[k].y - bumpy[k - 1].y) / math.distance(bumpy[k].xz, bumpy[k - 1].xz));
            Assert.That(Steepest(SurfaceFit.Heights(road, bumpy)), Is.LessThanOrEqualTo(steepest * 1.01f));
        }

        [Test]
        public void ATurnIsOnTheGroundWhenBothItsLanesAre()
        {
            var b = new TrafficNetworkBuilder();
            int w = b.AddIntersection(new float3(-100f, 0f, 0f)), m = b.AddIntersection(float3.zero), e = b.AddIntersection(new float3(100f, 0f, 0f)), n = b.AddIntersection(new float3(0f, 0f, 100f));
            int into = b.AddLane(LaneKind.Driving, w, m, new Polyline(new float3(-100f, 0f, 0f), new float3(-5f, 0f, 0f)), 10f);
            int ground = b.AddLane(LaneKind.Driving, m, e, new Polyline(new float3(5f, 0f, 0f), new float3(100f, 0f, 0f)), 10f);
            int deck = b.AddLane(LaneKind.Driving, m, n, new Polyline(new float3(0f, 0f, 5f), new float3(0f, 8f, 100f)), 10f);
            int along = b.AddTurn(into, ground, new Polyline(new float3(-5f, 0f, 0f), new float3(5f, 0f, 0f)), TurnKind.Straight);
            int up = b.AddTurn(into, deck, new Polyline(new float3(-5f, 0f, 0f), new float3(0f, 0f, 5f)), TurnKind.Left);
            b.SetOnSurface(into);
            b.SetOnSurface(ground);
            TrafficNetwork network = b.Build();
            Assert.That(network.OnSurface(into), Is.True);
            Assert.That(network.OnSurface(deck), Is.False);
            Assert.That(network.OnSurface(network.TurnTraversable(along)), Is.True);
            Assert.That(network.OnSurface(network.TurnTraversable(up)), Is.False);
            Assert.That(network.OnSurface(-1) || network.OnSurface(10000), Is.False);
        }
    }
}
