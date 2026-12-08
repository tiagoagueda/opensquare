using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The invented map layouts' shapes (issue #892), Unity-free: each puts land and water where it says.</summary>
    public class MapLayoutsTests
    {
        static readonly uint[] Seeds = { 1, 2, 3, 7, 42, 99, 2026, 31337, 123456789, 4000000000 };

        static ProceduralSettings Make(MapLayout layout, uint seed, float level = 0.25f, MapSides sides = MapSides.None)
        {
            ProceduralSettings s = ProceduralSettings.Default(seed);
            s.Layout = layout;
            s.Sides = sides;
            s.SeaShare = level;
            return s;
        }

        static bool Wet(in ProceduralSettings s, float w, float l, float x, float z) => MapLayouts.Shore(s, w, l, x, z) < 0f;

        // Points along a side's edge, 8 m in (where the road to the outside ends), from one end to the other at fractions [from, to].
        static IEnumerable<(float x, float z)> Edge(MapSides side, float w, float l, float from = 0f, float to = 1f, int n = 60)
        {
            for (int i = 0; i <= n; i++)
            {
                float t = from + (to - from) * i / n;
                float x = -0.5f * w + t * w, z = -0.5f * l + t * l;
                switch (side)
                {
                    case MapSides.North: yield return (x, 0.5f * l - 8f); break;
                    case MapSides.South: yield return (x, -0.5f * l + 8f); break;
                    case MapSides.East: yield return (0.5f * w - 8f, z); break;
                    default: yield return (-0.5f * w + 8f, z); break;
                }
            }
        }

        static int WetCount(in ProceduralSettings s, MapSides side, float w, float l, float from = 0f, float to = 1f)
        {
            int n = 0;
            foreach ((float x, float z) in Edge(side, w, l, from, to)) if (Wet(s, w, l, x, z)) n++;
            return n;
        }

        static void AllWet(in ProceduralSettings s, MapSides side, float w, float l, string why, float from = 0f, float to = 1f)
        {
            foreach ((float x, float z) in Edge(side, w, l, from, to))
                Assert.That(Wet(s, w, l, x, z), Is.True, $"{why}: ({x}, {z}) seed {s.Seed}");
        }

        static void AllDry(in ProceduralSettings s, MapSides side, float w, float l, string why, float from = 0f, float to = 1f)
        {
            foreach ((float x, float z) in Edge(side, w, l, from, to))
                Assert.That(Wet(s, w, l, x, z), Is.False, $"{why}: ({x}, {z}) seed {s.Seed}");
        }

        static readonly MapSides[] Sides = { MapSides.North, MapSides.East, MapSides.South, MapSides.West };

        static MapSides Opposite(MapSides side) => side switch
        {
            MapSides.North => MapSides.South,
            MapSides.South => MapSides.North,
            MapSides.East => MapSides.West,
            _ => MapSides.East,
        };

        static float WetShare(in ProceduralSettings s, float w, float l, int n = 96)
        {
            int wet = 0;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                if (Wet(s, w, l, (i + 0.5f) / n * w - 0.5f * w, (j + 0.5f) / n * l - 0.5f * l)) wet++;
            return wet / (float)(n * n);
        }

        [Test]
        public void ACoastOnTheSouthHasTheSouthEdgeUnderWaterAndTheNorthDry()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 0.6f, 1f })
            {
                ProceduralSettings s = Make(MapLayout.Coast, seed, level, MapSides.South);
                AllWet(s, MapSides.South, 8000f, 6000f, "the south edge is sea");
                AllDry(s, MapSides.North, 8000f, 6000f, "the north edge is land");
            }

            // No side chosen is a coast on the south.
            ProceduralSettings none = Make(MapLayout.Coast, 5);
            AllWet(none, MapSides.South, 4000f, 4000f, "the south by default");
        }

        [Test]
        public void ACoastFollowsEveryChosenSide()
        {
            MapSides[] choices =
            {
                MapSides.North, MapSides.East, MapSides.West, MapSides.North | MapSides.South,
                MapSides.South | MapSides.East, MapSides.North | MapSides.East | MapSides.West,
            };
            foreach (uint seed in Seeds)
            foreach (MapSides chosen in choices)
            foreach (float level in new[] { 0f, 0.5f, 1f })
            {
                ProceduralSettings s = Make(MapLayout.Coast, seed, level, chosen);
                foreach (MapSides side in Sides)
                {
                    if ((chosen & side) != 0) AllWet(s, side, 6000f, 9000f, chosen + ": " + side + " is sea");
                    else if ((chosen & Opposite(side)) != 0 && (chosen & ~(side | Opposite(side))) == 0) AllDry(s, side, 6000f, 9000f, chosen + ": " + side + " is land", 0.3f, 0.7f);
                }

                if (level <= 0.5f) Assert.That(Wet(s, 6000f, 9000f, 0f, 0f), Is.False, chosen + ": land in the middle, seed " + seed);
            }

            // The sea on every side is the island, with its headland for the road out.
            ProceduralSettings all = Make(MapLayout.Coast, 3, 0.25f, MapSides.All), island = Make(MapLayout.Island, 3);
            Assert.That(MapLayouts.Shore(all, 8000f, 8000f, 100f, 2500f), Is.EqualTo(MapLayouts.Shore(island, 8000f, 8000f, 100f, 2500f)));
        }

        [Test]
        public void AnIslandHasOpenWaterOnEveryEdgeButAHeadlandAcrossAShortStrait()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                const float w = 8000f, l = 8000f;
                ProceduralSettings s = Make(MapLayout.Island, seed, level);
                MapSides main = MapLayouts.IslandMainland(seed);
                Assert.That(Wet(s, w, l, 0f, 0f), Is.False, "land in the middle");
                foreach (MapSides side in Sides)
                {
                    if (side == main)
                    {
                        AllWet(s, side, w, l, "the mainland's edge beside the headland", 0f, 0.35f);
                        AllWet(s, side, w, l, "the mainland's edge beside the headland", 0.65f, 1f);
                        AllDry(s, side, w, l, "the headland", 0.47f, 0.53f);
                    }
                    else
                    {
                        AllWet(s, side, w, l, "open water on " + side);
                    }
                }

                // From the middle towards the headland: one crossing, well inside a bridge's 500 m.
                (float dx, float dz) = main switch
                {
                    MapSides.North => (0f, 1f),
                    MapSides.South => (0f, -1f),
                    MapSides.East => (1f, 0f),
                    _ => (-1f, 0f),
                };
                float wetRun = 0f;
                for (float t = 0f; t < 3990f; t += 2f)
                    if (Wet(s, w, l, dx * t, dz * t)) wetRun += 2f;
                Assert.That(wetRun, Is.InRange(MapLayouts.IslandStrait * 0.5f - 2f, 400f), "the strait, seed " + seed);
            }
        }

        [Test]
        public void APeninsulaIsLandFromOneSideIntoTheSea()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                ProceduralSettings s = Make(MapLayout.Peninsula, seed, level);
                MapSides root = MapLayouts.PeninsulaRoot(seed);
                AllDry(s, root, 8000f, 8000f, "the mainland", 0.4f, 0.6f);
                AllWet(s, Opposite(root), 8000f, 8000f, "the sea beyond the tip");
                foreach (MapSides side in Sides)
                {
                    if (side == root || side == Opposite(root)) continue;
                    // The far half of each flank is sea.
                    bool fromStart = root == MapSides.South || root == MapSides.West;
                    AllWet(s, side, 8000f, 8000f, "the sea along " + side, fromStart ? 0.5f : 0f, fromStart ? 1f : 0.5f);
                }

                Assert.That(Wet(s, 8000f, 8000f, 0f, 0f), Is.False, "the peninsula runs through the middle");
            }
        }

        [Test]
        public void ABayOpensToTheSeaOnOneSideWithLandOnTheOthers()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                ProceduralSettings s = Make(MapLayout.Bay, seed, level);
                MapSides mouth = MapLayouts.BayMouth(seed);
                AllWet(s, mouth, 8000f, 8000f, "the mouth");
                AllDry(s, Opposite(mouth), 8000f, 8000f, "the head of the bay is land");
                foreach (MapSides side in Sides)
                {
                    if (side == mouth || side == Opposite(mouth)) continue;
                    bool fromStart = mouth == MapSides.South || mouth == MapSides.West;
                    AllDry(s, side, 8000f, 8000f, "the land along " + side, fromStart ? 0.25f : 0f, fromStart ? 1f : 0.75f);
                }

                // The bay reaches well into the map.
                (float x, float z) inner = mouth switch
                {
                    MapSides.North => (0f, 4000f - 0.35f * 8000f),
                    MapSides.South => (0f, -4000f + 0.35f * 8000f),
                    MapSides.East => (4000f - 0.35f * 8000f, 0f),
                    _ => (-4000f + 0.35f * 8000f, 0f),
                };
                Assert.That(Wet(s, 8000f, 8000f, inner.x, inner.z), Is.True, "the bay, seed " + seed);
            }
        }

        [Test]
        public void ALakeIsWaterInTheMiddleWithLandOnEveryEdge()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                ProceduralSettings s = Make(MapLayout.Lake, seed, level);
                Assert.That(Wet(s, 8000f, 5000f, 0f, 0f), Is.True, "the lake");
                foreach (MapSides side in Sides) AllDry(s, side, 8000f, 5000f, "land on " + side);
            }
        }

        [Test]
        public void ARiverCrossesTheMapFromSideToSide()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                const float w = 8000f, l = 6000f;
                ProceduralSettings s = Make(MapLayout.River, seed, level);
                bool northSouth = MapLayouts.Axis(seed) == MapSides.North;
                // Every line across the river meets water; the banks along the map's edges are dry.
                for (int k = 0; k <= 40; k++)
                {
                    float along = (northSouth ? l : w) * (k / 40f - 0.5f) * 0.998f;
                    bool found = false;
                    for (float c = -0.5f * (northSouth ? w : l); c <= 0.5f * (northSouth ? w : l) && !found; c += 10f)
                        found = northSouth ? Wet(s, w, l, c, along) : Wet(s, w, l, along, c);
                    Assert.That(found, Is.True, $"the river at {along}, seed {seed}");
                }

                AllDry(s, northSouth ? MapSides.East : MapSides.North, w, l, "the bank");
                AllDry(s, northSouth ? MapSides.West : MapSides.South, w, l, "the other bank");
                Assert.That(MapLayouts.RiverWidth(level, w, l, seed), Is.InRange(40f, 2000f));
            }
        }

        [Test]
        public void LandOnEverySideKeepsEveryEdgeDry()
        {
            foreach (uint seed in Seeds)
            foreach (MapLayout layout in new[] { MapLayout.Inland, MapLayout.Mountains, MapLayout.Valley })
            foreach (float level in new[] { 0f, 0.25f, 0.6f, 1f })
            {
                ProceduralSettings s = Make(layout, seed, level);
                foreach (MapSides side in Sides)
                {
                    if (layout == MapLayout.Valley && level > 0f)
                    {
                        // The valley's river leaves by two edges; the ridges' edges are dry.
                        MapSides ridgeSide = MapLayouts.Axis(seed) == MapSides.North ? MapSides.East : MapSides.North;
                        if (side != ridgeSide && side != Opposite(ridgeSide)) continue;
                    }

                    AllDry(s, side, 8000f, 8000f, layout + " " + side);
                }
            }

            // No water at all at the lowest level.
            Assert.That(WetShare(Make(MapLayout.Inland, 9, 0f), 8000f, 8000f), Is.EqualTo(0f));
            Assert.That(WetShare(Make(MapLayout.Inland, 9, 1f), 8000f, 8000f), Is.GreaterThan(0.05f), "lakes when the water is high");
        }

        [Test]
        public void MountainsRiseOnTheChosenSidesAndAValleyBetweenRidges()
        {
            foreach (uint seed in Seeds)
            {
                ProceduralSettings s = Make(MapLayout.Mountains, seed, 0.25f, MapSides.North | MapSides.West);
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, 3990f), Is.GreaterThan(0.8f), "north");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, -3990f, 0f), Is.GreaterThan(0.8f), "west");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, -3990f), Is.EqualTo(0f), "south");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 3990f, 0f), Is.EqualTo(0f), "east");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, 0f), Is.EqualTo(0f), "the middle");

                ProceduralSettings north = Make(MapLayout.Mountains, seed);
                Assert.That(MapLayouts.Ridge(north, 8000f, 8000f, 0f, 3990f), Is.GreaterThan(0.8f), "north by default");

                ProceduralSettings valley = Make(MapLayout.Valley, seed);
                bool northSouth = MapLayouts.Axis(seed) == MapSides.North;
                float edgeX = northSouth ? 3990f : 0f, edgeZ = northSouth ? 0f : 3990f;
                Assert.That(MapLayouts.Ridge(valley, 8000f, 8000f, edgeX, edgeZ), Is.GreaterThan(0.3f));
                Assert.That(MapLayouts.Ridge(valley, 8000f, 8000f, -edgeX, -edgeZ), Is.GreaterThan(0.3f));

                foreach (MapLayout other in new[] { MapLayout.Coast, MapLayout.Island, MapLayout.Lake, MapLayout.Inland })
                    Assert.That(MapLayouts.Ridge(Make(other, seed), 8000f, 8000f, 0f, 3990f), Is.EqualTo(0f), other.ToString());
            }
        }

        [Test]
        public void TheWaterLevelRaisesTheWater()
        {
            foreach (MapLayout layout in new[] { MapLayout.Coast, MapLayout.Island, MapLayout.Peninsula, MapLayout.Bay, MapLayout.Lake, MapLayout.River, MapLayout.Inland })
            {
                float low = WetShare(Make(layout, 11, 0.05f), 8000f, 8000f);
                float high = WetShare(Make(layout, 11, 0.95f), 8000f, 8000f);
                Assert.That(high, Is.GreaterThan(low + 0.015f), layout.ToString());
            }
        }

        [Test]
        public void TheSameSeedAndSettingsGiveTheSameShapeAndTheSeedVariesIt()
        {
            foreach (MapLayout layout in (MapLayout[])Enum.GetValues(typeof(MapLayout)))
            {
                if (layout == MapLayout.Any) continue;
                ProceduralSettings a = Make(layout, 77, 0.4f, MapSides.East), b = Make(layout, 77, 0.4f, MapSides.East);
                ProceduralSettings other = Make(layout, 78, 0.4f, MapSides.East);
                bool differs = false;
                for (int i = 0; i < 400; i++)
                {
                    float x = (i % 20) * 400f - 3800f, z = (i / 20) * 400f - 3800f;
                    Assert.That(MapLayouts.Shore(a, 8000f, 8000f, x, z), Is.EqualTo(MapLayouts.Shore(b, 8000f, 8000f, x, z)));
                    Assert.That(MapLayouts.Ridge(a, 8000f, 8000f, x, z), Is.EqualTo(MapLayouts.Ridge(b, 8000f, 8000f, x, z)));
                    differs |= MapLayouts.Shore(a, 8000f, 8000f, x, z) != MapLayouts.Shore(other, 8000f, 8000f, x, z)
                        || MapLayouts.Ridge(a, 8000f, 8000f, x, z) != MapLayouts.Ridge(other, 8000f, 8000f, x, z);
                }

                Assert.That(differs, Is.True, layout + ": another seed, another map");
            }

            // Fixed values, so a change to the shapes (which would change everyone's saved maps) is noticed.
            Assert.That(MapLayouts.Shore(Make(MapLayout.Coast, 1, 0.25f, MapSides.South), 8000f, 8000f, 0f, 0f), Is.EqualTo(ShoreAtMiddleOfCoastSeed1).Within(0.01f));
        }

        // Recorded from the first version of the shapes (issue #892).
        const float ShoreAtMiddleOfCoastSeed1 = 2965.3691f;

        [Test]
        public void TheSeedChoosesTheDirectionOfEveryOneSidedLayout()
        {
            var mainland = new HashSet<MapSides>();
            var axes = new HashSet<MapSides>();
            for (uint seed = 1; seed < 64; seed++)
            {
                mainland.Add(MapLayouts.IslandMainland(seed));
                axes.Add(MapLayouts.Axis(seed));
            }

            Assert.That(mainland.Count, Is.EqualTo(4));
            Assert.That(axes.Count, Is.EqualTo(2));
        }

        // The ground as ProceduralHeightSource makes it from the shape, without the hills: for the road's search.
        static Func<double, double, double> Ground(ProceduralSettings s, float w, float l) => (x, z) =>
        {
            float shore = MapLayouts.Shore(s, w, l, (float)x, (float)z);
            if (shore < 0f) return -0.6 - Math.Min(1.0, -shore / 120.0) * 5.0;
            double t = Math.Min(1.0, shore / 150.0);
            return 0.4 + (12.0 - 0.4) * t * t * (3.0 - 2.0 * t);
        };

        [Test]
        public void EveryLayoutHasARoadToTheOutside()
        {
            foreach (MapLayout layout in (MapLayout[])Enum.GetValues(typeof(MapLayout)))
            {
                if (layout == MapLayout.Any) continue;
                foreach (uint seed in new uint[] { 1, 7, 42, 2026, 31337 })
                foreach ((float w, float l) in new[] { (8000f, 8000f), (4000f, 4000f), (12000f, 6000f) })
                foreach (float level in new[] { 0.25f, 1f })
                {
                    MapSides sides = layout == MapLayout.Coast ? MapSides.All : layout == MapLayout.Mountains ? MapSides.All : MapSides.None;
                    ProceduralSettings s = Make(layout, seed, level, sides);
                    Func<double, double, double> ground = Ground(s, w, l);
                    OutsideRoadPlan plan = OutsideRoadPlan.Find(w, l, ground);
                    string what = $"{layout} seed {seed} {w}x{l} level {level}";
                    Assert.That(plan, Is.Not.Null, what);
                    (double X, double Z) end = plan.Points[plan.Points.Count - 1];
                    Assert.That(ground(end.X, end.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), what + ": the road ends on dry land");
                }
            }
        }
    }
}
