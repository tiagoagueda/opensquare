using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The ground works are tried on before they are built (issue #1808): the
    /// same code that will shape the map shapes this copy, both layers at the
    /// spacing it really digs at, so what is asked about beforehand and what
    /// moves afterwards cannot differ. The map itself is only read. Pure.
    /// </summary>
    public sealed class TrialGround : IWaterworksDetailGround
    {
        /// <summary>Less than this is rounding, metres: a graded block is written whole, also where it stays as it was.</summary>
        const float RoundingM = 0.002f;

        readonly IPitGround m_Map;
        readonly TerrainDetail m_Before;
        readonly Dictionary<long, (float before, float after)> m_Coarse = new Dictionary<long, (float, float)>();
        float m_MinX = float.MaxValue, m_MinZ = float.MaxValue, m_MaxX = float.MinValue, m_MaxZ = float.MinValue;

        /// <param name="tiles">The detail tiles the works may write, with a tile round them.</param>
        public TrialGround(IPitGround map, IEnumerable<(int x, int z)> tiles)
        {
            m_Map = map;
            if (!((map as IWaterworksDetailGround)?.Detail is TerrainDetail detail)) return;
            var near = new List<(int x, int z)>(tiles);
            m_Before = detail.Copy(near);
            Detail = detail.Copy(near);
        }

        public TerrainDetail Detail { get; }
        public int SamplesX => m_Map.SamplesX;
        public int SamplesZ => m_Map.SamplesZ;
        public float MinX => m_Map.MinX;
        public float MinZ => m_Map.MinZ;
        public float CellSize => m_Map.CellSize;
        public PlayWater Water => null;
        public float OriginalY(int i, int j) => m_Map.OriginalY(i, j);
        public float Delta(int i, int j) => m_Coarse.TryGetValue(Key(i, j), out (float before, float after) d) ? d.after : m_Map.Delta(i, j);
        public void SetDelta(int i, int j, float value) =>
            m_Coarse[Key(i, j)] = (m_Coarse.TryGetValue(Key(i, j), out (float before, float after) d) ? d.before : m_Map.Delta(i, j), value);

        public void Commit(float minX, float minZ, float maxX, float maxZ)
        {
            Detail?.Commit();
            m_MinX = Math.Min(m_MinX, minX);
            m_MinZ = Math.Min(m_MinZ, minZ);
            m_MaxX = Math.Max(m_MaxX, maxX);
            m_MaxZ = Math.Max(m_MaxZ, maxZ);
        }

        /// <summary>How far the works tried here moved the ground. It keeps its answers when the map is dug afterwards.</summary>
        public MovedGround Moved()
        {
            if (m_MinX > m_MaxX) return new MovedGround(MinX, MinZ, CellSize);
            float cell = Detail != null && Detail.Allows(TerrainDetail.OneMetre) ? 1f : CellSize;
            return MovedGround.By(m_MinX, m_MinZ, m_MaxX, m_MaxZ, cell, (x, z) =>
            {
                float move = CoarseMove(x, z) + (Detail == null ? 0f : Detail.ResidualAt(x, z) - m_Before.ResidualAt(x, z));
                return Math.Abs(move) < RoundingM ? 0f : move;
            });
        }

        // The move of the map's own samples, between them as the ground lies.
        float CoarseMove(float x, float z)
        {
            if (m_Coarse.Count == 0) return 0f;
            float gx = Math.Max(0f, Math.Min(SamplesX - 1, (x - MinX) / CellSize)), gz = Math.Max(0f, Math.Min(SamplesZ - 1, (z - MinZ) / CellSize));
            int i = Math.Min((int)gx, SamplesX - 2), j = Math.Min((int)gz, SamplesZ - 2);
            float fx = gx - i, fz = gz - j;
            float At(int a, int b) => m_Coarse.TryGetValue(Key(a, b), out (float before, float after) d) ? d.after - d.before : 0f;
            float low = At(i, j) * (1f - fx) + At(i + 1, j) * fx, high = At(i, j + 1) * (1f - fx) + At(i + 1, j + 1) * fx;
            return low * (1f - fz) + high * fz;
        }

        static long Key(int i, int j) => ((long)j << 32) | (uint)i;
    }
}
