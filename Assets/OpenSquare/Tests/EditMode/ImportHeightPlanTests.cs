using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The heights the city import plans for railways and bridges (<see cref="ImportHeightPlan"/>, issues #1101,
    /// #1104, #1105, #1113): a railway on the noisy ground of a surface model gets ends a grade apart, a deck seen
    /// in the ground is not taken for it, a railway lifted over a street climbs to it on its approaches, and a
    /// join in mid-viaduct stands on the line between where the viaduct lands.
    /// </summary>
    public class ImportHeightPlanTests
    {
        const double RailGrade = 0.0125, RoadGrade = 0.05, Lift = 7.0;

        static OsmStreetProfile Railway(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetNetwork.RailProfile(dictionary, new OsmStreetOptions { RailRules = RailRules.Default() });
        }

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        /// <summary>A piece along a straight line from <paramref name="from"/> to <paramref name="to"/>, a point every 20 m, its edge its own.</summary>
        static OsmStreetPiece Piece(int edge, OsmStreetProfile profile, Vector2 from, Vector2 to, bool lifted = false, int level = 0)
        {
            float length = Vector2.Distance(from, to);
            int steps = Math.Max(1, (int)Math.Ceiling(length / 20f));
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++) points[i] = Vector2.Lerp(from, to, i / (float)steps);
            return new OsmStreetPiece
            {
                WayId = 1000 + edge,
                Edge = edge,
                Profile = profile,
                A = from,
                B = Vector2.Lerp(from, to, 1f / 3f),
                C = Vector2.Lerp(from, to, 2f / 3f),
                D = to,
                Points = points,
                Bridge = profile.Bridge,
                Tunnel = profile.Tunnel,
                Lifted = lifted,
                StartLevel = level,
                EndLevel = level,
                EdgeStart = from,
                EdgeEnd = to,
                EdgeStartLevel = level,
                EdgeEndLevel = level,
                EdgeLength = length,
                StartAlong = 0f,
                EndAlong = length,
            };
        }

        static ImportHeightPlan.Rules Rules(Func<double, double, double> ground, Func<double, double, double?> existing = null) => new ImportHeightPlan.Rules
        {
            Ground = ground,
            Existing = existing ?? ((x, z) => null),
            MaxGrade = p => p.Profile.Rail != null ? RailGrade : RoadGrade,
            LiftPerLevel = _ => Lift,
        };

        static double Height(ImportHeightPlan plan, float x, float z)
        {
            Assert.That(plan.TryGet(x, z, out double h), Is.True, $"a height at ({x}, {z})");
            return h;
        }

        /// <summary>Ground from heights along x, straight between them (the surface model's ground under a railway by the river, #1113).</summary>
        static Func<double, double, double> AlongX(params (double X, double H)[] points) => (x, z) =>
        {
            if (x <= points[0].X) return points[0].H;
            for (int i = 1; i < points.Length; i++)
            {
                if (x <= points[i].X) return points[i - 1].H + (points[i].H - points[i - 1].H) * (x - points[i - 1].X) / (points[i].X - points[i - 1].X);
            }

            return points[points.Length - 1].H;
        };

        [Test]
        public void ARailwayOnNoisyGroundByTheRiverGetsEndsItsGradeCanJoin()
        {
            // Way 822995028 at Alcântara (#1113): the surface model under it, 1.8 to 11.8 m on ground 3 to 7 m up.
            Func<double, double, double> ground = AlongX((0, 6.2), (100, 1.8), (126, 3.1), (204, 4.7), (271, 4.1), (316, 3.6), (331, 3.5),
                (353, 3.7), (432, 3.8), (513, 11.6), (533, 11.8), (578, 3.1), (626, 3.0));
            OsmStreetProfile rail = Railway("railway", "rail", "maxspeed", "90");
            float[] ends = { 0f, 107f, 291f, 626f };
            var pieces = new List<OsmStreetPiece>();
            for (int i = 1; i < ends.Length; i++) pieces.Add(Piece(i, rail, new Vector2(ends[i - 1], 0f), new Vector2(ends[i], 0f)));

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            for (int i = 1; i < ends.Length; i++)
            {
                double a = Height(plan, ends[i - 1], 0f), d = Height(plan, ends[i], 0f);
                Assert.That(Math.Abs(d - a), Is.LessThanOrEqualTo(RailGrade * (ends[i] - ends[i - 1])),
                    $"the piece from {ends[i - 1]} m to {ends[i]} m climbs within its grade, so the editor need not jump at an end");
                Assert.That(a, Is.InRange(1.5, 7.0), "on the ground by the river, not 110 m up");
            }

            Assert.That(plan.Pads, Is.Not.Empty, "the ground at the ends is set to the railway's height");
            foreach (ImportHeightPlan.Pad pad in plan.Pads)
            {
                Assert.That(plan.TryGet(pad.X, pad.Z, out double h) && Math.Abs(h - pad.Height) < 1e-9, Is.True);
            }
        }

        [Test]
        public void ADeckOverTheLineSeenInTheGroundIsNotTheGround()
        {
            // A railway on flat ground at 5 m, a 20 m wide deck 6 m above it across its middle, which the surface model takes for ground.
            Func<double, double, double> ground = (x, z) => Math.Abs(x - 100) < 10 ? 11.0 : 5.0;
            OsmStreetProfile rail = Railway("railway", "rail");
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, rail, new Vector2(0f, 0f), new Vector2(100f, 0f)),
                Piece(1, rail, new Vector2(100f, 0f), new Vector2(200f, 0f)),
            };

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            Assert.That(Height(plan, 0f, 0f), Is.EqualTo(5.0).Within(0.01));
            Assert.That(Height(plan, 200f, 0f), Is.EqualTo(5.0).Within(0.01));
            Assert.That(Height(plan, 100f, 0f), Is.EqualTo(5.0).Within(0.3), "under the deck the railway stays on the ground");
            Assert.That(plan.Pads, Has.Exactly(1).Matches<ImportHeightPlan.Pad>(p => Math.Abs(p.X - 100) < 0.01 && Math.Abs(p.Height - 5.0) < 0.3),
                "the ground under the deck is set down to the railway's");
        }

        [Test]
        public void ARailwayOnFlatGroundNextToALandmarkDeckIsBuiltAtGroundLevel()
        {
            // #1113: a deck's end 40 m up, 30 m off the line, is no height of the railway's.
            Func<double, double, double> ground = (x, z) => 5.0;
            Func<double, double, double?> existing = (x, z) => Math.Abs(x - 150) < 1 && Math.Abs(z - 30) < 1 ? 40.0 : (double?)null;
            OsmStreetProfile rail = Railway("railway", "rail");
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, rail, new Vector2(0f, 0f), new Vector2(150f, 0f)),
                Piece(1, rail, new Vector2(150f, 0f), new Vector2(300f, 0f)),
            };

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground, existing));
            foreach (float x in new[] { 0f, 150f, 300f }) Assert.That(Height(plan, x, 0f), Is.EqualTo(5.0).Within(1e-6));
            Assert.That(plan.Pads, Is.Empty, "nothing to set: the ground is the railway's");
            Assert.That(plan.TryGet(150, 30, out _), Is.False, "the deck's end is not the plan's");
        }

        [Test]
        public void ANodeAlreadyBuiltKeepsItsHeight()
        {
            Func<double, double, double> ground = (x, z) => 5.0;
            Func<double, double, double?> existing = (x, z) => Math.Abs(x) < 0.5 && Math.Abs(z) < 0.5 ? 6.0 : (double?)null;
            var pieces = new List<OsmStreetPiece> { Piece(0, Railway("railway", "rail"), new Vector2(0f, 0f), new Vector2(300f, 0f)) };
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground, existing));
            Assert.That(Height(plan, 0f, 0f), Is.EqualTo(6.0));
            Assert.That(Height(plan, 300f, 0f), Is.EqualTo(5.0).Within(0.05));
            Assert.That(plan.Pads, Has.None.Matches<ImportHeightPlan.Pad>(p => Math.Abs(p.X) < 0.5), "a node already built is left as it is");
        }

        [Test]
        public void ARailwayLiftedOverAStreetClimbsToItOnItsApproaches()
        {
            // #1101: a railway bridge (OSM layer 3) over a street on flat ground. It clears one level, not three, and the
            // track on the ground climbs to it at the railway's grade instead of jumping up at the bridge's end.
            Func<double, double, double> ground = (x, z) => 0.0;
            OsmStreetProfile rail = Railway("railway", "rail");
            OsmStreetProfile bridge = Railway("railway", "rail", "bridge", "yes", "layer", "3");
            var pieces = new List<OsmStreetPiece>
            {
                Piece(1, bridge, new Vector2(800f, 0f), new Vector2(840f, 0f), lifted: true, level: 3),
                Piece(0, rail, new Vector2(0f, 0f), new Vector2(800f, 0f)),
                Piece(2, rail, new Vector2(840f, 0f), new Vector2(1640f, 0f)),
            };

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            Assert.That(Height(plan, 800f, 0f), Is.InRange(Lift - 1e-6, Lift + 0.5), "the bridge's ends clear the street below, one level up");
            Assert.That(Height(plan, 840f, 0f), Is.InRange(Lift - 1e-6, Lift + 0.5));
            Assert.That(Height(plan, 0f, 0f), Is.EqualTo(0.0).Within(0.5), "far enough back the railway is on the ground");
            Assert.That(Height(plan, 800f, 0f) - Height(plan, 0f, 0f), Is.LessThanOrEqualTo(RailGrade * 800), "the approach climbs within its grade");
            Assert.That(plan.Pads, Is.Not.Empty, "the approach's end is raised on an embankment to meet the bridge");
        }

        [Test]
        public void AJoinInMidViaductStandsOnTheLineBetweenItsLandings()
        {
            // #1104: a motorway viaduct 900 m long over a valley 10 m deep at its middle, landing at 70 m and 47 m. The join
            // half way along (a slip road meets it there) is on the deck's line, not over the valley floor.
            Func<double, double, double> ground = (x, z) => z <= 450 ? 70 - 60 * z / 450 : 10 + 37 * (z - 450) / 450;
            OsmStreetProfile viaduct = Street("highway", "motorway", "bridge", "viaduct");
            Assert.That(viaduct.Bridge, Is.True);
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, viaduct, new Vector2(0f, 0f), new Vector2(0f, 450f)),
                Piece(1, viaduct, new Vector2(0f, 450f), new Vector2(0f, 900f)),
            };

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            Assert.That(Height(plan, 0f, 0f), Is.EqualTo(70.0).Within(0.01));
            Assert.That(Height(plan, 0f, 900f), Is.EqualTo(47.0).Within(0.01));
            Assert.That(Height(plan, 0f, 450f), Is.EqualTo(58.5).Within(0.5), "half way between its landings, not 10 m up");
            Assert.That(plan.Pads, Is.Empty, "a road bridge sets no ground");
        }

        [Test]
        public void TunnelsAndStreetsOnTheGroundAreNotPlanned()
        {
            Assert.That(ImportHeightPlan.Planned(Piece(0, Railway("railway", "subway", "tunnel", "yes"), Vector2.Zero, new Vector2(100f, 0f))), Is.False);
            Assert.That(ImportHeightPlan.Planned(Piece(0, Street("highway", "residential"), Vector2.Zero, new Vector2(100f, 0f))), Is.False);
            Assert.That(ImportHeightPlan.Planned(Piece(0, Railway("railway", "rail"), Vector2.Zero, new Vector2(100f, 0f))), Is.True);
        }
    }
}
