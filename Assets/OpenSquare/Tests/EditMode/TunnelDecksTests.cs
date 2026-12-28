using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Two-deck tunnels in the lanes and routes, and a tunnel's wishes in a saved request (#1679).</summary>
    public class TunnelDecksTests
    {
        const float MaxGrade = 0.05f, Limit = 70f;

        static CrossSection Motorway() => RoadPresets.Get(RoadPresets.Motorway).Clone();

        static TunnelSection Bores() =>
            TunnelProfiles.DoubleDeck(new RoadTunnelNeeds { Lanes = 4, LaneWidth = 3.5f, Clearance = 4.7f, Divided = true }, TunnelShape.Circular, new TunnelRules());

        static DeckRuns Runs(CrossSection road, params (float, float)[] pieces)
        {
            Assert.That(TunnelDecks.TryCarriageways(road, out Carriageways c), Is.True);
            return TunnelDecks.Runs(pieces, Bores().DeckRise, c, TunnelDecks.SpeedKmh(road, Limit), MaxGrade);
        }

        /// <summary>An approach, a two-deck tunnel in two segments and an approach beyond, all in line.</summary>
        static NetworkInput Road(CrossSection road, float half = 1_000f)
        {
            float[] x = { -300f, 0f, half, 2f * half, 2f * half + 300f };
            var input = new NetworkInput();
            foreach (float at in x) input.Nodes.Add(new NetworkInput.Node { Position = new float3(at, 0f, 0f) });
            DeckRuns runs = Runs(road, (half, 0f), (half, 0f));
            for (int i = 0; i < 4; i++)
            {
                bool tunnel = i == 1 || i == 2;
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)i + 1, Start = i, End = i + 1, Section = road, Tunnel = tunnel,
                    Curve = Bezier3.Line(new float3(x[i], 0f, 0f), new float3(x[i + 1], 0f, 0f)),
                    Decks = tunnel ? DeckLayout.Of(road, Bores(), runs, (i - 1) * half, half) : null,
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static IEnumerable<NetLane> Driving(LaneNetwork net, int segment, LaneDirection way) =>
            net.Lanes.Where(l => l.Segment == segment && l.Type == LaneType.Driving && l.Direction == way);

        static float3 At(in NetLane lane, float t) => lane.PieceAt(t, out float u).Position(u);

        [Test]
        public void TheBackwardLanesRunOverTheForwardOnes()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            float rise = Bores().DeckRise;
            // Where the two segments meet, in the middle of the tunnel.
            float3[] lower = Driving(net, 1, LaneDirection.Forward).Select(l => At(l, 1f)).ToArray();
            float3[] upper = Driving(net, 1, LaneDirection.Backward).Select(l => At(l, 0f)).ToArray();
            Assert.That(lower.Length, Is.GreaterThan(1));
            Assert.That(lower.Select(p => p.y), Is.All.EqualTo(0f).Within(1e-3));
            Assert.That(upper.Select(p => p.y), Is.All.EqualTo(rise).Within(1e-3));
            Assert.That(lower.Average(p => p.z), Is.EqualTo(0f).Within(0.01f), "both on the tunnel's axis");
            Assert.That(upper.Average(p => p.z), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void AtTheMouthsTheyAreSideBySideWithNoStep()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            foreach (NetLane lane in Driving(net, 1, LaneDirection.Forward).Concat(Driving(net, 1, LaneDirection.Backward)))
            {
                bool back = lane.Direction == LaneDirection.Backward;
                NetLane outside = net.Lanes.Single(l => l.Segment == 0 && l.Index == lane.Index && !l.Pocket);
                float3 mouth = At(lane, back ? 1f : 0f), approach = At(outside, back ? 0f : 1f);
                Assert.That(mouth.y, Is.EqualTo(0f).Within(1e-3));
                Assert.That(mouth.z, Is.EqualTo(approach.z).Within(1e-2));
                Assert.That(lane.Curve.Position(back ? 1f : 0f).z, Is.EqualTo(mouth.z).Within(1e-3), "the short curve ends where the path does");

                float3 before = At(lane, 0f);
                for (int i = 1; i <= 400; i++)
                {
                    float3 p = At(lane, i / 400f);
                    float run = math.distance(p.xz, before.xz);
                    Assert.That(run, Is.InRange(1.5f, 3.5f), "no jump");
                    Assert.That(math.abs(p.y - before.y) / run, Is.LessThan(MaxGrade), "no ramp steeper than the tunnel may be");
                    before = p;
                }
            }
        }

        [Test]
        public void TheUpperCarriagewayIsClearBeforeItMovesOver()
        {
            CrossSection road = Motorway();
            DeckLayout decks = DeckLayout.Of(road, Bores(), Runs(road, (2_000f, 0f)), 0f, 2_000f);
            for (float s = 0f; s <= 2_000f; s += 5f)
            {
                decks.ShiftAt(true, s, out float side, out float up);
                decks.ShiftAt(false, s, out float below, out float down);
                Assert.That(down, Is.Zero);
                if (side != 0f || below != 0f) Assert.That(up, Is.EqualTo(decks.Rise).Within(1e-3), "at " + s);
            }
        }

        [Test]
        public void TrafficFollowsTheDecksAndCrossesNothingInside()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(net).Network;
            foreach (NetLane lane in Driving(net, 2, LaneDirection.Backward))
            {
                Lane drives = traffic.Lanes.Single(l => l.RoadId == (long)lane.Key);
                Assert.That(drives.Path.PointAt(drives.Length).y, Is.EqualTo(Bores().DeckRise).Within(0.01f));
                Assert.That(drives.Path.PointAt(0f).y, Is.EqualTo(0f).Within(0.01f));
            }

            NetJunction inside = net.Junctions.Single(j => j.Node == 2);
            for (int t = inside.TurnStart; t < inside.TurnStart + inside.TurnCount; t++)
            {
                NetTurn turn = net.Turns[t];
                Assert.That(math.abs(turn.Curve.A.y - turn.Curve.D.y), Is.LessThan(0.05f), "nothing turns from deck to deck");
                for (int c = turn.ConflictStart; c < turn.ConflictStart + turn.ConflictCount; c++)
                {
                    Assert.That(math.abs(net.Turns[net.Conflicts[c]].Curve.A.y - turn.Curve.A.y), Is.LessThan(1f), "a carriageway does not give way to the one below");
                }
            }
        }

        [Test]
        public void PickingFromAboveFindsTheUpperDeck()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            NetLane upper = Driving(net, 1, LaneDirection.Backward).First();
            float3 p = At(upper, 0.1f);
            int found = net.NearestLane(p + new float3(0f, 50f, 0f), VehicleMask.Car, out float t);
            Assert.That(net.Lanes[found].Direction, Is.EqualTo(LaneDirection.Backward));
            Assert.That(math.distance(At(net.Lanes[found], t).xz, p.xz), Is.LessThan(2f));
        }

        [Test]
        public void LorriesAndBusesGoRound()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            foreach (NetLane lane in Driving(net, 1, LaneDirection.Forward))
            {
                Assert.That(lane.Allowed & (VehicleMask.Lorry | VehicleMask.Bus), Is.EqualTo(VehicleMask.None));
                Assert.That(lane.Allowed & VehicleMask.Car, Is.EqualTo(VehicleMask.Car));
            }

            TrafficNetwork traffic = TrafficNetworkAdapter.Build(net).Network;
            int Of(int segment) => traffic.Lanes.First(l => l.RoadId == (long)Driving(net, segment, LaneDirection.Forward).First().Key).Id;
            var finder = new Pathfinder(traffic);
            Assert.That(finder.Find(TravelMode.Car, 20f, Of(0), 10f, Of(3), 100f, null, null, VehicleClasses.Car), Is.Not.Null, "cars drive through");
            Assert.That(finder.Find(TravelMode.Car, 20f, Of(0), 10f, Of(3), 100f, null, null, VehicleClasses.Lorry), Is.Null, "a lorry has no other way here");
            Assert.That(finder.Find(TravelMode.Bus, 20f, Of(0), 10f, Of(3), 100f), Is.Null, "nor has a bus");
        }

        [Test]
        public void FireEnginesGoRoundThoughTheyDriveAsCars()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(Motorway()));
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(net).Network;
            Lane Of(int segment) => traffic.Lanes.First(l => l.RoadId == (long)Driving(net, segment, LaneDirection.Forward).First().Key);
            Assert.That(Of(1).MaxHeight, Is.EqualTo(Bores().HeightLimit));
            Assert.That(Of(1).FitsTall, Is.False);
            Assert.That(Of(0).FitsTall, Is.True, "no limit outside");
            var finder = new Pathfinder(traffic);
            Assert.That(finder.Find(TravelMode.Car, 20f, Of(0).Id, 10f, Of(3).Id, 100f, null, lane => lane.FitsTall), Is.Null, "no other way here");
        }

        [Test]
        public void AHeightLimitKeepsOutWhatIsTaller()
        {
            const VehicleMask all = VehicleMask.RoadVehicles;
            Assert.That(TunnelDecks.AllowedUnder(all, 0f), Is.EqualTo(all));
            Assert.That(TunnelDecks.AllowedUnder(all, 4.2f), Is.EqualTo(all));
            Assert.That(TunnelDecks.AllowedUnder(all, 3.5f), Is.EqualTo(all & ~VehicleMask.Lorry));
            Assert.That(TunnelDecks.AllowedUnder(all, 2.8f), Is.EqualTo(all & ~VehicleMask.Lorry & ~VehicleMask.Bus));
            Assert.That(TunnelDecks.HeightLine(0f), Is.Null);
            Assert.That(TunnelDecks.HeightLine(2.8f), Does.Contain("2.8").And.Contain("lorries").And.Contain("buses"));
        }

        [Test]
        public void ATunnelWithNoRoomForItsRampsIsRefused()
        {
            CrossSection road = Motorway();
            string Why(params (float, float)[] pieces) => TunnelDecks.Problem(road, Bores(), pieces, new GradeLimits(MaxGrade), Limit);
            Assert.That(Why((5_000f, 0f)), Is.Null);
            Assert.That(Why((300f, 0f)), Does.StartWith("Too short or too steep"));
            // Down from both mouths, as under a river, leaves the most room; uphill from the start at the limit leaves none.
            Assert.That(Runs(road, (1_000f, -0.045f), (1_000f, 0.045f)).Needed, Is.EqualTo(Runs(road, (2_000f, 0f)).Needed).Within(1f));
            Assert.That(Why((1_500f, 0.05f)), Does.StartWith("Too short or too steep"));

            CrossSection bus = RoadPresets.Get(RoadPresets.BusRapidTransitAvenue);
            Assert.That(TunnelDecks.Problem(bus, Bores(), new[] { (5_000f, 0f) }, new GradeLimits(MaxGrade), Limit), Is.EqualTo("Two decks are too low for buses and trams."));
        }

        [Test]
        public void EachDeckIsDrawnWithItsOwnLanes()
        {
            CrossSection road = Motorway();
            DeckLayout decks = DeckLayout.Of(road, Bores(), Runs(road, (2_000f, 0f)), 0f, 2_000f);
            foreach (bool upper in new[] { false, true })
            {
                CrossSection deck = decks.Deck(road, upper, out float offset);
                LaneDirection way = upper ? LaneDirection.Backward : LaneDirection.Forward;
                Assert.That(deck.Lanes.Where(l => l.Type == LaneType.Driving).Select(l => l.Direction), Is.All.EqualTo(way));
                Assert.That(deck.Lanes.Any(l => l.Type == LaneType.Median), Is.False);
                Assert.That(offset, Is.EqualTo(upper ? decks.UpperCentre : decks.LowerCentre).Within(1e-3));
                // Its middle, moved onto the deck, is on the axis and where the lanes are.
                Bezier3[] line = decks.Lines(Bezier3.Line(float3.zero, new float3(2_000f, 0f, 0f)), 0f, 1f, offset, upper);
                Assert.That(line.Length, Is.EqualTo(5));
                Assert.That(math.distance(line[2].Position(0.5f), new float3(1_000f, upper ? decks.Rise : 0f, 0f)), Is.LessThan(0.05f));
            }
        }

        [Test]
        public void ATunnelsWishesComeBackFromASavedRequest()
        {
            var wish = new TunnelWish
            {
                Form = TunnelForm.DoubleDeck, Mooring = TunnelMooring.Pontoons, Fittings = TunnelFittings.ReliefDucts,
                PortalStart = TunnelPortalKind.Hood, HoodStart = 40f, InStreetEnd = true,
            };
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) wish.Write(o);
            bytes.Position = 0;
            using var i = new BinaryReader(bytes);
            Assert.That(TunnelWish.Read(i).Same(wish), Is.True);
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length));
            Assert.That(TunnelWish.Read(i).Same(default), Is.True, "a request from before it was kept ends here: the game picks");
        }
    }
}
