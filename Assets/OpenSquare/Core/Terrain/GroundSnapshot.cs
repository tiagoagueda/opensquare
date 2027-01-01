using System;
using System.Diagnostics;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// A copy of the ground in a box, for work off the main thread (#2068): the map itself keeps tiles in caches that only the
    /// main thread may touch. Taken in squares of 16 m, each as fine as the ground there is stored, so it gives the same heights
    /// between the samples as the map does, at a fraction of the reads; over several frames where it is large
    /// (<see cref="Take"/>). Never changes once taken. Unity-free.
    /// </summary>
    public sealed class GroundSnapshot
    {
        /// <summary>The side of its squares, metres: holds whole cells of every map spacing (4, 8, 16 m) and of the detail.</summary>
        public const int BlockMetres = 16;

        /// <summary>How fine it is at most, metres: kerbs and pads finer than that are evened out.</summary>
        public const float FinestMetres = 1f;

        /// <summary>The side of the squares closed ground is kept in, metres.</summary>
        const int ClosedMetres = 4, ClosedCells = BlockMetres / ClosedMetres;

        readonly float2 m_Corner, m_Min, m_Max;
        readonly int m_Nx, m_Nz;

        // By block: its heights, row by row along z, one more than its cells each way.
        readonly float[][] m_Heights;
        readonly bool[] m_Closed;   // by corner of the squares
        readonly int m_ClosedNx;

        /// <summary>Water and the map's edge as they were, kept apart from the heights for who wants to know whether they changed.</summary>
        public sealed class Water
        {
            internal bool[] Closed;
            internal int Nx;
            internal float2 Corner;

            /// <summary>Whether the same places are closed now.</summary>
            public bool IsStill(Func<float2, bool> closed)
            {
                for (int k = 0; k < Closed.Length; k++)
                {
                    if (Closed[k] != closed(At(Corner, Nx, k))) return false;
                }

                return true;
            }
        }

        /// <summary>The water of it, once it is taken.</summary>
        public Water WaterThen => new Water { Closed = m_Closed, Nx = m_ClosedNx, Corner = m_Corner };

        static float2 At(float2 corner, int nx, int k) => corner + new float2(k % nx, k / nx) * ClosedMetres;

        // Until it is taken.
        Func<float2, float> m_Height;
        Func<float4, float> m_Spacing;
        Func<float2, bool> m_IsClosed;
        int m_Taken;

        /// <param name="box">Min x, min z, max x, max z.</param>
        /// <param name="corner">Where the map's samples start: the squares lie on them.</param>
        /// <param name="height">The ground's height.</param>
        /// <param name="spacing">The finest distance between samples in a box (min x, min z, max x, max z), metres.</param>
        /// <param name="closed">Water, or off the map.</param>
        public GroundSnapshot(float4 box, float2 corner, Func<float2, float> height, Func<float4, float> spacing, Func<float2, bool> closed)
        {
            m_Min = box.xy;
            m_Max = box.zw;
            m_Corner = corner + math.floor((m_Min - corner) / BlockMetres) * BlockMetres;
            m_Nx = math.max(1, (int)math.ceil((m_Max.x - m_Corner.x) / BlockMetres));
            m_Nz = math.max(1, (int)math.ceil((m_Max.y - m_Corner.y) / BlockMetres));
            m_Heights = new float[m_Nx * m_Nz][];
            m_ClosedNx = m_Nx * ClosedCells + 1;
            m_Closed = new bool[m_ClosedNx * (m_Nz * ClosedCells + 1)];
            m_Height = height;
            m_Spacing = spacing;
            m_IsClosed = closed;
        }

        /// <summary>
        /// Copies on for about some milliseconds (at least one square); true once all of it is there, and only then may it be read.
        /// Who takes it over several frames looks whether the ground moved meanwhile (<see cref="GroundWatch"/>).
        /// </summary>
        public bool Take(double milliseconds = double.PositiveInfinity)
        {
            long start = Stopwatch.GetTimestamp();
            while (m_Taken < m_Heights.Length)
            {
                TakeBlock(m_Taken % m_Nx, m_Taken / m_Nx);
                m_Taken++;
                if ((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency >= milliseconds) break;
            }

            if (m_Taken < m_Heights.Length) return false;
            m_Height = null;   // no more of the map from here on
            m_Spacing = null;
            m_IsClosed = null;
            return true;
        }

        void TakeBlock(int i, int j)
        {
            float2 at = m_Corner + new float2(i, j) * BlockMetres;
            int cells = math.clamp((int)math.round(BlockMetres / m_Spacing(new float4(at, at + BlockMetres))), 1, (int)(BlockMetres / FinestMetres));
            float step = BlockMetres / (float)cells;
            var heights = new float[(cells + 1) * (cells + 1)];
            for (int z = 0; z <= cells; z++)
            {
                for (int x = 0; x <= cells; x++) heights[z * (cells + 1) + x] = m_Height(at + new float2(x, z) * step);
            }

            m_Heights[j * m_Nx + i] = heights;
            // The last corners each way are the next square's first.
            int nx = i == m_Nx - 1 ? ClosedCells : ClosedCells - 1, nz = j == m_Nz - 1 ? ClosedCells : ClosedCells - 1;
            for (int z = 0; z <= nz; z++)
            {
                for (int x = 0; x <= nx; x++) m_Closed[(j * ClosedCells + z) * m_ClosedNx + i * ClosedCells + x] = m_IsClosed(At(m_Corner, m_ClosedNx, (j * ClosedCells + z) * m_ClosedNx + i * ClosedCells + x));
            }
        }

        /// <summary>The ground's height; beyond the box that of its edge.</summary>
        public float HeightAt(float2 p)
        {
            float2 g = math.clamp((p - m_Corner) / BlockMetres, float2.zero, new float2(m_Nx, m_Nz));
            int i = math.min((int)g.x, m_Nx - 1), j = math.min((int)g.y, m_Nz - 1);
            float[] heights = m_Heights[j * m_Nx + i];
            int side = Side(heights.Length), cells = side - 1;
            float2 l = (g - new float2(i, j)) * cells;
            int x = math.min((int)l.x, cells - 1), z = math.min((int)l.y, cells - 1), k = z * side + x;
            l -= new float2(x, z);
            return math.lerp(math.lerp(heights[k], heights[k + 1], l.x), math.lerp(heights[k + side], heights[k + side + 1], l.x), l.y);
        }

        static int Side(int samples) => samples switch
        {
            4 => 2,
            9 => 3,
            25 => 5,
            81 => 9,
            289 => 17,
            _ => (int)math.round(math.sqrt(samples)),
        };

        /// <summary>Whether there is water within a few metres (a corner of the 4 m square it is in), or it is off the map or outside the box.</summary>
        public bool IsClosed(float2 p)
        {
            if (!(p.x >= m_Min.x && p.y >= m_Min.y && p.x <= m_Max.x && p.y <= m_Max.y)) return true;
            float2 c = (p - m_Corner) / ClosedMetres;
            int k = math.min((int)c.y, m_Nz * ClosedCells - 1) * m_ClosedNx + math.min((int)c.x, m_ClosedNx - 2);
            return m_Closed[k] || m_Closed[k + 1] || m_Closed[k + m_ClosedNx] || m_Closed[k + m_ClosedNx + 1];
        }
    }
}
