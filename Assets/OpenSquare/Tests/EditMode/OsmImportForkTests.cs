using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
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
        public void MotorwayCarriagewaysNamedApartAreStillOneMotorway()
        {
            // North of the bridge OSM names the southbound carriageway after the bridge and the northbound one
            // after the motorway it leads to. 15 m apart, unmerged, their surfaces lay over each other.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-7, 300), [2] = new Vector2(-7, -300),
                [3] = new Vector2(8, -300), [4] = new Vector2(8, 300),
            };
            OsmStreetNetwork n = Network(positions,
                (10L, Street("highway", "motorway", "oneway", "yes", "lanes", "4", "name", "Bridge"), new long[] { 1, 2 }),
                (11L, Street("highway", "motorway", "oneway", "yes", "lanes", "3", "name", "Motorway South"), new long[] { 3, 4 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(1));
            Assert.That(n.Pieces.Select(p => p.WayId).Distinct(), Is.EquivalentTo(new[] { 10L }));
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
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-8, 300), [2] = new Vector2(-8, 0), [3] = new Vector2(-8, -300),
                [4] = new Vector2(8, -300), [5] = new Vector2(8, 300),
                [20] = new Vector2(-40, 250), [21] = new Vector2(-30, 120), [22] = new Vector2(-18, 28),
            };
            OsmStreetProfile motorway = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetNetwork n = Network(positions,
                (30L, motorway, new long[] { 1, 2, 3 }),
                (31L, motorway, new long[] { 4, 5 }),
                (32L, Street("highway", "motorway_link", "oneway", "yes", "lanes", "1"), new long[] { 20, 21, 22, 2 }));
            Assert.That(n.MergedCarriageways, Is.EqualTo(1));
            Assert.That(n.FollowedPoints, Is.GreaterThan(0));
            OsmStreetPiece[] slip = n.Pieces.Where(p => p.WayId == 32).ToArray();
            Assert.That(slip.Any(p => Vector2.Distance(p.D, new Vector2(0, 0)) < 0.01f), Is.True, "it meets the merged motorway");
            Assert.That(slip.Min(TightestRadius), Is.GreaterThan(30f), "no sharp bend at its end");
            Assert.That(slip.Any(p => Vector2.Distance(p.A, positions[20]) < 0.01f), Is.True, "far from the junction it is where OSM drew it");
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
    }
}
