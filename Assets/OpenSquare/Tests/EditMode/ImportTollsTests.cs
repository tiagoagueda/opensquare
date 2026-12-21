using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Tests.EditMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Motorway tolls from OSM (#1369): <c>barrier=toll_booth</c> and <c>highway=toll_gantry</c> nodes on motorways
    /// and trunk roads become toll barriers and electronic tolls at a node of their own, charging the ruleset's
    /// default for the road's class; elsewhere they are left out. The audit's verdict on each. Unity-free.
    /// </summary>
    public class ImportTollsTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static OsmStreetProfile Street(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(d);
        }

        static Dictionary<string, string> Tags(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return d;
        }

        // The pieces' ends stand where their driving lanes are placed on OSM's line (#1252): a metre or so off it.
        static bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < 2f;

        static bool Ends(OsmStreetPiece p, Vector2 where) => Near(p.A, where) || Near(p.D, where);

        static OsmStreetControl At(OsmStreetPiece p, Vector2 where) =>
            (Near(p.A, where) ? p.StartControl : OsmStreetControl.None) | (Near(p.D, where) ? p.EndControl : OsmStreetControl.None);

        [TearDown]
        public void ClearDefaults() => TollDefaults.Set(null);

        [Test]
        public void BoothsAndGantriesAreTolls()
        {
            Assert.That(OsmStreetNetwork.ControlOf(Tags("barrier", "toll_booth")), Is.EqualTo(OsmStreetControl.TollBooth));
            Assert.That(OsmStreetNetwork.ControlOf(Tags("highway", "toll_gantry")), Is.EqualTo(OsmStreetControl.TollGantry));
            Assert.That(OsmStreetNetwork.ControlOf(Tags("barrier", "toll_booth", "highway", "toll_gantry")), Is.EqualTo(OsmStreetControl.TollBooth), "a booth wins");
            Assert.That(OsmStreetNetwork.ControlOf(Tags("barrier", "gate")), Is.EqualTo(OsmStreetControl.None));
            Assert.That(OsmStreetNetwork.ControlOf(Tags("highway", "traffic_signals")), Is.EqualTo(OsmStreetControl.Signals), "signals as before");
        }

        // A motorway from west to east with a slip road leaving at the origin; a toll at node 3, 15 m east of that junction.
        static OsmStreetNetwork Plaza(OsmStreetControl toll, string highway = "motorway", long tollNode = 3)
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(0, 0), [3] = new Vector2(15, 0), [4] = new Vector2(500, 0),
                [5] = new Vector2(300, -300),
            };
            var controls = new Dictionary<long, OsmStreetControl> { [tollNode] = toll };
            return OsmStreetNetwork.FromWays(new[]
            {
                (10L, Street("highway", highway, "oneway", "yes", "lanes", "3"), new long[] { 1, 2, 3, 4 }),
                (11L, Street("highway", highway == "motorway" ? "motorway_link" : "service", "oneway", "yes"), new long[] { 2, 5 }),
            }, positions, Min, Max, controls);
        }

        [Test]
        public void ABoothOnAMotorwayIsANodeOfItsOwnNotTheJunctionsNearIt()
        {
            OsmStreetNetwork n = Plaza(OsmStreetControl.TollBooth);
            var booth = new Vector2(15, 0);
            var there = n.Pieces.Where(p => Ends(p, booth)).ToList();
            Assert.That(there.Count, Is.EqualTo(2), "the motorway is split at the booth, 15 m from the junction");
            Assert.That(there.All(p => (At(p, booth) & OsmStreetControl.TollBooth) != 0), Is.True);
            Assert.That(n.Pieces.Any(p => (At(p, Vector2.Zero) & OsmStreetControl.Toll) != 0), Is.False, "the junction has no toll");
            Assert.That(n.Tolls.Count, Is.EqualTo(1));
            Assert.That(n.Tolls[0].Node, Is.EqualTo(3));
            Assert.That(n.Tolls[0].Kind, Is.EqualTo(OsmStreetControl.TollBooth));
            Assert.That(n.Tolls[0].LeftOut, Is.Null);
            Assert.That(Near(n.Tolls[0].At, booth), Is.True);
        }

        [Test]
        public void AGantryOnATrunkRoadIsAnElectronicToll()
        {
            OsmStreetNetwork n = Plaza(OsmStreetControl.TollGantry, "trunk");
            var gantry = new Vector2(15, 0);
            Assert.That(n.Pieces.Count(p => (At(p, gantry) & OsmStreetControl.TollGantry) != 0), Is.EqualTo(2));
            Assert.That(n.Tolls.Single().LeftOut, Is.Null);
        }

        [Test]
        public void ABoothOnAServiceRoadIsLeftOut()
        {
            // A car park's barrier: the street is not split for it and carries no toll.
            OsmStreetNetwork n = Plaza(OsmStreetControl.TollBooth, "service");
            var booth = new Vector2(15, 0);
            Assert.That(n.Pieces.Any(p => Ends(p, booth)), Is.False, "no node for it");
            Assert.That(n.Pieces.Any(p => (p.StartControl & OsmStreetControl.Toll) != 0 || (p.EndControl & OsmStreetControl.Toll) != 0), Is.False);
            Assert.That(n.Tolls.Single().LeftOut, Does.Contain("service"));
        }

        [Test]
        public void ABoothOnAJoinStaysThereAndTheAuditSaysWhyItIsNoToll()
        {
            // The booth on the node where the slip road leaves: three roads meet there, a toll needs two.
            OsmStreetNetwork n = Plaza(OsmStreetControl.TollBooth, tollNode: 2);
            var join = Vector2.Zero;
            Assert.That(n.Pieces.Count(p => Ends(p, join)), Is.EqualTo(3), "the motorway is split there once, not twice");
            Assert.That(n.Pieces.Count(p => (At(p, join) & OsmStreetControl.TollBooth) != 0), Is.EqualTo(3));
            OsmToll toll = n.Tolls.Single();
            Assert.That(toll.LeftOut, Is.Null, "kept: the game decides at the node");
            string why = AuditTolls.Missing(toll, new AuditTolls.There { Node = true, VehicleArms = 3 });
            Assert.That(why, Does.Contain("a toll needs two"));
            Assert.That(AuditTolls.Missing(toll, new AuditTolls.There { Node = true, VehicleArms = 2, Override = true, Control = IntersectionControl.TollBarrier }), Is.Null);
            Assert.That(AuditTolls.Missing(toll, new AuditTolls.There()), Does.Contain("no node"));
            Assert.That(AuditTolls.Missing(toll, new AuditTolls.There { Node = true, VehicleArms = 2 }), Does.Contain("no toll"));
        }

        [Test]
        public void ABoothAFewMetresFromTheStartOfItsThreeNodeWayIsOnBothRoadsMeetingThere()
        {
            // The Ponte 25 de Abril plaza (#1369): way 394724380 has three nodes, the booth the middle one, a few metres
            // after the node it shares with the motorway before it. The two are merged into one junction (closer than a
            // piece); the road from before ended at the other node, so it alone had no toll, and a batch that built the
            // road after the booth first found one road at the node, too few for a toll: the plaza had none.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(0, 0), [3] = new Vector2(5, 0), [4] = new Vector2(300, 0),
            };
            OsmStreetNetwork n = OsmStreetNetwork.FromWays(new[]
            {
                (20L, Street("highway", "motorway", "oneway", "yes", "lanes", "4"), new long[] { 1, 2 }),
                (21L, Street("highway", "motorway", "oneway", "yes", "lanes", "10"), new long[] { 2, 3, 4 }),
            }, positions, Min, Max, new Dictionary<long, OsmStreetControl> { [3] = OsmStreetControl.TollBooth });
            OsmToll toll = n.Tolls.Single();
            Assert.That(toll.LeftOut, Is.Null);
            var there = n.Pieces.Where(p => Ends(p, toll.At)).ToList();
            Assert.That(there.Count, Is.EqualTo(2), "one junction where the booth is, two roads meeting");
            Assert.That(there.All(p => (At(p, toll.At) & OsmStreetControl.TollBooth) != 0), Is.True, "the road before has the toll too");
            Assert.That(n.Pieces.Count(p => ((p.StartControl | p.EndControl) & OsmStreetControl.Toll) != 0), Is.EqualTo(2));
        }

        [Test]
        public void AnImportedTollChargesTheRulesetsDefaultForItsClass()
        {
            TollDefaults.Set(c => c == RoadClass.Motorway ? (200, 12_000) : c == RoadClass.Trunk ? (100, 0) : ((int, int)?)null);
            JunctionSettings booth = TollDefaults.Imported(OsmStreetControl.TollBooth, RoadClass.Motorway).Value;
            Assert.That(booth.Control, Is.EqualTo(IntersectionControl.TollBarrier));
            Assert.That(booth.IsToll, Is.True);
            Assert.That(booth.TollCents, Is.EqualTo(200));
            Assert.That(booth.TollStopMs, Is.EqualTo(12_000));
            JunctionSettings gantry = TollDefaults.Imported(OsmStreetControl.TollGantry, RoadClass.Trunk).Value;
            Assert.That(gantry.Control, Is.EqualTo(IntersectionControl.TollGantry));
            Assert.That(gantry.TollCents, Is.EqualTo(100));
            Assert.That(TollDefaults.Imported(OsmStreetControl.Signals, RoadClass.Motorway), Is.Null);
            Assert.That(TollDefaults.Imported(OsmStreetControl.TollBooth, RoadClass.Local).Value.TollCents, Is.Zero, "a class the ruleset names none for");
            TollDefaults.Set(null);
            Assert.That(TollDefaults.CentsFor(RoadClass.Motorway), Is.Zero);
        }

        [Test]
        public void TheSummaryCountsOsmsTollsAgainstTheGames()
        {
            var tolls = new List<OsmToll>
            {
                new OsmToll { Node = 1, Kind = OsmStreetControl.TollBooth },
                new OsmToll { Node = 2, Kind = OsmStreetControl.TollGantry },
                new OsmToll { Node = 3, Kind = OsmStreetControl.TollBooth, LeftOut = "on a service way" },
            };
            string line = AuditTolls.Summary(tolls, 1, 1, 0);
            Assert.That(line, Does.Contain("2 toll booths and 1 toll gantries"));
            Assert.That(line, Does.Contain("1 of them left out"));
            Assert.That(line, Does.Contain("1 toll barriers and 1 electronic tolls"));
        }

        [Test]
        public void TollsReachTheImportFromAnExtract()
        {
            // The data path of a real map (#1369): the squares' queries answered from an extract, merged, then read.
            string folder = Path.Combine(Path.GetTempPath(), "opensquare-tolls-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string pbf = new OsmPbfFixture()
                    .Node(1, 38.700, -9.160)
                    .Node(2, 38.701, -9.150, "barrier=toll_booth")
                    .Node(3, 38.702, -9.140)
                    .Node(4, 38.705, -9.150, "highway=toll_gantry")
                    .Node(5, 38.706, -9.140)
                    .Node(6, 38.704, -9.160)
                    .Node(7, 38.690, -9.150, "barrier=toll_booth")
                    .Node(8, 38.690, -9.140)
                    .Way(10, new long[] { 1, 2, 3 }, "highway=motorway", "oneway=yes", "lanes=10")
                    .Way(11, new long[] { 6, 4, 5 }, "highway=motorway_link", "oneway=yes", "lanes=2")
                    .Way(12, new long[] { 7, 8 }, "highway=service")
                    .Write(Path.Combine(folder, "a.osm.pbf"));
                OsmExtract data = OsmExtract.Clip(new[] { pbf }, -9.3, 38.6, -9.0, 38.8);
                (double w, double s, double e, double n) = (-9.2, 38.65, -9.1, 38.75);
                var files = new List<string>();
                foreach ((string name, string query) in new[]
                         {
                             ("square-streets.osm", OsmStreetNetwork.StreetsAndRailsQuery(w, s, e, n)),
                             ("square-tolls.osm", OsmStreetNetwork.TollsQuery(w, s, e, n)),
                         })
                {
                    string path = Path.Combine(folder, name);
                    OsmExtractQuery.Run(OsmExtractQuery.Parse(query), data, path);
                    Assert.That(DownloadChecks.OverpassFileProblem(path), Is.Null, name);
                    files.Add(path);
                }

                string merged = Path.Combine(folder, OsmStreetNetwork.FileName);
                OsmStreetNetwork.Merge(files, merged);
                OsmStreetNetwork net = OsmStreetNetwork.Load(merged, 38.70, -9.15, new Vector2(-3000, -3000), new Vector2(3000, 3000), false);
                Assert.That(net.Tolls.Count, Is.EqualTo(3), "both tolls on the motorway and the car park's booth");
                Assert.That(net.Tolls.Count(t => t.LeftOut == null), Is.EqualTo(2));
                Assert.That(net.Tolls.Single(t => t.Node == 7).LeftOut, Is.Not.Null);
                Assert.That(net.Pieces.Count(p => ((p.StartControl | p.EndControl) & OsmStreetControl.TollBooth) != 0), Is.EqualTo(2), "the motorway split at its booth");
                Assert.That(net.Pieces.Count(p => ((p.StartControl | p.EndControl) & OsmStreetControl.TollGantry) != 0), Is.EqualTo(2), "the slip road split at its gantry");

                // Without the tolls' answer, the streets' alone bring none: why the tolls have a query of their own.
                string streetsOnly = Path.Combine(folder, "streets-only.osm");
                OsmStreetNetwork.Merge(new[] { files[0] }, streetsOnly);
                Assert.That(OsmStreetNetwork.Load(streetsOnly, 38.70, -9.15, new Vector2(-3000, -3000), new Vector2(3000, 3000), false).Tolls, Is.Empty);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
