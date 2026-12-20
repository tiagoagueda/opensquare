using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Real lines opened on streets already built (issues #1272, #1288): their stops, their depot and the part of them that runs.</summary>
    public class RealLineImportTests
    {
        World m_World;
        TrafficSide m_Side;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Real Line Import Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            TransportRules.Current = null;
            BusStopRules.Current = null;
            m_Side = GameSetup.Current.TrafficSides.Road;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current.TrafficSides.Road = m_Side;
            MapSession.Close();
            m_World.Dispose();
            TransportRules.Current = null;
        }

        void Street(string preset, float fromX, float toX, float z)
        {
            new BuildRoadCommand(Bezier3.Line(new float3(fromX, 0f, z), new float3(toX, 0f, z)), RoadPresets.Get(preset)).Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
        }

        static RealLine Line(TransitMode mode, params (float x, float z)[] stops)
        {
            var line = new RealLine { Source = "osm", Id = "1", Label = "1", Mode = mode };
            foreach ((float x, float z) in stops)
            {
                line.Stops.Add(new RealStop { Id = "s" + line.Stops.Count, Position = new System.Numerics.Vector2(x, z) });
            }

            return line;
        }

        ImportTransitLinesCommand Import(RealLine line)
        {
            m_World.GetOrCreateSystemManaged<LaneNetworkSystem>().Update();
            m_World.GetOrCreateSystemManaged<TrafficSystem>().Update();
            var command = new ImportTransitLinesCommand(new List<RealLine> { line });
            command.Apply(Em, 0);
            return command;
        }

        static string Why(ImportTransitLinesCommand command) => string.Join(" ", command.Reasons);

        List<float3> Stops()
        {
            var at = new List<float3>();
            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(Em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.Kind == TransportFacilityKind.BusStop) at.Add(f.Position);
            }

            return at;
        }

        [Test]
        public void ATramLineIsNotGivenADepotOnTrackThatDoesNotJoinItsOwn()
        {
            Street(RoadPresets.TramStreet, -400f, 400f, 0f);
            Street(RoadPresets.TramStreet, -400f, 400f, 600f);
            bool placed = false;
            foreach ((float3 position, float yaw) in TransportEditor.DepotPlaces(Em, TransportCatalog.Type("tram.depot"), new[] { new float3(0f, 0f, 600f) }, 400))
            {
                if (TransportEditor.Place(Em, TransportCatalog.Type("tram.depot"), position, yaw, 0, true, out _, out _) == Entity.Null) continue;
                placed = true;
                break;
            }

            Assert.That(placed, Is.True, "the other network's depot");
            ImportTransitLinesCommand command = Import(Line(TransitMode.Tram, (-250f, 0f), (0f, 0f), (250f, 0f)));
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
            Assert.That(command.DepotsPlaced, Is.EqualTo(1), "one on its own track");
        }

        /// <summary>Builds a tram line's two tracks as the city import does from OpenStreetMap: two one-way tram ways 3 m apart, no street beside them (#1327).</summary>
        void TramWays(string extraTags)
        {
            var osm = new System.Text.StringBuilder("<osm version=\"0.6\">");
            for (int track = 0; track < 2; track++)
            {
                string lat = track == 0 ? "0" : "0.000027";
                osm.Append($"<node id=\"{track * 2 + 1}\" lat=\"{lat}\" lon=\"-0.0045\"/><node id=\"{track * 2 + 2}\" lat=\"{lat}\" lon=\"0.0045\"/>");
                (int from, int to) = track == 0 ? (1, 2) : (4, 3); // eastwards on the south track
                osm.Append($"<way id=\"{track + 1}\"><nd ref=\"{from}\"/><nd ref=\"{to}\"/><tag k=\"railway\" v=\"tram\"/><tag k=\"oneway\" v=\"yes\"/><tag k=\"electrified\" v=\"contact_line\"/>{extraTags}</way>");
            }

            osm.Append("</osm>");
            var network = Core.Roads.Osm.OsmStreetNetwork.Read(new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(osm.ToString())), 0, 0,
                new System.Numerics.Vector2(-1000, -1000), new System.Numerics.Vector2(1000, 1000), false);
            var build = new ImportStreetsCommand(network);
            build.Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
            Assert.That(build.Refused, Is.Zero);
            Assert.That(build.Segments, Is.GreaterThan(0));
        }

        [TestCase("", "steel", TestName = "ATramLineOnItsOwnTrackRuns")]
        [TestCase("<tag k=\"guide_rail\" v=\"centre\"/>", "guided", TestName = "AGuidedTramLineOnItsOwnTrackRuns")]
        public void ATramLineOnItsOwnTrackRuns(string tags, string what)
        {
            // Guided trams are in a package, on sale since 2007: today's calendar, and the package open.
            using EntityQuery clock = Em.CreateEntityQuery(typeof(SimClock));
            Em.SetComponentData(clock.GetSingletonEntity(), SimClock.Create(7, OpenSquare.Core.Calendar.GameCalendar.DefaultStartMs));
            AssetCatalog before = AssetCatalog.Current;
            using ModPackage package = ModPackage.Open(System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages", "core.vehicles-guided-trams"));
            try
            {
                AssetCatalog.Current = AssetCatalog.Build(new[] { package });
                TramWays(tags);
                ImportTransitLinesCommand command = Import(Line(TransitMode.Tram, (-300f, 1.5f), (0f, 1.5f), (300f, 1.5f)));
                Assert.That(command.Opened, Is.EqualTo(1), what + ": " + Why(command));
                Assert.That(command.Shortened, Is.Zero, what);
                Assert.That(command.StopsPlaced, Is.EqualTo(3), what);
                Assert.That(command.LeftOut, Is.Empty, what);
            }
            finally
            {
                AssetCatalog.Current = before;
                TransitVehicleCatalog.Refresh(before);
            }
        }

        [TestCase(TransitMode.Bus, RoadPresets.LocalStreet, TestName = "ABusLineCallsAtItsOwnStopsEachWay")]
        [TestCase(TransitMode.Tram, RoadPresets.TramStreet, TestName = "ATramLineCallsAtItsOwnStopsEachWay")]
        public void ALineCallsAtItsOwnStopsEachWay(TransitMode mode, string street)
        {
            Street(street, -400f, 400f, 0f);
            RealLine line = Line(mode, (-250f, -5f), (0f, -5f), (250f, -5f));
            line.Back.AddRange(Line(mode, (250f, 5f), (0f, 5f), (-250f, 5f)).Stops);
            ImportTransitLinesCommand command = Import(line);
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
            Assert.That(command.StopsPlaced, Is.EqualTo(6), "three each way");
            Assert.That(Stops().FindAll(s => s.z > 0f).Count, Is.EqualTo(3), "none of the way back's was taken for unused (#1318)");
            int lines = 0;
            foreach ((Entity e, BusLine _) in TransportEditor.Lines(Em))
            {
                lines++;
                Assert.That(Em.HasBuffer<BusLineReturnStop>(e), Is.True);
                DynamicBuffer<BusLineReturnStop> back = Em.GetBuffer<BusLineReturnStop>(e);
                Assert.That(back.Length, Is.EqualTo(3));
                foreach (BusLineReturnStop s in back) Assert.That(Em.GetComponentData<TransportFacility>(s.Stop).Position.z, Is.GreaterThan(0f));
                Assert.That(Em.GetComponentData<TransportFacility>(back[0].Stop).Position.x, Is.GreaterThan(200f), "from the far end");
            }

            Assert.That(lines, Is.EqualTo(1));
        }

        [Test]
        public void ATramStopGoesToItsTrackAndNotToANearerStreet()
        {
            Street(RoadPresets.TramTrack, -400f, 400f, 0f);
            Street(RoadPresets.LocalStreet, -400f, 400f, 20f);
            ImportTransitLinesCommand command = Import(Line(TransitMode.Tram, (-250f, 12f), (250f, 12f)));
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
        }

        [TestCase(0.2f, TestName = "ATramStopGoesToItsTrackWhereARoadRunsRightAlongIt")]
        [TestCase(-0.5f, TestName = "ATramStopGoesToItsTrackWhereARoadOverlapsItsEdge")]
        public void ATramStopGoesToItsTrackWhereARoadRunsAlongIt(float gap)
        {
            // As Paris T5 has it: the place for the stop, beside the track, is on the road next to it.
            float track = RoadPresets.Get(RoadPresets.TramTrack).HalfWidth, street = RoadPresets.Get(RoadPresets.LocalStreet).HalfWidth;
            Street(RoadPresets.TramTrack, -400f, 400f, 0f);
            Street(RoadPresets.LocalStreet, -400f, 400f, track + gap + street);
            float z = track + TransportEditor.StopSetback;
            ImportTransitLinesCommand command = Import(Line(TransitMode.Tram, (-250f, z), (0f, z), (250f, z)));
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
            Assert.That(command.Shortened, Is.Zero);
            Assert.That(command.StopsPlaced, Is.EqualTo(3));
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(Em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.Kind != TransportFacilityKind.BusStop) continue;
                Assert.That(TransportEditor.BesideTramTrack(Em, e), Is.True, $"the stop at {f.Position}");
            }
        }

        [Test]
        public void AStopIsItsTracksAlsoWhereAnotherRoadsCentreLineIsNearer()
        {
            // As Paris T6 has it: a street drawn over the track's edge, its middle close to the stop.
            float track = RoadPresets.Get(RoadPresets.TramTrack).HalfWidth;
            Street(RoadPresets.TramTrack, -400f, 400f, 0f);
            var beside = new float3(0f, 0f, track + TransportEditor.StopSetback);
            Entity stop = TransportEditor.Place(Em, TransportCatalog.Type("bus.stop"), beside, 0f, 0, true, out string reason, out _);
            Assert.That(reason, Is.Null);
            // Built elsewhere and moved there: the road tool would not lay it over the track, as the import does.
            Street(RoadPresets.LocalStreet, -400f, 400f, 300f);
            Entity e = RoadNetworkEditor.FindSegment(Em, new float3(0f, 0f, 300f), 5f, out float _);
            RoadSegment moved = Em.GetComponentData<RoadSegment>(e);
            moved.Curve = Bezier3.Line(new float3(-400f, 0f, track + 1f), new float3(400f, 0f, track + 1f));
            Em.SetComponentData(e, moved);
            Assert.That(TransportEditor.FindStopRoad(Em, new float3(0f, 0f, track), TransportEditor.StopSnapRadius, out _), Is.EqualTo(e), "its middle is the nearer");
            Assert.That(TransportEditor.BesideTramTrack(Em, stop), Is.True);
        }

        [Test]
        public void ALineWithNoTrackOnTheMapIsNamedWithTheReason()
        {
            Street(RoadPresets.LocalStreet, -400f, 400f, 0f);
            ImportTransitLinesCommand command = Import(Line(TransitMode.Tram, (-250f, 0f), (250f, 0f)));
            Assert.That(command.Opened, Is.Zero);
            Assert.That(command.Refused, Is.EqualTo(1));
            Assert.That(command.LeftOut.Count, Is.EqualTo(1));
            Assert.That(command.LeftOut[0].Reason, Is.EqualTo("There is no tram track near its stops on the map."));
        }

        [Test]
        public void ARealStopStandsOnARoadDrawnWithoutAPavement()
        {
            Street(RoadPresets.CountryLane, -400f, 400f, 0f);
            ImportTransitLinesCommand command = Import(Line(TransitMode.Bus, (-250f, 5f), (250f, 5f)));
            Assert.That(command.StopsPlaced, Is.EqualTo(2), Why(command));
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
        }

        [Test]
        public void ALineThatIsCutRunsOnItsLongestPart()
        {
            Street(RoadPresets.LocalStreet, -800f, 200f, 0f);
            Street(RoadPresets.LocalStreet, -800f, 200f, 600f); // not joined to the first
            ImportTransitLinesCommand command = Import(Line(TransitMode.Bus, (-600f, 5f), (-300f, 5f), (0f, 5f), (0f, 605f)));
            Assert.That(command.Opened, Is.EqualTo(1), Why(command));
            Assert.That(command.Shortened, Is.EqualTo(1));
        }

        [Test]
        public void AShortenedLineLeavesNoStopsItDoesNotCallAt()
        {
            Street(RoadPresets.LocalStreet, -800f, 200f, 0f);
            Street(RoadPresets.LocalStreet, -800f, 200f, 600f); // not joined to the first
            ImportTransitLinesCommand command = Import(Line(TransitMode.Bus, (-600f, 5f), (-300f, 5f), (0f, 5f), (0f, 605f)));
            Assert.That(command.Shortened, Is.EqualTo(1), Why(command));
            Assert.That(Stops().Count, Is.EqualTo(3), "not the one across the gap (#1318)");
            Assert.That(command.StopsPlaced, Is.EqualTo(3));
        }

        [Test]
        public void ARefusedLineLeavesNoStopsButThoseThereBefore()
        {
            // Two streets that do not join, a stop on each: no part of the line has two stops.
            Street(RoadPresets.LocalStreet, -400f, 400f, 0f);
            Street(RoadPresets.LocalStreet, -400f, 400f, 600f);
            Assert.That(TransportEditor.Place(Em, TransportCatalog.Type("bus.stop"), new float3(0f, 0f, 5f), 0f, 0, true, out _, out _), Is.Not.EqualTo(Entity.Null));
            List<float3> before = Stops();
            ImportTransitLinesCommand command = Import(Line(TransitMode.Bus, (0f, 5f), (0f, 605f)));
            Assert.That(command.Opened, Is.Zero);
            Assert.That(command.StopsPlaced, Is.Zero);
            Assert.That(Stops(), Is.EqualTo(before), "the stop that was there, which the line would have used, stays (#1318)");
        }

        [TestCase(TrafficSide.Right, -1)]
        [TestCase(TrafficSide.Left, 1)]
        public void AStopPositionOnTheCentreLineGoesToTheKerbItsLineRunsBeside(TrafficSide side, int north)
        {
            GameSetup.Current.TrafficSides.Road = side;
            Street(RoadPresets.LocalStreet, -400f, 400f, 0f);
            Import(Line(TransitMode.Bus, (-250f, 0f), (250f, 0f))); // eastwards
            List<float3> stops = Stops();
            Assert.That(stops.Count, Is.EqualTo(2));
            foreach (float3 stop in stops) Assert.That(stop.z * north, Is.GreaterThan(1f), side + "-hand traffic");
        }
    }
}
