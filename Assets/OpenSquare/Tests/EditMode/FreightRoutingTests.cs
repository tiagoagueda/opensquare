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

        static int Choose(IReadOnlyList<RouteCandidate> at, string good, long building = 0, Func<long, GoodDef, long> room = null) =>
            FreightRouting.Choose(at, Good(good), s_Firm, building, FreightDirection.Export, room);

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
            own.Firm = 77;
            others.Firm = 78;
            RouteCandidate[] at = { Of(others), Of(Pads(3, 100)), Of(own) };
            Assert.That(Choose(at, "textiles", 77), Is.EqualTo(2));
            Assert.That(Choose(at, "textiles", 77, (key, _) => key == 1 ? 0 : 1), Is.EqualTo(1), "it is full");
            Assert.That(Choose(at, "textiles"), Is.EqualTo(1));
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
            Assert.That(f.StandSeconds, Is.EqualTo(Math.Max(45 * 60, 24 * (shuttles.DriveOffSeconds + shuttles.DriveOnSeconds))));

            TerminalModel closed = Ramp();
            closed.GateLanes = 0;
            Assert.That(RollingRoads.Figures(closed, null, null, shuttles, 20f, 20f).Missing, Is.Not.Null);
            Assert.That(Ramp().Takes(Good("textiles"), FreightDirection.Export), Is.False, "lorries board there, not goods");
            Assert.That(Ramp().HasRamp && !Ramp().HasGoodsPlaces, Is.True);
        }

        static ShuttleQuote Best(FreightDirection direction, UnClass dangerous, bool takesDanger, long fare, MapPoint gate)
        {
            var s = new CarShuttles();
            ShuttleTrain train = ShuttleTrain.Of(new Core.Assets.VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 10);
            ShuttleLine line = s.Keep(7, train, gate.X, gate.Z, 20_000f, 0f, 600f, 600f, 1_200, 0);
            s.SetEnds(line, (2, 400, 2), (0, 0, 0), 1, 0);
            var sites = new[] { new RollingRoadSite { Line = 7, Gate = gate, RailwayEnd = new MapPoint(20_000, 0), DangerousGoods = takesDanger } };
            var rule = new RollingRoadRule { FareCents = fare };
            // 72 km/h everywhere.
            int Drive(MapPoint a, MapPoint b) => (int)(Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2)) / 20);
            return RollingRoads.Best(s, sites, new MapPoint(0, 0), new MapPoint(20_000, 0), direction, dangerous, Drive, 3_000, rule, 0, Tps);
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

        [Test]
        public void DangerousLoadsRideOnlyWhereTheyMay()
        {
            var gate = new MapPoint(2_000, 0);
            Assert.That(Best(FreightDirection.Export, UnClass.C3, false, 0, gate).Ok, Is.False);
            Assert.That(Best(FreightDirection.Export, UnClass.C3, true, 0, gate).Ok, Is.True);
            Assert.That(Best(FreightDirection.Export, UnClass.C14, true, 0, gate).Ok, Is.False, "explosives never");
        }
    }
}
