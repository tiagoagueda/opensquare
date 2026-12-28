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

        static LineTunnelPlan DeepTunnels(MonorailType type, MonorailLayout layout, Func<float, float, float> ground, out float before)
        {
            List<System.Numerics.Vector3> route = MonorailTunnels.TunnelRoute(type, layout.Supports, 5f, ground, out before, out List<LineTunnelPlanner.Wide> halls);
            LineTunnelPlan plan = LineTunnelPlanner.Plan(route, TunnelUse.Monorail, type.TopSpeedMs * 3.6f, MonorailTunnels.TunnelFrom(type), MonorailTunnels.Bore(type), halls, null,
                new StandInGround(), ground, (x, z) => float.NaN);
            MonorailTunnels.Shift(plan, before);
            return plan;
        }

        [Test]
        public void AStationMayLieBelowGroundInAHallOfItsOwn()
        {
            foreach (MonorailType type in Types)
            {
                MonorailLayout layout = MonorailLayout.Plan(type, new List<MonorailWaypoint> { S(0f), S(1500f), S(3000f) }, Flat, null, new[] { float.NaN, 20f, float.NaN });
                Assert.That(layout.Ok, Is.True, type.Id + ": " + layout.Problem);
                NoSpanTooSteep(type, layout);
                foreach (MonorailSupport p in layout.Supports)
                {
                    if (p.Station) Assert.That(p.Y, Is.EqualTo(p.Z == 1500f ? -20f : type.BeamHeightM).Within(0.5f), type.Id + " at " + p.Z);
                }

                LineTunnelPlan plan = DeepTunnels(type, layout, Flat, out float before);
                Assert.That(before, Is.EqualTo(0f));
                Assert.That(plan.Problem, Is.Null);
                Assert.That(plan.Entrances, Is.EqualTo(2));
                LineTunnelPiece hall = plan.Pieces.Find(p => p.Wide);
                Assert.That(hall, Is.Not.Null, type.Id);
                Assert.That((hall.From + hall.To) * 0.5f, Is.EqualTo(1500f).Within(1f));
                Assert.That(hall.Length, Is.EqualTo(type.StationLength + 2f * MonorailTunnels.StationEnd).Within(0.5f));
                Assert.That(hall.Section.InnerWidth, Is.GreaterThanOrEqualTo(type.StationWidth));
                Assert.That(hall.Route.TrueForAll(v => Math.Abs(v.Y + 20f) < 0.5f), Is.True, "the platforms are level");
                Assert.That(MonorailTunnels.AccessCents(layout.Supports, Flat), Is.EqualTo(FunicularTunnels.AccessCents(20f, TunnelRules.Current)).Within(100_000_000L));
                Assert.That(MonorailTunnels.AccessCents(layout.Supports, Flat), Is.GreaterThan(0));
            }
        }

        [Test]
        public void AnEndStationBelowGroundHasItsWholeHallInTheTunnel()
        {
            MonorailType type = Types[0];
            MonorailLayout layout = MonorailLayout.Plan(type, new List<MonorailWaypoint> { S(0f), S(1500f) }, Flat, null, new[] { 0f });
            Assert.That(layout.Ok, Is.True, layout.Problem);
            float least = MonorailTunnels.StationFrom(type);
            foreach (MonorailSupport p in layout.Supports) Assert.That(p.Y, Is.EqualTo(-least).Within(0.5f), "0 is as shallow as it can be, and straight on between the two");
            LineTunnelPlan plan = DeepTunnels(type, layout, Flat, out float before);
            Assert.That(before, Is.EqualTo(type.StationLength * 0.5f + MonorailTunnels.StationEnd).Within(0.01f));
            Assert.That(plan.Entrances, Is.EqualTo(0));
            Assert.That(plan.Pieces.FindAll(p => p.Wide).Count, Is.EqualTo(2));
            Assert.That(plan.Pieces[0].From, Is.EqualTo(-before).Within(0.01f));
            Assert.That(plan.Holds(0f) && plan.Holds(1500f), Is.True);
        }

        [Test]
        public void AHillTheSlopePickedDoesNotGoThroughIsSaid()
        {
            foreach (MonorailType type in Types)
            {
                // Two stations 800 m apart, the second higher by half of what the trains climb in 700 m, and a hill of 60 m between them.
                float rise = type.MaxGradient * 0.5f * 700f;
                float Hill(float x, float z) => rise * Math.Max(0f, Math.Min(1f, (z - 50f) / 700f)) + 60f * (float)Math.Exp(-Math.Pow((z - 400f) / 100f, 2));
                float Bare(float x, float z) => rise * Math.Max(0f, Math.Min(1f, (z - 50f) / 700f));
                var points = new List<MonorailWaypoint> { S(0f), S(800f) };
                MonorailLayout full = MonorailLayout.Plan(type, points, Hill, new[] { 0f });
                Assert.That(full.Problem, Is.Null, type.Id);
                Assert.That(Tunnels(type, full, Hill).Length, Is.GreaterThan(0f), type.Id);
                MonorailLayout gentle = MonorailLayout.Plan(type, points, Hill, new[] { 0f }, null, 0.25f);
                Assert.That(gentle.Problem, Does.Contain("slope you picked"), type.Id + ": not over the hill without a word");
                Assert.That(MonorailLayout.Plan(type, points, Bare, new[] { 0f }, null, 0.25f).Problem, Is.Null, type.Id + ": no hill, nothing to go through");
            }
        }

        [Test]
        public void ASuspendedLinesEndStationsStayAboveGround()
        {
            var points = new List<MonorailWaypoint> { S(0f), S(1500f), S(3000f) };
            Assert.That(MonorailLayout.Plan(Types[1], points, Flat, null, new[] { 20f, float.NaN }).Ok, Is.False);
            Assert.That(MonorailLayout.Plan(Types[1], points, Flat, null, new[] { float.NaN, 20f, float.NaN }).Ok, Is.True);
        }

        [Test]
        public void AStationBelowGroundTooNearTheNextIsRefused()
        {
            MonorailLayout layout = MonorailLayout.Plan(Types[0], new List<MonorailWaypoint> { S(0f), S(400f) }, Flat, null, new[] { float.NaN, 40f });
            Assert.That(layout.Ok, Is.False);
        }

        [Test]
        public void ABelowGroundStationIsARoomTheBoreRunsThrough()
        {
            foreach (MonorailType type in Types)
            {
                MonorailLayout layout = MonorailLayout.Plan(type, new List<MonorailWaypoint> { S(0f), S(1500f), S(3000f) }, Flat, null, new[] { float.NaN, 25f, float.NaN });
                LineTunnelPiece hall = DeepTunnels(type, layout, Flat, out _).Pieces.Find(p => p.Wide);
                var bores = new List<TunnelBore>();
                LineTunnelBores.Add(TunnelUse.Monorail, MonorailTunnels.Bore(type)(TunnelShape.Circular, DigClass.Soil), hall.Method, hall.Route, TunnelPortalKind.Auto, TunnelPortalKind.Auto, 0, bores);
                StationHall room = LineTunnelBores.MonorailHall(hall.Section, hall.Route, type.Suspended, MonorailPlatforms.EdgeOffset(type));
                Assert.That(room.PlatformRight, Is.GreaterThan(1.5f), "room to stand");
                Assert.That(room.PlatformHeight, Is.GreaterThan(room.Floor));
                Assert.That(room.Roof - room.PlatformHeight, Is.GreaterThan(2.5f));
                List<TunnelBore> rooms = StationRooms.Cut(bores, new[] { room });
                Assert.That(rooms.Count, Is.EqualTo(1));
                Assert.That(bores[0].Gaps.Length, Is.EqualTo(1));
                Assert.That(bores[0].Gaps[0].To - bores[0].Gaps[0].From, Is.EqualTo(hall.Length).Within(1f));
            }
        }

        [Test]
        public void StationsTooCloseForTheWayDownAreRefused()
        {
            MonorailLayout layout = Plan(Types[0], Flat, new[] { 20f }, S(0f), S(400f));
            Assert.That(layout.Ok, Is.False);
            Assert.That(layout.ProblemSection, Is.EqualTo(0));
            Assert.That(layout.Problem, Is.EqualTo("The stations are too close together to get down into a tunnel between them."));
        }

        [Test]
        public void StationsBelowGroundOnAHillsideTooSteepBetweenThemSaySo()
        {
            // Both 20 m under a hillside that climbs 100 m in the 800 m between them: no way down to dig, a slope the trains cannot climb.
            var points = new List<MonorailWaypoint> { S(0f), S(800f) };
            MonorailLayout layout = MonorailLayout.Plan(Types[0], points, (x, z) => z * 0.125f, null, new[] { 20f, 20f });
            Assert.That(layout.Ok, Is.False);
            Assert.That(layout.ProblemSection, Is.EqualTo(0));
            Assert.That(layout.Problem, Is.EqualTo("Too steep for the trains between these stations: one lies too far below the other."));
            MonorailLayout level = MonorailLayout.Plan(Types[0], points, Flat, null, new[] { 20f, 20f });
            Assert.That(level.Ok, Is.True, level.Problem);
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
