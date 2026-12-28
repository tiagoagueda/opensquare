using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Direct-current links (issue #1756): a cable with a converter station at each end, a transfer set from surplus to
    /// shortage. Runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class DirectCurrentTests
    {
        const long MW = 1_000_000;

        /// <summary>Two grids, A and B, each a node of its own, and a link of the catalogue's types between them.</summary>
        sealed class Link
        {
            public readonly UtilityGraph Graph = new UtilityGraph(UtilityKind.Power);
            public readonly int A, B;
            public readonly ConverterState[] States;

            public Link(string station = "power.converter_vsc", string cable = "power.dc_320_cable", long metres = 50_000, Action<Link> more = null)
            {
                A = Graph.AddNode(0);
                B = Graph.AddNode(0);
                LineType type = UtilityCatalog.Line(cable);
                int a = Graph.AddNode(0), joint = Graph.AddNode(0), b = Graph.AddNode(0);
                // In two pieces, the second laid the other way round.
                First = Graph.AddLine(a, joint, type.Capacity, metres / 2, type.LossMmPerKmAtCapacity);
                Second = Graph.AddLine(b, joint, type.Capacity, metres - metres / 2, type.LossMmPerKmAtCapacity);
                more?.Invoke(this);
                States = DirectCurrent.Join(Graph, new[] { Station(station, A, a), Station(station, B, b) });
            }

            public readonly int First, Second;

            public DirectCurrentLink Direct => Graph.Direct[0];

            public int Grid(int node, long watts, long merit)
            {
                int s = Graph.AddSource(node, watts);
                Graph.SetMerit(s, merit);
                Graph.SetOutside(s);
                return s;
            }

            public int Plant(int node, long watts, long merit)
            {
                int s = Graph.AddSource(node, watts);
                Graph.SetMerit(s, merit);
                return s;
            }
        }

        static DirectCurrentStation Station(string id, int grid, int cable)
        {
            FacilityType f = UtilityCatalog.Facility(id);
            return new DirectCurrentStation { GridNode = grid, CableNode = cable, Capacity = f.Capacity, LossPpm = f.LossPpm, LineCommutated = f.LineCommutated };
        }

        [Test]
        public void ItBringsPowerWhereThereIsNoneAndTheSendingSideGivesTheLosses()
        {
            var link = new Link();
            int grid = link.Grid(link.A, 1_500 * MW, 8_000);
            int town = link.Graph.AddConsumer(link.B, 500 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);

            Assert.That(link.States, Is.All.EqualTo(ConverterState.Linked));
            Assert.That(r.Consumer[town], Is.EqualTo(PowerService.On));
            DirectCurrentFlow flow = r.Direct[0];
            Assert.That(flow.Delivered, Is.EqualTo(500 * MW), "positive: from A to B");
            Assert.That(flow.Loss, Is.EqualTo(link.Direct.LossSending(flow.Sent)).Within(1_000));
            Assert.That(flow.Loss, Is.GreaterThan(9 * MW), "0.9 % in each station, and the cable's");
            Assert.That(r.SourceOutput[grid], Is.EqualTo(flow.Sent), "what the grid gives: what arrives and the losses");
            Assert.That(r.LinkFlow[link.First], Is.EqualTo(flow.Sent), "the cable's own pieces show it");
            Assert.That(r.LinkFlow[link.Second], Is.EqualTo(-flow.Sent), "by the way each was laid");
            Assert.That(r.Direct[0].PriceA, Is.EqualTo(8_000));
            Assert.That(r.Direct[0].PriceB, Is.EqualTo(-1), "nothing runs there");
        }

        [Test]
        public void ItNeverCarriesMoreThanItsRatingAndNeverTrips()
        {
            var link = new Link();
            link.Grid(link.A, 3_000 * MW, 8_000);
            for (int i = 0; i < 12; i++) link.Graph.AddConsumer(link.B, 100 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);

            Assert.That(r.LinkTripped, Is.All.False);
            Assert.That(r.Direct[0].Sent, Is.LessThanOrEqualTo(1_000 * MW));
            Assert.That(r.Consumer.Count(c => c == PowerService.On), Is.EqualTo(9), "979 MW arrive of 1,000 sent: nine of the twelve");
            Assert.That(r.Consumer.Count(c => c == PowerService.Shed), Is.EqualTo(3), "a shortage, not a line that tripped");
        }

        [Test]
        public void ItClosesNoLoopWithTheLineBesideIt()
        {
            // An alternating-current line of 300 MW joins the two sides as well: the flow does not divide between the two
            // of itself, and nothing trips.
            int line = -1;
            var link = new Link(more: l => line = l.Graph.AddLine(l.A, l.B, 300 * MW, 50_000, 60));
            link.Grid(link.A, 3_000 * MW, 8_000);
            int town = link.Graph.AddConsumer(link.B, 200 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[town], Is.EqualTo(PowerService.On));
            Assert.That(r.LinkFlow[line], Is.EqualTo(200 * MW));
            Assert.That(r.Direct[0].Delivered, Is.Zero, "the line serves it alone, with nothing lost in a station");

            int more = link.Graph.AddConsumer(link.B, 500 * MW);
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[more], Is.EqualTo(PowerService.On));
            Assert.That(r.LinkTripped, Is.All.False);
            Assert.That(r.LinkFlow[line], Is.EqualTo(300 * MW));
            Assert.That(r.Direct[0].Delivered, Is.EqualTo(400 * MW), "the link brings what the line cannot");
        }

        [Test]
        public void CheaperPowerCrossesOnlyWhenTheDifferencePaysForTheLosses()
        {
            var link = new Link();
            int cheap = link.Plant(link.A, 800 * MW, 5_000);
            int dear = link.Plant(link.B, 800 * MW, 6_000);
            link.Graph.AddConsumer(link.A, 300 * MW);
            link.Graph.AddConsumer(link.B, 400 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Direct[0].Delivered, Is.EqualTo(400 * MW));
            Assert.That(r.SourceOutput[cheap], Is.EqualTo(300 * MW + r.Direct[0].Sent));
            Assert.That(r.SourceOutput[dear], Is.Zero);

            link.Graph.SetMerit(dear, 5_050);   // one per cent dearer: less than the link loses
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Direct[0].Delivered, Is.Zero);
            Assert.That(r.SourceOutput[dear], Is.EqualTo(400 * MW));
        }

        [Test]
        public void ASideServesItselfBeforeItSends()
        {
            var link = new Link();
            link.Plant(link.A, 500 * MW, 5_000);
            int own = link.Graph.AddConsumer(link.A, 400 * MW);
            link.Graph.AddConsumer(link.B, 300 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[own], Is.EqualTo(PowerService.On));
            Assert.That(r.Consumer[1], Is.EqualTo(PowerService.Shed), "100 MW to spare do not serve 300");
        }

        [Test]
        public void LineCommutatedStationsNeedALiveGridAtBothEnds()
        {
            PowerResult Solve(string station, string cable, bool plantAtB)
            {
                var link = new Link(station, cable);
                link.Grid(link.A, 1_500 * MW, 8_000);
                if (plantAtB) link.Plant(link.B, 50 * MW, 1_000);
                link.Graph.AddConsumer(link.B, 500 * MW);
                return PowerSolver.Solve(link.Graph);
            }

            Assert.That(Solve("power.converter_lcc", "power.dc_270_cable", false).Consumer[0], Is.Not.EqualTo(PowerService.On), "it cannot start a dead grid");
            PowerResult live = Solve("power.converter_lcc", "power.dc_270_cable", true);
            Assert.That(live.Consumer[0], Is.EqualTo(PowerService.On));
            Assert.That(live.Direct[0].Delivered, Is.EqualTo(450 * MW));
            Assert.That(Solve("power.converter_vsc", "power.dc_320_cable", false).Consumer[0], Is.EqualTo(PowerService.On), "voltage-source converters can");
        }

        [Test]
        public void ACableCarriesNothingWithoutAStationAtEachEnd()
        {
            var g = new UtilityGraph(UtilityKind.Power);
            LineType type = UtilityCatalog.Line("power.dc_320_cable");
            int[] grid = { g.AddNode(0), g.AddNode(0), g.AddNode(0) }, end = { g.AddNode(0), g.AddNode(0), g.AddNode(0) };
            g.AddLine(end[0], end[1], type.Capacity, 1_000, type.LossMmPerKmAtCapacity);
            Assert.That(DirectCurrent.Join(g, new[] { Station("power.converter_vsc", grid[0], end[0]) }), Is.EqualTo(new[] { ConverterState.NoFarStation }));
            Assert.That(g.Direct, Is.Empty);

            // A third station on the same cable: the two at its ends have it.
            g.AddLine(end[1], end[2], type.Capacity, 1_000, type.LossMmPerKmAtCapacity);
            ConverterState[] states = DirectCurrent.Join(g, Enumerable.Range(0, 3).Select(i => Station("power.converter_vsc", grid[i], end[i])).ToArray());
            Assert.That(states, Is.EqualTo(new[] { ConverterState.Linked, ConverterState.CableTaken, ConverterState.Linked }));
            Assert.That(g.Direct.Count, Is.EqualTo(1));
            Assert.That(g.Links[g.Direct[0].Link].LengthM, Is.EqualTo(2_000));
        }

        [Test]
        public void TwoCablesSideBySideAreTwoLinks()
        {
            // Two cables through one tunnel meet at its entrances, where a cable goes on to each of two stations.
            var g = new UtilityGraph(UtilityKind.Power);
            LineType type = UtilityCatalog.Line("power.dc_320_cable");
            void Cable(int from, int to, long metres) => g.AddLine(from, to, type.Capacity, metres, type.LossMmPerKmAtCapacity);
            int west = g.AddNode(0), east = g.AddNode(0);
            Cable(west, east, 50_000);
            var stations = new List<DirectCurrentStation>();
            for (int i = 0; i < 4; i++)
            {
                int end = g.AddNode(0);
                Cable(i % 2 == 0 ? west : east, end, 500 + 100 * i);
                stations.Add(Station("power.converter_vsc", g.AddNode(0), end));
            }

            int before = g.Links.Count;
            ConverterState[] one = DirectCurrent.Join(g, stations);
            Assert.That(one.Count(s => s == ConverterState.Linked), Is.EqualTo(2), "one cable, one link");
            Assert.That(one.Count(s => s == ConverterState.CableTaken), Is.EqualTo(2));
            g.Links.RemoveRange(before, g.Links.Count - before);
            g.Direct.Clear();

            Cable(west, east, 50_000);   // the second cable
            Assert.That(DirectCurrent.Join(g, stations), Is.All.EqualTo(ConverterState.Linked));
            Assert.That(g.Direct.Count, Is.EqualTo(2));
            Assert.That(g.Direct.SelectMany(d => d.Cables), Is.Unique, "each has a cable of its own");
            foreach (DirectCurrentLink d in g.Direct)
            {
                Assert.That(d.Capacity, Is.EqualTo(1_000 * MW));
                Assert.That(d.StationA % 2, Is.Not.EqualTo(d.StationB % 2), "from one side to the other");
            }
        }

        [Test]
        public void TwoNationalGridsTradeWhatRoomIsLeft()
        {
            var link = new Link();
            int cheap = link.Grid(link.A, 1_500 * MW, 7_800), dear = link.Grid(link.B, 1_500 * MW, 8_200);
            int town = link.Graph.AddConsumer(link.B, 100 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[town], Is.EqualTo(PowerService.On));
            Assert.That(r.Direct[0].Sent, Is.EqualTo(1_000 * MW).Within(1_000));
            Assert.That(r.SourceOutput[dear], Is.Zero);
            Assert.That(-r.SourceTransit[dear], Is.EqualTo(r.Direct[0].Delivered - 100 * MW), "the rest goes into the dearer grid");
            Assert.That(r.SourceOutput[cheap] + r.SourceTransit[cheap], Is.EqualTo(r.Direct[0].Sent));
            Assert.That(r.SourceOutput[cheap], Is.InRange(100 * MW, 105 * MW), "only the town's own power is bought by the city");

            // A difference smaller than the losses: neither trades.
            link.Graph.SetMerit(dear, 7_850);
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Direct[0].Delivered, Is.Zero);
            Assert.That(r.SourceOutput[dear], Is.EqualTo(100 * MW));
        }

        [Test]
        public void ItEarnsTheDifferenceInPriceNetOfItsLosses()
        {
            var flow = new DirectCurrentFlow { Sent = 1_000 * MW, Delivered = 980 * MW, PriceA = 7_800, PriceB = 8_200 };
            Assert.That(DirectCurrent.RentCentsPerHour(flow, 8_000), Is.EqualTo(980 * 8_200 - 1_000 * 7_800));
            flow.Delivered = -flow.Delivered;
            Assert.That(DirectCurrent.RentCentsPerHour(flow, 8_000), Is.Zero, "the dear way: it earns nothing, and pays nothing");
            flow.PriceA = -1;
            Assert.That(DirectCurrent.RentCentsPerHour(flow, 9_000), Is.EqualTo(980 * 9_000 - 1_000 * 8_200), "a side with no price counts at the bulk price");
            Assert.That(DirectCurrent.RentCentsPerHour(default, 8_000), Is.Zero);
        }

        // Loss factors the operators of real links publish or publications give for them (docs/RULESETS.md "Direct-current links").
        [TestCase("power.converter_lcc", "power.dc_270_cable", 250_000, 3.0, TestName = "LossesOfA250KmLinkComeNearTheOnePublished")]
        [TestCase("power.converter_lcc", "power.dc_270_cable", 70_000, 2.313, TestName = "LossesOfA70KmLinkComeNearTheOnePublished")]
        public void ItsLossesComeNearARealLinks(string station, string cable, int metres, double published)
        {
            DirectCurrentLink link = new Link(station, cable, metres).Direct;
            double percent = 100.0 * link.LossSending(link.Capacity) / link.Capacity;
            Assert.That(percent, Is.EqualTo(published).Within(0.6));
            Assert.That(link.LossSending(link.Capacity / 2), Is.LessThan(link.LossSending(link.Capacity) / 2), "less than half at half load");
        }

        [Test]
        public void TheTypesHaveTheirYearsAndJoinOnlyTheirOwn()
        {
            foreach ((string cable, string station, string landing, int year) in new[]
                     {
                         ("power.dc_270_cable", "power.converter_lcc", "power.dc_270_landing", 1986),
                         ("power.dc_320_cable", "power.converter_vsc", "power.dc_320_landing", 2015),
                     })
            {
                LineType line = UtilityCatalog.Line(cable);
                FacilityType converter = UtilityCatalog.Facility(station), edge = UtilityCatalog.Facility(landing);
                Assert.That(line.Rating, Is.EqualTo(converter.LowRating).And.EqualTo(edge.Rating));
                Assert.That(UtilityCatalog.IsDirectCurrent(line.Rating), Is.True);
                Assert.That(UtilityCatalog.IsDirectCurrent(converter.Rating), Is.False);
                Assert.That(UtilityCatalog.Lines.Count(l => l.Rating == line.Rating && l.Kind == UtilityKind.Power && !l.DirectCurrent), Is.Zero, "no line of alternating current shares its joints");
                Assert.That(UtilityCatalog.Available(line, year - 1), Is.False);
                Assert.That(UtilityCatalog.Available(line, year), Is.True);
                Assert.That(UtilityCatalog.Available(converter, year - 1), Is.False);
                Assert.That(UtilityCatalog.Available(converter, year), Is.True);
                Assert.That(UtilityCatalog.Available(edge, year - 1), Is.False);
                Assert.That(line.CostCentsPerKm, Is.GreaterThan(0));
                Assert.That(converter.CostCents, Is.GreaterThan(0));
            }
        }

        [Test]
        public void ALineOfAlternatingCurrentBecomesNoCableOfDirectCurrent()
        {
            LineType direct = UtilityCatalog.Line("power.dc_320_cable");
            foreach (LineType l in UtilityCatalog.Lines.Where(l => l.Kind == UtilityKind.Power && !l.DirectCurrent))
            {
                Assert.That(LineTypeChanges.MayBecome(l, direct), Is.False, l.Id);
                Assert.That(LineTypeChanges.MayBecome(direct, l), Is.False, l.Id);
            }
        }

        [Test]
        public void EachGridHasAPriceOfItsOwnNearTheBulkOne()
        {
            RoadCostRules prices = RoadCostRules.Current;
            long bulk = PowerPlants.ImportMeritCentsPerMwh(prices);
            var all = new HashSet<long>();
            for (byte n = 0; n < 100; n++)
            {
                foreach (bool beyond in new[] { false, true })
                {
                    long price = UtilityTrade.GridCentsPerMwh(n, beyond, prices);
                    Assert.That(price, Is.EqualTo(bulk).Within(bulk * 5 / 100));
                    Assert.That(price, Is.EqualTo(UtilityTrade.GridCentsPerMwh(n, beyond, prices)));
                    all.Add(price);
                }
            }

            Assert.That(all.Count, Is.GreaterThan(10));
        }
    }
}
