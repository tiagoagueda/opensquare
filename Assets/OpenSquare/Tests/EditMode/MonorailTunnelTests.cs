using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Monorails in tunnels (#1679): straight on through a hill, or a dive under what lies between two stations.</summary>
    public class MonorailTunnelTests
    {
        static readonly MonorailType[] Types = { MonorailCatalog.Type(MonorailCatalog.Straddle), MonorailCatalog.Type(MonorailCatalog.Suspended) };

        static float Flat(float x, float z) => 0f;

        // A ridge 70 m high across the middle of a line along +Z from 0 to 2000.
        static float Ridge(float x, float z) => 70f * (float)Math.Exp(-Math.Pow((z - 1000f) / 200f, 2));

        static MonorailWaypoint S(float z) => new MonorailWaypoint(0f, z, true);

        static MonorailLayout Plan(MonorailType type, Func<float, float, float> ground, float[] depths, params MonorailWaypoint[] points) =>
            MonorailLayout.Plan(type, points, ground, depths);

        static LineTunnelPlan Tunnels(MonorailType type, MonorailLayout layout, Func<float, float, float> ground) =>
            LineTunnelPlanner.Plan(MonorailTunnels.Route(layout.Supports, 5f), TunnelUse.Monorail, type.TopSpeedMs * 3.6f, MonorailTunnels.TunnelFrom(type),
                MonorailTunnels.Bore(type), null, null, new StandInGround(), ground, (x, z) => float.NaN);

        static void NoSpanTooSteep(MonorailType type, MonorailLayout layout)
        {
            for (int i = 1; i < layout.Supports.Count; i++)
            {
                MonorailSupport a = layout.Supports[i - 1], b = layout.Supports[i];
                float run = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                if (run > 0.1f) Assert.That(Math.Abs(b.Y - a.Y) / run, Is.LessThanOrEqualTo(type.MaxGradient + 1e-3f), type.Id + " at " + b.Z);
            }
        }

        [Test]
        public void ThroughAHillTheBeamKeepsLevelAndBothEndsOpen()
        {
            foreach (MonorailType type in Types)
            {
                MonorailLayout layout = Plan(type, Ridge, new[] { 0f }, S(0f), S(2000f));
                Assert.That(layout.Ok, Is.True, type.Id + ": " + layout.Problem);
                NoSpanTooSteep(type, layout);
                foreach (MonorailSupport p in layout.Supports) Assert.That(p.Y, Is.LessThan(type.BeamHeightM + 5f), type.Id);
                LineTunnelPlan plan = Tunnels(type, layout, Ridge);
                Assert.That(plan.Problem, Is.Null);
                Assert.That(plan.Pieces.Count, Is.EqualTo(1));
                Assert.That(plan.Entrances, Is.EqualTo(2));
                Assert.That(plan.Length, Is.InRange(300f, 900f));
                Assert.That(plan.CostCents, Is.GreaterThan(0));
                Assert.That(plan.Days, Is.GreaterThan(0));
                foreach (MonorailSupport p in layout.Supports)
                {
                    if (plan.Holds(p.Z)) Assert.That(p.Pier, Is.False, "no pier stands in the tunnel");
                }

                long open = layout.BuildCents(type, 1);
                layout.Tunnels = plan;
                Assert.That(layout.BuildCents(type, 1), Is.EqualTo(open + plan.CostCents));
            }
        }

        [Test]
        public void ItDivesUnderFlatGroundAndComesUpAtTheNextStation()
        {
            foreach (MonorailType type in Types)
            {
                MonorailLayout layout = Plan(type, Flat, new[] { 18f, float.NaN }, S(0f), S(2000f), S(3000f));
                Assert.That(layout.Ok, Is.True, type.Id + ": " + layout.Problem);
                NoSpanTooSteep(type, layout);
                float lowest = float.MaxValue;
                foreach (MonorailSupport p in layout.Supports)
                {
                    lowest = Math.Min(lowest, p.Y);
                    if (p.Station || p.Z >= 2000f) Assert.That(p.Y, Is.EqualTo(type.BeamHeightM).Within(1f), type.Id + " at " + p.Z);
                }

                Assert.That(lowest, Is.EqualTo(-18f).Within(1f), type.Id);
                LineTunnelPlan plan = Tunnels(type, layout, Flat);
                Assert.That(plan.Pieces.Count, Is.EqualTo(1));
                Assert.That(plan.Entrances, Is.EqualTo(2));
            }
        }

        [Test]
        public void StationsTooCloseForTheWayDownAreRefused()
        {
            MonorailLayout layout = Plan(Types[0], Flat, new[] { 20f }, S(0f), S(400f));
            Assert.That(layout.Ok, Is.False);
            Assert.That(layout.ProblemSection, Is.EqualTo(0));
        }

        [Test]
        public void WithNothingToGoThroughTheLineIsAsWithoutTunnels()
        {
            foreach (MonorailType type in Types)
            {
                MonorailLayout with = Plan(type, Flat, new[] { 0f }, S(0f), S(1000f));
                MonorailLayout without = MonorailLayout.Plan(type, new List<MonorailWaypoint> { S(0f), S(1000f) }, Flat);
                Assert.That(with.Supports.Count, Is.EqualTo(without.Supports.Count));
                for (int i = 0; i < with.Supports.Count; i++) Assert.That(with.Supports[i], Is.EqualTo(without.Supports[i]));
            }
        }
    }
}
