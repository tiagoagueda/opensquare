using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What kind of shore the land beside the water is (issue #1085), from
    /// the land cover: it sets the detail spacing and the bank's profile.
    /// Finer kinds have larger values.
    /// </summary>
    public enum ShoreKind : byte
    {
        /// <summary>Woods, fields, scrub, marsh: a soft natural bank, at 2 m.</summary>
        Wooded = 0,
        /// <summary>Bare or hard rock: a steep bank, at 2 m.</summary>
        Rocky = 1,
        /// <summary>Sand: a gentle, even beach face, at 1 m.</summary>
        Beach = 2,
        /// <summary>Built-up land: a crisp waterfront edge, at 1 m.</summary>
        Urban = 3,
    }

    /// <summary>
    /// What the shore pass reads of a map (issue #1085): plain numbers, so
    /// <see cref="ShoreDetail"/> runs without Unity. The map's samples are
    /// <see cref="TerrainDetail.CellSize"/> apart from its minimum corner.
    /// </summary>
    public interface IShoreGround
    {
        /// <summary>
        /// Fills the ground (layers 0 and 1) and the map's own water surface
        /// (NaN where dry) of the samples i0 to i0 + width - 1, j0 to j0 +
        /// height - 1, row by row (index = (j - j0) * width + (i - i0)). They
        /// are always on the map.
        /// </summary>
        void Fill(int i0, int j0, int width, int height, float[] ground, float[] water);

        /// <summary>The surface the detail layer adds to at a point: <c>TerrainMap.CoarseHeightAt</c>.</summary>
        float Coarse(float x, float z);

        /// <summary>The kind of shore the land cover makes at a dry point.</summary>
        ShoreKind Kind(float x, float z);
    }

    /// <summary>
    /// Finer ground along natural shores (issue #1085): sea coasts, river
    /// banks and lake edges, which the map's cells blur into a slope one cell
    /// wide. Writes detail blocks along every waterline of the map's own water,
    /// 1 m on beaches and urban waterfronts, 2 m on rocky or wooded banks
    /// (from the land cover, <see cref="IShoreGround.Kind"/>), shaped so the
    /// land beside the water stands clear of it and the water beside the land
    /// is deep enough, at the kind's slope (<see cref="ProfileFor"/>). The
    /// waterline stays where the map's cells put it (the real elevation and
    /// OpenStreetMap's coastline and water as the importer laid them on the
    /// cells, or an invented map's generator); only the bank around it is
    /// sharpened. Deterministic: the map is worked in fixed windows, rows and
    /// samples in order, every number from the same samples on every machine.
    /// </summary>
    public static class ShoreDetail
    {
        /// <summary>
        /// How far beyond the map cell that holds the waterline the bank is
        /// shaped in full, metres; it fades out over <see cref="TaperMetres"/>
        /// more. The waterline lies anywhere in that cell, and the importer
        /// put the real shore within about a cell of it, so this covers the
        /// beach face or the bank from the first metre of water to the top of
        /// the slope; any wider has no data behind it (the elevation is about
        /// 30 m) and costs about 1.2 KB of save per 8 m block of 1 m detail.
        /// </summary>
        public const float StripMetres = 6f;

        /// <summary>Over how many metres beyond <see cref="StripMetres"/> the shaping fades to nothing.</summary>
        public const float TaperMetres = 2f;

        /// <summary>The gentlest slope a bank's distance to the waterline is worked out with: flat ground is not miles from the water.</summary>
        public const float MinSlope = 0.05f;

        /// <summary>Side of a window of the map worked at once, in 8 m detail cells (256 m).</summary>
        public const int WindowCells = 32;

        /// <summary>The detail spacing (half-metres) of a kind of shore: 1 m on beaches and urban waterfronts, 2 m on rocky or wooded banks.</summary>
        public static int SpacingFor(ShoreKind kind) =>
            kind == ShoreKind.Beach || kind == ShoreKind.Urban ? TerrainDetail.OneMetre : TerrainDetail.TwoMetres;

        /// <summary>
        /// A bank's profile: from the waterline the land rises at
        /// <see cref="Slope"/> until it stands <see cref="Rise"/> above the
        /// water, and the bed falls at the same slope until it is
        /// <see cref="Depth"/> below it. Ground already higher (or a bed
        /// already deeper) is left as it is.
        /// </summary>
        public readonly struct Profile
        {
            public readonly float Slope, Rise, Depth;

            public Profile(float slope, float rise, float depth)
            {
                Slope = slope;
                Rise = rise;
                Depth = depth;
            }
        }

        /// <summary>The profile of a kind of shore.</summary>
        public static Profile ProfileFor(ShoreKind kind) => kind switch
        {
            ShoreKind.Beach => new Profile(0.08f, 0.4f, 0.6f),  // about 1:12, a sandy beach face
            ShoreKind.Urban => new Profile(1f, 1f, 1.5f),       // an edge a metre clear of the water
            ShoreKind.Rocky => new Profile(1f, 1f, 1f),         // a steep rocky bank
            _ => new Profile(0.4f, 0.6f, 0.6f),                 // a soft natural bank
        };

        /// <summary>What a shore pass made.</summary>
        public struct Result
        {
            /// <summary>Map cells holding a waterline.</summary>
            public int ShoreCells;

            /// <summary>Detail samples written.</summary>
            public long Samples;
        }

        /// <summary>
        /// Shapes the shores of a whole map into <paramref name="detail"/>
        /// (residuals over the coarse ground), then simplifies the blocks
        /// that came out flat. Call it on a new map, before anything is built.
        /// </summary>
        public static Result Build(TerrainDetail detail, IShoreGround map)
        {
            var result = new Result();
            float cell = detail.CellSize;
            if (!detail.Allows(TerrainDetail.TwoMetres) || !(cell > 0f)) return result;

            int samplesX = (int)Math.Round(detail.Width / cell) + 1, samplesZ = (int)Math.Round(detail.Length / cell) + 1;
            float reach = StripMetres + TaperMetres;
            int r = Math.Max(1, (int)Math.Ceiling(reach / cell)); // cells a shaped sample can be from a shore cell
            int margin = r + 2;
            float window = WindowCells * TerrainDetail.Metres(TerrainDetail.CellHalves);
            int windowsX = (int)Math.Ceiling(detail.Width / window), windowsZ = (int)Math.Ceiling(detail.Length / window);
            var work = new Window();
            for (int wz = 0; wz < windowsZ; wz++)
            {
                for (int wx = 0; wx < windowsX; wx++)
                {
                    float x0 = detail.MinX + wx * window, z0 = detail.MinZ + wz * window;
                    float x1 = Math.Min(x0 + window, detail.MinX + detail.Width), z1 = Math.Min(z0 + window, detail.MinZ + detail.Length);
                    int i0 = Math.Max(0, (int)Math.Floor((x0 - detail.MinX) / cell) - margin);
                    int j0 = Math.Max(0, (int)Math.Floor((z0 - detail.MinZ) / cell) - margin);
                    int i1 = Math.Min(samplesX - 1, (int)Math.Ceiling((x1 - detail.MinX) / cell) + margin);
                    int j1 = Math.Min(samplesZ - 1, (int)Math.Ceiling((z1 - detail.MinZ) / cell) + margin);
                    work.Shape(detail, map, i0, j0, i1 - i0 + 1, j1 - j0 + 1, r, x0, z0, x1, z1, ref result);
                }
            }

            detail.Commit();
            return result;
        }

        /// <summary>One window's samples, reused from window to window.</summary>
        sealed class Window
        {
            float[] m_Ground = Array.Empty<float>(), m_Water = Array.Empty<float>(), m_Level = Array.Empty<float>();
            int[] m_Distance = Array.Empty<int>();
            byte[] m_Kind = Array.Empty<byte>();
            bool[] m_Cells = Array.Empty<bool>();
            readonly List<(int grid, int sx, int sz, float value)> m_Writes = new List<(int, int, int, float)>();
            readonly List<DetailPoint> m_Points = new List<DetailPoint>();

            public void Shape(TerrainDetail detail, IShoreGround map, int i0, int j0, int nx, int nz, int r,
                float x0, float z0, float x1, float z1, ref Result result)
            {
                int n = nx * nz;
                if (m_Ground.Length < n)
                {
                    m_Ground = new float[n];
                    m_Water = new float[n];
                    m_Level = new float[n];
                    m_Distance = new int[n];
                    m_Kind = new byte[n];
                }

                float[] ground = m_Ground, water = m_Water, level = m_Level;
                int[] distance = m_Distance;
                byte[] kinds = m_Kind;
                map.Fill(i0, j0, nx, nz, ground, water);

                bool anyWet = false, anyDry = false;
                for (int k = 0; k < n; k++)
                {
                    if (float.IsNaN(water[k])) anyDry = true;
                    else anyWet = true;
                }

                if (!anyWet || !anyDry) return;

                // Shore cells: some corners wet, some dry. Their corners are 0 cells from a shore.
                int far = r + 1;
                for (int k = 0; k < n; k++)
                {
                    distance[k] = far;
                    level[k] = float.NaN;
                    kinds[k] = 0;
                }

                float cell = detail.CellSize;
                for (int b = 0; b + 1 < nz; b++)
                {
                    for (int a = 0; a + 1 < nx; a++)
                    {
                        int k00 = b * nx + a, k10 = k00 + 1, k01 = k00 + nx, k11 = k01 + 1;
                        int wet = (float.IsNaN(water[k00]) ? 0 : 1) + (float.IsNaN(water[k10]) ? 0 : 1) +
                                  (float.IsNaN(water[k01]) ? 0 : 1) + (float.IsNaN(water[k11]) ? 0 : 1);
                        if (wet == 0 || wet == 4) continue;
                        distance[k00] = distance[k10] = distance[k01] = distance[k11] = 0;
                        if (Holds(detail, i0 + a, j0 + b, x0, z0, x1, z1)) result.ShoreCells++; // once, by the window holding its corner
                    }
                }

                // A shore corner's water level, and its kind from the land: a wet corner's own surface and
                // the finest kind of the dry corners beside it, a dry corner's the highest water beside it.
                for (int b = 0; b < nz; b++)
                {
                    for (int a = 0; a < nx; a++)
                    {
                        int k = b * nx + a;
                        if (distance[k] != 0 || !float.IsNaN(water[k])) continue;
                        float high = float.NaN;
                        for (int db = -1; db <= 1; db++)
                        {
                            for (int da = -1; da <= 1; da++)
                            {
                                int aa = a + da, bb = b + db;
                                if (aa < 0 || bb < 0 || aa >= nx || bb >= nz) continue;
                                float w = water[bb * nx + aa];
                                if (!float.IsNaN(w) && (float.IsNaN(high) || w > high)) high = w;
                            }
                        }

                        level[k] = high;
                        kinds[k] = (byte)map.Kind(detail.MinX + (i0 + a) * cell, detail.MinZ + (j0 + b) * cell);
                    }
                }

                for (int b = 0; b < nz; b++)
                {
                    for (int a = 0; a < nx; a++)
                    {
                        int k = b * nx + a;
                        if (distance[k] != 0 || float.IsNaN(water[k])) continue;
                        level[k] = water[k];
                        byte kind = 0;
                        for (int db = -1; db <= 1; db++)
                        {
                            for (int da = -1; da <= 1; da++)
                            {
                                int aa = a + da, bb = b + db;
                                if (aa < 0 || bb < 0 || aa >= nx || bb >= nz) continue;
                                int kk = bb * nx + aa;
                                if (distance[kk] == 0 && float.IsNaN(water[kk]) && kinds[kk] > kind) kind = kinds[kk];
                            }
                        }

                        kinds[k] = kind;
                    }
                }

                // Distance in cells (8 neighbours) from the nearest shore corner, carrying its level and kind:
                // two passes, ties to the higher level and the finer kind.
                for (int b = 0; b < nz; b++)
                {
                    for (int a = 0; a < nx; a++)
                    {
                        Relax(a, b, a - 1, b, nx, nz);
                        Relax(a, b, a - 1, b - 1, nx, nz);
                        Relax(a, b, a, b - 1, nx, nz);
                        Relax(a, b, a + 1, b - 1, nx, nz);
                    }
                }

                for (int b = nz - 1; b >= 0; b--)
                {
                    for (int a = nx - 1; a >= 0; a--)
                    {
                        Relax(a, b, a + 1, b, nx, nz);
                        Relax(a, b, a + 1, b + 1, nx, nz);
                        Relax(a, b, a, b + 1, nx, nz);
                        Relax(a, b, a - 1, b + 1, nx, nz);
                    }
                }

                // The 8 m detail cells of this window that a shaped map cell touches.
                float reach = StripMetres + TaperMetres;
                float detailCell = TerrainDetail.Metres(TerrainDetail.CellHalves);
                int ci0 = (int)Math.Floor((x0 - detail.MinX) / detailCell + 1e-4), cj0 = (int)Math.Floor((z0 - detail.MinZ) / detailCell + 1e-4);
                int ci1 = (int)Math.Ceiling((x1 - detail.MinX) / detailCell - 1e-4) - 1, cj1 = (int)Math.Ceiling((z1 - detail.MinZ) / detailCell - 1e-4) - 1;
                int cw = ci1 - ci0 + 1, ch = cj1 - cj0 + 1;
                if (cw <= 0 || ch <= 0) return;
                if (m_Cells.Length < cw * ch) m_Cells = new bool[cw * ch];
                bool[] cells = m_Cells;
                Array.Clear(cells, 0, cw * ch);
                bool any = false;
                for (int b = 0; b + 1 < nz; b++)
                {
                    for (int a = 0; a + 1 < nx; a++)
                    {
                        int k00 = b * nx + a;
                        int near = Math.Min(Math.Min(distance[k00], distance[k00 + 1]), Math.Min(distance[k00 + nx], distance[k00 + nx + 1]));
                        if (near * cell >= reach) continue;
                        float mx0 = (i0 + a) * cell, mz0 = (j0 + b) * cell; // from the map's corner
                        int fa = Math.Max(ci0, (int)Math.Floor(mx0 / detailCell)), la = Math.Min(ci1, (int)Math.Ceiling((mx0 + cell) / detailCell) - 1);
                        int fb = Math.Max(cj0, (int)Math.Floor(mz0 / detailCell)), lb = Math.Min(cj1, (int)Math.Ceiling((mz0 + cell) / detailCell) - 1);
                        for (int cj = fb; cj <= lb; cj++)
                        {
                            for (int ci = fa; ci <= la; ci++)
                            {
                                cells[(cj - cj0) * cw + (ci - ci0)] = true;
                                any = true;
                            }
                        }
                    }
                }

                if (!any) return;

                void Rows(int cj, List<(int first, int last)> spans)
                {
                    if (cj < cj0 || cj > cj1) return;
                    int start = -1;
                    for (int ci = ci0; ci <= ci1 + 1; ci++)
                    {
                        bool on = ci <= ci1 && cells[(cj - cj0) * cw + (ci - ci0)];
                        if (on && start < 0) start = ci;
                        else if (!on && start >= 0)
                        {
                            spans.Add((start, ci - 1));
                            start = -1;
                        }
                    }
                }

                int Finer(float wx, float wz)
                {
                    // The kind of the shore nearest the cell's middle.
                    int a = (int)Math.Round((wx + detailCell * 0.5f - detail.MinX) / cell) - i0;
                    int b = (int)Math.Round((wz + detailCell * 0.5f - detail.MinZ) / cell) - j0;
                    a = Math.Max(0, Math.Min(nx - 1, a));
                    b = Math.Max(0, Math.Min(nz - 1, b));
                    int k = b * nx + a;
                    return distance[k] <= r ? SpacingFor((ShoreKind)kinds[k]) : 0;
                }

                m_Points.Clear();
                detail.Plan(x0, z0, x1, z1, TerrainDetail.TwoMetres, m_Points.Add, Finer, Rows);
                m_Writes.Clear();
                foreach (DetailPoint p in m_Points)
                {
                    detail.SamplePosition(p.Grid, p.Sx, p.Sz, out float x, out float z);
                    if (Residual(detail, map, x, z, i0, j0, nx, nz, reach, out float value)) m_Writes.Add((p.Grid, p.Sx, p.Sz, value));
                }

                foreach ((int grid, int sx, int sz, float value) in TerrainDetail.CoarseFirst(m_Writes, w => w.grid))
                {
                    detail.SetResidual(grid, sx, sz, value);
                    result.Samples++;
                }

                void Relax(int a, int b, int na, int nb, int w, int h)
                {
                    if (na < 0 || nb < 0 || na >= w || nb >= h) return;
                    int k = b * w + a, kn = nb * w + na;
                    int d = distance[kn] + 1;
                    if (d > far) return;
                    if (d < distance[k])
                    {
                        distance[k] = d;
                        level[k] = level[kn];
                        kinds[k] = kinds[kn];
                    }
                    else if (d == distance[k])
                    {
                        if (level[kn] > level[k]) level[k] = level[kn];
                        if (kinds[kn] > kinds[k]) kinds[k] = kinds[kn];
                    }
                }
            }

            /// <summary>Whether the map cell (i, j) has its minimum corner in the window, so each is counted once.</summary>
            static bool Holds(TerrainDetail detail, int i, int j, float x0, float z0, float x1, float z1)
            {
                float x = detail.MinX + i * detail.CellSize, z = detail.MinZ + j * detail.CellSize;
                bool lastX = x1 >= detail.MinX + detail.Width, lastZ = z1 >= detail.MinZ + detail.Length;
                return x >= x0 && (x < x1 || lastX) && z >= z0 && (z < z1 || lastZ);
            }

            /// <summary>
            /// The residual the shore gives the ground at a point, false where
            /// it is beyond the strip (where it is nought). The waterline is where the coarse ground
            /// meets the water level (both bilinear over the map's cells); the
            /// distance to it is that height over the slope there.
            /// </summary>
            bool Residual(TerrainDetail detail, IShoreGround map, float x, float z, int i0, int j0, int nx, int nz, float reach, out float value)
            {
                value = 0f;
                float cell = detail.CellSize;
                float u = (x - detail.MinX) / cell - i0, v = (z - detail.MinZ) / cell - j0;
                int a = Math.Max(0, Math.Min(nx - 2, (int)Math.Floor(u))), b = Math.Max(0, Math.Min(nz - 2, (int)Math.Floor(v)));
                float fx = Math.Max(0f, Math.Min(1f, u - a)), fz = Math.Max(0f, Math.Min(1f, v - b));
                int k00 = b * nx + a, k10 = k00 + 1, k01 = k00 + nx, k11 = k01 + 1;
                float d = Lerp(Lerp(m_Distance[k00], m_Distance[k10], fx), Lerp(m_Distance[k01], m_Distance[k11], fx), fz) * cell;
                if (d >= reach) return false; // beyond the strip: the coarse ground, as it is
                float weight = Math.Min(1f, (reach - d) / TaperMetres);

                float l00 = m_Level[k00], l10 = m_Level[k10], l01 = m_Level[k01], l11 = m_Level[k11];
                if (float.IsNaN(l00) || float.IsNaN(l10) || float.IsNaN(l01) || float.IsNaN(l11)) return false;
                float e00 = m_Ground[k00] - l00, e10 = m_Ground[k10] - l10, e01 = m_Ground[k01] - l01, e11 = m_Ground[k11] - l11;
                float e = Lerp(Lerp(e00, e10, fx), Lerp(e01, e11, fx), fz);
                float gx = Lerp(e10 - e00, e11 - e01, fz) / cell, gz = Lerp(e01 - e00, e11 - e10, fx) / cell;
                float slope = Math.Max(MinSlope, (float)Math.Sqrt(gx * gx + gz * gz));
                float s = e / slope; // metres from the waterline, positive on land
                float water = Lerp(Lerp(l00, l10, fx), Lerp(l01, l11, fx), fz);

                int nearest = (fz < 0.5f ? (fx < 0.5f ? k00 : k10) : (fx < 0.5f ? k01 : k11));
                Profile profile = ProfileFor((ShoreKind)m_Kind[nearest]);
                float coarse = map.Coarse(x, z);
                float target = s >= 0f
                    ? Math.Max(coarse, water + Math.Min(profile.Slope * s, profile.Rise))
                    : Math.Min(coarse, water - Math.Min(-profile.Slope * s, profile.Depth));
                value = (target - coarse) * weight;
                return true;
            }

            static float Lerp(float a, float b, float t) => a + (b - a) * t;
        }
    }
}
