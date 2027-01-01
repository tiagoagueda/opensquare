using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>Which terminal takes a firm's goods, which lines terminals get and which train they send next (#1363).</summary>
    public class FreightRoutingTests
    {
        static readonly MapPoint s_Firm = new MapPoint(0, 0);

        [SetUp, TearDown]
        public void Reset() => ResetRules();

        static TerminalModel Pads(long key, int x) => Terminal(key, new MapPoint(x, 0), 400f, Place(LoadingPlaceKind.ContainerPad));

        static RouteCandidate Of(TerminalModel t) => new RouteCandidate { Line = 100 + (int)t.Key, Key = t.Key, Gate = t.Gate, Work = t };

        static int Choose(IReadOnlyList<RouteCandidate> at, string good, long site = -1, Func<long, GoodDef, long> room = null) =>
            FreightRouting.Choose(at, Good(good), s_Firm, site, FreightDirection.Export, room);

        [Test]
        public void TheNearestTerminalThatTakesTheGoodHasIt()
        {
            RouteCandidate[] at = { Of(Pads(1, 900)), Of(Pads(2, 500)), Of(Terminal(3, new MapPoint(100, 0), 400f, Place(LoadingPlaceKind.TimberYard))) };
            Assert.That(Choose(at, "textiles"), Is.EqualTo(1));
            Assert.That(Choose(at, "textiles", room: (key, _) => key == 2 ? 0 : 10), Is.Zero, "the nearer one is full");
            Assert.That(Choose(at, "textiles", room: (_, __) => 0), Is.EqualTo(-1));
            Assert.That(Choose(at, "grain"), Is.EqualTo(-1));
            Assert.That(Choose(Array.Empty<RouteCandidate>(), "grain"), Is.EqualTo(-1));

            RouteCandidate[] tie = { Of(Pads(9, 500)), Of(Pads(4, -500)) };
            Assert.That(Choose(tie, "textiles"), Is.EqualTo(1), "the lower key among equals");
        }

        [Test]
        public void AFirmsOwnSidingComesFirstAndOthersNever()
        {
            TerminalModel own = Pads(1, 5_000), others = Pads(2, 10);
            own.Firm = 78; // the buildings' ids, which nobody asks by
            others.Firm = 77;
            own.FirmSite = 77;
            others.FirmSite = 78;
            RouteCandidate[] at = { Of(others), Of(Pads(3, 100)), Of(own) };
            Assert.That(Choose(at, "textiles", 77), Is.EqualTo(2));
            Assert.That(Choose(at, "textiles", 77, (key, _) => key == 1 ? 0 : 1), Is.EqualTo(1), "it is full");
            Assert.That(Choose(at, "textiles"), Is.EqualTo(1));
            others.FirmSite = 0;
            Assert.That(Choose(at, "textiles", 0), Is.Zero, "premises may have the id 0");
            others.FirmSite = -1;
            Assert.That(Choose(at, "textiles"), Is.EqualTo(1), "no firm in particular has no siding, nor has a building without premises a firm");
        }

        [Test]
        public void AnOldYardTakesEverythingWithoutACap()
        {
            var old = new RouteCandidate { Line = 1, Key = 50, Gate = new MapPoint(2_000, 0) };
            RouteCandidate[] at = { Of(Pads(1, 10)), old };
            Assert.That(Choose(at, "grain"), Is.EqualTo(1));
            Assert.That(Choose(at, "textiles", room: (_, __) => 0), Is.EqualTo(1));
        }

        [Test]
        public void ParcelsGoToParcelTerminals()
        {
            TerminalModel parcels = Terminal(5, new MapPoint(300, 0), 100f, Place(LoadingPlaceKind.ParcelPlatform, 4));
            parcels.Parcels = true;
            RouteCandidate[] at = { Of(Pads(1, 10)), Of(parcels), new RouteCandidate { Key = 9 } };
            Assert.That(FreightRouting.ChooseParcels(at, Good("textiles"), s_Firm, null), Is.EqualTo(1));
            Assert.That(FreightRouting.ChooseParcels(at, Good("textiles"), s_Firm, _ => 0), Is.EqualTo(-1));
            Assert.That(FreightRouting.ChooseParcels(at, Good("grain"), s_Firm, null), Is.EqualTo(-1));
            Assert.That(Choose(new[] { Of(parcels) }, "textiles"), Is.EqualTo(-1), "nothing whole");
        }

        [Test]
        public void TheSameChoiceWhateverTheOrder()
        {
            var all = new List<RouteCandidate>();
            for (int i = 1; i <= 12; i++) all.Add(Of(Pads(i, (i * 7 % 5) * 100)));
            long key = all[Choose(all, "textiles")].Key;
            all.Reverse();
            Assert.That(all[Choose(all, "textiles")].Key, Is.EqualTo(key));
        }

        // ---- services ------------------------------------------------------------------

        [Test]
        public void EachTerminalGetsALineFromTheNearestEndThatReachesIt()
        {
            TerminalModel served = Pads(1, 0), goods = Pads(2, 1_000), siding = Pads(3, -10), both = Terminal(4, new MapPoint(-1_000, 0), 400f, Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.RollingRoadRamp));
            siding.Firm = 5;
            TerminalTrack ramp = both.Tracks[0];
            ramp.HasRamp = true;
            both.Tracks[0] = ramp;
            var ends = new List<(long, MapPoint)> { (-1, new MapPoint(-5_000, 0)), (-2, new MapPoint(5_000, 0)) };
            List<TerminalService> s = FreightRouting.Services(new[] { both, siding, goods, served }, new HashSet<long> { 1, 4 }, ends, null);
            Assert.That(s.Select(x => (x.Terminal, x.Kind, x.End)), Is.EqualTo(new[]
            {
                (2L, TerminalServiceKind.Goods, -2L), (4L, TerminalServiceKind.RollingRoad, -1L), (3L, TerminalServiceKind.Goods, -1L),
            }));
            Assert.That(s[2].Trains, Is.EqualTo(1), "a siding's one train");
            Assert.That(s[2].HeadwaySeconds, Is.EqualTo(3_600));
            Assert.That(s.Select(x => x.Line).Distinct().Count(), Is.EqualTo(3));

            s = FreightRouting.Services(new[] { goods }, null, ends, (_, end) => end == -1);
            Assert.That(s.Single().End, Is.EqualTo(-1), "the nearer end does not reach it");
            Assert.That(FreightRouting.Services(new[] { goods }, null, ends, (_, __) => false), Is.Empty);
        }

        [Test]
        public void ATerminalThatIsNotOpenGetsNoLineAndNoGoods()
        {
            var ends = new List<(long, MapPoint)> { (-1, new MapPoint(-5_000, 0)) };
            List<TerminalService> Lines(TerminalModel t) => FreightRouting.Services(new[] { t }, null, ends, null);
            TerminalModel Closed(TerminalModel t, bool gate)
            {
                if (gate) t.GateLanes = 0;
                else t.Connected = t.RampConnected = false;
                return t;
            }

            TerminalModel Parcels()
            {
                TerminalModel t = Terminal(5, new MapPoint(300, 0), 100f, Place(LoadingPlaceKind.ParcelPlatform, 4));
                t.Parcels = true;
                return t;
            }

            TerminalModel Both()
            {
                TerminalModel t = Terminal(6, default, 400f, Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.RollingRoadRamp));
                t.Tracks[0] = new TerminalTrack { Role = FreightTrackRole.Loading, Length = 400f, HasPlace = true, HasRamp = true };
                return t;
            }

            Assert.That((Lines(Pads(1, 0)).Count, Lines(Parcels()).Count, Lines(Both()).Count), Is.EqualTo((1, 1, 2)));
            foreach (bool gate in new[] { true, false })
            {
                Assert.That(Lines(Closed(Pads(1, 0), gate)), Is.Empty);
                Assert.That(Lines(Closed(Parcels(), gate)), Is.Empty);
                Assert.That(Lines(Closed(Both(), gate)), Is.Empty);
                Assert.That(Choose(new[] { Of(Closed(Pads(1, 10), gate)), Of(Pads(2, 900)) }, "textiles"), Is.EqualTo(1), "the farther one is open");
                Assert.That(FreightRouting.ChooseParcels(new[] { Of(Closed(Parcels(), gate)) }, Good("textiles"), s_Firm, null), Is.EqualTo(-1));
            }

            // Doors let goods in but no lorry onto the train: all its trains are for goods.
            TerminalModel doors = Closed(Both(), gate: true);
            doors.Places.Add(Place(LoadingPlaceKind.GoodsDockRoad));
            Assert.That(Lines(doors).Select(x => (x.Kind, x.Trains)), Is.EqualTo(new[] { (TerminalServiceKind.Goods, 2) }));
        }

        [Test]
        public void TrainsFollowTheTracks()
        {
            Assert.That(FreightRouting.Trains(0, 300f, 0f), Is.EqualTo((2, 0)));
            Assert.That(FreightRouting.Trains(3, 300f, 0f), Is.EqualTo((4, 0)));
            Assert.That(FreightRouting.Trains(50, 300f, 0f), Is.EqualTo((6, 0)));
            Assert.That(FreightRouting.Trains(3, 0f, 300f), Is.EqualTo((0, 4)));
            Assert.That(FreightRouting.Trains(0, 100f, 300f), Is.EqualTo((1, 1)));
            Assert.That(FreightRouting.Trains(3, 300f, 300f), Is.EqualTo((2, 2)));
            Assert.That(FreightRouting.Trains(5, 200f, 700f), Is.EqualTo((1, 5)));
            Assert.That(FreightRouting.HeadwaySeconds(2), Is.EqualTo(1_800));
            Assert.That(FreightRouting.HeadwaySeconds(20), Is.EqualTo(600));
        }

        [Test]
        public void LineNumbersAreTheTerminalsOwnAndFreight()
        {
            int goods = FreightRouting.LineOf(1, TerminalServiceKind.Goods), last = FreightRouting.LineOf(FreightRouting.MaxTerminalNumber, TerminalServiceKind.RollingRoad);
            Assert.That(RailFreight.IsFreightLine(goods) && RailFreight.IsFreightLine(last), Is.True);
            Assert.That(SeaFreight.IsSeaLine(last), Is.False);
            Assert.That(goods, Is.GreaterThan(RailFreight.LineNumberFor((1L << 23) - 1)), "above every railway end's own");
            Assert.That(FreightRouting.LineOf(FreightRouting.MaxTerminalNumber, TerminalServiceKind.Goods), Is.LessThan(FreightRouting.LineOf(1, TerminalServiceKind.RollingRoad)));
            Assert.Throws<ArgumentOutOfRangeException>(() => FreightRouting.LineOf(0, TerminalServiceKind.Goods));
            Assert.That(RailFreight.IsFreightLine(SeaFreight.LineNumberBase), Is.False, "ships' lines are their own");
        }

        [Test]
        public void TheNextTrainIsForWhatWaitsLongestThenMost()
        {
            const ulong now = 10_000, overdue = 5_000;
            StockClass Next((StockClass, long, ulong)[] here, (StockClass, long, ulong)[] there = null, Func<StockClass, bool> can = null) => FreightRouting.NextTrain(here, there, can, now, overdue);
            Assert.That(Next(new[] { (StockClass.Box, 100L, 9_000ul), (StockClass.Bulk, 500L, 9_000ul) }), Is.EqualTo(StockClass.Bulk));
            Assert.That(Next(new[] { (StockClass.Box, 100L, 4_000ul), (StockClass.Bulk, 500L, 9_000ul) }), Is.EqualTo(StockClass.Box), "overdue");
            Assert.That(Next(new[] { (StockClass.Box, 100L, 4_000ul), (StockClass.Bulk, 500L, 3_000ul) }), Is.EqualTo(StockClass.Bulk), "the longest");
            Assert.That(Next(new[] { (StockClass.Bulk, 500L, 9_000ul), (StockClass.Box, 500L, 9_000ul) }), Is.EqualTo(StockClass.Box), "the lower class among equals");
            Assert.That(Next(new[] { (StockClass.Bulk, 500L, 0ul) }, new[] { (StockClass.Box, 1L, 0ul) }, c => c != StockClass.Bulk), Is.EqualTo(StockClass.Box), "it has no wagons for bulk");
            Assert.That(Next(null), Is.EqualTo(StockClass.None));
        }
    }

    /// <summary>Parcels, mail and terminals' jobs (#1363).</summary>
    public class ParcelTrafficTests
    {
        [Test]
        public void AShareOfTheGoodsGoesAsParcels()
        {
            GoodDef textiles = Good("textiles"), paper = Good("paper");
            Assert.That(ParcelTraffic.ShareBp(textiles), Is.EqualTo(1_000));
            Assert.That(ParcelTraffic.ShareBp(paper), Is.EqualTo(500), "mail");
            Assert.That(ParcelTraffic.PartKg(textiles, 10_000, 5_000), Is.EqualTo(1_000));
            Assert.That(ParcelTraffic.PartKg(textiles, 10_000, 300), Is.EqualTo(300));
            Assert.That(ParcelTraffic.PartKg(textiles, 10_000, -5), Is.Zero);
            GoodDef flammable = Made("lighters", CargoClass.General, UnClass.C21);
            flammable.Air = new AirShares { ExpressBp = 5_000 };
            Assert.That(ParcelTraffic.ShareBp(flammable), Is.Zero);
            Assert.That(ParcelTraffic.ShareBp(null), Is.Zero);
        }

        [Test]
        public void TerminalsEmployPeopleForTheirHours()
        {
            FreightPartCosts costs = FreightPartCosts.Default();
            var rules = new StationStaffRules();
            double hours = TerminalBudget.HoursPerYear(TerminalBudget.DefaultHours);
            Assert.That(hours, Is.EqualTo(16 * 5 * 365 / 7.0).Within(1e-6));

            TerminalModel t = Terminal(1, default, 400f, Place(LoadingPlaceKind.GoodsDockRail, 4), Place(LoadingPlaceKind.GoodsDockRoad, 4));
            Assert.That(TerminalBudget.Posts(t, costs), Is.EqualTo(2.25f).Within(1e-4f), "doors, and papers at the gate");
            t.Places.Add(Place(LoadingPlaceKind.ContainerPad, 2));
            Assert.That(TerminalBudget.Posts(t, costs), Is.EqualTo(5f).Within(1e-4f), "a manned gate");
            Assert.That(TerminalBudget.Jobs(5f, hours, rules), Is.EqualTo((int)Math.Round(5 * hours / rules.FteHours)));
            Assert.That(TerminalBudget.Jobs(0f, hours, rules), Is.Zero);
            Assert.That(TerminalBudget.Jobs(0.01f, hours, rules), Is.EqualTo(1));

            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Hump, Length = 100f });
            Assert.That(TerminalBudget.HumpPosts(t, costs), Is.EqualTo(12f));
            Assert.That(TerminalBudget.PostsAt(t, costs, hours), Is.EqualTo(5f + 12f * (float)(TerminalBudget.HoursAlways / hours)).Within(1e-2f), "day and night");
        }

        [Test]
        public void PostIdsAreTheTerminalsOwn()
        {
            Assert.That(TerminalBudget.PostId(1), Is.Not.EqualTo(TerminalBudget.PostId(2)));
            Assert.That(TerminalBudget.PostId(FreightRouting.MaxTerminalNumber), Is.LessThan(1 << 28).And.GreaterThanOrEqualTo(7 << 25));
            Assert.That(TerminalBudget.TryPost(3, new MapPoint(1, 2), 5f, 4_000, TerminalBudget.DefaultHours, new StationStaffRules(), out PublicPost post), Is.True);
            Assert.That(post.Id, Is.EqualTo(TerminalBudget.PostId(3)));
            Assert.That(TerminalBudget.TryPost(3, default, 0f, 4_000, TerminalBudget.DefaultHours, new StationStaffRules(), out _), Is.False);
        }
    }

    /// <summary>Whole lorries on a train to the world beyond the map (#1363, 2.18).</summary>
    public class RollingRoadTests
    {
        const int Tps = 30;

        [SetUp, TearDown]
        public void Reset() => ResetRules();

        static TerminalModel Ramp()
        {
            TerminalModel t = Terminal(1, new MapPoint(2_000, 0), 520f, Place(LoadingPlaceKind.RollingRoadRamp));
            TerminalTrack track = t.Tracks[0];
            track.HasPlace = false;
            track.HasRamp = true;
            t.Tracks[0] = track;
            t.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 8 });
            return t;
        }

        [Test]
        public void TheTerminalMakesTheTrain()
        {
            var shuttles = ShuttleRules.Default;
            RollingRoadFigures f = RollingRoads.Figures(Ramp(), null, null, shuttles, 20f, 20f);
            Assert.That(f.Missing, Is.Null);
            Assert.That(f.Lorries, Is.EqualTo(24), "500 m, the usual one");
            Assert.That((f.Booths, f.LoadingLanes, f.Cuts), Is.EqualTo((1, 1, 0)));
            Assert.That(f.LaneMetres, Is.EqualTo(200 + 8 * shuttles.LorryMetres));
            Assert.That(f.BoardingSeconds, Is.EqualTo(24 * (shuttles.DriveOffSeconds + shuttles.DriveOnSeconds) + shuttles.BoardingClosesSeconds), "off and on over the one ramp");
            Assert.That(f.StandSeconds, Is.EqualTo(Math.Max(45 * 60, 24 * (shuttles.DriveOffSeconds + shuttles.DriveOnSeconds))));

            TerminalModel closed = Ramp();
            closed.GateLanes = 0;
            Assert.That(RollingRoads.Figures(closed, null, null, shuttles, 20f, 20f).Missing, Is.Not.Null);
            Assert.That(Ramp().Takes(Good("textiles"), FreightDirection.Export), Is.False, "lorries board there, not goods");
            Assert.That(Ramp().HasRamp && !Ramp().HasGoodsPlaces, Is.True);
        }

        // 72 km/h everywhere.
        static int DriveAnywhere(MapPoint a, MapPoint b) => (int)(Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2)) / 20);

        static ShuttleQuote Best(FreightDirection direction, UnClass dangerous, bool takesDanger, long fare, MapPoint gate, Func<MapPoint, MapPoint, int> drive = null, int queued = 0, bool join = false)
        {
            var s = new CarShuttles();
            ShuttleTrain train = ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 10);
            ShuttleLine line = s.Keep(7, train, gate.X, gate.Z, 20_000f, 0f, 600f, 600f, 1_200, 0);
            s.SetEnds(line, (2, 400, 2), (0, 0, 0), 1, 0);
            var sites = new[] { new RollingRoadSite { Line = 7, Gate = gate, RailwayEnd = new MapPoint(20_000, 0), DangerousGoods = takesDanger } };
            // An hour in the queue and aboard as dear as one at the wheel, to weigh one thing at a time.
            var rule = new RollingRoadRule { FareCents = fare, LorryCentsPerHour = 3_000, LorryWaitingCentsPerHour = 3_000 };
            if (queued > 0) Assert.That(s.Book(7, 0, ShuttleVehicle.Lorry, queued, 0, Tps, ticket: 9), Is.True);
            Func<ShuttleLine, int, float, ShuttleQuote> shared = (l, from, there) => s.QuoteWith(l, from, ShuttleVehicle.Lorry, 9, true, there, 0, Tps);
            return RollingRoads.Best(s, sites, new MapPoint(0, 0), new MapPoint(20_000, 0), direction, dangerous, drive ?? DriveAnywhere, rule, 0, Tps, join ? shared : null);
        }

        [Test]
        public void ALorryTakesTheTrainWhereItIsCheaper()
        {
            var gate = new MapPoint(2_000, 0);
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                ShuttleQuote q = Best(way, UnClass.None, false, 0, gate);
                Assert.That(q.Ok, Is.True, way + ": " + q.Reason);
                Assert.That(q.From, Is.EqualTo(way == FreightDirection.Export ? 0 : 1));
                Assert.That(Best(way, UnClass.None, false, 100_000_00, gate).Ok, Is.False, "too dear");
            }

            Assert.That(Best(FreightDirection.Export, UnClass.None, false, 0, new MapPoint(-50_000, 0)).Ok, Is.False, "the other way");
        }

        // The mill town of the play of #2126: a works 1 km from the terminal and 3 km from the road out, two trains, by the shipped rules.
        static (ShuttleQuote quote, float road) MillTown(FreightDirection way, int beyondKm, int trains = 2)
        {
            MapPoint works = new MapPoint(1_016, 199), gate = new MapPoint(2_059, 74), railway = new MapPoint(2_099, 3_994), gateway = new MapPoint(3_992, -455);
            var rule = new RollingRoadRule { BeyondKm = beyondKm };
            int outside = OutsideLinks.OutsideSeconds(TransitMode.Freight, beyondKm);
            float ride = RollingRoadLines.RideSeconds(3_920f, outside);
            var s = new CarShuttles();
            ShuttleTrain train = ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 5);
            ShuttleLine line = s.Keep(7, train, gate.X, gate.Z, railway.X, railway.Z, ride, ride, RollingRoadLines.HeadwaySeconds(trains, 3_920f, outside, 2_700), 0);
            s.SetEnds(line, (1, 400, 1), (0, 0, 0), 1, 0);
            var sites = new[] { new RollingRoadSite { Line = 7, Gate = gate, RailwayEnd = railway } };
            int Drive(MapPoint a, MapPoint b) => a.Equals(gateway) || b.Equals(gateway) ? 210 : 102;
            ShuttleQuote q = RollingRoads.Best(s, sites, works, gateway, way, UnClass.None, Drive, rule, 0, Tps);
            double metres = Math.Sqrt(Math.Pow(works.X - gateway.X, 2) + Math.Pow(works.Z - gateway.Z, 2));
            return (q, (float)((210 + beyondKm * 45.0) * rule.LorryCentsPerHour / 3_600 + rule.LorryCentsPerKm * (1.3 * metres / 1_000 + beyondKm)));
        }

        [Test]
        public void TheTrainWinsClearlyWhereTheRoadBeyondTheMapIsLongAndLosesWhereItIsShort()
        {
            // #2126: by the passengers' value of time it won by one part in a hundred, and at a lorry's own it lost.
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                foreach (int km in new[] { 40, 100, 300 })
                {
                    (ShuttleQuote q, float road) = MillTown(way, km);
                    Assert.That(q.Ok, Is.True, $"{way} {km} km: {q.Reason}");
                    Assert.That(q.GeneralisedSeconds * 1f, Is.LessThan(0.85f * road), $"{way} {km} km, in cents at a cent a second");
                }

                Assert.That(MillTown(way, 40, 1).quote.Ok, Is.True, way + ": one train, twice the wait");
                ShuttleQuote near = MillTown(way, 15).quote;
                Assert.That(near.Ok, Is.False, way + ": 15 km beyond the map");
                Assert.That(near.Reason, Is.EqualTo(RollingRoads.NoneBetter));
            }
        }

        [Test]
        public void TheLorrysHoursWeighByWhatTheDriverDoes()
        {
            // At a cent a second at the wheel and a tenth of it in the queue and aboard.
            var rule = new RollingRoadRule { FareCents = 0, LorryCentsPerKm = 0, LorryCentsPerHour = 3_600, LorryWaitingCentsPerHour = 360, BeyondKm = 400 };
            var s = new CarShuttles();
            ShuttleLine line = s.Keep(7, ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 10), 2_000f, 0f, 20_000f, 0f, 600f, 600f, 1_200, 0);
            s.SetEnds(line, (2, 400, 2), (0, 0, 0), 1, 0);
            var sites = new[] { new RollingRoadSite { Line = 7, Gate = new MapPoint(2_000, 0), RailwayEnd = new MapPoint(20_000, 0) } };
            ShuttleQuote q = RollingRoads.Best(s, sites, new MapPoint(0, 0), new MapPoint(20_000, 0), FreightDirection.Export, UnClass.None, DriveAnywhere, rule, 0, Tps);
            Assert.That(q.Ok, Is.True, q.Reason);
            Assert.That(q.GeneralisedSeconds, Is.EqualTo(100f + (q.Seconds - 100f) / 10f).Within(0.5f), "100 s of driving; the days on the way count them all");
        }

        [Test]
        public void StaffThatComeMakeATrainLeaveSoonerAndNeverLater()
        {
            const ulong tps = Tps;
            ulong At(int seconds) => (ulong)seconds * tps;
            // It came at 1 000 s to a quarter of the staff: 10 800 s. All have come by 2 000 s: 2 700 s from its start.
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 0, 2_700, 0, false, 0, At(2_000), Tps), Is.EqualTo(At(3_700)));
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 0, 2_700, 0, false, 0, At(5_000), Tps), Is.EqualTo(At(5_000)), "they come late: at once, not in the past");
            Assert.That(RollingRoads.StandEnds(At(3_700), At(1_000), 0, 10_800, 0, false, 0, At(2_000), Tps), Is.EqualTo(At(3_700)), "staff that go");
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 600, 2_700, 0, false, 0, At(2_000), Tps), Is.EqualTo(At(4_300)), "nobody worked it before the terminal opened, 600 s after it came");
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 0, 2_700, At(4_000), false, 0, At(2_000), Tps), Is.EqualTo(At(4_000)), "not before its locomotive has run round");
            Assert.That(RollingRoads.StandEnds(At(1_500), At(1_000), 0, 2_700, 0, false, 0, At(2_000), Tps), Is.EqualTo(At(1_500)), "over already");
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 0, 2_700, 0, true, 430, At(5_000), Tps), Is.EqualTo(At(11_800)), "closed now: it waits for the morning");
            Assert.That(RollingRoads.StandEnds(At(11_800), At(1_000), 0, 2_700, 0, false, 430, At(5_000), Tps), Is.EqualTo(At(5_430)), "its lorries still get off and on");
            Assert.That(RollingRoads.StandEnds(At(5_430), At(1_000), 0, 2_700, 0, false, 430, At(5_001), Tps), Is.EqualTo(At(5_430)), "and that is not put off each second");
            Assert.That(RollingRoads.StandEnds(At(5_100), At(1_000), 0, 2_700, 0, false, 430, At(5_000), Tps), Is.EqualTo(At(5_100)), "nor does it make a train late");
        }

        [Test]
        public void EachRollingRoadKnowsWhyItsTrainWasNotTaken()
        {
            var s = new CarShuttles();
            ShuttleTrain train = ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 10);
            var sites = new List<RollingRoadSite>();
            void Site(int number, int x)
            {
                ShuttleLine line = s.Keep(number, train, x, 0f, 20_000f, 0f, 600f, 600f, 1_200, 0);
                s.SetEnds(line, (2, 400, 2), (0, 0, 0), 1, 0);
                sites.Add(new RollingRoadSite { Line = number, Gate = new MapPoint(x, 0), RailwayEnd = new MapPoint(20_000, 0) });
            }

            Site(7, 2_000);
            Site(8, 6_000);
            Site(9, 2_000);
            Site(10, -50_000);
            Assert.That(s.Book(9, 0, ShuttleVehicle.Lorry, 20, 0, Tps, ticket: 9), Is.True, "400 m of lanes hold 20 lorries");
            var why = new Dictionary<int, string>();
            ShuttleQuote Ask(long fare) => RollingRoads.Best(s, sites, new MapPoint(0, 0), new MapPoint(20_000, 0), FreightDirection.Export, UnClass.None, DriveAnywhere,
                new RollingRoadRule { FareCents = fare }, 0, Tps, reasons: why);

            ShuttleQuote q = Ask(0);
            Assert.That(q.Ok, Is.True, q.Reason);
            Assert.That(q.Line, Is.EqualTo(7));
            Assert.That(why[7], Is.Null, "the one it takes");
            Assert.That(why[8], Is.EqualTo(RollingRoads.NoneBetter));
            Assert.That(why[9], Does.Contain("lanes are full"));
            Assert.That(why[10], Is.EqualTo(RollingRoads.NoneBetter), "out of the way");

            Assert.That(Ask(100_000_00).Ok, Is.False, "too dear");
            Assert.That(why[7], Is.EqualTo(RollingRoads.NoneBetter), "not the full lanes of another");
            Assert.That(why[9], Does.Contain("lanes are full"));
        }

        sealed class RoomsWithoutARoad : TerminalRooms
        {
            public RoomsWithoutARoad(RailFreightBook book, LinkAt linkAt) : base(book, linkAt, () => 500) { }
            protected override bool RoadLeavesMap => false;
        }

        [Test]
        public void ACityWithoutARoadOutStillTradesAtAnEndWithOnlyARollingRoad()
        {
            var end = new MapPoint(0, 4_000);
            var book = new RailFreightBook();
            book.SetLorryEnds(new[] { end });
            var rooms = new RoomsWithoutARoad(book, (int id, out MapPoint at) => { at = end; return id == 1; });
            rooms.Refresh(0);
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                Assert.That(rooms.Carries(1, Good("textiles"), new MapPoint(100, 0), -1, way), Is.True, way.ToString());
                Assert.That(rooms.RoomKg(1, Good("textiles"), new MapPoint(100, 0), -1, way, 20_000), Is.GreaterThanOrEqualTo(20_000), way.ToString());
            }
        }

        [Test]
        public void AnEndWithOnlyARollingRoadCarriesNoGoodsAndABareOneTakesEverything()
        {
            MapPoint lorries = new MapPoint(0, 4_000), bare = new MapPoint(9_000, 0);
            var book = new RailFreightBook();
            var rooms = new TerminalRooms(book, (int id, out MapPoint at) => { at = id == 1 ? lorries : bare; return id is 1 or 2; }, () => 500);
            GoodDef cloth = Good("textiles");
            var firm = new MapPoint(100, 0);
            void Takes(int link, bool takes, string why)
            {
                rooms.Refresh(0);
                foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
                {
                    Assert.That(rooms.Carries(link, cloth, firm, -1, way), Is.EqualTo(takes), $"{why}, {way}");
                    Assert.That(rooms.RoomKg(link, cloth, firm, -1, way, 20_000) > 0, Is.EqualTo(takes), $"room: {why}, {way}");
                }
            }

            Takes(1, true, "no service at all yet");
            book.SetLorryEnds(new[] { new MapPoint(1, 4_000) });
            Takes(1, false, "only a rolling road");
            Takes(2, true, "another end without a service");
            Takes(3, true, "a link that is not by rail");

            TerminalModel pad = Terminal(5, new MapPoint(500, 0), 760f, Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.GoodsDockRail));
            book.SetRoutes(new[] { new FreightRoute { Line = 9, YardKey = 5, Yard = pad.Gate, EdgeKey = 50, Edge = lorries, Trains = 2, Work = pad } });
            bool goods = pad.Takes(cloth, FreightDirection.Export) && pad.Takes(cloth, FreightDirection.Import);
            Takes(1, goods, "a goods service beside it");
            Assert.That(goods, Is.True);

            // A firm's own siding at that end: for the others it is as if it were not there, whatever it takes itself.
            foreach (string taken in new[] { "textiles", "coal" })
            {
                TerminalModel siding = Terminal(6, new MapPoint(700, 0), 760f, Place(taken == "coal" ? LoadingPlaceKind.BulkPit : LoadingPlaceKind.GoodsDockRail));
                siding.Firm = 77;
                book.SetRoutes(new[] { new FreightRoute { Line = 10, YardKey = 6, Yard = siding.Gate, EdgeKey = 50, Edge = lorries, Trains = 2, Work = siding } });
                Takes(1, false, "another firm's siding for " + taken + " beside it");
                book.SetLorryEnds(null);
                Takes(1, true, "that siding alone");
                book.SetLorryEnds(new[] { new MapPoint(1, 4_000) });
            }

            book.SetRoutes(null);
            book.SetLorryEnds(null);
            Takes(1, true, "the rolling road is gone");
        }

        [Test]
        public void WithoutARoadToTheGatewayTheTrainIsTheOnlyWay()
        {
            var gate = new MapPoint(2_000, 0);
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                Assert.That(Best(way, UnClass.None, false, 100_000_00, gate, (a, b) => Math.Max(a.X, b.X) == 20_000 ? -1 : DriveAnywhere(a, b)).Ok, Is.True, way + ": however dear");
                Assert.That(Best(way, UnClass.None, false, 0, gate, (a, b) => Math.Max(a.X, b.X) == gate.X ? -1 : DriveAnywhere(a, b)).Ok, Is.False, way + ": no road to the terminal");
                Assert.That(Best(way, UnClass.None, false, 0, gate, (_, __) => -1).Ok, Is.False, way + ": no road at all");
            }
        }

        [Test]
        public void ALorryDrivesWhenTheLanesAreFull()
        {
            // 400 m of lanes hold 20 lorries.
            var gate = new MapPoint(2_000, 0);
            Assert.That(Best(FreightDirection.Export, UnClass.None, false, 0, gate, queued: 5).Ok, Is.True);
            ShuttleQuote full = Best(FreightDirection.Export, UnClass.None, false, 0, gate, queued: 20);
            Assert.That(full.Ok, Is.False);
            Assert.That(full.Reason, Does.Contain("lanes are full"));
            Assert.That(Best(FreightDirection.Import, UnClass.None, false, 0, gate, queued: 20).Ok, Is.True, "those coming in wait at the other end");
        }

        [Test]
        public void ALorryThatSharesAPlaceNeedsNoLaneAndStillWeighsTheRoad()
        {
            // #1694: where the calendar is fast. It is asked for before a place of its own.
            var gate = new MapPoint(2_000, 0);
            ShuttleQuote q = Best(FreightDirection.Export, UnClass.None, false, 500, gate, queued: 20, join: true);
            Assert.That((q.Ok, q.Ticket, q.FareCents), Is.EqualTo((true, 9L, 500L)), q.Reason);
            Assert.That(q.DriveThereSeconds, Is.EqualTo(100f));
            Assert.That(Best(FreightDirection.Export, UnClass.None, false, 100_000_00, gate, queued: 20, join: true).Ok, Is.False, "too dear");
            Assert.That(Best(FreightDirection.Import, UnClass.None, false, 0, gate, queued: 20, join: true).Ticket, Is.Zero, "that one queues at the other end");
        }

        [Test]
        public void TheFareWeighsAsMuchAsTheSameMoneyInTime()
        {
            // #1581: one lorry's fare against one lorry's time, at 3 000 cents an hour.
            var gate = new MapPoint(2_000, 0);
            ShuttleQuote free = Best(FreightDirection.Export, UnClass.None, false, 0, gate), paid = Best(FreightDirection.Export, UnClass.None, false, 1_000, gate);
            Assert.That(free.Ok && paid.Ok, Is.True);
            Assert.That(paid.FareCents, Is.EqualTo(1_000));
            Assert.That(paid.GeneralisedSeconds - free.GeneralisedSeconds, Is.EqualTo(1_200f).Within(0.5f));
        }

        [Test]
        public void ADayOfLorriesRidesAndNoneIsLostOrCountedTwice()
        {
            const int stand = 1_800, cycle = 3_600, day = 24 * 3_600;
            var s = new CarShuttles();
            ShuttleLine line = s.Keep(7, ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 10), 2_000f, 0f, 20_000f, 0f, 600f, 600f, cycle, 0);
            s.SetEnds(line, (2, 400, 2), (0, 0, 0), 1, 0);
            HashSet<long> outward = new HashSet<long>(), inward = new HashSet<long>();
            var over = new Dictionary<long, ShuttleRelease>();
            var released = new List<ShuttleRelease>();
            long ticket = 0, refused = 0;
            for (int second = 0; second < 2 * day && (second < day || line.Vehicles > 0); second++)
            {
                ulong now = (ulong)second * Tps;
                if (second < day && second % 240 == 0)
                {
                    if (s.Book(7, 0, ShuttleVehicle.Lorry, 1, now, Tps, ++ticket)) outward.Add(ticket);
                    else refused++;
                }

                if (second < day && second % 420 == 0 && s.Book(7, 1, ShuttleVehicle.Lorry, 1, now, Tps, ++ticket)) inward.Add(ticket);

                // Half an hour at the terminal, then away until the next hour, beyond the map edge in the middle of it.
                int at = second % cycle;
                if (at < stand) s.Work(line, 0, 0, now, Tps, now + (ulong)(stand - at) * Tps);
                else if (at >= stand + 600 && at < stand + 1_200) s.CarryBeyond(line, 0, now);

                released.Clear();
                s.TakeReleased(released);
                foreach (ShuttleRelease r in released)
                {
                    Assert.That(over.ContainsKey(r.Ticket), Is.False, $"{r.Ticket} arrives twice");
                    over[r.Ticket] = r;
                }

                if (second % 600 == 0) Assert.That(over.Count + line.Vehicles, Is.EqualTo(outward.Count + inward.Count), $"at {second} s");
            }

            Assert.That(line.Vehicles, Is.Zero, "everyone got there");
            Assert.That(refused, Is.GreaterThan(0), "more come than the train takes: the lanes fill");
            Assert.That(outward.Count > 150 && inward.Count > 150, Is.True, $"{outward.Count} out, {inward.Count} in");
            Assert.That(over.Keys, Is.EquivalentTo(outward.Concat(inward)));
            Assert.That(over.Values.Any(r => r.Lost), Is.False);
            Assert.That(outward.All(t => over[t].Beyond) && inward.All(t => !over[t].Beyond && over[t].End == 0), Is.True);
            Assert.That((line.Boarded, line.DrivenOff, line.Stranded), Is.EqualTo(((long)over.Count, (long)over.Count, 0L)));
        }

        [Test]
        public void DangerousLoadsRideOnlyWhereTheyMay()
        {
            var gate = new MapPoint(2_000, 0);
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                Assert.That(Best(way, UnClass.C3, false, 0, gate).Ok, Is.False, way.ToString());
                Assert.That(Best(way, UnClass.C3, true, 0, gate).Ok, Is.True, way.ToString());
                Assert.That(Best(way, UnClass.C14, true, 0, gate).Ok, Is.False, way + ": explosives never");
            }
        }
    }
}
