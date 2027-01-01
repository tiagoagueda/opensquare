using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.UI;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The rolling roads' lines, trains, ramps and lorry parks (#1363, <see cref="RollingRoadLines"/>) and what is said of them. Plain .NET.</summary>
    public class RollingRoadLinesTests
    {
        static readonly YardTrack Track = new YardTrack(RailRules.StandardGaugeMm, false, false);
        static readonly (long id, MapPoint at)[] Ends = { (77, new MapPoint(9_000, 0)) };

        [SetUp, TearDown]
        public void Reset()
        {
            ResetRules();
            FreightTrains.Clear();
            RailRules.Current = null;
        }

        static TerminalModel Ramp(long key, bool goods = false, float metres = 320f)
        {
            TerminalModel t = Terminal(key, new MapPoint(2_000, 0), 400f, Place(LoadingPlaceKind.RollingRoadRamp));
            TerminalTrack track = t.Tracks[0];
            track.Length = metres;
            track.HasPlace = false;
            track.HasRamp = true;
            t.Tracks[0] = track;
            if (!goods) return t;
            t.Tracks.Insert(0, new TerminalTrack { Role = FreightTrackRole.Loading, Length = 400f, HasPlace = true });
            t.Places.Add(Place(LoadingPlaceKind.ContainerPad));
            return t;
        }

        static List<FreightLinePlan> Plan(TerminalModel t, Func<long, long, bool> lorriesReach = null, HashSet<int> used = null) => FreightServicePlan.Lines(
            new[] { new FreightPlace { Key = t.Key, At = t.Gate, Work = t } }, new FreightPlace[0], Ends, used ?? new HashSet<int>(), (_, __) => true, lorriesReach);

        [Test]
        public void OnlyLorriesWithDriversRide()
        {
            foreach (DeliveryVehicle v in Enum.GetValues(typeof(DeliveryVehicle)))
            {
                Assert.That(RollingRoadLines.MayRide(v), Is.EqualTo(v == DeliveryVehicle.RigidLorry || v == DeliveryVehicle.ArticulatedLorry), v.ToString());
            }
        }

        [Test]
        public void ATerminalWithARampHasALineForLorriesAndNoneForGoods()
        {
            FreightLinePlan line = Plan(Ramp(3)).Single();
            Assert.That(line.Service, Is.EqualTo(TerminalServiceKind.RollingRoad));
            Assert.That((line.Number, line.Yard, line.End), Is.EqualTo((FreightRouting.LineOf(3, TerminalServiceKind.RollingRoad), 3L, 77L)));
            Assert.That(line.Trains, Is.GreaterThan(0));
        }

        [Test]
        public void ARampChangesNoGoodsLine()
        {
            TerminalModel without = Ramp(3, true);
            without.Places.RemoveAll(p => p.Kind == LoadingPlaceKind.RollingRoadRamp);
            without.Tracks.RemoveAll(t => t.HasRamp);
            FreightLinePlan goods = Plan(without).Single();
            List<FreightLinePlan> both = Plan(Ramp(3, true));
            Assert.That(both.Count, Is.EqualTo(2));
            Assert.That((both[0].Number, both[0].Service, both[0].End), Is.EqualTo((goods.Number, TerminalServiceKind.Goods, goods.End)));
            Assert.That(both[1].Service, Is.EqualTo(TerminalServiceKind.RollingRoad));
            Assert.That(both[1].Number, Is.Not.EqualTo(both[0].Number));
        }

        [Test]
        public void GoodsTrainsShareOnlyWithARollingRoadThatRuns()
        {
            TerminalModel t = Ramp(3, true);
            int alone = FreightRouting.TrainsOf(t, TerminalServiceKind.Goods, FreightTrackRules.Current, lorries: false);
            List<FreightLinePlan> both = Plan(t);
            Assert.That(both[0].Trains, Is.LessThan(alone));
            Assert.That(both[0].Trains + both[1].Trains, Is.EqualTo(alone), "one number for both");
            FreightLinePlan goods = Plan(t, (_, __) => false).Single();
            Assert.That((goods.Service, goods.Trains), Is.EqualTo((TerminalServiceKind.Goods, alone)), "no train takes its lorries: the goods lose none");
        }

        [Test]
        public void AClosedTerminalUnloadsButBoardsNobodyAndKeepsItsQueue()
        {
            const int tps = 30;
            var shuttles = new CarShuttles();
            ShuttleTrain train = ShuttleTrain.Of(new VehicleSpec { CarriesVehicles = new[] { "lorry" } }, 2);
            ShuttleLine line = shuttles.Keep(7, train, 0f, 0f, 1_000f, 0f, 600f, 600f, 3_600, 0);
            shuttles.SetEnds(line, (1, 200, 1), default, 1, 0);
            Assert.That(shuttles.Book(7, 1, ShuttleVehicle.Lorry, 1, 0, tps, ticket: 5), Is.True);
            ulong tick = 10_000;
            Assert.That(shuttles.CarryBeyond(line, 0, tick), Is.EqualTo(1));
            Assert.That(shuttles.Book(7, 0, ShuttleVehicle.Lorry, 1, tick, tps, ticket: 6), Is.True);
            for (int i = 0; i < 100; i++) shuttles.Work(line, 0, 0, tick += tps, tps, departsTick: 0);
            Assert.That((line.DrivenOff, line.Runs[0].Aboard, line.Ends[0].Vehicles), Is.EqualTo((1L, 0, 1)), "closed");
            for (int i = 0; i < 100; i++) shuttles.Work(line, 0, 0, tick += tps, tps);
            Assert.That((line.Runs[0].Aboard, line.Ends[0].Vehicles, line.Stranded), Is.EqualTo((1, 0, 0L)), "open again");
        }

        [Test]
        public void ALorryRidesHalfOfTheTripBeyondTheMap()
        {
            Assert.That(RollingRoadLines.RideSeconds(6_000f, 4_000), Is.EqualTo(2_500f).Within(0.01f), "500 s to the edge and half of there and back");
            Assert.That(RollingRoadLines.RideSeconds(0f, 0), Is.Zero);
        }

        [Test]
        public void NoLineWithoutAGateAConnectionOrAWay()
        {
            TerminalModel gateless = Ramp(3), apart = Ramp(3);
            gateless.GateLanes = 0;
            apart.RampConnected = false;
            Assert.That(Plan(gateless), Is.Empty);
            Assert.That(Plan(apart), Is.Empty);
            Assert.That(Plan(Ramp(3), (_, __) => false), Is.Empty);
            Assert.That(Plan(Ramp(3), used: new HashSet<int> { FreightRouting.LineOf(3, TerminalServiceKind.RollingRoad) }), Is.Empty, "never two lines of one number");
        }

        [Test]
        public void TrainsLeaveNoMoreOftenThanTheyComeBack()
        {
            Assert.That(RollingRoadLines.HeadwaySeconds(2, 0f, 0, 0), Is.EqualTo(FreightRouting.HeadwaySeconds(2)));
            Assert.That(RollingRoadLines.HeadwaySeconds(1, 0f, 90_000, 10_000), Is.EqualTo(100_000));
            Assert.That(RollingRoadLines.HeadwaySeconds(2, 0f, 90_000, 10_000), Is.EqualTo(50_000));
            Assert.That(RollingRoadLines.HeadwaySeconds(1, 6_000f, 90_000, 0), Is.EqualTo(91_000), "6 km there and back, a quarter longer, at 15 m/s");
        }

        [Test]
        public void ItsTrainIsWagonsForOneLorryEach()
        {
            using ModPackage germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            using ModPackage parts = ModPackage.Open(Path.Combine(Packages, "core.freight-parts"));
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new[] { germany, parts }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            TerminalModel t = Ramp(1);
            TransitVehicleType train = RollingRoadLines.Train(catalog, Track, t, FreightTrackRules.Current, null);
            Assert.That(train, Is.Not.Null);
            Assert.That(train.Mode, Is.EqualTo(TransitMode.Freight));
            Assert.That(train.MiddleAssetId, Does.StartWith("core.freight-parts/rolling-road-wagon"));
            Assert.That(train.LengthMetres, Is.LessThanOrEqualTo(320f));

            ShuttleTrain places = RollingRoadLines.Places(catalog, train);
            int wagons = train.Cars - train.EndCars;
            Assert.That(wagons, Is.GreaterThan(5));
            Assert.That((places.Carriers, places.Places, places.PlacesFor(ShuttleVehicle.Lorry), places.PlacesFor(ShuttleVehicle.Car)), Is.EqualTo((wagons, wagons, wagons, 0)));

            // A save makes the same train up again.
            Assert.That(FreightRunRecord.Of(0, 0, TerminalServiceKind.RollingRoad, train, StockClass.None, 0).OwnTrain(catalog)?.Id, Is.EqualTo(train.Id));

            RollingRoadFigures f = RollingRoadLines.Figures(catalog, t, train, ShuttleRules.Default);
            Assert.That(f.Lorries, Is.EqualTo(wagons), "the figures are the train's own");
            Assert.That(f.TrainMetres, Is.EqualTo(train.LengthMetres).Within(0.5f));
            Assert.That(f.Missing, Is.Null);

            // Nothing carries lorries on this track.
            Assert.That(RollingRoadLines.Train(AssetCatalog.Build(new[] { germany }, errors), Track, t, FreightTrackRules.Current, null), Is.Null);
            Assert.That(RollingRoadLines.Places(new AssetCatalog(), train), Is.Null);
            Assert.That(RollingRoadLines.Places(catalog, null), Is.Null);
        }

        [Test]
        public void TheRampGoesToTheNearerEndOfTheTrack()
        {
            PlatformTrack track = PlatformTrack.Of(Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f)),
                RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current, 1435)));
            PlaceRule rule = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp);
            track.StartDeadEnd = track.EndDeadEnd = false;
            Assert.That(RollingRoadLines.AtEnd(track, 200f, rule, out _, out _), Is.False);

            track.EndDeadEnd = true;
            Assert.That(RollingRoadLines.AtEnd(track, 20f, rule, out float from, out float to), Is.True);
            Assert.That((from, to), Is.EqualTo((track.Length - rule.MinLength, track.Length)), "the only one, however far");

            track.StartDeadEnd = true;
            RollingRoadLines.AtEnd(track, 20f, rule, out from, out to);
            Assert.That((from, to), Is.EqualTo((0f, rule.MinLength)));
            Assert.That(rule.MinLength, Is.EqualTo(30f));
            Assert.That(rule.Enabled, Is.True);

            // What the tool offers, the checks allow.
            var ramp = new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, From = from, To = to, Side = 1, Width = rule.Width.Preferred };
            Assert.That(LoadingPlaceChecks.OnTrack(ramp, track, FreightTrackRole.Loading, false, null, null, null, null).Allowed, Is.True);
            Assert.That(LoadingPlaceChecks.OnTrack(ramp, track, FreightTrackRole.Siding, true, null, null, null, null).Allowed, Is.False, "not at a firm's siding");
        }

        [Test]
        public void TheLorryParkShowsWhoWaits()
        {
            TerminalModel t = Ramp(1);
            t.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 6 });
            t.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 2 });
            t.Stores.Add(Store(FreightStorageKind.Stockpile, 10));
            Assert.That(RollingRoadLines.Bays(t), Is.EqualTo(8));

            Assert.That(RollingRoadLines.ParkFill(0, 8), Is.Zero);
            Assert.That(RollingRoadLines.ParkFill(1, 8), Is.EqualTo(2));
            Assert.That(RollingRoadLines.ParkFill(1, 1_000), Is.EqualTo(1), "one is seen");
            Assert.That(RollingRoadLines.ParkFill(20, 8), Is.EqualTo(FreightPartPoses.FillSteps));

            var pieces = new List<PartPiece>();
            FreightPartModels.Pieces(FreightStorageKind.LorryPark, 48f, 21f, 0, TankProduct.None, 0f, pieces);
            int bays = pieces.Count;
            Assert.That(bays, Is.GreaterThan(2));
            RollingRoadLines.Park(pieces, 0f);
            Assert.That(pieces.Count, Is.EqualTo(bays));
            RollingRoadLines.Park(pieces, 0.5f);
            Assert.That(pieces.Count, Is.EqualTo(bays + (int)Math.Round(bays * 0.5f)));
            Assert.That(pieces[bays].Id, Is.EqualTo(Deliveries.AssetId(DeliveryVehicle.ArticulatedLorry)));
            Assert.That((pieces[bays].Across, pieces[bays].Along), Is.EqualTo((pieces[0].Across, pieces[0].Along)));
        }

        [Test]
        public void LorriesStillDrivingThereDoNotQueue()
        {
            var end = new ShuttleTerminal();
            end.Waiting.Add(new ShuttleArrival { Kind = ShuttleVehicle.Lorry, Count = 2, ArrivesTick = 100 });
            end.Waiting.Add(new ShuttleArrival { Kind = ShuttleVehicle.Lorry, Count = 1, ArrivesTick = 101 });
            Assert.That(RollingRoadLines.Queue(end, 100), Is.EqualTo((2, 1)));
        }

        [Test]
        public void ATerminalForLorriesOnlyLacksNoPlaceForGoods()
        {
            Assert.That(Ramp(1).Missing, Is.Not.Null, "goods trains have nothing to do there");
            Assert.That(RollingRoadLines.GoodsMissing(Ramp(1)), Is.Null);
            Assert.That(RollingRoadLines.OnlyRamp(Ramp(1, true)), Is.False);
            TerminalModel empty = Terminal(1, default, 400f);
            Assert.That(RollingRoadLines.GoodsMissing(empty), Is.EqualTo(empty.Missing));

            TerminalModel gateless = Ramp(1);
            gateless.GateLanes = 0;
            Assert.That(RollingRoadFacts.Missing(gateless, false), Does.Contain("gate"));
            Assert.That(RollingRoadFacts.Missing(Ramp(1), true), Is.Null);
            Assert.That(RollingRoadFacts.Missing(Ramp(1), false), Does.Contain("No train for lorries"), "nothing is missing, but no train comes");
        }

        /// <summary>The figures of the gate's line stand where they belong (#2120): it said "10 of 0 m of queueing lane taken; room for 200 m lorries".</summary>
        [Test]
        public void TheGateSaysHowMuchLaneIsTakenAndHowManyLorriesFit()
        {
            var figures = new RollingRoadFigures { Booths = 2, LaneMetres = 200 };
            Assert.That(RollingRoadFacts.CheckIn(figures, 0, 20), Does.EndWith("0 m of 200 m of queueing lane taken; room for 10 lorries"));
        }

        [Test]
        public void TheRealLorriesAreSaidOnlyWhereOneIsDrawnForSeveral()
        {
            Assert.That(RollingRoadFacts.DrawnFor(3, 3, 60_000), Is.Null);
            Assert.That(RollingRoadFacts.DrawnFor(0, 0, 0), Is.Null);
            Assert.That(RollingRoadFacts.DrawnFor(3, 42, 840_000), Is.EqualTo("Drawn for 42 lorries with 840 t of goods"));
        }

        [Test]
        public void TheCardSaysHowFullEachTrainIs()
        {
            var run = new ShuttleRun { BoundFor = 1, Lorries = new[] { 1, 1, 0 }, Cars = new int[3], Coaches = new int[3] };
            Assert.That(RollingRoadFacts.Train(run, 3, 0), Is.EqualTo("2 of 3 lorry places taken\non their way out of the map"));
            Assert.That(RollingRoadFacts.Train(run, 3, 1), Does.EndWith("on their way in"));
            Assert.That(RollingRoadFacts.Train(null, 3, 0), Is.EqualTo("0 of 3 lorry places taken"));
            Assert.That(RollingRoadFacts.Queue(1, 0), Is.EqualTo("1 lorry queueing"));
            Assert.That(RollingRoadFacts.Queue(3, 2), Is.EqualTo("3 lorries queueing\n2 lorries on their way here"));
        }

        [Test]
        public void WhereNobodyQueuesTheCardSaysWhy()
        {
            var line = new ShuttleLine();
            Assert.That(RollingRoadFacts.NobodyQueues(line), Is.EqualTo("No lorry with goods to or from beyond the map has come by yet"));
            line.Note(RollingRoads.NoneBetter);
            Assert.That(RollingRoadFacts.NobodyQueues(line), Is.EqualTo("The last lorry went by road. The road is better for this lorry"));
            line.Note(RollingRoads.ClosedNow);
            Assert.That(RollingRoadFacts.NobodyQueues(line), Does.EndWith("The terminal was closed"));
            line.Note(null);
            Assert.That(RollingRoadFacts.NobodyQueues(line), Is.Null, "the last one took the train");
            Assert.That((line.Asked, line.Taken), Is.EqualTo((3L, 1L)));
            Assert.That(RollingRoadFacts.Choices(line), Is.EqualTo("3 lorries could choose the train since the city was opened, 1 took it"));
        }

        [Test]
        public void AMovedRampIsAChangeOfTheTracks()
        {
            TerminalModel a = Ramp(1), b = Ramp(1);
            a.HasRampStop = b.HasRampStop = true;
            Assert.That(TerminalModel.TracksMark(new[] { a }), Is.EqualTo(TerminalModel.TracksMark(new[] { b })));
            b.RampX = 50f;
            Assert.That(TerminalModel.TracksMark(new[] { a }), Is.Not.EqualTo(TerminalModel.TracksMark(new[] { b })));
        }
    }
}
