using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>The goods lens's bands (#1358): the goods added up along the roads, track, sea lanes and pipes they take, and which goods the lens knows of. Plain C#.</summary>
    public class CargoRoutesTests
    {
        const TransportMode Road = TransportMode.Road, Rail = TransportMode.Rail, Sea = TransportMode.Sea;

        // ---------- bands ----------

        [Test]
        public void ARoadHasOneBandForEachCarrierWithAllItsGoods()
        {
            var bands = new CargoBands();
            bands.Add(3, Road, 10_000);
            bands.Add(3, Road, 5_000);
            bands.Add(3, Rail, 7_000);
            bands.Add(1, Road, 2_000);
            Assert.That(bands.Stretches(), Is.EqualTo(new[]
            {
                new CargoStretch(1, Road, 0f, 1f, 2_000),
                new CargoStretch(3, Road, 0f, 1f, 15_000),
                new CargoStretch(3, Rail, 0f, 1f, 7_000),
            }));
            Assert.That(CargoBands.Heaviest(bands.Stretches()), Is.EqualTo(15_000));
            bands.Clear();
            Assert.That(bands.Stretches(), Is.Empty);
            Assert.That(CargoBands.Heaviest(bands.Stretches()), Is.Zero);
        }

        [Test]
        public void ALorryThatStartsHalfwayAddsToItsPartOfTheRoadOnly()
        {
            var bands = new CargoBands();
            bands.Add(0, Road, 1_000);
            bands.Add(0, Road, 1f, 0.5f, 4_000); // towards the road's start: the way it goes is the same to the band
            Assert.That(bands.Stretches(), Is.EqualTo(new[] { new CargoStretch(0, Road, 0f, 0.5f, 1_000), new CargoStretch(0, Road, 0.5f, 1f, 5_000) }));
        }

        [Test]
        public void WhereOneLoadStopsAndAsMuchStartsTheBandGoesOn()
        {
            var bands = new CargoBands();
            bands.Add(0, Road, 0f, 0.25f, 3_000);
            bands.Add(0, Road, 0.25f, 0.75f, 3_000);
            Assert.That(bands.Stretches(), Is.EqualTo(new[] { new CargoStretch(0, Road, 0f, 0.75f, 3_000) }), "and past it there is none");
        }

        [Test]
        public void NothingAndNowhereGiveNoBand()
        {
            var bands = new CargoBands();
            bands.Add(0, Road, 0);
            bands.Add(0, Road, 0.5f, 0.5f, 9_000);
            Assert.That(bands.Stretches(), Is.Empty);
        }

        [Test]
        public void TheOrderGoodsAreAddedInChangesNothing()
        {
            var loads = new List<(int way, TransportMode carrier, float from, float to, long kg)>();
            for (int i = 0; i < 60; i++) loads.Add((i % 7 - 2, i % 3 == 0 ? Rail : Road, i % 5 / 5f, 1f - i % 4 / 9f, 1_000 + 37 * i));
            var forward = new CargoBands();
            var back = new CargoBands();
            foreach (var l in loads) forward.Add(l.way, l.carrier, l.from, l.to, l.kg);
            loads.Reverse();
            foreach (var l in loads) back.Add(l.way, l.carrier, l.from, l.to, l.kg);
            Assert.That(back.Stretches(), Is.EqualTo(forward.Stretches()));
            foreach (CargoStretch s in forward.Stretches()) Assert.That(s.MassKg, Is.GreaterThan(0));
        }

        [Test]
        public void TheHeaviestBandIsTheWidestAndAFewKilosChangeNothingDrawn()
        {
            Assert.That(CargoBands.HalfWidth(100_000, 100_000, 0), Is.EqualTo(CargoBands.WidestHalfWidth));
            Assert.That(CargoBands.HalfWidth(1, 100_000, 0), Is.EqualTo(CargoBands.ThinnestHalfWidth));
            Assert.That(CargoBands.HalfWidth(25_000, 100_000, 0), Is.EqualTo(3f), "by the square root of its share");
            Assert.That(CargoBands.HalfWidth(25_100, 100_000, 0), Is.EqualTo(3f));
            Assert.That(CargoBands.HalfWidth(25_000, 100_000, 2), Is.EqualTo(12f), "four times as wide from four times as high");
            Assert.That(CargoBands.HalfWidth(5, 0, 0), Is.EqualTo(CargoBands.ThinnestHalfWidth));
        }

        [Test]
        public void TheWidthChangesOnlyWhenTheCameraIsWellPastTheHeight()
        {
            Assert.That(CargoBands.ZoomStep(200f, 0), Is.Zero);
            Assert.That(CargoBands.ZoomStep(850f, 0), Is.Zero, "just past the height it keeps its width");
            Assert.That(CargoBands.ZoomStep(1_000f, 0), Is.EqualTo(1));
            Assert.That(CargoBands.ZoomStep(750f, 1), Is.EqualTo(1), "and on the way down too");
            Assert.That(CargoBands.ZoomStep(600f, 1), Is.Zero);
            Assert.That(CargoBands.ZoomStep(1e9f, 0), Is.EqualTo(CargoBands.MaxZoomStep));
            for (float h = 10f; h < 60_000f; h *= 1.07f)
            {
                int step = CargoBands.ZoomStep(h, 0);
                Assert.That(CargoBands.ZoomStep(h, step), Is.EqualTo(step), $"it stays put at {h} m");
            }
        }

        [Test]
        public void ShipsOnTheSameLaneShareItsPiecesWhicheverWayTheySail()
        {
            var pieces = new CargoPieces();
            int a = pieces.WayOf(0f, 0f, 500f, 100f);
            Assert.That(a, Is.EqualTo(-1), "clear of the roads' numbers");
            Assert.That(pieces.WayOf(500.2f, 100.1f, 0.1f, 0f), Is.EqualTo(a));
            int b = pieces.WayOf(500f, 100f, 900f, 100f);
            Assert.That(b, Is.EqualTo(-2));
            Assert.That(pieces[b], Is.EqualTo((500f, 100f, 900f, 100f)));
            pieces.Clear();
            Assert.That(pieces.WayOf(1f, 1f, 2f, 2f), Is.EqualTo(-1));
        }

        // ---------- pipelines ----------

        [Test]
        public void GoodsTakeTheShortestWayThroughThePipes()
        {
            var pipes = new OilPipelines();
            PipelineSegment first = pipes.Build("oil.crude_600", new MapPoint(0, 0), new MapPoint(1_000, 0), 1, out _);
            PipelineSegment roundA = pipes.Build("oil.crude_600", new MapPoint(1_000, 0), new MapPoint(1_000, 3_000), 1, out _);
            PipelineSegment roundB = pipes.Build("oil.crude_600", new MapPoint(1_000, 3_000), new MapPoint(3_000, 0), 1, out _);
            PipelineSegment direct = pipes.Build("oil.crude_600", new MapPoint(3_000, 0), new MapPoint(1_000, 0), 1, out _);
            PipelineNetwork network = pipes.Networks.Single();
            Assert.That(PipelineWays.Between(pipes.Segments, network, new MapPoint(20, 30), new MapPoint(3_010, -40)), Is.EqualTo(new[] { first, direct }));
            Assert.That(PipelineWays.Between(pipes.Segments, network, new MapPoint(3_010, -40), new MapPoint(20, 30)), Is.EqualTo(new[] { direct, first }));
            Assert.That(PipelineWays.Between(pipes.Segments, network, new MapPoint(1_000, 3_000), new MapPoint(1_000, 0)), Is.EqualTo(new[] { roundA }));
            Assert.That(PipelineWays.Between(pipes.Segments, network, new MapPoint(0, 0), new MapPoint(10, 10)), Is.Empty, "both at one joint");
            Assert.That(PipelineWays.Between(pipes.Segments, null, new MapPoint(0, 0), new MapPoint(3_000, 0)), Is.Empty);
            Assert.That(roundB, Is.Not.Null);
        }

        // ---------- freight trains ----------

        [Test]
        public void GoodsForATrainAreKnownOnTheirLorryAtTheYardAndAboard()
        {
            const int line = RailFreight.LineNumberBase + 5;
            const long yard = 77, edge = -(1L << 40) - line;
            var book = new RailFreightBook();
            book.SetRoutes(new[] { new FreightRoute { Line = line, YardKey = yard, Yard = new MapPoint(100, 200), EdgeKey = edge, Edge = new MapPoint(-4990, 12), Trains = 2 } });
            Consignment Goods(long shipment, long kg) => new Consignment
            {
                Shipment = shipment, MassKg = kg, Cargo = CargoClass.Bulk, Good = "grain", ToFirm = -1, LinkId = 1 << 20, Yard = new MapPoint(100, 200), Line = line, BoardKey = yard, AlightKey = edge,
            };

            book.AddLorry(9, Goods(1, 24_000));
            book.Consign(Goods(2, 30_000));
            var going = new List<CargoByTrain>();
            book.AddGoing(going);
            Assert.That(going.Select(g => (g.Line, g.Shipment, g.Good, g.MassKg)), Is.EqualTo(new[] { (line, 1L, "grain", 24_000L), (line, 2L, "grain", 30_000L) }));

            Assert.That(book.Load(line, 0, yard, 10, 1_000_000), Is.EqualTo(30_000));
            going.Clear();
            book.AddGoing(going);
            Assert.That(going.Select(g => g.Shipment), Is.EqualTo(new[] { 1L, 2L }), "aboard it is still on its way");
        }

        // ---------- the lens's map ----------

        static Shipment Sent(long id, int good, long kg, TransportMode mode, int toFirm = 2) =>
            new Shipment { Id = id, Good = good, MassKg = kg, From = new MapPoint(0, 0), To = new MapPoint(2_000, 0), FromFirm = 1, ToFirm = toFirm, Mode = mode };

        [Test]
        public void ALorryToAYardCountsForTheRoadAndForTheTrain()
        {
            Shipment[] sent = { Sent(1, 0, 24_000, Road), Sent(2, 1, 40_000, Rail) };
            CargoLorry[] lorries = { new CargoLorry(4, 1, "a", 24_000), new CargoLorry(5, 2, "b", 20_000), new CargoLorry(6, 2, "b", 20_000) };
            var map = new CargoLensMap(sent, default, lorries, _ => -1);
            Assert.That(map.KilosByMode[(int)Road], Is.EqualTo(64_000), "a road shipment's own lorry is not counted twice");
            Assert.That(map.KilosByMode[(int)Rail], Is.EqualTo(40_000));
            Assert.That(map.KilosByModeUnfiltered, Is.EqualTo(map.KilosByMode));
            Assert.That(map.Lorries.Select(l => l.Agent), Is.EqualTo(new[] { 4, 5, 6 }));
        }

        [Test]
        public void ALorryThatIsNotDrawnCountsAsOneThatIs()
        {
            // #2131: where the calendar runs faster one lorry is drawn for many, and carries only its own goods.
            MapPoint away = new MapPoint(9_000, 0), port = new MapPoint(500, 0);
            Shipment[] sent = { Sent(1, 0, 24_000, Road), Sent(2, 1, 40_000, Sea) };
            CargoLorry[] lorries =
            {
                new CargoLorry(4, 2, "b", 20_000), new CargoLorry(2, "b", 20_000, DeliveryVehicle.ArticulatedLorry, port, sent[1].To),
                new CargoLorry(1, "", 24_000, DeliveryVehicle.ArticulatedLorry, null, sent[0].To), new CargoLorry(2, "b", 0, DeliveryVehicle.Van, null, away),
            };
            var map = new CargoLensMap(sent, default, lorries, _ => -1);
            Assert.That(map.KilosByMode[(int)Road], Is.EqualTo(64_000), "and a road shipment's own is not counted twice");
            Assert.That(map.KilosByMode[(int)Sea], Is.EqualTo(40_000));
            Assert.That(map.Lorries.Select(l => l.Drawn), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(map.Lorries[1].From, Is.EqualTo(port));
            Assert.That(map.Lorries[2].From, Is.EqualTo(sent[0].From), "of a loaded game: straight by road it set off where its shipment did");
            Assert.That(map.Lorries[3].From, Is.Null, "to or from a port nobody knows");
            Assert.That(new CargoLensMap(sent, new CargoFilter(0, 0).WithMode(Road, false), lorries).Lorries, Is.Empty);
        }

        [Test]
        public void HidingACarrierHidesItsPartOfAJourneyOnly()
        {
            Shipment[] sent = { Sent(1, 0, 24_000, Road), Sent(2, 1, 40_000, Rail) };
            CargoLorry[] lorries = { new CargoLorry(4, 1, "a", 24_000), new CargoLorry(5, 2, "b", 20_000) };
            var noTrains = new CargoLensMap(sent, new CargoFilter(0, 0).WithMode(Rail, false), lorries);
            Assert.That(noTrains.Lorries.Count, Is.EqualTo(2), "the lorry to the yard is a lorry");
            Assert.That(noTrains.KilosByMode[(int)Rail], Is.Zero);
            Assert.That(noTrains.KilosByMode[(int)Road], Is.EqualTo(44_000));
            Assert.That(noTrains.Shows(2, "b", Rail), Is.False);

            var noLorries = new CargoLensMap(sent, new CargoFilter(0, 0).WithMode(Road, false), lorries);
            Assert.That(noLorries.Lorries, Is.Empty);
            Assert.That(noLorries.KilosByMode[(int)Road], Is.Zero);
            Assert.That(noLorries.KilosByModeUnfiltered[(int)Road], Is.EqualTo(44_000), "its row still says what there is");
            Assert.That(noLorries.Shown.Select(s => s.Id), Is.EqualTo(new[] { 2L }));
        }

        [Test]
        public void OneGoodIsKnownByItsShipmentOrElseByItsId()
        {
            Shipment[] sent = { Sent(1, 0, 24_000, Road), Sent(2, 1, 40_000, Rail) };
            CargoLorry[] lorries = { new CargoLorry(4, 1, "a", 24_000), new CargoLorry(5, 2, "b", 20_000), new CargoLorry(6, 99, "b", 8_000), new CargoLorry(7, 98, "a", 9_000) };
            var map = new CargoLensMap(sent, new CargoFilter(0, 0).WithGood(1), lorries, id => id == "b" ? 1 : 0);
            Assert.That(map.Lorries.Select(l => l.Agent), Is.EqualTo(new[] { 5, 6 }), "also one sold beyond the map before the game was loaded");
            Assert.That(map.KilosByMode[(int)Road], Is.EqualTo(28_000));
        }

        [Test]
        public void StraightLinesAreForTheShipmentsAskedFor()
        {
            var map = new CargoLensMap(new[] { Sent(1, 0, 24_000, Road), Sent(2, 1, 40_000, TransportMode.Air), Sent(3, 1, 9_000, Sea) });
            Assert.That(map.LinesOf(s => s.Mode == TransportMode.Air).Single().MassKg, Is.EqualTo(40_000));
            Assert.That(map.LinesOf(s => s.Id == 3).Single().Mode, Is.EqualTo(Sea));
            Assert.That(map.LinesOf(_ => false), Is.Empty);
        }

        // ---------- goods sold beyond the map ----------

        sealed class Carrier : IFreightCarrier
        {
            public readonly List<Shipment> Sent = new List<Shipment>();
            public bool Delivers;
            int m_Done;

            public void Dispatch(in Shipment shipment) => Sent.Add(shipment);

            public void CollectDelivered(long calendarMs, List<long> deliveredIds)
            {
                for (; Delivers && m_Done < Sent.Count; m_Done++) deliveredIds.Add(Sent[m_Done].Id);
            }
        }

        static EconomyWorld Farm(out Carrier carrier)
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            catalog.Add(farm);
            var links = new FixedConnections();
            links.Set(new[] { new ExternalLinkView { Id = 1, Mode = Road, Position = new MapPoint(-3000, 0), RegionId = 0 } });
            carrier = new Carrier();
            var sites = new VirtualSites();
            var services = new EconomyServices { Households = new NoHouseholds(), Sites = sites, Connections = links, Freight = carrier };
            var w = new EconomyWorld(catalog, new FixedFiscalRules(), services, 5, GameCalendar.ToMilliseconds(2026, 3, 2));
            sites.TryFindSite("agricultural", 1, 200, null, new MapPoint(0, 0), out FirmSite site);
            Firm f = w.Found(catalog.Industry("farm"), site);
            f.Stock[0] = 500_000;
            for (int i = 0; i < 2; i++) f.Employees.Add(new Employee { PersonId = -10 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 }); // nobody lives here to hire
            return w;
        }

        static void RunUntil(EconomyWorld w, System.Func<bool> done)
        {
            long now = w.NowMs;
            for (int h = 0; h < 24 * 60 && !done(); h++) w.Step(now += EconomyMath.MsPerHour);
        }

        static byte[] Save(EconomyWorld world)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) world.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void GoodsSoldBeyondTheMapAreOnTheirWayUntilTheyLeaveIt()
        {
            EconomyWorld w = Farm(out Carrier carrier);
            RunUntil(w, () => carrier.Sent.Count > 0);
            Assert.That(carrier.Sent, Is.Not.Empty, "the farm sells its grain to the outside world");
            Assert.That(carrier.Sent[0].ToFirm, Is.LessThan(0));
            Assert.That(w.ShipmentsOnTheWay.Select(s => s.Id), Is.EqualTo(carrier.Sent.Select(s => s.Id)));
            Assert.That(w.ShipmentsInTransit, Is.Zero, "the count of what firms wait for stays as it was");

            carrier.Delivers = true;
            int sent = carrier.Sent.Count;
            var first = new HashSet<long>(carrier.Sent.Select(s => s.Id));
            w.Step(w.NowMs + EconomyMath.MsPerHour);
            Assert.That(w.ShipmentsOnTheWay.Count(s => first.Contains(s.Id)), Is.Zero, $"all {sent} left the map");
        }

        [Test]
        public void ASavedGameKnowsNothingOfThem()
        {
            EconomyWorld w = Farm(out Carrier carrier);
            RunUntil(w, () => carrier.Sent.Count > 0);
            Assert.That(w.ShipmentsOnTheWay, Is.Not.Empty);
            byte[] saved = Save(w);
            EconomyWorld loaded = Farm(out _);
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r);
            Assert.That(loaded.ShipmentsOnTheWay, Is.Empty, "the lens shows them again as they are sold");
            Assert.That(Save(loaded), Is.EqualTo(saved), "and the game is the same");
        }
    }
}
