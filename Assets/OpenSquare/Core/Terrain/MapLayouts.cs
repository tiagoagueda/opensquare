using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>How a river of an invented map ends (<see cref="MapLayouts.RiverPaths"/>).</summary>
    public enum RiverEnd
    {
        /// <summary>It runs from its side to the sea.</summary>
        Sea,

        /// <summary>It runs from its side into the lake in the middle.</summary>
        Lake,

        /// <summary>It runs from its side to where the rivers meet; one of them then leaves the map (the lowest).</summary>
        Confluence,

        /// <summary>It rises inland and leaves the map by its side.</summary>
        Spring,
    }

    /// <summary>The middle line of one river of an invented map, from its side's edge to where it ends, or for a spring from its source to the edge.</summary>
    public sealed class RiverPath
    {
        public MapSides Side;
        public RiverEnd End;
        public float[] X, Z;

        public int Count => X.Length;
    }

    /// <summary>
    /// The shapes of invented maps laid out by side (issue #892): what each side
    /// of the map becomes (sea, land, a river, mountains) and whether there is a
    /// lake in the middle; where that puts land and water, where mountains rise
    /// and where the rivers run. The seed varies the shapes (shores, ridges,
    /// meanders) but never the directions, which are the player's. Unity-free
    /// and tested in .NET (<c>MapLayoutsTests</c>); <see cref="Shore"/> and
    /// <see cref="Ridge"/> run in <see cref="ProceduralHeightSource"/>'s Burst
    /// job, so they use only arithmetic and square roots. Positions are metres
    /// from the map's centre, x east and z north.
    /// </summary>
    public static class MapLayouts
    {
        /// <summary>Far from any shore: what <see cref="Shore"/> gives where there is no sea or lake.</summary>
        public const float Far = 1e7f;

        /// <summary>The island's strait to the mainland's headland, metres: well inside a bridge's reach (500 m).</summary>
        public const float IslandStrait = 200f;

        /// <summary>The island's headland is on the south edge: with the sea on every side, there is no other side to choose.</summary>
        public const MapSides IslandMainland = MapSides.South;

        /// <summary>
        /// Metres to the shore of the sea, the lake or a pond: positive on land,
        /// negative in the water. Rivers are not shores: see <see cref="RiverPaths"/>.
        /// Only meaningful with <see cref="MapLayout.Sides"/>.
        /// </summary>
        public static float Shore(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides) return Far;
            float level = Saturate(s.SeaShare);
            MapSides sea = SidesOf(s, SideKind.Sea);
            float shore = Far;
            // The sea on all four sides is an island, with the headland the road to the outside needs.
            if (sea == MapSides.All) shore = IslandShore(s.Seed, level, width, length, x, z);
            else if (sea != MapSides.None) shore = CoastShore(s.Seed, sea, level, width, length, x, z);

            if (s.Middle == MiddleKind.Lake) shore = Min(shore, LakeShore(s.Seed, level, width, length, x, z));
            else if (sea == MapSides.None)
            {
                // Ponds lie in the lowland, never up in the mountains.
                shore = Max(Ponds(s.Seed, level, width, length, x, z, CorridorSide(s)), (Ridge(s, width, length, x, z) - 0.05f) * 1000f);
            }

            return shore;
        }

        /// <summary>0 to 1: how much the mountain sides raise the ground here.</summary>
        public static float Ridge(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides) return 0f;
            float ridge = 0f;
            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if (s.Side(side) != SideKind.Mountains) continue;
                float extent = Extent(side, width, length), cross = Cross(side, width, length);
                float band = 0.35f * extent;
                float wob = Wiggle(s.Seed ^ (0x51DEu + (uint)k), Along(side, x, z) / (0.2f * cross)) * 0.3f * band;
                ridge = Max(ridge, SmoothStep(band, 0.1f * band, Inward(side, width, length, x, z) - wob));
            }

            return ridge;
        }

        /// <summary>Whether the layout brings its own mountains (<see cref="Ridge"/>) instead of the noise's.</summary>
        public static bool HasRidges(in ProceduralSettings s) => s.Layout == MapLayout.Sides && SidesOf(s, SideKind.Mountains) != MapSides.None;

        /// <summary>The sides that are of one kind.</summary>
        public static MapSides SidesOf(in ProceduralSettings s, SideKind kind)
        {
            MapSides sides = MapSides.None;
            if (s.North == kind) sides |= MapSides.North;
            if (s.East == kind) sides |= MapSides.East;
            if (s.South == kind) sides |= MapSides.South;
            if (s.West == kind) sides |= MapSides.West;
            return sides;
        }

        /// <summary>The width of the rivers, metres, from the water level.</summary>
        public static float RiverWidth(float level) => Lerp(30f, 200f, Saturate(level));

        /// <summary>The depth of the rivers, metres, from the water level.</summary>
        public static float RiverDepth(float level) => Lerp(2f, 5f, Saturate(level));

        // ---------- Rivers ----------

        /// <summary>
        /// The rivers of the river sides. Each starts at its side's edge and runs,
        /// meandering, to the sea (the opposite side if that is sea, else a
        /// neighbouring sea side), else into the lake, else to where the rivers
        /// meet near the middle; a lone river side with nowhere to go is a river
        /// that rises inland and leaves by that side. Empty when there is no
        /// river side.
        /// </summary>
        public static List<RiverPath> RiverPaths(in ProceduralSettings s, float width, float length)
        {
            var paths = new List<RiverPath>();
            if (s.Layout != MapLayout.Sides) return paths;
            MapSides rivers = SidesOf(s, SideKind.River), sea = SidesOf(s, SideKind.Sea);
            if (rivers == MapSides.None) return paths;
            int count = 0;
            for (int k = 0; k < 4; k++) if ((rivers & (MapSides)(1 << k)) != 0) count++;

            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if ((rivers & side) == 0) continue;
                (float ax, float az) = EdgePoint(s.Seed, side, width, length);
                float bx, bz;
                RiverEnd end;
                if (sea != MapSides.None)
                {
                    (bx, bz) = EdgePoint(s.Seed, SeaTarget(side, sea), width, length);
                    end = RiverEnd.Sea;
                }
                else if (s.Middle == MiddleKind.Lake)
                {
                    (bx, bz) = LakeCentre(s.Seed, width, length);
                    end = RiverEnd.Lake;
                }
                else if (count > 1)
                {
                    (bx, bz) = Confluence(s.Seed, width, length);
                    end = RiverEnd.Confluence;
                }
                else
                {
                    // A spring inland, 60 % of the way across: the river runs from it out by its side.
                    float inward = 0.6f * Extent(side, width, length);
                    (bx, bz) = (ax, az);
                    (ax, az) = Step(side, ax, az, inward);
                    end = RiverEnd.Spring;
                }

                (float[] xs, float[] zs) = Meander(s.Seed ^ (0x7177u + (uint)k), ax, az, bx, bz, width, length);
                paths.Add(new RiverPath { Side = side, End = end, X = xs, Z = zs });
            }

            return paths;
        }

        /// <summary>Metres from (x, z) to the nearest river's middle line; <see cref="Far"/> when there is none.</summary>
        public static float RiverDistance(List<RiverPath> paths, float x, float z)
        {
            float best = Far * Far;
            foreach (RiverPath path in paths)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    best = Min(best, SegmentDistanceSq(x, z, path.X[i - 1], path.Z[i - 1], path.X[i], path.Z[i]));
                }
            }

            return (float)Math.Sqrt(best);
        }

        /// <summary>The square of the distance from (x, z) to the segment a-b.</summary>
        public static float SegmentDistanceSq(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float t = Saturate(((x - ax) * dx + (z - az) * dz) / Max(dx * dx + dz * dz, 1e-6f));
            float px = ax + dx * t - x, pz = az + dz * t - z;
            return px * px + pz * pz;
        }

        // Where a river meets its side: the middle of the edge, moved along it by the seed.
        static (float x, float z) EdgePoint(uint seed, MapSides side, float width, float length)
        {
            float along = Wiggle(seed ^ (0xED6Eu + (uint)side), 0.5f) * 0.15f * Cross(side, width, length);
            return side switch
            {
                MapSides.North => (along, 0.5f * length),
                MapSides.South => (along, -0.5f * length),
                MapSides.East => (0.5f * width, along),
                _ => (-0.5f * width, along),
            };
        }

        // A point moved inwards from a side.
        static (float x, float z) Step(MapSides side, float x, float z, float inward) => side switch
        {
            MapSides.North => (x, z - inward),
            MapSides.South => (x, z + inward),
            MapSides.East => (x - inward, z),
            _ => (x + inward, z),
        };

        // The sea side a river from this side runs to: across if that is sea, else the next sea side clockwise, else anticlockwise.
        static MapSides SeaTarget(MapSides side, MapSides sea)
        {
            if ((sea & Opposite(side)) != 0) return Opposite(side);
            if ((sea & Next(side)) != 0) return Next(side);
            if ((sea & Next(Opposite(side))) != 0) return Next(Opposite(side));
            return side; // not reached: the river's own side is not sea
        }

        static MapSides Next(MapSides side) => side switch
        {
            MapSides.North => MapSides.East,
            MapSides.East => MapSides.South,
            MapSides.South => MapSides.West,
            _ => MapSides.North,
        };

        /// <summary>Where the rivers meet when they have no sea or lake to run to: near the middle.</summary>
        public static (float x, float z) Confluence(uint seed, float width, float length) =>
            (0.08f * width * Rand(seed, 0xC0F1, 1), 0.08f * length * Rand(seed, 0xC0F1, 2));

        // The lake's middle.
        static (float x, float z) LakeCentre(uint seed, float width, float length) =>
            (0.05f * width * Rand(seed, 0x1A4E, 1), 0.05f * length * Rand(seed, 0x1A4E, 2));

        // A meandering line from a to b: points about every 40 m or less, swinging up to a tenth of its length to either
        // side, none in the middle of its ends, and kept on the map.
        static (float[] x, float[] z) Meander(uint seed, float ax, float az, float bx, float bz, float width, float length)
        {
            float dx = bx - ax, dz = bz - az;
            float len = Max((float)Math.Sqrt(dx * dx + dz * dz), 1f);
            int n = (int)(len / Max(40f, len / 150f)) + 1;
            if (n < 8) n = 8;
            float nx = -dz / len, nz = dx / len;
            var xs = new float[n + 1];
            var zs = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float off = Wiggle(seed, t * 4f) * 0.1f * len * 4f * t * (1f - t);
                xs[i] = Clamp(ax + dx * t + nx * off, -0.5f * width, 0.5f * width);
                zs[i] = Clamp(az + dz * t + nz * off, -0.5f * length, 0.5f * length);
            }

            return (xs, zs);
        }

        // ---------- The shapes ----------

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
            MapSides main = IslandMainland;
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

        static float LakeShore(uint seed, float level, float width, float length, float x, float z)
        {
            float f = Lerp(0.08f, 0.2f, level);
            float rx = f * width, rz = f * length;
            (float cx, float cz) = LakeCentre(seed, width, length);
            float dx = (x - cx) / rx, dz = (z - cz) / rz;
            float rho = (float)Math.Sqrt(dx * dx + dz * dz);
            float wob = rho > 1e-4f ? Wiggle2(seed ^ 0x1A4Fu, 3f * dx / rho, 3f * dz / rho) * 0.25f : 0f;
            return (rho - 1f - wob) * Min(rx, rz);
        }

        // The side the ponds leave a dry way to: the first that is not mountains, south first.
        static MapSides CorridorSide(in ProceduralSettings s)
        {
            if (s.South != SideKind.Mountains) return MapSides.South;
            if (s.East != SideKind.Mountains) return MapSides.East;
            if (s.North != SideKind.Mountains) return MapSides.North;
            if (s.West != SideKind.Mountains) return MapSides.West;
            return MapSides.South;
        }

        // Land with no sea: the water level makes ponds in the hollows, none within a tenth of the shorter side of an
        // edge. Dry ground always leads from the middle to the middle of one edge, so the town has a way out however
        // high the water.
        static float Ponds(uint seed, float level, float width, float length, float x, float z, MapSides way)
        {
            if (level <= 0f) return Far;
            float side = Min(width, length);
            float f = 0.18f * side;
            float n = Fbm2(seed ^ 0x90DDu, x / f, z / f);
            float lakes = (n - Lerp(-0.7f, 0f, level)) * f;
            float edge = Min(0.5f * width - Abs(x), 0.5f * length - Abs(z));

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
