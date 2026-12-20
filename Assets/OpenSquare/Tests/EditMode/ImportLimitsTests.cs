using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the city import does with a motorway or trunk piece over a limit (#1238): which limits it may be built over
    /// (<see cref="ImportLimits"/>), and the heights planned so that it need not be (<see cref="ImportHeightPlan"/>).
    /// </summary>
    public class ImportLimitsTests
    {
        const double Grade = 0.05, Lift = 7.0, Clearance = 5.0;

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static OsmStreetProfile Trunk() => Street("highway", "trunk", "oneway", "yes", "lanes", "2");

        static OsmStreetProfile TrunkBridge(string layer = "1") =>
            Street("highway", "trunk", "oneway", "yes", "lanes", "2", "bridge", "yes", "layer", layer);

        static OsmStreetPiece Piece(int edge, OsmStreetProfile profile, Vector2 from, Vector2 to, int level = 0)
        {
            float length = Vector2.Distance(from, to);
            int steps = Math.Max(1, (int)Math.Ceiling(length / 20f));
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++) points[i] = Vector2.Lerp(from, to, i / (float)steps);
            return new OsmStreetPiece
            {
                WayId = 1000 + edge, Edge = edge, Profile = profile,
                A = from, B = Vector2.Lerp(from, to, 1f / 3f), C = Vector2.Lerp(from, to, 2f / 3f), D = to, Points = points,
                Bridge = profile.Bridge, Tunnel = profile.Tunnel, StartLevel = level, EndLevel = level,
                EdgeStart = from, EdgeEnd = to, EdgeStartLevel = level, EdgeEndLevel = level, EdgeLength = length, EndAlong = length,
            };
        }

        static ImportHeightPlan.Rules Rules(Func<double, double, double> ground, Func<double, double, double?> water = null,
            Func<double, double, double?> existing = null) => new ImportHeightPlan.Rules
        {
            Ground = ground,
            Existing = existing ?? ((x, z) => null),
            MaxGrade = _ => Grade,
            LiftPerLevel = _ => Lift,
            Water = water,
            Clearance = _ => Clearance,
        };

        static double Height(ImportHeightPlan plan, float x, float z)
        {
            Assert.That(plan.TryGet(x, z, out double h), Is.True, $"a height at ({x}, {z})");
            return h;
        }

        // ------------------------------------------------------------------ what is let through

        [Test]
        public void OnlyMotorwaysAndTrunkRoadsAreKeptWhole()
        {
            Assert.That(ImportLimits.KeepsWhole(RoadClass.Motorway), Is.True);
            Assert.That(ImportLimits.KeepsWhole(RoadClass.Trunk), Is.True);
            Assert.That(ImportLimits.KeepsWhole(RoadClass.Local), Is.False);
            Assert.That(ImportLimits.KeepsWhole(RoadClass.Footway), Is.False);
        }

        [Test]
        public void APlayersCrossingKeepsTheWholeClearanceAndAnImportsARoundingLess()
        {
            Assert.That(ImportLimits.Headroom(5f, import: false, overLimit: false), Is.EqualTo(5f));
            Assert.That(ImportLimits.Headroom(5f, import: true, overLimit: false), Is.EqualTo(5f - ImportLimits.Rounding));
            Assert.That(ImportLimits.Headroom(5f, import: true, overLimit: true), Is.EqualTo(ImportLimits.LeastHeadroom));
            Assert.That(ImportLimits.Headroom(2.5f, import: true, overLimit: true), Is.EqualTo(2.5f), "never more than the class asks");
        }

        [Test]
        public void ADeckIsNeverBuiltThroughTheLanesUnderIt()
        {
            BridgeIssue Low(ObstacleKind over, float headroom) => new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = over, Short = 1f, Headroom = headroom };
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Road, 4f)), Is.True);
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Road, 2.9f)), Is.False);
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Road, float.NaN)), Is.False, "not known is not enough");
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Water, float.NaN)), Is.True);
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Channel, float.NaN)), Is.True);
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Building, 10f)), Is.False);
            Assert.That(ImportLimits.LetsThrough(Low(ObstacleKind.Support, 10f)), Is.False);
            Assert.That(ImportLimits.LetsThrough(new BridgeIssue { Kind = BridgeIssueKind.SpanTooLong }), Is.False);
        }

        [Test]
        public void ABridgeIsRaisedForTheWorstOfItsFaultsButNotToClearBigShips()
        {
            var issues = new List<BridgeIssue>
            {
                new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = ObstacleKind.Road, Short = 0.4f, At = 10f },
                new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = ObstacleKind.Channel, Short = 20f, At = 50f },
                new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = ObstacleKind.Water, Short = 1.2f, At = 40f },
            };
            Assert.That(ImportLimits.Raise(issues, out float at), Is.EqualTo(1.2f + ImportLimits.RaiseMargin).Within(1e-4f));
            Assert.That(at, Is.EqualTo(40f));
            Assert.That(ImportLimits.Raise(new List<BridgeIssue>(), out _), Is.Zero);
        }

        [Test]
        public void OnlyTheFreeEndsOfABridgeRise()
        {
            Assert.That(ImportLimits.Ends(1f, 0.5f, true, true), Is.EqualTo((1f, 1f)));
            Assert.That(ImportLimits.Ends(1f, 0.5f, true, false), Is.EqualTo((2f, 0f)));
            Assert.That(ImportLimits.Ends(1f, 0.5f, false, true), Is.EqualTo((0f, 2f)));
            Assert.That(ImportLimits.Ends(1f, 0.5f, false, false), Is.EqualTo((0f, 0f)));
        }

        [Test]
        public void NoStraightOfALineIsTooShortToBeARoad()
        {
            var line = new[] { new Vector2(0, 0), new Vector2(3, 0), new Vector2(20, 0), new Vector2(24, 1), new Vector2(60, 5), new Vector2(64, 5) };
            Assert.That(ImportLimits.Apart(line, 8.5f), Is.EqualTo(new[] { line[0], line[2], line[5] }), "both ends kept, none nearer than 8.5 m");
            Assert.That(ImportLimits.Apart(new[] { line[0], line[1] }, 8.5f), Is.EqualTo(new[] { line[0], line[1] }));
        }

        [Test]
        public void ABridgesFaultOverARoadSaysTheHeadroomItLeaves()
        {
            var stations = new List<BridgeStation>();
            for (int x = 0; x <= 60; x += 4) stations.Add(new BridgeStation(x, 6f, 0f));
            var road = new BridgeObstacle(ObstacleKind.Road, 26f, 34f, 5f, noPiers: true, 5f);
            BridgeDesign design = BridgeDesigner.Design(stations, new List<BridgeObstacle> { road }, 10f);
            Assert.That(design.Valid, Is.False, "6 m up with its deck over a road that asks 5 m");
            foreach (BridgeIssue issue in design.Issues)
            {
                Assert.That(issue.Over, Is.EqualTo(ObstacleKind.Road));
                Assert.That(issue.Headroom, Is.EqualTo(5f - issue.Short).Within(1e-4f));
            }
        }

        [Test]
        public void ARoadCrossingNearABridgesEndGetsNoPier()
        {
            // Where the roads refused for a pier cross their bridge's piece (Lumiar, Almada, the 78 km map), from its start, and its length.
            foreach ((float at, float length) in new[] { (6.5f, 59.9f), (7.5f, 39.4f), (5.4f, 82.3f), (3.1f, 60f) })
            {
                var stations = new List<BridgeStation>();
                for (float x = 0f; x < length; x += 4f) stations.Add(new BridgeStation(x, 8f, 0f));
                stations.Add(new BridgeStation(length, 8f, 0f));
                const float half = 7f;
                var road = new BridgeObstacle(ObstacleKind.Road, at - half, at + half, float.MinValue, noPiers: true);
                BridgeDesign design = BridgeDesigner.Design(stations, new List<BridgeObstacle> { road }, 10f);
                Assert.That(design.Valid, Is.True);
                foreach (BridgeStructure structure in design.Structures)
                {
                    foreach (float pier in structure.Piers) Assert.That(Math.Abs(pier - at), Is.GreaterThan(half), $"{at} m along {length} m");
                }
            }
        }

        // ------------------------------------------------------------------ heights planned

        /// <summary>A road, a 60 m bridge and the road on, along x, a stream 20 m wide in the middle.</summary>
        static List<OsmStreetPiece> OverTheStream(bool tagged) => new List<OsmStreetPiece>
        {
            Piece(0, Trunk(), new Vector2(-400, 0), new Vector2(-30, 0)),
            Piece(1, tagged ? TrunkBridge() : Trunk(), new Vector2(-30, 0), new Vector2(30, 0)),
            Piece(2, Trunk(), new Vector2(30, 0), new Vector2(400, 0)),
        };

        static double Bed(double x, double z) => Math.Abs(x) < 10 ? -2.0 : 1.0;

        static double? Stream(double x, double z) => Math.Abs(x) < 10 ? 0.8 : (double?)null;

        [Test]
        public void ABridgeTooLowOverWaterIsRaisedAndItsApproachesWithIt()
        {
            ImportHeightPlan low = ImportHeightPlan.Make(OverTheStream(tagged: true), Rules(Bed));
            ImportHeightPlan plan = ImportHeightPlan.Make(OverTheStream(tagged: true), Rules(Bed, Stream));
            Assume.That(Height(low, -30, 0), Is.LessThan(1.5), "on its ground with no water known");
            double least = 0.8 + BridgeRules.Current.Freeboard + 1.0;
            Assert.That(Height(plan, -30, 0), Is.GreaterThan(least));
            Assert.That(Height(plan, 30, 0), Is.GreaterThan(least));
            Assert.That(Height(plan, -400, 0), Is.EqualTo(1.0).Within(0.2), "the far end stays on its ground");
        }

        [Test]
        public void ABridgeWhoseEndsAreBuiltKeepsThem()
        {
            double? Built(double x, double z) => Math.Abs(Math.Abs(x) - 30) < 0.5 && Math.Abs(z) < 0.5 ? 1.0 : (double?)null;
            ImportHeightPlan plan = ImportHeightPlan.Make(OverTheStream(tagged: true), Rules(Bed, Stream, Built));
            Assert.That(Height(plan, -30, 0), Is.EqualTo(1.0).Within(1e-6));
            Assert.That(Height(plan, 30, 0), Is.EqualTo(1.0).Within(1e-6));
        }

        [Test]
        public void ARoadOverWaterNotTaggedAsABridgeIsNeverPutOnADam()
        {
            // Two pieces that meet in the middle of the stream: their shared end is in the water.
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, Trunk(), new Vector2(-400, 0), new Vector2(0, 0)),
                Piece(1, Trunk(), new Vector2(0, 0), new Vector2(400, 0)),
            };
            ImportHeightPlan.Rules rules = Rules(Bed, Stream);
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, rules);
            Assert.That(Height(plan, 0, 0), Is.GreaterThan(0.8 + BridgeRules.Current.Freeboard), "clear of the water");
            foreach (ImportHeightPlan.Pad pad in plan.Pads) Assert.That(Math.Abs(pad.X), Is.GreaterThan(10), "no mound in the water");
            foreach (ImportHeightPlan.Bed bed in plan.Beds)
            {
                foreach ((int from, int to) in ImportHeightPlan.GradedRuns(bed, rules))
                {
                    for (int k = from; k <= to; k++) Assert.That(Math.Abs(bed.X[k]), Is.GreaterThanOrEqualTo(10), "no dam");
                }
            }
        }

        [Test]
        public void ABridgeOverALowerBridgeClearsIt()
        {
            // Carregado (#1238): a level 2 bridge over a level 1 bridge, 0.1 m too low, as only roads on the ground were cleared.
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, TrunkBridge("1"), new Vector2(0, -60), new Vector2(0, 60), level: 1),
                Piece(1, TrunkBridge("2"), new Vector2(-60, 0), new Vector2(60, 0), level: 1),
            };
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules((x, z) => 0.0));
            double below = (Height(plan, 0, -60) + Height(plan, 0, 60)) * 0.5, above = (Height(plan, -60, 0) + Height(plan, 60, 0)) * 0.5;
            Assert.That(above - below, Is.GreaterThanOrEqualTo(Clearance + 1.0), "the lower road's headroom and the deck");
        }

        [Test]
        public void ARoadUnderADeckAlreadyBuiltGoesDownUntilItFits()
        {
            // Way 398286338 on the 78 km map: a link on the ground under a deck 6.4 m up, where 6.5 m are asked.
            var pieces = new List<OsmStreetPiece> { Piece(0, Trunk(), new Vector2(-200, 0), new Vector2(0, 0)), Piece(1, Trunk(), new Vector2(0, 0), new Vector2(200, 0)) };
            ImportHeightPlan.Rules rules = Rules((x, z) => 0.0);
            rules.Overheads = p => p.Edge == 0 ? new List<ImportHeightPlan.Overhead> { new ImportHeightPlan.Overhead(-4, 0, 10, -0.2) } : null;
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, rules);
            Assert.That(Height(plan, 0, 0), Is.LessThanOrEqualTo(-0.2 + 1e-6));
            Assert.That(Height(plan, -200, 0), Is.EqualTo(0).Within(0.1));
            Assert.That(Height(plan, 200, 0), Is.EqualTo(0).Within(0.1));
        }

        [Test]
        public void ThePlanIsTheSameEachTime()
        {
            ImportHeightPlan a = ImportHeightPlan.Make(OverTheStream(tagged: true), Rules(Bed, Stream));
            ImportHeightPlan b = ImportHeightPlan.Make(OverTheStream(tagged: true), Rules(Bed, Stream));
            foreach (float x in new[] { -400f, -30f, 30f, 400f }) Assert.That(Height(a, x, 0), Is.EqualTo(Height(b, x, 0)));
        }
    }
}
