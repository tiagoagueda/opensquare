using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Real lines and stops from GTFS and OpenStreetMap route relations, fitted to a map (issue #186). Small fixtures, no network.</summary>
    public class RealLinesTests
    {
        // A small feed: bus 28 there and back (one trip of three skips a stop), a loop, a metro whose platforms share a station, and a funicular.
        static Dictionary<string, string> Feed() => new Dictionary<string, string>
        {
            ["stops.txt"] =
                "﻿stop_id,stop_name,stop_lat,stop_lon,location_type,parent_station\r\n" +
                "A,\"Praça, A\",38.7000,-9.1400,0,\r\n" +
                "B,B,38.7010,-9.1400,0,\r\n" +
                "C,C,38.7020,-9.1400,0,\r\n" +
                "D,D,38.7030,-9.1400,0,\r\n" +
                "S1,Station one,38.7100,-9.1300,1,\r\n" +
                "S1a,Platform 1,38.7101,-9.1301,0,S1\r\n" +
                "S1b,Platform 2,38.7099,-9.1299,0,S1\r\n" +
                "S2,Station two,38.7200,-9.1300,1,\r\n" +
                "S2a,Platform 1,38.7201,-9.1301,0,S2\r\n",
            ["routes.txt"] =
                "route_id,route_short_name,route_long_name,route_type,route_color\n" +
                "r28,28,Praça - D,3,ff8800\n" +
                "loop,L,Round the block,3,\n" +
                "m1,,Blue line,1,0000FF\n" +
                "fun,F,Funicular,7,\n",
            ["trips.txt"] =
                "route_id,service_id,trip_id,direction_id,shape_id\n" +
                "r28,WD,t1,0,sh28\n" +
                "r28,WD,t2,0,sh28\n" +
                "r28,WD,t3,0,sh28\n" +
                "r28,WD,t4,1,\n" +
                "r28,SAT,t5,0,\n" +
                "loop,WD,l1,0,\n" +
                "m1,WD,m1a,0,\n" +
                "fun,WD,f1,0,\n",
            ["stop_times.txt"] =
                "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
                // Out of order on purpose: the sequence decides.
                "t1,07:10:00,07:10:00,B,2\n" +
                "t1,07:00:00,07:00:00,A,1\n" +
                "t1,07:20:00,07:20:00,C,3\n" +
                "t1,07:30:00,07:30:00,D,4\n" +
                "t2,08:00:00,08:00:00,A,1\n" +
                "t2,08:10:00,08:10:00,B,2\n" +
                "t2,08:20:00,08:20:00,C,3\n" +
                "t2,08:30:00,08:30:00,D,4\n" +
                "t3,12:00:00,12:00:00,A,1\n" +
                "t3,12:20:00,12:20:00,C,3\n" +
                "t3,12:30:00,12:30:00,D,4\n" +
                "t4,09:00:00,09:00:00,D,1\n" +
                "t4,09:30:00,09:30:00,A,2\n" +
                "t5,25:00:00,25:00:00,A,1\n" +
                "t5,25:30:00,25:30:00,D,2\n" +
                "l1,10:00:00,10:00:00,A,1\n" +
                "l1,10:05:00,10:05:00,B,2\n" +
                "l1,10:10:00,10:10:00,C,3\n" +
                "l1,10:15:00,10:15:00,A,4\n" +
                "m1a,07:30:00,07:30:00,S1a,1\n" +
                "m1a,07:35:00,07:35:00,S1b,2\n" +
                "m1a,07:40:00,07:40:00,S2a,3\n" +
                "f1,10:00:00,10:00:00,A,1\n" +
                "f1,10:05:00,10:05:00,B,2\n",
            ["shapes.txt"] =
                "shape_id,shape_pt_lat,shape_pt_lon,shape_pt_sequence\n" +
                "sh28,38.7000,-9.1400,1\n" +
                "sh28,38.7030,-9.1400,2\n",
        };

        static byte[] Zip(Dictionary<string, string> files, string folder = "")
        {
            using var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                foreach (KeyValuePair<string, string> f in files)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(folder + f.Key).Open(), new UTF8Encoding(false));
                    writer.Write(f.Value);
                }
            }

            return memory.ToArray();
        }

        // ---------------------------------------------------------------- GTFS

        [Test]
        public void GtfsRoutesBecomeLinesWithTheirMostCommonTrip()
        {
            List<RealLine> lines = GtfsFeed.Read(Feed());
            Assert.That(lines.Select(l => l.Label), Is.EqualTo(new[] { "28", "L", "Blue line" }), "the funicular has no mode in the game");

            RealLine bus = lines[0];
            Assert.That(bus.Mode, Is.EqualTo(TransitMode.Bus));
            Assert.That(bus.Source, Is.EqualTo("gtfs"));
            Assert.That(bus.Colour, Is.EqualTo(0xFF8800));
            Assert.That(bus.Stops.Select(s => s.Id), Is.EqualTo(new[] { "A", "B", "C", "D" }), "two trips of three call at B");
            Assert.That(bus.Stops[0].Name, Is.EqualTo("Praça, A"), "quoted fields keep their commas");
            Assert.That(bus.Shape, Is.EqualTo(LineShape.TwoWay));
            Assert.That(bus.PathMetres, Is.EqualTo(334f).Within(2f), "the shape's length");
        }

        [Test]
        public void GtfsHeadwaysComeFromTheBusiestService()
        {
            RealLine bus = GtfsFeed.Read(Feed())[0];
            Assert.That(bus.PeakMinutes, Is.EqualTo(60), "two departures between 7:00 and 9:00 on weekdays");
            Assert.That(bus.OffPeakMinutes, Is.EqualTo(240), "one between 10:00 and 16:00: six hours, kept to the game's longest headway");
        }

        [Test]
        public void AGtfsTripThatEndsWhereItBeganIsALoop()
        {
            RealLine loop = GtfsFeed.Read(Feed())[1];
            Assert.That(loop.Shape, Is.EqualTo(LineShape.Loop));
            Assert.That(loop.Stops.Select(s => s.Id), Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(loop.Colour, Is.EqualTo(-1));
        }

        [Test]
        public void GtfsTrainsCallAtTheStationNotThePlatform()
        {
            RealLine metro = GtfsFeed.Read(Feed())[2];
            Assert.That(metro.Mode, Is.EqualTo(TransitMode.Metro));
            Assert.That(metro.Stops.Select(s => s.Id), Is.EqualTo(new[] { "S1", "S2" }), "two platforms of one station are one call");
            Assert.That(metro.Stops[0].Latitude, Is.EqualTo(38.71).Within(1e-9));
        }

        [Test]
        public void AZippedFeedReadsTheSameEvenInAFolder()
        {
            List<RealLine> plain = GtfsFeed.Read(Feed());
            using var stream = new MemoryStream(Zip(Feed(), "feed/"));
            List<RealLine> zipped = GtfsFeed.Read(stream);
            Assert.That(zipped.Select(l => l.ToString()), Is.EqualTo(plain.Select(l => l.ToString())));
        }

        [Test]
        public void GtfsRouteTypesMapToModes()
        {
            Assert.That(RealLines.ModeOfGtfs(0), Is.EqualTo(TransitMode.Tram));
            Assert.That(RealLines.ModeOfGtfs(2), Is.EqualTo(TransitMode.CommuterRail));
            Assert.That(RealLines.ModeOfGtfs(11), Is.EqualTo(TransitMode.Trolleybus));
            Assert.That(RealLines.ModeOfGtfs(101), Is.EqualTo(TransitMode.HighSpeedRail));
            Assert.That(RealLines.ModeOfGtfs(109), Is.EqualTo(TransitMode.CommuterRail));
            Assert.That(RealLines.ModeOfGtfs(202), Is.EqualTo(TransitMode.Coach));
            Assert.That(RealLines.ModeOfGtfs(401), Is.EqualTo(TransitMode.Metro));
            Assert.That(RealLines.ModeOfGtfs(702), Is.EqualTo(TransitMode.Bus));
            Assert.That(RealLines.ModeOfGtfs(900), Is.EqualTo(TransitMode.Tram));
            Assert.That(RealLines.ModeOfGtfs(7), Is.Null, "funicular");
            Assert.That(RealLines.ModeOfGtfs(12), Is.Null, "monorail");
        }

        [Test]
        public void GtfsTimesMayRunPastMidnight()
        {
            Assert.That(GtfsFeed.ParseTime("07:05:30"), Is.EqualTo(7 * 3600 + 5 * 60 + 30));
            Assert.That(GtfsFeed.ParseTime("25:00:00"), Is.EqualTo(25 * 3600));
            Assert.That(GtfsFeed.ParseTime(""), Is.EqualTo(-1));
            Assert.That(GtfsFeed.ParseTime("7h"), Is.EqualTo(-1));
        }

        // ---------------------------------------------------------------- OSM

        const string Osm = @"<?xml version='1.0' encoding='UTF-8'?>
<osm version='0.6'>
  <relation id='10'>
    <member type='node' ref='1' role='stop'/>
    <member type='way' ref='100' role=''/>
    <member type='node' ref='2' role='stop_exit_only'/>
    <member type='node' ref='11' role='platform'/>
    <member type='node' ref='3' role='stop'/>
    <tag k='type' v='route'/><tag k='route' v='tram'/><tag k='ref' v='28'/><tag k='name' v='Tram 28: Martim Moniz =&gt; Campo Ourique'/>
  </relation>
  <relation id='11'>
    <member type='node' ref='3' role='stop'/>
    <member type='node' ref='1' role='stop'/>
    <tag k='type' v='route'/><tag k='route' v='tram'/><tag k='ref' v='28'/>
  </relation>
  <relation id='20'>
    <member type='node' ref='11' role='platform'/>
    <member type='node' ref='12' role='platform_entry_only'/>
    <tag k='type' v='route'/><tag k='route' v='train'/><tag k='service' v='high_speed'/><tag k='ref' v='AP'/>
  </relation>
  <relation id='30'>
    <member type='node' ref='1' role='forward'/>
    <member type='node' ref='4' role=''/>
    <member type='node' ref='2' role=''/>
    <member type='node' ref='1' role=''/>
    <tag k='type' v='route'/><tag k='route' v='bus'/><tag k='ref' v='9'/>
  </relation>
  <relation id='40'>
    <member type='node' ref='1' role='stop' lat='38.7' lon='-9.14'/>
    <member type='node' ref='99' role='stop' lat='38.71' lon='-9.14'/>
    <tag k='type' v='route'/><tag k='route' v='hiking'/>
  </relation>
  <relation id='50'>
    <member type='relation' ref='10'/>
    <member type='relation' ref='11'/>
    <tag k='type' v='route_master'/><tag k='route_master' v='tram'/><tag k='colour' v='#ffcc00'/><tag k='interval' v='00:12'/>
  </relation>
  <node id='1' lat='38.7000' lon='-9.1400'><tag k='name' v='Martim Moniz'/><tag k='railway' v='tram_stop'/></node>
  <node id='2' lat='38.7010' lon='-9.1400'><tag k='highway' v='bus_stop'/></node>
  <node id='3' lat='38.7020' lon='-9.1400'/>
  <node id='4' lat='38.7030' lon='-9.1400'><tag k='crossing' v='zebra'/></node>
  <node id='11' lat='38.7100' lon='-9.1300'/>
  <node id='12' lat='38.7200' lon='-9.1300'/>
</osm>";

        static List<RealLine> ReadOsm(string text = Osm) => OsmTransitRoutes.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)));

        [Test]
        public void OsmRoutesBecomeLinesWithTheirStopsInOrder()
        {
            List<RealLine> lines = ReadOsm();
            RealLine tram = lines.First(l => l.Id == "10");
            Assert.That(tram.Mode, Is.EqualTo(TransitMode.Tram));
            Assert.That(tram.Label, Is.EqualTo("28"));
            Assert.That(tram.Source, Is.EqualTo("osm"));
            Assert.That(tram.Stops.Select(s => s.Id), Is.EqualTo(new[] { "1", "2", "3" }), "stops only, not platforms or ways");
            Assert.That(tram.Stops[0].Name, Is.EqualTo("Martim Moniz"));
            Assert.That(tram.Colour, Is.EqualTo(0xFFCC00), "from its route master");
            Assert.That(tram.PeakMinutes, Is.EqualTo(12));
            Assert.That(tram.OffPeakMinutes, Is.EqualTo(12));
        }

        [Test]
        public void OsmKeepsTheDirectionWithMoreStopsFirst()
        {
            List<RealLine> lines = ReadOsm();
            List<RealLine> trams = lines.Where(l => l.Label == "28").ToList();
            Assert.That(trams.Select(l => l.Id), Is.EqualTo(new[] { "10", "11" }));
            Assert.That(RealLines.Distinct(lines).Count(l => l.Label == "28"), Is.EqualTo(1));
        }

        [Test]
        public void TheOtherDirectionOfAnOsmRouteIsItsWayBack()
        {
            RealLine tram = RealLines.Distinct(ReadOsm()).Single(l => l.Label == "28");
            Assert.That(tram.Back.Select(s => s.Id), Is.EqualTo(new[] { "3", "1" }), "from the far end (#1321)");
            RealLines.Project(new[] { tram }, 38.7, -9.14);
            Assert.That(tram.Back[0].Position.Y, Is.GreaterThan(100f), "projected too");

            // A short working the same way is no way back, nor the other direction in another source.
            RealLine Route(string source, params double[] latitudes)
            {
                var line = new RealLine { Source = source, Mode = TransitMode.Bus, Label = "7" };
                foreach (double latitude in latitudes) line.Stops.Add(new RealStop { Latitude = latitude });
                return line;
            }

            RealLine there = Route("osm", 10.0, 10.1, 10.2);
            List<RealLine> one = RealLines.Distinct(new[] { there, Route("osm", 10.0, 10.1), Route("gtfs", 10.2, 10.0) });
            Assert.That(one, Is.EqualTo(new[] { there }));
            Assert.That(there.Back, Is.Empty);
            RealLines.Distinct(new[] { there, Route("osm", 10.2, 10.05) });
            Assert.That(there.Back.Count, Is.EqualTo(2));
        }

        [Test]
        public void OsmRoutesWithoutStopsUsePlatformsThenTaggedNodes()
        {
            List<RealLine> lines = ReadOsm();
            RealLine train = lines.First(l => l.Id == "20");
            Assert.That(train.Mode, Is.EqualTo(TransitMode.HighSpeedRail));
            Assert.That(train.Stops.Select(s => s.Id), Is.EqualTo(new[] { "11", "12" }));

            RealLine bus = lines.First(l => l.Id == "30");
            Assert.That(bus.Stops.Select(s => s.Id), Is.EqualTo(new[] { "1", "2" }), "an old-style route: its nodes tagged as stops, the crossing left out");
            Assert.That(lines.Any(l => l.Id == "40"), Is.False, "hiking routes are not lines");
        }

        [Test]
        public void OsmOutGeomGivesPositionsOnTheMembers()
        {
            const string geom = @"<osm><relation id='7'>
<member type='node' ref='1' role='stop' lat='38.70' lon='-9.14'/>
<member type='way' ref='5' role=''><nd lat='38.70' lon='-9.14'/><nd lat='38.71' lon='-9.14'/></member>
<member type='node' ref='2' role='stop' lat='38.71' lon='-9.14'/>
<member type='node' ref='1' role='stop' lat='38.70' lon='-9.14'/>
<member type='node' ref='3' role='stop' lat='38.72' lon='-9.14'/>
<member type='node' ref='1' role='stop' lat='38.70' lon='-9.14'/>
<tag k='type' v='route'/><tag k='route' v='bus'/><tag k='ref' v='3'/></relation></osm>";
            RealLine line = ReadOsm(geom).Single();
            Assert.That(line.Stops.Count, Is.EqualTo(4), "a figure of eight passes its first stop again; the end repeat makes it a loop");
            Assert.That(line.Shape, Is.EqualTo(LineShape.Loop));
            Assert.That(line.Stops[1].Latitude, Is.EqualTo(38.71).Within(1e-9));
        }

        // ---------------------------------------------------------------- the side of the street (#1288)

        [Test]
        public void AStopPositionTakesItsRoutesPlatformBesideIt()
        {
            // A stop position on the street's centre line, its platform 6 m east of it; the next stop's platform is too far to be its own.
            const string osm = @"<osm><relation id='7'>
<member type='node' ref='1' role='stop'/><member type='node' ref='11' role='platform'/>
<member type='node' ref='2' role='stop'/><member type='node' ref='12' role='platform_exit_only'/>
<member type='node' ref='3' role='stop'/>
<tag k='type' v='route'/><tag k='route' v='bus'/><tag k='ref' v='3'/></relation>
<node id='1' lat='38.7000' lon='-9.1400'/><node id='11' lat='38.7000' lon='-9.13993'/>
<node id='2' lat='38.7050' lon='-9.1400'/><node id='12' lat='38.7070' lon='-9.1400'/>
<node id='3' lat='38.7100' lon='-9.1400'/></osm>";
            List<RealLine> lines = ReadOsm(osm);
            RealLines.Project(lines, 38.705, -9.14);
            List<RealStop> stops = lines.Single().Stops;
            Assert.That(stops.Select(s => s.HasPlatform), Is.EqualTo(new[] { true, false, false }));
            Assert.That(stops[0].Platform.X - stops[0].Position.X, Is.EqualTo(6.1f).Within(0.3f));
            Assert.That(stops[0].Platform.Y - stops[0].Position.Y, Is.Zero.Within(0.1f));
            Assert.That(ReadOsm().First(l => l.Id == "20").Stops.Any(s => s.HasPlatform), Is.False, "a stop read from a platform is where passengers wait already");
        }

        /// <summary>Two stops on a north-south street, the first with a platform given as <paramref name="member"/> and <paramref name="shape"/>.</summary>
        static List<RealStop> StopsWithPlatform(string member, string shape, string stopRole = "stop")
        {
            string osm = $@"<osm><relation id='7'>
<member type='node' ref='1' role='{stopRole}'/>{member}
<member type='node' ref='2' role='{stopRole}'/>
<tag k='type' v='route'/><tag k='route' v='tram'/><tag k='ref' v='3'/></relation>{shape}
<node id='1' lat='38.7000' lon='-9.1400'/><node id='2' lat='38.7100' lon='-9.1400'/></osm>";
            List<RealLine> lines = ReadOsm(osm);
            RealLines.Project(lines, 38.705, -9.14);
            return lines.Single().Stops;
        }

        // A platform 60 m long, its near edge 4.3 m east of the stop's street and its far edge 8.7 m (#1320).
        const string Line4 = "<nd lat='38.69973' lon='-9.13995'/><nd lat='38.70027' lon='-9.13995'/>";
        const string Area4 = "<nd lat='38.69973' lon='-9.13995'/><nd lat='38.70027' lon='-9.13995'/><nd lat='38.70027' lon='-9.1399'/><nd lat='38.69973' lon='-9.1399'/><nd lat='38.69973' lon='-9.13995'/>";

        [TestCase("node", "<node id='11' lat='38.7' lon='-9.13995'/>", TestName = "APlatformDrawnAsAPointIsUsed")]
        [TestCase("way", "<way id='11'>" + Line4 + "</way>", TestName = "APlatformDrawnAsALineIsUsed")]
        [TestCase("way", "<way id='11'>" + Area4 + "</way>", TestName = "APlatformDrawnAsAnAreaIsUsedAtItsNearEdge")]
        [TestCase("way", "<way id='11'><nd ref='21'/><nd ref='22'/></way><node id='21' lat='38.69973' lon='-9.13995'/><node id='22' lat='38.70027' lon='-9.13995'/>",
            TestName = "APlatformDrawnAsAWayOfNodesIsUsed")]
        [TestCase("way", "<way id='11'><center lat='38.7' lon='-9.13995'/></way>", TestName = "APlatformGivenByItsCentreIsUsed")]
        [TestCase("relation", "<relation id='11'><member type='way' ref='31' role='outer'>" + Area4 + "</member><tag k='type' v='multipolygon'/></relation>",
            TestName = "APlatformDrawnAsAMultipolygonIsUsed")]
        public void APlatformIsUsedHoweverItIsDrawn(string type, string shape)
        {
            List<RealStop> stops = StopsWithPlatform($"<member type='{type}' ref='11' role='platform'/>", shape);
            Assert.That(stops.Select(s => s.HasPlatform), Is.EqualTo(new[] { true, false }));
            Assert.That(stops[0].Platform.X - stops[0].Position.X, Is.EqualTo(4.3f).Within(0.3f), "its near edge");
            Assert.That(stops[0].Platform.Y - stops[0].Position.Y, Is.Zero.Within(0.2f), "beside the stop, not at the platform's end");
        }

        [Test]
        public void ARouteWithPlatformsOnlyStopsAtTheMiddleOfThoseDrawnAsAreas()
        {
            List<RealStop> stops = StopsWithPlatform("<member type='way' ref='11' role='platform'/>", "<way id='11'>" + Area4 + "</way>", "platform");
            Assert.That(stops.Select(s => s.Id), Is.EqualTo(new[] { "1", "w11", "2" }));
            Assert.That(stops[1].Position.X - stops[0].Position.X, Is.EqualTo(6.5f).Within(0.3f));
            Assert.That(stops[1].Position.Y - stops[0].Position.Y, Is.Zero.Within(0.2f));
            Assert.That(stops.Any(s => s.HasPlatform), Is.False, "each is where passengers wait already");
        }

        [Test]
        public void AStopOnTheCentreLineGoesToTheKerbItsLineRunsBeside()
        {
            // A street running north at (0, 0): the right of its direction is east.
            Vector2 on = Vector2.Zero, north = Vector2.UnitY;
            RealStopPlace Stop(Vector2 travel) => new RealStopPlace { Position = new Vector2(0.3f, 0f), Travel = travel };
            foreach (bool rightHand in new[] { true, false })
            {
                int kerb = rightHand ? 1 : -1;
                string what = rightHand ? "right-hand traffic" : "left-hand traffic";
                Assert.That(RealStopSides.Side(on, north, Stop(Vector2.UnitY), rightHand), Is.EqualTo(kerb), what + ", northbound");
                Assert.That(RealStopSides.Side(on, north, Stop(-Vector2.UnitY), rightHand), Is.EqualTo(-kerb), what + ", southbound");
                Assert.That(RealStopSides.Side(on, -north, Stop(Vector2.UnitY), rightHand), Is.EqualTo(-kerb), what + ", the street drawn the other way");
                Assert.That(RealStopSides.Side(on, north, Stop(-Vector2.UnitY), rightHand, 1), Is.EqualTo(kerb), what + ", a one-way street says which way");
            }
        }

        [Test]
        public void APlatformOrAStopBesideTheStreetHasItsOwnSide()
        {
            Vector2 on = Vector2.Zero, north = Vector2.UnitY;
            foreach (bool rightHand in new[] { true, false })
            {
                var platform = new RealStopPlace { Position = Vector2.Zero, HasPlatform = true, Platform = new Vector2(-5f, 2f), Travel = Vector2.UnitY };
                Assert.That(RealStopSides.Side(on, north, platform, rightHand), Is.EqualTo(-1), "its platform's side, whatever the traffic");
                Assert.That(RealStopSides.KnowsHowFar(on, north, platform, out float metres), Is.True);
                Assert.That(metres, Is.EqualTo(5f).Within(1e-3f));
                var pole = new RealStopPlace { Position = new Vector2(4f, 0f), Travel = -Vector2.UnitY };
                Assert.That(RealStopSides.Side(on, north, pole, rightHand), Is.EqualTo(1), "a stop beside the street");
            }

            Assert.That(RealStopSides.KnowsHowFar(on, north, new RealStopPlace { Position = new Vector2(0.4f, 0f) }, out _), Is.False);
        }

        [Test]
        public void PlanningTellsTheWayALineRunsPastEachStop()
        {
            // North, then east: the corner stop is passed heading north-east.
            RealLine line = Line(TransitMode.Bus, "1", (0f, 0f), (0f, 200f), (200f, 200f));
            var ways = new List<Vector2>();
            RealLines.PlanPlaces(new[] { line }, Min, Max, (place, _) => { ways.Add(place.Travel); return place.Position; });
            Assert.That(ways[0].Y, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ways[1].X, Is.EqualTo(0.7071f).Within(1e-3f));
            Assert.That(ways[1].Y, Is.EqualTo(0.7071f).Within(1e-3f));
            Assert.That(ways[2].X, Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void OsmTagsReadAsTheGameNeeds()
        {
            Assert.That(RealLines.ModeOfOsm("subway"), Is.EqualTo(TransitMode.Metro));
            Assert.That(RealLines.ModeOfOsm("light_rail"), Is.EqualTo(TransitMode.LightRail));
            Assert.That(RealLines.ModeOfOsm("train", "long_distance"), Is.EqualTo(TransitMode.HeavyRail));
            Assert.That(RealLines.ModeOfOsm("train", "regional"), Is.EqualTo(TransitMode.CommuterRail));
            Assert.That(RealLines.ModeOfOsm("bicycle"), Is.Null);
            Assert.That(RealLines.ParseColour("#f80"), Is.EqualTo(0xFF8800));
            Assert.That(RealLines.ParseColour("00A0E0"), Is.EqualTo(0x00A0E0));
            Assert.That(RealLines.ParseColour("blue"), Is.EqualTo(-1));
            Assert.That(RealLines.ParseInterval("10"), Is.EqualTo(10));
            Assert.That(RealLines.ParseInterval("01:30"), Is.EqualTo(90));
            Assert.That(RealLines.ParseInterval("00:07:30"), Is.EqualTo(8));
            Assert.That(RealLines.ParseInterval("often"), Is.Zero);
        }

        [Test]
        public void TheOverpassQueryAsksForRoutesTheirMastersAndStops()
        {
            string q = OsmTransitRoutes.OverpassQuery(-9.2, 38.7, -9.1, 38.8);
            StringAssert.Contains("(38.7,-9.2,38.8,-9.1)", q);
            StringAssert.Contains("route_master", q);
            StringAssert.Contains("node(r.r)", q);
            StringAssert.Contains("way(r.r:\"platform\")", q); // #1320
            StringAssert.DoesNotContain("way(r.r);", q); // not the streets and tracks of every route
        }

        // ---------------------------------------------------------------- planning

        static RealLine Line(TransitMode mode, string label, params (float x, float y)[] stops)
        {
            var line = new RealLine { Mode = mode, Label = label };
            for (int i = 0; i < stops.Length; i++) line.Stops.Add(new RealStop { Id = label + i, Position = new Vector2(stops[i].x, stops[i].y) });
            return line;
        }

        static readonly Vector2 Min = new Vector2(-1000, -1000), Max = new Vector2(1000, 1000);

        [Test]
        public void EachWayOfALineKeepsItsOwnSideOfTheStreet()
        {
            // Stops 12 m apart across the street, closer than lines share stops at (#1321).
            RealLine line = Line(TransitMode.Bus, "1", (0, -6), (300, -6), (600, -6));
            line.Back.AddRange(Line(TransitMode.Bus, "b", (600, 6), (300, 6), (0, 6)).Stops);
            RealLine second = Line(TransitMode.Bus, "2", (310, 6), (10, 6));
            RealLinePlan plan = RealLines.Plan(new[] { line, second }, Min, Max, null);
            Assert.That(plan.Lines[0].Stops, Is.EqualTo(new[] { new Vector2(0, -6), new Vector2(300, -6), new Vector2(600, -6) }));
            Assert.That(plan.Lines[0].Back, Is.EqualTo(new[] { new Vector2(600, 6), new Vector2(300, 6), new Vector2(0, 6) }));
            Assert.That(plan.Lines[1].Stops, Is.EqualTo(new[] { new Vector2(300, 6), new Vector2(0, 6) }), "a later line shares the stops of its own side");
            Assert.That(plan.Lines[1].Back, Is.Empty);

            // The other way round: the first line's stops are on the second's way back.
            RealLine other = Line(TransitMode.Bus, "3", (0, 6), (300, 6));
            other.Back.AddRange(Line(TransitMode.Bus, "c", (300, -6), (0, -6)).Stops);
            plan = RealLines.Plan(new[] { Line(TransitMode.Bus, "1", (0, -6), (300, -6), (600, -6)), other }, Min, Max, null);
            Assert.That(plan.Lines[1].Stops, Is.EqualTo(new[] { new Vector2(0, 6), new Vector2(300, 6) }));
            Assert.That(plan.Lines[1].Back, Is.EqualTo(new[] { new Vector2(300, -6), new Vector2(0, -6) }));
        }

        [Test]
        public void APartOfALineKeepsTheStopsBackBesideIt()
        {
            var stops = new[] { new Vector2(0, -6), new Vector2(300, -6), new Vector2(600, -6) };
            var back = new[] { new Vector2(620, 6), new Vector2(320, 6), new Vector2(20, 6) };
            Assert.That(RealLines.BackOfPart(back, stops, 0, 3), Is.EqualTo(back));
            Assert.That(RealLines.BackOfPart(back, stops, 1, 2), Is.EqualTo(new[] { back[0], back[1] }));
        }

        [Test]
        public void PlanningClipsToTheMapAndKeepsTheLongestRun()
        {
            RealLine line = Line(TransitMode.Bus, "1", (-1500, 0), (-500, 0), (0, 0), (1500, 0), (500, 0), (600, 0), (700, 0), (800, 0));
            RealLinePlan plan = RealLines.Plan(new[] { line }, Min, Max, null);
            Assert.That(plan.Lines.Single().Stops, Is.EqualTo(new[] { new Vector2(500, 0), new Vector2(600, 0), new Vector2(700, 0), new Vector2(800, 0) }));
            Assert.That(plan.Lines[0].DroppedStops, Is.EqualTo(4));
        }

        [Test]
        public void PlanningDropsStopsWithNoRoadAndLinesLeftWithOne()
        {
            RealLine a = Line(TransitMode.Bus, "1", (0, 0), (300, 0), (600, 0));
            RealLine b = Line(TransitMode.Bus, "2", (0, 500), (300, 500));
            // Roads only along y = 0: a stop more than 50 m away has none.
            Vector2? Snap(Vector2 p, TransitMode m) => System.Math.Abs(p.Y) <= 50 ? new Vector2(p.X, 5) : (Vector2?)null;
            RealLinePlan plan = RealLines.Plan(new[] { a, b }, Min, Max, Snap);
            Assert.That(plan.Lines.Single().Line, Is.SameAs(a));
            Assert.That(plan.Lines[0].Stops[1], Is.EqualTo(new Vector2(300, 5)), "where the road is");
            Assert.That(plan.OffMap, Is.Zero, "line 2 is on the map, only without a road (#1327)");
            Assert.That(plan.LeftOut.Single().Line, Is.SameAs(b));
            Assert.That(plan.LeftOut[0].Reason, Is.EqualTo("There is no street near its stops on the map."));
        }

        [Test]
        public void LinesLeftOutOnTheMapAreNamedWithWhyAndThoseOutsideItAreNot()
        {
            // #1327: Paris T5 and T6 were left out without a word.
            RealLine t5 = Line(TransitMode.Tram, "T5", (0, 0), (300, 0));
            RealLine t6 = Line(TransitMode.Tram, "T6", (0, 500), (300, 500));
            RealLine metro = Line(TransitMode.Metro, "M13", (0, 0), (600, 0));
            RealLine ferry = Line(TransitMode.Ferry, "F", (0, 0), (500, 0));
            RealLine outside = Line(TransitMode.Tram, "T9", (0, 0), (3000, 0));
            RealLinePlan plan = RealLines.Plan(new[] { t5, t6, metro, ferry, outside }, Min, Max, (p, m) => (Vector2?)null);
            Assert.That(plan.Lines, Is.Empty);
            Assert.That(plan.OffMap, Is.EqualTo(1), "one stop on the map is no line there");
            Assert.That(plan.LeftOut.Select(l => l.Line), Is.EqualTo(new[] { t5, t6, metro, ferry }));
            Assert.That(RealLines.Describe(plan.LeftOut), Is.EqualTo(
                "T5, T6: There is no tram track near its stops on the map. M13: There is no railway near its stops on the map. F: The game does not run lines of its kind."));
        }

        [Test]
        public void ANoticeNamesOnlyTheFirstLines()
        {
            var many = Enumerable.Range(1, RealLines.MostNamed + 3).Select(i => Line(TransitMode.Bus, "B" + i)).ToList();
            Assert.That(RealLines.NamesOf(many), Does.StartWith("B1, B2, ").And.EndsWith("B12 and 3 more"));
        }

        [Test]
        public void ALightRailLineOnTramTrackRunsAsATramAndTheOtherWayRound()
        {
            // Tram track along y = 0, a light railway along y = 500 (#1327).
            Vector2? Snap(Vector2 p, TransitMode m) => (m == TransitMode.Tram) == (p.Y < 250) ? p : (Vector2?)null;
            RealLine light = Line(TransitMode.LightRail, "A", (0, 0), (300, 0), (600, 500));
            RealLine tram = Line(TransitMode.Tram, "B", (0, 500), (300, 500));
            RealLine own = Line(TransitMode.Tram, "C", (0, 0), (300, 500));
            RealLinePlan plan = RealLines.Plan(new[] { light, tram, own }, Min, Max, Snap);
            Assert.That(light.Mode, Is.EqualTo(TransitMode.Tram), "two of its three stops are by tram track");
            Assert.That(tram.Mode, Is.EqualTo(TransitMode.LightRail));
            Assert.That(own.Mode, Is.EqualTo(TransitMode.Tram), "no better as the other");
            Assert.That(plan.Lines.Count, Is.EqualTo(2));
        }

        [Test]
        public void LinesShareStopsCloseTogether()
        {
            RealLine a = Line(TransitMode.Bus, "1", (0, 0), (300, 0));
            RealLine b = Line(TransitMode.Bus, "2", (10, 15), (0, 400));
            RealLine metro = Line(TransitMode.Metro, "M", (100, 0), (300, 300));
            RealLine metro2 = Line(TransitMode.Metro, "N", (280, 150), (600, 600));
            RealLinePlan plan = RealLines.Plan(new[] { a, b, metro, metro2 }, Min, Max, null);
            Assert.That(plan.Lines[1].Stops[0], Is.EqualTo(new Vector2(0, 0)), "the bus stop of line 1, 18 m off");
            Assert.That(plan.Lines[2].Stops[0], Is.EqualTo(new Vector2(100, 0)), "a station is not a bus stop");
            Assert.That(plan.Lines[3].Stops[0], Is.EqualTo(new Vector2(300, 300)), "stations take in platforms 151 m apart");
        }

        /// <summary>
        /// A street with tram track along y = 0 (#1271): a tram's stop goes beside the
        /// track, where it may be an island in the street; a bus's on the pavement on
        /// the side the real stop is (10 m out).
        /// </summary>
        static Vector2? TramStreet(Vector2 p, TransitMode mode) =>
            TransitSystems.Of(mode).StreetTrack ? new Vector2(p.X, p.Y >= 0 ? 2f : -2f) : new Vector2(p.X, p.Y >= 0 ? 10f : -10f);

        [Test]
        public void BusLinesNeverShareATramsStopOnAStreetWithTrack()
        {
            // Tram 28 and bus 714 call at their own real stops a few metres apart on the same street (#1271: 13 Carris
            // lines in Lisbon were refused because their stops were the trams' islands).
            RealLine tram = Line(TransitMode.Tram, "28", (0, 1), (300, 1), (600, 1));
            RealLine bus = Line(TransitMode.Bus, "714", (5, 4), (305, 4), (605, 4));
            RealLinePlan plan = RealLines.Plan(new[] { tram, bus }, Min, Max, TramStreet);
            Assert.That(plan.Lines.Count, Is.EqualTo(2));
            Assert.That(plan.Lines[0].Stops, Is.EqualTo(new[] { new Vector2(0, 2), new Vector2(300, 2), new Vector2(600, 2) }), "the tram beside its track");
            Assert.That(plan.Lines[1].Stops, Is.EqualTo(new[] { new Vector2(5, 10), new Vector2(305, 10), new Vector2(605, 10) }), "the bus on the pavement, not on the tram's stop 8 m off");

            // The other way round, the bus first: the tram keeps its own stop by its track too.
            plan = RealLines.Plan(new[] { bus, tram }, Min, Max, TramStreet);
            Assert.That(plan.Lines[0].Stops[0], Is.EqualTo(new Vector2(5, 10)));
            Assert.That(plan.Lines[1].Stops[0], Is.EqualTo(new Vector2(0, 2)));
        }

        [Test]
        public void AStopBothBusesAndTramsCallAtGoesWhereBothCan()
        {
            // The same real stop (OSM bus=yes + tram=yes, one node in both routes) on tram 15 and bus 22B.
            var tram = new RealLine { Mode = TransitMode.Tram, Label = "15", Source = "osm" };
            var bus = new RealLine { Mode = TransitMode.Bus, Label = "22B", Source = "osm" };
            tram.Stops.Add(new RealStop { Id = "shared", Position = new Vector2(0, -3) });
            tram.Stops.Add(new RealStop { Id = "tram-only", Position = new Vector2(400, -3) });
            bus.Stops.Add(new RealStop { Id = "shared", Position = new Vector2(0, -3) });
            bus.Stops.Add(new RealStop { Id = "bus-only", Position = new Vector2(-400, -6) });
            foreach (RealLine[] order in new[] { new[] { tram, bus }, new[] { bus, tram } })
            {
                RealLinePlan plan = RealLines.Plan(order, Min, Max, TramStreet);
                PlannedLine t = plan.Lines.Single(l => l.Line == tram), b = plan.Lines.Single(l => l.Line == bus);
                Assert.That(t.Stops[0], Is.EqualTo(new Vector2(0, -10)), "the shared stop on the pavement, a kerbside stop trams call at");
                Assert.That(b.Stops[0], Is.EqualTo(t.Stops[0]), "one stop for both");
                Assert.That(t.Stops[1], Is.EqualTo(new Vector2(400, -2)), "a tram's own stop stays by its track");
                Assert.That(b.Stops[1], Is.EqualTo(new Vector2(-400, -10)));
            }
        }

        [Test]
        public void PlanningLeavesOutUnsupportedModesAndRepeats()
        {
            RealLine ferry = Line(TransitMode.Ferry, "F", (0, 0), (500, 0));
            RealLine a = Line(TransitMode.Tram, "15", (0, 0), (300, 0), (600, 0));
            RealLine back = Line(TransitMode.Tram, "15", (600, 0), (300, 0), (0, 0));
            RealLine unnamed = Line(TransitMode.Tram, null, (600, 0), (300, 0), (0, 0));
            RealLinePlan plan = RealLines.Plan(new[] { ferry, a, back, unnamed }, Min, Max, null);
            Assert.That(plan.Lines.Single().Line, Is.SameAs(a));
            Assert.That(plan.Unsupported, Is.EqualTo(1));
            Assert.That(plan.Duplicates, Is.EqualTo(2), "the same label, and the same stops backwards");
        }

        [Test]
        public void StopsTooCloseAreOneAndAClosedLineIsALoop()
        {
            RealLine line = Line(TransitMode.Bus, "1", (0, 0), (20, 0), (300, 0), (300, 300), (10, 5));
            PlannedLine planned = RealLines.Plan(new[] { line }, Min, Max, null).Lines.Single();
            Assert.That(planned.Stops.Count, Is.EqualTo(3));
            Assert.That(line.Shape, Is.EqualTo(LineShape.Loop));
        }

        [Test]
        public void VehiclesCoverTheHeadway()
        {
            RealLine line = Line(TransitMode.Bus, "1", (0, 0), (5000, 0));
            line.PeakMinutes = 10;
            // 5 km out at 1.3 detour, back: 13 km at 4.5 m/s is 2889 s, plus 2 rests of 180 s: 3249 s, every 600 s.
            Assert.That(RealLines.Vehicles(line, new[] { new Vector2(0, 0), new Vector2(5000, 0) }), Is.EqualTo(6));
            line.PeakMinutes = 0;
            Assert.That(RealLines.Vehicles(line, new[] { new Vector2(0, 0), new Vector2(5000, 0) }), Is.EqualTo(4), "every 15 minutes when not known");
            line.PeakMinutes = 1;
            Assert.That(RealLines.Vehicles(line, new[] { new Vector2(0, 0), new Vector2(5000, 0) }), Is.EqualTo(RealLines.MaxVehicles));
        }

        [Test]
        public void LoadingAFolderPrefersGtfsAndProjects()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-real-lines-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, RealLines.GtfsFolder));
                File.WriteAllBytes(Path.Combine(folder, RealLines.GtfsFolder, "carris.zip"), Zip(Feed()));
                File.WriteAllText(Path.Combine(folder, OsmTransitRoutes.FileName), Osm);
                List<RealLine> lines = RealLines.LoadFolder(folder, 38.70, -9.14);
                Assert.That(lines.Count(l => l.Label == "28" && l.Mode == TransitMode.Bus), Is.EqualTo(1));
                Assert.That(lines.Count(l => l.Label == "28" && l.Mode == TransitMode.Tram), Is.EqualTo(1), "a tram 28 is another line");
                RealLine bus = lines.First(l => l.Source == "gtfs");
                Assert.That(bus.Stops[0].Position.X, Is.EqualTo(0f).Within(0.01f));
                Assert.That(bus.Stops[1].Position.Y, Is.EqualTo(111.32f).Within(0.1f));
                Assert.That(RealLines.LoadFolder(Path.Combine(folder, "none"), 0, 0), Is.Empty);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
