using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn platforms under the area bulldozer (#1580): they go with roads and tracks, a station's as one thing with the
    /// track beside them; one cut by the rectangle, a landmark's and one lines stop at stay with their track; and one undo
    /// brings back the track, the platforms, the station and its parts as they were, for what the clearing gave back.
    /// </summary>
    public class AreaBulldozePlatformTests
    {
        const float TrackLength = 600f, From = 300f, To = 450f, Width = 8f;
        const sbyte Left = -1, Right = 1;

        World m_World;
        bool m_Editor;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("area platforms");
            // The railways are the town's, whatever ruleset an earlier test left loaded.
            Rules.Clear();
            RailRules rail = RailRules.Default();
            foreach (RailKind kind in System.Enum.GetValues(typeof(RailKind))) rail.SetOwner(kind, TransportOwner.Municipal);
            RailRules.Current = rail;
            RoadCostRules roads = RoadCostRules.Default();
            for (int i = 0; i < roads.Owners.Length; i++) roads.Owners[i] = TransportOwner.Municipal;
            RoadCostRules.Current = roads;
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = GameSession.IsScenarioEditor;
            GameSession.IsScenarioEditor = false;
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget.Receive("grants:test", 1_000_000_000_00);
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            Rules.Clear();
            m_World.Dispose();
        }

        static long Money => EconomySession.Current.Budget.BalanceCents;

        ulong Tick
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().Tick;
            }
        }

        Entity Track(float z)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), section, TerraformContext.ScenarioEditor, out _),
                Is.EqualTo(1), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        Entity Draw(float z, sbyte side, float from = From)
        {
            Track(z);
            var command = new DrawPlatformCommand(new float3(375f, 0f, z), from, To, side, Width);
            command.Apply(Em, Tick);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            return command.Platform;
        }

        /// <summary>Two tracks 40 m apart, a platform beside each on the sides facing each other, and a footbridge joining them into one station.</summary>
        void Station(out Entity a, out Entity b, out Entity bridge)
        {
            a = Draw(0f, Left);
            b = Draw(40f, Right);
            float3 pa = StationPartPlacer.PointOn(Em, a), pb = StationPartPlacer.PointOn(Em, b);
            var request = PartRequest.At(StationPartKind.Footbridge, (pa + pb) * 0.5f, pa, pb);
            var place = new PlacePartCommand(request.Kind, request.Point, 0f, request.Along, 0f, 0f, float.NaN, request.Links, editor: true);
            place.Apply(Em, Tick);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            bridge = place.Placed;
        }

        static AreaSelection All => AreaSelection.Drag(-50f, -50f, 700f, 100f);

        List<T> Commands<T>(AreaBulldoze.Found found, DemolitionFilter filter = DemolitionFilter.All) where T : class, ISimCommand
        {
            var list = new List<T>();
            foreach (AreaBulldoze.Item item in found.Select(filter, out _))
            {
                if (item.Command is T c) list.Add(c);
            }

            return list;
        }

        Platform P(Entity e) => Em.GetComponentData<Platform>(e);

        int Count<T>()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return q.CalculateEntityCount();
        }

        Entity ById(ulong id) => PieceSave.Known(Em).TryGetValue(id, out Entity e) ? e : Entity.Null;

        RestorePlatformsCommand UndoOf(ClearPlatformsCommand clear, ulong tick)
        {
            UndoLedger.Note(Em, clear, GovernanceActors.LocalPlayer);
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(clear, 0, tick, 0.0);
            Assert.That(entry?.Kind, Is.EqualTo(UndoKind.AreaClearPlatforms));
            var undo = (RestorePlatformsCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Issuer = GovernanceActors.LocalPlayer;
            return undo;
        }

        [Test]
        public void AStationGoesWithItsTrackAndOneUndoBringsItAllBack()
        {
            Station(out Entity a, out Entity b, out Entity bridge);
            Entity station = Em.GetComponentData<Platform>(a).Station;
            StationEditor.Rename(Em, station, "Rossio");
            RoadNetworkEditor.SetTrackRestrictions(Em, new[] { (Em.GetComponentData<Platform>(b).Segment, 50f) });
            Platform wasA = Em.GetComponentData<Platform>(a), wasB = Em.GetComponentData<Platform>(b);
            Bezier3 curve = Em.GetComponentData<RoadSegment>(wasB.Segment).Curve;
            ulong idA = PersistentIds.Of(Em, a), idB = PersistentIds.Of(Em, b), idBridge = PersistentIds.Of(Em, bridge), idStation = PersistentIds.Of(Em, station),
                idTrack = PersistentIds.Of(Em, wasB.Segment);
            RoadCrossSectionInfo wasTrack = Em.GetComponentData<RoadCrossSectionInfo>(wasB.Segment);
            Assert.That(wasTrack.Overhead, Is.Not.EqualTo(OverheadWires.None), "track under wires");
            wasTrack.TrackGaugeMm = 1000;
            wasTrack.Lamps = LampChoice.Dark;
            Em.SetComponentData(wasB.Segment, wasTrack);
            Entity end = Em.GetComponentData<RoadSegment>(wasB.Segment).End;
            ulong idEnd = PersistentIds.Of(Em, end);
            Em.AddComponentData(end, new RoadJunctionSettings { Settings = new JunctionSettings { SwitchSize = 1 } });
            int nodes = Count<RoadNode>();
            long before = Money;

            AreaBulldoze.Found found = AreaBulldoze.Find(Em, All);
            Assert.That(Commands<BulldozeRoadCommand>(found), Is.Empty, "the tracks go with their platforms");
            List<ClearPlatformsCommand> clears = Commands<ClearPlatformsCommand>(found, DemolitionFilter.Roads);
            Assert.That(clears.Count, Is.EqualTo(1), "one station, one thing, with roads and tracks");
            Assert.That(Commands<ClearPlatformsCommand>(found, DemolitionFilter.All & ~DemolitionFilter.Roads), Is.Empty);
            Assert.That(found.Count(DemolitionFilter.Roads), Is.EqualTo(4), "two platforms, two tracks");
            Assert.That(found.PlatformsStay, Is.EqualTo(0));

            ClearPlatformsCommand clear = clears[0];
            Assert.That(clear.Validate(), Is.Null);
            clear.Apply(Em, Tick);
            Assert.That(clear.PlatformsRemoved, Is.EqualTo(2), clear.Reason);
            Assert.That(clear.TracksRemoved, Is.EqualTo(2), clear.Reason);
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That(Count<Station>() + Count<StationPart>() + Count<RoadSegment>() + Count<RoadNode>(), Is.EqualTo(0));
            Assert.That(Money, Is.EqualTo(before + clear.RefundCents));

            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Entity lanes = Em.CreateEntity();
            Em.AddComponentData(lanes, new LaneNetworkSingleton());
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(undo.Undone, Is.EqualTo(2));
            Assert.That(Money, Is.EqualTo(before), "what the clearing gave back is paid again");
            Assert.That(Count<RoadSegment>(), Is.EqualTo(2));
            Assert.That(Count<RoadNode>(), Is.EqualTo(nodes));
            Assert.That(Count<Station>(), Is.EqualTo(1));

            Entity backA = ById(idA), backB = ById(idB), backBridge = ById(idBridge), backStation = ById(idStation);
            Platform nowA = Em.GetComponentData<Platform>(backA), nowB = Em.GetComponentData<Platform>(backB);
            Assert.That(nowA.Station, Is.EqualTo(backStation));
            Assert.That(nowB.Station, Is.EqualTo(backStation));
            Assert.That(Em.GetComponentData<Station>(backStation).Name.ToString(), Is.EqualTo("Rossio"));
            Assert.That((nowB.From, nowB.To, nowB.Side, nowB.Width, nowB.CostCents), Is.EqualTo((wasB.From, wasB.To, wasB.Side, wasB.Width, wasB.CostCents)));
            Assert.That((nowA.From, nowA.To, nowA.Side), Is.EqualTo((wasA.From, wasA.To, wasA.Side)));
            Assert.That(PersistentIds.Of(Em, nowB.Segment), Is.EqualTo(idTrack));
            Assert.That(math.distance(Em.GetComponentData<RoadSegment>(nowB.Segment).Curve.D, curve.D), Is.LessThan(1e-3f));
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, nowB.Segment)), Is.EqualTo(50), "signed as it was");
            RoadCrossSectionInfo nowTrack = Em.GetComponentData<RoadCrossSectionInfo>(nowB.Segment);
            Assert.That((nowTrack.Overhead, nowTrack.TrackGaugeMm, nowTrack.Lamps), Is.EqualTo((wasTrack.Overhead, wasTrack.TrackGaugeMm, wasTrack.Lamps)), "wired and gauged as it was");
            Assert.That(JunctionEditor.Get(Em, ById(idEnd)).SwitchSize, Is.EqualTo(1), "its end as the player set it");
            Assert.That(Em.Exists(lanes), "the lanes that run are not dropped by the undo");
            Assert.That(StationEditor.LinksOf(Em, backBridge), Is.EquivalentTo(new[] { backA, backB }));
            Assert.That(RoadNetworkEditor.FindSegment(Em, new float3(100f, 0f, 40f), 1f, out _), Is.EqualTo(nowB.Segment), "found on the map again");
            RoadSegment laid = Em.GetComponentData<RoadSegment>(nowB.Segment);
            Assert.That(Em.GetBuffer<NodeSegment>(laid.Start).Length, Is.EqualTo(1));

            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours), "once only");
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(2));
        }

        [Test]
        public void APlatformTheRectangleCutsStaysWithItsTrack()
        {
            Draw(0f, Left);
            // All of the track, and the platform but for its back.
            AreaBulldoze.Found found = AreaBulldoze.Find(Em, AreaSelection.Drag(-50f, -50f, 700f, 5f));
            Assert.That(found.Items, Is.Empty);
            Assert.That(found.PlatformsStay, Is.EqualTo(1));

            // All of the platform, and part of its track: the platform goes, the track stays.
            found = AreaBulldoze.Find(Em, AreaSelection.Drag(280f, -50f, 470f, 50f));
            List<ClearPlatformsCommand> clears = Commands<ClearPlatformsCommand>(found);
            Assert.That(clears.Count, Is.EqualTo(1));
            Assert.That(clears[0].Tracks, Is.Empty);
            clears[0].Apply(Em, Tick);
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That(Count<RoadSegment>(), Is.EqualTo(1));

            UndoOf(clears[0], Tick).Apply(Em, Tick);
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void APlatformALineStopsAtStaysWithItsTrack()
        {
            Entity platform = Draw(0f, Left, from: 200f);   // 250 m: the line's train is 175 m long
            Entity station = Em.GetComponentData<Platform>(platform).Station;
            Entity line = Em.CreateEntity(typeof(BusLine));
            PersistentIds.Assign(Em, line);
            Em.SetComponentData(line, new BusLine
            {
                Number = 7, Buses = 1, Shape = (byte)LineShape.Loop, VehicleType = new FixedString32Bytes(TransitVehicleCatalog.DefaultFor(TransitMode.HeavyRail).Id),
                Operator = new FixedString32Bytes(TransitOperator.MunicipalId),
            });
            Em.AddBuffer<BusLineStop>(line).Add(new BusLineStop { Stop = station });
            LinePlatforms.Refresh(Em, line);
            Assert.That(LinePlatforms.LinesAt(Em, platform), Is.EqualTo(new[] { 7 }));

            AreaBulldoze.Found found = AreaBulldoze.Find(Em, All);
            Assert.That(found.Items, Is.Empty);
            Assert.That(found.PlatformsStay, Is.EqualTo(1));
        }

        [Test]
        public void ALandmarksPlatformStaysWithItsTrack()
        {
            StationEditor.CreatePlatform(Em, Track(0f), From, To, Left, Width, PlatformKind.Heavy, new PlatformOptions { Exempt = true });
            AreaBulldoze.Found found = AreaBulldoze.Find(Em, All);
            Assert.That(found.Items, Is.Empty);
            Assert.That(found.PlatformsStay, Is.EqualTo(1));

            // Even when the command names it.
            var named = new ClearPlatformsCommand(new[] { PlatformBuilds.DeckMiddle(Em, StationQueries.Platforms(Em)[0]) }, new[] { new float3(100f, 0f, 0f) });
            named.Apply(Em, Tick);
            Assert.That(named.Taken, Is.Null);
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void ATrackBuiltInItsPlaceSinceRefusesTheUndoWhole()
        {
            Draw(0f, Left);
            ClearPlatformsCommand clear = Commands<ClearPlatformsCommand>(AreaBulldoze.Find(Em, All))[0];
            clear.Apply(Em, Tick);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(200f, 0f, -80f), new float3(200f, 0f, 80f)), TerraformContext.ScenarioEditor, out _), Is.EqualTo(1));
            long money = Money;
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(RoadNetworkEditor.BuiltInTheWay));
            Assert.That(Count<RoadSegment>(), Is.EqualTo(1), "only the new road");
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That(Money, Is.EqualTo(money));
        }

        [Test]
        public void ATrackLaidAlongItsLineSinceRefusesTheUndo()
        {
            Draw(0f, Left);
            ClearPlatformsCommand clear = Commands<ClearPlatformsCommand>(AreaBulldoze.Find(Em, All))[0];
            clear.Apply(Em, Tick);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(50f, 0f, 0f), new float3(550f, 0f, 0f)), TerraformContext.ScenarioEditor, out _), Is.EqualTo(1));
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(RoadNetworkEditor.BuiltInTheWay));
            Assert.That(Count<RoadSegment>(), Is.EqualTo(1), "only the new road");
        }

        [Test]
        public void ATrackThatStayedAndWasCutSinceRefusesTheUndoAndLeavesNoStation()
        {
            Draw(0f, Left);
            ClearPlatformsCommand clear = Commands<ClearPlatformsCommand>(AreaBulldoze.Find(Em, AreaSelection.Drag(280f, -50f, 470f, 50f)))[0];
            Assert.That(clear.Tracks, Is.Empty);
            clear.Apply(Em, Tick);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(375f, 0f, 0f), 2f), Is.Not.EqualTo(Entity.Null), "the track is two pieces now");
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(ClearedPlatforms.TrackChanged));
            Assert.That(Count<Station>() + Count<Platform>(), Is.EqualTo(0));
        }

        /// <summary>A container pad beside a track, put there as it is.</summary>
        Entity Pad(Entity track, float from, float to, sbyte side, LoadingPlaceKind kind = LoadingPlaceKind.ContainerPad)
        {
            FreightFixtures.ResetRules();
            return FreightEditor.PutPlace(Em, new LoadingPlace
            {
                Kind = kind, Host = LoadingHost.Track, Segment = track, From = from, To = to, Side = side, Width = 20f, Terminal = FreightEditor.NewTerminal(Em, 0),
            });
        }

        ClearPlatformsCommand Cleared(Entity platform, params float3[] tracks)
        {
            var clear = new ClearPlatformsCommand(new[] { PlatformBuilds.DeckMiddle(Em, platform) }, tracks);
            clear.Apply(Em, Tick);
            return clear;
        }

        [Test]
        public void TheTrackComesBackWithItsFreightRole()
        {
            Entity platform = Draw(0f, Left);
            Assert.That(FreightEditor.RestoreRole(Em, P(platform).Segment, FreightTrackRole.Holding, out string reason), Is.True, reason);
            ClearPlatformsCommand clear = Cleared(platform, new float3(100f, 0f, 0f));
            Assert.That(clear.TracksRemoved, Is.EqualTo(1), clear.Reason);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(FreightQueries.RoleOf(Em, P(StationQueries.Platforms(Em)[0]).Segment), Is.EqualTo(FreightTrackRole.Holding));
        }

        [Test]
        public void ATrackWithALoadingPlaceStaysAndIsNotLaidAgain()
        {
            Entity platform = Draw(0f, Left);
            Entity track = P(platform).Segment, pad = Pad(track, From, To, Right);
            ClearPlatformsCommand clear = Cleared(platform, new float3(100f, 0f, 0f));
            Assert.That(clear.PlatformsRemoved, Is.EqualTo(1));
            Assert.That(clear.TracksRemoved, Is.EqualTo(0));
            Assert.That(clear.Reason, Is.EqualTo(FreightGuard.PlaceOnTrack));
            Assert.That(Em.Exists(track) && Em.Exists(pad), Is.True);

            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            FreightEditor.Remove(Em, pad);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, track), Is.True);
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(ClearedPlatforms.TrackChanged), "it is not the clearing's to bring back");
            Assert.That(Count<RoadSegment>(), Is.EqualTo(0));
        }

        [Test]
        public void ALoadingPlaceBuiltWhereThePlatformStoodRefusesTheUndo()
        {
            Entity platform = Draw(0f, Left);
            Entity track = P(platform).Segment;
            ClearPlatformsCommand clear = Cleared(platform);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Pad(track, From + 50f, To + 50f, Left);
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(FreightGuard.PlaceThere));
            Assert.That(StationQueries.Any(Em), Is.False);
        }

        /// <summary>A stockpile, put there as it is.</summary>
        Entity Stockpile(float2 centre)
        {
            FreightFixtures.ResetRules();
            return FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.Stockpile, Terminal = FreightEditor.NewTerminal(Em, 0), Centre = centre, Size = new float2(20f, 20f) });
        }

        /// <summary>The undo is refused by the goods terminals' guard: nothing is laid, nothing paid.</summary>
        void RefusedByGoods(RestorePlatformsCommand undo, int segments)
        {
            long money = Money;
            int nodes = Count<RoadNode>();
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(FreightGuard.CrossesPlace));
            Assert.That((Count<RoadSegment>(), Count<RoadNode>()), Is.EqualTo((segments, nodes)));
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That((Money, undo.ChargedCents), Is.EqualTo((money, 0L)));
        }

        void Done(RestorePlatformsCommand undo)
        {
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.FindSegment(Em, new float3(100f, 0f, 0f), 1f, out _), Is.Not.EqualTo(Entity.Null), "the track lies again");
        }

        [Test]
        public void AStoreBuiltOnTheLineSinceRefusesTheUndoWhole()
        {
            ClearPlatformsCommand clear = Cleared(Draw(0f, Left), new float3(100f, 0f, 0f));
            Assert.That(clear.TracksRemoved, Is.EqualTo(1), clear.Reason);
            RestorePlatformsCommand undo = UndoOf(clear, Tick);
            Entity store = Stockpile(new float2(375f, 0f));
            RefusedByGoods(undo, 0);

            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Refused));

            // Refused, it keeps its proof (#2006): with the store gone it goes through, once.
            FreightEditor.Remove(Em, store);
            Done(undo);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours), "once only");
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Gone));
        }

        [Test]
        public void AGateBuiltOnTheLineSinceRefusesTheUndo()
        {
            RestorePlatformsCommand undo = UndoOf(Cleared(Draw(0f, Left), new float3(100f, 0f, 0f)), Tick);
            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = FreightEditor.NewTerminal(Em, 0), Centre = new float2(375f, 0f), Lanes = 2 });
            RefusedByGoods(undo, 0);
        }

        // The other track is 25 m off, and a place on its near side 20 m wide: it reaches into the room of the line's trains.
        const float Beside = 25f;

        [Test]
        public void APlaceOfAnotherTrackReachingOverTheLineSinceRefusesTheUndo()
        {
            Entity other = Track(Beside);
            RestorePlatformsCommand undo = UndoOf(Cleared(Draw(0f, Right), new float3(100f, 0f, 0f)), Tick);
            Pad(other, From, To, Right);
            RefusedByGoods(undo, 1);
        }

        [Test]
        public void PartsThatStoodBesideTheTrackDoNotRefuseTheUndo()
        {
            Entity platform = Draw(0f, Right), pad = Pad(Track(Beside), From, To, Right);
            Stockpile(new float2(200f, 12f));   // nearer than one may be drawn now
            Done(UndoOf(Cleared(platform, new float3(100f, 0f, 0f)), Tick));
            Assert.That(Em.Exists(pad), Is.True);
        }

        [TestCase(320f, 400f, true, TestName = "APlaceMadeSmallerSinceDoesNotRefuseTheUndo")]
        [TestCase(200f, 450f, false, TestName = "APlaceMadeLongerSinceRefusesTheUndo")]
        public void APlaceResizedSince(float from, float to, bool allowed)
        {
            Entity platform = Draw(0f, Right), pad = Pad(Track(Beside), From, To, Right);
            RestorePlatformsCommand undo = UndoOf(Cleared(platform, new float3(100f, 0f, 0f)), Tick);
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(pad);
            (p.From, p.To) = (from, to);
            Em.SetComponentData(pad, p);
            if (allowed) Done(undo);
            else RefusedByGoods(undo, 1);
        }

        [Test]
        public void APlaceWhoseTrackWasCutSinceIsStillTheOneThatStood()
        {
            Entity platform = Draw(0f, Right), track = Track(Beside), pad = Pad(track, From, To, Right);
            RestorePlatformsCommand undo = UndoOf(Cleared(platform, new float3(100f, 0f, 0f)), Tick);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(100f, 0f, Beside), 2f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<LoadingPlace>(pad).Segment, Is.Not.EqualTo(track), "it is beside a piece of it now");
            Done(undo);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AGantryAndAStationClearedTogetherComeBackInEitherOrder(bool gantryFirst)
        {
            Entity platform = Draw(0f, Right), pad = Pad(Track(Beside), From, To, Right, LoadingPlaceKind.ContainerGantry);
            var remove = new RemoveLoadingPlaceCommand(FreightQueries.Middle(Em, pad));   // the bulldozer takes goods parts first
            remove.Apply(Em, Tick);
            Assert.That(remove.Remake, Is.Not.Null, remove.Reason);
            UndoLedger.Note(Em, remove, GovernanceActors.LocalPlayer);
            RestorePlatformsCommand undo = UndoOf(Cleared(platform, new float3(100f, 0f, 0f)), Tick);
            RestoreAreaFreightCommand goods = remove.Remake;
            goods.Issuer = GovernanceActors.LocalPlayer;

            if (!gantryFirst) Done(undo);
            goods.Apply(Em, Tick);
            Assert.That(goods.Undone, Is.EqualTo(1), goods.Reason);
            if (gantryFirst) Done(undo);
            Assert.That(Count<LoadingPlace>(), Is.EqualTo(1));
        }

        [Test]
        public void AnOlderStorePutBackOnTheLineRefusesTheUndo()
        {
            Entity store = Stockpile(new float2(375f, 0f));
            var remove = new RemoveFreightStorageCommand(new float3(375f, 0f, 0f));
            remove.Apply(Em, Tick);
            Assert.That(Em.Exists(store), Is.False, remove.Reason);
            UndoLedger.Note(Em, remove, GovernanceActors.LocalPlayer);
            RestorePlatformsCommand undo = UndoOf(Cleared(Draw(0f, Left), new float3(100f, 0f, 0f)), Tick);   // the track lay there in between
            RestoreAreaFreightCommand goods = remove.Remake;
            goods.Issuer = GovernanceActors.LocalPlayer;
            goods.Apply(Em, Tick);
            Assert.That(goods.Undone, Is.EqualTo(1), goods.Reason);
            RefusedByGoods(undo, 0);
        }

        [TestCase(HazardZones.PassClearance + 1f, null)]
        [TestCase(HazardZones.PassClearance - 1f, "low")]
        public void ATrackOnABridgeIsLaidOverAStoreItClears(float height, string low)
        {
            Entity track = Track(0f);
            RoadSegment s = Em.GetComponentData<RoadSegment>(track);
            float3 up = new float3(0f, height, 0f);
            s.Vertical = RoadVerticalMode.ConstantSlopeElevated;
            s.Curve = new Bezier3(s.Curve.A + up, s.Curve.B + up, s.Curve.C + up, s.Curve.D + up);
            Em.SetComponentData(track, s);
            foreach (Entity node in new[] { s.Start, s.End })
            {
                RoadNode n = Em.GetComponentData<RoadNode>(node);
                n.Position += up;
                Em.SetComponentData(node, n);
            }

            using var stream = new System.IO.MemoryStream();
            using var to = new System.IO.BinaryWriter(stream);
            RoadNetworkEditor.WriteTaken(Em, new[] { track }, to);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, track), Is.True);
            Stockpile(new float2(375f, 0f));
            stream.Position = 0;
            using var from = new System.IO.BinaryReader(stream);
            Assert.That(RoadNetworkEditor.LayAgain(Em, from, new List<Entity>()), Is.EqualTo(low == null ? null : FreightGuard.CrossesPlace));
            Assert.That(Count<RoadSegment>(), Is.EqualTo(low == null ? 1 : 0));
        }

        [Test]
        public void AnIslandGoesWholeAndComesBackWhole()
        {
            Track(0f);
            Track(-14f);
            var draw = new DrawIslandCommand(new float3(340f, 0f, 0f), new float3(340f, 0f, -14f), From, To, Right, 6f, 0, TerraformContext.ScenarioEditor, editor: true);
            draw.Apply(Em, Tick);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            ulong near = PersistentIds.Of(Em, draw.Platform), far = PersistentIds.Of(Em, IslandFaces.Other(Em, draw.Platform));

            List<ClearPlatformsCommand> clears = Commands<ClearPlatformsCommand>(AreaBulldoze.Find(Em, All));
            Assert.That(clears.Count, Is.EqualTo(1));
            clears[0].Apply(Em, Tick);
            Assert.That(Count<RoadSegment>(), Is.EqualTo(0), clears[0].Reason);
            UndoOf(clears[0], Tick).Apply(Em, Tick);
            Assert.That(ById(near), Is.Not.EqualTo(Entity.Null));
            Assert.That(IslandFaces.Other(Em, ById(near)), Is.EqualTo(ById(far)));
        }
    }
}
