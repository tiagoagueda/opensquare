using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Small junctions from the Alcântara and Ponte 25 de Abril imports (issues #1108, #1115): motorway
    /// carriageways OSM names apart, a slip road meeting a junction the import moved, a road junction
    /// beside two level crossings, and streets beside each other. Free of Unity.
    /// </summary>
    public class OsmImportForkTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static Dictionary<string, string> Tags(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return d;
        }

        static OsmStreetProfile Street(params string[] tags) => OsmStreetTags.Read(Tags(tags));

        static OsmStreetProfile Railway() =>
            OsmStreetNetwork.RailProfile(Tags("railway", "rail"), new OsmStreetOptions { RailRules = RailRules.Default() });

        static OsmStreetNetwork Network(Dictionary<long, Vector2> positions, params (long id, OsmStreetProfile profile, long[] nodes)[] ways) =>
            OsmStreetNetwork.FromWays(ways, positions, Min, Max);

        /// <summary>The directions (degrees) of the arms that leave the junction at <paramref name="at"/>.</summary>
        static List<float> Arms(OsmStreetNetwork n, Vector2 at)
        {
            var arms = new List<float>();
            foreach (OsmStreetPiece p in n.Pieces)
            {
                if (Vector2.Distance(p.A, at) < 0.01f) arms.Add(Degrees(p.B - p.A));
                if (Vector2.Distance(p.D, at) < 0.01f) arms.Add(Degrees(p.C - p.D));
            }

            return arms;
        }

        static float Degrees(Vector2 d) => (float)(Math.Atan2(d.Y, d.X) * 180.0 / Math.PI);

        /// <summary>The least angle between two arms, degrees.</summary>
        static float LeastAngle(List<float> arms)
        {
            var sorted = arms.OrderBy(a => a).ToList();
            float least = 360f;
            for (int i = 0; i < sorted.Count; i++)
            {
                float gap = (sorted[(i + 1) % sorted.Count] - sorted[i] + 360f) % 360f;
                if (sorted.Count > 1) least = Math.Min(least, gap);
            }

            return least;
        }

        /// <summary>The tightest radius along a piece's curve, metres.</summary>
        static float TightestRadius(OsmStreetPiece p)
        {
            float least = float.MaxValue;
            const int steps = 32;
            for (int k = 1; k < steps; k++)
            {
                Vector2 a = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, (k - 1) / (float)steps);
                Vector2 b = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, k / (float)steps);
                Vector2 c = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, (k + 1) / (float)steps);
                float twiceArea = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
                if (twiceArea > 1e-6f) least = Math.Min(least, Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (2f * twiceArea));
            }

            return least;
        }

        // ---------------------------------------------------------------- #1108: the motorway at the bridge

        [Test]
        public void MotorwayCarriagewaysNamedApartStayTwoCarriagewaysClearOfEachOther()
        {
            // North of the bridge OSM names the southbound carriageway after the bridge and the northbound one
            // after the motorway it leads to. 15 m apart, built where OSM drew them, their surfaces lay over each
            // other. Motorways are no longer merged (#1213): the narrower carriageway moves aside instead (#1201).
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-7, 300), [2] = new Vector2(-7, -300),
                [3] = new Vector2(8, -300), [4] = new Vector2(8, 300),
            };
            OsmStreetProfile wide = Street("highway", "motorway", "oneway", "yes", "lanes", "4", "name", "Bridge");
            OsmStreetProfile narrow = Street("highway", "motorway", "oneway", "yes", "lanes", "3", "name", "Motorway South");
            OsmStreetNetwork n = Network(positions, (10L, wide, new long[] { 1, 2 }), (11L, narrow, new long[] { 3, 4 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));
            Assert.That(n.Pieces.Select(p => p.WayId).Distinct(), Is.EquivalentTo(new[] { 10L, 11L }));
            // Its driving lanes on OSM's line (#1252): the road's middle up to its placement offset off it, and no farther.
            float placed = wide.PlacementOffset + 0.01f;
            Assert.That(n.Pieces.Where(p => p.WayId == 10).All(p => Math.Abs(p.A.X + 7f) < placed && Math.Abs(p.D.X + 7f) < placed), Is.True, "the wider stays put");
            float need = (wide.TotalWidth + narrow.TotalWidth) * 0.5f + OsmStreetNetwork.ApartGap;
            Assert.That(CurveGap(n, 11, 10, 60f), Is.GreaterThan(need - 0.6f), "their edges clear of each other");
        }

        [Test]
        public void TownStreetsNamedApartStayTwoStreets()
        {
            // Two one-way streets of a town 15 m apart with their own names are two streets, as before.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-7, 300), [2] = new Vector2(-7, -300),
                [3] = new Vector2(8, -300), [4] = new Vector2(8, 300),
            };
            OsmStreetNetwork n = Network(positions,
                (10L, Street("highway", "secondary", "oneway", "yes", "name", "First Street"), new long[] { 1, 2 }),
                (11L, Street("highway", "secondary", "oneway", "yes", "name", "Second Street"), new long[] { 3, 4 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));
        }

        [Test]
        public void ASlipRoadBendsGentlyIntoAJunctionTheMergeMoved()
        {
            // A slip road joins the southbound carriageway from the west at a shallow angle. Merged with the
            // northbound one, the junction moves 8 m east onto the middle line; the slip road's last point,
            // 30 m short of it, stayed where OSM drew it, and its last metres swung round in a 9 m curve.
            // (Found on a motorway, #1108; motorways are no longer merged, #1213, so a town avenue here.)
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-8, 300), [2] = new Vector2(-8, 0), [3] = new Vector2(-8, -300),
                [4] = new Vector2(8, -300), [5] = new Vector2(8, 300),
                [20] = new Vector2(-40, 250), [21] = new Vector2(-30, 120), [22] = new Vector2(-18, 28),
            };
            OsmStreetProfile avenue = Street("highway", "primary", "oneway", "yes", "lanes", "3");
            OsmStreetNetwork n = Network(positions,
                (30L, avenue, new long[] { 1, 2, 3 }),
                (31L, avenue, new long[] { 4, 5 }),
                (32L, Street("highway", "primary_link", "oneway", "yes", "lanes", "1"), new long[] { 20, 21, 22, 2 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(1));
            Assert.That(n.FollowedPoints, Is.GreaterThan(0));
            OsmStreetPiece[] slip = n.Pieces.Where(p => p.WayId == 32).ToArray();
            Assert.That(slip.Any(p => Vector2.Distance(p.D, new Vector2(0, 0)) < 0.01f), Is.True, "it meets the merged avenue");
            Assert.That(slip.Min(TightestRadius), Is.GreaterThan(30f), "no sharp bend at its end");
            Assert.That(slip.Any(p => Vector2.Distance(p.A, positions[20]) < 0.01f), Is.True, "far from the junction it is where OSM drew it");
        }

        [Test]
        public void ASlipRoadKeepsItsDirectionAtAGoreWhoseCarriagewayIsPushedAside()
        {
            // #1247: two motorway carriageways 6 m apart are pushed clear of each other (#1201), the later one east.
            // A slip road leaves it at a gore. The pass that bends slip roads to a moved junction ran before the
            // push, so the gore moved and the slip road's next points stayed: a kink where it leaves.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -300), [2] = new Vector2(0, 0), [3] = new Vector2(0, 300),
                [4] = new Vector2(6, -300), [5] = new Vector2(6, 0), [6] = new Vector2(6, 300),
                [21] = new Vector2(12.5f, 25), [22] = new Vector2(19, 50), [23] = new Vector2(45, 150),
            };
            OsmStreetProfile carriageway = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetNetwork n = Network(positions,
                (60L, carriageway, new long[] { 1, 2, 3 }),
                (61L, carriageway, new long[] { 4, 5, 6 }),
                (62L, Street("highway", "motorway_link", "oneway", "yes", "lanes", "1"), new long[] { 5, 21, 22, 23 }));
            Assert.That(n.PushedApart, Is.GreaterThan(0), "the carriageway is pushed aside");
            Assert.That(n.FollowedPoints, Is.GreaterThan(0), "and the slip road follows its gore");
            OsmStreetPiece[] slip = n.Pieces.Where(p => p.WayId == 62).OrderBy(p => p.Index).ToArray();
            var line = new List<Vector2>();
            foreach (OsmStreetPiece p in slip)
            {
                foreach (Vector2 q in p.Points)
                {
                    if (line.Count == 0 || Vector2.DistanceSquared(line[line.Count - 1], q) > 1e-6f) line.Add(q);
                }
            }

            float turn = 0f;
            for (int k = 1; k < line.Count - 1; k++)
            {
                Vector2 a = Vector2.Normalize(line[k] - line[k - 1]), b = Vector2.Normalize(line[k + 1] - line[k]);
                turn = Math.Max(turn, (float)(Math.Acos(Math.Clamp(Vector2.Dot(a, b), -1f, 1f)) * 180.0 / Math.PI));
            }

            Assert.That(turn, Is.LessThan(12f), "no kink: it eases away from the gore (about 9 degrees a bend over 50 m; 22 before the fix)");
            Assert.That(slip.Min(TightestRadius), Is.GreaterThan(60f), "no sharp bend where it leaves");
        }

        [Test]
        public void ACarriagewayIsNotPushedOffASlipRoadOntoTheOppositeOne()
        {
            // #1250: a motorway slip road runs in beside a trunk carriageway, 4 m off its line, for 100 m. Pushed clear of it,
            // the carriageway lay over the opposite one 10 m away, and the two were built as one junction.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -300), [2] = new Vector2(0, 300), [3] = new Vector2(-10, 300), [4] = new Vector2(-10, -300),
                [5] = new Vector2(4.4f, -100), [6] = new Vector2(4.4f, 100), [7] = new Vector2(60, 250),
            };
            OsmStreetProfile trunk = Street("highway", "trunk", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (60L, trunk, new long[] { 1, 2 }), (61L, trunk, new long[] { 3, 4 }),
                (62L, Street("highway", "motorway_link", "oneway", "yes", "lanes", "2"), new long[] { 5, 6, 7 }));
            float need = trunk.TotalWidth + OsmStreetNetwork.ApartGap;
            Assert.That(CurveGap(n, 60, 61, 20f), Is.GreaterThan(Math.Min(10f, need) - 0.3f), "the two carriageways stay clear of each other");
        }

        static Surface[] SurfacesOf(OsmStreetNetwork n, long way) =>
            n.Pieces.Where(p => p.WayId == way).SelectMany(p => p.Profile.Lanes).Where(l => l.Type == LaneType.Driving).Select(l => l.Surface).Distinct().ToArray();

        [TestCase("trunk", 60f, false, Surface.Concrete)]
        [TestCase("trunk", 300f, false, Surface.Asphalt)]
        [TestCase("trunk", 60f, true, Surface.Asphalt)]
        [TestCase("residential", 60f, false, Surface.Asphalt)]
        public void AShortPatchOfAnotherSurfaceInACarriagewayIsLaidLikeTheRest(string kind, float length, bool bridge, Surface expected)
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -200), [2] = new Vector2(0, 0), [3] = new Vector2(0, length), [4] = new Vector2(0, length + 200),
            };
            OsmStreetProfile concrete = Street("highway", kind, "oneway", "yes", "lanes", "2", "surface", "concrete");
            OsmStreetProfile patch = bridge ? Street("highway", kind, "oneway", "yes", "lanes", "2", "bridge", "yes")
                : Street("highway", kind, "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions, (60L, concrete, new long[] { 1, 2 }), (61L, patch, new long[] { 2, 3 }), (62L, concrete, new long[] { 3, 4 }));
            Assert.That(SurfacesOf(n, 61), Is.EqualTo(new[] { expected }));
            Assert.That(SurfacesOf(n, 60), Is.EqualTo(new[] { Surface.Concrete }));
        }

        // ---------------------------------------------------------------- #1115: Alcântara

        [Test]
        public void ARoadJunctionBesideTwoLevelCrossingsIsOneJunctionOnTheTrack()
        {
            // Alcântara: a railway crosses a trunk road and an avenue at two level crossings 11 m apart, and the
            // three-way junction of the avenue and two slip roads lies 5 to 9 m off it, joined to both crossings
            // by short links. Too close for nodes of their own: one junction on the track, the track straight
            // through it, and no two arms nearer each other than the audit's 15 degrees.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(30, 90), [2] = new Vector2(3.43f, 10.3f), [3] = new Vector2(0, 0), [4] = new Vector2(-30, -90),
                [10] = new Vector2(5, 1.3f),                       // the road junction, 5 m off the crossing at 3
                [11] = new Vector2(-3, 80),                         // the trunk road north from crossing 2
                [12] = new Vector2(-80, -30),                       // the avenue west from crossing 3
                [13] = new Vector2(100, 5),                         // the avenue east from the junction
                [14] = new Vector2(60, -60), [15] = new Vector2(-2, -80),   // two slip roads from the south
            };
            OsmStreetNetwork n = Network(positions,
                (40L, Railway(), new long[] { 1, 2, 3, 4 }),
                (41L, Street("highway", "trunk", "oneway", "yes", "lanes", "4"), new long[] { 2, 11 }),
                (42L, Street("highway", "primary", "oneway", "yes", "lanes", "2"), new long[] { 3, 12 }),
                (43L, Street("highway", "trunk", "oneway", "yes", "lanes", "4"), new long[] { 10, 2 }),
                (44L, Street("highway", "primary", "oneway", "yes", "lanes", "2"), new long[] { 10, 3 }),
                (45L, Street("highway", "primary", "oneway", "yes", "lanes", "4"), new long[] { 13, 10 }),
                (46L, Street("highway", "primary_link", "oneway", "yes", "lanes", "2"), new long[] { 14, 10 }),
                (47L, Street("highway", "primary_link", "oneway", "yes", "lanes", "2"), new long[] { 15, 10 }));

            // One junction: where the two crossings and the road junction were.
            var junctions = n.Pieces.SelectMany(p => new[] { p.A, p.D })
                .GroupBy(p => (MathF.Round(p.X, 2), MathF.Round(p.Y, 2))).Where(g => g.Count() >= 3).Select(g => g.First()).ToList();
            Assert.That(junctions.Count, Is.EqualTo(1));
            Vector2 at = junctions[0];
            List<float> arms = Arms(n, at);
            Assert.That(arms.Count, Is.LessThanOrEqualTo(7));
            Assert.That(LeastAngle(arms), Is.GreaterThanOrEqualTo(15f));

            // The track runs on straight through it: its two arms are opposite.
            OsmStreetPiece[] track = n.Pieces.Where(p => p.WayId == 40 && (Vector2.Distance(p.A, at) < 0.01f || Vector2.Distance(p.D, at) < 0.01f)).ToArray();
            Assert.That(track.Length, Is.EqualTo(2));
            Vector2 d0 = Vector2.Normalize(track[0].A == at ? track[0].D - at : track[0].A - at);
            Vector2 d1 = Vector2.Normalize(track[1].A == at ? track[1].D - at : track[1].A - at);
            Assert.That(Vector2.Dot(d0, d1), Is.LessThan(-0.99f));
        }

        // ---------------------------------------------------------------- #1115: streets side by side

        /// <summary>
        /// The least distance from the points of a way's lines (as the curves are fitted to them, away from its
        /// ends) to another way's line, metres.
        /// </summary>
        static float LeastGap(OsmStreetNetwork n, long way, long other, float skipEnds)
        {
            Vector2[] line = n.Pieces.Where(p => p.WayId == other).SelectMany(p => p.Points).ToArray();
            OsmStreetPiece[] pieces = n.Pieces.Where(p => p.WayId == way).ToArray();
            float least = float.MaxValue;
            foreach (Vector2 at in pieces.SelectMany(p => p.Points))
            {
                if (pieces.Any(q => Vector2.Distance(at, q.EdgeStart) < skipEnds || Vector2.Distance(at, q.EdgeEnd) < skipEnds)) continue;
                for (int m = 1; m < line.Length; m++) least = Math.Min(least, OsmStreetNetwork.DistanceToSegment(at, line[m - 1], line[m]));
            }

            return least;
        }

        [Test]
        public void AServiceRoadBesideAnAvenueIsMovedClearOfIt()
        {
            // Avenida 24 de Julho: a two-way service road runs 4 m from the avenue for 200 m, OSM drawing it as
            // one straight line, and leaves it at a junction. Built where OSM drew it, the two surfaces lay over
            // each other. It moves aside until their edges are half a metre apart; the avenue stays put.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [2] = new Vector2(300, 0),
                [3] = new Vector2(-300, 30), [4] = new Vector2(-200, 4), [5] = new Vector2(0, 4), [6] = new Vector2(100, 30),
            };
            OsmStreetProfile avenue = Street("highway", "primary", "lanes", "4");
            OsmStreetProfile service = Street("highway", "service", "lanes", "2");
            OsmStreetNetwork n = Network(positions,
                (50L, avenue, new long[] { 1, 2 }),
                (51L, service, new long[] { 3, 4, 5, 6 }));
            float need = (avenue.TotalWidth + service.TotalWidth) * 0.5f + OsmStreetNetwork.ApartGap;
            Assert.That(n.PushedApart, Is.GreaterThan(0));
            Assert.That(n.Pieces.Where(p => p.WayId == 50).All(p => Math.Abs(p.A.Y) < 0.01f && Math.Abs(p.D.Y) < 0.01f), Is.True, "the avenue stays where it was");
            Assert.That(LeastGap(n, 51, 50, 60f), Is.GreaterThan(need - 0.6f), "its edge clear of the avenue's");
        }

        [Test]
        public void TwoLocalStreetsTouchingSideBySideAreKeptApart()
        {
            // The hillside west of the bridge: two local streets run touching side by side for 300 m. The
            // narrower one moves aside; the wider one stays where OSM drew it.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-200, 0), [2] = new Vector2(200, 0),
                [3] = new Vector2(-200, 50), [4] = new Vector2(-150, 5), [5] = new Vector2(150, 5), [6] = new Vector2(200, 50),
            };
            OsmStreetProfile wide = Street("highway", "residential", "lanes", "2", "sidewalk", "both");
            OsmStreetProfile narrow = Street("highway", "residential", "oneway", "yes", "lanes", "1", "sidewalk", "no");
            Assert.That(narrow.TotalWidth, Is.LessThan(wide.TotalWidth));
            OsmStreetNetwork n = Network(positions,
                (60L, narrow, new long[] { 3, 4, 5, 6 }),
                (61L, wide, new long[] { 1, 2 }));
            float need = (wide.TotalWidth + narrow.TotalWidth) * 0.5f + OsmStreetNetwork.ApartGap;
            Assert.That(n.Pieces.Where(p => p.WayId == 61).All(p => Math.Abs(p.A.Y) < 0.01f && Math.Abs(p.D.Y) < 0.01f), Is.True);
            Assert.That(LeastGap(n, 60, 61, 60f), Is.GreaterThan(need - 0.6f));
        }

        [Test]
        public void AFootpathBesideARailwayIsNeverMovedOntoTheTrack()
        {
            // A footpath squeezed between a trunk road and a railway: moved off the road, it would go onto the
            // track. It moves no nearer the track than it was, and the track stays where it was.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [2] = new Vector2(300, 0),           // the trunk road
                [3] = new Vector2(-300, 14), [4] = new Vector2(300, 14),         // the railway
                [5] = new Vector2(-250, 40), [6] = new Vector2(-150, 8), [7] = new Vector2(150, 8), [8] = new Vector2(250, 40),
            };
            OsmStreetNetwork n = Network(positions,
                (70L, Street("highway", "trunk", "lanes", "4"), new long[] { 1, 2 }),
                (71L, Railway(), new long[] { 3, 4 }),
                (72L, Street("highway", "pedestrian"), new long[] { 5, 6, 7, 8 }));
            Assert.That(n.Pieces.Where(p => p.WayId == 71).All(p => Math.Abs(p.A.Y - 14f) < 0.01f && Math.Abs(p.D.Y - 14f) < 0.01f), Is.True, "the track stays");
            float toTrack = n.Pieces.Where(p => p.WayId == 72).SelectMany(p => p.Points)
                .Where(at => Math.Abs(at.X) <= 151f).Min(at => Math.Abs(14f - at.Y));
            Assert.That(toTrack, Is.GreaterThanOrEqualTo(6f - 0.01f), "no nearer the track than OSM drew it");
        }

        [Test]
        public void TheSameStreetsGiveTheSamePointsInAnyOrder()
        {
            // Lockstep: the moves depend only on the data, not on the order the ways come in.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [2] = new Vector2(300, 0),
                [3] = new Vector2(-300, 30), [4] = new Vector2(-200, 4), [5] = new Vector2(0, 4), [6] = new Vector2(100, 30),
                [7] = new Vector2(-300, -30), [8] = new Vector2(-100, -5), [9] = new Vector2(100, -5), [10] = new Vector2(300, -30),
            };
            var ways = new (long, OsmStreetProfile, long[])[]
            {
                (50L, Street("highway", "primary", "lanes", "4"), new long[] { 1, 2 }),
                (51L, Street("highway", "service"), new long[] { 3, 4, 5, 6 }),
                (52L, Street("highway", "residential"), new long[] { 7, 8, 9, 10 }),
            };
            OsmStreetNetwork a = Network(positions, ways);
            OsmStreetNetwork b = Network(positions, ways.Reverse().ToArray());
            string Points(OsmStreetNetwork n) => string.Join(";", n.Pieces.OrderBy(p => p.WayId).ThenBy(p => p.Index)
                .Select(p => FormattableString.Invariant($"{p.WayId}:{p.A.X:0.###},{p.A.Y:0.###},{p.D.X:0.###},{p.D.Y:0.###}")));
            Assert.That(Points(b), Is.EqualTo(Points(a)));
        }

        // ---------------------------------------------------------------- #1213, #1201: motorway carriageways

        /// <summary>
        /// The least distance from a way's curves (sampled every few metres, away from its street's ends) to another
        /// way's curves, metres: what the road meshes are built along.
        /// </summary>
        static float CurveGap(OsmStreetNetwork n, long way, long other, float skipEnds)
        {
            List<Vector2> Samples(OsmStreetPiece p)
            {
                var samples = new List<Vector2>();
                int steps = Math.Max(2, (int)(p.ChordLength / 2f));
                for (int k = 0; k <= steps; k++) samples.Add(OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, k / (float)steps));
                return samples;
            }

            var line = new List<Vector2>();
            foreach (OsmStreetPiece p in n.Pieces.Where(p => p.WayId == other)) line.AddRange(Samples(p));
            float least = float.MaxValue;
            foreach (OsmStreetPiece p in n.Pieces.Where(p => p.WayId == way))
            {
                foreach (Vector2 at in Samples(p))
                {
                    if (Vector2.Distance(at, p.EdgeStart) < skipEnds || Vector2.Distance(at, p.EdgeEnd) < skipEnds) continue;
                    foreach (Vector2 q in line) least = Math.Min(least, Vector2.Distance(at, q));
                }
            }

            Assert.That(least, Is.LessThan(float.MaxValue), "some of it measured");
            return least;
        }

        /// <summary>Lanes coming into and going out of the junction at <paramref name="at"/>, over all its arms.</summary>
        static (int In, int Out) InOut(OsmStreetNetwork n, Vector2 at)
        {
            // The built junction nearest OSM's node: it moves with the lanes' placement (#1252).
            float nearest = 3f;
            Vector2 osm = at;
            foreach (OsmStreetPiece p in n.Pieces)
            {
                foreach (Vector2 end in new[] { p.A, p.D })
                {
                    if (Vector2.Distance(end, osm) >= nearest) continue;
                    nearest = Vector2.Distance(end, osm);
                    at = end;
                }
            }

            int lanesIn = 0, lanesOut = 0;
            foreach (OsmStreetPiece p in n.Pieces)
            {
                bool start = Vector2.Distance(p.A, at) < 0.01f, end = Vector2.Distance(p.D, at) < 0.01f;
                if (!start && !end) continue;
                int forward = p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward);
                int backward = p.Profile.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward);
                lanesIn += end ? forward : backward;
                lanesOut += end ? backward : forward;
            }

            return (lanesIn, lanesOut);
        }

        [TestCase("motorway", false)]
        [TestCase("trunk", false)]
        [TestCase("primary", true)]
        public void OnlyTownDualCarriagewaysAreMergedIntoOneStreet(string highway, bool merged)
        {
            // Motorways and trunk roads stay two one-way carriageways, as OSM draws them (the maintainer's decision
            // on #1213); a town avenue's two carriageways still become one divided street (#566).
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-10, 300), [2] = new Vector2(-10, -300),
                [3] = new Vector2(10, -300), [4] = new Vector2(10, 300),
            };
            OsmStreetProfile carriageway = Street("highway", highway, "oneway", "yes", "lanes", "2", "name", "Avenida");
            OsmStreetNetwork n = Network(positions, (10L, carriageway, new long[] { 1, 2 }), (11L, carriageway, new long[] { 3, 4 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(merged ? 1 : 0));
            Assert.That(n.Pieces.Select(p => p.WayId).Distinct().Count(), Is.EqualTo(merged ? 1 : 2));
            if (merged) return;
            foreach (OsmStreetPiece p in n.Pieces)
            {
                Assert.That(p.Profile.Lanes.Any(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward), Is.False, "each one way only");
            }
        }

        [TestCase(12f)]
        [TestCase(25f)]
        public void MotorwayCarriagewaysThatPartAndMeetAgainDoNotLieOverEachOther(float apart)
        {
            // A two-way motorway way parts into its two carriageways, which run side by side 300 m and meet again in
            // a two-way way (#1201). Built where OSM drew them 12 m apart, the two 3-lane carriageways lay over each
            // other; 25 m apart they are clear and stay where they are. Neither is merged into one street (#1213).
            float x = apart * 0.5f;
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -500), [2] = new Vector2(0, -200),
                [3] = new Vector2(x, -150), [4] = new Vector2(x, 150),
                [5] = new Vector2(0, 200), [6] = new Vector2(0, 500),
                [7] = new Vector2(-x, 150), [8] = new Vector2(-x, -150),
            };
            OsmStreetProfile twoWay = Street("highway", "motorway", "oneway", "no", "lanes", "6");
            OsmStreetProfile carriageway = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetNetwork n = Network(positions,
                (40L, twoWay, new long[] { 1, 2 }),
                (41L, carriageway, new long[] { 2, 3, 4, 5 }),
                (42L, carriageway, new long[] { 5, 7, 8, 2 }),
                (43L, twoWay, new long[] { 5, 6 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));
            Assert.That(n.Pieces.Select(p => p.WayId).Distinct(), Is.EquivalentTo(new[] { 40L, 41L, 42L, 43L }));
            float need = carriageway.TotalWidth + OsmStreetNetwork.ApartGap;
            Assert.That(CurveGap(n, 42, 41, 100f), Is.GreaterThan(need - 0.6f), "their surfaces clear of each other");
            if (apart > need) Assert.That(n.PushedApart, Is.EqualTo(0), "already clear: left where OSM drew them");

            // Every lane that comes in at either end has a way out.
            foreach (Vector2 fork in new[] { positions[2], positions[5] })
            {
                (int lanesIn, int lanesOut) = InOut(n, fork);
                Assert.That(lanesIn, Is.EqualTo(6));
                Assert.That(lanesOut, Is.EqualTo(6));
            }
        }

        [Test]
        public void CarriagewaysClearByTheirPlacementAreNotPushedOverASlipRoad()
        {
            // Lisbon's 2a Circular at the Eixo Norte-Sul (#1238): 4 and 5 lanes the opposite ways, OSM's lines 12.5 m apart, each the
            // middle of its second lane, so the roads are 1 m clear of each other. Measured on OSM's lines they were pushed
            // 6 m further apart, and the westbound one went over its own exit on the right, which then left it on the left.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(400, 0), [2] = new Vector2(200, 0), [3] = new Vector2(-400, 0),
                [4] = new Vector2(100, 5), [5] = new Vector2(0, 12), [6] = new Vector2(-150, 50),
                [7] = new Vector2(-400, -14), [8] = new Vector2(400, -14),
            };
            OsmStreetProfile west = Street("highway", "trunk", "oneway", "yes", "lanes", "4", "placement", "middle_of:2");
            OsmStreetProfile east = Street("highway", "trunk", "oneway", "yes", "lanes", "5", "placement", "middle_of:2");
            OsmStreetNetwork n = Network(positions,
                (60L, Street("highway", "trunk", "oneway", "yes", "lanes", "3"), new long[] { 1, 2 }),
                (61L, west, new long[] { 2, 3 }),
                (62L, Street("highway", "trunk_link", "oneway", "yes", "lanes", "2"), new long[] { 2, 4, 5, 6 }),
                (63L, east, new long[] { 7, 8 }));
            Assert.That(14f + west.PlacementOffset + east.PlacementOffset, Is.GreaterThan((west.TotalWidth + east.TotalWidth) * 0.5f + OsmStreetNetwork.ApartGap), "clear as they are laid");
            Assert.That(n.PushedApart, Is.EqualTo(0));
            foreach (OsmStreetPiece p in n.Pieces.Where(p => p.WayId == 61))
            {
                for (int k = 0; k <= 10; k++)
                {
                    Vector2 at = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, k / 10f);
                    Assert.That(at.Y, Is.LessThan(west.PlacementOffset + 0.5f), $"on its own line at {at.X:0}");
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ASlipRoadJoiningWhereTheNextOneLeavesMakesTwoForks(bool drawnAgainstTraffic)
        {
            // Between two loops of a cloverleaf OSM maps the join and the exit on one node (#1238).
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300, 0), [2] = new Vector2(0, 0), [3] = new Vector2(300, 0),
                [4] = new Vector2(-150, -60), [5] = new Vector2(30, -3), [6] = new Vector2(60, -10), [7] = new Vector2(150, -60),
            };
            OsmStreetProfile main = Street("highway", "trunk", "oneway", drawnAgainstTraffic ? "-1" : "yes", "lanes", "4");
            OsmStreetProfile link = Street("highway", "trunk_link", "oneway", drawnAgainstTraffic ? "-1" : "yes", "lanes", "1");
            (long, OsmStreetProfile, long[]) Way(long id, OsmStreetProfile p, params long[] nodes) => (id, p, drawnAgainstTraffic ? nodes.Reverse().ToArray() : nodes);
            OsmStreetNetwork n = Network(positions, Way(70, main, 1, 2), Way(71, main, 2, 3), Way(72, link, 4, 2), Way(73, link, 2, 5, 6, 7));
            Assert.That(n.WeavesSplit, Is.EqualTo(1));

            var nodes = new List<(Vector2 At, List<long> Ways)>();
            foreach (OsmStreetPiece p in n.Pieces)
            {
                foreach (Vector2 end in new[] { p.A, p.D })
                {
                    int k = nodes.FindIndex(o => Vector2.Distance(o.At, end) < 0.01f);
                    if (k < 0) nodes.Add((end, new List<long> { p.WayId }));
                    else nodes[k].Ways.Add(p.WayId);
                }
            }

            (Vector2 At, List<long> Ways) join = nodes.Single(o => o.Ways.Contains(72) && o.Ways.Distinct().Count() > 1), exit = nodes.Single(o => o.Ways.Contains(73) && o.Ways.Distinct().Count() > 1);
            Assert.That(join.Ways, Is.EquivalentTo(new[] { 70L, 71L, 72L }), "first the one joins");
            Assert.That(exit.Ways, Is.EquivalentTo(new[] { 71L, 71L, 73L }), "then the other leaves");
            Assert.That(exit.At.X - join.At.X, Is.EqualTo(OsmStreetNetwork.WeaveApart).Within(0.5f));
            foreach (Vector2 fork in new[] { join.At, exit.At })
            {
                (int lanesIn, int lanesOut) = InOut(n, fork);
                Assert.That(Math.Max(lanesIn, lanesOut), Is.EqualTo(5));
                Assert.That(Math.Min(lanesIn, lanesOut), Is.EqualTo(4));
            }
        }

        [Test]
        public void MotorwayCarriagewaysOnTwinViaductsAreKeptApart()
        {
            // Two carriageways on viaducts of their own, 13 m apart (#1201): kept apart as on the ground. A street
            // on the ground under them is not moved off them, nor they off it.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-6, 300), [2] = new Vector2(-6, -300),
                [3] = new Vector2(7, -300), [4] = new Vector2(7, 300),
                [5] = new Vector2(-300, 3), [6] = new Vector2(300, 3),
            };
            OsmStreetProfile viaduct = Street("highway", "motorway", "oneway", "yes", "lanes", "3", "bridge", "viaduct", "layer", "1");
            OsmStreetNetwork n = Network(positions,
                (10L, viaduct, new long[] { 1, 2 }),
                (11L, viaduct, new long[] { 3, 4 }),
                (12L, Street("highway", "residential", "oneway", "yes"), new long[] { 5, 6 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(0));
            Assert.That(CurveGap(n, 11, 10, 60f), Is.GreaterThan(viaduct.TotalWidth + OsmStreetNetwork.ApartGap - 0.6f));
            Assert.That(n.Pieces.Where(p => p.WayId == 12).All(p => Math.Abs(p.A.Y - 3f) < 0.01f && Math.Abs(p.D.Y - 3f) < 0.01f), Is.True, "the street under them stays");
        }

        [Test]
        public void ACarriagewayDrawnAgainstItsTrafficStillLeavesTheJunction()
        {
            // The #1188 test found 22 nodes where every arm comes in or every arm goes out. Each but one is where
            // the road editor refused the arm that leaves (or feeds) it, too steep or into a pier: the import
            // itself keeps each carriageway's direction, oneway=-1 included, as this checks.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(0, -300), [2] = new Vector2(0, 0), [3] = new Vector2(0, 300),
                [4] = new Vector2(-60, -250),
            };
            OsmStreetNetwork n = Network(positions,
                (50L, Street("highway", "trunk", "oneway", "yes", "lanes", "2"), new long[] { 1, 2 }),
                (51L, Street("highway", "trunk", "oneway", "-1", "lanes", "3"), new long[] { 3, 2 }),
                (52L, Street("highway", "trunk_link", "oneway", "yes", "lanes", "1"), new long[] { 4, 2 }));
            (int lanesIn, int lanesOut) = InOut(n, positions[2]);
            Assert.That(lanesIn, Is.EqualTo(3), "the carriageway and the slip road come in");
            Assert.That(lanesOut, Is.EqualTo(3), "the carriageway drawn against its traffic leaves");
        }
    }
}
