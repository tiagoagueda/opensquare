using System;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    /// <summary>What covers a place on an invented map before anyone builds on it (issue #956). Not saved: worked out again from the seed.</summary>
    public enum LandCoverKind : byte
    {
        /// <summary>The sea, a lake or a river.</summary>
        Water = 0,

        /// <summary>Grassland and meadows: open land, left unplanned.</summary>
        Open = 1,

        Woods = 2,

        /// <summary>Heath and scrub: poor, dry or high ground; desert scrub where it is driest.</summary>
        Heath = 3,

        /// <summary>Marsh, fen and bog by rivers, lakes and low coasts.</summary>
        Wetland = 4,

        /// <summary>Bare rock and scree above the tree line and on cliffs, and young lava.</summary>
        Rock = 5,

        /// <summary>Dune fields inland (issue #961).</summary>
        Sand = 6,

        /// <summary>The crust of a dry pan (issue #961).</summary>
        Salt = 7,
    }

    /// <summary>How wooded an invented map is (issue #956), a New game choice. Stored in <c>map.json</c> by number: never renumber.</summary>
    public enum WoodsAmount
    {
        /// <summary>Bare ground, as every map made before the choice: the plan starts unplanned everywhere.</summary>
        Bare = 0,
        Some = 1,
        Much = 2,
    }

    /// <summary>How much of an invented map's natural land is nature reserves (issue #956), a New game choice. Stored in <c>map.json</c> by number: never renumber.</summary>
    public enum ReserveAmount
    {
        /// <summary>No reserves: every map made before the choice.</summary>
        None = 0,

        /// <summary>A few reserves on the best natural land, away from the town (the default).</summary>
        AFew = 1,

        Many = 2,
    }

    /// <summary>The climate as the land cover reads it: from the map's climate (its station or its own file), never from a region's constants.</summary>
    public readonly struct CoverClimate
    {
        /// <summary>Annual mean and warmest month's mean air temperature at the station, °C; annual precipitation, mm; the station's height, metres.</summary>
        public readonly float MeanTemperature, WarmestMonth, Precipitation, StationHeight;

        public CoverClimate(float meanTemperature, float warmestMonth, float precipitation, float stationHeight)
        {
            MeanTemperature = meanTemperature;
            WarmestMonth = warmestMonth;
            Precipitation = precipitation;
            StationHeight = stationHeight;
        }

        /// <summary>A mild, moist climate (12 °C, 19 °C in the warmest month, 800 mm, at sea level).</summary>
        public static CoverClimate Temperate => new CoverClimate(12f, 19f, 800f, 0f);

        public static CoverClimate From(Sky.Climate climate)
        {
            if (climate == null) return Temperate;
            float warmest = float.MinValue;
            foreach (float t in climate.MeanTemperature) warmest = Math.Max(warmest, t);
            return new CoverClimate(climate.AnnualMeanTemperature, warmest, climate.AnnualPrecipitation, climate.StationHeight);
        }
    }

    /// <summary>
    /// The natural land cover of an invented map (issue #956): woods, heath, grassland, wetland and bare rock, from
    /// the height, the slope, the climate, the soil's fertility, the geology and the distance to water, broken up by
    /// the seed's noise so the outlines follow the ground and never the grid. The thresholds are rules of nature that
    /// hold everywhere (trees need a warmest month of 10 °C, woods need about 250 mm of rain a year); how much of a
    /// map is wooded, heath or desert scrub follows from its climate. Deterministic: integer hashes and plain float
    /// arithmetic, the same on every machine. Unity-free; tested in .NET (<c>LandCoverTests</c>).
    /// </summary>
    public static class LandCover
    {
        /// <summary>
        /// The layer a real map's import writes its land cover in (issue #956): a <see cref="LandCoverKind"/> + 1 a
        /// cell, 0 where the map does not say, with <see cref="Treeless"/> on beaches of pebbles (read it with
        /// <see cref="KindOf"/>). Maps imported before have none.
        /// </summary>
        public const string LayerName = "cover";

        /// <summary>Trees grow where the warmest month's mean reaches this, °C (the tree line).</summary>
        public const float TreeLineWarmestMonth = 10f;

        /// <summary>Under this warmest month's mean, °C, the ground is bare rock and scree.</summary>
        public const float BareRockWarmestMonth = 5f;

        /// <summary>Under this annual precipitation, mm, no woods grow: steppe, desert scrub and rock.</summary>
        public const float WoodsMinPrecipitation = 250f;

        /// <summary>Air cools by this much a metre of height, °C (as <see cref="Sky.Climate.LapseRatePerMetre"/>).</summary>
        const float Lapse = 0.0065f;

        /// <summary>About the share of the land that suits trees which becomes woods, for each amount.</summary>
        public static float WoodsShare(WoodsAmount amount) => amount == WoodsAmount.Much ? 0.6f : amount == WoodsAmount.Some ? 0.3f : 0f;

        /// <summary>The land-use plan's class for a cover (a <c>LandUse</c> byte): woods, heath, wetland, rock, sand and salt are Natural (6); open land and water stay unplanned (0).</summary>
        public static byte PlanClass(LandCoverKind kind) =>
            kind == LandCoverKind.Woods || kind == LandCoverKind.Heath || kind == LandCoverKind.Wetland || kind == LandCoverKind.Rock
            || kind == LandCoverKind.Sand || kind == LandCoverKind.Salt ? (byte)6 : (byte)0;

        /// <summary>
        /// Added to a cover cell whose ground bears no trees (issue #1651). Rock needs it: the rock of cliffs and cold
        /// heights, and what a real map calls bare rock or scree, holds thin stands on its poor soil; fresh lava and a
        /// real map's beaches of pebbles (issue #1652) hold none. Sand never bears trees, with it or without.
        /// </summary>
        public const byte Treeless = 0x80;

        /// <summary>A cover cell of ground that bears no trees: its <see cref="LandCoverKind"/> + 1 and <see cref="Treeless"/>.</summary>
        public static byte TreelessCell(LandCoverKind kind) => (byte)(((byte)kind + 1) | Treeless);

        /// <summary>What a cover cell shows, with or without <see cref="Treeless"/>; the cell must not be 0 (the map does not say).</summary>
        public static LandCoverKind KindOf(byte cell) => (LandCoverKind)((cell & ~Treeless) - 1);

        /// <summary>
        /// The plan's class as trees see it (issue #1628), from the plan and a cell of the map's cover (a real map's
        /// layer, <see cref="LayerName"/>, or an invented map's bare ground, <see cref="LandformField.BareCell"/>):
        /// natural or protected land that is sand, or <see cref="Treeless"/>, counts as unplanned (0), so it holds no
        /// stand of trees, no canopy and nothing green. The plan itself keeps it natural.
        /// </summary>
        public static byte TreePlan(byte plan, byte coverCell) =>
            (plan == 6 || plan == 7) && (coverCell == (byte)LandCoverKind.Sand + 1 || (coverCell & Treeless) != 0) ? (byte)0 : plan;

        /// <summary>
        /// What <see cref="TreePlan(byte, byte, byte)"/> gives for real grassland (issue #1824): prairie, steppe, savanna and
        /// mountain pasture the map shows as open. No land-use class: only trees and green space read it.
        /// </summary>
        public const byte Grassland = 254;

        /// <summary>
        /// <see cref="TreePlan(byte, byte)"/> of land whose class before anyone planned it is known
        /// (<paramref name="originalPlan"/>): land that was natural from the start and that the map's cover shows as
        /// open is <see cref="Grassland"/>, grass with lone trees and no stand (issue #1824). Land the player plans as
        /// natural was not natural before, so it still grows into woods.
        /// </summary>
        public static byte TreePlan(byte plan, byte coverCell, byte originalPlan) =>
            IsWild(plan) && IsWild(originalPlan) && coverCell == (byte)LandCoverKind.Open + 1 ? Grassland : TreePlan(plan, coverCell);

        /// <summary>
        /// The cover cell to write into a map whose changed plan is written as if it had always been so (issue #1824): open
        /// land that was planned natural after the map was made becomes woods, as <see cref="TreePlan(byte, byte, byte)"/>
        /// would otherwise read it as grassland; every other cell stays.
        /// </summary>
        public static byte CoverWithPlanted(byte coverCell, byte plan, byte originalPlan) =>
            coverCell == (byte)LandCoverKind.Open + 1 && IsWild(plan) && !IsWild(originalPlan) ? (byte)((byte)LandCoverKind.Woods + 1) : coverCell;

        /// <summary>Whether a class of the land-use plan is wild land: natural or protected.</summary>
        public static bool IsWild(byte plan) => plan == 6 || plan == 7;

        /// <summary>
        /// Whether natural land at a point of a map (its corner <paramref name="minX"/>, <paramref name="minZ"/> and its
        /// size, metres) is a nature reserve (issue #956): broad patches of the seed's noise about 2 km across, the
        /// strongest few with <see cref="ReserveAmount.AFew"/>, more with <see cref="ReserveAmount.Many"/>, and never
        /// within a third of the map's shorter side and 600 m of its middle, where the town grows. The cover decides
        /// whether the land is natural; this only where among it the reserves lie.
        /// </summary>
        public static bool ReserveAt(float x, float z, uint seed, ReserveAmount amount, float minX, float minZ, float width, float length)
        {
            if (amount == ReserveAmount.None) return false;
            float dx = x - (minX + 0.5f * width), dz = z - (minZ + 0.5f * length);
            float clear = ReserveClearance(width, length);
            float d2 = dx * dx + dz * dz;
            if (d2 < clear * clear) return false;
            float patch = Fbm(x / 1600f, z / 1600f, seed ^ 0x5E5E7A11u, 3) * 0.85f + Value(x / 240f, z / 240f, seed ^ 0x2E5Eu) * 0.15f;
            return patch > (amount == ReserveAmount.Many ? 0.55f : 0.61f);
        }

        /// <summary>How far from a map's middle no reserve lies, metres: a third of its shorter side and 600 m.</summary>
        public static float ReserveClearance(float width, float length) => Math.Min(width, length) / 3f + 600f;

        /// <summary>Hard rock that stands out as outcrops and crags.</summary>
        public static bool IsHardRock(GeologyUnit unit) =>
            unit == GeologyUnit.Granite || unit == GeologyUnit.Schist || unit == GeologyUnit.Volcanic || unit == GeologyUnit.Limestone || unit == GeologyUnit.Sandstone;

        /// <summary>
        /// The cover at a point (<paramref name="x"/>, <paramref name="z"/>, metres) of a map with this seed.
        /// <paramref name="height"/> is the ground above the sea, metres; <paramref name="grade"/> the slope (rise
        /// over run); <paramref name="waterDistance"/> metres to the nearest water; <paramref name="fertility"/> the
        /// natural soil's fertility, 0 to 1; <paramref name="water"/> true where water stands.
        /// </summary>
        public static LandCoverKind At(float x, float z, uint seed, WoodsAmount amount, in CoverClimate climate,
            float height, float grade, float waterDistance, float fertility, GeologyUnit unit, bool water)
        {
            if (water) return LandCoverKind.Water;
            if (amount == WoodsAmount.Bare) return LandCoverKind.Open;

            float above = height - climate.StationHeight;
            float warmest = climate.WarmestMonth - Lapse * above;
            float rain = climate.Precipitation;

            // Broken outlines: a broad noise for the patches, a fine one for their edges.
            float broad = Fbm(x / 420f, z / 420f, seed, 3);
            float fine = Value(x / 70f, z / 70f, seed ^ 0x9E3779B9u);

            // Bare rock: cliffs, the cold heights, crags of hard rock.
            if (grade > 1.0f + 0.3f * fine) return LandCoverKind.Rock;
            if (warmest < BareRockWarmestMonth) return LandCoverKind.Rock;
            if (warmest < TreeLineWarmestMonth && grade > 0.45f) return LandCoverKind.Rock;
            if (IsHardRock(unit) && grade > 0.6f && fine > 0.45f) return LandCoverKind.Rock;

            // Wetland: bog and marsh ground, and the low, flat land beside the water.
            bool wetGround = unit == GeologyUnit.PeatBog || unit == GeologyUnit.CoastalMarsh;
            if (wetGround && grade < 0.05f && rain >= 300f && fine > 0.25f) return LandCoverKind.Wetland;
            if (grade < 0.03f && height < 4f && waterDistance < 30f + 90f * broad && rain >= 300f) return LandCoverKind.Wetland;

            // Above the tree line: alpine heath and grass.
            if (warmest < TreeLineWarmestMonth) return LandCoverKind.Heath;

            // Woods: where the rain allows, more on slopes too steep to farm and along the valleys, less on the best farmland.
            float wet = Clamp01((rain - WoodsMinPrecipitation) / 450f);
            float warmth = Clamp01((warmest - TreeLineWarmestMonth) / 4f);
            float slope = grade > 0.08f ? Clamp01((grade - 0.08f) / 0.3f) : 0f;
            float valley = waterDistance < 300f ? 1f - waterDistance / 300f : 0f;
            float score = broad * 0.75f + fine * 0.25f + 0.2f * slope + 0.1f * valley - 0.15f * Clamp01(fertility - 0.6f) / 0.4f;
            float share = WoodsShare(amount) * wet * warmth;
            if (share > 0.02f && score > 0.5f + 0.3f * (0.45f - share)) return LandCoverKind.Woods; // the patches' noise is about 0.5 ± 0.1

            // Heath and scrub: poor or dry ground, the high moors, and desert scrub where it is driest.
            if (fertility < 0.3f && fine > 0.3f) return LandCoverKind.Heath;
            if (rain < 450f && broad + 0.3f * fine > 0.55f + rain / 1500f) return LandCoverKind.Heath;
            if (warmest < TreeLineWarmestMonth + 3f && fine > 0.4f) return LandCoverKind.Heath;
            return LandCoverKind.Open;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        /// <summary>Value noise, 0 to 1, smooth between integer lattice points hashed with the seed.</summary>
        public static float Value(float x, float z, uint seed)
        {
            float fx0 = (float)Math.Floor(x), fz0 = (float)Math.Floor(z);
            int xi = (int)fx0, zi = (int)fz0;
            float fx = x - fx0, fz = z - fz0;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Hash(xi, zi, seed), b = Hash(xi + 1, zi, seed), c = Hash(xi, zi + 1, seed), d = Hash(xi + 1, zi + 1, seed);
            float top = a + (b - a) * fx, bottom = c + (d - c) * fx;
            return top + (bottom - top) * fz;
        }

        static float Fbm(float x, float z, uint seed, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += Value(x, z, seed + (uint)o * 7919u) * amplitude;
                norm += amplitude;
                amplitude *= 0.5f;
                x *= 2.03f;
                z *= 2.03f;
            }

            return sum / norm;
        }

        static float Hash(int x, int z, uint seed)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)z * 668265263u + seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }
    }

    /// <summary>
    /// The ground as the land cover reads it (issue #956), on a coarse grid made once per map: the height, where
    /// water stands, the slope and how far each place is from water. Sampled with <c>(x, z) → (ground above the
    /// sea, water)</c>; each sample on its own, so threads cannot change the bytes. Unity-free.
    /// </summary>
    public sealed class LandCoverGround
    {
        public readonly int Width, Length;
        public readonly float MinX, MinZ, Cell;
        readonly float[] m_Height, m_Grade, m_Distance;
        readonly bool[] m_Water;

        /// <summary>The grid's spacing for a map: 256 cells across its longer side, at least 16 m.</summary>
        public static float CellFor(float width, float length) => Math.Max(16f, Math.Max(width, length) / 256f);

        public LandCoverGround(float minX, float minZ, float width, float length, Func<float, float, (float height, bool water)> sample, bool parallel = true)
        {
            Cell = CellFor(width, length);
            MinX = minX;
            MinZ = minZ;
            Width = (int)Math.Ceiling(width / Cell) + 1;
            Length = (int)Math.Ceiling(length / Cell) + 1;
            int n = Width * Length, w = Width;
            m_Height = new float[n];
            m_Water = new bool[n];
            float cell = Cell;
            void Row(int j)
            {
                for (int i = 0; i < w; i++)
                {
                    (float h, bool wet) = sample(minX + i * cell, minZ + j * cell);
                    m_Height[j * w + i] = h;
                    m_Water[j * w + i] = wet;
                }
            }

            if (parallel) System.Threading.Tasks.Parallel.For(0, Length, Row);
            else for (int j = 0; j < Length; j++) Row(j);

            m_Grade = new float[n];
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    int l = Math.Max(0, i - 1), r = Math.Min(Width - 1, i + 1), d = Math.Max(0, j - 1), u = Math.Min(Length - 1, j + 1);
                    float gx = (m_Height[j * Width + r] - m_Height[j * Width + l]) / ((r - l) * Cell);
                    float gz = (m_Height[u * Width + i] - m_Height[d * Width + i]) / ((u - d) * Cell);
                    m_Grade[j * Width + i] = (float)Math.Sqrt(gx * gx + gz * gz);
                }
            }

            m_Distance = Distances();
        }

        // Metres from each sample to the nearest water sample: a two-pass chamfer (3-4) in a fixed order.
        float[] Distances()
        {
            int n = Width * Length;
            var d = new int[n];
            const int Far = int.MaxValue / 4;
            for (int c = 0; c < n; c++) d[c] = m_Water[c] ? 0 : Far;
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    int c = j * Width + i;
                    if (i > 0) d[c] = Math.Min(d[c], d[c - 1] + 3);
                    if (j > 0)
                    {
                        d[c] = Math.Min(d[c], d[c - Width] + 3);
                        if (i > 0) d[c] = Math.Min(d[c], d[c - Width - 1] + 4);
                        if (i < Width - 1) d[c] = Math.Min(d[c], d[c - Width + 1] + 4);
                    }
                }
            }

            for (int j = Length - 1; j >= 0; j--)
            {
                for (int i = Width - 1; i >= 0; i--)
                {
                    int c = j * Width + i;
                    if (i < Width - 1) d[c] = Math.Min(d[c], d[c + 1] + 3);
                    if (j < Length - 1)
                    {
                        d[c] = Math.Min(d[c], d[c + Width] + 3);
                        if (i < Width - 1) d[c] = Math.Min(d[c], d[c + Width + 1] + 4);
                        if (i > 0) d[c] = Math.Min(d[c], d[c + Width - 1] + 4);
                    }
                }
            }

            var metres = new float[n];
            for (int c = 0; c < n; c++) metres[c] = d[c] >= Far ? float.MaxValue : d[c] * Cell / 3f;
            return metres;
        }

        float Bilinear(float[] v, float x, float z)
        {
            float gx = (x - MinX) / Cell, gz = (z - MinZ) / Cell;
            gx = gx < 0f ? 0f : gx > Width - 1 ? Width - 1 : gx;
            gz = gz < 0f ? 0f : gz > Length - 1 ? Length - 1 : gz;
            int i = Math.Min((int)gx, Width - 2), j = Math.Min((int)gz, Length - 2);
            float fx = gx - i, fz = gz - j;
            int c = j * Width + i;
            float a = v[c] + (v[c + 1] - v[c]) * fx, b = v[c + Width] + (v[c + Width + 1] - v[c + Width]) * fx;
            return a + (b - a) * fz;
        }

        public float HeightAt(float x, float z) => Bilinear(m_Height, x, z);

        public float GradeAt(float x, float z) => Bilinear(m_Grade, x, z);

        /// <summary>Metres to the nearest water (float.MaxValue on a map with none).</summary>
        public float WaterDistanceAt(float x, float z)
        {
            float d = Bilinear(m_Distance, x, z);
            return d > 1e30f ? float.MaxValue : d;
        }

        /// <summary>Water at the nearest sample.</summary>
        public bool WaterAt(float x, float z)
        {
            int i = (int)Math.Floor((x - MinX) / Cell + 0.5f), j = (int)Math.Floor((z - MinZ) / Cell + 0.5f);
            i = i < 0 ? 0 : i >= Width ? Width - 1 : i;
            j = j < 0 ? 0 : j >= Length ? Length - 1 : j;
            return m_Water[j * Width + i];
        }
    }
}
