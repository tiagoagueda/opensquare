using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// A grid of sea-floor heights in longitude and latitude (issue #1266):
    /// metres, negative below the sea, NaN where it has no data.
    /// </summary>
    public interface IDepthGrid
    {
        /// <summary>The height at a point, smoothly resampled; NaN outside the grid or where it has no data.</summary>
        float Sample(double lon, double lat);

        /// <summary>The grid's extent in degrees: west, south, east, north.</summary>
        double West { get; }
        double South { get; }
        double East { get; }
        double North { get; }
    }

    /// <summary>One source's grid as the sea floor uses it.</summary>
    public sealed class SeaFloorLayer
    {
        public readonly IDepthGrid Grid;

        /// <summary>
        /// The size of the source's own cells, in metres (not of the file,
        /// which may be resampled finer): the shore is blended over about
        /// this distance, as a coarse grid cannot tell where the coast is.
        /// </summary>
        public readonly float CellMetres;

        /// <summary>
        /// Whether its depths are below a chart datum near the lowest tide
        /// (EMODnet's LAT where the tide is large) rather than mean sea level;
        /// they are then lowered by the tide's fall to stand on mean sea level.
        /// </summary>
        public readonly bool ChartDatum;

        public readonly string Name;

        public SeaFloorLayer(IDepthGrid grid, float cellMetres, bool chartDatum = false, string name = null)
        {
            Grid = grid ?? throw new ArgumentNullException(nameof(grid));
            CellMetres = Math.Max(1f, cellMetres);
            ChartDatum = chartDatum;
            Name = name ?? string.Empty;
        }
    }

    /// <summary>
    /// The real sea floor of a map (issue #1266): depths from open sea-floor
    /// grids, merged into the land's elevation where the ground is the sea.
    /// Layers come coarse first (a global grid), finer after (a regional one);
    /// a finer layer wins where it has data, faded into the one under it over
    /// its last few cells so its edge leaves no step. Near the shore the
    /// depth is blended up to just under the low-tide line, so the coast
    /// gets no cliff from a grid too coarse to see it, and the floor is
    /// never above that line. Unity-free.
    /// </summary>
    public sealed class SeaFloorModel
    {
        /// <summary>The floor is at least this far under the lowest tide, metres.</summary>
        public const float BelowLowWater = 0.5f;

        /// <summary>The shortest and longest distance from the shore over which the depth is blended in, metres.</summary>
        public const float MinBlend = 60f;
        public const float MaxBlend = 400f;

        /// <summary>A finer layer is faded into the one under it over this many of its own cells from its edge.</summary>
        public const float FeatherCells = 3f;

        readonly List<SeaFloorLayer> m_Layers;

        /// <summary>How far the lowest tide falls below mean sea level, metres.</summary>
        public readonly float LowWaterFall;

        /// <summary>The floor where no layer has data, metres (the flat floor of maps without sea-floor data).</summary>
        public readonly float FlatFloor;

        public SeaFloorModel(IEnumerable<SeaFloorLayer> layers, float lowWaterFall, float flatFloor = -4f)
        {
            m_Layers = layers != null ? new List<SeaFloorLayer>(layers) : new List<SeaFloorLayer>();
            m_Layers.RemoveAll(l => l == null);
            LowWaterFall = Math.Max(0f, lowWaterFall);
            FlatFloor = flatFloor;
        }

        public IReadOnlyList<SeaFloorLayer> Layers => m_Layers;

        /// <summary>The highest the floor may be: just under the lowest tide, metres from mean sea level.</summary>
        public float Ceiling => -(LowWaterFall + BelowLowWater);

        /// <summary>
        /// The grids' height at a point, from mean sea level (NaN where none
        /// has data), and the cell size of the finest layer that gave it.
        /// </summary>
        public float GridHeight(double lon, double lat, out float cellMetres)
        {
            float value = float.NaN;
            cellMetres = MaxBlend;
            foreach (SeaFloorLayer layer in m_Layers)
            {
                float v = layer.Grid.Sample(lon, lat);
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                if (layer.ChartDatum) v -= LowWaterFall;
                float w = float.IsNaN(value) ? 1f : EdgeWeight(layer.Grid, lon, lat);
                if (w <= 0f) continue;
                value = float.IsNaN(value) ? v : value + (v - value) * w;
                cellMetres = layer.CellMetres;
            }

            return value;
        }

        /// <summary>
        /// The sea floor at a point of the sea, metres from mean sea level:
        /// <paramref name="shoreMetres"/> is how far the point is from land.
        /// </summary>
        public float Floor(double lon, double lat, float shoreMetres)
        {
            float ceiling = Ceiling;
            float grid = GridHeight(lon, lat, out float cell);
            if (float.IsNaN(grid))
            {
                return Math.Min(FlatFloor, ceiling);
            }

            float deep = Math.Min(grid, ceiling);
            float blend = Math.Max(MinBlend, Math.Min(MaxBlend, cell));
            float t = SmoothStep(shoreMetres / blend);
            return ceiling + (deep - ceiling) * t;
        }

        /// <summary>How much a finer layer counts at a point: 1 inside it, falling to 0 at its edge over <see cref="FeatherCells"/> of its cells.</summary>
        static float EdgeWeight(IDepthGrid grid, double lon, double lat)
        {
            double width = grid.East - grid.West, height = grid.North - grid.South;
            if (!(width > 0) || !(height > 0)) return 1f;
            double inside = Math.Min(Math.Min(lon - grid.West, grid.East - lon), Math.Min(lat - grid.South, grid.North - lat));
            // The feather is a share of the grid's extent when its cell size is unknown: a 64th of its smaller side, at least.
            double feather = Math.Max(Math.Min(width, height) / 64.0, 1e-9);
            if (grid is ICellSize sized) feather = Math.Max(sized.CellDegrees * FeatherCells, 1e-9);
            return (float)Math.Max(0.0, Math.Min(1.0, inside / feather));
        }

        static float SmoothStep(float x)
        {
            if (!(x > 0f)) return 0f;
            if (x >= 1f) return 1f;
            return x * x * (3f - 2f * x);
        }

        /// <summary>
        /// For each cell of a grid of sea (true) and land, the distance in
        /// metres to the nearest land cell; 0 on land. A grid with no land
        /// gives <see cref="NoShore"/> everywhere. Two chamfer passes,
        /// within a few percent of the true distance.
        /// </summary>
        /// <summary>The distance given where no land is in sight, metres: far past any blend.</summary>
        public const float NoShore = 1e7f;

        public static float[] ShoreDistance(bool[] sea, int width, int height, float spacing)
        {
            var d = new float[width * height];
            const float far = float.MaxValue / 4f;
            if (sea.Length < d.Length) throw new ArgumentException("The sea grid is smaller than its size.", nameof(sea));
            for (int k = 0; k < d.Length; k++) d[k] = sea[k] ? far : 0f;
            float straight = spacing, diagonal = spacing * 1.41421356f;

            void Relax(int k, int i, int j, int di, int dj, float step)
            {
                int ni = i + di, nj = j + dj;
                if (ni < 0 || nj < 0 || ni >= width || nj >= height) return;
                float v = d[nj * width + ni] + step;
                if (v < d[k]) d[k] = v;
            }

            for (int j = 0; j < height; j++)
            {
                for (int i = 0; i < width; i++)
                {
                    int k = j * width + i;
                    if (d[k] == 0f) continue;
                    Relax(k, i, j, -1, 0, straight);
                    Relax(k, i, j, 0, -1, straight);
                    Relax(k, i, j, -1, -1, diagonal);
                    Relax(k, i, j, 1, -1, diagonal);
                }
            }

            for (int j = height - 1; j >= 0; j--)
            {
                for (int i = width - 1; i >= 0; i--)
                {
                    int k = j * width + i;
                    if (d[k] == 0f) continue;
                    Relax(k, i, j, 1, 0, straight);
                    Relax(k, i, j, 0, 1, straight);
                    Relax(k, i, j, 1, 1, diagonal);
                    Relax(k, i, j, -1, 1, diagonal);
                }
            }

            for (int k = 0; k < d.Length; k++)
            {
                if (d[k] > NoShore) d[k] = NoShore;
            }

            return d;
        }

        /// <summary>A grid value at fractional cell (gx, gy), bilinear, clamped to the grid.</summary>
        public static float Bilinear(float[] grid, int width, int height, float gx, float gy)
        {
            gx = Math.Max(0f, Math.Min(width - 1, gx));
            gy = Math.Max(0f, Math.Min(height - 1, gy));
            int i0 = (int)gx, j0 = (int)gy;
            int i1 = Math.Min(i0 + 1, width - 1), j1 = Math.Min(j0 + 1, height - 1);
            float tx = gx - i0, ty = gy - j0;
            float a = Lerp(grid[j0 * width + i0], grid[j0 * width + i1], tx);
            float b = Lerp(grid[j1 * width + i0], grid[j1 * width + i1], tx);
            return Lerp(a, b, ty);
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }

    /// <summary>A depth grid that knows its cell size in degrees (for the feather at its edge).</summary>
    public interface ICellSize
    {
        double CellDegrees { get; }
    }

    /// <summary>A sea-floor GeoTIFF as a depth grid; values a file marks as no data are NaN.</summary>
    public sealed class TiffDepthGrid : IDepthGrid, ICellSize, IDisposable
    {
        readonly GeoTiff m_Tiff;

        public TiffDepthGrid(string path)
        {
            m_Tiff = new GeoTiff(path);
        }

        public float Sample(double lon, double lat) => m_Tiff.Covers(lon, lat) ? m_Tiff.Sample(lon, lat) : float.NaN;

        public double West => m_Tiff.MinLon;
        public double South => m_Tiff.MinLat;
        public double East => m_Tiff.MaxLon;
        public double North => m_Tiff.MaxLat;
        public double CellDegrees => Math.Max(m_Tiff.PixelLon, m_Tiff.PixelLat);

        public void Dispose() => m_Tiff.Dispose();
    }
}
