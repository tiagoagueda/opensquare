using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>Streets that cross on two levels (issues #1205, #1206): what a piece carries, and the ground dug under a deck.</summary>
    [TestFixture]
    public class ImportPassTests
    {
        static readonly Vector2 Min = new Vector2(-1000, -1000), Max = new Vector2(1000, 1000);

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static OsmStreetProfile Plain => Street("highway", "primary");
        static OsmStreetProfile Bridge => Street("highway", "primary", "bridge", "yes", "layer", "1");

        static Dictionary<long, Vector2> Positions() => new Dictionary<long, Vector2>
        {
            [1] = new Vector2(-200, 0), [2] = new Vector2(-60, 0), [3] = new Vector2(60, 0), [4] = new Vector2(200, 0),
            [5] = new Vector2(0, -100), [6] = new Vector2(0, 100), [9] = new Vector2(60, 100),
        };

        static OsmStreetNetwork Import(params (long, OsmStreetProfile, long[])[] more)
        {
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10, Plain, new long[] { 1, 2 }), (11, Bridge, new long[] { 2, 3 }), (12, Plain, new long[] { 3, 4 }),
            };
            ways.AddRange(more);
            return OsmStreetNetwork.FromWays(ways, Positions(), Min, Max);
        }

        [Test]
        public void ABridgeAndTheRoadUnderItKnowEachOther()
        {
            OsmStreetNetwork n = Import((20, Plain, new long[] { 5, 6 }));
            OsmStreetPass above = n.Pieces.Single(p => p.WayId == 11).Passes.Single();
            Assert.That(above.Over, Is.True);
            Assert.That(above.At.Length(), Is.LessThan(0.01f));
            OsmStreetPass below = n.Pieces.Where(p => p.WayId == 20 && p.Passes != null).SelectMany(p => p.Passes).First();
            Assert.That(below.Over, Is.False);
            Assert.That(n.Pieces.Where(p => p.WayId == 10 || p.WayId == 12).All(p => p.Passes == null), Is.True, "the approaches pass nothing");
        }

        [Test]
        public void ARoadUnderATunnelsLevelAndOneOnTheSameLevelAreTold()
        {
            OsmStreetNetwork tunnel = OsmStreetNetwork.FromWays(new[]
            {
                (10L, Plain, new long[] { 1, 4 }), (20L, Street("highway", "primary", "tunnel", "yes", "layer", "-1"), new long[] { 5, 6 }),
            }, Positions(), Min, Max);
            Assert.That(tunnel.Pieces.Where(p => p.WayId == 20 && p.Passes != null).SelectMany(p => p.Passes).All(c => !c.Over), Is.True);
            Assert.That(tunnel.Pieces.Any(p => p.WayId == 10 && p.Passes != null && p.Passes[0].Over), Is.True);

            OsmStreetNetwork level = OsmStreetNetwork.FromWays(new[] { (10L, Plain, new long[] { 1, 4 }), (20L, Plain, new long[] { 5, 6 }) }, Positions(), Min, Max);
            Assert.That(level.Pieces.All(p => p.Passes == null), Is.True, "both on the ground: the heights decide, as before");
        }

        [Test]
        public void AJunctionAtABridgesEndIsNotPassed()
        {
            OsmStreetNetwork n = Import((21, Plain, new long[] { 3, 9 }));
            Assert.That(n.Pieces.All(p => p.Passes == null), Is.True);
        }

        [Test]
        public void OnlyTheOtherStreetAtTheCrossingIsFound()
        {
            var passes = new[] { new OsmStreetPass { At = Vector2.Zero, Along = Vector2.UnitX, Other = Vector2.UnitY } };
            Assert.That(ImportPasses.Find(passes, new Vector2(0.5f, 1f), -Vector2.UnitY, out _), Is.True, "either way along");
            Assert.That(ImportPasses.Find(passes, new Vector2(0.5f, 1f), Vector2.UnitX, out _), Is.False, "the street it carries on as");
            Assert.That(ImportPasses.Find(passes, new Vector2(0f, 6f), Vector2.UnitY, out _), Is.False, "farther along the other street");
            Assert.That(ImportPasses.Find(null, Vector2.Zero, Vector2.UnitY, out _), Is.False, "a road the player draws");
        }

        // ---------------------------------------------------------------- roads joined at the piece's end (#1238)

        /// <summary>A unit vector that many degrees from east.</summary>
        static Vector2 Heading(float degrees) =>
            new Vector2((float)System.Math.Cos(degrees * System.Math.PI / 180), (float)System.Math.Sin(degrees * System.Math.PI / 180));

        [Test]
        public void ARoadJoinedAtThePiecesEndIsNotTheStreetItPasses()
        {
            // A piece along +X to (0,0) passes a street 6 degrees off its own line, as a link over a tunnel link does.
            // Its own street goes on from (-17,0) turned 20 degrees: nearer the other street's way than the piece's.
            var passes = new[] { new OsmStreetPass { At = Vector2.Zero, Along = Vector2.UnitX, Other = Heading(6f) } };
            var end = new Vector2(-17f, 0f);
            Vector2 on = Heading(200f);
            Assert.That(ImportPasses.Find(passes, end, on, out _), Is.True, "by its direction alone it is the other street");
            Assert.That(ImportPasses.PassedAtNode(passes, null, end, on), Is.True, "nothing joined there: as before");

            var joins = new[] { new OsmStreetJoin { At = end, Direction = on } };
            Assert.That(ImportPasses.Joined(joins, end, on), Is.True);
            Assert.That(ImportPasses.Joined(joins, end, -on), Is.True, "either way along");
            Assert.That(ImportPasses.PassedAtNode(passes, joins, end, on), Is.False, "OSM joins it to the piece there");
            Assert.That(ImportPasses.PassedAtNode(passes, joins, end + new Vector2(0.4f, 0.3f), -on), Is.False, "a built node strays some decimetres");

            Assert.That(ImportPasses.PassedAtNode(passes, joins, end, Heading(60f)), Is.True, "a road there 40 degrees off the joined one is not it");
            Assert.That(ImportPasses.PassedAtNode(passes, joins, new Vector2(-14f, 0.3f), on), Is.True, "3 m along: not at the piece's end");
            var far = new[] { new OsmStreetJoin { At = new Vector2(40f, 0f), Direction = on } };
            Assert.That(ImportPasses.PassedAtNode(passes, far, end, on), Is.True, "joined at the piece's other end");
            Assert.That(ImportPasses.Joined(joins, end, Vector2.Zero), Is.False, "no direction");
        }

        [Test]
        public void APieceThatPassesAStreetKnowsTheRoadsJoinedAtItsEnds()
        {
            OsmStreetNetwork n = Import((20, Plain, new long[] { 5, 6 }));
            OsmStreetPiece bridge = n.Pieces.Single(p => p.WayId == 11);
            Assert.That(bridge.Joins, Is.Not.Null);
            Vector2 on = Vector2.Normalize(bridge.D - bridge.A);
            Assert.That(bridge.Joins.Any(j => Vector2.Distance(j.At, bridge.A) < 0.01f && Vector2.Dot(j.Direction, -on) > 0.99f), Is.True,
                "the approach before it, as it leaves the bridge's start");
            Assert.That(bridge.Joins.Any(j => Vector2.Distance(j.At, bridge.D) < 0.01f && Vector2.Dot(j.Direction, on) > 0.99f), Is.True,
                "the approach after it, as it leaves the bridge's end");
            Assert.That(bridge.Joins.All(j => System.Math.Abs(j.Direction.Y) < 0.01f), Is.True, "the road under it is joined to nothing");
            Assert.That(n.Pieces.Where(p => p.WayId == 10 || p.WayId == 12).All(p => p.Joins == null), Is.True, "only pieces that pass a street keep them");
            Assert.That(n.JoinsMarked, Is.GreaterThanOrEqualTo(2));

            // The road under it, where it is cut: each piece knows the next one of its own street.
            OsmStreetPiece[] under = n.Pieces.Where(p => p.WayId == 20 && p.Passes != null).ToArray();
            foreach (OsmStreetPiece piece in under)
            foreach (OsmStreetPiece next in n.Pieces.Where(p => p.WayId == 20 && !ReferenceEquals(p, piece)))
            {
                if (Vector2.Distance(next.A, piece.D) > OsmStreetNetwork.JoinSnap) continue;
                Assert.That(ImportPasses.Joined(piece.Joins, piece.D, next.D - next.A), Is.True, "the next piece of its own street");
            }
        }

        [Test]
        public void TheAuditTakesAJoinedArmForTheUpperStreetsOwn()
        {
            // A link over a tunnel 6 degrees off its line ends 17 m before the crossing, where two more links start:
            // one straight on, one turned 40 degrees (nearer the tunnel's way than the link's).
            var passes = new[] { new OsmStreetPass { At = Vector2.Zero, Along = Vector2.UnitX, Other = Heading(6f), Over = true } };
            var end = new Vector2(-17f, 0f);
            OsmStreetPiece Link(OsmStreetJoin[] joins) => new OsmStreetPiece
            {
                WayId = 7, Profile = Plain, A = end, B = end + new Vector2(10, 0), C = new Vector2(20, 0), D = new Vector2(30, 0), Passes = passes, Joins = joins,
            };
            float[] dx = { 1f, -1f, Heading(220f).X }, dz = { 0f, 0f, Heading(220f).Y };

            var before = new FalseJoins();
            before.Add(Link(null));
            Assert.That(before.At(end.X, end.Y, dx, dz, out long upper), Is.True, "by its direction alone the turned link is the tunnel's");
            Assert.That(upper, Is.EqualTo(7));

            var after = new FalseJoins();
            after.Add(Link(new[]
            {
                new OsmStreetJoin { At = end, Direction = -Vector2.UnitX }, new OsmStreetJoin { At = end, Direction = Heading(220f) },
            }));
            Assert.That(after.At(end.X, end.Y, dx, dz, out _), Is.False, "OSM joins both to the link there");

            // A road that does cross it there, joined to nothing, is still seen.
            float[] ex = { 1f, -1f, Heading(6f).X, -Heading(6f).X }, ez = { 0f, 0f, Heading(6f).Y, -Heading(6f).Y };
            Assert.That(after.At(-3f, 0f, ex, ez, out _), Is.True, "a node on the crossing with arms along both streets");
        }

        [Test]
        public void TheGroundIsDugFlatUnderADeckAndComesUpAtTheGrade()
        {
            float[] along = { 0f, 20f, 40f, 50f, 60f, 80f, 100f }, ground = { 5f, 5f, 5f, 5f, 5f, 5f, 5f };
            float[] dug = ImportPasses.Dug(along, ground, new[] { new ImportPasses.Deck(50f, 10f, 3f) }, 0.05f);
            Assert.That(dug[2], Is.EqualTo(3f).Within(1e-4f));
            Assert.That(dug[3], Is.EqualTo(3f).Within(1e-4f));
            Assert.That(dug[1], Is.EqualTo(4f).Within(1e-4f));
            Assert.That(dug[0], Is.EqualTo(5f).Within(1e-4f), "back on the ground");
            Assert.That(ImportPasses.Dug(along, ground, new[] { new ImportPasses.Deck(50f, 10f, 6f) }, 0.05f), Is.Null, "room enough");
        }

        // ---------------------------------------------------------------- a tunnel under a street in a hollow (#1238)

        /// <summary>A tunnel 100 m north from the origin, a level under the ground at both ends, with the streets it passes under.</summary>
        static OsmStreetPiece Tube(params OsmStreetPass[] passes) => new OsmStreetPiece
        {
            WayId = 1,
            Edge = 0,
            Profile = Street("highway", "trunk", "tunnel", "yes", "layer", "-1"),
            Tunnel = true,
            A = Vector2.Zero,
            D = new Vector2(0, 100),
            Points = new[] { Vector2.Zero, new Vector2(0, 100) },
            EdgeStart = Vector2.Zero,
            EdgeEnd = new Vector2(0, 100),
            EdgeStartLevel = -1,
            EdgeEndLevel = -1,
            EdgeLength = 100f,
            StartAlong = 0f,
            EndAlong = 100f,
            Passes = passes.Length == 0 ? null : passes,
        };

        /// <summary>Ground at 50 m with a hollow <paramref name="dip"/> deep from 40 to 60 m along the tunnel, its sides 10 m long.</summary>
        static System.Func<double, double, double> Hollow(double dip) =>
            (x, z) => 50 - dip * System.Math.Min(1, System.Math.Max(0, System.Math.Min(z - 30, 70 - z) / 10));

        static OsmStreetPass StreetOver(float z) => new OsmStreetPass { At = new Vector2(0, z), Along = Vector2.UnitY, Other = Vector2.UnitX, Over = false, OtherHalfWidth = 5f };

        [Test]
        public void ATunnelsEndsAreSunkForAStreetOverItInAHollow()
        {
            // A level is 8 m, a tunnel needs 7.5 m and 0.25 m to spare: under a hollow 4.85 m deep it lacks 4.6 m.
            const double depth = 8, least = 7.5;

            // A shallow hollow is covered whatever is over it, as before.
            OsmStreetPiece tube = Tube();
            ImportSinks.Set(new[] { tube }, Hollow(2), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.EqualTo(1.75f).Within(0.01f));
            Assert.That(tube.SinkEnd, Is.EqualTo(1.75f).Within(0.01f));

            // A deeper one with nothing over the tunnel is a real dip: the tunnel comes out in it (its sides alone are covered).
            tube = Tube();
            ImportSinks.Set(new[] { tube }, Hollow(4.85), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.EqualTo(2.66f).Within(0.01f));
            Assert.That(tube.SinkStart, Is.LessThanOrEqualTo((float)ImportSinks.MostDeeper));

            // With a street over the tunnel there the hollow is no opening: sunk until all of it is in the tunnel.
            tube = Tube(StreetOver(50));
            ImportSinks.Set(new[] { tube }, Hollow(4.85), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.EqualTo(4.6f).Within(0.01f));
            Assert.That(tube.SinkEnd, Is.EqualTo(4.6f).Within(0.01f));

            // Only under the street: one 30 m on is over no part of the hollow's floor.
            tube = Tube(StreetOver(85));
            ImportSinks.Set(new[] { tube }, Hollow(4.85), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.EqualTo(2.66f).Within(0.01f));

            // A street the piece passes over is no roof.
            OsmStreetPass under = StreetOver(50);
            under.Over = true;
            tube = Tube(under);
            ImportSinks.Set(new[] { tube }, Hollow(4.85), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.EqualTo(2.66f).Within(0.01f));

            // And a hollow deeper than a street's ground can lie under it is left open even so.
            tube = Tube(StreetOver(50));
            ImportSinks.Set(new[] { tube }, Hollow(8), _ => depth, _ => least);
            Assert.That(tube.SinkStart, Is.LessThanOrEqualTo((float)ImportSinks.MostDeeper));
        }

        // ---------------------------------------------------------------- over an open cutting (#1205)

        static OsmStreetPass Over(float sunk) => new OsmStreetPass { Along = Vector2.UnitX, Other = Vector2.UnitY, Over = true, OtherSunk = sunk, OtherHalfWidth = 5f };

        [Test]
        public void ASunkStreetComingUpIsInACuttingAndOneInItsTunnelIsNot()
        {
            Assert.That(ImportPasses.OverOpenCut(Over(-0.5f)), Is.True);
            Assert.That(ImportPasses.OverOpenCut(Over(-1f)), Is.False, "under its own roof");
            Assert.That(ImportPasses.OverOpenCut(Over(0f)), Is.False, "on the ground");
            OsmStreetPass under = Over(-0.5f);
            under.Over = false;
            Assert.That(ImportPasses.OverOpenCut(under), Is.False, "the street in the cutting needs no deck");
        }

        [Test]
        public void TheRoadOverACuttingHasADeckFromBankToBank()
        {
            // 100 m at a level 0, read every 2 m; the ground 6 m down for 40..60 and climbing to the level at 30 and 70.
            var line = new float[51];
            var ground = new float[51];
            for (int k = 0; k <= 50; k++) ground[k] = -6f * System.Math.Min(1f, System.Math.Max(0f, (20f - System.Math.Abs(k * 2f - 50f)) / 10f));
            List<(float From, float To)> decks = ImportPasses.Decked(ground, line, 2f, new[] { new ImportPasses.Cut(50f, 9f) }, 12f);
            Assert.That(decks, Has.Count.EqualTo(1));
            Assert.That(decks[0].From, Is.EqualTo(30f).Within(2.1f));
            Assert.That(decks[0].To, Is.EqualTo(70f).Within(2.1f));
        }

        [Test]
        public void AShortRestOfTheRoadBetweenCuttingsIsOnTheDeckToo()
        {
            var flat = new float[51];
            var two = new[] { new ImportPasses.Cut(70f, 8f), new ImportPasses.Cut(45f, 8f) };
            List<(float From, float To)> decks = ImportPasses.Decked(flat, flat, 2f, two, 12f);
            Assert.That(decks, Has.Count.EqualTo(1), "9 m of ground between two decks");
            Assert.That(ImportPasses.Decked(flat, flat, 2f, new[] { new ImportPasses.Cut(10f, 8f) }, 12f)[0].From, Is.Zero, "and none left before the first");
            Assert.That(ImportPasses.Decked(flat, flat, 2f, new[] { new ImportPasses.Cut(20f, 4f), new ImportPasses.Cut(70f, 4f) }, 12f), Has.Count.EqualTo(2));
        }
    }
}
