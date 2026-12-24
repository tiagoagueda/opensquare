using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lines at drawn platforms (#1392, plan P6): the platform each call gets (A1: free, fits, kept; the player's pin),
    /// the line tool's refusals (too short, the terminus parking grade A7) and the longest train with the platform that
    /// sets it, where trains stand (the platform's middle on its own track, so its doors are at the platform), and the
    /// calls saved with the lines (<c>transport.facilities</c> version 19).
    /// </summary>
    public class LinePlatformTests
    {
        const float TrackLength = 600f;
        const float From = 200f, To = 450f;

        /// <summary>Left of a track drawn towards +x: +z.</summary>
        const sbyte Left = -1, Right = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("line platforms");

        [TearDown]
        public void TearDown()
        {
            if (m_Sloped) MapSession.Close();
            m_Sloped = false;
            m_World.Dispose();
        }

        bool m_Sloped;

        /// <summary>Ground rising evenly along x, <c>grade</c> metres a metre: the road builder takes its heights from the ground.</summary>
        sealed class Incline : IHeightSource
        {
            readonly float m_Grade;

            public Incline(float grade) => m_Grade = grade;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 at = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + m_Grade * at.x;
                }
            }

            public void Dispose()
            {
            }
        }

        void Slope(float grade)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Incline(grade)), "Incline");
            m_Sloped = true;
        }

        static CrossSection MainLine()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        Entity Track(float z = 0f, float rise = 0f)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, rise, z)), MainLine(),
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(325f, rise * 325f / TrackLength, z), RoadSpec.SnapRadius, out _);
        }

        Entity Draw(float z, sbyte side, float from = From, float to = To, float width = 8f, float y = 0f)
        {
            var command = new DrawPlatformCommand(new float3(325f, y, z), from, to, side, width);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            return command.Platform;
        }

        Entity StationOf(Entity platform) => Em.GetComponentData<Platform>(platform).Station;

        static TransitVehicleType Train(float metres) =>
            new TransitVehicleType { Id = "test.train", Mode = TransitMode.HeavyRail, LengthMetres = metres, Cars = 8, Doors = 16 };

        /// <summary>A line of the catalog's main-line train calling at <paramref name="stops"/>, numbered <paramref name="number"/>.</summary>
        Entity Line(int number, LineShape shape, params Entity[] stops)
        {
            Entity line = Em.CreateEntity(typeof(BusLine));
            PersistentIds.Assign(Em, line);
            TransitVehicleType train = TransitVehicleCatalog.DefaultFor(TransitMode.HeavyRail);
            // The city's own operator: a line the national operator runs is changed only through the state.
            Em.SetComponentData(line, new BusLine
            {
                Number = number, Buses = 1, Shape = (byte)shape, VehicleType = new FixedString32Bytes(train.Id),
                Operator = new FixedString32Bytes(TransitOperator.MunicipalId),
            });
            DynamicBuffer<BusLineStop> buffer = Em.AddBuffer<BusLineStop>(line);
            foreach (Entity s in stops) buffer.Add(new BusLineStop { Stop = s });
            return line;
        }

        LineCall CallOf(Entity line, int i) => Em.GetBuffer<LineCall>(line)[i];

        [Test]
        public void ABranchOffTrackALineCallsAtCostsTheLiveLineMarkup()
        {
            // #1532 (S6): idle track at the design price, 30 % more on the point end once a line calls there.
            Entity track = Track();
            Entity platform = Draw(0f, Left, 50f, 300f);
            var branch = new Bezier3(new float3(420f, 0f, 0f), new float3(470f, 0f, 0f), new float3(520f, 0f, -6f), new float3(580f, 0f, -22f));
            CrossSection single = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.Overhead, RailRules.Current).Id).Clone();
            single.SpeedLimit = 40f / 3.6f;
            long Cents() => RoadNetworkEditor.TrackSwitchCents(Em, branch, single, RoadVerticalMode.FollowTerrain, default);

            long idle = Cents();
            Assert.That(idle, Is.GreaterThan(0), "the branch lays a switch");
            Assert.That(RoadNetworkEditor.TrackInService(Em, new[] { track }), Is.False);

            Entity line = Line(1, LineShape.Loop, StationOf(platform));
            Assert.That(LinePlatforms.Refresh(Em, line), Is.True);
            Assert.That(RoadNetworkEditor.TrackInService(Em, new[] { track }), Is.True);
            long live = Cents();
            byte size = RailSwitches.ForLine(RailKind.Heavy, single.SpeedLimit);
            Assert.That(live, Is.GreaterThan(idle));
            Assert.That(live - idle, Is.EqualTo(StationPricing.TurnoutCents(size, RailKind.Heavy, true, true) - StationPricing.TurnoutCents(size, RailKind.Heavy, true, false)),
                "the live-line share of the point end and the overhead line, and nothing else");

            RoadPlan preview = RoadNetworkEditor.Plan(Em, branch, single, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(preview.SwitchCents, Is.EqualTo(live), "the preview shows what is charged");
        }

        [Test]
        public void ACallGetsAFreePlatformThatFitsAndKeepsIt()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right);
            Entity station = StationOf(a);
            Assert.That(StationOf(b), Is.EqualTo(station), "both sides of one track: one station (A2)");
            Assert.That(LinePlatforms.AtPlatforms(Em, station), Is.True);

            Entity first = Line(1, LineShape.Loop, station);
            Assert.That(LinePlatforms.Refresh(Em, first), Is.True);
            Assert.That(CallOf(first, 0).Stop, Is.EqualTo(station));
            Assert.That(CallOf(first, 0).Platform, Is.EqualTo(a), "of two free platforms alike, the first drawn");

            Entity second = Line(2, LineShape.Loop, station);
            LinePlatforms.Refresh(Em, second);
            Assert.That(CallOf(second, 0).Platform, Is.EqualTo(b), "the free one: the other is taken by line 1");

            Assert.That(LinePlatforms.Refresh(Em, first), Is.False, "kept: nothing changes");
            Assert.That(CallOf(first, 0).Platform, Is.EqualTo(a));
        }

        [Test]
        public void ThePlayerPinsAnotherPlatformAndTheGameKeepsIt()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right);
            Entity line = Line(1, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, line);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(a));

            var pin = new PinLinePlatformCommand(1, 0, (long)PersistentIds.Of(Em, b));
            Assert.That(pin.Validate(), Is.Null);
            pin.Apply(Em, 0);
            Assert.That(pin.Reason, Is.Null);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(b));
            Assert.That(CallOf(line, 0).Pinned, Is.True);
            LinePlatforms.Refresh(Em, line);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(b), "a pin stays");

            Assert.That(LinePlatforms.Pin(Em, line, 0, Entity.Null), Is.Null, "unpinned");
            Assert.That(CallOf(line, 0).Pinned, Is.False);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(b), "the game keeps what it has while it takes the line (A1)");

            Assert.That(LinePlatforms.Pin(Em, line, 3, b), Is.Not.Null, "no such stop");
        }

        [Test]
        public void APlatformRemovedIsReplacedByAnotherAtTheStation()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right);
            Entity line = Line(1, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, line);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(a));
            // Taken by force (the track gone under water): no refusal, the line picks again.
            StationEditor.RemovePlatform(Em, a);
            LinePlatforms.Refresh(Em, line);
            Assert.That(CallOf(line, 0).Platform, Is.EqualTo(b));
        }

        [Test]
        public void ThePlayerCannotRemoveAPlatformLinesStopAt()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right);
            Entity three = Line(3, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, three);
            Entity seven = Line(7, LineShape.Loop, StationOf(a));
            Assert.That(LinePlatforms.Pin(Em, seven, 0, a), Is.Null);
            Assert.That(CallOf(three, 0).Platform, Is.EqualTo(a));
            Assert.That(CallOf(seven, 0).Platform, Is.EqualTo(a), "pinned to the same platform");
            Assert.That(LinePlatforms.LinesAt(Em, a), Is.EqualTo(new List<int> { 3, 7 }));
            Assert.That(LinePlatforms.LinesAt(Em, b), Is.Empty);

            var refused = new RemovePlatformCommand(PlatformBuilds.DeckMiddle(Em, a), 1f);
            Assert.That(refused.Validate(), Is.Null);
            refused.Apply(Em, 0);
            Assert.That(refused.Removed, Is.False);
            Assert.That(refused.Reason, Is.EqualTo("Lines 3 and 7 stop here: re-route or pin them elsewhere first."));
            Assert.That(Em.Exists(a) && Em.HasComponent<Platform>(a), Is.True, "still there");

            var free = new RemovePlatformCommand(PlatformBuilds.DeckMiddle(Em, b), 1f);
            free.Apply(Em, 0);
            Assert.That(free.Removed, Is.True, "no line stops at the other platform");
        }

        [Test]
        public void TheLineToolSaysTheLongestTrainAndThePlatformThatSetsItAndRefusesLonger()
        {
            Track();
            Entity a = Draw(0f, Left, From, From + 160f);
            Entity b = Draw(0f, Right, From, From + 220f);
            Entity station = StationOf(a);
            var stops = new List<Entity> { station };

            Assert.That(LinePlatforms.Refusal(Em, stops, new[] { Train(200f) }, LineShape.Loop, Entity.Null, out LineTrainLimit limit), Is.Null,
                "the 220 m platform takes 200 m trains");
            Assert.That(limit.Metres, Is.EqualTo(220f).Within(0.1f));
            Assert.That(limit.Call, Is.EqualTo(0));
            Assert.That(LinePlatforms.PlatformOf(Em, limit), Is.EqualTo(b));

            string refused = LinePlatforms.Refusal(Em, stops, new[] { Train(260f) }, LineShape.Loop, Entity.Null, out _);
            Assert.That(refused, Is.Not.Null, "no platform takes 260 m trains");
            StringAssert.Contains("Stop 1", refused);
        }

        [Test]
        public void ALineCannotEndAtAPlatformTooSteepForTrainsToStand()
        {
            Slope(0.01f); // 10 ‰: within the main line's grade, past its 2.5 ‰ parking grade
            Track(0f);
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(325f, 23.25f, 0f), RoadSpec.SnapRadius, out _);
            Entity a = Draw(0f, Left, y: 23.25f);
            Entity station = StationOf(a);
            string ends = LinePlatforms.Refusal(Em, new List<Entity> { station }, new[] { Train(150f) }, LineShape.Loop, Entity.Null, out _);
            Bezier3 laid = Em.GetComponentData<RoadSegment>(segment).Curve;
            Assert.That(ends, Is.Not.Null, $"a terminus there is refused (A7): the platform's grade {StationQueries.Plan(Em, a).Grade * 1000f:0.0} ‰, " +
                $"the track from {laid.A.y:0.00} to {laid.D.y:0.00} m, kind {Em.GetComponentData<Platform>(a).Kind}, at platforms {LinePlatforms.AtPlatforms(Em, station)}");
            StringAssert.Contains(LineCalls.TooSteepToEnd, ends);
        }

        [Test]
        public void TrainsStandOnTheTrackBesideThePlatformAtItsMiddle()
        {
            Track();
            Entity a = Draw(0f, Left);
            PlatformExtent extent = StationQueries.Extent(Em, a);
            PlatformStop stop = LinePlatforms.StopOf(Em, a);
            Assert.That(stop.Track.x, Is.EqualTo((From + To) * 0.5f).Within(0.5f), "centred on the platform's stretch");
            Assert.That(stop.Track.z, Is.EqualTo(extent.EdgeOffset - PlatformGeometry.TrackToEdge).Within(0.05f), "on the track whose edge it is (left: +z)");
            Assert.That(stop.Length, Is.EqualTo(To - From).Within(0.01f));
            Assert.That(stop.HeightMm.HasValue, Is.True, "a drawn platform has a height for the steps");
            Assert.That(stop.ScreenDoorSeconds, Is.EqualTo(0f));

            var input = new BusLineInput();
            var calls = new List<LineCall> { new LineCall { Stop = StationOf(a), Platform = a } };
            LinePlatforms.AddPlatformStops(Em, input, new List<Entity> { StationOf(a) }, calls, i => 42);
            Assert.That(input.Platforms.ContainsKey(42), Is.True);
            Assert.That(input.Platforms[42].back.HasValue, Is.False);
        }

        [Test]
        public void ABusStopWithoutPlatformsIsLeftAlone()
        {
            Entity stop = Em.CreateEntity(typeof(TransportFacility));
            Assert.That(LinePlatforms.AtPlatforms(Em, stop), Is.False);
            Assert.That(LinePlatforms.StationOfStop(Em, stop), Is.EqualTo(Entity.Null));
            Entity line = Line(1, LineShape.Loop, stop);
            Assert.That(LinePlatforms.Refresh(Em, line), Is.False);
            Assert.That(Em.HasBuffer<LineCall>(line), Is.False);
        }

        [Test]
        public void TheCallsAreSavedWithTheLines()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right);
            Entity line = Line(1, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, line);
            Assert.That(LinePlatforms.Pin(Em, line, 0, b), Is.Null);
            ulong lineId = PersistentIds.Of(Em, line), bId = PersistentIds.Of(Em, b);

            var sections = new SaveSection[]
            {
                new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
            };
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty);

            Entity loaded = Entity.Null, pinned = Entity.Null;
            using (EntityQuery q = Em.CreateEntityQuery(typeof(BusLine)))
            using (NativeArray<Entity> lines = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in lines)
                {
                    if (PersistentIds.Of(Em, e) == lineId) loaded = e;
                }
            }

            foreach (Entity p in StationQueries.Platforms(Em))
            {
                if (PersistentIds.Of(Em, p) == bId) pinned = p;
            }

            Assert.That(loaded, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.HasBuffer<LineCall>(loaded), Is.True);
            Assert.That(CallOf(loaded, 0).Platform, Is.EqualTo(pinned));
            Assert.That(CallOf(loaded, 0).Pinned, Is.True);
            Assert.That(CallOf(loaded, 0).Stop, Is.EqualTo(Em.GetComponentData<Platform>(pinned).Station));
        }

        /// <summary>#1511: the card greys a platform for the same reason the pin would be refused.</summary>
        [Test]
        public void TheCardsReasonIsThePinsOwn()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity b = Draw(0f, Right, From, From + 60f);
            Entity line = Line(1, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, line);
            Assert.That(LinePlatforms.PinRefusal(Em, line, 0, a), Is.Null);
            Assert.That(CallOf(line, 0).Pinned, Is.False, "asking pins nothing");
            string why = LinePlatforms.PinRefusal(Em, line, 0, b);
            Assert.That(why, Is.EqualTo(LinePlatforms.Pin(Em, line, 0, b)));
        }

        /// <summary>#1576: a click on a drawn platform opens the station's card; a click beside it does not.</summary>
        [Test]
        public void AClickOnAPlatformPicksItsStation()
        {
            Track();
            Entity a = Draw(0f, Left);
            float3 deck = PlatformBuilds.DeckMiddle(Em, a);
            var inspector = new UI.TransitStopInspector();
            var down = new UnityEngine.Ray(new UnityEngine.Vector3(deck.x, deck.y + 100f, deck.z), UnityEngine.Vector3.down);
            Assert.That(inspector.TryPick(Em, down, 101f, out UI.InspectTarget target, out float distance), Is.True);
            Assert.That(target.Entity, Is.EqualTo(StationOf(a)));
            Assert.That(distance, Is.EqualTo(100f).Within(3f));
            Assert.That(inspector.Exists(Em, target), Is.True);
            var beside = new UnityEngine.Ray(new UnityEngine.Vector3(deck.x, deck.y + 100f, deck.z + 60f), UnityEngine.Vector3.down);
            Assert.That(inspector.TryPick(Em, beside, 101f, out _, out _), Is.False);
        }

        /// <summary>#1511: the card shows a call each way, but one at the end of the line, and says which the player pinned.</summary>
        [Test]
        public void TheCardListsALinesCallsAtTheStation()
        {
            Track();
            Entity a = Draw(0f, Left);
            Entity line = Line(1, LineShape.Loop, StationOf(a));
            LinePlatforms.Refresh(Em, line);
            List<UI.StationCard.CallAt> calls = UI.StationCard.CallsAt(Em, line, StationOf(a));
            Assert.That(calls.Count, Is.EqualTo(1));
            Assert.That(calls[0].Platform, Is.EqualTo(a));
            Assert.That(calls[0].Pinned, Is.False);
            Assert.That(LinePlatforms.Pin(Em, line, 0, a), Is.Null);
            Assert.That(UI.StationCard.CallsAt(Em, line, StationOf(a))[0].Pinned, Is.True);
        }
    }
}
