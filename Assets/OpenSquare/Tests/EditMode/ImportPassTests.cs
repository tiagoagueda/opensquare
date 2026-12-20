using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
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
