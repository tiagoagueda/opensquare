using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Ground the terraform brush works around (issue #1808, decided 28 Dec
    /// 2026): the plots of what stands there stay as they are, and the ground
    /// beside them may end no further above or below a plot's edge than an
    /// embankment of <see cref="Slope"/> reaches from it. The rule is about
    /// where the ground ends up, not about one step, so a brush held down never
    /// adds up to a sheer edge; a bigger change begins further from the plot.
    /// Ground that is steeper already may only come nearer to it.
    ///
    /// The one shape for the check, the price and the terraformer
    /// (<see cref="GroundMoves"/>, <see cref="Terraformer"/>), which ask the
    /// same of it in turn: it remembers its answers, so it holds for the ground
    /// as it is and is made anew once that has moved. Pure, and the same on
    /// every machine.
    /// </summary>
    public sealed class SparedGround
    {
        /// <summary>Steepest the brush leaves the ground beside a plot: a road's cuttings and embankments (1 up, 1.5 along).</summary>
        public const float Slope = CorridorShape.EmbankmentSlope;

        /// <summary>A change smaller than this is none, metres: what the detail layer ignores.</summary>
        const float LeastM = 0.001f;

        /// <summary>Metres a side of the squares shapes are found by.</summary>
        const float SquareM = 32f;

        sealed class Shape
        {
            public float[] Xs, Zs;

            /// <summary>Half the width of a street along its points; below zero for a plot's outline.</summary>
            public float Half;

            public float MinX, MinZ, MaxX, MaxZ;

            /// <summary>How many shapes were there before it.</summary>
            public int Index;

            /// <summary>Lowest and highest ground along its edge.</summary>
            public float Low = float.MaxValue, High = float.MinValue;
        }

        readonly Func<float, float, float> m_Ground;
        readonly float m_Far;
        readonly List<Shape> m_Shapes = new List<Shape>();
        readonly HashSet<object> m_Roads = new HashSet<object>();
        readonly Dictionary<(int, int), List<Shape>> m_Squares = new Dictionary<(int, int), List<Shape>>();

        /// <summary>Where a change asked about ends, as far as the first <see cref="Shapes"/> shapes go: only those added since are still to be looked at.</summary>
        struct Answer
        {
            public float Before, After;
            public int Shapes;

            /// <summary>Nothing moves there, whatever is spared besides.</summary>
            public bool Nothing;
        }

        readonly Dictionary<(float x, float z, float change, float reach, float moved, bool plotsOnly), Answer> m_Answers =
            new Dictionary<(float, float, float, float, float, bool), Answer>();

        /// <param name="groundAt">The ground as it is before the works.</param>
        /// <param name="farM">Further from a plot than this its edge holds nothing back (<see cref="FarM"/>).</param>
        public SparedGround(Func<float, float, float> groundAt, float farM)
        {
            m_Ground = groundAt;
            m_Far = Math.Max(1f, farM);
        }

        /// <summary>Nothing is spared.</summary>
        public bool None => m_Shapes.Count == 0;

        /// <summary>
        /// How far from a shape no sample moves at all, when samples lie
        /// <paramref name="stepM"/> apart: a square's diagonal, so that no
        /// ground of the shape's own moves between them.
        /// </summary>
        public static float ReachOf(float stepM) => stepM * 1.4143f;

        /// <summary>
        /// How far from the ground that moves a plot can still hold it back: as
        /// far as an embankment of all the difference in height reaches.
        /// </summary>
        /// <param name="heightsM">The difference between the highest and the lowest ground around, with the works.</param>
        public static float FarM(float heightsM, float stepM) => Math.Min(MostM, Math.Max(0f, heightsM) / Slope + ReachOf(stepM) + 8f);

        /// <summary>No plot further away than this is asked, metres: a hundred metres of height.</summary>
        public const float MostM = 150f;

        /// <summary>Spares a plot, by its outline's corners in order.</summary>
        public void AddPlot(float[] xs, float[] zs) => Add(xs, zs, -1f, 3);

        /// <summary>Spares a road or track with its bed, whoever it is (<paramref name="road"/>); false when it is spared already.</summary>
        public bool AddRoad(RoadOnGround road)
        {
            if (!m_Roads.Add(road)) return false;
            Add(road.Xs, road.Zs, road.HalfWidth, 2);
            return true;
        }

        /// <summary>Whether a road or track is among what is spared.</summary>
        public bool Holds(RoadOnGround road) => m_Roads.Contains(road);

        void Add(float[] xs, float[] zs, float half, int least)
        {
            if (xs == null || zs == null || xs.Length < least || xs.Length != zs.Length) return;
            var s = new Shape { Xs = xs, Zs = zs, Half = half, MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue };
            float wide = Math.Max(0f, half);
            for (int k = 0; k < xs.Length; k++)
            {
                s.MinX = Math.Min(s.MinX, xs[k] - wide);
                s.MinZ = Math.Min(s.MinZ, zs[k] - wide);
                s.MaxX = Math.Max(s.MaxX, xs[k] + wide);
                s.MaxZ = Math.Max(s.MaxZ, zs[k] + wide);
            }

            for (int k = half < 0f ? 0 : 1; k < xs.Length; k++)
            {
                int p = k == 0 ? xs.Length - 1 : k - 1;
                float dx = xs[k] - xs[p], dz = zs[k] - zs[p], len = (float)Math.Sqrt(dx * dx + dz * dz);
                int n = Math.Max(1, (int)Math.Ceiling(len / 2f));
                float nx = len > 0f ? -dz / len * wide : 0f, nz = len > 0f ? dx / len * wide : 0f;
                for (int q = 0; q <= n; q++)
                {
                    float x = xs[p] + dx * q / n, z = zs[p] + dz * q / n;
                    See(s, m_Ground(x + nx, z + nz));
                    if (wide > 0f) See(s, m_Ground(x - nx, z - nz));
                }
            }

            // What lies between the points looked at.
            s.Low -= 0.5f;
            s.High += 0.5f;
            s.Index = m_Shapes.Count;
            m_Shapes.Add(s);
            foreach (KeyValuePair<(int, int), List<Shape>> square in m_Squares)
            {
                if (Reaches(s, square.Key.Item1, square.Key.Item2)) square.Value.Add(s);
            }
        }

        static void See(Shape s, float height)
        {
            s.Low = Math.Min(s.Low, height);
            s.High = Math.Max(s.High, height);
        }

        /// <summary>
        /// How much of a change of the ground at a point is made.
        /// </summary>
        /// <param name="change">What the brush would do there, metres.</param>
        /// <param name="reachM">Nothing moves this near to what is spared (<see cref="ReachOf"/>, or a road's half width).</param>
        /// <param name="moved">How far the ground there has moved already by the same works.</param>
        /// <param name="plotsOnly">Whether to leave out the spared roads.</param>
        public float Limit(float x, float z, float change, float reachM, float moved = 0f, bool plotsOnly = false)
        {
            if (None || change == 0f || float.IsNaN(change)) return change;
            var asked = (x, z, change, reachM, moved, plotsOnly);
            if (!m_Answers.TryGetValue(asked, out Answer a))
            {
                a.Before = m_Ground(x, z) + moved;
                a.After = a.Before + change;
            }

            if (a.Nothing) return 0f;
            if (a.Shapes < m_Shapes.Count)
            {
                Narrow(ref a, x, z, change > 0f, reachM, plotsOnly);
                a.Shapes = m_Shapes.Count;
                m_Answers[asked] = a;
            }

            return a.Nothing ? 0f : a.After - a.Before;
        }

        /// <summary>Holds a change back for the shapes added since it was last asked about.</summary>
        void Narrow(ref Answer a, float x, float z, bool up, float reachM, bool plotsOnly)
        {
            List<Shape> near = Near(x, z);
            int first = near.Count;
            while (first > 0 && near[first - 1].Index >= a.Shapes) first--;
            for (int k = first; k < near.Count; k++)
            {
                Shape s = near[k];
                if (plotsOnly && s.Half >= 0f) continue;
                float bx = Math.Max(0f, Math.Max(s.MinX - x, x - s.MaxX)), bz = Math.Max(0f, Math.Max(s.MinZ - z, z - s.MaxZ));
                float least = Math.Max(0f, (float)Math.Sqrt(bx * bx + bz * bz) - reachM) * Slope;
                if (least > 0f && a.After <= s.Low + least && a.After >= s.High - least) continue; // cannot bind, however its edge lies
                float distance = Nearest(s, x, z, out float ex, out float ez);
                if (distance > m_Far) continue;
                if (distance > reachM)
                {
                    float edge = m_Ground(ex, ez), room = (distance - reachM) * Slope;
                    a.After = up ? Math.Min(a.After, Math.Max(a.Before, edge + room)) : Math.Max(a.After, Math.Min(a.Before, edge - room));
                    if (Math.Abs(a.After - a.Before) >= LeastM) continue;
                }

                a.Nothing = true;
                return;
            }
        }

        /// <summary>Whether a point lies on, or within <paramref name="marginM"/> of, a spared plot.</summary>
        public bool OnPlot(float x, float z, float marginM)
        {
            foreach (Shape s in Near(x, z))
            {
                if (s.Half < 0f && x >= s.MinX - marginM && x <= s.MaxX + marginM && z >= s.MinZ - marginM && z <= s.MaxZ + marginM &&
                    Nearest(s, x, z, out _, out _) <= marginM) return true;
            }

            return false;
        }

        List<Shape> Near(float x, float z)
        {
            int a = (int)Math.Floor(x / SquareM), b = (int)Math.Floor(z / SquareM);
            if (m_Squares.TryGetValue((a, b), out List<Shape> found)) return found;
            m_Squares[(a, b)] = found = new List<Shape>();
            foreach (Shape s in m_Shapes)
            {
                if (Reaches(s, a, b)) found.Add(s);
            }

            return found;
        }

        /// <summary>Whether a shape may hold back something in a square.</summary>
        bool Reaches(Shape s, int a, int b) =>
            s.MaxX >= a * SquareM - m_Far && s.MinX <= (a + 1) * SquareM + m_Far && s.MaxZ >= b * SquareM - m_Far && s.MinZ <= (b + 1) * SquareM + m_Far;

        /// <summary>How far a point is from a shape (0 within it), and the point of its edge nearest to it.</summary>
        static float Nearest(Shape s, float x, float z, out float ex, out float ez)
        {
            bool plot = s.Half < 0f, inside = false;
            float best = float.MaxValue;
            ex = s.Xs[0];
            ez = s.Zs[0];
            for (int k = plot ? 0 : 1; k < s.Xs.Length; k++)
            {
                int p = k == 0 ? s.Xs.Length - 1 : k - 1;
                float ax = s.Xs[p], az = s.Zs[p], dx = s.Xs[k] - ax, dz = s.Zs[k] - az, len2 = dx * dx + dz * dz;
                float t = len2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / len2)) : 0f;
                float px = ax + dx * t, pz = az + dz * t, d2 = (x - px) * (x - px) + (z - pz) * (z - pz);
                if (d2 < best)
                {
                    best = d2;
                    ex = px;
                    ez = pz;
                }

                if (plot && s.Zs[k] > z != az > z && x < (ax - s.Xs[k]) * (z - s.Zs[k]) / (az - s.Zs[k]) + s.Xs[k]) inside = !inside;
            }

            float distance = (float)Math.Sqrt(best);
            if (plot) return inside ? 0f : distance;
            if (distance <= s.Half) return 0f;
            ex += (x - ex) * s.Half / distance; // its kerb
            ez += (z - ez) * s.Half / distance;
            return distance - s.Half;
        }
    }
}
