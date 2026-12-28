using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// The ground an open pit digs (issue #135): the map's layer-1 samples
    /// (<c>TerrainMap</c>'s saved deltas over the original ground), seen
    /// through this seam so the pit's arithmetic stays pure.
    /// <c>Terrain.TerrainPitGround</c> is the map's.
    /// </summary>
    public interface IPitGround
    {
        int SamplesX { get; }
        int SamplesZ { get; }

        /// <summary>World position of sample (0, 0) and the spacing of samples, metres.</summary>
        float MinX { get; }
        float MinZ { get; }
        float CellSize { get; }

        /// <summary>The original ground (layer 0) at a sample, metres.</summary>
        float OriginalY(int i, int j);

        /// <summary>The change made to the ground at a sample (layer 1), metres; negative where dug.</summary>
        float Delta(int i, int j);

        void SetDelta(int i, int j, float value);

        /// <summary>Tells the map (views, play-time water) that the ground in this rectangle changed.</summary>
        void Commit(float minX, float minZ, float maxX, float maxZ);

        /// <summary>The play-time water a restored pit's lake joins; null where there is none.</summary>
        PlayWater Water { get; }
    }

    /// <summary>How a worked-out pit is restored (issue #135).</summary>
    public enum PitRestoration : byte
    {
        /// <summary>Backfilled to the original ground.</summary>
        Fill = 0,

        /// <summary>Walls graded back to 1:3 and planted, leaving a shallow dry hollow.</summary>
        Landscape = 1,

        /// <summary>Banks above the water graded and planted, the pit left to flood to the water table.</summary>
        Lake = 2,
    }

    /// <summary>What restoring a pit would do and cost (<see cref="OpenPits.PlanRestoration"/>).</summary>
    public sealed class PitRestorationPlan
    {
        public PitRestoration Method;

        /// <summary>Earth brought in, cubic metres.</summary>
        public double FillCubicMetres;

        /// <summary>Ground graded and planted (above any lake), square metres.</summary>
        public double PlantedSquareMetres;

        /// <summary>The lake's level for <see cref="PitRestoration.Lake"/>, else NaN.</summary>
        public float LakeLevel = float.NaN;

        /// <summary>The pit's lowest ground before restoring, metres.</summary>
        public float FloorY;

        public long CostCents;

        /// <summary>Why it cannot be done (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Refusal;

        /// <summary>The pit's samples, as found.</summary>
        public IReadOnlyList<(int i, int j)> Outline;

        internal readonly List<(int i, int j, float delta)> Changes = new List<(int, int, float)>();
        internal int SeedI, SeedJ, MinI, MinJ, MaxI, MaxJ;
    }

    /// <summary>
    /// Open pits change the ground (issues #135 and #1811, docs/GEOLOGY.md
    /// "Open pits"): the shape of their benches, and restoring them.
    /// <see cref="PitWorks"/> digs them; the ground it lowers is the terrain's
    /// saved layer 1, and how deep each point was ever dug is a saved layer of
    /// its own (<see cref="PitBook.EverDugLayerName"/>), so ground dug for a
    /// road or a canal is never taken for a pit.
    /// A worked-out pit is restored at a price through
    /// <see cref="PlanRestoration"/> and <see cref="ApplyRestoration"/>.
    /// Main thread only, like the geology.
    /// </summary>
    public static class OpenPits
    {
        /// <summary>The pit deepens in steps of this many metres, so the ground is redrawn now and then, not every day.</summary>
        public const float DepthStep = 0.5f;

        /// <summary>A sample lowered more than this counts as part of a pit for restoring, metres.</summary>
        public const float DisturbedDepth = 0.25f;

        /// <summary>Restored walls and banks slope no steeper than one in this many.</summary>
        public const float RestoredBatter = 3f;

        /// <summary>A lake must be at least this deep over the pit's floor, metres.</summary>
        public const float MinLakeDepth = 1f;

        /// <summary>The lake stands this far below the lowest ground round the pit, metres.</summary>
        public const float LakeFreeboard = 1f;

        public const long RestorationSetUpCents = 2_500_000;          // €25,000
        public const long FillCentsPerCubicMetre = 1_200;             // €12/m³ moved, spread and compacted
        public const long PlantingCentsPerSquareMetre = 300;          // €3/m² of topsoil and planting

        /// <summary>Whether an industry's resource is worked from an open pit that lowers the ground.</summary>
        public static bool IsOpenPit(string resource) => resource == "aggregates" || resource == "clay";

        /// <summary>Height of a bench, metres: hard-rock quarries 10 m, clay 4 m.</summary>
        public static float BenchHeight(string resource) => resource == "clay" ? 4f : 10f;

        /// <summary>The walls' overall batter, metres across per metre down: 1:1 in a quarry, 2:1 in soft clay.</summary>
        public static float Batter(string resource) => resource == "clay" ? 2f : 1f;

        /// <summary>
        /// How deep the benched wall is <paramref name="inset"/> metres in from
        /// the rim: each bench's face rises over the first half of its width
        /// (steeper than the overall batter) and its flat bench follows.
        /// </summary>
        public static float WallDepth(string resource, float inset)
        {
            if (!(inset > 0f)) return 0f;
            float h = BenchHeight(resource);
            float period = h * Batter(resource);
            float t = inset / period;
            float k = (float)Math.Floor(t);
            float f = t - k;
            return h * (k + Math.Min(1f, f * 2f));
        }

        /// <summary>
        /// The samples of the pit nearest a point, within a search distance:
        /// joined ground a pit once dug (<paramref name="everDug"/>) that still
        /// lies lower than it did. Road cuttings and canals are none, nor is a
        /// pit that was filled back. Empty when there is no such ground.
        /// </summary>
        public static List<(int i, int j)> Outline(IPitGround g, Func<int, int, float> everDug, float x, float z, float search)
        {
            var outline = new List<(int i, int j)>();
            if (g == null || everDug == null || !(search > 0f)) return outline;
            bool Pit(int i, int j) => -g.Delta(i, j) > DisturbedDepth && everDug(i, j) > DisturbedDepth;
            float cell = g.CellSize;
            int i0 = Math.Max(0, (int)Math.Floor((x - search - g.MinX) / cell)), i1 = Math.Min(g.SamplesX - 1, (int)Math.Ceiling((x + search - g.MinX) / cell));
            int j0 = Math.Max(0, (int)Math.Floor((z - search - g.MinZ) / cell)), j1 = Math.Min(g.SamplesZ - 1, (int)Math.Ceiling((z + search - g.MinZ) / cell));
            float nearest = search * search;
            int si = -1, sj = -1;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float dx = g.MinX + i * cell - x, dz = g.MinZ + j * cell - z;
                    float d = dx * dx + dz * dz;
                    if (d > nearest || (d == nearest && si >= 0) || !Pit(i, j)) continue;
                    nearest = d;
                    si = i;
                    sj = j;
                }
            }

            if (si < 0) return outline;
            var seen = new HashSet<(int, int)> { (si, sj) };
            var next = new Queue<(int i, int j)>();
            next.Enqueue((si, sj));
            while (next.Count > 0)
            {
                (int i, int j) = next.Dequeue();
                outline.Add((i, j));
                for (int b = -1; b <= 1; b++)
                {
                    for (int a = -1; a <= 1; a++)
                    {
                        int ni = i + a, nj = j + b;
                        if (ni < 0 || nj < 0 || ni >= g.SamplesX || nj >= g.SamplesZ || seen.Contains((ni, nj)) || !Pit(ni, nj)) continue;
                        seen.Add((ni, nj));
                        next.Enqueue((ni, nj));
                    }
                }
            }

            outline.Sort((a, b) => a.j != b.j ? a.j.CompareTo(b.j) : a.i.CompareTo(b.i));
            return outline;
        }

        /// <summary>Whether a quarry or clay pit still works a pit (it must close first): it holds part of its outline, or its premises stand in it.</summary>
        public static bool StillWorked(IPitGround g, IReadOnlyList<(int i, int j)> outline, PitBook book, IEnumerable<Firm> firms)
        {
            if (g == null || outline == null || firms == null) return false;
            foreach (Firm f in firms)
            {
                if (f.State != FirmState.Active || f.Industry == null || !IsOpenPit(f.Industry.Resource)) continue;
                PitSite site = book?.Find(f.Industry.Resource, f.Position);
                float radius = ExtractionReach.SiteRadius(f.FloorAreaM2);
                foreach ((int i, int j) in outline)
                {
                    float x = g.MinX + i * g.CellSize, z = g.MinZ + j * g.CellSize;
                    float dx = x - f.Position.X, dz = z - f.Position.Z;
                    if (site != null ? site.Holds(x, z) : dx * dx + dz * dz <= radius * radius) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// What restoring the pit nearest a point would do and cost. The pit is
        /// its own <see cref="Outline"/>, less what <paramref name="stands"/>
        /// says something stands on (x, z); refused when that leaves nothing.
        /// <see cref="PitRestoration.Fill"/> brings it back to the original
        /// ground; <see cref="PitRestoration.Landscape"/> grades the walls back
        /// to 1:<see cref="RestoredBatter"/> from its edge;
        /// <see cref="PitRestoration.Lake"/> does that only above the water
        /// and lets the pit flood to the water table (<paramref name="waterTableY"/>),
        /// kept <see cref="LakeFreeboard"/> below the lowest ground round it;
        /// refused when the floor is above the table, or when something stands
        /// in the pit. Priced at <see cref="RestorationSetUpCents"/> plus the
        /// earth brought in and the ground planted; free in the editor.
        /// <paramref name="found"/> is the pit's outline when it is known already.
        /// </summary>
        public static PitRestorationPlan PlanRestoration(IPitGround g, Func<int, int, float> everDug, float x, float z, float search, PitRestoration method,
            float waterTableY, bool free = false, Func<float, float, bool> stands = null, List<(int i, int j)> found = null)
        {
            var plan = new PitRestorationPlan { Method = method };
            List<(int i, int j)> outline = found ?? Outline(g, everDug, x, z, search);
            plan.Outline = outline;
            if (outline.Count == 0)
            {
                plan.Refusal = Translations.Mark("There is no pit here.");
                return plan;
            }

            float cell = g.CellSize, area = cell * cell;
            const int margin = 2;
            int minI = int.MaxValue, minJ = int.MaxValue, maxI = 0, maxJ = 0;
            foreach ((int i, int j) in outline)
            {
                minI = Math.Min(minI, i);
                minJ = Math.Min(minJ, j);
                maxI = Math.Max(maxI, i);
                maxJ = Math.Max(maxJ, j);
            }

            plan.MinI = Math.Max(0, minI - margin);
            plan.MinJ = Math.Max(0, minJ - margin);
            plan.MaxI = Math.Min(g.SamplesX - 1, maxI + margin);
            plan.MaxJ = Math.Min(g.SamplesZ - 1, maxJ + margin);

            // One row more all round, so a pit at the map's edge has an edge too.
            int left = plan.MinI - 1, low = plan.MinJ - 1, width = plan.MaxI - left + 2, height = plan.MaxJ - low + 2;
            var outside = new bool[width * height];
            for (int n = 0; n < outside.Length; n++) outside[n] = true;
            foreach ((int i, int j) in outline) outside[(j - low) * width + i - left] = false;
            float[] inside = DistanceField.To(outside, width, height, cell);

            var pit = new List<(int i, int j, float inset, float depth)>();
            float floor = float.PositiveInfinity;
            foreach ((int i, int j) in outline)
            {
                if (stands != null && Occupied(stands, g.MinX + i * cell, g.MinZ + j * cell, cell)) continue;
                float d = -g.Delta(i, j);
                pit.Add((i, j, inside[(j - low) * width + i - left], d));
                float y = g.OriginalY(i, j) - d;
                if (y < floor)
                {
                    floor = y;
                    plan.SeedI = i;
                    plan.SeedJ = j;
                }
            }

            if (pit.Count == 0)
            {
                plan.Refusal = Translations.Mark("Something stands on all of this pit, so it cannot be restored.");
                return plan;
            }

            plan.FloorY = floor;
            if (method == PitRestoration.Lake)
            {
                if (pit.Count < outline.Count)
                {
                    plan.Refusal = Translations.Mark("Something stands in the pit: it cannot be flooded.");
                    return plan;
                }

                // The lowest ground just round the pit.
                float rimLow = float.PositiveInfinity;
                for (int j = plan.MinJ; j <= plan.MaxJ; j++)
                {
                    for (int i = plan.MinI; i <= plan.MaxI; i++)
                    {
                        if (outside[(j - low) * width + i - left] && Beside(outside, width, i - left, j - low)) rimLow = Math.Min(rimLow, g.OriginalY(i, j) + g.Delta(i, j));
                    }
                }

                float level = Math.Min(rimLow - LakeFreeboard, waterTableY);
                if (float.IsNaN(level) || level < floor + MinLakeDepth)
                {
                    plan.Refusal = Translations.Mark("The pit's floor is above the water table: it would not hold a lake.");
                    return plan;
                }

                plan.LakeLevel = level;
            }

            foreach ((int i, int j, float inset, float depth) in pit)
            {
                float next = method == PitRestoration.Fill ? 0f : Math.Min(depth, inset / RestoredBatter);
                if (method == PitRestoration.Lake && g.OriginalY(i, j) - depth < plan.LakeLevel) continue; // under the water: left as dug
                plan.PlantedSquareMetres += area;
                if (next < depth)
                {
                    plan.FillCubicMetres += (depth - next) * area;
                    plan.Changes.Add((i, j, -next));
                }
            }

            plan.CostCents = free
                ? 0
                : RestorationSetUpCents + (long)Math.Round(plan.FillCubicMetres * FillCentsPerCubicMetre)
                  + (long)Math.Round(plan.PlantedSquareMetres * PlantingCentsPerSquareMetre);
            return plan;
        }

        /// <summary>Whether a sample outside the pit touches one inside it.</summary>
        static bool Beside(bool[] outside, int width, int a, int b)
        {
            for (int n = -1; n <= 1; n++)
            {
                for (int m = -1; m <= 1; m++)
                {
                    int at = (b + n) * width + a + m;
                    if (at >= 0 && at < outside.Length && !outside[at]) return true;
                }
            }

            return false;
        }

        /// <summary>Whether something stands on the ground that moves with a sample.</summary>
        static bool Occupied(Func<float, float, bool> stands, float x, float z, float cell)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(cell / 4f));
            for (int b = -steps; b <= steps; b++)
            {
                for (int a = -steps; a <= steps; a++)
                {
                    if (stands(x + a * cell / steps, z + b * cell / steps)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Carries out a plan (<see cref="PlanRestoration"/> with no refusal):
        /// raises the ground and, for a lake, adds a <see cref="WaterBodyKind.Basin"/>
        /// at its level to the play-time water. Returns the lake's body id, or 0.
        /// </summary>
        public static int ApplyRestoration(IPitGround g, PitRestorationPlan plan)
        {
            if (g == null || plan == null || plan.Refusal != null) return 0;
            foreach ((int i, int j, float delta) in plan.Changes) g.SetDelta(i, j, delta);
            if (plan.Changes.Count > 0)
            {
                g.Commit(g.MinX + plan.MinI * g.CellSize, g.MinZ + plan.MinJ * g.CellSize, g.MinX + plan.MaxI * g.CellSize, g.MinZ + plan.MaxJ * g.CellSize);
            }

            if (float.IsNaN(plan.LakeLevel) || g.Water == null) return 0;
            WaterBody body = g.Water.Add(WaterBodyKind.Basin, plan.SeedI, plan.SeedJ, plan.MinI, plan.MinJ, plan.MaxI, plan.MaxJ,
                plan.LakeLevel, plan.LakeLevel);
            return body.Id;
        }
    }
}
