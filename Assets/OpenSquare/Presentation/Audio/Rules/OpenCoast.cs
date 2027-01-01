using System;
using System.Collections.Generic;

namespace OpenSquare.Presentation.Audio
{
    public enum WaterHere : byte
    {
        Dry,

        /// <summary>The sea, or water that is level with it: a harbour, a lagoon, a river's mouth.</summary>
        Sea,

        /// <summary>A river or lake with a level of its own.</summary>
        Inland,

        /// <summary>Past the map's edge.</summary>
        Outside,
    }

    /// <summary>Reads the map's water for <see cref="OpenCoast"/>.</summary>
    public interface IWaterProbe
    {
        /// <param name="step">How far apart the places asked for are, metres: the map may answer from ground that coarse.</param>
        WaterHere At(float x, float z, float step);

        /// <summary>Whether the map knows the inland water here for a lake, a pond or a basin.</summary>
        bool KnownStill(float x, float z);
    }

    /// <summary>
    /// Where waves break and where water lies still (#1932). Water level with
    /// the sea has surf only where it is open: where the sea goes on for
    /// <see cref="Reach"/> metres, or to the edge of the map, over a wide
    /// enough arc. A harbour basin, a lagoon or a river mouth has at most a
    /// narrow way out. Inland water is still where it is a lake by the map, or
    /// by its shape.
    ///
    /// Each square of <see cref="CellSize"/> metres is judged once, when it is
    /// first asked for, and kept until the water changes; then the old answer
    /// stands until it is judged again. At most <see cref="Budget"/> squares
    /// are judged per pass; a new one beyond that answers as the last one
    /// judged, until its turn comes. Unity-free.
    /// </summary>
    public sealed class OpenCoast
    {
        public const float CellSize = 64f;

        /// <summary>The sea is open where it goes on this far, metres.</summary>
        public const float Reach = 15000f;

        public const int Directions = 16;

        /// <summary>Squares judged per pass at most: one to four thousand look-ups each.</summary>
        public const int Budget = 4;

        /// <summary>Most squares remembered; past it all are judged anew.</summary>
        public const int MaxCells = 8192;

        /// <summary>Inland water this wide is still whatever its length, metres; so is any not much longer than wide.</summary>
        public const float WideWater = 250f;
        public const float LongWater = 2.5f;
        const float StillReach = 1000f;

        struct Cell
        {
            public float Value;
            public uint Epoch;
        }

        static readonly float[] s_X = new float[Directions], s_Z = new float[Directions];

        readonly Dictionary<long, Cell> m_Sea = new Dictionary<long, Cell>();
        readonly Dictionary<long, Cell> m_Inland = new Dictionary<long, Cell>();
        readonly float[] m_Free = new float[Directions];
        float m_LastSea = 0.5f, m_LastInland = 0.5f;
        uint m_Epoch;
        int m_Left;

        /// <summary>Squares judged since the start, for tests.</summary>
        public int Judged { get; private set; }

        static OpenCoast()
        {
            for (int d = 0; d < Directions; d++)
            {
                s_X[d] = MathF.Sin(d * 2f * MathF.PI / Directions);
                s_Z[d] = MathF.Cos(d * 2f * MathF.PI / Directions);
            }
        }

        /// <summary>A new round of questions: <see cref="Budget"/> squares may be judged again.</summary>
        public void BeginPass() => m_Left = Budget;

        /// <summary>The water or its shores changed: every square is judged again in its turn.</summary>
        public void WaterChanged() => m_Epoch++;

        /// <summary>Another map.</summary>
        public void Clear()
        {
            m_Sea.Clear();
            m_Inland.Clear();
            m_LastSea = m_LastInland = 0.5f;
        }

        /// <summary>How open the sea is at a place in it: 0 (sheltered) to 1 (open coast).</summary>
        public float Openness(IWaterProbe probe, float x, float z) => Ask(m_Sea, ref m_LastSea, probe, x, z, true);

        /// <summary>How still inland water is at a place in it: 0 (a river) to 1 (a lake).</summary>
        public float Stillness(IWaterProbe probe, float x, float z) => Ask(m_Inland, ref m_LastInland, probe, x, z, false);

        float Ask(Dictionary<long, Cell> cells, ref float last, IWaterProbe probe, float x, float z, bool sea)
        {
            long key = ((long)(int)MathF.Floor(x / CellSize) << 32) ^ (uint)(int)MathF.Floor(z / CellSize);
            bool known = cells.TryGetValue(key, out Cell cell);
            if (known && cell.Epoch == m_Epoch) return cell.Value;
            if (m_Left <= 0) return known ? cell.Value : last;
            m_Left--;
            Judged++;
            if (cells.Count >= MaxCells) cells.Clear();
            last = sea ? JudgeSea(probe, x, z) : JudgeInland(probe, x, z);
            cells[key] = new Cell { Value = last, Epoch = m_Epoch };
            return last;
        }

        /// <summary>From the widest arc of neighbouring directions in which the sea is open: none up to 2 of 16, all from 5 (about 110 degrees).</summary>
        public static float OpenShare(int widest) => Math.Clamp((widest - 2) / 3f, 0f, 1f);

        float JudgeSea(IWaterProbe probe, float x, float z)
        {
            int widest = 0, run = 0;
            // Round and on, so an arc over north counts as one; done as soon as it is wide enough.
            for (int i = 0; i < Directions * 2 && widest < 5; i++)
            {
                int d = i % Directions;
                if (i < Directions) m_Free[d] = SeaOpens(probe, x, z, s_X[d], s_Z[d]) ? 1f : 0f;
                run = m_Free[d] > 0f ? run + 1 : 0;
                widest = Math.Max(widest, run);
            }

            return OpenShare(widest);
        }

        /// <summary>Whether the sea goes on to the reach or the map's edge. Small steps first: a mole is narrow.</summary>
        static bool SeaOpens(IWaterProbe probe, float x, float z, float dx, float dz)
        {
            for (float far = 8f; far < Reach;)
            {
                float step = far < 1000f ? 8f : far < 6000f ? 64f : 256f;
                WaterHere here = probe.At(x + dx * far, z + dz * far, step);
                if (here == WaterHere.Outside) return true;
                if (here != WaterHere.Sea) return false;
                far += step;
            }

            return true;
        }

        float JudgeInland(IWaterProbe probe, float x, float z)
        {
            if (probe.KnownStill(x, z)) return 1f;
            for (int d = 0; d < Directions; d++)
            {
                float far = 8f;
                while (far < StillReach && probe.At(x + s_X[d] * far, z + s_Z[d] * far, far < 64f ? 8f : 16f) == WaterHere.Inland) far += far < 64f ? 8f : 16f;
                m_Free[d] = far;
            }

            float width = float.PositiveInfinity, length = 0f;
            for (int d = 0; d < Directions / 2; d++)
            {
                float across = m_Free[d] + m_Free[d + Directions / 2];
                width = Math.Min(width, across);
                length = Math.Max(length, across);
            }

            return width >= WideWater || length <= width * LongWater ? 1f : 0f;
        }
    }
}
