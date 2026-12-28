using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    /// <summary>A volcano of an invented map (issue #961), metres.</summary>
    public readonly struct LandformCone
    {
        /// <summary>Its middle, the radius of its foot, its height over the land around, and the radius of its crater.</summary>
        public readonly float X, Z, Radius, Height, Crater;

        public LandformCone(float x, float z, float radius, float height, float crater)
        {
            X = x;
            Z = z;
            Radius = radius;
            Height = height;
            Crater = crater;
        }
    }

    /// <summary>
    /// Where the landforms of an invented map lie and what they do to its ground (issue #961), worked out once per
    /// map on the drainage's grid. <see cref="Before"/> raises volcanoes and mesas and levels lava plains on the
    /// noise, before the water wears it; <see cref="Reshape"/>, between the wearing and the drainage, cuts the
    /// valleys of the ice age and the closed basins; <see cref="After"/> lays the dunes, the dolines and the flat
    /// pans on the worn ground. The middle of the map, where the town starts, is kept as it was, and no shape moves
    /// a shore. Made in one thread in a fixed order from integer hashes and plain arithmetic, never sines or
    /// powers, so every machine makes the same ground; read by any thread once <see cref="Finish"/> has run.
    /// Unity-free; tested in .NET (<c>LandformsTests</c>).
    /// </summary>
    public sealed class LandformField : DrainageShaper
    {
        public readonly LandformSet Set;

        /// <summary>The grid, as the drainage's: cell (i, j) is index j * Width + i.</summary>
        public readonly int Width, Length;

        public readonly float MinX, MinZ, Cell, Sea;

        /// <summary>The map's volcanoes; empty when its rock has none.</summary>
        public readonly List<LandformCone> Cones = new List<LandformCone>();

        readonly uint m_Seed;
        readonly float m_CentreX, m_CentreZ, m_ClearFrom, m_ClearTo, m_Side;
        readonly Landform m_Dunes, m_Mesas, m_Wadis, m_Salt, m_Glacial, m_Karst, m_Cones, m_Lava, m_Meanders, m_Swamps, m_Weathering;
        readonly GeologyUnit[] m_Units; // the bedrock of each cell
        readonly float[] m_Smooth; // the noise ground, smoothed over about a kilometre
        readonly float[] m_MesaMask, m_KarstMask, m_LavaMask; // 0 to 1, soft at the border of the rock
        bool[] m_Ice; // where the ice age's glaciers cut
        bool[] m_Hollow; // the craters, cirques and valleys whose small lakes stay
        float[] m_DuneMask; // 0 to 1
        float[] m_DryMask; // 0 by water, 1 away from it
        TerrainDrainage m_Drainage;

        /// <param name="ground">The noise ground on the grid, before any shape. Not changed.</param>
        /// <param name="province">The bedrock at a point (<see cref="GeologyGenerator.ProvinceAt"/>).</param>
        public LandformField(LandformSet set, uint seed, float sea, float minX, float minZ, float mapWidth, float mapLength,
            int width, int length, float cell, float[] ground, Func<double, double, GeologyUnit> province)
        {
            Set = set ?? throw new ArgumentNullException(nameof(set));
            m_Seed = GeoNoise.Hash(seed, 0x1A4DF0u);
            Sea = sea;
            MinX = minX;
            MinZ = minZ;
            Width = width;
            Length = length;
            Cell = cell;
            if (province == null) throw new ArgumentNullException(nameof(province));
            m_CentreX = minX + 0.5f * mapWidth;
            m_CentreZ = minZ + 0.5f * mapLength;
            m_Side = Math.Min(mapWidth, mapLength);
            m_ClearFrom = Math.Min(600f, 0.12f * m_Side);
            m_ClearTo = 2f * m_ClearFrom;
            m_Dunes = set.Of(LandformForm.Dunes);
            m_Mesas = set.Of(LandformForm.Mesas);
            m_Wadis = set.Of(LandformForm.Wadis);
            m_Salt = set.Of(LandformForm.SaltFlats);
            m_Glacial = set.Of(LandformForm.Glacial);
            m_Karst = set.Of(LandformForm.Karst);
            m_Cones = set.Of(LandformForm.Cones);
            m_Lava = set.Of(LandformForm.LavaPlains);
            m_Meanders = set.Of(LandformForm.Meanders);
            m_Swamps = set.Of(LandformForm.Swamps);
            m_Weathering = set.Of(LandformForm.Weathering);

            m_Units = new GeologyUnit[width * length];
            for (int j = 0; j < length; j++)
            {
                for (int i = 0; i < width; i++) m_Units[j * width + i] = province(minX + i * cell, minZ + j * cell);
            }

            int reach = Math.Max(1, (int)(500f / cell));
            m_Smooth = Blur(Blur((float[])ground.Clone(), reach), reach);
            m_MesaMask = MaskOf(m_Mesas);
            m_KarstMask = MaskOf(m_Karst);
            m_LavaMask = MaskOf(m_Lava);
            PlanCones(ground);
        }

        /// <summary>True where rivers that rise on the map are dry beds.</summary>
        public bool DriesRivers => m_Wadis != null;

        /// <summary>The cell nearest the middle of the map.</summary>
        public int Middle => CellAt(m_CentreX, m_CentreZ);

        /// <summary>The landform that makes the rivers wind, or null.</summary>
        public Landform Meanders => m_Meanders;

        // ---- The grid ----

        float[] MaskOf(Landform form)
        {
            if (form == null) return null;
            var mask = new float[m_Units.Length];
            bool any = false;
            for (int c = 0; c < mask.Length; c++)
            {
                if (!form.On(m_Units[c])) continue;
                mask[c] = 1f;
                any = true;
            }

            return any ? Blur(mask, Math.Max(1, (int)(300f / Cell))) : null;
        }

        // The mean over a square of 2 * reach + 1 cells, rows then columns.
        float[] Blur(float[] v, int reach)
        {
            var pass = new float[v.Length];
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    int lo = Math.Max(0, i - reach), hi = Math.Min(Width - 1, i + reach);
                    float sum = 0f;
                    for (int k = lo; k <= hi; k++) sum += v[j * Width + k];
                    pass[j * Width + i] = sum / (hi - lo + 1);
                }
            }

            var result = new float[v.Length];
            for (int j = 0; j < Length; j++)
            {
                int lo = Math.Max(0, j - reach), hi = Math.Min(Length - 1, j + reach);
                for (int i = 0; i < Width; i++)
                {
                    float sum = 0f;
                    for (int k = lo; k <= hi; k++) sum += pass[k * Width + i];
                    result[j * Width + i] = sum / (hi - lo + 1);
                }
            }

            return result;
        }

        // The highest less the lowest ground over a square of 2 * reach + 1 cells.
        float[] Relief(float[] v, int reach)
        {
            var high = new float[v.Length];
            var low = new float[v.Length];
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    float hi = float.MinValue, lo = float.MaxValue;
                    for (int k = Math.Max(0, i - reach); k <= Math.Min(Width - 1, i + reach); k++)
                    {
                        hi = Math.Max(hi, v[j * Width + k]);
                        lo = Math.Min(lo, v[j * Width + k]);
                    }

                    high[j * Width + i] = hi;
                    low[j * Width + i] = lo;
                }
            }

            var relief = new float[v.Length];
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    float hi = float.MinValue, lo = float.MaxValue;
                    for (int k = Math.Max(0, j - reach); k <= Math.Min(Length - 1, j + reach); k++)
                    {
                        hi = Math.Max(hi, high[k * Width + i]);
                        lo = Math.Min(lo, low[k * Width + i]);
                    }

                    relief[j * Width + i] = hi - lo;
                }
            }

            return relief;
        }

        float Sample(float[] v, float x, float z)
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

        int CellAt(float x, float z)
        {
            int i = (int)Math.Floor((x - MinX) / Cell + 0.5f), j = (int)Math.Floor((z - MinZ) / Cell + 0.5f);
            i = i < 0 ? 0 : i >= Width ? Width - 1 : i;
            j = j < 0 ? 0 : j >= Length ? Length - 1 : j;
            return j * Width + i;
        }

        float XOf(int cell) => MinX + cell % Width * Cell;

        float ZOf(int cell) => MinZ + cell / Width * Cell;

        static float Saturate(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static float Smooth(float from, float to, float v)
        {
            float t = Saturate((v - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static float Hypot(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);

        /// <summary>0 in the middle of the map, where the town starts, 1 away from it.</summary>
        float Clear(float x, float z) => Smooth(m_ClearFrom, m_ClearTo, Hypot(x - m_CentreX, z - m_CentreZ));

        float Noise(uint salt, float x, float z, float size) => (float)GeoNoise.Uniformish(m_Seed ^ salt, x / (double)size, z / (double)size);

        // ---- On the noise, before the water wears it ----

        void PlanCones(float[] ground)
        {
            if (m_Cones == null || m_Cones.Share <= 0f) return;
            float most = Math.Min(m_Cones.Size, 0.2f * m_Side);
            if (most < 250f) return;
            float spacing = 2.4f * m_Cones.Size;
            int i0 = (int)Math.Floor(MinX / spacing) - 1, i1 = (int)Math.Floor((MinX + Width * Cell) / spacing) + 1;
            int j0 = (int)Math.Floor(MinZ / spacing) - 1, j1 = (int)Math.Floor((MinZ + Length * Cell) / spacing) + 1;
            uint seed = m_Seed ^ 0xC0E5u;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    if (GeoNoise.Unit(seed, i, j) >= m_Cones.Share) continue;
                    float x = (float)((i + 0.2 + 0.6 * GeoNoise.Unit(seed ^ 1u, i, j)) * spacing);
                    float z = (float)((j + 0.2 + 0.6 * GeoNoise.Unit(seed ^ 2u, i, j)) * spacing);
                    float big = (float)GeoNoise.Unit(seed ^ 3u, i, j);
                    float radius = most * (0.5f + 0.5f * big);
                    if (x < MinX || z < MinZ || x > MinX + (Width - 1) * Cell || z > MinZ + (Length - 1) * Cell) continue;
                    int c = CellAt(x, z);
                    if (!m_Cones.On(m_Units[c]) || ground[c] < Sea + 3f) continue;
                    if (Hypot(x - m_CentreX, z - m_CentreZ) < radius + m_ClearFrom) continue;
                    // One in four has lost its top: a caldera, wide and lower.
                    bool caldera = GeoNoise.Unit(seed ^ 4u, i, j) < 0.25;
                    float crater = Math.Min(0.45f * radius, Math.Max(caldera ? 0.35f * radius : 0.12f * radius, 2.2f * Cell));
                    Cones.Add(new LandformCone(x, z, radius, m_Cones.Height * (0.4f + 0.6f * big) * radius / m_Cones.Size * (caldera ? 0.8f : 1f), crater));
                }
            }
        }

        /// <summary>The noise ground at a point with its volcanoes, mesas and lava plains.</summary>
        public float Before(float x, float z, float h)
        {
            float land = Smooth(1f, 12f, h - Sea);
            if (land <= 0f || (m_MesaMask == null && m_LavaMask == null && Cones.Count == 0)) return h;
            float shaped = h;
            float clear = Clear(x, z);
            float around = Math.Max(Sample(m_Smooth, x, z), Sea + 2f);
            if (m_LavaMask != null && clear > 0f)
            {
                float mask = Sample(m_LavaMask, x, z);
                if (mask > 0f)
                {
                    float flow = Smooth(1f - m_Lava.Share - 0.1f, 1f - m_Lava.Share + 0.05f, Noise(0x1A7Au, x, z, Math.Max(200f, m_Lava.Size)));
                    float hummocks = m_Lava.Height * (float)(GeoNoise.Fractal(m_Seed ^ 0x40Cu, x / 45.0, z / 45.0) - 0.5);
                    shaped = Mix(shaped, around + hummocks, 0.9f * mask * flow * clear);
                }
            }

            if (m_MesaMask != null && clear > 0f)
            {
                float mask = Sample(m_MesaMask, x, z);
                if (mask > 0f)
                {
                    // The cap stands where the noise is highest: a long apron of scree, then the cliff, then flat.
                    float t = Noise(0x3E5Au, x, z, Math.Max(200f, m_Mesas.Size)) - (1f - m_Mesas.Share);
                    float rise = 0.3f * Smooth(-0.12f, 0f, t) + 0.7f * Smooth(0f, 0.03f, t);
                    if (rise > 0f) shaped = Mix(shaped, Math.Max(shaped, around + m_Mesas.Height), rise * mask * clear);
                }
            }

            foreach (LandformCone cone in Cones)
            {
                float d = Hypot(x - cone.X, z - cone.Z);
                if (d >= cone.Radius) continue;
                shaped = Mix(shaped, around, 0.8f * (1f - Smooth(0.5f * cone.Radius, cone.Radius, d)));
                shaped += ConeAt(cone, x, z, d);
            }

            return Mix(h, shaped, land);
        }

        // A volcano's height over the land: steeper towards the top, a bowl in it, and a rim broken on one side, where a lake in it spills.
        float ConeAt(LandformCone cone, float x, float z, float d)
        {
            float Flank(float r)
            {
                float t = 1f - r / cone.Radius;
                return cone.Height * t * (0.35f + 0.65f * t);
            }

            if (d >= cone.Crater) return Flank(d);
            float rim = Flank(cone.Crater), deep = Math.Min(0.55f * cone.Crater, 0.6f * rim);
            float inside = d / cone.Crater;
            float bowl = rim - deep * (1f - inside * inside * inside * inside);
            uint h = GeoNoise.Hash(m_Seed ^ 0xB4EAu, (int)cone.X, (int)cone.Z);
            float bx = (h & 0xFF) / 127.5f - 1f, bz = ((h >> 8) & 0xFF) / 127.5f - 1f;
            float length = Math.Max(Hypot(bx, bz), 0.1f);
            bx /= length;
            bz /= length;
            float along = ((x - cone.X) * bx + (z - cone.Z) * bz) / cone.Crater, aside = Math.Abs((z - cone.Z) * bx - (x - cone.X) * bz) / cone.Crater;
            float gap = along > 0f ? 1f - Smooth(0.15f, 0.6f, aside) : 0f;
            return Math.Min(bowl, Mix(bowl, rim - 0.4f * deep, gap));
        }

        // ---- Between the wearing and the drainage ----

        /// <summary>Limestone gives way along its joints: its rivers cut gorges.</summary>
        public override float CutAt(int cell) => m_KarstMask == null ? 1f : 1f + 1.5f * m_KarstMask[cell];

        public override void Reshape(TerrainDrainage d, int[] order, int[] receiver, float[] area)
        {
            m_Hollow = new bool[d.Ground.Length];
            foreach (LandformCone cone in Cones) Mark(m_Hollow, cone.X, cone.Z, cone.Crater + Cell);
            if (m_Glacial != null) Ice(d.Ground, order, receiver);
            if (m_Karst != null && m_KarstMask != null) Basins(d.Ground, m_Karst, 0x4A57u, 2.6f);
            if (m_Salt != null) Basins(d.Ground, m_Salt, 0x5A17u, 2.6f);
        }

        void Mark(bool[] on, float x, float z, float radius)
        {
            Around(x, z, radius, (c, r) => on[c] = true);
        }

        // Every cell within a radius of a point, with its distance, in a fixed order.
        void Around(float x, float z, float radius, Action<int, float> visit)
        {
            int i0 = Math.Max(0, (int)Math.Ceiling((x - radius - MinX) / Cell)), i1 = Math.Min(Width - 1, (int)Math.Floor((x + radius - MinX) / Cell));
            int j0 = Math.Max(0, (int)Math.Ceiling((z - radius - MinZ) / Cell)), j1 = Math.Min(Length - 1, (int)Math.Floor((z + radius - MinZ) / Cell));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float r = Hypot(MinX + i * Cell - x, MinZ + j * Cell - z);
                    if (r <= radius) visit(j * Width + i, r);
                }
            }
        }

        /// <summary>The height above which snow outlasted the summers of the ice age: the station's, up to where the year's mean was 1 °C below freezing.</summary>
        public float IceLine => m_Glacial == null ? float.MaxValue : Set.StationHeight + (Set.Annual - m_Glacial.Cooling + 1f) / 0.0065f;

        /// <summary>
        /// The glaciers of the ice age: ice gathers above <see cref="IceLine"/> and runs down the valleys until too
        /// little of what drains there lies above it (glaciers end where about two thirds of them gather). Under each the
        /// valley is cut to a U, deeper in places (the long lakes), its head to a bowl (a cirque with its tarn), and
        /// a moraine lies across it where the ice ended.
        /// </summary>
        void Ice(float[] ground, int[] order, int[] receiver)
        {
            int n = ground.Length;
            float line = IceLine, own = Cell * Cell;
            var gathers = new float[n];
            var total = new float[n];
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int c = order[k];
                total[c] += own;
                if (ground[c] > line && ground[c] > Sea) gathers[c] += own;
                if (receiver[c] < 0) continue;
                gathers[receiver[c]] += gathers[c];
                total[receiver[c]] += total[c];
            }

            const float Least = 0.35e6f; // the least snowfield that makes a glacier, m²
            float ratio = 1.1f - Math.Max(0.1f, m_Glacial.Share); // share 0.5: glaciers end where 60 % of their basin gathers
            m_Ice = new bool[n];
            var above = new bool[n];
            bool any = false;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int c = order[k];
                if (receiver[c] < 0 || ground[c] <= Sea + 3f || gathers[c] < Least || gathers[c] < ratio * total[c]) continue;
                m_Ice[c] = true;
                any = true;
            }

            if (!any) return;
            for (int c = 0; c < n; c++)
            {
                if (m_Ice[c] && receiver[c] >= 0) above[receiver[c]] = true;
            }

            // Ice cuts where hills hold it in a stream; over a plain it lies wide and slow, and leaves it a plain.
            float[] held = Relief(ground, Math.Max(1, (int)(1000f / Cell)));
            for (int c = 0; c < n; c++) held[c] = Smooth(60f, 220f, held[c]);
            var before = (float[])ground.Clone();
            var cut = (float[])ground.Clone();
            var marks = (bool[])m_Ice.Clone();
            for (int k = 0; k < order.Length; k++)
            {
                int c = order[k];
                if (!m_Ice[c]) continue;
                float x = XOf(c), z = ZOf(c), clear = Clear(x, z) * held[c];
                if (clear <= 0f) continue;
                float size = (float)Math.Sqrt(gathers[c]);
                float half = Math.Min(Math.Max(m_Glacial.Size * size / (size + 2000f), 1.2f * Cell), 0.12f * m_Side);
                // Nothing at the snout, all of it a little way up: so the deepest part lies behind a sill, and holds a lake.
                float strength = Smooth(ratio, ratio + 0.15f, gathers[c] / total[c]) * size / (size + 1500f);
                float uneven = 0.55f + 0.9f * (float)GeoNoise.Value(m_Seed ^ 0x61ACu, x / 1300.0, z / 1300.0);
                float floor = Math.Max(before[c] - m_Glacial.Height * strength * uneven * clear, Math.Min(before[c], Sea + 2f));
                Around(x, z, 1.7f * half, (p, r) =>
                {
                    float w = r / half;
                    w *= w;
                    float wall = Math.Max(floor + 0.45f * half * w * w, before[p] - 2f * m_Glacial.Height); // a ridge beside the valley is worn back, not taken away
                    if (before[p] > Sea + 2f && wall < cut[p])
                    {
                        cut[p] = wall;
                        marks[p] = true;
                    }
                });

                if (above[c]) continue;
                // The head of the valley: a bowl, its floor a little under the valley's below it.
                float bowl = Math.Max(0.2f * m_Glacial.Size, 1.8f * Cell);
                int down = c;
                for (float gone = 0f; gone < 0.9f * bowl && receiver[down] >= 0; gone += Cell) down = receiver[down];
                float deep = Math.Max(Math.Min(before[c], before[down]) - 6f, Sea + 2f);
                Around(x, z, 1.5f * bowl, (p, r) =>
                {
                    float w = r / bowl;
                    w *= w;
                    float wall = deep + 0.7f * bowl * w * w;
                    if (before[p] <= Sea + 2f || wall >= cut[p]) return;
                    cut[p] = wall;
                    marks[p] = true;
                });
            }

            // The rims of the valleys are rounded off; no land goes under the sea.
            for (int c = 0; c < n; c++) cut[c] -= before[c];
            cut = Blur(cut, 1);
            for (int c = 0; c < n; c++)
            {
                if (cut[c] < 0f && before[c] > Sea + 2f) ground[c] = Math.Max(before[c] + cut[c], Sea + 2f);
            }

            var moraine = new float[n]; // the highest of those that meet, not their sum
            for (int k = 0; k < order.Length; k++)
            {
                // The snouts: the first cell with no ice below a glacier.
                int c = order[k];
                if (!m_Ice[c] || receiver[c] < 0 || m_Ice[receiver[c]] || ground[receiver[c]] <= Sea + 3f) continue;
                int s = receiver[c];
                float x = XOf(s), z = ZOf(s), clear = Clear(x, z);
                float half = Math.Max(0.35f * m_Glacial.Size, 2f * Cell);
                float dx = XOf(c) - x, dz = ZOf(c) - z, length = Math.Max(Hypot(dx, dz), 1f);
                float high = Math.Min(0.12f * m_Glacial.Height + 4f, 25f) * clear * held[c];
                // An arc round the ice: cells half a radius from a point up the valley.
                float ox = x + dx / length * half, oz = z + dz / length * half;
                Around(ox, oz, 1.5f * half, (p, r) =>
                {
                    float facing = ((XOf(p) - ox) * -dx + (ZOf(p) - oz) * -dz) / (length * Math.Max(r, 1f));
                    float ridge = Saturate(1f - Math.Abs(r - half) / Math.Max(0.25f * half, Cell)) * Smooth(0.2f, 0.7f, facing);
                    moraine[p] = Math.Max(moraine[p], high * ridge);
                });
            }

            for (int c = 0; c < n; c++)
            {
                if (ground[c] > Sea + 2f) ground[c] += moraine[c];
                if (marks[c]) m_Hollow[c] = true;
            }
        }

        // Closed basins with a flat floor, scattered over the ground that suits them.
        void Basins(float[] ground, Landform form, uint salt, float apart)
        {
            if (form.Share <= 0f || form.Size < 1f) return;
            float most = Math.Min(form.Size, 0.15f * m_Side), spacing = apart * Math.Max(form.Size, 1f);
            if (most < 2f * Cell) return;
            uint seed = m_Seed ^ salt;
            int i0 = (int)Math.Floor(MinX / spacing), i1 = (int)Math.Floor((MinX + Width * Cell) / spacing);
            int j0 = (int)Math.Floor(MinZ / spacing), j1 = (int)Math.Floor((MinZ + Length * Cell) / spacing);
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    if (GeoNoise.Unit(seed, i, j) >= form.Share) continue;
                    float x = (float)((i + 0.25 + 0.5 * GeoNoise.Unit(seed ^ 1u, i, j)) * spacing);
                    float z = (float)((j + 0.25 + 0.5 * GeoNoise.Unit(seed ^ 2u, i, j)) * spacing);
                    float radius = Math.Max(most * (float)(0.5 + 0.5 * GeoNoise.Unit(seed ^ 3u, i, j)), 2f * Cell);
                    if (x < MinX + radius || z < MinZ + radius || x > MinX + Width * Cell - radius || z > MinZ + Length * Cell - radius) continue;
                    int at = CellAt(x, z);
                    if (!form.On(m_Units[at]) || Hypot(x - m_CentreX, z - m_CentreZ) < radius + m_ClearFrom) continue;

                    // The floor is flat, under the lowest of the ground round it; not on slopes too steep for one, nor near the sea.
                    float low = float.MaxValue, high = float.MinValue;
                    bool drains = true; // a sinkhole lies on limestone all over its floor, or its water would stand in it as a round pond
                    Around(x, z, radius, (c, r) =>
                    {
                        if (form == m_Karst && r <= 0.7f * radius) drains &= IsKarst(c);
                        low = Math.Min(low, ground[c]);
                        high = Math.Max(high, ground[c]);
                    });
                    float floor = low - form.Height * (float)(0.6 + 0.4 * GeoNoise.Unit(seed ^ 4u, i, j));
                    if (!drains || floor < Sea + 3f || high - low > 0.12f * radius) continue;
                    Around(x, z, radius, (c, r) => ground[c] = Math.Min(ground[c], Mix(floor, ground[c], Smooth(0.55f * radius, radius, r + 0.15f * radius * (float)(GeoNoise.Value(seed, XOf(c) / 400.0, ZOf(c) / 400.0) - 0.5)))));
                }
            }
        }

        // ---- What becomes of the hollows ----

        /// <summary>The cell of the lake in the middle of a map laid out with one, whose water stays; -1 for none.</summary>
        public int MiddleLake { get; set; } = -1;

        public override int Source => MiddleLake;

        public override bool Sinks(int cell, bool fed) => !fed && (m_Salt != null || IsKarst(cell));

        public override bool GoesUnder(int cell) => IsKarst(cell);

        public override bool KeepsSmallLakes(int cell) => m_Hollow != null && m_Hollow[cell];

        bool IsKarst(int cell) => m_KarstMask != null && m_KarstMask[cell] > 0.5f;

        // ---- On the worn ground ----

        /// <summary>Works out where the dunes and dolines lie, once the drainage is known. Before it, <see cref="After"/> changes nothing.</summary>
        public void Finish(TerrainDrainage d)
        {
            int n = d.Ground.Length;
            var wet = new float[n];
            for (int c = 0; c < n; c++) wet[c] = d.Ground[c] <= Sea || d.LakeOf[c] >= 0 || d.SinkOf != null && d.SinkOf[c] >= 0 ? 0f : float.MaxValue;
            foreach (DrainageRiver river in d.Rivers)
            {
                foreach (int c in river.Cells) wet[c] = 0f;
            }

            Distances(wet);
            var dry = new float[n];
            for (int c = 0; c < n; c++) dry[c] = Smooth(Cell, Cell + 200f, wet[c]);
            m_DryMask = dry;
            if (m_Dunes != null && m_Dunes.Share > 0f && m_Dunes.Height > 0f)
            {
                var mask = new float[n];
                bool any = false;
                for (int c = 0; c < n; c++)
                {
                    int i = c % Width, j = c / Width;
                    int l = j * Width + Math.Max(0, i - 1), r = j * Width + Math.Min(Width - 1, i + 1), b = Math.Max(0, j - 1) * Width + i, t = Math.Min(Length - 1, j + 1) * Width + i;
                    float grade = Hypot(d.Ground[r] - d.Ground[l], d.Ground[t] - d.Ground[b]) / (2f * Cell);
                    float x = XOf(c), z = ZOf(c);
                    float field = Smooth(1f - m_Dunes.Share - 0.08f, 1f - m_Dunes.Share + 0.08f, Noise(0xD0E5u, x, z, 5000f));
                    float open = m_Dunes.On(m_Units[c]) ? 1f : 0f;
                    mask[c] = field * open * (1f - Smooth(0.05f, 0.14f, grade)) * dry[c] * Clear(x, z);
                    any |= mask[c] > 0f;
                }

                if (any)
                {
                    mask = Blur(mask, 1);
                    for (int c = 0; c < n; c++) mask[c] *= dry[c];
                    m_DuneMask = mask;
                }
            }

            m_Drainage = d;
        }

        // Metres to the nearest cell at 0, over the grid's eight ways, in two passes.
        void Distances(float[] v)
        {
            float diagonal = 1.41421356f * Cell;
            for (int j = 0; j < Length; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    int c = j * Width + i;
                    if (i > 0) v[c] = Math.Min(v[c], v[c - 1] + Cell);
                    if (j == 0) continue;
                    v[c] = Math.Min(v[c], v[c - Width] + Cell);
                    if (i > 0) v[c] = Math.Min(v[c], v[c - Width - 1] + diagonal);
                    if (i < Width - 1) v[c] = Math.Min(v[c], v[c - Width + 1] + diagonal);
                }
            }

            for (int j = Length - 1; j >= 0; j--)
            {
                for (int i = Width - 1; i >= 0; i--)
                {
                    int c = j * Width + i;
                    if (i < Width - 1) v[c] = Math.Min(v[c], v[c + 1] + Cell);
                    if (j == Length - 1) continue;
                    v[c] = Math.Min(v[c], v[c + Width] + Cell);
                    if (i > 0) v[c] = Math.Min(v[c], v[c + Width - 1] + diagonal);
                    if (i < Width - 1) v[c] = Math.Min(v[c], v[c + Width + 1] + diagonal);
                }
            }
        }

        /// <summary>The worn ground at a point with its dunes and dolines, and flat where a pan lies.</summary>
        public float After(float x, float z, float h)
        {
            if (m_Drainage == null || h <= Sea) return h;
            if (m_DuneMask != null)
            {
                float mask = Sample(m_DuneMask, x, z);
                if (mask > 0f) h += mask * DuneAt(x, z);
            }

            if (m_KarstMask != null)
            {
                float mask = Sample(m_KarstMask, x, z) * Sample(m_DryMask, x, z);
                if (mask > 0f) h = Math.Max(h - mask * Clear(x, z) * DolineAt(x, z), Math.Min(h, Sea + 1f));
            }

            float pan = PanLevelAt(x, z);
            return h < pan ? pan : h;
        }

        // One dune field: crests across the wind, a long back and a short steep front, higher and lower along the crest.
        float DuneAt(float x, float z)
        {
            float wx = Set.WindX, wz = Set.WindZ, length = Hypot(wx, wz);
            if (length < 0.05f)
            {
                wx = 1f;
                wz = 0f;
                length = 1f;
            }

            wx /= length;
            wz /= length;
            float size = Math.Max(m_Dunes.Size, 40f);
            float along = x * wx + z * wz, across = z * wx - x * wz;
            double bend = GeoNoise.Fractal(m_Seed ^ 0xBE9Du, along / (3.0 * size), across / (3.0 * size)) - 0.5;
            double t = along / (double)size + 1.6 * bend;
            t -= Math.Floor(t);
            const double Front = 0.78; // where the crest stands, from the back's foot
            float rise = t < Front ? (float)(t / Front) : (float)((1.0 - t) / (1.0 - Front));
            rise = rise * rise * (3f - 2f * rise);
            float crest = 0.35f + 0.65f * (float)GeoNoise.Value(m_Seed ^ 0xC4E5u, along / (4.0 * size), across / (2.2 * size));
            return m_Dunes.Height * rise * crest;
        }

        // Small round hollows, one a square at most.
        float DolineAt(float x, float z)
        {
            const float Square = 260f;
            int i = (int)Math.Floor(x / Square), j = (int)Math.Floor(z / Square);
            uint seed = m_Seed ^ 0xD011u;
            if (GeoNoise.Unit(seed, i, j) >= 0.45) return 0f;
            float radius = 25f + 60f * (float)GeoNoise.Unit(seed ^ 1u, i, j);
            float room = Square - 2f * radius;
            float cx = i * Square + radius + room * (float)GeoNoise.Unit(seed ^ 2u, i, j), cz = j * Square + radius + room * (float)GeoNoise.Unit(seed ^ 3u, i, j);
            float d = Hypot(x - cx, z - cz) / radius;
            return d >= 1f ? 0f : 0.14f * radius * (1f - d * d) * (1f - d * d);
        }

        /// <summary>The level of the dry pan at a point or beside it, or NaN: a hollow of a dry climate that no river from beyond the map feeds.</summary>
        public float PanLevelAt(float x, float z)
        {
            TerrainDrainage d = m_Drainage;
            if (m_Salt == null || d?.SinkOf == null || d.SinkFloors.Count == 0) return float.NaN;
            int at = CellAt(x, z), ci = at % Width, cj = at / Width;
            float level = float.NaN;
            for (int j = Math.Max(0, cj - 1); j <= Math.Min(Length - 1, cj + 1); j++)
            {
                for (int i = Math.Max(0, ci - 1); i <= Math.Min(Width - 1, ci + 1); i++)
                {
                    int sink = d.SinkOf[j * Width + i];
                    if (sink < 0) continue;
                    float pan = d.SinkFloors[sink] + 0.3f * (d.SinkLevels[sink] - d.SinkFloors[sink]);
                    if (!(pan <= level)) level = pan;
                }
            }

            return level;
        }

        /// <summary>Where the pans of salt lie: a point in the deepest part of each dry hollow.</summary>
        public List<(float x, float z)> Pans()
        {
            var pans = new List<(float x, float z)>();
            if (m_Salt == null || m_Drainage?.SinkOf == null) return pans;
            var deepest = new int[m_Drainage.SinkFloors.Count];
            for (int k = 0; k < deepest.Length; k++) deepest[k] = -1;
            for (int c = 0; c < m_Drainage.SinkOf.Length; c++)
            {
                int sink = m_Drainage.SinkOf[c];
                if (sink >= 0 && (deepest[sink] < 0 || m_Drainage.Ground[c] < m_Drainage.Ground[deepest[sink]])) deepest[sink] = c;
            }

            foreach (int c in deepest)
            {
                if (c >= 0) pans.Add((XOf(c), ZOf(c)));
            }

            return pans;
        }

        /// <summary>Whether a point lies on a pan of salt: in a dry hollow, at its level.</summary>
        public bool IsPan(float x, float z, float ground)
        {
            float level = PanLevelAt(x, z);
            return ground <= level + 0.15f;
        }

        /// <summary>How far a point is inside a dune field, 0 to 1.</summary>
        public float DunesAt(float x, float z) => m_DuneMask == null ? 0f : Sample(m_DuneMask, x, z);

        /// <summary>How far a point is on fresh lava: a lava plain or a volcano's flank, 0 to 1.</summary>
        public float LavaAt(float x, float z)
        {
            float lava = 0f;
            if (m_LavaMask != null)
            {
                float mask = Sample(m_LavaMask, x, z);
                if (mask > 0f) lava = mask * Clear(x, z) * Smooth(1f - m_Lava.Share - 0.1f, 1f - m_Lava.Share + 0.05f, Noise(0x1A7Au, x, z, Math.Max(200f, m_Lava.Size)));
            }

            foreach (LandformCone cone in Cones)
            {
                float d = Hypot(x - cone.X, z - cone.Z);
                if (d < cone.Radius) lava = Math.Max(lava, 1f - Smooth(0.35f * cone.Radius, 0.8f * cone.Radius, d));
            }

            return lava;
        }

        // ---- What the rock and the cover become ----

        /// <summary>The rock at a point, given what the geology alone would say and the ground there.</summary>
        public GeologyUnit UnitAt(float x, float z, float ground, GeologyUnit natural)
        {
            if (ground <= Sea) return natural;
            if (m_Salt != null && IsPan(x, z, ground)) return GeologyUnit.SaltFlat;
            if (DunesAt(x, z) > 0.35f) return GeologyUnit.DuneSand;
            foreach (LandformCone cone in Cones)
            {
                if (Hypot(x - cone.X, z - cone.Z) < 0.95f * cone.Radius) return GeologyUnit.Volcanic;
            }

            if (m_Weathering != null && natural != GeologyUnit.Alluvium && natural != GeologyUnit.CoastalMarsh && natural != GeologyUnit.DuneSand && natural != GeologyUnit.PeatBog
                && m_Weathering.On(natural) && Noise(0x1A7E1u, x, z, Math.Max(200f, m_Weathering.Size)) < m_Weathering.Share) return GeologyUnit.Laterite;
            return natural;
        }

        /// <summary>Whether any of the map's landforms can leave the ground bare (<see cref="BareAt"/>); once <see cref="Finish"/> has run.</summary>
        public bool HasBareGround =>
            m_DuneMask != null || m_LavaMask != null || Cones.Count > 0 || m_Salt != null && m_Drainage?.SinkOf != null && m_Drainage.SinkFloors.Count > 0;

        /// <summary>The bare cover of the landforms at a point of dry land: salt on a pan, sand on dunes, rock on fresh lava; null elsewhere.</summary>
        public LandCoverKind? BareAt(float x, float z, float ground)
        {
            if (m_Salt != null && IsPan(x, z, ground)) return LandCoverKind.Salt;
            if (DunesAt(x, z) > 0.35f) return LandCoverKind.Sand;
            // Lava bears nothing until soil has formed on it: sooner in the wet than in the dry.
            if (LavaAt(x, z) > Mix(0.35f, 0.85f, Saturate(Set.Rain / 1500f)) && Noise(0x1A7Bu, x, z, 300f) > 0.25f + 0.3f * Saturate(Set.Rain / 1500f)) return LandCoverKind.Rock;
            return null;
        }

        /// <summary>
        /// The cover cell the simulation's trees read at a point of dry land (issue #1651, <see cref="LandCover.TreePlan"/>):
        /// the bare ground of the landforms, <see cref="LandCover.Treeless"/>; 0 elsewhere, and everywhere on a map
        /// made before (<see cref="LandformSet.TreelessGround"/>).
        /// </summary>
        public byte BareCell(float x, float z, float ground) =>
            Set.TreelessGround && BareAt(x, z, ground) is LandCoverKind bare ? LandCover.TreelessCell(bare) : (byte)0;

        /// <summary>The cover at a point, given what <see cref="LandCover"/> alone would say; <paramref name="ground"/> above no datum but the map's.</summary>
        public LandCoverKind CoverAt(float x, float z, float ground, float grade, float waterDistance, LandCoverKind natural) =>
            CoverAt(x, z, ground, grade, waterDistance, natural, out _);

        /// <summary>As the other, and the <see cref="BareCell"/> there, worked out once for both; 0 on water.</summary>
        public LandCoverKind CoverAt(float x, float z, float ground, float grade, float waterDistance, LandCoverKind natural, out byte bareCell)
        {
            bareCell = 0;
            if (natural == LandCoverKind.Water) return natural;
            if (BareAt(x, z, ground) is LandCoverKind bare)
            {
                if (Set.TreelessGround) bareCell = LandCover.TreelessCell(bare);
                return bare;
            }

            if (m_Swamps != null && grade < 0.025f && waterDistance < m_Swamps.Size && ground - Sea < Math.Max(m_Swamps.Height, 1f)
                && Noise(0x54A9u, x, z, 900f) < m_Swamps.Share * (1f - 0.5f * waterDistance / Math.Max(m_Swamps.Size, 1f))) return LandCoverKind.Wetland;
            return natural;
        }
    }
}
