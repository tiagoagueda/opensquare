using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>One ground stamp: a picture laid flat on the ground or a road.</summary>
    public sealed class SurfaceStamp
    {
        /// <summary>Its key in saves and commands: "stamp.manhole". Never changes.</summary>
        public string Key;

        /// <summary>Its name, marked for translation, and its Lucide pictogram.</summary>
        public string Name;
        public string Icon;

        /// <summary>Width and length at scale 1, metres.</summary>
        public float2 Size = new float2(1f, 1f);
        public long CostCents;

        /// <summary>How much it shines, 0 to 1 (a puddle).</summary>
        public float Gloss;

        /// <summary>Whether the stamp tool offers it.</summary>
        public bool Offered = true;

        /// <summary>Its colour (red, green, blue, opacity) at x and y from -1 to 1, y towards its top. Always the same for the same place.</summary>
        public Func<float, float, float4> Paint;
    }

    /// <summary>
    /// The ground stamps, each drawn by code (#702). More register the same way; all are put in
    /// one picture (<see cref="Atlas"/>), so a chunk's stamps draw in one go.
    /// </summary>
    public static class SurfaceStamps
    {
        public const string Manhole = "stamp.manhole", Drain = "stamp.drain", Crack = "stamp.crack", Oil = "stamp.oil",
            Puddle = "stamp.puddle", Leaves = "stamp.leaves", WornGrass = "stamp.worn-grass", Tyres = "stamp.tyres";

        /// <summary>Side of a stamp's tile in the atlas, pixels.</summary>
        public const int TilePixels = 128;

        /// <summary>See-through rim of a tile, pixels, so neighbours do not bleed in from afar.</summary>
        public const int Margin = 6;

        static readonly List<SurfaceStamp> s_All = new List<SurfaceStamp>();
        static readonly Dictionary<string, int> s_ByKey = new Dictionary<string, int>();

        static SurfaceStamps()
        {
            // TRANSLATORS: A ground stamp (#702): a round iron cover over a sewer. Short text: keep the translation short too
            Add(Manhole, Translations.Mark("Manhole cover"), "circle-dot", new float2(0.75f, 0.75f), 25_000, 0.35f, PaintManhole);
            // TRANSLATORS: A ground stamp (#702): an iron grate rainwater runs into. Short text: keep the translation short too
            Add(Drain, Translations.Mark("Drain grate"), "rows-3", new float2(0.6f, 0.45f), 20_000, 0.35f, PaintDrain);
            // TRANSLATORS: A ground stamp (#702): cracks in the paving. Short text: keep the translation short too
            Add(Crack, Translations.Mark("Cracks"), "zap", new float2(2.5f, 2.5f), 0, 0f, PaintCrack);
            // TRANSLATORS: A ground stamp (#702). Short text: keep the translation short too
            Add(Oil, Translations.Mark("Oil stain"), "droplet", new float2(1.4f, 1.4f), 0, 0.5f, PaintOil);
            // TRANSLATORS: A ground stamp (#702). Short text: keep the translation short too
            Add(Puddle, Translations.Mark("Puddle"), "droplets", new float2(2.4f, 1.8f), 0, 0.95f, PaintPuddle);
            // TRANSLATORS: A ground stamp (#702). Short text: keep the translation short too
            Add(Leaves, Translations.Mark("Fallen leaves"), "leaf", new float2(3f, 3f), 0, 0f, PaintLeaves);
            // TRANSLATORS: A ground stamp (#702): grass worn to bare earth. Short text: keep the translation short too
            Add(WornGrass, Translations.Mark("Worn grass"), "footprints", new float2(3f, 3f), 0, 0f, PaintWornGrass);
            // TRANSLATORS: A ground stamp (#702): black marks of braking tyres. Short text: keep the translation short too
            Add(Tyres, Translations.Mark("Tyre marks"), "car", new float2(2f, 6f), 0, 0.1f, PaintTyres);
        }

        static void Add(string key, [Localised] string name, string icon, float2 size, long cost, float gloss, Func<float, float, float4> paint) =>
            Register(new SurfaceStamp { Key = key, Name = name, Icon = icon, Size = size, CostCents = cost, Gloss = gloss, Paint = paint });

        /// <summary>In the order the tool offers them, and of their tiles in the atlas.</summary>
        public static IReadOnlyList<SurfaceStamp> All => s_All;

        /// <summary>Goes up when a stamp is registered, so the atlas is drawn again.</summary>
        public static int Version { get; private set; }

        public static void Register(SurfaceStamp stamp)
        {
            if (string.IsNullOrEmpty(stamp?.Key) || stamp.Paint == null) throw new ArgumentException("A stamp needs a key and a painter.", nameof(stamp));
            Version++;
            if (s_ByKey.TryGetValue(stamp.Key, out int at))
            {
                s_All[at] = stamp;
                return;
            }

            s_ByKey[stamp.Key] = s_All.Count;
            s_All.Add(stamp);
        }

        public static SurfaceStamp Of(string key) => key != null && s_ByKey.TryGetValue(key, out int at) ? s_All[at] : null;

        /// <summary>Tiles along one side of the atlas: a power of two, so the picture is one too.</summary>
        public static int TilesAcross
        {
            get
            {
                int side = 1;
                while (side * side < s_All.Count) side *= 2;
                return side;
            }
        }

        /// <summary>A stamp's tile in the atlas (min u, min v, max u, max v); false when there is no such stamp.</summary>
        public static bool TryTile(string key, out float4 uv)
        {
            uv = default;
            if (key == null || !s_ByKey.TryGetValue(key, out int at)) return false;
            int across = TilesAcross;
            float side = 1f / across;
            uv = new float4(at % across * side, at / across * side, (at % across + 1) * side, (at / across + 1) * side);
            return true;
        }

        /// <summary>One stamp's pixels: red, green, blue and opacity a byte each, rows from the bottom up.</summary>
        public static byte[] Pixels(SurfaceStamp stamp, int size = TilePixels)
        {
            var pixels = new byte[size * size * 4];
            float inner = size - 2f * Margin * size / TilePixels;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Four samples a pixel, mixed by opacity so a clear one does not darken the edge.
                    float3 sum = default, any = default;
                    float seen = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        float px = (x + 0.25f + 0.5f * (s & 1) - size * 0.5f) / (inner * 0.5f);
                        float py = (y + 0.25f + 0.5f * (s >> 1) - size * 0.5f) / (inner * 0.5f);
                        float4 c = stamp.Paint(math.clamp(px, -1f, 1f), math.clamp(py, -1f, 1f));
                        if (math.abs(px) > 1f || math.abs(py) > 1f) c.w = 0f;
                        sum += new float3(c.x, c.y, c.z) * c.w;
                        any += new float3(c.x, c.y, c.z) * 0.25f;
                        seen += c.w;
                    }

                    int i = (y * size + x) * 4;
                    float3 colour = seen > 1e-4f ? sum / seen : any;
                    pixels[i] = Byte(colour.x);
                    pixels[i + 1] = Byte(colour.y);
                    pixels[i + 2] = Byte(colour.z);
                    pixels[i + 3] = Byte(seen * 0.25f);
                }
            }

            return pixels;
        }

        /// <summary>Every stamp in one square picture of <see cref="TilesAcross"/> tiles a side.</summary>
        public static byte[] Atlas(out int side)
        {
            int across = TilesAcross;
            side = across * TilePixels;
            var atlas = new byte[side * side * 4];
            for (int k = 0; k < s_All.Count; k++)
            {
                byte[] tile = Pixels(s_All[k]);
                for (int y = 0; y < TilePixels; y++)
                {
                    int to = ((k / across * TilePixels + y) * side + k % across * TilePixels) * 4;
                    Buffer.BlockCopy(tile, y * TilePixels * 4, atlas, to, TilePixels * 4);
                }
            }

            return atlas;
        }

        static byte Byte(float v) => (byte)math.clamp((int)math.round(v * 255f), 0, 255);

        // ----- the painters -----

        static float Hash(int x, int y, uint seed)
        {
            uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + seed * 2246822519u);
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
        }

        /// <summary>Smooth noise, 0 to 1.</summary>
        static float Noise(float x, float y, uint seed)
        {
            int ix = (int)math.floor(x), iy = (int)math.floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return math.lerp(math.lerp(Hash(ix, iy, seed), Hash(ix + 1, iy, seed), fx), math.lerp(Hash(ix, iy + 1, seed), Hash(ix + 1, iy + 1, seed), fx), fy);
        }

        static float Rough(float x, float y, uint seed) =>
            Noise(x, y, seed) * 0.55f + Noise(x * 2.1f, y * 2.1f, seed + 1) * 0.3f + Noise(x * 4.3f, y * 4.3f, seed + 2) * 0.15f;

        /// <summary>1 inside the edge, 0 outside, soft over <paramref name="soft"/>.</summary>
        static float Inside(float distance, float edge, float soft) => 1f - math.smoothstep(edge - soft, edge + soft, distance);

        static float4 Grey(float g, float a) => new float4(g, g, g * 1.02f, a);

        static float4 PaintManhole(float x, float y)
        {
            float r = math.sqrt(x * x + y * y);
            float g = 0.30f;
            if (r > 0.86f && r < 0.90f) g = 0.10f; // the gap between frame and cover
            else if (r < 0.84f)
            {
                // Raised studs in rows, and two lifting holes.
                float sx = math.frac(x * 6f) - 0.5f, sy = math.frac(y * 6f) - 0.5f;
                g = math.max(math.abs(sx), math.abs(sy)) < 0.3f ? 0.36f : 0.22f;
                if (math.length(new float2(math.abs(x) - 0.62f, y)) < 0.07f) g = 0.05f;
            }

            return Grey(g + (Noise(x * 9f, y * 9f, 11) - 0.5f) * 0.05f, r < 0.99f ? 1f : 0f);
        }

        static float4 PaintDrain(float x, float y)
        {
            bool rim = math.abs(x) > 0.88f || math.abs(y) > 0.86f || math.abs(y) < 0.05f;
            bool slot = !rim && math.frac((x + 0.88f) / 0.22f) > 0.45f;
            return Grey(slot ? 0.04f : 0.31f + (Noise(x * 9f, y * 9f, 21) - 0.5f) * 0.05f, 1f);
        }

        static float4 PaintCrack(float x, float y)
        {
            // A main crack and two that branch off it, each a wandering line that thins out.
            float a = Line(y, x - (Rough(y * 2.2f + 5f, 0.5f, 31) - 0.5f) * 0.9f, 0.022f, -0.97f, 0.97f);
            float bend = (Rough(x * 2.4f + 9f, 1.5f, 33) - 0.5f) * 0.7f;
            float b = Line(x, y - 0.25f - bend, 0.016f, 0.02f, 0.92f);
            float c = Line(x, y + 0.35f - bend * 0.8f, 0.014f, -0.9f, 0.05f);
            return new float4(0.07f, 0.065f, 0.06f, math.max(a, math.max(b, c)) * 0.85f);
        }

        static float Line(float along, float off, float width, float from, float to)
        {
            if (along < from || along > to) return 0f;
            float ends = math.saturate(math.min(along - from, to - along) * 3f);
            float w = width * (0.35f + 0.65f * ends);
            return Inside(math.abs(off), w, 0.012f) * math.min(1f, ends * 2f);
        }

        static float4 PaintOil(float x, float y)
        {
            float r = math.sqrt(x * x + y * y) + (Rough(x * 2.5f + 3f, y * 2.5f, 41) - 0.5f) * 0.55f;
            float a = Inside(r, 0.6f, 0.25f) * 0.7f;
            for (int i = 0; i < 6; i++) // drips round it
            {
                float2 at = new float2(Hash(i, 0, 43) * 1.6f - 0.8f, Hash(i, 1, 43) * 1.6f - 0.8f);
                a = math.max(a, Inside(math.distance(at, new float2(x, y)), 0.03f + 0.05f * Hash(i, 2, 43), 0.025f) * 0.6f);
            }

            return new float4(0.05f, 0.045f, 0.05f, a * Edge(x, y));
        }

        static float4 PaintPuddle(float x, float y)
        {
            float r = math.sqrt(x * x + y * y) + (Rough(x * 1.8f + 7f, y * 1.8f, 51) - 0.5f) * 0.7f;
            float water = Inside(r, 0.68f, 0.04f), damp = Inside(r, 0.78f, 0.1f);
            float3 colour = new float3(0.16f, 0.19f, 0.22f);
            return new float4(colour.x, colour.y, colour.z, math.max(water * 0.72f, damp * 0.3f) * Edge(x, y));
        }

        static float4 PaintLeaves(float x, float y)
        {
            const float cell = 0.16f;
            int cx = (int)math.floor(x / cell), cy = (int)math.floor(y / cell);
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int i = cx + dx, k = cy + dy;
                    float2 at = new float2((i + Hash(i, k, 61)) * cell, (k + Hash(i, k, 62)) * cell);
                    if (Hash(i, k, 63) < math.length(at) * 0.85f) continue; // thinner towards the rim
                    float turn = Hash(i, k, 64) * 6.2832f;
                    float2 d = new float2(x, y) - at;
                    float u = d.x * math.cos(turn) + d.y * math.sin(turn), v = -d.x * math.sin(turn) + d.y * math.cos(turn);
                    float along = u / 0.062f;
                    if (math.abs(along) >= 1f || math.abs(v) >= 0.034f * (1f - along * along)) continue;
                    float tone = Hash(i, k, 65);
                    float3 colour = math.lerp(new float3(0.55f, 0.27f, 0.08f), new float3(0.78f, 0.58f, 0.14f), tone);
                    float shade = math.abs(v) < 0.004f ? 0.75f : 1f;
                    return new float4(colour.x * shade, colour.y * shade, colour.z * shade, Edge(x, y));
                }
            }

            return new float4(0.6f, 0.4f, 0.1f, 0f);
        }

        static float4 PaintWornGrass(float x, float y)
        {
            float r = math.sqrt(x * x + y * y) + (Rough(x * 2.2f + 1f, y * 2.2f, 71) - 0.5f) * 0.6f;
            float tufts = Noise(x * 16f, y * 16f, 73) > 0.72f ? 0.35f : 1f;
            float tone = 0.85f + 0.3f * Rough(x * 6f, y * 6f, 75);
            return new float4(0.44f * tone, 0.35f * tone, 0.24f * tone, Inside(r, 0.6f, 0.28f) * 0.9f * tufts * Edge(x, y));
        }

        static float4 PaintTyres(float x, float y)
        {
            float bend = y * y * 0.12f;
            float off = math.min(math.abs(x - bend + 0.66f), math.abs(x - bend - 0.54f));
            float ribs = math.frac(off * 22f) < 0.25f ? 0.55f : 1f;
            float fade = math.saturate((1f - math.abs(y)) * 2.2f) * (0.7f + 0.3f * Noise(x * 8f, y * 5f, 81));
            return new float4(0.05f, 0.05f, 0.05f, Inside(off, 0.10f, 0.015f) * ribs * fade * 0.75f);
        }

        /// <summary>Fades to nothing at the tile's rim.</summary>
        static float Edge(float x, float y) => math.saturate((1f - math.max(math.abs(x), math.abs(y))) * 10f);
    }
}
