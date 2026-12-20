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
    /// join in mid-viaduct stands on the line between where the viaduct lands. A motorway or trunk road on the ground
    /// keeps to its ground past buildings, trees and the decks over it, within its grade (#1254).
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

        // ------------------------------------------------ motorways and trunk roads on the ground (#1254)

        /// <summary>The grade the plan holds a road to: its limit less the share kept for its curves.</summary>
        static double PlannedRoadGrade => RoadGrade * new ImportHeightPlan.Rules().GradeShare;

        /// <summary>A road along x from <paramref name="from"/> to <paramref name="to"/> at z, in pieces of <paramref name="step"/> metres, each its own edge.</summary>
        static List<OsmStreetPiece> Chain(OsmStreetProfile profile, float from, float to, float step, int firstEdge, float z = 0f)
        {
            var pieces = new List<OsmStreetPiece>();
            int edge = firstEdge;
            for (float x = from; x < to - 1e-3f; x += step)
            {
                pieces.Add(Piece(edge++, profile, new Vector2(x, z), new Vector2(Math.Min(to, x + step), z)));
            }

            return pieces;
        }

        /// <summary>The planned heights at every piece end along x, and that each piece climbs within the road's grade.</summary>
        static void AssertWithinGrade(ImportHeightPlan plan, float from, float to, float step)
        {
            for (float x = from + step; x <= to + 1e-3f; x += step)
            {
                double a = Height(plan, x - step, 0f), d = Height(plan, x, 0f);
                Assert.That(Math.Abs(d - a), Is.LessThanOrEqualTo(PlannedRoadGrade * step + 1e-6),
                    $"the piece from {x - step} m to {x} m climbs within its grade ({a:0.00} m to {d:0.00} m)");
            }
        }

        [Test]
        public void AMotorwayPastABuildingStaysOnTheGround()
        {
            // Flat ground at 10 m; the surface model has a building 15 m tall and 40 m long on the motorway's line.
            Func<double, double, double> ground = (x, z) => x >= 300 && x <= 340 ? 25.0 : 10.0;
            List<OsmStreetPiece> pieces = Chain(Street("highway", "motorway"), 0f, 700f, 25f, 0);
            Assert.That(ImportHeightPlan.GroundRoad(pieces[0]), Is.True);
            Assert.That(ImportHeightPlan.Planned(pieces[0]), Is.True);

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            for (float x = 0f; x <= 700f; x += 25f) Assert.That(Height(plan, x, 0f), Is.EqualTo(10.0).Within(0.01), $"on the ground at {x} m, not on the roof");
            AssertWithinGrade(plan, 0f, 700f, 25f);
            Assert.That(plan.Pads, Has.Some.Matches<ImportHeightPlan.Pad>(p => p.Road && Math.Abs(p.X - 325) < 0.01 && Math.Abs(p.Height - 10.0) < 0.01),
                "the end on the roof is set down to the road's ground");
            Assert.That(plan.Pads, Has.None.Matches<ImportHeightPlan.Pad>(p => p.X < 290 || p.X > 350), "nothing to set where the ground is the road's");
        }

        [Test]
        public void ATrunkRoadThroughATreeLineKeepsToTheGroundAndItsGrade()
        {
            // Ground rising 1 in 100; a line of trees 20 m tall over 100 m of the road, which the surface model takes for ground.
            Func<double, double, double> ground = (x, z) => 0.01 * x + (x >= 300 && x <= 400 ? 20.0 : 0.0);
            ImportHeightPlan plan = ImportHeightPlan.Make(Chain(Street("highway", "trunk"), 0f, 800f, 25f, 0), Rules(ground));
            // Across what is taken away the road runs level with the higher side's ground: on this slope, up to 1 m over it.
            for (float x = 0f; x <= 800f; x += 25f) Assert.That(Height(plan, x, 0f), Is.EqualTo(0.01 * x).Within(1.0), $"on the ground at {x} m, under the trees");
            AssertWithinGrade(plan, 0f, 800f, 25f);
        }

        [Test]
        public void AMotorwayBridgeOverAValleyLandsOnTheGroundEitherSide()
        {
            // A motorway on the ground at 50 m, over a valley 30 m deep on a bridge 200 m long, and on: the surface model
            // shows the deck, and the trees and buildings by it, 8 m over the ground within 20 m of the bridge's ends.
            Func<double, double, double> ground = (x, z) =>
                x > 410 && x < 590 ? 20.0 : (x >= 380 && x <= 620 ? 58.0 : 50.0);
            OsmStreetProfile road = Street("highway", "motorway");
            OsmStreetProfile bridge = Street("highway", "motorway", "bridge", "yes");
            var pieces = new List<OsmStreetPiece>();
            pieces.AddRange(Chain(road, 0f, 400f, 25f, 0));
            pieces.Add(Piece(100, bridge, new Vector2(400f, 0f), new Vector2(600f, 0f)));
            pieces.AddRange(Chain(road, 600f, 1000f, 25f, 200));

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            Assert.That(Height(plan, 400f, 0f), Is.EqualTo(50.0).Within(0.01), "the bridge lands on the ground on its near side");
            Assert.That(Height(plan, 600f, 0f), Is.EqualTo(50.0).Within(0.01), "and on its far side, not on the deck or the valley floor");
            AssertWithinGrade(plan, 0f, 400f, 25f);
            AssertWithinGrade(plan, 600f, 1000f, 25f);
            Assert.That(plan.Pads, Has.All.Matches<ImportHeightPlan.Pad>(p => p.Road && Math.Abs(p.Height - 50.0) < 0.01));
        }

        [Test]
        public void AMotorwayUnderAViaductAlongItIsNotLiftedByTheDeck()
        {
            // An elevated railway runs 300 m right over a motorway on flat ground at 5 m; the surface model shows its deck, 12 m up.
            Func<double, double, double> ground = (x, z) => x >= 340 && x <= 660 ? 17.0 : 5.0;
            var pieces = new List<OsmStreetPiece> { Piece(500, Railway("railway", "rail", "bridge", "viaduct"), new Vector2(350f, 0f), new Vector2(650f, 0f)) };
            pieces.AddRange(Chain(Street("highway", "motorway"), 0f, 1000f, 25f, 0));

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            for (float x = 0f; x <= 1000f; x += 25f) Assert.That(Height(plan, x, 0f), Is.EqualTo(5.0).Within(0.01), $"on the ground at {x} m, not on the deck");
        }

        [Test]
        public void AStreetLiftedOverAMotorwayKeepsItsClearance()
        {
            // A street on layer 1 crosses a motorway on flat ground at 10 m. The surface model has a dip 4 m deep along the
            // street, so the street was planned from 6 m; the motorway is planned on its ground, at 10 m, and the street clears it.
            Func<double, double, double> ground = (x, z) => x >= 490 && x <= 510 ? 6.0 : 10.0;
            var pieces = new List<OsmStreetPiece>
            {
                Piece(500, Street("highway", "trunk", "layer", "1"), new Vector2(500f, -200f), new Vector2(500f, 200f), lifted: true, level: 1),
            };
            pieces.AddRange(Chain(Street("highway", "motorway"), 0f, 1000f, 25f, 0));

            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(ground));
            double road = Height(plan, 500f, 0f);
            Assert.That(road, Is.EqualTo(10.0).Within(0.01), "the motorway under it is on its ground");
            double over = (Height(plan, 500f, -200f) + Height(plan, 500f, 200f)) * 0.5;
            Assert.That(over - road, Is.GreaterThanOrEqualTo(Lift - 1e-6), "the street over it clears it by a level");
        }

        [Test]
        public void AMotorwayUpAHillSteeperThanItsGradeFollowsTheGround()
        {
            // Real ground rising 6 in 100 for a kilometre, steeper than the motorway's grade: it is cut in no more than a few metres.
            // The road goes on past both ends of the hill; at a dead end its ground is read on one side only.
            Func<double, double, double> ground = (x, z) => 0.06 * Math.Max(0, Math.Min(1000, x));
            ImportHeightPlan plan = ImportHeightPlan.Make(Chain(Street("highway", "motorway"), -300f, 1300f, 25f, 0), Rules(ground));
            double most = new ImportHeightPlan.Rules().MostCut;
            for (float x = 0f; x <= 1000f; x += 25f)
            {
                double h = Height(plan, x, 0f);
                Assert.That(h, Is.LessThanOrEqualTo(0.06 * x + 1e-6), $"never over the ground at {x} m");
                Assert.That(h, Is.GreaterThanOrEqualTo(0.06 * x - most - 2.0), $"never deep in it at {x} m");
            }
        }

        // ------------------------------------------------ between a piece's ends (#1254, wave 3)

        /// <summary>The bed of the piece from (<paramref name="x"/>, 0) on, which every ground road's piece has.</summary>
        static ImportHeightPlan.Bed BedFrom(ImportHeightPlan plan, float x)
        {
            foreach (ImportHeightPlan.Bed bed in plan.Beds)
            {
                if (Math.Abs(bed.Piece.A.X - x) < 0.01f && Math.Abs(bed.Piece.A.Y) < 0.01f) return bed;
            }

            Assert.Fail($"no bed for the piece from ({x}, 0)");
            return null;
        }

        /// <summary>That a bed runs from its piece's start to its end, a point at most the plan's spacing apart, no steeper between two than the planned grade.</summary>
        static void AssertBedWithinGrade(ImportHeightPlan.Bed bed, double grade)
        {
            double spacing = new ImportHeightPlan.Rules().Spacing;
            Assert.That(bed.X[0], Is.EqualTo(bed.Piece.A.X).Within(1e-3));
            Assert.That(bed.X[bed.Count - 1], Is.EqualTo(bed.Piece.D.X).Within(1e-3));
            for (int k = 1; k < bed.Count; k++)
            {
                double run = Math.Sqrt((bed.X[k] - bed.X[k - 1]) * (bed.X[k] - bed.X[k - 1]) + (bed.Z[k] - bed.Z[k - 1]) * (bed.Z[k] - bed.Z[k - 1]));
                Assert.That(run, Is.LessThanOrEqualTo(spacing + 1e-6));
                Assert.That(Math.Abs(bed.Height[k] - bed.Height[k - 1]), Is.LessThanOrEqualTo(grade * run + 1e-6),
                    $"from {bed.X[k - 1]:0.0} m to {bed.X[k]:0.0} m within its grade ({bed.Height[k - 1]:0.00} m to {bed.Height[k]:0.00} m)");
            }
        }

        [Test]
        public void ALongPiecePastABuildingKeepsToItsGroundBetweenItsEnds()
        {
            // One piece 600 m long on flat ground at 10 m; a building 15 m tall and 40 m long half way along it in the surface
            // model. Both its ends are on the ground: before, only they took the plan, and between them the piece followed the
            // surface model, smoothed, over the roof.
            Func<double, double, double> ground = (x, z) => x >= 280 && x <= 320 ? 25.0 : 10.0;
            var pieces = new List<OsmStreetPiece> { Piece(0, Street("highway", "motorway"), new Vector2(0f, 0f), new Vector2(600f, 0f)) };
            ImportHeightPlan.Rules rules = Rules(ground);
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, rules);

            Assert.That(plan.Pads, Is.Empty, "its ends are on the ground: no pad");
            ImportHeightPlan.Bed bed = BedFrom(plan, 0f);
            for (int k = 0; k < bed.Count; k++) Assert.That(bed.Height[k], Is.EqualTo(10.0).Within(0.01), $"on the ground at {bed.X[k]:0} m, not on the roof");
            AssertBedWithinGrade(bed, PlannedRoadGrade);

            List<(int From, int To)> runs = ImportHeightPlan.GradedRuns(bed, rules);
            Assert.That(runs, Has.Count.EqualTo(1), "the ground is graded where the roof is, and only there");
            Assert.That(bed.X[runs[0].From], Is.InRange(270.0, 280.0));
            Assert.That(bed.X[runs[0].To], Is.InRange(320.0, 330.0));
        }

        [Test]
        public void AnApproachToALiftedBridgeClimbsAlongItsPiecesWithinItsGrade()
        {
            // Alverca, A1 (#1254): a motorway on flat ground at 35 m runs onto a bridge of OSM layer 2. The bridge's end stands two
            // levels up; the pieces before it on the ground ended on the ground, and the one that met the bridge climbed 20 m in
            // 19 m (108 %), built over its limit as a ramp. Now the plan's climb is the pieces' own: an embankment at the grade.
            Func<double, double, double> ground = (x, z) => 35.0;
            OsmStreetProfile road = Street("highway", "motorway");
            var pieces = new List<OsmStreetPiece>();
            pieces.AddRange(Chain(road, 0f, 1000f, 100f, 0));
            pieces.Add(Piece(100, Street("highway", "motorway", "bridge", "yes", "layer", "2"), new Vector2(1000f, 0f), new Vector2(1100f, 0f), lifted: true, level: 2));
            ImportHeightPlan.Rules rules = Rules(ground);
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, rules);

            double top = Height(plan, 1000f, 0f);
            Assert.That(top - 35.0, Is.GreaterThanOrEqualTo(2 * Lift - 1e-6), "the bridge's end is two levels up");
            for (float x = 0f; x < 1000f; x += 100f)
            {
                ImportHeightPlan.Bed bed = BedFrom(plan, x);
                AssertBedWithinGrade(bed, PlannedRoadGrade);
                Assert.That(bed.Height[0], Is.EqualTo(Height(plan, x, 0f)).Within(1e-9), "a bed starts at its piece's planned end");
                Assert.That(bed.Height[bed.Count - 1], Is.EqualTo(Height(plan, x + 100f, 0f)).Within(1e-9), "and ends at the other");
            }

            ImportHeightPlan.Bed last = BedFrom(plan, 900f);
            Assert.That(ImportHeightPlan.GradedRuns(last, rules), Has.Count.EqualTo(1), "the last piece before the bridge is on an embankment all along");
            Assert.That(plan.Pads, Has.Some.Matches<ImportHeightPlan.Pad>(p => Math.Abs(p.X - 1000) < 0.01 && p.Abutment && p.DirX < -0.99),
                "the pad at the bridge's end reaches back along the road only, not under the deck");
            Assert.That(plan.Pads, Has.None.Matches<ImportHeightPlan.Pad>(p => p.Abutment && Math.Abs(p.X - 1000) > 0.01));
        }

        [Test]
        public void ADeadEndOnASlopeIsNotSetIntoIt()
        {
            // A motorway ending at the map's edge on ground rising 3 in 100 (under its grade): its ground was read on one side of
            // the end only, and the filter set the end 2.25 m into the slope, against about half a metre along the rest of it
            // (the low share of the ground around a point on a slope is under it). Its dead ends now stand as the rest does.
            Func<double, double, double> ground = (x, z) => 20.0 + 0.03 * x;
            ImportHeightPlan plan = ImportHeightPlan.Make(Chain(Street("highway", "motorway"), 0f, 1000f, 25f, 0), Rules(ground));
            double middle = Height(plan, 500f, 0f) - ground(500, 0);
            Assert.That(middle, Is.InRange(-0.7, 0.0), "along the stretch, at most a little under its ground");
            for (float x = 0f; x <= 1000f; x += 25f)
            {
                double off = Height(plan, x, 0f) - ground(x, 0);
                Assert.That(off, Is.InRange(middle - 0.1, 0.0), $"at {x} m as along the rest of it, not set into the slope");
            }
        }

        [Test]
        public void ADeadEndPastARoofKeepsToTheGround()
        {
            // The ground's trend at a dead end is read past a building by it: a roof 12 m up over the last 30 m before the end
            // does not tilt it, and the end is not lifted onto the roof.
            Func<double, double, double> ground = (x, z) => x >= 470 && x < 500 ? 22.0 : 10.0;
            ImportHeightPlan plan = ImportHeightPlan.Make(Chain(Street("highway", "trunk"), 0f, 500f, 25f, 0), Rules(ground));
            for (float x = 0f; x <= 500f; x += 25f) Assert.That(Height(plan, x, 0f), Is.EqualTo(10.0).Within(0.05), $"on the ground at {x} m");
        }

        [Test]
        public void GradedRunsAreWhereTheBedStandsOffTheGroundWithinThePadLimit()
        {
            var rules = new ImportHeightPlan.Rules { Ground = (x, z) => 0.0 };
            double[] heights = { 0, 0, 1, 2, 0, 0, 0, 30, 0, 0, 0.5 };
            var bed = new ImportHeightPlan.Bed { X = new double[heights.Length], Z = new double[heights.Length], Height = heights };
            for (int k = 0; k < heights.Length; k++) bed.X[k] = k * 8.0;
            List<(int From, int To)> runs = ImportHeightPlan.GradedRuns(bed, rules);
            Assert.That(runs, Is.EqualTo(new List<(int, int)> { (1, 4), (9, 10) }),
                "a point either side of what stands off; a point 30 m off (past the pad limit) is left, and the points beside it are on the ground");
        }

        /// <summary>A motorway over a ridge to a bridge lifted over a road: three pieces on the ground, then the bridge.</summary>
        static List<OsmStreetPiece> ApproachToABridge()
        {
            OsmStreetProfile motorway = Street("highway", "motorway", "oneway", "yes", "lanes", "2");
            OsmStreetProfile bridge = Street("highway", "motorway", "oneway", "yes", "lanes", "2", "bridge", "yes", "layer", "1");
            return new List<OsmStreetPiece>
            {
                Piece(0, motorway, new Vector2(0f, 0f), new Vector2(200f, 0f)),
                Piece(1, motorway, new Vector2(200f, 0f), new Vector2(390f, 0f)),
                Piece(2, motorway, new Vector2(390f, 0f), new Vector2(410f, 0f)),
                Piece(3, bridge, new Vector2(410f, 0f), new Vector2(480f, 0f)),
            };
        }

        [Test]
        public void ARoadBuiltBatchesBeforeItsBridgeIsPlannedToMeetIt()
        {
            // #1207: the ground ends 8 m under the bridge's start, and each piece comes in a batch of its own.
            Func<double, double, double> ground = AlongX((0, 10), (300, 10), (405, 12), (410, 20), (480, 20));
            List<OsmStreetPiece> pieces = ApproachToABridge();
            Assert.That(ImportHeightPlan.PlanWhole(pieces, Rules(ground)), Is.EqualTo(4));
            float top = pieces[3].Heights[0];
            Assert.That(pieces[2].Heights[pieces[2].Heights.Length - 1], Is.EqualTo(top), "the road's end is the bridge's");

            foreach (int[] order in new[] { new[] { 0, 1, 2, 3 }, new[] { 3, 2, 1, 0 }, new[] { 1, 3, 0, 2 } })
            {
                var built = new Dictionary<float, double>();
                foreach (int i in order)
                {
                    OsmStreetPiece p = pieces[i];
                    ImportHeightPlan plan = ImportHeightPlan.Make(new[] { p }, Rules(ground, (x, z) => built.TryGetValue((float)x, out double h) ? h : (double?)null));
                    foreach ((float x, float h) in new[] { (p.A.X, p.Heights[0]), (p.D.X, p.Heights[p.Heights.Length - 1]) })
                    {
                        Assert.That(Height(plan, x, 0f), Is.EqualTo(h).Within(1e-3), $"piece {i} at {x} m, in the order {string.Join(" ", order)}");
                        built[x] = Height(plan, x, 0f);
                    }
                }
            }
        }

        [Test]
        public void TheGroundIsCutWhereABridgeBuiltFirstStartsUnderIt()
        {
            List<OsmStreetPiece> pieces = ApproachToABridge();
            pieces[3].Heights = new[] { 15f, 15f };
            ImportHeightPlan plan = ImportHeightPlan.Make(new[] { pieces[3] }, Rules((x, z) => 20.0));
            Assert.That(plan.Pads, Has.Count.EqualTo(2));
            Assert.That(plan.Pads[0].Height, Is.EqualTo(15.0).Within(1e-6));
            Assert.That(plan.Pads[0].Abutment, Is.True);
            Assert.That(plan.Pads[0].DirX, Is.LessThan(-0.99), "the cut is on the approach's side, not under the deck");
        }

        [Test]
        public void ACarriagewayAndItsSlipRoadBesideItStandAtOneHeight()
        {
            // Two roads 8 m apart along a slope across them: planned apart they would stand 4 m apart on one strip of ground.
            OsmStreetProfile motorway = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetProfile slip = Street("highway", "motorway_link", "oneway", "yes", "lanes", "1");
            var pieces = new List<OsmStreetPiece>
            {
                Piece(0, motorway, new Vector2(0f, 0f), new Vector2(200f, 0f)),
                Piece(1, slip, new Vector2(0f, 8f), new Vector2(200f, 8f)),
            };
            ImportHeightPlan.PlanWhole(pieces, Rules((x, z) => 20.0 + z * 0.5));
            Assert.That(pieces[1].Heights[5] - pieces[0].Heights[5], Is.EqualTo(0f).Within(0.35f));
        }

        [Test]
        public void ARoadUpACliffClimbsItInACuttingNotAtOnce()
        {
            // 15 m of ground in 20 m: the road is never planned steeper than twice its grade (#1207).
            var pieces = new List<OsmStreetPiece> { Piece(0, Street("highway", "motorway", "oneway", "yes", "lanes", "2"), new Vector2(0f, 0f), new Vector2(600f, 0f)) };
            ImportHeightPlan plan = ImportHeightPlan.Make(pieces, Rules(AlongX((0, 10), (290, 10), (310, 25), (600, 25))));
            ImportHeightPlan.Bed bed = plan.Beds[0];
            for (int k = 1; k < bed.Count; k++)
            {
                Assert.That(Math.Abs(bed.Height[k] - bed.Height[k - 1]) / (bed.X[k] - bed.X[k - 1]), Is.LessThanOrEqualTo(RoadGrade * 2 + 1e-6), $"at {bed.X[k]:0} m");
            }
        }
    }
}
