using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Parcel places on drawn platforms (#1363, 2.19): where one may be drawn, that it follows its platform through every edit
    /// of the track and of the platform and closes while too little is left, its undo and its save.
    /// </summary>
    public class ParcelPlaceTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(), new TransportSaveSection(), new FreightTerminalSaveSection(),
        };

        const float TrackLength = 600f;
        const float PlatformFrom = 300f, PlatformTo = 450f;
        const float From = 330f, To = 410f;

        /// <summary>Left of a track drawn towards +x: +z.</summary>
        const sbyte Left = -1;

        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("parcel places");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        // ---- what the tests share ---------------------------------------------------------------------------------

        static CrossSection Rail(RailKind kind = RailKind.Heavy)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(kind, 1, Electrification.None, RailRules.Current).Id).Clone();
            if (kind == RailKind.Heavy) section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        Entity Track(float z = 0f, RailKind kind = RailKind.Heavy)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), Rail(kind), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return Segment(375f, z);
        }

        Entity Segment(float x, float z = 0f) => RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, z), RoadSpec.SnapRadius, out _);

        Entity Deck(Entity segment, float width = 6f, PlatformOptions options = default, float from = PlatformFrom, float to = PlatformTo, sbyte side = Left)
        {
            Entity platform = StationEditor.CreatePlatform(Em, segment, from, to, side, width, PlatformKind.Heavy, options);
            Assert.That(platform, Is.Not.EqualTo(Entity.Null));
            return platform;
        }

        static DrawLoadingPlaceCommand Parcels(float from = From, float to = To, sbyte side = Left, float z = 0f) =>
            new DrawLoadingPlaceCommand(new float3(375f, 0f, z), from, to, side, 6f, LoadingPlaceKind.ParcelPlatform, PlaceFlags.None, TankProduct.None);

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        /// <summary>A parcel place drawn on a platform beside a track.</summary>
        Entity Drawn(float from = From, float to = To)
        {
            DrawLoadingPlaceCommand draw = Do(Parcels(from, to));
            Assert.That(draw.Reason, Is.Null);
            return Only<LoadingPlace>();
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        LoadingPlace P(Entity place) => Em.GetComponentData<LoadingPlace>(place);

        /// <summary>The place after the terminals were brought up to date, as each simulation step does.</summary>
        LoadingPlace Followed(Entity place)
        {
            FreightEditor.FollowPlatforms(Em);
            return P(place);
        }

        void Resize(Entity platform, float from, float to)
        {
            Platform p = Em.GetComponentData<Platform>(platform);
            var resize = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, platform), from, to, p.Width);
            resize.Apply(Em, 2);
            Assert.That(resize.Platform, Is.EqualTo(platform), resize.Reason);
        }

        void RemovePlatform(Entity platform)
        {
            var remove = new RemovePlatformCommand(PlatformBuilds.DeckMiddle(Em, platform), 1f);
            remove.Apply(Em, 3);
            Assert.That(remove.Removed, remove.Reason);
        }

        string Closed(Entity place)
        {
            FreightQueries.PlatformStretch(Em, P(place), out string closed);
            return closed;
        }

        // ---- drawing ----------------------------------------------------------------------------------------------

        [Test]
        public void ItIsDrawnAlongAPlatformAndIsAParcelTerminalOfItsOwn()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            LoadingPlacePlan plan = FreightQueries.CheckPlatform(Em, segment, Parcels().Request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Warns, Is.False, plan.Reason);

            DrawLoadingPlaceCommand draw = Do(Parcels());
            Assert.That(draw.Reason, Is.Null);
            LoadingPlace p = P(Only<LoadingPlace>());
            Assert.That(p.Host, Is.EqualTo(LoadingHost.Platform));
            Assert.That(p.Platform, Is.EqualTo(platform));
            Assert.That(p.Segment, Is.EqualTo(segment));
            Assert.That(p.From, Is.EqualTo(From).Within(0.01f));
            Assert.That(p.To, Is.EqualTo(To).Within(0.01f));
            Assert.That(p.Width, Is.EqualTo(6f).Within(0.01f));
            Assert.That(p.EndA.x, Is.EqualTo(From).Within(0.05f), "its ends are points on the map");
            Assert.That(p.EndB.x, Is.EqualTo(To).Within(0.05f));
            Assert.That(p.EndA.y, Is.GreaterThan(1f), "on the deck, not on the rails");
            Assert.That(Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).Connection, Is.EqualTo(YardConnection.None), "there are no points to buy");
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.None), "its track stays the main line");
            Assert.That(FreightQueries.TryModel(Em, p.Terminal, out TerminalModel model), Is.True);
            Assert.That(model.Parcels, Is.True);
        }

        [Test]
        public void ItIsOnlyDrawnOnAPlatformThatCanTakeIt()
        {
            Entity segment = Track();
            Assert.That(Do(Parcels()).Reason, Is.Not.Null, "no platform");
            Entity platform = Deck(segment);
            Assert.That(Do(Parcels(side: 1)).Reason, Is.Not.Null, "the other side of the track");
            Assert.That(Do(Parcels(330f, 349f)).Reason, Is.EqualTo(FreightPlaceRules.TooShort));
            Assert.That(Do(Parcels(400f, 460f)).Reason, Is.Not.Null, "past the end of the platform");
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(Do(Parcels(330f, 350f)).Reason, Is.Null, "20 m is enough");
            Assert.That(Do(Parcels(340f, 400f)).Reason, Is.EqualTo(FreightQueries.PlaceThere));
            Assert.That(Do(Parcels(350f, 380f)).Reason, Is.Null, "right beside it");
            Only<FreightTerminal>();
            Assert.That(Em.Exists(platform));
        }

        [Test]
        public void AnOldPlatformIsRefusedUntilItsStationIsConverted()
        {
            Entity segment = Track();
            Deck(segment, options: new PlatformOptions { Legacy = true });
            DrawLoadingPlaceCommand draw = Do(Parcels());
            Assert.That(draw.Reason, Is.EqualTo("Convert the station first"));
            Assert.That(FreightQueries.Any(Em), Is.False);
        }

        [Test]
        public void TheWidthOfThePlatformCounts()
        {
            Entity segment = Track();
            Deck(segment, 5f);
            LoadingPlacePlan narrow = FreightQueries.CheckPlatform(Em, segment, Parcels().Request);
            Assert.That(narrow.Allowed, Is.True, narrow.Reason);
            Assert.That(narrow.Warns, Is.True, "6 m is better");
            Entity other = Track(300f);
            Deck(other, 3.5f);
            Assert.That(FreightQueries.CheckPlatform(Em, other, Parcels(z: 300f).Request).Reason, Is.EqualTo(FreightPlaceRules.TooNarrow));
        }

        [Test]
        public void PassengerLinesThereAreAWarning()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity line = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(line, new BusLine { Number = 7 });
            Em.AddBuffer<LineCall>(line).Add(new LineCall { Platform = platform });
            LoadingPlacePlan plan = FreightQueries.CheckPlatform(Em, segment, Parcels().Request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Warns, Is.True);
            Entity place = Drawn();
            Assert.That(FreightQueries.PassengerLines(Em, P(place)), Is.EqualTo(new List<int> { 7 }));
            Assert.That(FreightQueries.WarningOf(Em, place), Is.EqualTo(plan.Reason), "the card says it as well");
        }

        [Test]
        public void APlatformMayBeDrawnBesideItAsBefore()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Drawn();
            Assert.That(PlatformBuilds.Overlapping(Em, segment, Left, PlatformFrom, PlatformTo, platform), Is.EqualTo(Entity.Null), "a parcel place is no obstacle to its own platform");
            Assert.That(PlatformBuilds.Overlapping(Em, segment, Left, PlatformFrom, PlatformTo), Is.EqualTo(platform));
        }

        // ---- the terminal -----------------------------------------------------------------------------------------

        [Test]
        public void ItNeedsAGateAndAWayToTheLine()
        {
            Entity segment = Track();
            Deck(segment);
            Entity place = Drawn();
            Entity terminal = P(place).Terminal;
            Assert.That(FreightQueries.TryModel(Em, terminal, out TerminalModel model), Is.True);
            Assert.That(model.Missing, Is.EqualTo("It needs a gate or lorry docks"));
            Assert.That(model.Tracks.Count, Is.EqualTo(1));
            Assert.That(model.Tracks[0].Length, Is.EqualTo(To - From).Within(0.05f), "a train as long as the stretch");
            Assert.That(model.HasStop, Is.True);
            Assert.That(model.StopX, Is.EqualTo((From + To) * 0.5f).Within(0.1f));

            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = terminal, Centre = new float2(370f, 30f), Lanes = 1 });
            Assert.That(FreightQueries.TryModel(Em, terminal, out model), Is.True);
            Assert.That(model.Missing, Is.EqualTo("Its loading track does not reach a railway line"), "this track ends on the map; there are never points to choose");
        }

        [Test]
        public void ItHasNoPointsToPayFor()
        {
            Deck(Track());
            Entity terminal = P(Drawn()).Terminal;
            Assert.That(FreightQueries.IsParcels(Em, terminal), Is.True);
            SetTerminalConnectionCommand points = Do(new SetTerminalConnectionCommand(Em.GetComponentData<FreightTerminal>(terminal).Number, YardConnection.Signalled));
            Assert.That(points.Reason, Is.EqualTo(SetTerminalConnectionCommand.NoPoints));
            Assert.That(points.CostCents, Is.Zero);
            Assert.That(Em.GetComponentData<FreightTerminal>(terminal).Connection, Is.EqualTo(YardConnection.None));
        }

        [Test]
        public void ItsTrainsCallOnThePlatformsOwnTrack()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            Assert.That(FreightQueries.TryModel(Em, P(place).Terminal, out TerminalModel model), Is.True);
            PlatformStop? stop = FreightQueries.ParcelStop(Em, model);
            Assert.That(stop.HasValue, Is.True);
            Assert.That(stop.Value.Track.x, Is.EqualTo((From + To) * 0.5f).Within(0.1f));
            Assert.That(math.abs(stop.Value.Track.z), Is.LessThan(1f), "on the rails");
            Assert.That(stop.Value.Length, Is.EqualTo(To - From).Within(0.05f));
            RemovePlatform(platform);
            Assert.That(FreightQueries.TryModel(Em, P(place).Terminal, out model), Is.True);
            Assert.That(FreightQueries.ParcelStop(Em, model).HasValue, Is.False);
            Assert.That(model.Missing, Is.EqualTo(Closed(place)).And.Not.Null, "it says why it is closed");
        }

        [Test]
        public void GoodsPlacesNearItAreAnotherTerminal()
        {
            Entity segment = Track();
            Deck(segment);
            var pad = new DrawLoadingPlaceCommand(new float3(375f, 0f, 0f), 330f, 450f, 1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None);
            Assert.That(Do(pad).Reason, Is.Null);
            Assert.That(Do(Parcels()).Reason, Is.Null);
            Assert.That(FreightQueries.All<FreightTerminal>(Em).Count, Is.EqualTo(2));
        }

        // ---- following the platform -------------------------------------------------------------------------------

        [Test]
        public void ASplitOfTheTrackTakesItAlong()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            LoadingPlace before = P(place);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.Exists(segment), Is.False, "the track was split");
            Assert.That(Closed(place), Is.Null, "right after the cut, before anything followed");
            LoadingPlace p = Followed(place);
            Assert.That(p.Platform, Is.EqualTo(platform));
            Assert.That(p.Segment, Is.EqualTo(Segment(375f)));
            Assert.That(p.From, Is.EqualTo(From - 60f).Within(0.2f));
            Assert.That(p.To, Is.EqualTo(To - 60f).Within(0.2f));
            Assert.That(p.EndA, Is.EqualTo(before.EndA), "its two points are never moved");
            Assert.That(p.EndB, Is.EqualTo(before.EndB));
            Assert.That(FreightEditor.FollowPlatforms(Em), Is.False, "nothing more to do");
        }

        /// <summary>Two tracks end to end made one, as the road editor hands their platforms over; the joined one runs either way.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void AJoinTakesItAlong(bool reversed)
        {
            Track();
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(200f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Entity a = Segment(100f), b = Segment(400f);
            Assert.That(a, Is.Not.EqualTo(b));
            Entity platform = Deck(b, from: PlatformFrom - 200f, to: PlatformTo - 200f);
            Assert.That(Do(new DrawLoadingPlaceCommand(new float3(400f, 0f, 0f), From - 200f, To - 200f, Left, 6f, LoadingPlaceKind.ParcelPlatform, PlaceFlags.None, TankProduct.None)).Reason, Is.Null);
            Entity place = Only<LoadingPlace>();

            List<StationEditor.Taken> onA = StationEditor.TakeFrom(Em, a), onB = StationEditor.TakeFrom(Em, b);
            RoadSegment joined = Em.GetComponentData<RoadSegment>(a);
            float3 west = new float3(0f, 0f, 0f), east = new float3(TrackLength, 0f, 0f);
            joined.Curve = reversed ? Bezier3.Line(east, west) : Bezier3.Line(west, east);
            Em.SetComponentData(a, joined);
            if (reversed) StationEditor.CarryOverJoin(Em, onB, onA, a, true, true, 400f, 200f, TrackLength);
            else StationEditor.CarryOverJoin(Em, onA, onB, a, false, false, 200f, 400f, TrackLength);

            LoadingPlace p = Followed(place);
            Assert.That(Closed(place), Is.Null);
            Assert.That(p.Platform, Is.EqualTo(platform));
            Assert.That(p.Segment, Is.EqualTo(a));
            Assert.That(p.From, Is.EqualTo(reversed ? TrackLength - To : From).Within(0.2f));
            Assert.That(p.To, Is.EqualTo(reversed ? TrackLength - From : To).Within(0.2f));
            Assert.That(p.Side, Is.EqualTo(reversed ? (sbyte)1 : Left), "a track that runs the other way has it on the other side");
        }

        [Test]
        public void ItIsClampedToAPlatformResizedAtEitherEnd()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            Resize(platform, PlatformFrom, 390f);
            LoadingPlace p = Followed(place);
            Assert.That(p.From, Is.EqualTo(From).Within(0.1f));
            Assert.That(p.To, Is.EqualTo(390f).Within(0.1f));
            Resize(platform, 340f, 390f);
            p = Followed(place);
            Assert.That(p.From, Is.EqualTo(340f).Within(0.1f));
            Assert.That(p.To, Is.EqualTo(390f).Within(0.1f));
            Platform stub = Em.GetComponentData<Platform>(platform);
            stub.To = 355f;   // shorter than the platform tool would leave it
            Em.SetComponentData(platform, stub);
            Assert.That(Closed(place), Is.EqualTo("Too little of its platform is left"));
            Assert.That(FreightQueries.WarningOf(Em, place), Is.EqualTo(Closed(place)));
            FreightEditor.FollowPlatforms(Em);
            Resize(platform, PlatformFrom, PlatformTo);
            p = Followed(place);
            Assert.That(Closed(place), Is.Null, "open again");
            Assert.That(p.From, Is.EqualTo(From).Within(0.1f), "all of it: its points were kept");
            Assert.That(p.To, Is.EqualTo(To).Within(0.1f));
        }

        [Test]
        public void AClosedOneKeepsWhatIsLeftOfItsStretch()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            Resize(platform, PlatformFrom, 345f);
            Followed(place);
            Assert.That(Closed(place), Is.Not.Null, "15 m are left");
            Assert.That(Do(Parcels(320f, 345f)).Reason, Is.EqualTo(FreightQueries.PlaceThere), "it opens again over those 15 m");
            Assert.That(Do(Parcels(305f, 328f)).Reason, Is.Null, "beside them");
            Resize(platform, PlatformFrom, PlatformTo);
            LoadingPlace p = Followed(place);
            Assert.That(Closed(place), Is.Null);
            Assert.That(p.From, Is.EqualTo(From).Within(0.1f));
        }

        [Test]
        public void ItIsClosedWithoutAPlatformAndOpensWhenOneIsBack()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            RemovePlatform(platform);
            LoadingPlace p = Followed(place);
            Assert.That(Em.Exists(place), "it is closed, not gone");
            Assert.That(p.Platform, Is.EqualTo(Entity.Null));
            Assert.That(FreightQueries.PlatformStretch(Em, p, out string closed), Is.Zero);
            Assert.That(closed, Is.EqualTo("Its platform is gone"));
            Assert.That(FreightQueries.At<LoadingPlace>(Em, FreightQueries.Middle(Em, place), 1f), Is.EqualTo(place), "still there to be clicked and removed");

            Entity again = Deck(segment);
            p = Followed(place);
            Assert.That(Closed(place), Is.Null);
            Assert.That(p.Platform, Is.EqualTo(again));
            Assert.That(p.From, Is.EqualTo(From).Within(0.1f));
            Assert.That(p.To, Is.EqualTo(To).Within(0.1f));
        }

        [Test]
        public void APlatformAcrossTheTrackIsNotItsOwn()
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            Deck(segment, side: 1);
            RemovePlatform(platform);
            Followed(place);
            Assert.That(Closed(place), Is.Not.Null);
        }

        [Test]
        public void TheTrackTakenByForceLeavesItClosed()
        {
            Entity segment = Track();
            Deck(segment);
            Entity place = Drawn();
            Assert.That(RoadNetworkEditor.Bulldoze(Em, segment), Is.True, "a reservoir's water does not ask");
            LoadingPlace p = Followed(place);
            Assert.That(p.Segment, Is.EqualTo(Entity.Null));
            Assert.That(Closed(place), Is.Not.Null);
            Assert.That(Do(new RemoveLoadingPlaceCommand(FreightQueries.Middle(Em, place))).Reason, Is.Null);
            Assert.That(FreightQueries.Any(Em), Is.False);
        }

        // ---- undo and saves ---------------------------------------------------------------------------------------

        UndoBuildCommand Undo(ISimCommand command)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, q.GetSingleton<Core.SimClock>().CalendarMs, 1, 0.0);
            Assert.That(entry, Is.Not.Null, "it can be undone");
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.LoadingPlace));
            return Do((UndoBuildCommand)entry.Inverse);
        }

        [Test]
        public void DrawingAndResizingAreUndone()
        {
            Entity segment = Track();
            Deck(segment);
            DrawLoadingPlaceCommand draw = Do(Parcels());
            Assert.That(draw.Reason, Is.Null);
            Entity place = Only<LoadingPlace>();
            LoadingPlace before = P(place);
            ResizeLoadingPlaceCommand resize = Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, place), 310f, 440f, 6f));
            Assert.That(resize.Reason, Is.Null);
            Assert.That(P(place).To, Is.EqualTo(440f).Within(0.01f));
            Assert.That(P(place).EndB.x, Is.EqualTo(440f).Within(0.05f), "the player moved its points");
            Assert.That(Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, place), 310f, 500f, 6f)).Reason, Is.Not.Null, "past the platform");

            UndoBuildCommand undo = Undo(resize);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(P(place).From, Is.EqualTo(before.From));
            Assert.That(P(place).To, Is.EqualTo(before.To));
            Assert.That(P(place).EndA, Is.EqualTo(before.EndA));
            undo = Undo(draw);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(FreightQueries.Any(Em), Is.False);
        }

        /// <summary>What an area bulldoze took goes back into its old terminal, but not once that is one of the other sort.</summary>
        [Test]
        public void GoodsAndParcelsAreNotMixedByAnUndo()
        {
            Entity segment = Track();
            Deck(segment);
            Entity place = Drawn();
            Entity terminal = P(place).Terminal;
            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = terminal, Centre = new float2(370f, 60f), Lanes = 1 });
            FreightTerminalState parcels = FreightRecords.Taken(Em, place, out TransportFacility yard);
            FreightEditor.Remove(Em, place);
            Entity pile = FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.Stockpile, Terminal = terminal, Centre = new float2(420f, 90f), Size = new float2(20f, 20f) });
            FreightTerminalState goods = FreightRecords.Taken(Em, pile, out _);
            Assert.That(FreightRecords.PutBack(Em, parcels, yard, out string reason), Is.False);
            Assert.That(reason, Is.EqualTo(LoadingPlaceChecks.NotHere));

            FreightEditor.Remove(Em, pile);
            Assert.That(FreightRecords.PutBack(Em, parcels, yard, out reason), Is.True, reason);
            Assert.That(P(Only<LoadingPlace>()).Terminal, Is.EqualTo(terminal));
            Assert.That(FreightRecords.PutBack(Em, goods, yard, out reason), Is.False);
            Assert.That(reason, Is.EqualTo(FreightPartChecks.NotHere));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ItIsSavedOpenAndClosed(bool open)
        {
            Entity segment = Track();
            Entity platform = Deck(segment);
            Entity place = Drawn();
            if (!open) RemovePlatform(platform);
            LoadingPlace before = Followed(place);

            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty);

            place = Only<LoadingPlace>();
            LoadingPlace p = P(place);
            Assert.That(p.EndA, Is.EqualTo(before.EndA));
            Assert.That(p.EndB, Is.EqualTo(before.EndB));
            Assert.That(p.From, Is.EqualTo(before.From));
            Assert.That(p.To, Is.EqualTo(before.To));
            Assert.That(Closed(place) == null, Is.EqualTo(open));
            Assert.That(p.Platform == Entity.Null, Is.EqualTo(!open));
        }
    }
}
