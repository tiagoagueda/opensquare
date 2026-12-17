using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Shipping;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Boats keeping clear of each other (issue #955): the gap behind the boat
    /// ahead, lines at bridges and berths, passing head-on to starboard,
    /// overtaking only where the lane is wide enough, one-way narrow lanes,
    /// giving way at crossings, saving, determinism and the cost with 2 000 boats.
    /// </summary>
    public class BoatSpacingTests
    {
        [SetUp]
        public void SetUp() => BoatTypes.Reset();

        static BoatType Type(string id)
        {
            BoatType t = BoatTypes.Get(id);
            Assert.That(t, Is.Not.Null, id);
            return t;
        }

        sealed class Gate : IBoatGate
        {
            public bool IsOpen;
            public float OpenClearance => float.PositiveInfinity;
            public bool RequestPassage(long key, Boat boat) => IsOpen;
            public void Passed(long key, Boat boat) { }
        }

        sealed class Owner : IBoatOwner
        {
            public readonly List<int> Arrivals = new List<int>();
            public bool DockThem;

            public void Arrived(BoatTraffic traffic, Boat boat)
            {
                Arrivals.Add(boat.Id);
                if (DockThem) traffic.Dock(boat);
            }
        }

        /// <summary>One straight lane from (0, 0) east to (<paramref name="length"/>, 0).</summary>
        static (WaterwayNetwork net, int a, int b) Straight(float width, float length = 3000f)
        {
            var net = new WaterwayNetwork();
            int a = net.AddNode(new Vector2(0f, 0f), 10f);
            int b = net.AddNode(new Vector2(length, 0f), 10f);
            net.AddLane(a, b, WaterwayKind.River, width, 10f);
            return (net, a, b);
        }

        static void Run(BoatTraffic traffic, float seconds, Action each = null, float step = 0.5f)
        {
            for (float t = 0f; t < seconds; t += step)
            {
                traffic.Step(step);
                each?.Invoke();
            }
        }

        // ------------------------------------------------------------------ the geometry

        [Test]
        public void StarboardIsTheRightOfTheHeadingAndTheBoatWithTheOtherThereGivesWay()
        {
            var north = new Vector2(0f, 1f);
            var west = new Vector2(-1f, 0f);
            Assert.That(BoatGiveWay.Starboard(north), Is.EqualTo(new Vector2(1f, 0f)), "right of north is east");
            Assert.That(BoatGiveWay.Starboard(west), Is.EqualTo(new Vector2(0f, 1f)), "right of west is north");
            Assert.That(BoatGiveWay.ToTrack(new Vector2(0f, -500f), north, new Vector2(-500f, 0f), new Vector2(1f, 0f)), Is.EqualTo(500f).Within(1e-3f));
            Assert.That(float.IsNaN(BoatGiveWay.ToTrack(Vector2.Zero, north, new Vector2(10f, 0f), north)), Is.True, "parallel courses never meet");

            // Heading north from (0, -500), and one heading west from (500, 0): it is on the starboard side, and they meet at (0, 0).
            Assert.That(BoatGiveWay.MustGiveWay(new Vector2(0f, -500f), north, 8f, new Vector2(500f, 0f), west, 8f, 20f, 120f, out float toTrack), Is.True);
            Assert.That(toTrack, Is.EqualTo(500f).Within(1e-3f));
            Assert.That(BoatGiveWay.MustGiveWay(new Vector2(500f, 0f), west, 8f, new Vector2(0f, -500f), north, 8f, 20f, 120f, out _), Is.False, "the other has it on its port side: it stands on");

            // Too far off in time, or passing well clear: nothing to give way to.
            Assert.That(BoatGiveWay.MustGiveWay(new Vector2(0f, -500f), north, 8f, new Vector2(500f, 0f), west, 8f, 20f, 30f, out _), Is.False);
            Assert.That(BoatGiveWay.MustGiveWay(new Vector2(0f, -500f), north, 8f, new Vector2(500f, 400f), west, 8f, 20f, 120f, out _), Is.False);
        }

        // ------------------------------------------------------------------ keeping apart

        [Test]
        public void ABoatKeepsAGapBehindTheOneAheadThatGrowsWithSpeed()
        {
            (WaterwayNetwork net, int a, int b) = Straight(60f, 4000f);
            var traffic = new BoatTraffic(net);
            BoatType barge = Type("river-barge");
            Boat first = traffic.Spawn(barge, a, b, "test");
            Boat second = traffic.Spawn(barge, a, b, "test");
            Assert.That(second, Is.Not.Null, traffic.LastRefusal);

            float least = float.PositiveInfinity, atSpeed = 0f;
            Run(traffic, 600f, () =>
            {
                if (traffic.Get(first.Id) == null) return;
                float gap = first.Along - second.Along - barge.LengthM;
                if (second.Along > 1f) least = Math.Min(least, gap);
                if (second.Speed > barge.SpeedMs - 0.1f) atSpeed = gap;
            });

            Assert.That(least, Is.GreaterThan(traffic.Spacing.Rules.GapFor(barge) - 1f), "never closer than the least gap");
            Assert.That(atSpeed, Is.GreaterThan(traffic.Spacing.Rules.GapFor(barge) + barge.SpeedMs * traffic.Spacing.Rules.Headway * 0.9f), "more at speed");
            Assert.That(first.Hold, Is.EqualTo(BoatHold.None));
        }

        [Test]
        public void BoatsWaitInLineAtAClosedBridgeAndPassInTurn()
        {
            (WaterwayNetwork net, int a, int b) = Straight(60f, 1500f);
            net.AddCrossing(new WaterwayCrossing(5, new Vector2(1000f, -40f), new Vector2(1000f, 40f), 4f));
            var traffic = new BoatTraffic(net);
            var gate = new Gate();
            traffic.SetGate(5, gate);
            BoatType yacht = Type("sailing-yacht");
            var boats = new List<Boat>();
            for (int k = 0; k < 3; k++) boats.Add(traffic.Spawn(yacht, a, b, "test"));
            Assert.That(boats[2], Is.Not.Null, traffic.LastRefusal);

            Run(traffic, 600f);
            for (int k = 0; k < 3; k++) Assert.That(boats[k].State, Is.EqualTo(BoatState.Waiting), "boat " + k);
            for (int k = 1; k < 3; k++)
            {
                Assert.That(boats[k - 1].Along - boats[k].Along, Is.GreaterThan(yacht.LengthM + traffic.Spacing.Rules.GapFor(yacht) - 1f), "one behind another, not on top");
                Assert.That(boats[k].LeaderId, Is.EqualTo(boats[k - 1].Id));
            }

            Assert.That(traffic.WaitingAt(5).Count, Is.EqualTo(3), "the line is the bridge's queue");
            gate.IsOpen = true;
            Run(traffic, 600f);
            Assert.That(traffic.Count, Is.Zero, "all through and arrived");
        }

        [Test]
        public void BoatsSpawnedAtOnePlaceSetOutOneAfterAnother()
        {
            (WaterwayNetwork net, int a, int b) = Straight(60f, 2000f);
            var traffic = new BoatTraffic(net);
            Boat first = traffic.Spawn(Type("motor-launch"), a, b, "test");
            Boat second = traffic.Spawn(Type("motor-launch"), a, b, "test");
            traffic.Step(0.5f);
            Assert.That(first.Along, Is.GreaterThan(0f));
            Assert.That(second.Along, Is.Zero, "the younger waits for room");
            Assert.That(second.Hold, Is.EqualTo(BoatHold.Following));
        }

        [Test]
        public void ABoatBoundForAnOccupiedBerthWaitsOffItUntilItIsFree()
        {
            (WaterwayNetwork net, int a, int b) = Straight(100f, 1500f);
            var traffic = new BoatTraffic(net);
            var owner = new Owner { DockThem = true };
            traffic.SetOwner("ferries", owner);
            BoatType tug = Type("harbour-tug");
            Boat moored = traffic.Spawn(tug, a, b, "ferries");
            Run(traffic, 400f);
            Assert.That(moored.State, Is.EqualTo(BoatState.Docked));

            Boat next = traffic.Spawn(tug, a, b, "ferries");
            Run(traffic, 600f);
            Assert.That(owner.Arrivals, Has.No.Member(next.Id), "it has not arrived on top of the moored one");
            Assert.That(next.Hold, Is.EqualTo(BoatHold.Berth));
            Assert.That(Vector2.Distance(next.Position, moored.Position), Is.GreaterThan(tug.LengthM));

            traffic.Despawn(moored.Id);
            Run(traffic, 120f);
            Assert.That(owner.Arrivals, Has.Member(next.Id), "the berth is free: in it goes");
        }

        // ------------------------------------------------------------------ passing

        [Test]
        public void BoatsMeetingHeadOnEachStandAsideToStarboard()
        {
            (WaterwayNetwork net, int a, int b) = Straight(300f);
            var traffic = new BoatTraffic(net);
            BoatType feeder = Type("container-feeder");
            Boat east = traffic.Spawn(feeder, a, b, "test");
            Boat west = traffic.Spawn(feeder, b, a, "test");
            Assert.That(west, Is.Not.Null, traffic.LastRefusal);

            float least = float.PositiveInfinity;
            bool eastSouth = false, westNorth = false;
            Run(traffic, 900f, () =>
            {
                if (traffic.Count < 2) return;
                Vector2 pe = east.Position, pw = west.Position;
                if (Math.Abs(pe.X - pw.X) < feeder.LengthM)
                {
                    least = Math.Min(least, Math.Abs(pe.Y - pw.Y));
                    eastSouth |= pe.Y < -1f;   // the eastbound's starboard is south
                    westNorth |= pw.Y > 1f;    // the westbound's is north
                }
            });

            Assert.That(least, Is.GreaterThanOrEqualTo(feeder.BeamM), "abreast, they never touch");
            Assert.That(eastSouth && westNorth, Is.True, "each kept to its starboard side");
            Assert.That(traffic.Count, Is.Zero, "both arrived");
        }

        [Test]
        public void AFasterBoatOvertakesOnlyWhereTheLaneIsWideEnough()
        {
            foreach ((float width, bool overtakes) in new[] { (300f, true), (15f, false) })
            {
                (WaterwayNetwork net, int a, int b) = Straight(width, 2500f);
                var traffic = new BoatTraffic(net);
                var arrivals = new List<int>();
                traffic.AnyArrived += x => arrivals.Add(x.Id);
                Boat yacht = traffic.Spawn(Type("sailing-yacht"), a, b, "test");
                Run(traffic, 60f);
                Boat launch = traffic.Spawn(Type("motor-launch"), a, b, "test");
                Assert.That(launch, Is.Not.Null, traffic.LastRefusal);
                bool touched = false;
                Run(traffic, 1200f, () =>
                {
                    if (traffic.Count < 2) return;
                    Vector2 p = yacht.Position, q = launch.Position;
                    if (Math.Abs(p.X - q.X) < (yacht.Type.LengthM + launch.Type.LengthM) * 0.5f && Math.Abs(p.Y - q.Y) < (yacht.Type.BeamM + launch.Type.BeamM) * 0.5f) touched = true;
                });

                Assert.That(touched, Is.False, "width " + width);
                Assert.That(arrivals.Count, Is.EqualTo(2), "width " + width);
                Assert.That(arrivals[0], Is.EqualTo(overtakes ? launch.Id : yacht.Id), overtakes ? "it went past" : "it stayed behind");
            }
        }

        [Test]
        public void ALaneTooNarrowForTwoIsSailedInTurns()
        {
            // Wide water, a 1 km cut 12 m wide, wide water again.
            var net = new WaterwayNetwork();
            int a = net.AddNode(new Vector2(0f, 0f), 5f);
            int n1 = net.AddNode(new Vector2(600f, 0f), 5f);
            int n2 = net.AddNode(new Vector2(1600f, 0f), 5f);
            int b = net.AddNode(new Vector2(2200f, 0f), 5f);
            net.AddLane(a, n1, WaterwayKind.River, 200f, 5f);
            net.AddLane(n1, n2, WaterwayKind.Canal, 12f, 5f);
            net.AddLane(n2, b, WaterwayKind.River, 200f, 5f);
            var traffic = new BoatTraffic(net);
            BoatType launch = Type("motor-launch");
            Assert.That(traffic.Spacing.IsNarrow(12f, launch), Is.True);
            Boat east = traffic.Spawn(launch, a, b, "test");
            Boat west = traffic.Spawn(launch, b, a, "test");
            Assert.That(west, Is.Not.Null, traffic.LastRefusal);

            static bool In(Boat x) => x.Position.X > 600f - 4.5f && x.Position.X < 1600f + 4.5f;
            bool together = false, westWaited = false;
            Run(traffic, 1200f, () =>
            {
                if (traffic.Count < 2) return;
                together |= In(east) && In(west);
                westWaited |= west.Hold == BoatHold.OneWay;
            });

            Assert.That(together, Is.False, "never both in the cut");
            Assert.That(westWaited, Is.True, "the younger waited its turn at the end");
            Assert.That(traffic.Count, Is.Zero, "both through");
        }

        // ------------------------------------------------------------------ crossings

        [Test]
        public void AtACrossingTheBoatWithTheOtherOnItsStarboardGivesWay()
        {
            var net = new WaterwayNetwork();
            int w = net.AddNode(new Vector2(-1000f, 0f), 10f);
            int e = net.AddNode(new Vector2(1000f, 0f), 10f);
            int s = net.AddNode(new Vector2(0f, -1000f), 10f);
            int n = net.AddNode(new Vector2(0f, 1000f), 10f);
            net.AddLane(w, e, WaterwayKind.Fairway, 300f, 10f);
            net.AddLane(s, n, WaterwayKind.Fairway, 300f, 10f);
            var traffic = new BoatTraffic(net);
            BoatType launch = Type("motor-launch");
            Boat eastbound = traffic.Spawn(launch, w, e, "test");   // has the northbound on its starboard side
            Boat northbound = traffic.Spawn(launch, s, n, "test");
            Assert.That(northbound, Is.Not.Null, traffic.LastRefusal);

            bool gaveWay = false, northHeld = false;
            float least = float.PositiveInfinity;
            float eastAtCentre = -1f, northAtCentre = -1f, t = 0f;
            Run(traffic, 600f, () =>
            {
                t += 0.5f;
                if (traffic.Count < 2) return;
                gaveWay |= eastbound.Hold == BoatHold.GivingWay;
                northHeld |= northbound.Hold != BoatHold.None;
                least = Math.Min(least, Vector2.Distance(eastbound.Position, northbound.Position));
                if (eastAtCentre < 0f && eastbound.Position.X >= 0f) eastAtCentre = t;
                if (northAtCentre < 0f && northbound.Position.Y >= 0f) northAtCentre = t;
            });

            Assert.That(gaveWay, Is.True, "the eastbound gave way");
            Assert.That(northHeld, Is.False, "the northbound stood on");
            Assert.That(northAtCentre, Is.GreaterThan(0f));
            Assert.That(eastAtCentre, Is.GreaterThan(northAtCentre), "it crossed behind");
            Assert.That(least, Is.GreaterThan(launch.LengthM), "they never came close");
            Assert.That(traffic.Count, Is.Zero);
        }

        // ------------------------------------------------------------------ saving and determinism

        [Test]
        public void LaneWidthsStandingAsideAndStandOffTimeAreSaved()
        {
            (WaterwayNetwork net, int a, int b) = Straight(300f);
            var traffic = new BoatTraffic(net);
            Boat boat = traffic.Spawn(Type("container-feeder"), a, b, "test");
            Assert.That(boat.Widths, Is.EqualTo(new[] { 300f }));
            boat.Lateral = 12.5f;
            boat.HeldSeconds = 42f;

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) traffic.Write(w);
                bytes = ms.ToArray();
            }

            var loaded = new BoatTraffic(net);
            using (var r = new BinaryReader(new MemoryStream(bytes))) loaded.Read(r, out int dropped);
            Boat back = loaded.Get(boat.Id);
            Assert.That(back.Widths, Is.EqualTo(new[] { 300f }));
            Assert.That(back.Lateral, Is.EqualTo(12.5f));
            Assert.That(back.HeldSeconds, Is.EqualTo(42f));
            Assert.That(back.Position, Is.EqualTo(boat.Position));
        }

        [Test]
        public void ASaveFromBeforeLoadsWithNoLaneWidths()
        {
            // Format 1, as the game wrote it before #955: one boat, two points, no gates.
            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms))
                {
                    w.Write(1);            // format
                    w.Write(2);            // next id
                    w.Write(1);            // boats
                    w.Write(1);
                    w.Write("motor-launch");
                    w.Write("test");
                    w.Write(0L);
                    w.Write((byte)BoatState.Sailing);
                    w.Write(100f);         // along
                    w.Write(5f);           // speed
                    w.Write(-1);
                    w.Write(0f);
                    w.Write(20f);
                    w.Write(2);            // points: x, y, limit
                    w.Write(0f); w.Write(0f); w.Write(float.PositiveInfinity);
                    w.Write(1000f); w.Write(0f); w.Write(float.PositiveInfinity);
                    w.Write(0);            // gates
                    w.Write(0);            // next gate
                }

                bytes = ms.ToArray();
            }

            var traffic = new BoatTraffic(Straight(300f).net);
            using (var r = new BinaryReader(new MemoryStream(bytes))) traffic.Read(r, out int dropped);
            Boat boat = traffic.Get(1);
            Assert.That(boat, Is.Not.Null);
            Assert.That(boat.Widths.Count, Is.EqualTo(1));
            Assert.That(float.IsPositiveInfinity(boat.Widths[0]), Is.True);
            Assert.That(boat.Lateral, Is.Zero);
            Assert.That(boat.Position, Is.EqualTo(new Vector2(100f, 0f)));
            traffic.Step(0.5f);
            Assert.That(boat.Along, Is.GreaterThan(100f));
        }

        [Test]
        public void ASaveClaimingMoreLaneWidthsThanItHoldsIsRefused()
        {
            (WaterwayNetwork net, int a, int b) = Straight(300f);
            var traffic = new BoatTraffic(net);
            traffic.Spawn(Type("motor-launch"), a, b, "test");
            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) traffic.Write(w);
                bytes = ms.ToArray();
            }

            // The widths' count is the first thing after the boats: claim two thousand million.
            int at = bytes.Length - (4 + 4 + 4 + 4 + 1 + 4 * 4 + 4 + 1 + 4 + 4);   // count, one width, aside, stand-off, hold, the line and its two rates and the steer, leader, held, the two clocks
            Assert.That(BitConverter.ToInt32(bytes, at), Is.EqualTo(1), "the count found");
            BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, at);
            var loaded = new BoatTraffic(net);
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                Assert.Throws<InvalidDataException>(() => loaded.Read(r, out _));
            }
        }

        static List<Vector2> Busy()
        {
            // A wide lane with boats both ways, and a crossing lane: the same start gives the same end.
            var net = new WaterwayNetwork();
            int a = net.AddNode(new Vector2(0f, 0f), 10f);
            int b = net.AddNode(new Vector2(3000f, 0f), 10f);
            int s = net.AddNode(new Vector2(1500f, -1500f), 10f);
            int n = net.AddNode(new Vector2(1500f, 1500f), 10f);
            net.AddLane(a, b, WaterwayKind.River, 200f, 10f);
            net.AddLane(s, n, WaterwayKind.River, 200f, 10f);
            var traffic = new BoatTraffic(net);
            string[] types = { "motor-launch", "sailing-yacht", "river-barge", "fishing-trawler", "harbour-tug" };
            var spawns = new List<(int, int, string)>();
            for (int k = 0; k < 12; k++)
            {
                spawns.Add(k % 3 == 0 ? (s, n, types[k % types.Length]) : k % 3 == 1 ? (a, b, types[k % types.Length]) : (b, a, types[k % types.Length]));
            }

            foreach ((int from, int to, string type) in spawns) traffic.Spawn(BoatTypes.Get(type), from, to, "test");
            Run(traffic, 300f);
            var at = new List<Vector2>();
            foreach (Boat boat in traffic.Boats) at.Add(boat.Position);
            return at;
        }

        [Test]
        public void TheSameStartGivesTheSameBoatsEverywhere()
        {
            List<Vector2> first = Busy(), second = Busy();
            Assert.That(second, Is.EqualTo(first));
        }

        // ------------------------------------------------------------------ cost

        [Test]
        public void TwoThousandBoatsCostLittleEachTick()
        {
            // The open water of a 4 km map, 2 000 boats between random places.
            static float Depth(float x, float z) => x >= -1000f ? 3.5f + (x + 1000f) / 50f : 0f;
            WaterwayNetwork net = WaterwayBuilder.Build(new Vector2(-2000f, -2000f), new Vector2(2000f, 2000f), Depth);
            var traffic = new BoatTraffic(net);
            var random = new Random(955);
            string[] types = { "motor-launch", "sailing-yacht", "fishing-trawler", "harbour-tug", "river-barge" };
            // A hundred routes, twenty boats spread along each (routing every boat would take longer than the test).
            while (traffic.Count < traffic.MaxBoats)
            {
                var from = new Vector2(-900f + (float)random.NextDouble() * 2800f, -1900f + (float)random.NextDouble() * 3800f);
                var to = new Vector2(-900f + (float)random.NextDouble() * 2800f, -1900f + (float)random.NextDouble() * 3800f);
                BoatType type = BoatTypes.Get(types[random.Next(types.Length)]);
                WaterwayRoute route = net.FindRoute(from, to, type.Fit, traffic);
                if (route == null) continue;
                for (int k = 0; k < 20 && traffic.Count < traffic.MaxBoats; k++)
                {
                    Boat boat = traffic.SpawnOnRoute(type, route, "test");
                    boat.Along = (float)random.NextDouble() * boat.Length;
                    boat.Speed = type.SpeedMs * 0.5f;
                }
            }

            double Time(int ticks)
            {
                var watch = Stopwatch.StartNew();
                for (int k = 0; k < ticks; k++) traffic.Step(1f / 30f);
                watch.Stop();
                return watch.Elapsed.TotalMilliseconds / ticks;
            }

            traffic.Spacing.Rules.Enabled = false;
            Time(10);
            double without = Time(30);
            traffic.Spacing.Rules.Enabled = true;
            Time(10);
            double with = Time(60);
            TestContext.Out.WriteLine($"#955: {traffic.Count} boats, {with:F2} ms a tick keeping clear, {without:F2} ms without");
            Assert.That(with, Is.LessThan(50.0), "far less than every pair of boats");
        }
    }
}
