using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Cable cars (issue #196): where the towers go over the ground, what a
    /// line costs, the cabins going round, and the line in the journey
    /// planner beside the other people movers.
    /// </summary>
    public class RopewayTests
    {
        static RopewayType Gondola => RopewayCatalog.Type(RopewayCatalog.Gondola);

        static float Flat(float x, float z) => 0f;

        // A hill 120 m high and about 400 m across, in the middle of a line along +Z from 0 to 1600.
        static float Hill(float x, float z) => 120f * (float)Math.Exp(-Math.Pow((z - 800f) / 200f, 2));

        static RopewayLayout Plan(Func<float, float, float> ground, params (float x, float z)[] stations) =>
            RopewayLayout.Plan(Gondola, stations, ground);

        // The rope's least clearance over the ground beyond what is asked there (outside the station halls), metres.
        static float LeastMargin(RopewayType type, RopewayLayout layout, Func<float, float, float> ground)
        {
            float least = float.MaxValue;
            List<RopewaySupport> s = layout.Supports;
            for (int i = 1; i < s.Count; i++)
            {
                float dx = s[i].X - s[i - 1].X, dz = s[i].Z - s[i - 1].Z;
                float span = (float)Math.Sqrt(dx * dx + dz * dz);
                for (int k = 1; k < 50; k++)
                {
                    float t = k / 50f;
                    float x = s[i - 1].X + dx * t, z = s[i - 1].Z + dz * t;
                    float fromStation = float.MaxValue;
                    foreach (RopewaySupport station in s)
                    {
                        if (station.Station)
                        {
                            fromStation = Math.Min(fromStation, (float)Math.Sqrt((station.X - x) * (station.X - x) + (station.Z - z) * (station.Z - z)));
                        }
                    }

                    if (fromStation < type.StationLength * 0.5f)
                    {
                        continue;
                    }

                    float rope = s[i - 1].Y + (s[i].Y - s[i - 1].Y) * t - 4f * type.SagRatio * span * t * (1f - t);
                    least = Math.Min(least, rope - ground(x, z) - RopewayLayout.RequiredClearance(type, fromStation));
                }
            }

            return least;
        }

        [Test]
        public void TheRopeSpansAValleyWithoutTowers()
        {
            RopewayLayout layout = Plan((x, z) => z < 20f || z > 480f ? 0f : -100f, (0f, 0f), (0f, 500f));
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Stations, Is.EqualTo(2));
            Assert.That(layout.Towers, Is.EqualTo(0));
            Assert.That(layout.SectionMetres.Count, Is.EqualTo(1));
            Assert.That(layout.RopeMetres, Is.EqualTo(500f).Within(0.5f));
            Assert.That(layout.Supports[0].Y, Is.EqualTo(Gondola.StationRopeHeight));
        }

        [Test]
        public void ATricableOnFlatGroundBuildsBetweenStations400MetresApart()
        {
            RopewayType tricable = RopewayCatalog.Type(RopewayCatalog.Tricable);
            foreach (float section in new[] { 300f, 400f, 800f, 2000f })
            {
                RopewayLayout layout = RopewayLayout.Plan(tricable, new[] { (0f, 0f), (0f, section), (0f, 2f * section) }, Flat);
                Assert.That(layout.Ok, Is.True, section + " m: " + layout.Problem);
                Assert.That(LeastMargin(tricable, layout, Flat), Is.GreaterThanOrEqualTo(-0.5f), section + " m");
            }
        }

        [Test]
        public void ARopeThatCannotFitOnFlatGroundDoesNotBlameTheGround()
        {
            RopewayType slack = (RopewayType)typeof(RopewayType).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(Gondola, null);
            slack.SagRatio = 2f;
            RopewayLayout layout = RopewayLayout.Plan(slack, new[] { (0f, 0f), (0f, 500f) }, Flat);
            Assert.That(layout.Ok, Is.False);
            Assert.That(layout.Problem, Does.Not.Contain("ground"));
            RopewayLayout hilly = RopewayLayout.Plan(slack, new[] { (0f, 0f), (0f, 1600f) }, Hill);
            if (!hilly.Ok)
            {
                Assert.That(hilly.Problem, Does.Contain("ground"));
            }
        }

        [Test]
        public void LongSpansGetTowersNoFurtherApartThanTheRopeMay()
        {
            RopewayLayout layout = Plan(Flat, (0f, 0f), (0f, 2000f));
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Towers, Is.GreaterThanOrEqualTo(3));
            for (int i = 1; i < layout.Supports.Count; i++)
            {
                Assert.That(layout.Supports[i].Z - layout.Supports[i - 1].Z, Is.LessThanOrEqualTo(Gondola.MaxSpanMetres + 0.01f));
            }

            Assert.That(LeastMargin(Gondola, layout, Flat), Is.GreaterThanOrEqualTo(-0.5f));
        }

        [Test]
        public void TowersCarryTheRopeClearOverAHill()
        {
            RopewayLayout layout = Plan(Hill, (0f, 0f), (0f, 1600f));
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Towers, Is.GreaterThan(0));
            Assert.That(LeastMargin(Gondola, layout, Hill), Is.GreaterThanOrEqualTo(-0.5f));
            foreach (RopewaySupport s in layout.Supports)
            {
                if (!s.Station)
                {
                    float height = s.Y - Hill(s.X, s.Z);
                    Assert.That(height, Is.InRange(Gondola.TowerHeight - 0.01f, Gondola.MaxTowerHeight + 0.01f));
                }
            }
        }

        [Test]
        public void TheSameStationsOnTheSameGroundGiveTheSameTowers()
        {
            RopewayLayout a = Plan(Hill, (0f, 0f), (0f, 1600f), (300f, 2400f));
            RopewayLayout b = Plan(Hill, (0f, 0f), (0f, 1600f), (300f, 2400f));
            Assert.That(a.Supports.Count, Is.EqualTo(b.Supports.Count));
            for (int i = 0; i < a.Supports.Count; i++)
            {
                Assert.That(a.Supports[i].X, Is.EqualTo(b.Supports[i].X));
                Assert.That(a.Supports[i].Y, Is.EqualTo(b.Supports[i].Y));
                Assert.That(a.Supports[i].Z, Is.EqualTo(b.Supports[i].Z));
            }

            Assert.That(a.Stations, Is.EqualTo(3));
            Assert.That(a.SectionMetres.Count, Is.EqualTo(2));
        }

        [Test]
        public void ImpossibleLinesSayWhy()
        {
            Assert.That(Plan(Flat, (0f, 0f)).Problem, Is.Not.Null);
            Assert.That(Plan(Flat, (0f, 0f), (0f, 50f)).Problem, Is.Not.Null, "stations too close");
            Assert.That(Plan(Flat, (0f, 0f), (0f, 9000f)).Problem, Is.Not.Null, "too far apart");
            Assert.That(Plan(Flat, (0f, 0f), (0f, 1000f), (0f, 300f)).Problem, Is.Not.Null, "turning back on itself");

            // A sheer wall 400 m high halfway: the rope cannot climb it.
            RopewayLayout cliff = Plan((x, z) => z < 300f ? 0f : 400f, (0f, 0f), (0f, 600f));
            Assert.That(cliff.Ok, Is.False);
            Assert.That(cliff.ProblemSection, Is.EqualTo(0));
        }

        [Test]
        public void CostsFollowTheLengthTowersAndStations()
        {
            RopewayType type = Gondola;
            RopewayLayout layout = Plan(Flat, (0f, 0f), (0f, 2000f));
            long expected = (long)Math.Round(layout.RopeMetres) * type.CostPerMetreCents + layout.Towers * type.TowerCents + 2 * type.StationCents;
            Assert.That(layout.BuildCents(type), Is.EqualTo(expected));
            Assert.That(layout.UpkeepYearCents(type), Is.GreaterThan(2 * type.StationUpkeepYearCents));
        }

        [Test]
        public void ALineAsBuiltReadsBackItsSections()
        {
            RopewayLayout planned = Plan(Hill, (0f, 0f), (0f, 1600f), (300f, 2400f));
            RopewayLayout built = RopewayLayout.Of(planned.Supports);
            Assert.That(built.SectionMetres.Count, Is.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(built.SectionMetres[i], Is.EqualTo(planned.SectionMetres[i]).Within(0.05f));
            }

            Assert.That(built.Towers, Is.EqualTo(planned.Towers));
        }

        [Test]
        public void CabinsGoRoundSmoothlyAndTakeTheirTimeInStations()
        {
            RopewayType type = Gondola;
            RopewayLayout layout = Plan(Flat, (0f, 0f), (0f, 600f));
            var run = new RopewayRun(type, layout.Supports);

            // Two spans of roughly the station-to-station distance less the halls, and two turns round the bullwheels.
            float spans = 2f * (600f - type.StationLength) / type.LineSpeed;
            Assert.That(run.CycleSeconds, Is.EqualTo(spans + 2f * type.StationSeconds).Within(2f));
            Assert.That(run.Cabins, Is.EqualTo((int)(run.CycleSeconds / type.CabinIntervalSeconds)));

            Assert.That(run.CabinAt(0, 0.0, out float px, out float py, out float pz, out float _), Is.True);
            for (double t = 0.25; t < run.CycleSeconds * 1.5; t += 0.25)
            {
                Assert.That(run.CabinAt(0, t, out float x, out float y, out float z, out float _), Is.True);
                float step = (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py) + (z - pz) * (z - pz));
                Assert.That(step, Is.LessThanOrEqualTo(type.LineSpeed * 0.25f + 0.5f), "no jumps at t = " + t);
                px = x;
                py = y;
                pz = z;
            }
        }

        [Test]
        public void CabinsRunInOpeningHoursOnly()
        {
            RopewayType type = Gondola;
            Assert.That(type.HeadwayAt(type.OpenMinute - 1), Is.EqualTo(0));
            Assert.That(type.HeadwayAt(type.OpenMinute), Is.EqualTo(type.CabinIntervalSeconds));
            Assert.That(type.HeadwayAt(type.CloseMinute), Is.EqualTo(0));
            Assert.That(type.CapacityPerHour, Is.EqualTo(3000));
        }

        [Test]
        public void MoverIdsNeverMeetBusLinesOrStops()
        {
            int line = PeopleMovers.LineId(PeopleMoverKind.CableCar, 7);
            Assert.That(PeopleMovers.KindOf(line), Is.EqualTo(PeopleMoverKind.CableCar));
            Assert.That(PeopleMovers.NumberOf(line), Is.EqualTo(7));
            Assert.That(PeopleMovers.KindOf(42), Is.Null);
            Assert.That(PeopleMovers.KindOf(PeopleMovers.LineId(PeopleMoverKind.StreetLift, 1)), Is.EqualTo(PeopleMoverKind.StreetLift));

            var keys = new HashSet<long>();
            foreach (PeopleMoverKind kind in new[] { PeopleMoverKind.CableCar, PeopleMoverKind.Funicular })
            {
                for (int n = 1; n < 4; n++)
                {
                    for (int s = 0; s < 8; s++)
                    {
                        long key = PeopleMovers.StationKey(kind, n, s);
                        Assert.That(key, Is.LessThan(0));
                        Assert.That(keys.Add(key), Is.True);
                    }
                }
            }
        }

        sealed class TestMover : IPeopleMover
        {
            public PeopleMoverKind Kind => PeopleMoverKind.CableCar;
            public TransitGraph Graph { get; set; }
            public bool Runs(int lineId) => Graph.LineById(lineId) != null;
            public long Fares;
            public int Riders;
            public void ChargeFare(int lineId, long cents) => Fares += cents;
            public void CountRiders(int lineId, int riders) => Riders += riders;
        }

        [Test]
        public void TheJourneyPlannerTakesTheCableCarUpTheHill()
        {
            RopewayType type = Gondola;
            RopewayLayout layout = Plan(Hill, (0f, 0f), (0f, 1600f));
            var keys = new List<long> { PeopleMovers.StationKey(PeopleMoverKind.CableCar, 1, 0), PeopleMovers.StationKey(PeopleMoverKind.CableCar, 1, 1) };
            var movers = new TransitGraph();
            movers.AddStop(keys[0], 0f, 0f);
            movers.AddStop(keys[1], 0f, 1600f);
            int id = PeopleMovers.LineId(PeopleMoverKind.CableCar, 1);
            TransitGraph.Line line = RopewayRun.GraphLine(id, type, keys, layout.SectionMetres, type.CabinIntervalSeconds);
            movers.AddLine(line);
            Assert.That(line.Round.Count, Is.EqualTo(2));
            Assert.That(line.LegSeconds.Count, Is.EqualTo(2));
            Assert.That(line.LegSeconds[0], Is.EqualTo(line.LegSeconds[1]));

            // A bus line elsewhere, merged with the cable car into one network.
            var buses = new TransitGraph();
            buses.AddStop(1, 5000f, 0f);
            buses.AddStop(2, 5000f, 1000f);
            var busDef = new TransitLine { Id = 1, Mode = TransitMode.Bus, Shape = LineShape.TwoWay };
            busDef.Outbound.AddRange(new long[] { 1, 2 });
            buses.AddLine(TransitGraph.Line.Of(busDef, new[] { 200f, 200f }, new[] { 1000f, 1000f }, 600));
            TransitGraph merged = PeopleMovers.Merge(buses, new[] { movers });
            Assert.That(merged.Lines.Count, Is.EqualTo(2));
            Assert.That(merged.Stops.Count, Is.EqualTo(4));

            Journey journey = new JourneyPlanner(merged).Plan(0f, -200f, 0f, 1800f);
            Assert.That(journey, Is.Not.Null);
            Assert.That(journey.Legs.Count, Is.EqualTo(1));
            Assert.That(journey.Legs[0].Line, Is.EqualTo(id));
            Assert.That(journey.WaitSeconds, Is.EqualTo(type.CabinIntervalSeconds * 0.5f));

            var mover = new TestMover { Graph = movers };
            var list = new List<IPeopleMover> { mover };
            Assert.That(PeopleMovers.Uses(list, journey), Is.True);
            Assert.That(PeopleMovers.OwnerOf(list, 1), Is.Null);
            PeopleMovers.CountRiders(list, journey, 3);
            Assert.That(mover.Riders, Is.EqualTo(3));

            // Closed at night: no journey.
            line.HeadwaySeconds = type.HeadwayAt(2 * 60);
            Assert.That(new JourneyPlanner(merged).Plan(0f, -200f, 0f, 1800f), Is.Null);
        }
        // ------------------------------------------------------------ bends (issue #1144)

        static RopewayLayout Bend(RopewayType type, float turnDegrees)
        {
            // 600 m north, then on at the turn for 600 m, over flat ground.
            double t = turnDegrees * Math.PI / 180.0;
            var points = new[]
            {
                new RopewayWaypoint(0f, 0f, true),
                new RopewayWaypoint(0f, 600f, false),
                new RopewayWaypoint((float)(600.0 * Math.Sin(t)), 600f + (float)(600.0 * Math.Cos(t)), true),
            };
            return RopewayLayout.Plan(type, points, Flat);
        }

        [Test]
        public void ASmallTurnIsATowerWithDeflectionSheaves()
        {
            RopewayLayout layout = Bend(Gondola, 3f);
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Stations, Is.EqualTo(2));
            Assert.That(layout.AngleStations, Is.EqualTo(0));
            Assert.That(layout.TurningTowers, Is.EqualTo(1));
            RopewaySupport turning = layout.Supports.Find(s => s.Turning);
            Assert.That((turning.X, turning.Z), Is.EqualTo((0f, 600f)), "the tower stands at the bend");
            Assert.That(turning.Tower, Is.True);
            Assert.That(turning.Y, Is.GreaterThanOrEqualTo(Gondola.TowerHeight));
            Assert.That(layout.SectionMetres.Count, Is.EqualTo(1), "one section: a bend is not a stop");
            Assert.That(layout.SectionMetres[0], Is.GreaterThan(1199f));

            // A straight line of the same stations costs no more.
            RopewayLayout straight = Plan(Flat, (0f, 0f), (0f, 1200f));
            Assert.That(layout.BuildCents(Gondola), Is.GreaterThanOrEqualTo(straight.BuildCents(Gondola)));
        }

        [Test]
        public void ALargerTurnIsAnAngleStationWithoutPassengers()
        {
            RopewayLayout layout = Bend(Gondola, 40f);
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Stations, Is.EqualTo(2), "it is not a stop");
            Assert.That(layout.AngleStations, Is.EqualTo(1));
            Assert.That(layout.TurningTowers, Is.EqualTo(0));
            RopewaySupport angle = layout.Supports.Find(s => s.Angle);
            Assert.That(angle.Building && !angle.Station && !angle.Tower, Is.True);
            Assert.That(angle.Y, Is.EqualTo(Gondola.StationRopeHeight).Within(0.01f), "the rope at its platform's height");
            Assert.That(layout.SectionAngleStations, Is.EqualTo(new List<int> { 1 }));

            // Priced apart: three quarters of a station to build, half its upkeep.
            Assert.That(Gondola.AngleStationBuildCents, Is.EqualTo(Gondola.StationCents * 3 / 4));
            long rope = (long)Math.Round(layout.RopeMetres) * Gondola.CostPerMetreCents + layout.Towers * Gondola.TowerCents;
            Assert.That(layout.BuildCents(Gondola), Is.EqualTo(rope + 2 * Gondola.StationCents + Gondola.AngleStationBuildCents));
            Assert.That(layout.UpkeepYearCents(Gondola) - RopewayLayout.Of(Plan(Flat, (0f, 0f), (0f, 1200f)).Supports).UpkeepYearCents(Gondola),
                Is.GreaterThanOrEqualTo(Gondola.StationUpkeepYearCents / 2));

            // Read back as built, it is the same.
            RopewayLayout built = RopewayLayout.Of(layout.Supports);
            Assert.That((built.AngleStations, built.Stations, built.SectionAngleStations[0]), Is.EqualTo((1, 2, 1)));
        }

        [Test]
        public void TurnsBeyondTheTypesLimitsAreRefusedWithTheReason()
        {
            Assert.That(Bend(Gondola, 100f).Problem, Does.Contain("too sharply"));

            // The tricable's towers do not turn: a small turn takes an angle station.
            RopewayType tricable = RopewayCatalog.Type(RopewayCatalog.Tricable);
            RopewayLayout tri = Bend(tricable, 2f);
            Assert.That(tri.Ok, Is.True, tri.Problem);
            Assert.That((tri.TurningTowers, tri.AngleStations), Is.EqualTo((0, 1)));

            // A drag lift runs straight.
            Assert.That(Bend(RopewayCatalog.Type(RopewayCatalog.TBar), 10f).Problem, Does.Contain("straight"));

            // A line starts and ends at a station.
            var open = new[] { new RopewayWaypoint(0f, 0f, true), new RopewayWaypoint(0f, 600f, false) };
            Assert.That(RopewayLayout.Plan(Gondola, open, Flat).Problem, Is.Not.Null);

            // A bend right by a station.
            var near = new[] { new RopewayWaypoint(0f, 0f, true), new RopewayWaypoint(0f, 15f, false), new RopewayWaypoint(300f, 600f, true) };
            Assert.That(RopewayLayout.Plan(Gondola, near, Flat).Problem, Does.Contain("too close"));
        }

        [Test]
        public void CabinsGoRoundAnAngleStationAndRidersWaitForIt()
        {
            RopewayLayout bent = Bend(Gondola, 40f);
            RopewayLayout straight = Plan(Flat, (0f, 0f), (0f, 1200f));
            var run = new RopewayRun(Gondola, bent.Supports);
            var flat = new RopewayRun(Gondola, straight.Supports);
            Assert.That(run.CycleSeconds, Is.GreaterThan(flat.CycleSeconds + Gondola.AngleSeconds), "slowly round the bullwheel each way, in place of the rope across the angle station");
            for (int c = 0; c < run.Cabins; c += 7)
            {
                Assert.That(run.CabinAt(c, 1234.5, out float x, out float y, out float z, out float _), Is.True);
                Assert.That(float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z), Is.False);
            }

            long[] keys = { PeopleMovers.StationKey(PeopleMoverKind.CableCar, 1, 0), PeopleMovers.StationKey(PeopleMoverKind.CableCar, 1, 1) };
            int id = PeopleMovers.LineId(PeopleMoverKind.CableCar, 1);
            TransitGraph.Line with = RopewayRun.GraphLine(id, Gondola, keys, bent.SectionMetres, bent.SectionAngleStations, 12);
            TransitGraph.Line without = RopewayRun.GraphLine(id, Gondola, keys, bent.SectionMetres, 12);
            Assert.That(with.LegSeconds[0] - without.LegSeconds[0], Is.EqualTo(Gondola.AngleSeconds).Within(0.01f));
            Assert.That(with.LegSeconds[1] - without.LegSeconds[1], Is.EqualTo(Gondola.AngleSeconds).Within(0.01f), "the way back too");
        }
    }
}
