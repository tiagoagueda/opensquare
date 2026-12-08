using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The shapes of the invented map layouts (issue #892): where each layout
    /// puts land and water, and where it raises mountains, from the seed, the
    /// water level and the map's size. Unity-free and tested in .NET
    /// (<c>MapLayoutsTests</c>); <see cref="ProceduralHeightSource"/> calls it
    /// from its Burst job, so it uses only arithmetic and square roots on
    /// values, no arrays, and gives the same answer everywhere. Positions are
    /// metres from the map's centre, x east and z north.
    /// </summary>
    public static class MapLayouts
    {
        /// <summary>Far from any shore: what <see cref="Shore"/> gives where a layout has no water.</summary>
        public const float Far = 1e7f;

        /// <summary>The island layout's nominal strait to the mainland's headland, metres: well inside a bridge's reach (500 m).</summary>
        public const float IslandStrait = 200f;

        /// <summary>
        /// Metres to the layout's shore: positive on land, negative in the
        /// water. Only meaningful for a layout other than <see cref="MapLayout.Any"/>.
        /// </summary>
        public static float Shore(in ProceduralSettings s, float width, float length, float x, float z)
        {
            float level = Saturate(s.SeaShare);
            switch (s.Layout)
            {
                // The sea on all four sides is an island: it keeps the headland the road to the outside needs.
                case MapLayout.Coast when CoastSides(s.Sides) == MapSides.All: return IslandShore(s.Seed, level, width, length, x, z);
                case MapLayout.Coast: return CoastShore(s.Seed, CoastSides(s.Sides), level, width, length, x, z);
                case MapLayout.Island: return IslandShore(s.Seed, level, width, length, x, z);
                case MapLayout.Peninsula: return PeninsulaShore(s.Seed, level, width, length, x, z);
                case MapLayout.Bay: return BayShore(s.Seed, level, width, length, x, z);
                case MapLayout.Lake: return LakeShore(s.Seed, level, width, length, x, z);
                case MapLayout.River: return RiverShore(s.Seed, level, width, length, x, z, RiverWidth(level, width, length, s.Seed));
                case MapLayout.Valley: return RiverShore(s.Seed, level, width, length, x, z, level * 0.05f * Cross(Axis(s.Seed), width, length));
                case MapLayout.Inland:
                case MapLayout.Mountains: return Ponds(s.Seed, level, width, length, x, z);
                default: return Far;
            }
        }

        /// <summary>0 to 1: how much the layout raises mountains here (mountain sides, a valley's ridges); 0 for the others.</summary>
        public static float Ridge(in ProceduralSettings s, float width, float length, float x, float z)
        {
            switch (s.Layout)
            {
                case MapLayout.Mountains:
                {
                    MapSides sides = MountainSides(s.Sides);
                    float ridge = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        MapSides side = (MapSides)(1 << k);
                        if ((sides & side) == 0) continue;
                        float extent = Extent(side, width, length), cross = Cross(side, width, length);
                        float band = 0.35f * extent;
                        float wob = Wiggle(s.Seed ^ (0x51DEu + (uint)k), Along(side, x, z) / (0.2f * cross)) * 0.3f * band;
                        ridge = Max(ridge, SmoothStep(band, 0.1f * band, Inward(side, width, length, x, z) - wob));
                    }

                    return ridge;
                }

                case MapLayout.Valley:
                {
                    MapSides axis = Axis(s.Seed);
                    float cross = Cross(axis, width, length);
                    float b = RiverDistance(s.Seed, axis, width, length, x, z);
                    return SmoothStep(0.12f * cross, 0.45f * cross, b);
                }

                default:
                    return 0f;
            }
        }

        /// <summary>Whether a layout brings its own mountains (<see cref="Ridge"/>) instead of the noise's.</summary>
        public static bool HasRidges(MapLayout layout) => layout == MapLayout.Mountains || layout == MapLayout.Valley;

        /// <summary>Whether a layout uses the chosen sides.</summary>
        public static bool UsesSides(MapLayout layout) => layout == MapLayout.Coast || layout == MapLayout.Mountains;

        /// <summary>The sides a coast runs along: the chosen ones, or the south.</summary>
        public static MapSides CoastSides(MapSides chosen) => (chosen & MapSides.All) != 0 ? chosen & MapSides.All : MapSides.South;

        /// <summary>The sides mountains rise along: the chosen ones, or the north.</summary>
        public static MapSides MountainSides(MapSides chosen) => (chosen & MapSides.All) != 0 ? chosen & MapSides.All : MapSides.North;

        /// <summary>The side the seed picks for a layout with one direction (the island's mainland, the peninsula's root, the bay's mouth).</summary>
        public static MapSides SeedSide(uint seed, uint salt) => (MapSides)(1 << (int)(Hash(seed, (int)salt, 0x5EED) & 3u));

        /// <summary>A river's or a valley's direction: <see cref="MapSides.North"/> for one running north to south, <see cref="MapSides.East"/> for east to west.</summary>
        public static MapSides Axis(uint seed) => (Hash(seed, 0xA815, 7) & 1u) == 0 ? MapSides.North : MapSides.East;

        /// <summary>The island's mainland side.</summary>
        public static MapSides IslandMainland(uint seed) => SeedSide(seed, 0x15A1);

        /// <summary>The side the peninsula grows from.</summary>
        public static MapSides PeninsulaRoot(uint seed) => SeedSide(seed, 0x9E71);

        /// <summary>The side the bay opens to the sea.</summary>
        public static MapSides BayMouth(uint seed) => SeedSide(seed, 0xB4A7);

        /// <summary>The width of the river layout's river, metres.</summary>
        public static float RiverWidth(float level, float width, float length, uint seed) =>
            Clamp(Lerp(0.01f, 0.06f, level) * Cross(Axis(seed), width, length), 40f, 2000f);

        // ---------- The layouts ----------

        static float CoastShore(uint seed, MapSides sides, float level, float width, float length, float x, float z)
        {
            float shore = Far;
            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if ((sides & side) == 0) continue;
                bool both = (sides & Opposite(side)) != 0;
                float w = Lerp(0.05f, 0.45f, level) * (both ? 0.5f : 1f) * Extent(side, width, length);
                float wob = Wiggle(seed ^ (0xC0A5u + (uint)k), Along(side, x, z) / (0.2f * Cross(side, width, length))) * 0.4f * w;
                shore = Min(shore, Inward(side, width, length, x, z) - w - wob);
            }

            return shore;
        }

        static float IslandShore(uint seed, float level, float width, float length, float x, float z)
        {
            MapSides main = IslandMainland(seed);
            float ha = Extent(main, width, length) * 0.5f, hb = Cross(main, width, length) * 0.5f;
            float a = ha - Inward(main, width, length, x, z); // towards the mainland, 0 in the middle
            float b = CrossCoord(main, x, z);

            // The mainland: a headland at the middle of its edge, deep and wide enough for the road's coarse search.
            float cell = Max(100f, Max(width, length) / 256f);
            float m = Min(Max(3f * cell, 0.08f * ha), 0.3f * ha);
            float c = Min(Max(3f * cell, 0.2f * hb), 0.45f * hb);
            float g = Min(IslandStrait, 0.1f * ha);
            float head = Fbm1(seed ^ 0x4EADu, b / (0.5f * c));
            float headland = Min(a - (ha - m) + 0.5f * g * Max(0f, head), c - Abs(b));

            // The island: an ellipse from the strait to open water, its shore varied by the seed except facing the mainland.
            float open = Lerp(0.2f, 0.55f, level);
            float aNear = ha - m - g, aFar = -ha + open * ha;
            float ra = 0.5f * (aNear - aFar), rb = hb * (1f - open);
            float da = (a - 0.5f * (aNear + aFar)) / ra, db = b / rb;
            float rho = (float)Math.Sqrt(da * da + db * db);
            float facing = rho > 1e-4f ? da / rho : 0f;
            float taper = Saturate((0.9f - facing) * 2f);
            float wob = rho > 1e-4f ? Wiggle2(seed ^ 0x15ADu, 3f * da / rho, 3f * db / rho) * 0.2f * taper : 0f;
            float island = (1f + wob - rho) * Min(ra, rb);
            return Max(island, headland);
        }

        static float PeninsulaShore(uint seed, float level, float width, float length, float x, float z)
        {
            MapSides root = PeninsulaRoot(seed);
            float e = Extent(root, width, length), c = Cross(root, width, length);
            float a = Inward(root, width, length, x, z), b = CrossCoord(root, x, z);
            float hw = Lerp(0.3f, 0.12f, level) * c * (1f + 0.5f * Saturate(1f - a / (0.35f * e)));
            hw *= 1f + 0.35f * Wiggle(seed ^ 0x9E7Au, a / (0.2f * e));
            float tip = Lerp(0.85f, 0.6f, level) * e;
            float tongue = hw - (float)Math.Sqrt(b * b + Sq(Max(0f, a - (tip - hw))));
            float baseDepth = Lerp(0.15f, 0.06f, level) * e;
            float mainland = baseDepth * (1f + 0.3f * Wiggle(seed ^ 0x9E7Bu, b / (0.2f * c))) - a;
            return Max(tongue, mainland);
        }

        static float BayShore(uint seed, float level, float width, float length, float x, float z)
        {
            MapSides mouth = BayMouth(seed);
            float e = Extent(mouth, width, length), c = Cross(mouth, width, length);
            float a = Inward(mouth, width, length, x, z), b = CrossCoord(mouth, x, z);
            float band = Lerp(0.04f, 0.12f, level) * e * (1f + 0.3f * Wiggle(seed ^ 0xB4A8u, b / (0.2f * c)));
            float depth = Lerp(0.4f, 0.65f, level) * e;
            float hw = Lerp(0.16f, 0.3f, level) * c * (1f + 0.3f * Wiggle(seed ^ 0xB4A9u, a / (0.2f * e)));
            float basin = hw - (float)Math.Sqrt(b * b + Sq(Max(0f, a - (depth - hw))));
            return -Max(band - a, basin);
        }

        static float LakeShore(uint seed, float level, float width, float length, float x, float z)
        {
            float f = Lerp(0.1f, 0.26f, level);
            float rx = f * width, rz = f * length;
            float cx = 0.08f * width * Rand(seed, 0x1A4E, 1), cz = 0.08f * length * Rand(seed, 0x1A4E, 2);
            float dx = (x - cx) / rx, dz = (z - cz) / rz;
            float rho = (float)Math.Sqrt(dx * dx + dz * dz);
            float wob = rho > 1e-4f ? Wiggle2(seed ^ 0x1A4Fu, 3f * dx / rho, 3f * dz / rho) * 0.25f : 0f;
            return (rho - 1f - wob) * Min(rx, rz);
        }

        static float RiverShore(uint seed, float level, float width, float length, float x, float z, float riverWidth)
        {
            if (riverWidth <= 0f) return Ponds(seed, 0f, width, length, x, z);
            return RiverDistance(seed, Axis(seed), width, length, x, z) - 0.5f * riverWidth;
        }

        // Metres from the river's middle line, measured square to it.
        static float RiverDistance(uint seed, MapSides axis, float width, float length, float x, float z)
        {
            float e = Extent(axis, width, length), c = Cross(axis, width, length);
            float a = Inward(axis, width, length, x, z), h = 0.01f * e;
            float slope = (RiverCentre(seed, e, c, a + h) - RiverCentre(seed, e, c, a - h)) / (2f * h);
            return Abs(CrossCoord(axis, x, z) - RiverCentre(seed, e, c, a)) / (float)Math.Sqrt(1f + slope * slope);
        }

        // The middle line of a river along the axis (north to south, or east to west), at a metres along it: a
        // meander the seed draws, within a fifth of the map's width of the middle.
        static float RiverCentre(uint seed, float extent, float cross, float a) =>
            Wiggle(seed ^ 0x7177u, a / (0.5f * extent)) * 0.2f * cross;

        // Land on every side; the water level makes lakes in the hollows, none within a tenth of the shorter side of
        // an edge. Dry ground always leads from the middle to the middle of one edge (the seed's), so the town has a
        // way out however high the water.
        static float Ponds(uint seed, float level, float width, float length, float x, float z)
        {
            if (level <= 0f) return Far;
            float side = Min(width, length);
            float f = 0.18f * side;
            float n = Fbm2(seed ^ 0x90DDu, x / f, z / f);
            float lakes = (n - Lerp(-0.7f, 0f, level)) * f;
            float edge = Min(0.5f * width - Abs(x), 0.5f * length - Abs(z));

            MapSides way = SeedSide(seed, 0xC022);
            float e = Extent(way, width, length), c = Cross(way, width, length);
            float a = Inward(way, width, length, x, z);
            float b = CrossCoord(way, x, z) - Fbm1(seed ^ 0xC023u, a / (0.3f * e)) * 0.05f * c;
            float half = Max(150f, 0.02f * side);
            float corridor = a <= 0.5f * e ? half - Abs(b) : 2f * half - (float)Math.Sqrt(x * x + z * z);
            return Max(Max(lakes, 0.1f * side - edge), corridor);
        }

        // ---------- Sides ----------

        static MapSides Opposite(MapSides side) => side switch
        {
            MapSides.North => MapSides.South,
            MapSides.South => MapSides.North,
            MapSides.East => MapSides.West,
            _ => MapSides.East,
        };

        // Metres from the side's edge into the map.
        static float Inward(MapSides side, float width, float length, float x, float z) => side switch
        {
            MapSides.North => 0.5f * length - z,
            MapSides.South => z + 0.5f * length,
            MapSides.East => 0.5f * width - x,
            _ => x + 0.5f * width,
        };

        // The map's extent across the side's edge (inwards), and along it.
        static float Extent(MapSides side, float width, float length) => side == MapSides.North || side == MapSides.South ? length : width;

        static float Cross(MapSides side, float width, float length) => side == MapSides.North || side == MapSides.South ? width : length;

        // The position along the side's edge, and across it from the middle.
        static float Along(MapSides side, float x, float z) => side == MapSides.North || side == MapSides.South ? x : z;

        static float CrossCoord(MapSides side, float x, float z) => Along(side, x, z);

        // ---------- Arithmetic and noise ----------

        static float Min(float a, float b) => a < b ? a : b;

        static float Max(float a, float b) => a > b ? a : b;

        static float Abs(float v) => v < 0f ? -v : v;

        static float Saturate(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        static float Sq(float v) => v * v;

        static float SmoothStep(float from, float to, float v)
        {
            float t = Saturate((v - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static int FloorToInt(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }

        static uint Hash(uint seed, int i, int j)
        {
            uint h = seed * 0x9E3779B1u ^ (uint)i * 0x85EBCA77u ^ (uint)j * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }

        // -1 to 1.
        static float Rand(uint seed, int i, int j) => (Hash(seed, i, j) >> 8) * (2f / 16777216f) - 1f;

        static float Value2(uint seed, float x, float z)
        {
            int i = FloorToInt(x), j = FloorToInt(z);
            float tx = x - i, tz = z - j;
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);
            float a = Lerp(Rand(seed, i, j), Rand(seed, i + 1, j), tx);
            float b = Lerp(Rand(seed, i, j + 1), Rand(seed, i + 1, j + 1), tx);
            return Lerp(a, b, tz);
        }

        // Value noise in octaves, -1 to 1.
        static float Fbm2(uint seed, float x, float z)
        {
            float sum = 0f, amplitude = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += Value2(seed + (uint)o * 0x632BE5ABu, x, z) * amplitude;
                norm += amplitude;
                x = x * 2.03f + 17.17f;
                z = z * 2.03f + 31.31f;
                amplitude *= 0.5f;
            }

            return sum / norm;
        }

        static float Fbm1(uint seed, float t) => Fbm2(seed, t, 0.37f);

        // Value noise stretched to fill -1 to 1, for shores that bend more than plain octaves would.
        static float Wiggle(uint seed, float t) => Clamp(2f * Fbm1(seed, t), -1f, 1f);

        static float Wiggle2(uint seed, float x, float z) => Clamp(2f * Fbm2(seed, x, z), -1f, 1f);
    }
}
