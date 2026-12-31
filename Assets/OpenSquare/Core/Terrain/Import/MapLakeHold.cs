using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Holds a real dam's reservoir to its mapped lake (#1780). A game's reservoir is all the ground below its full level
    /// that joins the water behind the wall. That is right for a wall drawn over the game's ground, but a real lake often
    /// has more than one outlet, with a second dam that is not mapped, and elevation data of 30 m cells shows a low shore
    /// or a narrow bank under the water it holds. Through such a gap the reservoir ran out over the whole valley below.
    /// The lake itself is mapped, so where it ends is known: a reservoir that spreads far past it is held at its shore, on
    /// the samples there that lie under the full level. One that keeps to its lake, about, is left as it is.
    /// Pure and deterministic.
    /// </summary>
    public sealed class MapLakeHold
    {
        /// <summary>A reservoir keeps to its lake while the other ground under it is at most this share of the lake, or <see cref="SpareM2"/>.</summary>
        public const double SpareShare = 0.25, SpareM2 = 10_000;

        /// <summary>The mapped water is the dam's when its level is this near the reservoir's full level, metres (a pond's is its lowest rim).</summary>
        public const float LevelM = 1f;

        /// <summary>Samples of one lake differ by no more than this, metres (a step of the stored heights and its rounding).</summary>
        const float SameWaterM = 0.15f;

        /// <summary>The reservoir covers much more than its lake.</summary>
        public bool Spreads { get; private set; }

        /// <summary>It was held to its lake: <see cref="Shore"/>, the seed and what it then holds are set. False when it spreads and has no lake.</summary>
        public bool Held { get; private set; }

        /// <summary>The samples round the lake under the full level, not of the wall: the water does not pass them. In a fixed order.</summary>
        public List<(int i, int j)> Shore { get; } = new List<(int i, int j)>();

        /// <summary>The lake's sample nearest the wall.</summary>
        public int SeedI { get; private set; }
        public int SeedJ { get; private set; }

        /// <summary>What the held reservoir covers and holds at its full level.</summary>
        public double AreaM2 { get; private set; }
        public double StoredM3 { get; private set; }

        PlayWater m_Water;
        int m_Body;

        static long Key(int i, int j) => ((long)j << 32) | (uint)i;

        /// <summary>
        /// Measures a planned real dam's reservoir on the map's own ground, as the game makes it (the plan deepens the
        /// ground under the wall, which can leave a pit there for the whole reservoir), and holds it to its lake when it
        /// spreads; without a lake the plan gets a reason against it. <paramref name="standIn"/>: no river gave the mean
        /// flow, so it follows from the reservoir's size.
        /// </summary>
        public static void Apply(DamPlan plan, int samplesX, int samplesZ, float originX, float originZ, float cellSize,
            Func<int, int, float> ground, Func<int, int, float> mappedWater, bool standIn)
        {
            var water = new PlayWater(samplesX, samplesZ, originX, originZ, cellSize, ground);
            WaterBody body = water.Add(WaterBodyKind.Reservoir, plan.SeedI, plan.SeedJ, plan.MinI, plan.MinJ, plan.MaxI, plan.MaxJ, plan.FullLevel, plan.FullLevel, plan.Wall);
            var hold = new MapLakeHold();
            hold.Look(water, body.Id, plan.Wall, plan.UpX, plan.UpZ, plan.FullLevel, ground, mappedWater);
            if (hold.Spreads && !hold.Held)
            {
                plan.Reason = Translations.Mark("Water would run round the ends of the wall: draw it from bank to bank, higher up the valley sides.");
                return;
            }

            if (hold.Held)
            {
                plan.Shore.AddRange(hold.Shore);
                plan.SeedI = hold.SeedI;
                plan.SeedJ = hold.SeedJ;
                water = hold.m_Water;
                body = water.Get(hold.m_Body);
            }
            else if (body.FullCells == 0)
            {
                plan.Reason = Translations.Mark("No valley to hold water behind this wall.");
                return;
            }

            plan.Preview = water;
            plan.PreviewBody = body.Id;
            plan.AreaM2 = body.Table.AreaAt(plan.FullLevel);
            plan.StoredM3 = body.Table.FullVolume;
            plan.Large = DamDesign.IsLarge(plan.HeightM, plan.StoredM3);
            if (standIn) plan.MeanInflowM3s = DamPlanner.StandInMeanM3s(plan.AreaM2);
            int bi = (int)Math.Round((plan.BedX - originX) / cellSize), bj = (int)Math.Round((plan.BedZ - originZ) / cellSize);
            double far = 0;
            plan.ReachesEdge = false;
            foreach ((int i, int j, float _) in water.CellsOf(body.Id))
            {
                far = Math.Max(far, Math.Sqrt((double)(i - bi) * (i - bi) + (double)(j - bj) * (j - bj)) * cellSize);
                if (i == plan.MinI || i == plan.MaxI || j == plan.MinJ || j == plan.MaxJ) plan.ReachesEdge = true;
            }

            plan.ReachUpstreamM = (float)far;
            double net = plan.MeanInflowM3s * (1 - DamDesign.MinReleaseShare);
            plan.FillDays = net > 1e-9 ? plan.StoredM3 / (net * 86_400d) : double.NaN;
        }

        /// <summary>Looks at a standing dam's reservoir in <paramref name="water"/>, changing nothing.</summary>
        public static MapLakeHold Of(Dam dam, PlayWater water, Func<int, int, float> ground, Func<int, int, float> mappedWater)
        {
            var hold = new MapLakeHold();
            hold.Look(water, dam.BodyId, dam.Wall, dam.UpX, dam.UpZ, dam.FullLevel, ground, mappedWater);
            return hold;
        }

        void Look(PlayWater water, int bodyId, List<(int i, int j)> wall, float upX, float upZ, float full, Func<int, int, float> ground, Func<int, int, float> mappedWater)
        {
            WaterBody body = water?.Get(bodyId);
            if (body == null || wall.Count == 0) return;
            float cell = water.CellSize;

            // Ground the map has no water on at the reservoir's level: dry land, or other water far below.
            long other = 0;
            foreach ((int i, int j, float _) in water.CellsOf(bodyId))
            {
                float w = mappedWater(i, j);
                if (!(Math.Abs(w - full) <= LevelM)) other++;
            }

            double cellM2 = (double)cell * cell;
            if (other * cellM2 <= SpareM2) return;

            var walls = new HashSet<long>();
            foreach ((int i, int j) in wall) walls.Add(Key(i, j));
            List<(int i, int j)> lake = Lake(body, wall, walls, upX, upZ, full, cell, mappedWater);
            if (lake != null && other <= SpareShare * lake.Count) return;
            Spreads = true;
            if (lake == null) return;

            var inLake = new HashSet<long>();
            foreach ((int i, int j) in lake) inLake.Add(Key(i, j));
            var shore = new HashSet<long>();
            foreach ((int i, int j) in lake)
            {
                Bank(i + 1, j);
                Bank(i - 1, j);
                Bank(i, j + 1);
                Bank(i, j - 1);
            }

            void Bank(int i, int j)
            {
                if (i < body.MinI || j < body.MinJ || i > body.MaxI || j > body.MaxJ) return;
                long key = Key(i, j);
                if (inLake.Contains(key) || walls.Contains(key) || !(ground(i, j) < full)) return;
                if (shore.Add(key)) Shore.Add((i, j));
            }

            (SeedI, SeedJ) = lake[0];
            m_Water = new PlayWater(water.SamplesX, water.SamplesZ, water.OriginX, water.OriginZ, cell, ground);
            WaterBody held = m_Water.Add(WaterBodyKind.Reservoir, SeedI, SeedJ, body.MinI, body.MinJ, body.MaxI, body.MaxJ, full, full, DamWorks.HeldBy(wall, Shore));
            m_Body = held.Id;
            if (held.FullCells == 0) return;
            AreaM2 = held.Table.AreaAt(full);
            StoredM3 = held.Table.FullVolume;
            Held = true;
        }

        /// <summary>
        /// The mapped lake behind the wall inside the body's extent, the sample nearest the wall first: the water within
        /// <see cref="OsmDams.JoinM"/> of the wall on its upstream side, at about the full level, and all that joins it. Null when there is none.
        /// </summary>
        static List<(int i, int j)> Lake(WaterBody body, List<(int i, int j)> wall, HashSet<long> walls, float upX, float upZ, float full, float cell, Func<int, int, float> mappedWater)
        {
            int reach = Math.Max(3, (int)Math.Ceiling(OsmDams.JoinM / cell) + 1);
            bool found = false;
            long best = long.MaxValue;
            int si = 0, sj = 0;
            foreach ((int wi, int wj) in wall)
            {
                for (int dj = -reach; dj <= reach; dj++)
                {
                    for (int di = -reach; di <= reach; di++)
                    {
                        int i = wi + di, j = wj + dj;
                        long d = (long)di * di + (long)dj * dj;
                        if (d > (long)reach * reach || d > best || di * upX + dj * upZ <= 0f) continue;
                        if (i < body.MinI || j < body.MinJ || i > body.MaxI || j > body.MaxJ || walls.Contains(Key(i, j))) continue;
                        if (d == best && (j > sj || (j == sj && i >= si))) continue;
                        if (!(Math.Abs(mappedWater(i, j) - full) <= LevelM)) continue;
                        found = true;
                        best = d;
                        si = i;
                        sj = j;
                    }
                }
            }

            if (!found) return null;
            float level = mappedWater(si, sj);
            var lake = new List<(int i, int j)> { (si, sj) };
            var seen = new HashSet<long> { Key(si, sj) };
            for (int k = 0; k < lake.Count; k++)
            {
                (int i, int j) = lake[k];
                Visit(i + 1, j);
                Visit(i - 1, j);
                Visit(i, j + 1);
                Visit(i, j - 1);
            }

            return lake;

            void Visit(int i, int j)
            {
                if (i < body.MinI || j < body.MinJ || i > body.MaxI || j > body.MaxJ) return;
                long key = Key(i, j);
                if (walls.Contains(key) || !(Math.Abs(mappedWater(i, j) - level) <= SameWaterM) || !seen.Add(key)) return;
                lake.Add((i, j));
            }
        }
    }
}
