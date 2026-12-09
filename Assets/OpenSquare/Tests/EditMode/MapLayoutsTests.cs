using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The shapes of invented maps laid out by side (issue #892), Unity-free: each side kind puts land, water, rivers and mountains where it says.</summary>
    public class MapLayoutsTests
    {
        static readonly uint[] Seeds = { 1, 2, 3, 7, 42, 99, 2026, 31337, 123456789, 4000000000 };

        static readonly MapSides[] Sides = { MapSides.North, MapSides.East, MapSides.South, MapSides.West };

        static readonly SideKind[] Kinds = { SideKind.Land, SideKind.Sea, SideKind.River, SideKind.Mountains };

        static ProceduralSettings Make(uint seed, float level = 0.25f, SideKind north = SideKind.Land, SideKind east = SideKind.Land,
            SideKind south = SideKind.Land, SideKind west = SideKind.Land, MiddleKind middle = MiddleKind.Land)
        {
            ProceduralSettings s = ProceduralSettings.Default(seed);
            s.Layout = MapLayout.Sides;
            s.SeaShare = level;
            s.North = north;
            s.East = east;
            s.South = south;
            s.West = west;
            s.Middle = middle;
            return s;
        }

        static ProceduralSettings One(uint seed, MapSides side, SideKind kind, float level = 0.25f)
        {
            ProceduralSettings s = Make(seed, level);
            s.SetSide(side, kind);
            return s;
        }

        // Every combination of the four sides and the middle.
        static IEnumerable<ProceduralSettings> Combinations(uint seed, float level)
        {
            foreach (SideKind n in Kinds)
            foreach (SideKind e in Kinds)
            foreach (SideKind s in Kinds)
            foreach (SideKind w in Kinds)
            foreach (MiddleKind m in new[] { MiddleKind.Land, MiddleKind.Lake })
                yield return Make(seed, level, n, e, s, w, m);
        }

        static string Describe(in ProceduralSettings s) => $"N {s.North} E {s.East} S {s.South} W {s.West} middle {s.Middle} level {s.SeaShare} seed {s.Seed}";

        static bool Wet(in ProceduralSettings s, float w, float l, float x, float z) => MapLayouts.Shore(s, w, l, x, z) < 0f;

        static MapSides Opposite(MapSides side) => side switch
        {
            MapSides.North => MapSides.South,
            MapSides.South => MapSides.North,
            MapSides.East => MapSides.West,
            _ => MapSides.East,
        };

        // Points along a side's edge, 8 m in (where the road to the outside ends), at fractions [from, to] of its length.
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

        static void AllWet(in ProceduralSettings s, MapSides side, float w, float l, string why, float from = 0f, float to = 1f)
        {
            foreach ((float x, float z) in Edge(side, w, l, from, to))
                Assert.That(Wet(s, w, l, x, z), Is.True, $"{why}: ({x}, {z}) {Describe(s)}");
        }

        static void AllDry(in ProceduralSettings s, MapSides side, float w, float l, string why, float from = 0f, float to = 1f)
        {
            foreach ((float x, float z) in Edge(side, w, l, from, to))
                Assert.That(Wet(s, w, l, x, z), Is.False, $"{why}: ({x}, {z}) {Describe(s)}");
        }

        static float WetShare(in ProceduralSettings s, float w, float l, int n = 96)
        {
            int wet = 0;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                if (Wet(s, w, l, (i + 0.5f) / n * w - 0.5f * w, (j + 0.5f) / n * l - 0.5f * l)) wet++;
            return wet / (float)(n * n);
        }

        [Test]
        public void ASeaSideIsACoastAndTheOppositeSideStaysDry()
        {
            foreach (uint seed in Seeds)
            foreach (MapSides side in Sides)
            foreach (float level in new[] { 0f, 0.25f, 0.6f, 1f })
            {
                ProceduralSettings s = One(seed, side, SideKind.Sea, level);
                AllWet(s, side, 8000f, 6000f, side + " is sea");
                AllDry(s, Opposite(side), 8000f, 6000f, "across is land");
                if (level <= 0.5f) Assert.That(Wet(s, 8000f, 6000f, 0f, 0f), Is.False, "land in the middle, " + Describe(s));
            }
        }

        [Test]
        public void SeaOnEverySideIsAnIslandWithAHeadlandAcrossAShortStrait()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                const float w = 8000f, l = 8000f;
                ProceduralSettings s = Make(seed, level, SideKind.Sea, SideKind.Sea, SideKind.Sea, SideKind.Sea);
                MapSides main = MapLayouts.IslandMainlandOf(seed);
                Assert.That(Wet(s, w, l, 0f, 0f), Is.False, "land in the middle");
                foreach (MapSides side in Sides)
                {
                    if (side == main) continue;
                    AllWet(s, side, w, l, "open water");
                }

                AllWet(s, main, w, l, "the edge beside the headland", 0f, 0.35f);
                AllWet(s, main, w, l, "the edge beside the headland", 0.65f, 1f);
                AllDry(s, main, w, l, "the headland", 0.47f, 0.53f);

                // From the middle to the headland: one crossing, well inside a bridge's 500 m.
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
                Assert.That(wetRun, Is.InRange(MapLayouts.IslandStrait * 0.5f - 2f, 400f), $"the strait on the {main}, seed {seed}");
            }
        }

        [Test]
        public void TheSeedPicksWhichSideTheIslandsHeadlandIsOn()
        {
            var found = new HashSet<MapSides>();
            for (uint seed = 1; seed <= 60; seed++)
            {
                MapSides main = MapLayouts.IslandMainlandOf(seed);
                Assert.That(Sides, Has.Member(main));
                Assert.That(MapLayouts.IslandMainlandOf(seed), Is.EqualTo(main), "the same seed, the same side");
                found.Add(main);
            }

            Assert.That(found.Count, Is.EqualTo(4), "every side comes up for some seed, not only the south");
        }

        [Test]
        public void LandAndMountainSidesKeepEveryEdgeDry()
        {
            foreach (uint seed in Seeds)
            foreach (ProceduralSettings s in Combinations(seed, 0.6f))
            {
                if (MapLayouts.SidesOf(s, SideKind.Sea) != MapSides.None || MapLayouts.SidesOf(s, SideKind.River) != MapSides.None) continue;
                foreach (MapSides side in Sides) AllDry(s, side, 8000f, 8000f, side + " is land");
            }

            // No ponds at the lowest water level; some when it is high.
            Assert.That(WetShare(Make(9, 0f), 8000f, 8000f), Is.EqualTo(0f));
            Assert.That(WetShare(Make(9, 1f), 8000f, 8000f), Is.GreaterThan(0.05f));
        }

        [Test]
        public void MountainsRiseOnTheirSidesOnly()
        {
            foreach (uint seed in Seeds)
            {
                ProceduralSettings s = Make(seed, 0.25f, north: SideKind.Mountains, west: SideKind.Mountains);
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, 3990f), Is.GreaterThan(0.8f), "north");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, -3990f, 0f), Is.GreaterThan(0.8f), "west");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, -3990f), Is.EqualTo(0f), "south");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 3990f, 0f), Is.EqualTo(0f), "east");
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, 0f), Is.EqualTo(0f), "the middle");
                Assert.That(MapLayouts.HasRidges(s), Is.True);
                Assert.That(MapLayouts.HasRidges(One(seed, MapSides.North, SideKind.Sea)), Is.False);
                Assert.That(MapLayouts.Ridge(One(seed, MapSides.North, SideKind.Sea), 8000f, 8000f, 0f, 3990f), Is.EqualTo(0f));
            }
        }

        [Test]
        public void ALakeIsWaterInTheMiddleWithLandOnEveryEdge()
        {
            foreach (uint seed in Seeds)
            foreach (float level in new[] { 0f, 0.25f, 1f })
            {
                ProceduralSettings s = Make(seed, level, middle: MiddleKind.Lake);
                Assert.That(Wet(s, 8000f, 5000f, 0f, 0f), Is.True, "the lake");
                foreach (MapSides side in Sides) AllDry(s, side, 8000f, 5000f, "land on " + side);
            }
        }

        [Test]
        public void ALakeSitsAboveTheSeaAndDrainsByARiverToTheLowestSide()
        {
            const float w = 8000f, l = 6000f;
            foreach (uint seed in Seeds)
            {
                // No sea: the outlet goes to a land side, the lowest kind there is.
                ProceduralSettings land = Make(seed, 0.4f, north: SideKind.Mountains, east: SideKind.Land, south: SideKind.Mountains, west: SideKind.River, middle: MiddleKind.Lake);
                Assert.That(MapLayouts.LakeLevel(land, w, l), Is.GreaterThan(MapLayouts.RiverFloorAtEnd), "above the sea, where the outlet's floor ends");
                Assert.That(MapLayouts.LakeOutlet(land), Is.EqualTo(MapSides.East), "the only land side");
                RiverPath outlet = MapLayouts.RiverPaths(land, w, l).Find(p => p.End == RiverEnd.Outlet);
                Assert.That(outlet, Is.Not.Null);
                Assert.That(outlet.Side, Is.EqualTo(MapSides.East));
                Assert.That(Wet(land, w, l, First(outlet).x, First(outlet).z), Is.True, "it leaves the lake");
                Assert.That(ToEdge(MapSides.East, w, l, Last(outlet)), Is.EqualTo(0f).Within(0.01f), "it reaches the side");

                // The sea is lower than land: the lake drains to it.
                ProceduralSettings sea = Make(seed, 0.4f, east: SideKind.Land, west: SideKind.Sea, middle: MiddleKind.Lake);
                Assert.That(MapLayouts.LakeOutlet(sea), Is.EqualTo(MapSides.West));

                // With only rivers, one of the river sides drains the lake and the rest flow into it.
                ProceduralSettings rivers = Make(seed, 0.4f, SideKind.River, SideKind.River, SideKind.Mountains, SideKind.Mountains, MiddleKind.Lake);
                List<RiverPath> paths = MapLayouts.RiverPaths(rivers, w, l);
                Assert.That(paths.Count, Is.EqualTo(2), "one river in, one out");
                Assert.That(paths.FindAll(p => p.End == RiverEnd.Outlet).Count, Is.EqualTo(1));
                Assert.That(paths.FindAll(p => p.End == RiverEnd.Lake).Count, Is.EqualTo(1));

                // A map without a lake has no level and no outlet.
                Assert.That(MapLayouts.LakeLevel(Make(seed), w, l), Is.EqualTo(0f));
                Assert.That(MapLayouts.RiverPaths(Make(seed), w, l), Is.Empty);
            }
        }

        static (float x, float z) First(RiverPath p) => (p.X[0], p.Z[0]);

        static (float x, float z) Last(RiverPath p) => (p.X[p.Count - 1], p.Z[p.Count - 1]);

        static float ToEdge(MapSides side, float w, float l, (float x, float z) p) => side switch
        {
            MapSides.North => 0.5f * l - p.z,
            MapSides.South => p.z + 0.5f * l,
            MapSides.East => 0.5f * w - p.x,
            _ => p.x + 0.5f * w,
        };

        [Test]
        public void ARiverRunsFromItsSideToTheSeaTheLakeOrTheOtherRivers()
        {
            const float w = 8000f, l = 6000f;
            foreach (uint seed in Seeds)
            {
                // To the sea across.
                List<RiverPath> toSea = MapLayouts.RiverPaths(Make(seed, north: SideKind.River, south: SideKind.Sea), w, l);
                Assert.That(toSea.Count, Is.EqualTo(1));
                Assert.That(toSea[0].End, Is.EqualTo(RiverEnd.Sea));
                Assert.That(ToEdge(MapSides.North, w, l, First(toSea[0])), Is.EqualTo(0f).Within(0.01f), "from the north edge");
                Assert.That(ToEdge(MapSides.South, w, l, Last(toSea[0])), Is.EqualTo(0f).Within(0.01f), "to the sea on the south");

                // To a neighbouring sea when the side across is not sea.
                List<RiverPath> toEast = MapLayouts.RiverPaths(Make(seed, north: SideKind.River, east: SideKind.Sea), w, l);
                Assert.That(ToEdge(MapSides.East, w, l, Last(toEast[0])), Is.EqualTo(0f).Within(0.01f));

                // Into the lake.
                ProceduralSettings lake = Make(seed, west: SideKind.River, middle: MiddleKind.Lake);
                List<RiverPath> toLake = MapLayouts.RiverPaths(lake, w, l);
                Assert.That(toLake[0].End, Is.EqualTo(RiverEnd.Lake));
                Assert.That(Wet(lake, w, l, Last(toLake[0]).x, Last(toLake[0]).z), Is.True, "it ends in the lake");
                Assert.That(toLake[toLake.Count - 1].End, Is.EqualTo(RiverEnd.Outlet), "and the lake has its outlet");

                // Rivers with nowhere else to go meet.
                List<RiverPath> meet = MapLayouts.RiverPaths(Make(seed, north: SideKind.River, east: SideKind.River, west: SideKind.River), w, l);
                Assert.That(meet.Count, Is.EqualTo(3));
                (float cx, float cz) = MapLayouts.Confluence(seed, w, l);
                foreach (RiverPath p in meet)
                {
                    Assert.That(p.End, Is.EqualTo(RiverEnd.Confluence));
                    Assert.That(Last(p).x, Is.EqualTo(cx).Within(0.01f));
                    Assert.That(Last(p).z, Is.EqualTo(cz).Within(0.01f));
                }

                // A lone river rises inland and leaves by its side.
                List<RiverPath> spring = MapLayouts.RiverPaths(Make(seed, east: SideKind.River), w, l);
                Assert.That(spring[0].End, Is.EqualTo(RiverEnd.Spring));
                Assert.That(ToEdge(MapSides.East, w, l, Last(spring[0])), Is.EqualTo(0f).Within(0.01f));
                Assert.That(ToEdge(MapSides.East, w, l, First(spring[0])), Is.GreaterThan(0.5f * w));
            }
        }

        [Test]
        public void EveryRiverSideHasItsRiverOnTheMapWhateverTheSeed()
        {
            const float w = 6000f, l = 6000f;
            foreach (uint seed in new uint[] { 1, 77, 2026 })
            foreach (ProceduralSettings s in Combinations(seed, 0.5f))
            {
                MapSides rivers = MapLayouts.SidesOf(s, SideKind.River);
                List<RiverPath> paths = MapLayouts.RiverPaths(s, w, l);
                MapSides found = MapSides.None;
                foreach (RiverPath p in paths)
                {
                    // A lake's outlet may leave by a side that is not a river's: it is not that side's river.
                    if (p.End != RiverEnd.Outlet || (rivers & p.Side) != 0) found |= p.Side;
                    (float x, float z) atEdge = p.End == RiverEnd.Spring || p.End == RiverEnd.Outlet ? Last(p) : First(p);
                    Assert.That(ToEdge(p.Side, w, l, atEdge), Is.EqualTo(0f).Within(0.01f), Describe(s));
                    for (int k = 0; k < p.Count; k++)
                    {
                        Assert.That(Math.Abs(p.X[k]), Is.LessThanOrEqualTo(0.5f * w), Describe(s));
                        Assert.That(Math.Abs(p.Z[k]), Is.LessThanOrEqualTo(0.5f * l), Describe(s));
                        if (k > 0)
                        {
                            float step = (float)Math.Sqrt((p.X[k] - p.X[k - 1]) * (p.X[k] - p.X[k - 1]) + (p.Z[k] - p.Z[k - 1]) * (p.Z[k] - p.Z[k - 1]));
                            Assert.That(step, Is.LessThan(200f), "an unbroken line, " + Describe(s));
                        }
                    }
                }

                Assert.That(found, Is.EqualTo(rivers), Describe(s));
                if (s.Middle == MiddleKind.Lake) Assert.That(paths.FindAll(p => p.End == RiverEnd.Outlet).Count, Is.EqualTo(1), "a lake drains by one river, " + Describe(s));
            }
        }

        [Test]
        public void TheWaterLevelRaisesTheWater()
        {
            foreach (ProceduralSettings low in new[]
                     {
                         One(11, MapSides.South, SideKind.Sea, 0.05f), Make(11, 0.05f, SideKind.Sea, SideKind.Sea, SideKind.Sea, SideKind.Sea),
                         Make(11, 0.05f, middle: MiddleKind.Lake), Make(11, 0.05f),
                     })
            {
                ProceduralSettings high = low;
                high.SeaShare = 0.95f;
                Assert.That(WetShare(high, 8000f, 8000f), Is.GreaterThan(WetShare(low, 8000f, 8000f) + 0.015f), Describe(low));
            }

            Assert.That(MapLayouts.RiverWidth(1f), Is.GreaterThan(MapLayouts.RiverWidth(0f)));
        }

        [Test]
        public void TheSameSeedAndSettingsGiveTheSameShapeAndTheSeedVariesOnlyTheShape()
        {
            ProceduralSettings a = Make(77, 0.4f, SideKind.Sea, SideKind.River, SideKind.Mountains, SideKind.Land, MiddleKind.Lake);
            ProceduralSettings b = a, other = a;
            other.Seed = 78;
            bool differs = false;
            for (int i = 0; i < 400; i++)
            {
                float x = (i % 20) * 400f - 3800f, z = (i / 20) * 400f - 3800f;
                Assert.That(MapLayouts.Shore(a, 8000f, 8000f, x, z), Is.EqualTo(MapLayouts.Shore(b, 8000f, 8000f, x, z)));
                Assert.That(MapLayouts.Ridge(a, 8000f, 8000f, x, z), Is.EqualTo(MapLayouts.Ridge(b, 8000f, 8000f, x, z)));
                differs |= MapLayouts.Shore(a, 8000f, 8000f, x, z) != MapLayouts.Shore(other, 8000f, 8000f, x, z)
                    || MapLayouts.Ridge(a, 8000f, 8000f, x, z) != MapLayouts.Ridge(other, 8000f, 8000f, x, z);
            }

            Assert.That(differs, Is.True, "another seed, other shores and ridges");
            List<RiverPath> pa = MapLayouts.RiverPaths(a, 8000f, 8000f), pb = MapLayouts.RiverPaths(b, 8000f, 8000f);
            Assert.That(pb[0].X, Is.EqualTo(pa[0].X));
            Assert.That(pb[0].Z, Is.EqualTo(pa[0].Z));

            // The directions are the player's: the same sides and ends for every seed.
            foreach (uint seed in Seeds)
            {
                ProceduralSettings s = a;
                s.Seed = seed;
                List<RiverPath> paths = MapLayouts.RiverPaths(s, 8000f, 8000f);
                Assert.That(paths.Count, Is.EqualTo(2), "the river to the sea, and the lake's outlet to it");
                Assert.That(paths[1].End, Is.EqualTo(RiverEnd.Outlet));
                Assert.That(paths[1].Side, Is.EqualTo(MapSides.North));
                Assert.That(paths[0].Side, Is.EqualTo(MapSides.East));
                Assert.That(paths[0].End, Is.EqualTo(RiverEnd.Sea));
                Assert.That(MapLayouts.Ridge(s, 8000f, 8000f, 0f, -3990f), Is.GreaterThan(0.8f), "mountains on the south");
                AllWet(s, MapSides.North, 8000f, 8000f, "the sea on the north");
            }

            // Fixed values, so a change to the shapes (which would change everyone's saved maps) is noticed.
            Assert.That(MapLayouts.Shore(One(1, MapSides.South, SideKind.Sea), 8000f, 8000f, 0f, 0f), Is.EqualTo(ShoreAtMiddleOfSouthCoastSeed1).Within(0.01f));
        }

        // Recorded from the first version of the shapes (issue #892).
        const float ShoreAtMiddleOfSouthCoastSeed1 = 2965.3691f;

        // The ground as ProceduralHeightSource makes it from the shapes, without hills, a river counting as water: for the road's search.
        static Func<double, double, double> Ground(ProceduralSettings s, float w, float l)
        {
            List<RiverPath> rivers = MapLayouts.RiverPaths(s, w, l);
            float half = 0.5f * MapLayouts.RiverWidth(s.SeaShare);
            return (x, z) =>
            {
                float shore = MapLayouts.Shore(s, w, l, (float)x, (float)z);
                if (shore < 0f) return -0.6 - Math.Min(1.0, -shore / 120.0) * 5.0;
                if (rivers.Count > 0 && MapLayouts.RiverDistance(rivers, (float)x, (float)z) < half) return -1.0;
                double t = Math.Min(1.0, shore / 150.0);
                return 0.4 + (12.0 - 0.4) * t * t * (3.0 - 2.0 * t);
            };
        }

        [Test]
        public void EveryCombinationOfSidesHasARoadToTheOutside()
        {
            foreach ((float w, float l, float level) in new[] { (4000f, 4000f, 0.25f), (6000f, 3000f, 1f) })
            foreach (ProceduralSettings s in Combinations(2026, level))
            {
                Func<double, double, double> ground = Ground(s, w, l);
                OutsideRoadPlan plan = OutsideRoadPlan.Find(w, l, ground);
                Assert.That(plan, Is.Not.Null, $"{w}x{l} {Describe(s)}");
                (double X, double Z) end = plan.Points[plan.Points.Count - 1];
                Assert.That(ground(end.X, end.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"the road ends on dry land, {Describe(s)}");
            }
        }
    }
}
