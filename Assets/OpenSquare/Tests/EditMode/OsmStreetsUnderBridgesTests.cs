using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The streets still to come under a bridge (issue #1246): bridges and lifted streets are built first,
    /// so each carries the streets of the import that pass under it later, for its piers to keep off.
    /// Free of Unity; the import itself is tested in OsmImportPierTests.
    /// </summary>
    public class OsmStreetsUnderBridgesTests
    {
        static readonly Vector2 Min = new Vector2(-1000, -1000), Max = new Vector2(1000, 1000);

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static Dictionary<long, Vector2> Positions() => new Dictionary<long, Vector2>
        {
            [1] = new Vector2(-200, 0), [2] = new Vector2(-60, 0), [3] = new Vector2(60, 0), [4] = new Vector2(200, 0),
            [5] = new Vector2(0, -100), [6] = new Vector2(0, 100),
            [7] = new Vector2(30, -100), [8] = new Vector2(30, 100),
        };

        static (long, OsmStreetProfile, long[]) Approach(long id, long a, long b) => (id, Street("highway", "primary"), new[] { a, b });

        static (long, OsmStreetProfile, long[]) Flyover() => (11, Street("highway", "primary", "bridge", "yes", "layer", "1"), new long[] { 2, 3 });

        [Test]
        public void AFlyoverKnowsTheGroundRoadUnderItInEitherOsmOrder()
        {
            var ground = (20L, Street("highway", "residential"), new long[] { 5, 6 });
            foreach (bool bridgeFirst in new[] { true, false })
            {
                var ways = new List<(long, OsmStreetProfile, long[])> { Approach(10, 1, 2), Flyover(), Approach(12, 3, 4) };
                if (bridgeFirst) ways.Add(ground);
                else ways.Insert(0, ground);
                OsmStreetNetwork n = OsmStreetNetwork.FromWays(ways, Positions(), Min, Max);

                OsmStreetPiece bridge = n.Pieces.Single(p => p.WayId == 11);
                Assert.That(bridge.Lifted, Is.True, "built first");
                Assert.That(n.Pieces.IndexOf(bridge), Is.LessThan(n.Pieces.FindIndex(p => p.WayId == 20)));
                Assert.That(bridge.Under, Is.Not.Null, bridgeFirst ? "bridge first in OSM" : "ground road first in OSM");
                Assert.That(bridge.Under.Length, Is.EqualTo(1));
                OsmStreetUnder under = bridge.Under[0];
                Vector2 middle = (under.A + under.D) * 0.5f;
                Assert.That(Vector2.Distance(middle, Vector2.Zero), Is.LessThan(0.01f), "through the crossing");
                Assert.That(Vector2.Distance(under.A, under.D), Is.EqualTo(2f * OsmStreetNetwork.UnderReach).Within(0.01f));
                Assert.That(Vector2.Normalize(under.D - under.A).X, Is.EqualTo(0f).Within(1e-4f), "along the ground road");
                Assert.That(under.HalfWidth, Is.EqualTo(n.Pieces.First(p => p.WayId == 20).Profile.TotalWidth * 0.5f).Within(1e-4f));
                Assert.That(n.StreetsUnderBridges, Is.EqualTo(1));
                Assert.That(n.Pieces.Where(p => p.WayId != 11).All(p => p.Under == null), Is.True, "only a piece on piers carries any");
            }
        }

        [Test]
        public void ABridgeOverTwoRoadsKnowsBoth()
        {
            OsmStreetNetwork n = OsmStreetNetwork.FromWays(new[]
            {
                Approach(10, 1, 2), Flyover(), Approach(12, 3, 4),
                (20L, Street("highway", "residential"), new long[] { 5, 6 }),
                (21L, Street("highway", "secondary"), new long[] { 7, 8 }),
            }, Positions(), Min, Max);

            OsmStreetPiece bridge = n.Pieces.Single(p => p.WayId == 11);
            Assert.That(bridge.Under, Is.Not.Null);
            List<float> xs = bridge.Under.Select(u => (u.A.X + u.D.X) * 0.5f).OrderBy(x => x).ToList();
            Assert.That(xs.Count, Is.EqualTo(2));
            Assert.That(xs[0], Is.EqualTo(0f).Within(0.01f));
            Assert.That(xs[1], Is.EqualTo(30f).Within(0.01f));
        }

        [Test]
        public void WhatPassesOverItOrMeetsItAtItsEndIsNotUnderIt()
        {
            var positions = Positions();
            positions[9] = new Vector2(60, 100);
            OsmStreetNetwork n = OsmStreetNetwork.FromWays(new[]
            {
                Approach(10, 1, 2), Flyover(), Approach(12, 3, 4),
                (20L, Street("highway", "primary", "bridge", "yes", "layer", "2"), new long[] { 5, 6 }),   // over it
                (21L, Street("highway", "residential"), new long[] { 3, 9 }),   // a junction at its end
            }, positions, Min, Max);

            Assert.That(n.Pieces.Single(p => p.WayId == 11).Under, Is.Null);
            // The higher bridge keeps its piers off the lower one when it is built first; built after, it finds it standing.
            OsmStreetPiece over = n.Pieces.Single(p => p.WayId == 20);
            bool overFirst = n.Pieces.IndexOf(over) < n.Pieces.FindIndex(p => p.WayId == 11);
            Assert.That(over.Under?.Length ?? 0, Is.EqualTo(overFirst ? 1 : 0));
        }

        [Test]
        public void ARoadStillToComeKeepsThePiersOffItAndAsksNoClearance()
        {
            // As the road editor adds it (RoadNetworkEditor.AddRoadsToCome): no pier on it, and no height asked of the deck,
            // which the import planned. A deck too low for a road already there would be an issue; this one is not.
            var stations = new List<BridgeStation>();
            for (int k = 0; k <= 60; k++) stations.Add(new BridgeStation(k * 4f, 5f, 0f));
            BridgeRules rules = BridgeRules.Default();
            foreach (float at in new[] { 40f, 77f, 120f, 163f })
            {
                var road = new BridgeObstacle(ObstacleKind.Road, at - 4f, at + 4f, float.MinValue, noPiers: true);
                BridgeDesign design = BridgeDesigner.Design(stations, new[] { road }, 12f, BridgeStyle.Auto, rules);
                Assert.That(design.Valid, Is.True, $"road at {at} m");
                Assert.That(design.Structures, Is.Not.Empty, "a structure over it, as over a road already built");
                Assert.That(design.Structures.SelectMany(s => s.Piers).All(p => p <= at - 4f - rules.PierMargin + 1e-3f || p >= at + 4f + rules.PierMargin - 1e-3f),
                    Is.True, $"no pier on the road at {at} m");
            }
        }

        [Test]
        public void AStreetOnTheGroundCarriesNothing()
        {
            OsmStreetNetwork n = OsmStreetNetwork.FromWays(new[]
            {
                (10L, Street("highway", "primary"), new long[] { 1, 4 }),
                (20L, Street("highway", "residential"), new long[] { 5, 6 }),
            }, Positions(), Min, Max);
            Assert.That(n.Pieces.All(p => p.Under == null), Is.True);
            Assert.That(n.StreetsUnderBridges, Is.Zero);
        }
    }
}
