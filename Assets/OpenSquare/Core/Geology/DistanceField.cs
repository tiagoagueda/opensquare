using System;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// Distance from each point of a grid to the nearest marked one, exact
    /// (Felzenszwalb and Huttenlocher, "Distance transforms of sampled
    /// functions", 2012: one pass along the rows, one along the columns).
    /// </summary>
    public static class DistanceField
    {
        /// <summary>Distances in metres; infinity everywhere when nothing is marked.</summary>
        public static float[] To(bool[] marked, int width, int height, float cell)
        {
            const double far = 1e18;
            var d = new double[marked.Length];
            for (int n = 0; n < d.Length; n++) d[n] = marked[n] ? 0.0 : far;
            int longest = Math.Max(width, height);
            var f = new double[longest];
            var v = new int[longest];
            var z = new double[longest + 1];
            for (int j = 0; j < height; j++) Line(d, j * width, 1, width, f, v, z);
            for (int i = 0; i < width; i++) Line(d, i, width, height, f, v, z);
            var metres = new float[d.Length];
            for (int n = 0; n < d.Length; n++) metres[n] = d[n] >= far * 0.5 ? float.PositiveInfinity : (float)Math.Sqrt(d[n]) * cell;
            return metres;
        }

        /// <summary>Where the parabolas of two points of a line cross.</summary>
        static double Meet(double[] f, int p, int q) => (f[q] - f[p] + (double)q * q - (double)p * p) / (2.0 * (q - p));

        static void Line(double[] d, int start, int stride, int count, double[] f, int[] v, double[] z)
        {
            for (int q = 0; q < count; q++) f[q] = d[start + q * stride];
            int k = 0;
            v[0] = 0;
            z[0] = double.NegativeInfinity;
            z[1] = double.PositiveInfinity;
            for (int q = 1; q < count; q++)
            {
                double s = Meet(f, v[k], q);
                while (s <= z[k])
                {
                    k--;
                    s = Meet(f, v[k], q);
                }

                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = double.PositiveInfinity;
            }

            k = 0;
            for (int q = 0; q < count; q++)
            {
                while (z[k + 1] < q) k++;
                double off = q - v[k];
                d[start + q * stride] = off * off + f[v[k]];
            }
        }
    }
}
