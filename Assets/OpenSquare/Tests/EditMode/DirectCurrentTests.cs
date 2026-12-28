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

            /// <summary>A national grid with its own price; the city pays <see cref="Bulk"/> for it, as at every connection.</summary>
            public int Grid(int node, long watts, long price) => AddGrid(Graph, node, watts, price);

            public int Plant(int node, long watts, long merit)
            {
                int s = Graph.AddSource(node, watts);
                Graph.SetMerit(s, merit);
                return s;
            }
        }

        const long Bulk = 8_000;

        static int AddGrid(UtilityGraph graph, int node, long watts, long price)
        {
            int s = graph.AddSource(node, watts);
            graph.SetMerit(s, Bulk);
            graph.SetOutside(s);
            graph.SetGridPrice(s, price);
            return s;
        }

        /// <summary>Joins grids by links of 50 km, one for each pair of nodes, in the order given.</summary>
        static void JoinGrids(UtilityGraph graph, params (int from, int to)[] links)
        {
            LineType type = UtilityCatalog.Line("power.dc_320_cable");
            var stations = new List<DirectCurrentStation>();
            foreach ((int from, int to) in links)
            {
                int a = graph.AddNode(0), b = graph.AddNode(0);
                graph.AddLine(a, b, type.Capacity, 50_000, type.LossMmPerKmAtCapacity);
                stations.Add(Station("power.converter_vsc", from, a));
                stations.Add(Station("power.converter_vsc", to, b));
            }

            Assert.That(DirectCurrent.Join(graph, stations), Is.All.EqualTo(ConverterState.Linked));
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
            Assert.That(r.SourceOutput[grid] - r.SourceLinkLoss[grid], Is.EqualTo(500 * MW), "the city buys what arrives");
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
            link.Graph.SetGridPrice(dear, 7_850);
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Direct[0].Delivered, Is.Zero);
            Assert.That(r.SourceOutput[dear], Is.EqualTo(100 * MW));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhatPassesThroughAConnectionIsNoneOfTheCitysWhicheverLinkIsBuiltFirst(bool onwardFirst)
        {
            // A cheap grid, a middle one and a dear one: the middle connection takes from the first link and sends over the second.
            var g = new UtilityGraph(UtilityKind.Power);
            int cheapNode = g.AddNode(0), middleNode = g.AddNode(0), dearNode = g.AddNode(0);
            int cheap = AddGrid(g, cheapNode, 1_500 * MW, 7_600), middle = AddGrid(g, middleNode, 1_500 * MW, 8_000), dear = AddGrid(g, dearNode, 1_500 * MW, 8_400);
            g.AddConsumer(middleNode, 100 * MW);
            if (onwardFirst) JoinGrids(g, (middleNode, dearNode), (cheapNode, middleNode));
            else JoinGrids(g, (cheapNode, middleNode), (middleNode, dearNode));

            PowerResult r = PowerSolver.Solve(g);
            DirectCurrentFlow first = r.Direct[onwardFirst ? 1 : 0], onward = r.Direct[onwardFirst ? 0 : 1];
            Assert.That(first.Sent, Is.EqualTo(1_000 * MW).Within(1_000));
            Assert.That(onward.Sent, Is.EqualTo(1_000 * MW).Within(1_000));
            Assert.That(r.SourceOutput[middle], Is.Zero, "nobody here buys from it");
            Assert.That(r.SourceTransit[middle], Is.EqualTo(onward.Sent - (first.Delivered - 100 * MW)));
            Assert.That(r.SourceOutput[dear], Is.Zero);
            Assert.That(-r.SourceTransit[dear], Is.EqualTo(onward.Delivered));
            Assert.That(r.SourceOutput.Sum() - r.SourceLinkLoss.Sum(), Is.EqualTo(100 * MW), "the city buys what it uses, no more");
            Assert.That(r.SourceOutput[cheap] + r.SourceTransit[cheap], Is.EqualTo(first.Sent));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AConnectionTakesInNoMoreThanItCarries(bool swapped)
        {
            var g = new UtilityGraph(UtilityKind.Power);
            int one = g.AddNode(0), two = g.AddNode(0), dearNode = g.AddNode(0);
            AddGrid(g, one, 1_500 * MW, 7_700);
            AddGrid(g, two, 1_500 * MW, 7_700);
            int dear = AddGrid(g, dearNode, 1_500 * MW, 8_300);
            if (swapped) JoinGrids(g, (two, dearNode), (one, dearNode));
            else JoinGrids(g, (one, dearNode), (two, dearNode));
            PowerResult r = PowerSolver.Solve(g);
            Assert.That(-r.SourceTransit[dear], Is.EqualTo(1_500 * MW), "two links could bring it 1,950");
            Assert.That(r.Direct.Sum(d => d.Delivered), Is.EqualTo(1_500 * MW));
        }

        [Test]
        public void ATransformerOverloadedBehindALinkTripsAloneAndTheRestKeepsItsPower()
        {
            var link = new Link();
            link.Grid(link.A, 1_500 * MW, Bulk);
            int small = link.Graph.AddNode(0), large = link.Graph.AddNode(0);
            int weak = link.Graph.AddTransformer(link.B, small, 20 * MW), strong = link.Graph.AddTransformer(link.B, large, 100 * MW);
            for (int i = 0; i < 3; i++) link.Graph.AddConsumer(small, 10 * MW);
            for (int i = 0; i < 5; i++) link.Graph.AddConsumer(large, 10 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.LinkTripped[weak], Is.True);
            Assert.That(r.LinkTripped[strong], Is.False);
            Assert.That(r.Consumer.Take(3), Is.All.EqualTo(PowerService.Tripped));
            Assert.That(r.Consumer.Skip(3), Is.All.EqualTo(PowerService.On), "the link had room: nothing else is cut");
        }

        [Test]
        public void ARestSmallerThanTheLossesIsAShortageAndTheSolverSettles()
        {
            // The grid could give what the town wants but not the losses as well.
            for (long spare = 0; spare <= 30; spare++)
            {
                var link = new Link();
                link.Grid(link.A, 500 * MW + spare * MW / 2, Bulk);
                for (int i = 0; i < 10; i++) link.Graph.AddConsumer(link.B, 50 * MW);
                PowerResult r = PowerSolver.Solve(link.Graph);
                Assert.That(r.LinkTripped, Is.All.False);
                Assert.That(r.Consumer.Count(c => c == PowerService.On), Is.GreaterThanOrEqualTo(9), $"{spare}");
            }
        }

        [Test]
        public void AShortageElsewhereStopsNoTrade()
        {
            var link = new Link();
            link.Grid(link.A, 1_500 * MW, 7_800);
            link.Grid(link.B, 1_500 * MW, 8_200);
            int island = link.Graph.AddNode(0);
            link.Plant(island, 10 * MW, 5_000);
            int dark = link.Graph.AddConsumer(island, 20 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[dark], Is.EqualTo(PowerService.Shed));
            Assert.That(r.Direct[0].Sent, Is.EqualTo(1_000 * MW).Within(1_000));
        }

        [Test]
        public void ALinkIntoASideWithACheapPlantIsNotPricedByThatPlant()
        {
            var link = new Link();
            link.Grid(link.A, 1_500 * MW, 7_800);
            int wind = link.Plant(link.B, 100 * MW, 0);
            int town = link.Graph.AddConsumer(link.B, 500 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.SourceOutput[wind], Is.EqualTo(100 * MW));
            Assert.That(r.Direct[0].Delivered, Is.EqualTo(400 * MW));
            Assert.That(r.Direct[0].PriceB, Is.EqualTo(-1), "the wind gives all it can: the next megawatt-hour is the link's");
            Assert.That(DirectCurrent.RentCentsPerHour(r.Direct[0], Bulk), Is.GreaterThan(0));

            // The link full, a dearer plant makes up the rest and sets the price.
            link.Plant(link.B, 900 * MW, 9_000);
            link.Graph.AddConsumer(link.B, 800 * MW);
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.Consumer[town], Is.EqualTo(PowerService.On));
            Assert.That(r.Direct[0].PriceB, Is.EqualTo(9_000));
        }

        [Test]
        public void TheCityNeverPaysMoreBecauseTheGridBeyondIsCheaper()
        {
            // The grid beyond costs 7,600 there, some 7,760 once across; the city pays 8,000 for it all the same, so its own plant at 7,900 runs first.
            var link = new Link();
            int grid = link.Grid(link.A, 1_500 * MW, 7_600);
            int plant = link.Plant(link.B, 300 * MW, 7_900);
            link.Graph.AddConsumer(link.B, 200 * MW);
            PowerResult r = PowerSolver.Solve(link.Graph);
            Assert.That(r.SourceOutput[plant], Is.EqualTo(200 * MW));
            Assert.That(r.SourceOutput[grid], Is.Zero);

            // Dearer than buying, it stands still, as it would beside a connection of the town's own.
            link.Graph.SetMerit(plant, 8_050);
            r = PowerSolver.Solve(link.Graph);
            Assert.That(r.SourceOutput[plant], Is.Zero);
            Assert.That(r.SourceOutput[grid] - r.SourceLinkLoss[grid], Is.EqualTo(200 * MW));
        }

        // ------------------------------------------------------------ which stations are a pair

        /// <summary>A crossing: a joint at either mouth, cables between them, and stations on cables from the joints.</summary>
        sealed class Tunnel
        {
            public readonly UtilityGraph Graph = new UtilityGraph(UtilityKind.Power);
            public readonly Dictionary<string, ConverterState> States = new Dictionary<string, ConverterState>();
            readonly List<string> m_Names = new List<string>();

            /// <summary>
            /// West stations' names start with W, east ones' with E; built in the order given. <paramref name="grid"/> says what is
            /// on each one's grid: "supply", "town", "none", or "one" for a grid all of those share.
            /// </summary>
            public Tunnel(long metres, int cables, params (string name, long approach, string grid)[] stations)
            {
                LineType type = UtilityCatalog.Line("power.dc_320_cable");
                int west = Graph.AddNode(0), east = Graph.AddNode(0), shared = -1;
                for (int i = 0; i < cables; i++) Graph.SetCrossing(Graph.AddLine(west, east, type.Capacity, metres, type.LossMmPerKmAtCapacity));
                var ends = new List<DirectCurrentStation>();
                foreach ((string name, long approach, string grid) in stations)
                {
                    int end = Graph.AddNode(0), node = grid == "one" && shared >= 0 ? shared : Graph.AddNode(0);
                    Graph.AddLine(name[0] == 'W' ? west : east, end, type.Capacity, approach, type.LossMmPerKmAtCapacity);
                    if (grid == "supply" || grid == "one" && shared < 0) AddGrid(Graph, node, 1_000 * MW, Bulk);
                    if (grid == "town") Graph.AddConsumer(node, 10 * MW);
                    if (grid == "one") shared = node;
                    ends.Add(Station("power.converter_vsc", node, end));
                    m_Names.Add(name);
                }

                ConverterState[] states = DirectCurrent.Join(Graph, ends);
                for (int i = 0; i < states.Length; i++) States[m_Names[i]] = states[i];
            }

            /// <summary>The pairs joined, as "W2-E1", in order of name.</summary>
            public string Pairs => string.Join(" ", Graph.Direct
                .Select(d => new[] { m_Names[d.StationA], m_Names[d.StationB] }.OrderByDescending(n => n, StringComparer.Ordinal))
                .Select(p => string.Join("-", p)).OrderBy(p => p, StringComparer.Ordinal));
        }

        static IEnumerable<T[]> Orders<T>(T[] of)
        {
            if (of.Length < 2)
            {
                yield return of;
                yield break;
            }

            for (int i = 0; i < of.Length; i++)
            {
                T first = of[i];
                foreach (T[] rest in Orders(of.Where((_, k) => k != i).ToArray())) yield return new[] { first }.Concat(rest).ToArray();
            }
        }

        [TestCase(2_000, 1_000, 6_000, 500)]
        [TestCase(3_000, 1_000, 5_000, 1_000)]
        [TestCase(500, 9_000, 9_500, 100)]
        public void TwoStationsOfOneSideAreNoPairWhateverTheOrderOfBuilding(long crossing, long near, long far, long beyond)
        {
            foreach (string grids in new[] { "supply", "one" })
            {
                foreach ((string name, long approach, string grid)[] order in Orders(new[] { ("W1", near, grids), ("W2", far, grids), ("E1", beyond, grids) }))
                {
                    string built = string.Join(",", order.Select(o => o.name)) + " " + grids;
                    var one = new Tunnel(crossing, 1, order);
                    Assert.That(one.Pairs, Is.EqualTo("W2-E1"), built);
                    Assert.That(one.States["W1"], Is.EqualTo(ConverterState.CableTaken), built);
                    Assert.That(new Tunnel(crossing, 2, order).Pairs, Is.EqualTo("W2-E1"), built);
                }

                foreach ((string name, long approach, string grid)[] order in Orders(new[] { ("W1", near, grids), ("W2", far, grids) }))
                {
                    var none = new Tunnel(crossing, 1, order);
                    Assert.That(none.Pairs, Is.Empty, "the far side has no station yet: their approach cables alone are no link");
                    Assert.That(none.States.Values, Is.All.EqualTo(ConverterState.NoFarStation));
                }

                foreach ((string name, long approach, string grid)[] order in Orders(new[] { ("W1", near, grids), ("W2", far, grids), ("E1", beyond, grids), ("E2", beyond + 700, grids) }))
                {
                    Assert.That(new Tunnel(crossing, 2, order).Pairs, Is.EqualTo("W1-E1 W2-E2"));
                }
            }
        }

        [Test]
        public void AStationWithNothingOnItsGridYetTakesNoOnesCable()
        {
            foreach ((string name, long approach, string grid)[] order in Orders(new[] { ("W1", 1_000L, "supply"), ("W2", 5_000L, "none"), ("E1", 1_000L, "town") }))
            {
                var tunnel = new Tunnel(3_000, 1, order);
                Assert.That(tunnel.Pairs, Is.EqualTo("W1-E1"));
                Assert.That(tunnel.States["W2"], Is.EqualTo(ConverterState.CableTaken));
            }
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

            // Nor a cable of another direct voltage: its converter stations are for the one it has.
            LineType older = UtilityCatalog.Line("power.dc_270_cable");
            Assert.That(LineTypeChanges.MayBecome(older, direct), Is.False);
            Assert.That(LineTypeChanges.MayBecome(direct, older), Is.False);
            Assert.That(LineTypeChanges.VoltageOptions(direct, UtilityCatalog.Lines), Is.Empty);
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
