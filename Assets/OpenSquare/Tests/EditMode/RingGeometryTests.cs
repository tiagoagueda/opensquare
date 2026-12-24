using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The circle a ring lies on, and roads carried on to a smaller one (issue #737). Plain .NET.</summary>
    public sealed class RingGeometryTests
    {
        static readonly float3 s_Centre = new float3(20_310f, 0f, -14_702f);

        static float3 On(float angle, float radius) => s_Centre + new float3(math.cos(angle), 0f, math.sin(angle)) * radius;

        static Bezier3 Straight(float3 a, float3 d) => new Bezier3(a, math.lerp(a, d, 1f / 3f), math.lerp(a, d, 2f / 3f), d);

        static float FromCentre(float3 p) => math.sqrt(Bezier3.DistanceSqXZ(p, s_Centre));

        [Test]
        public void ARingsCircleIsFoundFarFromTheMapsMiddle()
        {
            var points = new List<float3>();
            for (int i = 0; i < 9; i++) points.Add(On(i * 0.61f, 15.25f));
            Assert.That(RingGeometry.TryFit(points, out float3 centre, out float radius), Is.True);
            Assert.That(math.distance(centre.xz, s_Centre.xz), Is.LessThan(0.02f));
            Assert.That(radius, Is.EqualTo(15.25f).Within(0.02f));
        }

        [Test]
        public void WhatLiesOnNoCircleHasNone()
        {
            Assert.That(RingGeometry.TryFit(new[] { On(0f, 10f), On(1f, 10f) }, out _, out _), Is.False, "two points");
            Assert.That(RingGeometry.TryFit(new[] { new float3(0f), new float3(5f, 0f, 5f), new float3(9f, 0f, 9f) }, out _, out _), Is.False, "a line");
            var points = new List<float3>();
            for (int i = 0; i < 8; i++) points.Add(On(i * 0.7f, i == 3 ? 19f : 15f));
            Assert.That(RingGeometry.TryFit(points, out _, out _), Is.False, "a ring with a node moved");
        }

        [Test]
        public void ACurveCarriedOnRunsWhereItRan()
        {
            var curve = new Bezier3(new float3(0f), new float3(20f, 0f, 3f), new float3(42f, 0f, 8f), new float3(60f, 0f, 20f));
            Bezier3 longer = RingGeometry.Range(curve, 0f, 1.2f);
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                Assert.That(math.distance(longer.Position(t / 1.2f), curve.Position(t)), Is.LessThan(1e-3f));
            }

            Bezier3 part = RingGeometry.Range(curve, 0.25f, 0.75f), same = curve.Sub(0.25f, 0.75f);
            Assert.That(math.distance(part.B, same.B), Is.LessThan(1e-3f));
        }

        [Test]
        public void ARoadIsCarriedOnToJustInsideTheSmallerRing()
        {
            Bezier3 road = Straight(On(0.4f, 90f), On(0.4f, 21.25f));
            Assert.That(RingGeometry.TryCarryOn(road, s_Centre, 10.75f, out float t), Is.True);
            Assert.That(t, Is.GreaterThan(1f));
            Assert.That(FromCentre(RingGeometry.Range(road, 0f, t).D), Is.InRange(8.5f, 9.3f));
        }

        [Test]
        public void ARoadAlreadyInsideTheNewRingIsLeft()
        {
            Assert.That(RingGeometry.TryCarryOn(Straight(On(2f, 90f), On(2f, 10.75f)), s_Centre, 21.25f, out float t), Is.True);
            Assert.That(t, Is.EqualTo(1f));
        }

        [Test]
        public void ARoadThatWouldPassByIsBentIn()
        {
            // It meets the old ring nearly along its edge.
            float3 end = On(0f, 21.25f);
            Bezier3 road = Straight(end + new float3(20f, 0f, 70f), end);
            Assert.That(RingGeometry.TryCarryOn(road, s_Centre, 10.75f, out _), Is.False);
            Bezier3 bent = RingGeometry.BentIn(road, s_Centre, 10.75f);
            Assert.That(math.distance(bent.A, road.A), Is.LessThan(1e-3f));
            Assert.That(FromCentre(bent.D), Is.EqualTo(10.75f - RingGeometry.InsideMetres).Within(0.01f));
            float3 inwards = math.normalize(s_Centre - bent.D);
            Assert.That(math.dot(math.normalize(bent.D - bent.C).xz, inwards.xz), Is.EqualTo(0.8f).Within(0.01f), "no steeper a slant than an entry may have");
            Assert.That(RingGeometry.Stray(road, bent, s_Centre, 27.5f), Is.InRange(1f, RingGeometry.MaxStray));

            // Once over the new ring, so one arm comes of it.
            int crossings = 0;
            for (int i = 1; i <= 200; i++)
            {
                if (FromCentre(bent.Position((i - 1) / 200f)) >= 10.75f != FromCentre(bent.Position(i / 200f)) >= 10.75f) crossings++;
            }

            Assert.That(crossings, Is.EqualTo(1));
        }

        [Test]
        public void ALongWindingRoadBentInKeepsItsShape()
        {
            // An S of 300 m that meets the old ring at a slant of some 50 degrees.
            float3 end = On(0f, 21.25f);
            var road = new Bezier3(end + new float3(150f, 0f, 220f), end + new float3(10f, 0f, 190f), end + new float3(64f, 0f, 77f), end);
            Bezier3 bent = RingGeometry.BentIn(road, s_Centre, 10.75f);
            Assert.That(RingGeometry.Stray(road, bent, s_Centre, 27.5f), Is.LessThan(RingGeometry.MaxStray));
            Assert.That(RingGeometry.Stray(road, road, s_Centre, 27.5f), Is.LessThan(0.5f));
        }
    }
}
