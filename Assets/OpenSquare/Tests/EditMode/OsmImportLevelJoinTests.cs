using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Joins the street network lost where streets change level (issue #1248): a piece too short for the road editor
    /// at a ramp's landing or at a way's end, and a short street brought down to the ground between two flyovers, too
    /// steep at both ends. The editor refused those pieces and the joins at their ends went with them. Free of Unity.
    /// </summary>
    public class OsmImportLevelJoinTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static OsmStreetProfile Street(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(d);
        }

        static OsmStreetNetwork Network(Dictionary<long, Vector2> positions, params (long id, OsmStreetProfile profile, long[] nodes)[] ways) =>
            OsmStreetNetwork.FromWays(ways, positions, Min, Max);

        static readonly OsmStreetProfile Link = Street("highway", "trunk_link", "oneway", "yes");
        static readonly OsmStreetProfile Flyover = Street("highway", "trunk_link", "oneway", "yes", "bridge", "yes", "layer", "1");
        static readonly OsmStreetProfile Below = Street("highway", "primary");

        /// <summary>
        /// Two flyovers along the x axis, each over a street just short of its inner end (so neither lands), joined by a
        /// link on the ground from x = -<paramref name="halfGap"/> to +<paramref name="halfGap"/>.
        /// </summary>
        static OsmStreetNetwork Flyovers(float halfGap, bool overTheLink = false)
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-halfGap - 200f, 0f), [2] = new Vector2(-halfGap, 0f), [3] = new Vector2(halfGap, 0f), [4] = new Vector2(halfGap + 200f, 0f),
                [5] = new Vector2(-halfGap - 15f, -80f), [6] = new Vector2(-halfGap - 15f, 80f),
                [7] = new Vector2(halfGap + 15f, -80f), [8] = new Vector2(halfGap + 15f, 80f),
                [9] = new Vector2(0f, -80f), [10] = new Vector2(0f, 80f),
                [11] = new Vector2(-50f, -80f), [12] = new Vector2(-50f, 80f),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (20, Flyover, new long[] { 1, 2 }),
                (21, Link, new long[] { 2, 3 }),
                (22, Flyover, new long[] { 3, 4 }),
                (23, Below, new long[] { 5, 6 }),
                (24, Below, new long[] { 7, 8 }),
            };
            if (overTheLink)
            {
                // Another flyover crosses the link, over a street of its own so it is lifted.
                ways.Add((25, Street("highway", "primary", "bridge", "yes", "layer", "1"), new long[] { 9, 10 }));
                ways.Add((26, Below, new long[] { 11, 12 }));
                positions[11] = new Vector2(-30f, 40f);
                positions[12] = new Vector2(30f, 40f);
            }

            return Network(positions, ways.ToArray());
        }

        [Test]
        public void AShortLinkBetweenTwoFlyoversStaysUp()
        {
            OsmStreetNetwork n = Flyovers(26f);
            OsmStreetPiece[] link = n.Pieces.Where(p => p.WayId == 21).ToArray();
            Assert.That(n.Landings, Is.Zero, "neither flyover lands: each crosses its street just short of its inner end");
            Assert.That(link, Is.Not.Empty);
            Assert.That(link.All(p => p.Lifted && p.StartLevel == 1 && p.EndLevel == 1 && p.EdgeStartLevel == 1 && p.EdgeEndLevel == 1), Is.True,
                "up at the flyovers' level, not down to the ground and back in 52 m");
            Assert.That(n.KeptUp, Is.EqualTo(1));
            Assert.That(n.Pieces.Where(p => p.WayId == 23 || p.WayId == 24).All(p => p.StartLevel == 0 && p.EndLevel == 0), Is.True, "the streets below stay on the ground");
        }

        [Test]
        public void ALongLinkBetweenTwoFlyoversComesDown()
        {
            OsmStreetNetwork n = Flyovers(OsmStreetNetwork.UnderpassReach);
            Assert.That(n.KeptUp, Is.Zero, "room to come down to the ground and climb back");
            Assert.That(n.Pieces.Where(p => p.WayId == 21).All(p => !p.Lifted), Is.True);
        }

        [Test]
        public void ALinkAFlyoverPassesOverComesDown()
        {
            OsmStreetNetwork n = Flyovers(26f, overTheLink: true);
            Assert.That(n.Pieces.Where(p => p.WayId == 25).All(p => p.Lifted), Is.True, "the flyover over it is lifted");
            Assert.That(n.Pieces.Where(p => p.WayId == 21).All(p => !p.Lifted), Is.True, "kept up, it would stand in the flyover's way");
        }

        [Test]
        public void ALandingNearTheFarEndLeavesNoPieceTooShortToBuild()
        {
            // A flyover from the end of a 40 m street on the ground, over a street 3 m short of its far end, where another
            // flyover goes on. It lands at its start (the street there is too short to climb to it); cut at the crossing,
            // its last 3 m was a piece of its own, which the road editor refuses, losing the join with the flyover beyond.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-40f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(100f, 0f), [4] = new Vector2(300f, 0f),
                [5] = new Vector2(97f, -80f), [6] = new Vector2(97f, 80f),
                [7] = new Vector2(200f, -80f), [8] = new Vector2(200f, 80f),
            };
            OsmStreetNetwork n = Network(positions,
                (30, Link, new long[] { 1, 2 }),
                (31, Flyover, new long[] { 2, 3 }),
                (32, Flyover, new long[] { 3, 4 }),
                (33, Below, new long[] { 5, 6 }),
                (34, Below, new long[] { 7, 8 }));
            OsmStreetPiece[] flyover = n.Pieces.Where(p => p.WayId == 31).ToArray();
            Assert.That(n.Landings, Is.EqualTo(1));
            Assert.That(flyover.Min(p => p.ChordLength), Is.GreaterThanOrEqualTo(OsmStreetNetwork.MinPiece), "no piece the road editor refuses as too short");
            Assert.That(flyover.Any(p => Vector2.Distance(p.D, positions[3]) < 3f && p.EndLevel == 1), Is.True, "it reaches the next flyover, at its level"); // the junction moves with the lanes' placement (#1252)
            Assert.That(flyover.Any(p => Vector2.Distance(p.A, positions[2]) < 3f && p.StartLevel == 0), Is.True, "and lands on the ground at its start");
        }

        [Test]
        public void ARampsLandingJustPastABendLeavesNoPieceTooShortToBuild()
        {
            // As at Sete Rios (way 28356259): a flyover lands at its start, and the crossing it lands short of is 2 m past
            // a bend of its OSM line. The ramp's line ends with those 2 m, which one curve with the rest cannot take: they
            // were a piece of their own, which the road editor refuses, losing the ramp's join with the flyover.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-40f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(60f, 0f), [4] = new Vector2(60f, 60f), [5] = new Vector2(60f, 260f),
                [6] = new Vector2(40f, 2f), [7] = new Vector2(80f, 2f),
                [8] = new Vector2(20f, 160f), [9] = new Vector2(100f, 160f),
            };
            OsmStreetNetwork n = Network(positions,
                (40, Link, new long[] { 1, 2 }),
                (41, Flyover, new long[] { 2, 3, 4 }),
                (42, Flyover, new long[] { 4, 5 }),
                (43, Below, new long[] { 6, 7 }),
                (44, Below, new long[] { 8, 9 }));
            OsmStreetPiece[] flyover = n.Pieces.Where(p => p.WayId == 41).ToArray();
            Assert.That(n.Landings, Is.EqualTo(1));
            Assert.That(flyover.Min(p => p.ChordLength), Is.GreaterThanOrEqualTo(OsmStreetNetwork.MinPiece), "no piece the road editor refuses as too short");
            OsmStreetPiece ramp = flyover.Single(p => p.EdgeStartLevel == 0);
            float clear = Below.TotalWidth * 0.5f + OsmStreetNetwork.LandingClearance;
            Assert.That(OsmStreetNetwork.DistanceToSegment(ramp.D, positions[6], positions[7]), Is.GreaterThanOrEqualTo(clear - 0.01f),
                "the ramp runs in one piece to where it is clear of the street it crosses (#1211), not onto its line");
            Assert.That(flyover.Any(p => Vector2.Distance(p.D, positions[4]) < 3f), Is.True, "and the flyover on to the next"); // the junction moves with the lanes' placement (#1252)
        }

        [Test]
        public void ALandingRampTopsOutClearOfTheStreetItCrosses()
        {
            // As at the Eixo Norte-Sul in Lumiar (ways 22875284 and 29992982, #1211, #1215): a flyover lands at its start and
            // passes over a slip road on the ground that has an OSM point right under it. Cut at the crossing, the ramp's top
            // lay on that point: the road editor (its snap is flat) joined the ramp and the slip road there, and the audit's
            // map of OSM's roads took it for a junction of four arms that the game had not built.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-40f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(200f, 0f),
                [5] = new Vector2(70f, -80f), [6] = new Vector2(60f, 0f), [7] = new Vector2(50f, 80f),
            };
            OsmStreetNetwork n = Network(positions,
                (50, Link, new long[] { 1, 2 }),
                (51, Flyover, new long[] { 2, 3 }),
                (52, Link, new long[] { 5, 6, 7 }));
            Assert.That(n.Landings, Is.EqualTo(1));
            OsmStreetPiece[] flyover = n.Pieces.Where(p => p.WayId == 51).ToArray();
            OsmStreetPiece ramp = flyover.Single(p => p.EdgeStartLevel == 0);
            Assert.That(ramp.EdgeEndLevel, Is.EqualTo(1), "up at the flyover's level at its top");
            float clear = Link.TotalWidth * 0.5f + OsmStreetNetwork.LandingClearance;
            // From the slip road as laid, its driving lanes on OSM's line (#1252).
            float off = float.MaxValue;
            foreach (OsmStreetPiece q in n.Pieces.Where(q => q.WayId == 52))
            {
                for (int k = 1; k < q.Points.Length; k++) off = Math.Min(off, OsmStreetNetwork.DistanceToSegment(ramp.D, q.Points[k - 1], q.Points[k]));
            }

            Assert.That(off, Is.GreaterThanOrEqualTo(clear - 0.01f), "its top is clear of the slip road's edge");
            Assert.That(ramp.D.X, Is.LessThan(60f), "short of the crossing, on the side it climbs from");
            foreach (OsmStreetPiece p in flyover)
            {
                foreach (OsmStreetPiece q in n.Pieces.Where(q => q.WayId == 52))
                {
                    foreach (Vector2 end in new[] { q.A, q.D })
                    {
                        Assert.That(Vector2.Distance(p.A, end), Is.GreaterThan(1.5f), "no end of the flyover on an end of the slip road");
                        Assert.That(Vector2.Distance(p.D, end), Is.GreaterThan(1.5f), "no end of the flyover on an end of the slip road");
                    }
                }
            }
        }
    }
}
