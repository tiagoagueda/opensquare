using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// How far works would move the ground, metres (up positive), on a grid of
    /// samples; between them it is interpolated as the terrain is. Only the
    /// samples that move are kept, so a canal across a map costs its own strip
    /// and not the map. What <see cref="GroundStanding"/> judges (issue #1808).
    /// Pure.
    /// </summary>
    public sealed class MovedGround
    {
        readonly Dictionary<long, float> m_Moves = new Dictionary<long, float>();

        /// <summary>World position of sample (0, 0), and metres between samples.</summary>
        public readonly float OriginX, OriginZ, Cell;

        int m_MinI = int.MaxValue, m_MinJ = int.MaxValue, m_MaxI = int.MinValue, m_MaxJ = int.MinValue;

        public MovedGround(float originX, float originZ, float cell)
        {
            OriginX = originX;
            OriginZ = originZ;
            Cell = cell > 0f ? cell : 1f;
        }

        /// <summary>
        /// Layer 1 as a plan would leave it: <paramref name="changes"/> gives
        /// samples their new delta (a wall's, canal's or pit's <c>Changes</c>).
        /// </summary>
        public static MovedGround Of(IPitGround g, IReadOnlyList<(int i, int j, float delta)> changes)
        {
            var moved = new MovedGround(g.MinX, g.MinZ, g.CellSize);
            foreach ((int i, int j, float delta) in changes) moved.Set(i, j, delta - g.Delta(i, j));
            return moved;
        }

        /// <summary>The move of every sample of an area, <paramref name="step"/> metres apart, by its place.</summary>
        public static MovedGround Shaped(float minX, float minZ, float maxX, float maxZ, float step, Func<float, float, float> metres)
        {
            var moved = new MovedGround(minX, minZ, step);
            int w = (int)Math.Ceiling((maxX - minX) / moved.Cell), h = (int)Math.Ceiling((maxZ - minZ) / moved.Cell);
            for (int j = 0; j <= h; j++)
            for (int i = 0; i <= w; i++) moved.Set(i, j, metres(minX + i * moved.Cell, minZ + j * moved.Cell));
            return moved;
        }

        /// <summary>
        /// A move worked out where it is asked for, within an area: ground shaped
        /// finer than the map's samples, exactly as it will lie (<see cref="TrialGround"/>).
        /// </summary>
        /// <param name="cell">How fine the shape is, metres: how close together it is looked at.</param>
        public static MovedGround By(float minX, float minZ, float maxX, float maxZ, float cell, Func<float, float, float> metres)
        {
            var moved = new MovedGround(minX, minZ, cell) { m_By = metres };
            moved.m_MinI = 1;
            moved.m_MinJ = 1;
            moved.m_MaxI = Math.Max(1, (int)Math.Ceiling((maxX - minX) / moved.Cell) - 1);
            moved.m_MaxJ = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / moved.Cell) - 1);
            return moved;
        }

        Func<float, float, float> m_By;

        /// <summary>Sets how far sample (i, j) moves.</summary>
        public void Set(int i, int j, float metres)
        {
            if (float.IsNaN(metres) || metres == 0f) return;
            m_Moves[Key(i, j)] = metres;
            m_MinI = Math.Min(m_MinI, i);
            m_MinJ = Math.Min(m_MinJ, j);
            m_MaxI = Math.Max(m_MaxI, i);
            m_MaxJ = Math.Max(m_MaxJ, j);
        }

        /// <summary>Nothing moves.</summary>
        public bool None => m_By == null && m_Moves.Count == 0;

        /// <summary>The area that moves: a sample beyond the last that does, each way. Nothing moves outside it.</summary>
        public float MinX => None ? OriginX : OriginX + (m_MinI - 1) * Cell;
        public float MinZ => None ? OriginZ : OriginZ + (m_MinJ - 1) * Cell;
        public float MaxX => None ? OriginX : OriginX + (m_MaxI + 1) * Cell;
        public float MaxZ => None ? OriginZ : OriginZ + (m_MaxJ + 1) * Cell;

        /// <summary>How far the ground at (x, z) moves, metres.</summary>
        public float At(float x, float z)
        {
            if (None || !(x > MinX) || !(x < MaxX) || !(z > MinZ) || !(z < MaxZ)) return 0f;
            if (m_By != null) return m_By(x, z);
            float fx = (x - OriginX) / Cell, fz = (z - OriginZ) / Cell;
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fz);
            float tx = fx - i, tz = fz - j;
            float a = Sample(i, j), b = Sample(i + 1, j), c = Sample(i, j + 1), d = Sample(i + 1, j + 1);
            float low = a + (b - a) * tx, high = c + (d - c) * tx;
            return low + (high - low) * tz;
        }

        float Sample(int i, int j) => m_Moves.TryGetValue(Key(i, j), out float m) ? m : 0f;

        static long Key(int i, int j) => ((long)j << 32) | (uint)i;
    }
}
