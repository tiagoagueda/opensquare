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
    }
}
