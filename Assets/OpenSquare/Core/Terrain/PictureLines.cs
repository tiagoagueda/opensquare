using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Lines on a small picture of a map (issue #1822): how much of each pixel a river or a road covers. A line is
    /// never thinner than asked for in pixels, so a stream of 10 m still shows, whole, on a map of 50 km.
    /// Unity-free; tested in .NET.
    /// </summary>
    public sealed class PictureLines
    {
        readonly int m_Columns, m_Rows;
        readonly double m_Width, m_Length;

        /// <summary>The cover of each pixel, 0 to 1, row by row from the south-west; null until a line touches the picture.</summary>
        public float[] Cover { get; private set; }

        /// <summary>For a picture of a map <paramref name="width"/> x <paramref name="length"/> metres, its middle at (0, 0).</summary>
        public PictureLines(int columns, int rows, double width, double length)
        {
            m_Columns = columns;
            m_Rows = rows;
            m_Width = width;
            m_Length = length;
        }

        /// <summary>Adds a straight stretch, metres, at least <paramref name="leastPixels"/> wide.</summary>
        public void Add(double ax, double az, double bx, double bz, double width, double leastPixels)
        {
            double perPixel = m_Width / m_Columns;
            double half = Math.Max(width / perPixel, leastPixels) * 0.5;
            // In pixels, the middle of pixel (i, j) at (i, j).
            double x0 = (ax / m_Width + 0.5) * m_Columns - 0.5, z0 = (az / m_Length + 0.5) * m_Rows - 0.5;
            double x1 = (bx / m_Width + 0.5) * m_Columns - 0.5, z1 = (bz / m_Length + 0.5) * m_Rows - 0.5;
            double reach = half + 0.5;
            int i0 = (int)Math.Max(0, Math.Ceiling(Math.Min(x0, x1) - reach)), i1 = (int)Math.Min(m_Columns - 1, Math.Floor(Math.Max(x0, x1) + reach));
            int j0 = (int)Math.Max(0, Math.Ceiling(Math.Min(z0, z1) - reach)), j1 = (int)Math.Min(m_Rows - 1, Math.Floor(Math.Max(z0, z1) + reach));
            double dx = x1 - x0, dz = z1 - z0, squared = dx * dx + dz * dz;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    double t = squared < 1e-12 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((i - x0) * dx + (j - z0) * dz) / squared));
                    double ox = i - (x0 + dx * t), oz = j - (z0 + dz * t);
                    double cover = Math.Min(1.0, reach - Math.Sqrt(ox * ox + oz * oz));
                    if (cover <= 0.0) continue;
                    Cover ??= new float[m_Columns * m_Rows];
                    int c = j * m_Columns + i;
                    Cover[c] = Math.Max(Cover[c], (float)cover); // where stretches meet, once
                }
            }
        }

        /// <summary>Adds a line through these points.</summary>
        public void Add(IReadOnlyList<(double X, double Z)> points, double width, double leastPixels)
        {
            for (int i = 1; i < points.Count; i++) Add(points[i - 1].X, points[i - 1].Z, points[i].X, points[i].Z, width, leastPixels);
        }
    }
}
