using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the city import does where OSM's junctions crowd together (issue #1115), where
    /// streets cross with no node and no level (issue #1107), with station and junction track
    /// (issue #1116) and with viaducts the road editor refuses (issue #1104). Free of Unity.
    /// </summary>
    public class OsmImportJunctionTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static Dictionary<string, string> Tags(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return d;
        }

        static OsmStreetProfile Street(params string[] tags) => OsmStreetTags.Read(Tags(tags));

        static OsmStreetProfile Railway(params string[] tags) =>
            OsmStreetNetwork.RailProfile(Tags(tags), new OsmStreetOptions { RailRules = RailRules.Default() });

        static OsmStreetNetwork Network(Dictionary<long, Vector2> positions, params (long id, OsmStreetProfile profile, long[] nodes)[] ways) =>
            OsmStreetNetwork.FromWays(ways, positions, Min, Max);

        static IEnumerable<Vector2> Ends(OsmStreetNetwork n, long way) => n.Pieces.Where(p => p.WayId == way).SelectMany(p => new[] { p.A, p.D });

        static bool Meet(OsmStreetNetwork n, long x, long y) => Ends(n, x).Any(a => Ends(n, y).Any(b => Vector2.Distance(a, b) < 0.01f));

        // ---------------------------------------------------------------- #1115: junctions crowding together

        [Test]
        public void CarriagewaysSplitAtDifferentPlacesStillMeet()
        {
            // A divided road whose two carriageways OSM splits 5 m apart: the west pair and the east pair are
            // each merged, and each moved the other's end onto its own. Followed once, the moves swapped the
            // ends, and the two merged streets lay over each other where they should have met.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, -8), [2] = new Vector2(0, -8), [3] = new Vector2(5, 8),
                [4] = new Vector2(-300, 8), [5] = new Vector2(300, 8), [6] = new Vector2(300, -8),
            };
            OsmStreetProfile road = Street("highway", "primary", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (10L, road, new long[] { 1, 2 }), (13L, road, new long[] { 3, 4 }),
                (11L, road, new long[] { 5, 3 }), (12L, road, new long[] { 2, 6 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(2));
            Assert.That(Meet(n, 10, 11), Is.True, "the two merged streets meet at one junction");
        }

        [Test]
        public void AStreetBetweenTwoCarriagewaysKeepsThemApart()
        {
            // A two-way link down the middle of a one-way pair: merged, the pair would be laid on top of it.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, -10), [2] = new Vector2(300, -10), [3] = new Vector2(300, 10), [4] = new Vector2(-300, 10),
                [5] = new Vector2(-300, 0), [6] = new Vector2(300, 0),
            };
            OsmStreetProfile road = Street("highway", "primary", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (20L, road, new long[] { 1, 2 }), (21L, road, new long[] { 3, 4 }),
                (22L, Street("highway", "primary_link"), new long[] { 5, 6 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));

            // Without the link they are one divided street, as before.
            OsmStreetNetwork without = Network(positions, (20L, road, new long[] { 1, 2 }), (21L, road, new long[] { 3, 4 }));
            Assert.That(without.MergedCarriageways, Is.EqualTo(1));
        }

        [Test]
        public void ARailwayCrossingOnlyOneCarriagewayKeepsThemApart()
        {
            // A level crossing on the southern carriageway only: merged, it would be pulled 10 m off the track.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, -10), [7] = new Vector2(0, -10), [2] = new Vector2(300, -10), [3] = new Vector2(300, 10), [4] = new Vector2(-300, 10),
                [8] = new Vector2(0, -300), [9] = new Vector2(300, -4),
            };
            OsmStreetProfile road = Street("highway", "primary", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (30L, road, new long[] { 1, 7, 2 }), (31L, road, new long[] { 3, 4 }),
                (32L, Railway("railway", "rail"), new long[] { 8, 7, 9 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));
        }

        [Test]
        public void AMergedJunctionStandsOnTheRailway()
        {
            // A street junction 6 m off a level crossing: merged into it, the junction stands on the track,
            // which stays straight, and the street bends to it.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [50] = new Vector2(0, 0), [2] = new Vector2(300, 0),
                [51] = new Vector2(4, 5), [3] = new Vector2(4, 300),
            };
            OsmStreetNetwork n = Network(positions,
                (40L, Railway("railway", "rail"), new long[] { 1, 50, 2 }),
                (41L, Street("highway", "residential"), new long[] { 50, 51 }),
                (42L, Street("highway", "residential"), new long[] { 51, 3 }));
            Assert.That(n.MergedJunctions, Is.EqualTo(1));
            Assert.That(Ends(n, 40).Count(p => p.Length() < 0.001f), Is.EqualTo(2), "the track runs on through the crossing where it was");
            Assert.That(Ends(n, 42).Any(p => p.Length() < 0.001f), Is.True, "the street meets it there");
        }

        [Test]
        public void ShortStreetsBetweenTheSameJunctionsBecomeOneJunction()
        {
            // An 11 m street and a 16 m service loop beside it, both between the same two junctions: two arms
            // leaving each junction together, lying over each other. One junction instead.
            var positions = new Dictionary<long, Vector2>
            {
                [61] = new Vector2(0, 0), [62] = new Vector2(11, 0), [64] = new Vector2(5.5f, -6),
                [1] = new Vector2(200, 0), [2] = new Vector2(-200, 0),
            };
            OsmStreetNetwork n = Network(positions,
                (60L, Street("highway", "residential"), new long[] { 61, 62 }),
                (63L, Street("highway", "service"), new long[] { 62, 64, 61 }),
                (70L, Street("highway", "tertiary"), new long[] { 62, 1 }),
                (71L, Street("highway", "tertiary"), new long[] { 2, 61 }));
            Assert.That(n.Pieces.Any(p => p.WayId == 60 || p.WayId == 63), Is.False);
            Assert.That(Meet(n, 70, 71), Is.True);
        }

        [Test]
        public void CarriagewaysBesideEachOtherForPartOfTheirLengthMergeThere()
        {
            // OSM splits a divided road's carriageways at different places: the eastbound one runs 600 m, the
            // westbound one beside it only 300 m of that. Neither lay beside the other for most of its length, so
            // both were built apart, 12 m apart, their surfaces over each other. Now the eastbound one is cut where
            // the westbound one begins and ends, and the stretch beside it is one divided street.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, -6), [2] = new Vector2(-150, -6), [3] = new Vector2(0, -6), [4] = new Vector2(150, -6), [5] = new Vector2(300, -6),
                [6] = new Vector2(150, 6), [7] = new Vector2(0, 6), [8] = new Vector2(-150, 6),
                [9] = new Vector2(150, 300), [10] = new Vector2(-150, 300),
            };
            OsmStreetProfile road = Street("highway", "primary", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (110L, road, new long[] { 1, 2, 3, 4, 5 }), (111L, road, new long[] { 6, 7, 8 }),
                (112L, Street("highway", "residential"), new long[] { 9, 6 }), (113L, Street("highway", "residential"), new long[] { 8, 10 }));
            Assert.That(n.SplitCarriageways, Is.EqualTo(1));
            Assert.That(n.MergedCarriageways, Is.EqualTo(1));
            Assert.That(n.Pieces.Any(p => p.WayId == 111), Is.False, "the westbound carriageway is in the merged street");
            List<OsmStreetPiece> east = n.Pieces.Where(p => p.WayId == 110).ToList();
            Assert.That(east.Any(p => p.Profile.Lanes.Any(l => l.Direction == LaneDirection.Backward)), Is.True, "both ways beside each other");
            Assert.That(east.Where(p => p.A.X < -160f || p.D.X > 160f).All(p => p.Profile.Lanes.All(l => l.Direction != LaneDirection.Backward)), Is.True,
                "one way beyond");
            Assert.That(east.Any(p => Vector2.Distance(p.A, positions[1]) < 0.01f) && east.Any(p => Vector2.Distance(p.D, positions[5]) < 0.01f), Is.True,
                "it still runs its whole length");
            Assert.That(Meet(n, 110, 112) && Meet(n, 110, 113), Is.True, "the streets that met the westbound carriageway meet the merged street");
        }

        [Test]
        public void StreetsOverEachOtherBetweenTheSameJunctionsAreOne()
        {
            // Two one-way streets drawn opposite ways a metre apart between the same two junctions (#1114): the
            // second was "refused with no reason", the road editor finding the first already there. One street both ways.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-100, 0), [2] = new Vector2(100, 0), [3] = new Vector2(0, 0.5f), [4] = new Vector2(0, -0.5f),
                [5] = new Vector2(-100, 200), [6] = new Vector2(100, 200),
            };
            OsmStreetProfile oneWay = Street("highway", "secondary", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (120L, oneWay, new long[] { 1, 3, 2 }), (121L, oneWay, new long[] { 2, 4, 1 }),
                (122L, Street("highway", "residential"), new long[] { 5, 1 }), (123L, Street("highway", "residential"), new long[] { 6, 2 }));
            Assert.That(n.MergedTwins, Is.EqualTo(1));
            List<OsmStreetPiece> between = n.Pieces.Where(p => p.WayId == 120 || p.WayId == 121).ToList();
            Assert.That(between.Select(p => p.WayId).Distinct().Count(), Is.EqualTo(1));
            Assert.That(between.All(p => p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward) == 2 &&
                                         p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward) == 2), Is.True,
                "both streets' lanes, each its own way");

            // A two-way street and a one-way one over it: the two-way one is built.
            OsmStreetNetwork mixed = Network(positions,
                (124L, oneWay, new long[] { 1, 3, 2 }), (125L, Street("highway", "tertiary"), new long[] { 2, 4, 1 }),
                (122L, Street("highway", "residential"), new long[] { 5, 1 }), (123L, Street("highway", "residential"), new long[] { 6, 2 }));
            Assert.That(mixed.MergedTwins, Is.EqualTo(1));
            Assert.That(mixed.Pieces.Any(p => p.WayId == 124), Is.False);
            Assert.That(mixed.Pieces.Any(p => p.WayId == 125), Is.True);
        }

        [Test]
        public void AReversedOneWayBesideAOneWayIsTheOtherCarriageway()
        {
            // oneway=-1 runs against the way's nodes (#1248): drawn the same way as a oneway=yes way beside it, it
            // is the other carriageway, not an overlap to drop. Both ways, each lane its own way.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-100, 0), [2] = new Vector2(100, 0), [3] = new Vector2(0, 0.5f), [4] = new Vector2(0, -0.5f),
                [5] = new Vector2(-100, 200), [6] = new Vector2(100, 200),
            };
            OsmStreetProfile yes = Street("highway", "secondary", "oneway", "yes", "lanes", "2");
            OsmStreetProfile minus = Street("highway", "secondary", "oneway", "-1", "lanes", "2");
            foreach (bool reversedDrawing in new[] { false, true })
            {
                // Drawn the same way (nodes 1 to 2 both), or the -1 way drawn 2 to 1 where it travels 1 to 2 like the first: a duplicate.
                OsmStreetNetwork pair = Network(positions,
                    (130L, yes, new long[] { 1, 3, 2 }), (131L, minus, reversedDrawing ? new long[] { 2, 4, 1 } : new long[] { 1, 4, 2 }),
                    (122L, Street("highway", "residential"), new long[] { 5, 1 }), (123L, Street("highway", "residential"), new long[] { 6, 2 }));
                if (reversedDrawing)
                {
                    Assert.That(pair.MergedTwins, Is.EqualTo(1));
                    Assert.That(pair.Pieces.Select(p => p.WayId).Distinct().Count(), Is.EqualTo(3), "a true duplicate is merged to one way");
                    continue;
                }

                Assert.That(pair.MergedTwins, Is.EqualTo(1));
                List<OsmStreetPiece> between = pair.Pieces.Where(p => p.WayId == 130 || p.WayId == 131).ToList();
                Assert.That(between.Select(p => p.WayId).Distinct().Count(), Is.EqualTo(1));
                Assert.That(between.All(p => p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward) == 2 &&
                                             p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward) == 2), Is.True,
                    "the oneway=-1 lanes run the other way along the nodes, beside the oneway=yes lanes");
            }
        }

        [Test]
        public void AJunctionAMetreOffAStreetIsPutOnIt()
        {
            // Two streets meet 2 m north of an avenue that passes with no shared node: built as they were, the
            // avenue and the junction's arms lay over each other. The junction is put on the avenue.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-200, 0), [2] = new Vector2(200, 0),
                [5] = new Vector2(0, 2), [6] = new Vector2(-150, 200), [7] = new Vector2(150, 200),
            };
            OsmStreetNetwork n = Network(positions,
                (130L, Street("highway", "primary"), new long[] { 1, 2 }),
                (131L, Street("highway", "residential"), new long[] { 6, 5 }), (132L, Street("highway", "residential"), new long[] { 5, 7 }));
            Assert.That(n.SnappedJunctions, Is.EqualTo(1));
            Assert.That(Meet(n, 130, 131) && Meet(n, 130, 132), Is.True);

            // A bridge passing over the junction is no place to put it.
            OsmStreetNetwork bridge = Network(positions,
                (130L, Street("highway", "primary", "bridge", "yes", "layer", "1"), new long[] { 1, 2 }),
                (131L, Street("highway", "residential"), new long[] { 6, 5 }), (132L, Street("highway", "residential"), new long[] { 5, 7 }));
            Assert.That(bridge.SnappedJunctions, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- #1107: crossings with no node and no level

        [Test]
        public void AStreetCrossingAMotorwayWithNoNodeDipsUnderIt()
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(500, 0), [3] = new Vector2(0, -400), [4] = new Vector2(0, 400),
            };
            OsmStreetNetwork n = Network(positions,
                (80L, Street("highway", "motorway", "oneway", "yes"), new long[] { 1, 2 }),
                (81L, Street("highway", "residential"), new long[] { 3, 4 }));
            Assert.That(n.UnderpassesMade, Is.EqualTo(1));
            Assert.That(n.Pieces.Where(p => p.WayId == 80).Any(p => p.Lifted || p.StartLevel != 0 || p.EndLevel != 0), Is.False, "the motorway stays on the ground");

            List<OsmStreetPiece> lesser = n.Pieces.Where(p => p.WayId == 81).ToList();
            Assert.That(lesser.Where(p => p.Lifted).All(p => p.Profile.Level == -1), Is.True, "the underpass is one level down");
            Assert.That(lesser.Any(p => p.Lifted && p.EndLevel == -1 && p.D.Length() < 1.5f), Is.True, "it is deepest under the main road"); // laid with its lanes on OSM's line (#1252)
            Assert.That(lesser.Any(p => p.Lifted && p.StartLevel == 0 && p.EndLevel == -1), Is.True, "a ramp down from the ground");
            Assert.That(lesser.Any(p => p.Lifted && p.StartLevel == -1 && p.EndLevel == 0), Is.True, "and back up");
            OsmStreetPiece first = lesser.Single(p => Vector2.Distance(p.A, positions[3]) < 0.01f);
            OsmStreetPiece last = lesser.Single(p => Vector2.Distance(p.D, positions[4]) < 0.01f);
            Assert.That(first.Lifted || last.Lifted, Is.False, "its ends beyond the ramps are on the ground");
            OsmStreetPiece deepest = lesser.First(p => p.Lifted && p.EndLevel == -1 && p.D.Length() < 1.5f);
            Assert.That(first.D.Y, Is.EqualTo(deepest.D.Y - OsmStreetNetwork.UnderpassReach).Within(0.01f), "the ramp's reach from where it crosses");
        }

        [Test]
        public void StreetsThatMayMeetOnTheLevelAreLeftToTheRoadEditor()
        {
            // Two ordinary streets, or a street and a railway, crossing with no node: the road editor joins them
            // where they cross (a junction, a level crossing), as the road tool does.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(500, 0), [3] = new Vector2(0, -400), [4] = new Vector2(0, 400),
                [5] = new Vector2(-500, 100), [6] = new Vector2(500, 100),
            };
            OsmStreetNetwork n = Network(positions,
                (80L, Street("highway", "primary"), new long[] { 1, 2 }),
                (81L, Street("highway", "residential"), new long[] { 3, 4 }),
                (84L, Railway("railway", "rail"), new long[] { 5, 6 }));
            Assert.That(n.UnderpassesMade + n.CrossingsLeft, Is.EqualTo(0));
            Assert.That(n.Pieces.Any(p => p.Lifted), Is.False);
        }

        [Test]
        public void ARoadDipsUnderARailwayItCrossesWithNoNode()
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(500, 0), [3] = new Vector2(0, -400), [4] = new Vector2(0, 400),
            };
            OsmStreetNetwork n = Network(positions,
                (90L, Railway("railway", "rail"), new long[] { 1, 2 }),
                (91L, Street("highway", "motorway", "oneway", "yes"), new long[] { 3, 4 }));
            Assert.That(n.UnderpassesMade, Is.EqualTo(1));
            Assert.That(n.Pieces.Where(p => p.WayId == 90).Any(p => p.Lifted), Is.False);
            Assert.That(n.Pieces.Where(p => p.WayId == 91).Any(p => p.Lifted), Is.True);
        }

        [Test]
        public void ACrossingTooNearAJunctionOrOfAPathStaysAsItIs()
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-500, 0), [2] = new Vector2(500, 0), [3] = new Vector2(0, -5), [4] = new Vector2(0, 400),
                [5] = new Vector2(200, -300), [6] = new Vector2(200, 300),
            };
            OsmStreetNetwork n = Network(positions,
                (80L, Street("highway", "motorway", "oneway", "yes"), new long[] { 1, 2 }),
                (82L, Street("highway", "residential"), new long[] { 3, 4 }),
                (83L, Street("highway", "footway"), new long[] { 5, 6 }));
            Assert.That(n.UnderpassesMade, Is.EqualTo(0));
            Assert.That(n.CrossingsLeft, Is.EqualTo(1), "5 m from its end: no room to dip");
            Assert.That(n.Pieces.Any(p => p.Lifted), Is.False, "a path crossing a road is left to the path rules");
        }

        // ---------------------------------------------------------------- #1116: station and junction track

        [Test]
        public void StationAndYardTrackRunsAtItsOwnSpeed()
        {
            RailRules rules = RailRules.Default();
            OsmStreetProfile siding = Railway("railway", "rail", "service", "siding");
            Assert.That(siding.ServiceTrack, Is.True);
            Assert.That(siding.Rail.SpeedLimit, Is.EqualTo(rules.ServiceTrackSpeed).Within(0.01f));
            Assert.That(siding.SpeedLimit, Is.EqualTo(siding.Rail.SpeedLimit));

            OsmStreetProfile signed = Railway("railway", "rail", "service", "siding", "maxspeed", "60");
            Assert.That(signed.Rail.SpeedLimit, Is.EqualTo(60f / 3.6f).Within(0.01f), "OSM's maxspeed where it has one");

            OsmStreetProfile directed = Railway("railway", "rail", "maxspeed:forward", "40", "maxspeed:backward", "30");
            Assert.That(directed.ServiceTrack, Is.False);
            Assert.That(directed.Rail.SpeedLimit, Is.EqualTo(40f / 3.6f).Within(0.01f), "the faster of the two ways");

            OsmStreetProfile open = Railway("railway", "rail");
            Assert.That(open.ServiceTrack, Is.False);
            Assert.That(open.Rail.SpeedLimit, Is.GreaterThan(siding.Rail.SpeedLimit));
            OsmStreetProfile crossover = Railway("railway", "rail", "service", "crossover");
            Assert.That(crossover.Crossover && crossover.ServiceTrack, Is.True, "a crossover is laid, at service speed");
        }

        [Test]
        public void SlowTrackMayCurveTighterDownToItsServiceRadius()
        {
            RailRules rules = RailRules.Default();
            float open = rules.MinCurveRadius(RailKind.Heavy, 0f);
            Assert.That(ImportCurves.RailLeastRadius(rules, RailKind.Heavy, 160f / 3.6f, 0), Is.EqualTo(open), "open line: as the track tool");
            Assert.That(ImportCurves.RailLeastRadius(rules, RailKind.Heavy, rules.ServiceTrackSpeed, 0), Is.EqualTo(rules.ServiceMinRadius(RailKind.Heavy)),
                "a siding: its kind's service radius");
            float sixty = ImportCurves.RailLeastRadius(rules, RailKind.Heavy, 60f / 3.6f, 0);
            Assert.That(sixty, Is.GreaterThan(rules.ServiceMinRadius(RailKind.Heavy)).And.LessThan(open), "60 km/h: what its speed needs");
        }

        [Test]
        public void ATurnoutIsJudgedByItsMeanRadius()
        {
            // A quarter circle of 10 m radius as one cubic, and a straight piece.
            float k = 0.5523f * 10f;
            float mean = ImportCurves.MeanRadius(new Vector2(0, 0), new Vector2(k, 0), new Vector2(10, 10 - k), new Vector2(10, 10));
            Assert.That(mean, Is.EqualTo(10f).Within(0.3f));
            Assert.That(float.IsPositiveInfinity(ImportCurves.MeanRadius(Vector2.Zero, new Vector2(10, 0), new Vector2(20, 0), new Vector2(30, 0))), Is.True);

            // Three tracks at a switch: the short branch is a turnout's piece, a long one is not.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [100] = new Vector2(0, 0), [2] = new Vector2(300, 0),
                [3] = new Vector2(26, 15), [4] = new Vector2(-260, -150),
            };
            OsmStreetProfile rail = Railway("railway", "rail");
            OsmStreetNetwork n = Network(positions,
                (101L, rail, new long[] { 1, 100 }), (102L, rail, new long[] { 100, 2 }),
                (103L, rail, new long[] { 100, 3 }), (104L, rail, new long[] { 100, 4 }));
            Assert.That(n.Pieces.Where(p => p.WayId == 103).All(p => p.Turnout), Is.True);
            Assert.That(n.Pieces.Where(p => p.WayId == 101 || p.WayId == 104).Any(p => p.Turnout), Is.False);
        }

        // ---------------------------------------------------------------- #1104: viaducts stay structures

        [Test]
        public void AViaductOrALiftedBridgeIsNeverLaidOnTheGround()
        {
            static OsmStreetPiece Piece(OsmStreetProfile p) => new OsmStreetPiece { Profile = p, Bridge = p.Bridge, Tunnel = p.Tunnel };

            OsmStreetProfile viaduct = Street("highway", "motorway", "bridge", "viaduct");
            Assert.That(viaduct.Viaduct, Is.True);
            Assert.That(Piece(viaduct).StaysAStructure, Is.True);
            Assert.That(Piece(Street("highway", "primary", "bridge", "yes", "layer", "1")).StaysAStructure, Is.True);
            Assert.That(Piece(Street("highway", "primary", "bridge", "yes")).StaysAStructure, Is.True, "a bridge OSM tags no higher stays one too (#1110)");
            Assert.That(Piece(Street("highway", "primary", "tunnel", "yes")).StaysAStructure, Is.False, "a tunnel may still fall back to the ground");
            Assert.That(Piece(Street("highway", "primary")).StaysAStructure, Is.False);
            Assert.That(Railway("railway", "rail", "bridge", "viaduct").Viaduct, Is.True);
        }

        // ---------------------------------------------------------------- #1105, #1116: joins, yards, crossovers, switches

        [Test]
        public void ABridgesTracksStillMeetTheTracksTheyRunOnInto()
        {
            // As at the north end of Ponte 25 de Abril: two tracks on a bridge (layer 3) run on into two tracks
            // and a siding on the ground. Each set is folded, and each moves the other's end onto its own: the
            // moves are followed through, so the bridge's line still ends where the line on the ground starts (#1105).
            var positions = new Dictionary<long, Vector2>
            {
                [21] = new Vector2(2.25f, -400), [22] = new Vector2(2.25f, 0), [11] = new Vector2(-2.25f, -300), [12] = new Vector2(-2.25f, -0.3f),
                [13] = new Vector2(-2.25f, 300), [23] = new Vector2(2.25f, 290), [24] = new Vector2(-6.75f, 5), [25] = new Vector2(-6.75f, 280),
            };
            OsmStreetProfile bridge = Railway("railway", "rail", "bridge", "yes", "layer", "3");
            OsmStreetProfile ground = Railway("railway", "rail");
            OsmStreetNetwork n = Network(positions,
                (102L, bridge, new long[] { 21, 22 }), (101L, bridge, new long[] { 11, 12 }),
                (103L, ground, new long[] { 12, 13 }), (104L, ground, new long[] { 22, 23 }),
                (105L, Railway("railway", "rail", "service", "siding"), new long[] { 24, 25 }));
            Assert.That(n.MergedTracks, Is.EqualTo(3));
            Assert.That(Meet(n, 102, 103), Is.True, "the bridge's line meets the line on the ground");
        }

        [Test]
        public void ASidingBesideAMainLineIsOneOfItsTracks()
        {
            // A siding a little longer than the main line beside it: the main line takes it as a track, not the other way round (#1105).
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-2.25f, -150), [2] = new Vector2(-2.25f, 150), [3] = new Vector2(2.25f, -160), [4] = new Vector2(2.25f, 160),
            };
            OsmStreetNetwork n = Network(positions,
                (1L, Railway("railway", "rail", "usage", "main"), new long[] { 1, 2 }), (2L, Railway("railway", "rail", "service", "siding"), new long[] { 3, 4 }));
            Assert.That(n.MergedTracks, Is.EqualTo(1));
            Assert.That(n.Pieces.All(p => p.WayId == 1 && !p.Profile.ServiceTrack && p.Profile.Rail.TrackCount == 2), Is.True);
        }

        [Test]
        public void ASmallStationKeepsItsCrossoverYardAndSiding()
        {
            // Two through tracks, a crossover between them, a siding leaving the east track and a yard track
            // beyond it (#1116). The crossover is laid inside the folded line: a node at its middle, marked.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-2.25f, -300), [2] = new Vector2(-2.25f, -20), [3] = new Vector2(-2.25f, 300),
                [4] = new Vector2(2.25f, -300), [5] = new Vector2(2.25f, 20), [6] = new Vector2(2.25f, 100), [7] = new Vector2(2.25f, 300),
                [8] = new Vector2(14f, 160), [9] = new Vector2(14f, 290),
                [10] = new Vector2(30f, 120), [11] = new Vector2(30f, 280),
            };
            OsmStreetProfile line = Railway("railway", "rail", "usage", "main");
            OsmStreetNetwork n = Network(positions,
                (1L, line, new long[] { 1, 2, 3 }), (2L, line, new long[] { 4, 5, 6, 7 }),
                (3L, Railway("railway", "rail", "service", "crossover"), new long[] { 2, 5 }),
                (4L, Railway("railway", "rail", "service", "siding"), new long[] { 6, 8, 9 }),
                (5L, Railway("railway", "rail", "service", "yard"), new long[] { 10, 11 }));
            Assert.That(n.Crossovers, Is.EqualTo(1));
            Assert.That(n.CrossoverLinks, Is.Zero);
            Assert.That(n.Pieces.Any(p => p.WayId == 3), Is.False, "the crossover is not track lying along the line");
            OsmStreetPiece[] marked = n.Pieces.Where(p => (p.StartControl & OsmStreetControl.Crossover) != 0 || (p.EndControl & OsmStreetControl.Crossover) != 0).ToArray();
            Assert.That(marked.Length, Is.EqualTo(2), "the line's two pieces meeting at the crossover");
            Vector2 at = (marked[0].StartControl & OsmStreetControl.Crossover) != 0 ? marked[0].A : marked[0].D;
            Assert.That(Vector2.Distance(at, Vector2.Zero), Is.LessThan(2.5f), "at the crossover's middle");
            Assert.That(marked.All(p => p.Profile.Rail.TrackCount == 2), Is.True);
            OsmStreetControl flags = (marked[0].StartControl | marked[0].EndControl) & ~OsmStreetControl.Signals;
            Assert.That(flags & ImportCrossovers.StepsLeft, Is.EqualTo(OsmStreetControl.None), "heading north, a train steps from the west track to the east one: to its right");
            Assert.That(flags & ImportCrossovers.OffMiddle, Is.EqualTo(OsmStreetControl.None), "between the two tracks: on the line's middle");
            Assert.That(n.Pieces.Any(p => p.WayId == 4 && p.Profile.ServiceTrack), Is.True, "the siding");
            Assert.That(n.Pieces.Any(p => p.WayId == 5 && p.Profile.ServiceTrack), Is.True, "the yard track");
        }

        [Test]
        public void ACrossoverBetweenTwoLinesStaysTrack()
        {
            // Two lines 30 m apart with a short link between them: not folded together, so the link is track.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -300), [2] = new Vector2(0, 0), [3] = new Vector2(0, 300),
                [4] = new Vector2(30, -300), [5] = new Vector2(30, 60), [6] = new Vector2(30, 300),
            };
            OsmStreetProfile line = Railway("railway", "rail");
            OsmStreetNetwork n = Network(positions,
                (1L, line, new long[] { 1, 2, 3 }), (2L, line, new long[] { 4, 5, 6 }),
                (3L, Railway("railway", "rail", "service", "crossover"), new long[] { 2, 5 }));
            Assert.That(n.Crossovers, Is.Zero);
            Assert.That(n.CrossoverLinks, Is.EqualTo(1));
            Assert.That(n.Pieces.Any(p => p.WayId == 3), Is.True);
        }

        [Test]
        public void WhereTwoTracksRunOnAsOneThereIsASwitch()
        {
            // Double track into single: the node has two arms, but it is a switch, and the short piece after it a turnout's (#1116).
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [2] = new Vector2(0, 0), [3] = new Vector2(30, 6), [4] = new Vector2(300, 60),
            };
            OsmStreetNetwork n = Network(positions,
                (1L, Railway("railway", "rail", "tracks", "2"), new long[] { 1, 2 }), (2L, Railway("railway", "rail"), new long[] { 2, 3 }),
                (3L, Railway("railway", "rail"), new long[] { 3, 4 }));
            Assert.That(n.Pieces.Where(p => p.WayId == 2).All(p => p.Turnout), Is.True);
            Assert.That(n.Pieces.Where(p => p.WayId == 1).Any(p => p.Turnout), Is.False, "300 m: no turnout");
        }

        static TrackLink Link(int fromSeg, int fromLane, int toSeg, int toLane, float from, float to, float travelX,
            bool fromAgainst = false, bool toAgainst = false) =>
            new TrackLink
            {
                FromSegment = fromSeg, FromLane = fromLane, ToSegment = toSeg, ToLane = toLane, FromLateral = from, ToLateral = to,
                Travel = new Vector2(travelX, 0f), FromAgainst = fromAgainst, ToAgainst = toAgainst,
            };

        [Test]
        public void ACrossoverIsOneDiagonalThroughTwoSwitchesNotAScissors()
        {
            // Two tracks along x through a node, both run both ways; segment 0 to the west, 1 to the east. Heading east
            // (right of travel is -y) lane 0 lies 2.25 m left, lane 1 2.25 m right; heading west the other way round.
            var possible = new List<TrackLink>
            {
                Link(0, 0, 1, 0, -2.25f, -2.25f, 1f), Link(0, 0, 1, 1, -2.25f, 2.25f, 1f), Link(0, 1, 1, 1, 2.25f, 2.25f, 1f), Link(0, 1, 1, 0, 2.25f, -2.25f, 1f),
                Link(1, 1, 0, 1, -2.25f, -2.25f, -1f), Link(1, 1, 0, 0, -2.25f, 2.25f, -1f), Link(1, 0, 0, 0, 2.25f, 2.25f, -1f), Link(1, 0, 0, 1, 2.25f, -2.25f, -1f),
            };
            List<TrackLink> game = possible.Where(l => l.FromLateral == l.ToLateral).ToList();

            // OSM's crossover from lane 0 west of the node (y = +2.25) to lane 1 east of it (y = -2.25): heading east, a step right.
            OsmStreetControl flags = ImportCrossovers.Describe(Vector2.Zero, new Vector2(1f, 0f), new Vector2(-20f, 2.25f), new Vector2(20f, -2.25f));
            Assert.That(flags, Is.EqualTo(OsmStreetControl.Crossover), "a step right, on the middle");
            Assert.That(ImportCrossovers.Describe(Vector2.Zero, new Vector2(-1f, 0f), new Vector2(-20f, 2.25f), new Vector2(20f, -2.25f)), Is.EqualTo(flags),
                "the same read the other way along the line");

            List<LaneRule> rules = ImportCrossovers.Rules(possible, game, flags);
            Assert.That(rules.Count, Is.EqualTo(2), "one diagonal, taken both ways: not both diagonals");
            Assert.That(rules, Has.Member(LaneRule.Connect(0, 0, 1, 1)));
            Assert.That(rules, Has.Member(LaneRule.Connect(1, 1, 0, 0)), "the same diagonal the other way");
            Assert.That(ImportCrossovers.Rules(possible, possible, flags), Is.Empty, "nothing the junction already has");
            Assert.That(ImportCrossovers.Rules(possible, game, OsmStreetControl.None), Is.Empty, "no crossover, no rule");
        }

        [Test]
        public void ACrossoverBetweenTracksRunningOppositeWaysTakesTrainsOntoTheWrongLine()
        {
            // Two tracks along x through a node, segment 0 to the west, 1 to the east, trains keeping right: lane 1
            // (y = -2.25) runs east, lane 0 (y = +2.25) west. Every link a train could take, marked where it runs a
            // track against its way (decided 15 Dec 2026: signalled wrong-line running, #1116).
            var possible = new List<TrackLink>
            {
                Link(0, 1, 1, 1, 2.25f, 2.25f, 1f), Link(0, 1, 1, 0, 2.25f, -2.25f, 1f, toAgainst: true),
                Link(0, 0, 1, 0, -2.25f, -2.25f, 1f, true, true), Link(0, 0, 1, 1, -2.25f, 2.25f, 1f, fromAgainst: true),
                Link(1, 0, 0, 0, 2.25f, 2.25f, -1f), Link(1, 0, 0, 1, 2.25f, -2.25f, -1f, toAgainst: true),
                Link(1, 1, 0, 1, -2.25f, -2.25f, -1f, true, true), Link(1, 1, 0, 0, -2.25f, 2.25f, -1f, fromAgainst: true),
            };
            List<TrackLink> game = possible.Where(l => !l.FromAgainst && !l.ToAgainst).ToList();

            // From the eastbound track west of the node to the westbound one east of it: its switches face the trains,
            // which leave their own track for the other, run against its way.
            OsmStreetControl facing = ImportCrossovers.Describe(Vector2.Zero, new Vector2(1f, 0f), new Vector2(-20f, -2.25f), new Vector2(20f, 2.25f));
            Assert.That(ImportCrossovers.Rules(possible, game, facing),
                Is.EqualTo(new List<LaneRule> { LaneRule.Connect(0, 1, 1, 0), LaneRule.Connect(1, 0, 0, 1) }));

            // The other diagonal trails: it brings a train back to its own track from running the other against its way.
            OsmStreetControl trailing = ImportCrossovers.Describe(Vector2.Zero, new Vector2(1f, 0f), new Vector2(-20f, 2.25f), new Vector2(20f, -2.25f));
            Assert.That(ImportCrossovers.Rules(possible, game, trailing),
                Is.EqualTo(new List<LaneRule> { LaneRule.Connect(0, 0, 1, 1), LaneRule.Connect(1, 1, 0, 0) }));

            // Never a train against the way on both tracks: with both tracks running east, that is the crossover taken backwards.
            var sameWay = new List<TrackLink>
            {
                Link(0, 0, 1, 0, -2.25f, -2.25f, 1f), Link(0, 0, 1, 1, -2.25f, 2.25f, 1f), Link(0, 1, 1, 1, 2.25f, 2.25f, 1f), Link(0, 1, 1, 0, 2.25f, -2.25f, 1f),
                Link(1, 1, 0, 1, -2.25f, -2.25f, -1f, true, true), Link(1, 1, 0, 0, -2.25f, 2.25f, -1f, true, true),
                Link(1, 0, 0, 0, 2.25f, 2.25f, -1f, true, true), Link(1, 0, 0, 1, 2.25f, -2.25f, -1f, true, true),
            };
            Assert.That(ImportCrossovers.Rules(sameWay, sameWay.Where(l => l.FromLateral == l.ToLateral).ToList(), trailing),
                Is.EqualTo(new List<LaneRule> { LaneRule.Connect(0, 0, 1, 1) }), "eastwards only");
        }

        [Test]
        public void AFourTrackLinesCrossoverJoinsTheTwoTracksItLiesBetween()
        {
            // Four tracks along x: lanes 2 and 3 run east (right of travel, -y, at 2.25 and 6.75 m), lanes 0 and 1 west
            // (right of travel, +y, at 6.75 and 2.25 m). A crossover between the two eastbound tracks lies off the middle;
            // its mirror image between the westbound ones is another crossover and is not laid (#1116, #1147).
            var possible = new List<TrackLink>
            {
                Link(0, 2, 1, 2, 2.25f, 2.25f, 1f), Link(0, 2, 1, 3, 2.25f, 6.75f, 1f), Link(0, 3, 1, 3, 6.75f, 6.75f, 1f), Link(0, 3, 1, 2, 6.75f, 2.25f, 1f),
                Link(1, 1, 0, 1, 2.25f, 2.25f, -1f), Link(1, 1, 0, 0, 2.25f, 6.75f, -1f), Link(1, 0, 0, 0, 6.75f, 6.75f, -1f), Link(1, 0, 0, 1, 6.75f, 2.25f, -1f),
            };
            List<TrackLink> game = possible.Where(l => l.FromLateral == l.ToLateral).ToList();
            OsmStreetControl flags = ImportCrossovers.Describe(Vector2.Zero, new Vector2(1f, 0f), new Vector2(-30f, -2.25f), new Vector2(30f, -6.75f));
            Assert.That(flags & ImportCrossovers.OffMiddle, Is.Not.EqualTo(OsmStreetControl.None));
            Assert.That(flags & (ImportCrossovers.PositiveSide | ImportCrossovers.NegativeSide), Is.Not.EqualTo(OsmStreetControl.None), "on a side told the same from both ends");
            Assert.That(ImportCrossovers.Describe(Vector2.Zero, new Vector2(-1f, 0f), new Vector2(-30f, -2.25f), new Vector2(30f, -6.75f)), Is.EqualTo(flags));

            List<LaneRule> rules = ImportCrossovers.Rules(possible, game, flags);
            Assert.That(rules, Is.EqualTo(new List<LaneRule> { LaneRule.Connect(0, 2, 1, 3) }), "eastbound, from the inner track to the outer one");
        }

        [Test]
        public void AnImportedCrossoverOffTheMiddleKeepsItsSide()
        {
            // Three tracks running east 4.5 m apart, folded into one line about the middle one (the longest); a
            // crossover from the middle track west of the node to the north one (+y) east of it. A four-track line
            // folds as two formations (the outer tracks are too far from each other's line): the crossover between
            // them stays track. (A line running due north or south has no side told: two readings could differ.)
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, -4.5f), [2] = new Vector2(300, -4.5f),
                [3] = new Vector2(-320, 0f), [4] = new Vector2(-30, 0f), [5] = new Vector2(320, 0f),
                [6] = new Vector2(-300, 4.5f), [7] = new Vector2(30, 4.5f), [8] = new Vector2(300, 4.5f),
            };
            OsmStreetProfile line = Railway("railway", "rail", "usage", "main");
            OsmStreetNetwork n = Network(positions,
                (1L, line, new long[] { 1, 2 }), (2L, line, new long[] { 3, 4, 5 }), (3L, line, new long[] { 6, 7, 8 }),
                (4L, Railway("railway", "rail", "service", "crossover"), new long[] { 4, 7 }));
            Assert.That(n.Crossovers, Is.EqualTo(1));
            OsmStreetPiece[] marked = n.Pieces.Where(p => (p.StartControl & OsmStreetControl.Crossover) != 0 || (p.EndControl & OsmStreetControl.Crossover) != 0).ToArray();
            Assert.That(marked.Length, Is.EqualTo(2));
            Assert.That(marked.Select(p => p.Profile.Rail.TrackCount), Is.All.EqualTo(3));
            OsmStreetControl flags = marked[0].StartControl | marked[0].EndControl;
            Assert.That(flags & ImportCrossovers.OffMiddle, Is.Not.EqualTo(OsmStreetControl.None), "between the middle and north tracks, not across the middle");
            Assert.That(flags & ImportCrossovers.NegativeSide, Is.Not.EqualTo(OsmStreetControl.None), "north of the line: left of the way heading +x");
            Assert.That(flags & ImportCrossovers.StepsLeft, Is.Not.EqualTo(OsmStreetControl.None), "heading east, a train steps from the middle track to the one on its left");
        }

        [Test]
        public void ARunningLineIsSlowedThroughAStationUnlessOsmSignsItsSpeed()
        {
            // A main line along x (about ±445 m) with a station 33 m beside it; a line signed 120 km/h with a station
            // beside it too; and a metro station beside the main line, which its trains do not stop at (#1116).
            const string osm = "<osm>" +
                "<node id=\"1\" lat=\"0\" lon=\"-0.004\"/><node id=\"2\" lat=\"0\" lon=\"0.004\"/>" +
                "<node id=\"3\" lat=\"0.0003\" lon=\"0\"><tag k=\"railway\" v=\"station\"/><tag k=\"name\" v=\"Middle\"/></node>" +
                "<node id=\"4\" lat=\"0.005\" lon=\"-0.004\"/><node id=\"5\" lat=\"0.005\" lon=\"0.004\"/>" +
                "<node id=\"6\" lat=\"0.0053\" lon=\"0\"><tag k=\"railway\" v=\"halt\"/></node>" +
                "<node id=\"7\" lat=\"-0.0003\" lon=\"0.003\"><tag k=\"railway\" v=\"station\"/><tag k=\"station\" v=\"subway\"/></node>" +
                "<node id=\"8\" lat=\"-0.002\" lon=\"0.001\"><tag k=\"railway\" v=\"switch\"/><tag k=\"railway:switch\" v=\"default\"/></node>" +
                "<way id=\"10\"><nd ref=\"1\"/><nd ref=\"2\"/><tag k=\"railway\" v=\"rail\"/><tag k=\"usage\" v=\"main\"/></way>" +
                "<way id=\"11\"><nd ref=\"4\"/><nd ref=\"5\"/><tag k=\"railway\" v=\"rail\"/><tag k=\"usage\" v=\"main\"/><tag k=\"maxspeed\" v=\"120\"/></way>" +
                "</osm>";
            OsmStreetNetwork n = OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm)), 0, 0, Min, Max, false,
                new OsmStreetOptions { RailRules = RailRules.Default() });
            Assert.That(n.Stations, Is.EqualTo(3));
            Assert.That(n.StationStretches, Is.EqualTo(1), "the main line through its station; not the signed line, nor through the metro station");

            OsmStreetPiece[] main = n.Pieces.Where(p => p.WayId == 10).ToArray();
            float slow = OsmStreetNetwork.StationKmh / 3.6f;
            OsmStreetPiece[] slowed = main.Where(p => p.Profile.Rail.SpeedLimit <= slow + 0.01f).ToArray();
            Assert.That(slowed, Is.Not.Empty);
            Assert.That(slowed.All(p => System.Math.Abs(p.A.X) <= OsmStreetNetwork.StationHalfLength + 1f && System.Math.Abs(p.D.X) <= OsmStreetNetwork.StationHalfLength + 1f), Is.True,
                "only within the station's stretch");
            Assert.That(slowed.Sum(p => p.ChordLength), Is.EqualTo(2f * OsmStreetNetwork.StationHalfLength).Within(10f));
            Assert.That(main.Where(p => !slowed.Contains(p)).All(p => p.Profile.Rail.SpeedLimit > slow + 1f), Is.True, "line speed beyond it");
            Assert.That(n.Pieces.Where(p => p.WayId == 11).All(p => p.Profile.Rail.SpeedLimit >= 120f / 3.6f - 0.01f), Is.True, "OSM's 120 km/h kept");
            Assert.That(OsmStreetNetwork.RailOverpassQuery(-1, -1, 1, 1), Does.Contain("switch").And.Contain("station"), "the query asks for them");
        }

        // ---------------------------------------------------------------- #1147: turnout side

        static OsmStreetNetwork Switch(string side)
        {
            // A line from the west to a switch, then on east with a kink 6 degrees right, and a branch 8 degrees left.
            string tags = "<tag k=\"railway\" v=\"switch\"/><tag k=\"railway:switch\" v=\"default\"/>" +
                          (side != null ? "<tag k=\"railway:turnout_side\" v=\"" + side + "\"/>" : "");
            string osm = "<osm>" +
                "<node id=\"1\" lat=\"0\" lon=\"-0.003\"/>" +
                "<node id=\"100\" lat=\"0\" lon=\"0\">" + tags + "</node>" +
                "<node id=\"2\" lat=\"-0.00035\" lon=\"0.003\"/><node id=\"3\" lat=\"0.00045\" lon=\"0.003\"/>" +
                "<way id=\"10\"><nd ref=\"1\"/><nd ref=\"100\"/><tag k=\"railway\" v=\"rail\"/><tag k=\"usage\" v=\"branch\"/></way>" +
                "<way id=\"11\"><nd ref=\"100\"/><nd ref=\"2\"/><tag k=\"railway\" v=\"rail\"/><tag k=\"usage\" v=\"branch\"/></way>" +
                "<way id=\"12\"><nd ref=\"100\"/><nd ref=\"3\"/><tag k=\"railway\" v=\"rail\"/><tag k=\"usage\" v=\"branch\"/></way>" +
                "</osm>";
            return OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm)), 0, 0, Min, Max, false, new OsmStreetOptions { RailRules = RailRules.Default() });
        }

        /// <summary>The direction a way's piece leaves the node at the origin in.</summary>
        static Vector2 Away(OsmStreetNetwork n, long way)
        {
            foreach (OsmStreetPiece p in n.Pieces.Where(p => p.WayId == way))
            {
                if (p.A.Length() < 0.5f) return Vector2.Normalize(p.B - p.A);
                if (p.D.Length() < 0.5f) return Vector2.Normalize(p.C - p.D);
            }

            Assert.Fail("way " + way + " does not reach the switch");
            return Vector2.Zero;
        }

        [Test]
        public void TheTurnoutSideTellsWhichBranchRunsStraightOn()
        {
            OsmStreetNetwork left = Switch("left");
            Assert.That(left.TurnoutsStraightened, Is.EqualTo(1));
            Assert.That(Vector2.Dot(Away(left, 10), Away(left, 11)), Is.LessThan(-0.9999f), "the branch leaves to the left: the right-hand way is straight on");
            Assert.That(Vector2.Dot(Away(left, 10), Away(left, 12)), Is.GreaterThan(-0.99f), "the diverging road keeps its angle");

            OsmStreetNetwork right = Switch("right");
            Assert.That(right.TurnoutsStraightened, Is.EqualTo(1));
            Assert.That(Vector2.Dot(Away(right, 10), Away(right, 12)), Is.LessThan(-0.9999f), "the branch leaves to the right: the left-hand way is straight on");

            OsmStreetNetwork untold = Switch(null);
            Assert.That(untold.TurnoutsStraightened, Is.EqualTo(0), "no side, the drawing as it is");
            Assert.That(Vector2.Dot(Away(untold, 10), Away(untold, 11)), Is.GreaterThan(-0.999f));
        }

        [Test]
        public void TheToeAndTheStraightBranchAreFoundFromTheDirectionsAlone()
        {
            // Leaving the node: the toe west, one branch east-south-east, one east-north-east (x east, y north).
            var away = new[] { Vector2.Normalize(new Vector2(1f, 0.15f)), new Vector2(-1f, 0f), Vector2.Normalize(new Vector2(1f, -0.1f)) };
            Assert.That(ImportTurnouts.Straight(away, TurnoutSide.Left, out int toe, out int straight), Is.True);
            Assert.That(toe, Is.EqualTo(1));
            Assert.That(straight, Is.EqualTo(2), "the branch to the left (north) diverges");
            Assert.That(ImportTurnouts.Straight(away, TurnoutSide.Right, out _, out straight), Is.True);
            Assert.That(straight, Is.EqualTo(0));
            Assert.That(ImportTurnouts.Straight(away, TurnoutSide.Unknown, out _, out _), Is.False);

            // Three ways at a right angle are not a switch.
            var tee = new[] { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f) };
            Assert.That(ImportTurnouts.Straight(tee, TurnoutSide.Left, out _, out _), Is.False);

            // A curved switch, its straight road 20 degrees off the toe's line, keeps its curve.
            Assert.That(ImportTurnouts.Through(new Vector2(-1f, 0f), Vector2.Normalize(new Vector2(1f, 0.36f))), Is.Null);
            Vector2? through = ImportTurnouts.Through(new Vector2(-1f, 0f), Vector2.Normalize(new Vector2(1f, -0.1f)));
            Assert.That(through.HasValue && through.Value.X > 0.99f && through.Value.Y < 0f, Is.True, "halfway between the two");

            Assert.That(ImportTurnouts.SideOf(Tags("railway", "switch", "railway:turnout_side", "left")), Is.EqualTo(TurnoutSide.Left));
            Assert.That(ImportTurnouts.SideOf(Tags("railway", "switch", "railway:turnout_side", "right")), Is.EqualTo(TurnoutSide.Right));
            Assert.That(ImportTurnouts.SideOf(Tags("railway", "switch")), Is.EqualTo(TurnoutSide.Unknown));
            Assert.That(ImportTurnouts.SideOf(Tags("railway", "signal", "railway:turnout_side", "left")), Is.EqualTo(TurnoutSide.Unknown));
        }
    }
}
