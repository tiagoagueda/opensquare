using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Invented ground worn by water and its drainage (issues #958, #959), Unity-free.</summary>
    public class TerrainDrainageTests
    {
        const float Cell = 32f;

        // Rolling ground from a hash-based value noise, falling to the sea along x = 0: hills, valleys and hollows.
        static float[] Hills(int w, int l, uint seed, float relief = 60f, float tilt = 0.02f)
        {
            var h = new float[w * l];
            for (int j = 0; j < l; j++)
            for (int i = 0; i < w; i++)
            {
                float x = i * Cell, z = j * Cell;
                float n = Value(x / 900f, z / 900f, seed) * 0.6f + Value(x / 300f, z / 300f, seed + 1) * 0.3f + Value(x / 110f, z / 110f, seed + 2) * 0.1f;
                h[j * w + i] = -6f + x * tilt + n * relief;
            }

            return h;
        }

        static float Value(float x, float z, uint seed)
        {
            int xi = (int)Math.Floor(x), zi = (int)Math.Floor(z);
            float fx = x - xi, fz = z - zi;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Hash(xi, zi, seed), b = Hash(xi + 1, zi, seed), c = Hash(xi, zi + 1, seed), d = Hash(xi + 1, zi + 1, seed);
            float top = a + (b - a) * fx, bottom = c + (d - c) * fx;
            return top + (bottom - top) * fz;
        }

        static float Hash(int x, int z, uint seed)
        {
            uint h = (uint)x * 374761393u + (uint)z * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }

        static DrainageOptions Options(float water = 0.5f)
        {
            DrainageOptions o = DrainageOptions.For(water);
            o.RiverArea = 0.4e6f; // the test grids are small: 4 km across
            return o;
        }

        [Test]
        public void TheSameGroundGivesTheSameBytes()
        {
            float[] raw = Hills(128, 128, 7);
            TerrainDrainage a = TerrainDrainage.Build(128, 128, Cell, 0f, raw, Options());
            TerrainDrainage b = TerrainDrainage.Build(128, 128, Cell, 0f, (float[])raw.Clone(), Options());
            Assert.That(b.Ground, Is.EqualTo(a.Ground));
            Assert.That(b.Receiver, Is.EqualTo(a.Receiver));
            Assert.That(b.Accumulation, Is.EqualTo(a.Accumulation));
            Assert.That(b.LakeOf, Is.EqualTo(a.LakeOf));
            Assert.That(b.Rivers.Count, Is.EqualTo(a.Rivers.Count));
            for (int r = 0; r < a.Rivers.Count; r++)
            {
                Assert.That(b.Rivers[r].Cells, Is.EqualTo(a.Rivers[r].Cells));
                Assert.That(b.Rivers[r].End, Is.EqualTo(a.Rivers[r].End));
                Assert.That(b.Rivers[r].Into, Is.EqualTo(a.Rivers[r].Into));
            }

            Assert.That(raw, Is.EqualTo(Hills(128, 128, 7)), "the heights given are not changed");
        }

        sealed class NoShapes : DrainageShaper
        {
        }

        sealed class AllSinks : DrainageShaper
        {
            public bool Under;

            public override bool Sinks(int cell, bool fed) => !fed;

            public override bool GoesUnder(int cell) => Under;
        }

        [Test]
        public void AShaperThatChangesNothingChangesNoByte()
        {
            // Issue #961: the hook for landforms leaves the drainage of every map without them as it was.
            float[] raw = Hills(128, 128, 7);
            TerrainDrainage a = TerrainDrainage.Build(128, 128, Cell, 0f, raw, Options());
            TerrainDrainage b = TerrainDrainage.Build(128, 128, Cell, 0f, raw, Options(), new DrainageInputs { Shaper = new NoShapes() });
            Assert.That(b.Ground, Is.EqualTo(a.Ground));
            Assert.That(b.Accumulation, Is.EqualTo(a.Accumulation));
            Assert.That(b.LakeOf, Is.EqualTo(a.LakeOf));
            Assert.That(b.Rivers.Count, Is.EqualTo(a.Rivers.Count));
            for (int r = 0; r < a.Rivers.Count; r++) Assert.That(b.Rivers[r].Cells, Is.EqualTo(a.Rivers[r].Cells));
            Assert.That(a.SinkOf, Is.Null);
            Assert.That(b.SinkFloors, Is.Empty);
        }

        [Test]
        public void AHollowThatSinksHoldsNoLakeAndLetsNoWaterOn()
        {
            // A bowl 12 m deep in a slope.
            var raw = new float[128 * 128];
            for (int j = 0; j < 128; j++)
            for (int i = 0; i < 128; i++)
            {
                float r = (float)Math.Sqrt((i - 60) * (i - 60) + (j - 64) * (j - 64)) / 16f;
                raw[j * 128 + i] = 40f + i * 0.3f - (r < 1f ? 22f * (1f - r * r) : 0f);
            }

            DrainageOptions o = Options();
            o.ErosionSteps = 0;
            TerrainDrainage lake = TerrainDrainage.Build(128, 128, Cell, 0f, raw, o);
            Assert.That(lake.LakeLevels.Count, Is.EqualTo(1));
            TerrainDrainage dry = TerrainDrainage.Build(128, 128, Cell, 0f, raw, o, new DrainageInputs { Shaper = new AllSinks() });
            Assert.That(dry.LakeLevels, Is.Empty);
            Assert.That(dry.SinkFloors.Count, Is.EqualTo(1));
            Assert.That(dry.SinkLevels[0], Is.EqualTo(lake.LakeLevels[0]).Within(1e-3f), "it would spill where the lake does");
            Assert.That(dry.SinkOf[64 * 128 + 60], Is.EqualTo(0));

            // What leaves the map is less by what the hollow keeps; underground, all of it comes out again.
            static float Leaves(TerrainDrainage d)
            {
                double sum = 0;
                for (int c = 0; c < d.Receiver.Length; c++)
                {
                    if (d.Receiver[c] < 0) sum += d.Accumulation[c];
                }

                return (float)sum;
            }

            float all = 128 * 128 * Cell * Cell;
            Assert.That(Leaves(lake), Is.EqualTo(all).Within(0.1f).Percent);
            Assert.That(Leaves(dry), Is.LessThan(0.98f * all));
            TerrainDrainage under = TerrainDrainage.Build(128, 128, Cell, 0f, raw, o, new DrainageInputs { Shaper = new AllSinks { Under = true } });
            Assert.That(under.LakeLevels, Is.Empty);
            Assert.That(Leaves(under), Is.EqualTo(all).Within(0.1f).Percent, "what sinks rises again");
        }

        [Test]
        public void WaterWearsValleysButNeverTurnsLandIntoSea()
        {
            float[] raw = Hills(128, 128, 3);
            TerrainDrainage d = TerrainDrainage.Build(128, 128, Cell, 0f, raw, Options());
            int lowered = 0;
            for (int c = 0; c < raw.Length; c++)
            {
                if (raw[c] <= 0f)
                {
                    Assert.That(d.Ground[c], Is.EqualTo(raw[c]), "the sea floor is left alone");
                    continue;
                }

                if (raw[c] > 0.5f) Assert.That(d.Ground[c], Is.GreaterThan(0f), $"cell {c} stays land");
                Assert.That(d.Ground[c], Is.GreaterThanOrEqualTo(raw[c] - d.Options.MaxCut - 1f), $"cell {c}: cut no deeper than allowed");
                if (d.CorrectionOf(c) < -0.5f) lowered++;
            }

            Assert.That(lowered, Is.GreaterThan(50), "the water wore the ground down somewhere");

            // Where much water drains the valley was cut deeper than where little does.
            double big = 0, small = 0;
            int bigCount = 0, smallCount = 0;
            for (int c = 0; c < raw.Length; c++)
            {
                if (raw[c] <= 1f || d.LakeOf[c] >= 0) continue;
                if (d.Accumulation[c] >= 50 * Cell * Cell) { big += d.CorrectionOf(c); bigCount++; }
                else if (d.Accumulation[c] <= Cell * Cell) { small += d.CorrectionOf(c); smallCount++; }
            }

            Assert.That(bigCount, Is.GreaterThan(0));
            Assert.That(big / bigCount, Is.LessThan(small / Math.Max(1, smallCount)));
        }

        [Test]
        public void EveryCellsWaterReachesTheSeaOrTheEdgeDownhill()
        {
            TerrainDrainage d = TerrainDrainage.Build(96, 96, Cell, 0f, Hills(96, 96, 11), Options());
            for (int c = 0; c < d.Receiver.Length; c++)
            {
                int at = c, steps = 0;
                while (d.Receiver[at] >= 0)
                {
                    at = d.Receiver[at];
                    Assert.That(++steps, Is.LessThan(d.Receiver.Length), "no loops");
                }

                int i = at % d.Width, j = at / d.Width;
                bool edge = i == 0 || j == 0 || i == d.Width - 1 || j == d.Length - 1;
                Assert.That(edge || d.Ground[at] <= d.SeaLevel, Is.True, $"cell {c} drains to {at}");
            }
        }

        [Test]
        public void AHollowHoldsALakeAtTheLevelItSpillsAt()
        {
            // A bowl in a plain at 20 m, its rim at 34 m broken by a notch down to 24 m on the east.
            const int W = 64;
            var raw = new float[W * W];
            for (int j = 0; j < W; j++)
            for (int i = 0; i < W; i++)
            {
                float dx = i - 32, dz = j - 32, r = (float)Math.Sqrt(dx * dx + dz * dz);
                float h = 20f + 0.01f * i;
                if (r < 12f) h = 10f + r;
                else if (r < 16f) h = 34f;
                if (r >= 12f && r < 16f && Math.Abs(dz) < 1.5f && dx > 0f) h = 24f;
                raw[j * W + i] = h;
            }

            DrainageOptions o = Options();
            o.ErosionSteps = 0;
            o.RiverArea = 60 * Cell * Cell;
            TerrainDrainage d = TerrainDrainage.Build(W, W, Cell, 0f, raw, o);
            Assert.That(d.LakeLevels.Count, Is.EqualTo(1));
            Assert.That(d.LakeLevels[0], Is.EqualTo(24f));
            int centre = 32 * W + 32;
            Assert.That(d.LakeOf[centre], Is.EqualTo(0));
            Assert.That(d.LakeLevelNear(32f, 32f), Is.EqualTo(24f));
            Assert.That(float.IsNaN(d.LakeLevelNear(5f, 5f)), Is.True, "no lake out on the plain");
            Assert.That(d.LakeAt(32.3f, 31.8f), Is.EqualTo(0), "the lake's number at a point in it");
            Assert.That(d.LakeAt(5f, 5f), Is.EqualTo(-1));
            Assert.That(d.LakeAt(-3f, 500f), Is.EqualTo(-1), "off the grid");
            Assert.That(d.LakeOf[32 * W + 45], Is.EqualTo(-1), "the rim is not in the lake");
        }

        [Test]
        public void RiversEndInTheSeaALakeTheEdgeOrABiggerRiver()
        {
            int joins = 0, sea = 0;
            foreach (uint seed in new uint[] { 1, 2, 3, 5, 8 })
            {
                TerrainDrainage d = TerrainDrainage.Build(128, 128, Cell, 0f, Hills(128, 128, seed, 30f, 0.04f), Options());
                Assert.That(d.Rivers.Count, Is.GreaterThan(0), $"seed {seed}: rivers");
                for (int r = 0; r < d.Rivers.Count; r++)
                {
                    DrainageRiver river = d.Rivers[r];
                    int last = river.Cells[river.Cells.Length - 1];
                    string why = $"seed {seed}, river {r} ({river.End})";
                    for (int k = 1; k < river.Cells.Length; k++)
                    {
                        Assert.That(d.Receiver[river.Cells[k - 1]], Is.EqualTo(river.Cells[k]), $"{why}: follows the water");
                    }

                    switch (river.End)
                    {
                        case DrainageEnd.Sea:
                            sea++;
                            Assert.That(d.Ground[last], Is.LessThanOrEqualTo(d.SeaLevel), why);
                            break;
                        case DrainageEnd.Lake:
                            Assert.That(d.LakeOf[last], Is.EqualTo(river.Into), why);
                            break;
                        case DrainageEnd.Edge:
                            Assert.That(d.Receiver[last], Is.EqualTo(-1), why);
                            break;
                        case DrainageEnd.Joins:
                            joins++;
                            Assert.That(river.Into, Is.InRange(0, d.Rivers.Count - 1), why);
                            Assert.That(river.Into, Is.Not.EqualTo(r), why);
                            Assert.That(Array.IndexOf(d.Rivers[river.Into].Cells, last), Is.GreaterThanOrEqualTo(0), $"{why}: on the river it joins");
                            break;
                    }

                    // Following the rivers it joins, it reaches the sea, a lake or the edge.
                    int at = r, hops = 0;
                    while (d.Rivers[at].End == DrainageEnd.Joins)
                    {
                        at = d.Rivers[at].Into;
                        Assert.That(++hops, Is.LessThanOrEqualTo(d.Rivers.Count), $"{why}: no loops");
                    }
                }

                // No two rivers run down the same cell, but for where one joins another.
                var seen = new HashSet<int>();
                foreach (DrainageRiver river in d.Rivers)
                {
                    for (int k = river.FromLake >= 0 ? 1 : 0; k < river.Cells.Length - 1; k++)
                    {
                        Assert.That(seen.Add(river.Cells[k]), Is.True, $"seed {seed}: cell {river.Cells[k]} in one river only");
                    }
                }
            }

            Assert.That(joins, Is.GreaterThan(0), "tributaries join at confluences");
            Assert.That(sea, Is.GreaterThan(0), "rivers reach the sea");
        }

        [Test]
        public void MoreWaterMakesMoreRivers()
        {
            float[] raw = Hills(128, 128, 21);
            DrainageOptions dry = DrainageOptions.For(0f), wet = DrainageOptions.For(1f);
            Assert.That(wet.RiverArea, Is.LessThan(dry.RiverArea));
            Assert.That(wet.LakeMinArea, Is.LessThan(dry.LakeMinArea));
            dry.RiverArea *= 0.1f;
            wet.RiverArea *= 0.1f;
            int Cells(TerrainDrainage d)
            {
                int n = 0;
                foreach (DrainageRiver r in d.Rivers) n += r.Cells.Length;
                return n;
            }

            Assert.That(Cells(TerrainDrainage.Build(128, 128, Cell, 0f, raw, wet)), Is.GreaterThan(Cells(TerrainDrainage.Build(128, 128, Cell, 0f, raw, dry))));
        }

        [Test]
        public void TheCorrectionIsSmoothBetweenSamples()
        {
            TerrainDrainage d = TerrainDrainage.Build(64, 64, Cell, 0f, Hills(64, 64, 4), Options());
            Assert.That(d.CorrectionAt(10f, 12f), Is.EqualTo(d.CorrectionOf(12 * 64 + 10)).Within(1e-4f), "exact at a sample");
            float mid = d.CorrectionAt(10.5f, 12f);
            float lo = Math.Min(d.CorrectionOf(12 * 64 + 10), d.CorrectionOf(12 * 64 + 11)), hi = Math.Max(d.CorrectionOf(12 * 64 + 10), d.CorrectionOf(12 * 64 + 11));
            Assert.That(mid, Is.InRange(lo - 1e-4f, hi + 1e-4f), "between its neighbours");
            Assert.That(d.CorrectionAt(-5f, 1000f), Is.EqualTo(d.CorrectionOf(63 * 64)).Within(1e-4f), "clamped to the grid");
        }

        [Test]
        public void TheWaterLaysItsSedimentDownWhereItSlows()
        {
            float[] raw = Hills(128, 128, 3);
            DrainageOptions o = Options();
            Assert.That(o.Settling, Is.GreaterThan(0f), "maps made now lay sediment down");
            Assert.That(DrainageOptions.For(0.5f, 1).Settling, Is.EqualTo(0f), "maps of the first worn shape keep their ground");
            DrainageOptions bare = o;
            bare.Settling = 0f;
            TerrainDrainage settled = TerrainDrainage.Build(128, 128, Cell, 0f, raw, o);
            TerrainDrainage cut = TerrainDrainage.Build(128, 128, Cell, 0f, raw, bare);

            int raised = 0;
            double gained = 0, lost = 0;
            for (int c = 0; c < raw.Length; c++)
            {
                if (raw[c] <= 0f)
                {
                    Assert.That(settled.Ground[c], Is.EqualTo(raw[c]), $"cell {c}: the sea floor is never raised");
                    continue;
                }

                Assert.That(settled.Ground[c], Is.LessThanOrEqualTo(raw[c] + o.MaxFill + 1f), $"cell {c}: filled no higher than allowed");
                double change = settled.Ground[c] - cut.Ground[c];
                if (change > 0) gained += change;
                else lost -= change;
                if (settled.CorrectionOf(c) > 0.3f) raised++;
            }

            Assert.That(raised, Is.GreaterThan(20), "sediment builds up the ground somewhere");
            Assert.That(gained, Is.GreaterThan(lost * 0.1), "more ground stays than without sediment");

            // It settles where the water slows: in the lowland, not on the steep slopes.
            double low = 0, steep = 0;
            int lowCount = 0, steepCount = 0;
            for (int c = 0; c < raw.Length; c++)
            {
                int r = settled.Receiver[c];
                if (raw[c] <= 1f || r < 0) continue;
                float slope = (settled.Ground[c] - settled.Ground[r]) / Cell;
                double change = settled.Ground[c] - cut.Ground[c];
                if (slope < 0.01f && settled.Accumulation[c] >= 20 * Cell * Cell) { low += change; lowCount++; }
                else if (slope > 0.2f) { steep += change; steepCount++; }
            }

            Assert.That(lowCount, Is.GreaterThan(0));
            Assert.That(low / lowCount, Is.GreaterThan(steep / Math.Max(1, steepCount)), "more settles on gentle ground where water gathers");
        }

        [Test]
        public void SedimentKeepsEveryRiverReachingTheSeaALakeOrTheEdge()
        {
            foreach (uint seed in new uint[] { 1, 2, 3 })
            {
                TerrainDrainage a = TerrainDrainage.Build(96, 96, Cell, 0f, Hills(96, 96, seed, 30f, 0.03f), Options());
                TerrainDrainage b = TerrainDrainage.Build(96, 96, Cell, 0f, Hills(96, 96, seed, 30f, 0.03f), Options());
                Assert.That(b.Ground, Is.EqualTo(a.Ground), $"seed {seed}: the same bytes");
                foreach (DrainageRiver river in a.Rivers)
                {
                    int at = Array.IndexOf(a.Rivers.ToArray(), river), hops = 0;
                    while (a.Rivers[at].End == DrainageEnd.Joins)
                    {
                        at = a.Rivers[at].Into;
                        Assert.That(++hops, Is.LessThanOrEqualTo(a.Rivers.Count), $"seed {seed}: no loops");
                    }

                    Assert.That(new[] { DrainageEnd.Sea, DrainageEnd.Lake, DrainageEnd.Edge }, Has.Member(a.Rivers[at].End));
                }
            }
        }

        // A map laid out by side (#958): its east edge keeps the water in, and a river comes in at its middle.
        static DrainageInputs EastRiver(int w, int l, float area, out int entry)
        {
            var inputs = new DrainageInputs { Closed = new bool[w * l], Inflow = new float[w * l] };
            for (int j = 0; j < l; j++) inputs.Closed[j * w + w - 1] = true;
            entry = l / 2 * w + w - 1;
            inputs.Inflow[entry] = area;
            return inputs;
        }

        [Test]
        public void ARiverComingInFindsItsOwnWayAcrossAndLeavesByAnOpenSide()
        {
            const int w = 112, l = 112;
            DrainageOptions o = Options();
            DrainageInputs inputs = EastRiver(w, l, 16f * o.RiverArea, out int entry);
            TerrainDrainage d = TerrainDrainage.Build(w, l, Cell, 0f, Hills(w, l, 5), o, inputs);

            DrainageRiver river = null;
            foreach (DrainageRiver r in d.Rivers)
            {
                if (r.Cells[0] == entry) river = r;
            }

            Assert.That(river, Is.Not.Null, "a river rises where the side's river comes in");
            Assert.That(d.Accumulation[entry], Is.GreaterThanOrEqualTo(16f * o.RiverArea), "it carries the water from beyond the map");

            // Down the water's way from where it comes in: never out by the closed side, always to the sea or an open edge.
            int at = entry, steps = 0;
            while (d.Receiver[at] >= 0 && steps++ < w * l) at = d.Receiver[at];
            Assert.That(d.Ground[at] <= d.SeaLevel || at % w != w - 1, Is.True, "the water leaves by an open side or the sea, not the side it came in by");
            Assert.That(at % w == w - 1 && d.Ground[at] > d.SeaLevel, Is.False);
            for (int j = 0; j < l; j++)
            {
                int c = j * w + w - 1;
                if (d.Ground[c] > d.SeaLevel) Assert.That(d.Receiver[c], Is.GreaterThanOrEqualTo(0), $"closed edge sample {j} drains inwards");
            }

            // The water it brings wears a valley: the ground along its first cells is lower than the raw ground.
            float cut = 0f;
            for (int k = 1; k < Math.Min(12, river.Cells.Length); k++) cut += d.Raw[river.Cells[k]] - d.Ground[river.Cells[k]];
            Assert.That(cut, Is.GreaterThan(0f), "the river wears its valley");

            TerrainDrainage again = TerrainDrainage.Build(w, l, Cell, 0f, Hills(w, l, 5), o, EastRiver(w, l, 16f * o.RiverArea, out _));
            Assert.That(again.Ground, Is.EqualTo(d.Ground), "the same ground and inputs give the same bytes");
        }

        [Test]
        public void ARiverComingInBesideAHollowAgainstItsEdgeStillRisesWhereItComesIn()
        {
            // Ground rising from the open west edge to the closed east edge, with a bowl against the east edge where the
            // river comes in: the water fills it as a lake up to the edge. The river still comes in where it was put (#958).
            const int w = 60, l = 48;
            var raw = new float[w * l];
            for (int j = 0; j < l; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    float r = (float)Math.Sqrt((w - 1 - i) * (w - 1 - i) + (j - l / 2) * (j - l / 2));
                    raw[j * w + i] = 10f + i * 0.6f - (r < 16f ? 15f * (1f - r / 16f) : 0f);
                }
            }

            DrainageOptions o = Options();
            o.ErosionSteps = 0; // the bowl as it is: the water does not wear its rim away first
            TerrainDrainage d = TerrainDrainage.Build(w, l, Cell, 0f, raw, o, EastRiver(w, l, 16f * o.RiverArea, out int entry));
            Assert.That(d.LakeOf[entry], Is.GreaterThanOrEqualTo(0), "the bowl is a lake up to the edge");
            Assert.That(d.Rivers.Exists(r => r.Cells[0] == entry), Is.True, "a river rises where the side's river comes in");
        }

        [Test]
        public void EveryEdgeClosedWithNoSeaOpensThemAfterAll()
        {
            const int w = 40, l = 40;
            var raw = new float[w * l];
            for (int c = 0; c < raw.Length; c++) raw[c] = 50f + (c % w) * 0.5f;
            var inputs = new DrainageInputs { Closed = new bool[w * l] };
            for (int c = 0; c < raw.Length; c++) inputs.Closed[c] = true;
            TerrainDrainage d = TerrainDrainage.Build(w, l, Cell, 0f, raw, Options(), inputs);
            Assert.That(d.Receiver[0], Is.EqualTo(-1), "the water must leave somewhere: the edges are open");
        }

        // The longest straight piece of any river, in cells, along the grid or across its corners.
        static int LongestStraight(TerrainDrainage d)
        {
            int longest = 0;
            foreach (DrainageRiver r in d.Rivers)
            {
                int run = 0, way = 0;
                for (int k = 1; k < r.Cells.Length; k++)
                {
                    int step = r.Cells[k] - r.Cells[k - 1];
                    run = step == way ? run + 1 : 1;
                    way = step;
                    longest = Math.Max(longest, run);
                }
            }

            return longest;
        }

        // A plain as flat as a table, 6 km long, walled in but for the sea at one end; the hills at the other feed it.
        static float[] Table(int w, int l)
        {
            var raw = new float[w * l];
            for (int j = 0; j < l; j++)
            for (int i = 0; i < w; i++)
            {
                bool wall = j < 4 || j >= l - 4;
                raw[j * w + i] = i < 3 ? -5f : wall ? 60f : i < w - 30 ? 12f : 12f + (i - (w - 30)) * 2f + Value(i / 5f, j / 5f, 3) * 4f;
            }

            return raw;
        }

        [Test]
        public void ARiverWindsOverFlatGroundInsteadOfFollowingTheGrid()
        {
            // Issue #1822: up to generator 3 it ran straight along the grid for as long as the ground was flat.
            float[] raw = Table(200, 60);
            DrainageOptions before = DrainageOptions.For(0.5f, 3), now = DrainageOptions.For(0.5f, 4, 7);
            before.RiverArea = now.RiverArea = 0.4e6f;
            Assert.That(LongestStraight(TerrainDrainage.Build(200, 60, Cell, 0f, raw, before)), Is.GreaterThan(40), "generator 3, as it was");
            foreach (uint seed in new uint[] { 1, 2, 7, 20 })
            {
                now.Wander = DrainageOptions.For(0.5f, 4, seed).Wander;
                TerrainDrainage d = TerrainDrainage.Build(200, 60, Cell, 0f, raw, now);
                Assert.That(d.Rivers, Is.Not.Empty);
                Assert.That(LongestStraight(d), Is.LessThan(20), "seed " + seed);
            }
        }

        [Test]
        public void HighGroundHasAWayDownEverywhereToo()
        {
            // Above 4,096 m the least rise over flat ground is less than half a float's step (issue #1822).
            const int n = 160;
            foreach (float lift in new[] { 0f, 4200f, 5000f })
            foreach (uint seed in new uint[] { 1, 2, 3, 4 })
            {
                float[] raw = Hills(n, n, seed, 60f, 0.004f);
                for (int c = 0; c < raw.Length; c++) raw[c] += lift + 20f;
                DrainageOptions o = DrainageOptions.For(0.5f, 4, seed);
                o.RiverArea = 0.4e6f;
                TerrainDrainage d = TerrainDrainage.Build(n, n, Cell, 0f, raw, o);
                bool OnEdge(int c) => c % n == 0 || c / n == 0 || c % n == n - 1 || c / n == n - 1;
                int stuck = 0;
                for (int c = 0; c < raw.Length; c++)
                    if (d.Receiver[c] < 0 && !OnEdge(c)) stuck++;
                Assert.That(stuck, Is.EqualTo(0), $"cells with no way down, lift {lift}, seed {seed}");
                Assert.That(d.Rivers, Is.Not.Empty);
                foreach (DrainageRiver r in d.Rivers)
                    if (r.End == DrainageEnd.Edge) Assert.That(OnEdge(r.Cells[r.Cells.Length - 1]), Is.True, $"a river ends inside the map, lift {lift}, seed {seed}");
            }
        }

        [Test]
        public void NoSedimentFillsTheShoreOfStandingWater()
        {
            // Issue #1822: a bank a little over the water grew along the grid where a stream ran in.
            int raisedBefore = 0;
            foreach (uint seed in new uint[] { 3, 7, 12 })
            {
                float[] raw = Hills(128, 128, seed, 40f, 0.01f);
                DrainageOptions dig = DrainageOptions.For(0.5f, 3);
                dig.ErosionSteps = 0;
                dig.LakeMinDepth = 0.5f;
                TerrainDrainage first = TerrainDrainage.Build(128, 128, Cell, 0f, raw, dig); // the lakes before any wearing
                TerrainDrainage before = TerrainDrainage.Build(128, 128, Cell, 0f, raw, DrainageOptions.For(0.5f, 3)), now = TerrainDrainage.Build(128, 128, Cell, 0f, raw, DrainageOptions.For(0.5f, 4, seed));
                for (int c = 0; c < raw.Length; c++)
                {
                    if (first.LakeOf[c] < 0) continue;
                    if (before.CorrectionOf(c) > 0.5f) raisedBefore++;
                    Assert.That(now.CorrectionOf(c), Is.LessThan(0.3f), $"seed {seed}, cell {c}");
                }
            }

            Assert.That(raisedBefore, Is.GreaterThan(50), "generator 3, as it was");
        }

        [Test]
        public void ABadGridIsRefused()
        {
            Assert.Throws<ArgumentException>(() => TerrainDrainage.Build(1, 5, Cell, 0f, new float[5], Options()));
            Assert.Throws<ArgumentException>(() => TerrainDrainage.Build(4, 4, Cell, 0f, new float[15], Options()));
        }
    }
}
