using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Chronicle
{
    /// <summary>One month of the city's growth (#712): what stood at the month's start.</summary>
    public struct GrowthMonth
    {
        /// <summary>Months since January 1970, as <see cref="Calendar.GameCalendar.MonthNumber"/>.</summary>
        public int Month;

        /// <summary>Squares of the growth map with a building in them.</summary>
        public int Cells;

        /// <summary>Buildings standing.</summary>
        public int Buildings;
    }

    /// <summary>
    /// The timelapse of the city (#712): a snapshot each month, played back as
    /// the city's growth. The map is cut into <see cref="Size"/> by
    /// <see cref="Size"/> squares and each square remembers the month a
    /// building first stood in it, so one small map holds every frame:
    /// frame m shows the squares first built in month m or earlier
    /// (<see cref="IsBuilt"/>). A list of months says how many squares and
    /// buildings each month had. A square whose buildings are all pulled down
    /// stays on the map: the timelapse shows how far the city reached.
    /// Output only: nothing in the simulation reads it back.
    /// </summary>
    public sealed class CityGrowth
    {
        /// <summary>Squares along each side of the growth map.</summary>
        public const int Size = 64;

        /// <summary>Months kept in the list (ten years of a month each, ten times over).</summary>
        public const int MaxMonths = 1200;

        /// <summary>Layout of <see cref="Write"/>.</summary>
        public const int Version = 1;

        readonly ushort[] m_First = new ushort[Size * Size]; // month number + 1 of the first building in the square, 0 for none
        readonly List<GrowthMonth> m_Months = new List<GrowthMonth>();
        readonly int[] m_Scratch = new int[Size * Size];

        /// <summary>The months recorded, oldest first.</summary>
        public IReadOnlyList<GrowthMonth> Months => m_Months;

        /// <summary>Metres a square is wide, for a map this many metres across.</summary>
        public static float CellMetres(float mapMetres) => mapMetres / Size;

        /// <summary>The square a point lies in, clamped to the map; the map is centred on the origin.</summary>
        public static int CellOf(float x, float z, float mapMetres)
        {
            float cell = CellMetres(mapMetres);
            int cx = Clamp((int)Math.Floor((x + mapMetres * 0.5f) / cell));
            int cz = Clamp((int)Math.Floor((z + mapMetres * 0.5f) / cell));
            return cz * Size + cx;
        }

        static int Clamp(int v) => v < 0 ? 0 : v >= Size ? Size - 1 : v;

        /// <summary>
        /// Records the month from where its buildings stand (the first
        /// <paramref name="count"/> entries of <paramref name="xs"/> and
        /// <paramref name="zs"/>, in metres). A month already recorded, or
        /// one before the last, is ignored, so a repeated call is harmless.
        /// </summary>
        public void Observe(int month, float[] xs, float[] zs, int count, float mapMetres)
        {
            if (month < 0 || month >= ushort.MaxValue) return;
            if (m_Months.Count > 0 && month <= m_Months[m_Months.Count - 1].Month) return;
            Array.Clear(m_Scratch, 0, m_Scratch.Length);
            for (int i = 0; i < count; i++)
            {
                if (float.IsNaN(xs[i]) || float.IsNaN(zs[i])) continue;
                m_Scratch[CellOf(xs[i], zs[i], mapMetres)]++;
            }

            int cells = 0;
            for (int c = 0; c < m_Scratch.Length; c++)
            {
                if (m_Scratch[c] == 0) continue;
                cells++;
                if (m_First[c] == 0) m_First[c] = (ushort)(month + 1);
            }

            m_Months.Add(new GrowthMonth { Month = month, Cells = cells, Buildings = count });
            if (m_Months.Count > MaxMonths) m_Months.RemoveAt(0);
        }

        /// <summary>Whether a square had a building by the end of <paramref name="month"/>.</summary>
        public bool IsBuilt(int cell, int month)
        {
            if ((uint)cell >= (uint)m_First.Length) return false;
            int first = m_First[cell];
            return first != 0 && first - 1 <= month;
        }

        /// <summary>The month a square first had a building, or -1.</summary>
        public int FirstMonth(int cell) => (uint)cell >= (uint)m_First.Length || m_First[cell] == 0 ? -1 : m_First[cell] - 1;

        /// <summary>Squares built by the end of a month: one frame of the playback.</summary>
        public int CellsBuiltBy(int month)
        {
            int n = 0;
            for (int c = 0; c < m_First.Length; c++) if (IsBuilt(c, month)) n++;
            return n;
        }

        /// <summary>The frame of the playback, one flag per square (row by row from the south-west).</summary>
        public bool[] Frame(int month)
        {
            var frame = new bool[m_First.Length];
            for (int c = 0; c < frame.Length; c++) frame[c] = IsBuilt(c, month);
            return frame;
        }

        /// <summary>The month shown at a point of the playback, 0 (the first month) to 1 (the last).</summary>
        public int MonthAt(float progress)
        {
            if (m_Months.Count == 0) return -1;
            int i = (int)Math.Round(Math.Max(0f, Math.Min(1f, progress)) * (m_Months.Count - 1));
            return m_Months[i].Month;
        }

        public void Clear()
        {
            Array.Clear(m_First, 0, m_First.Length);
            m_Months.Clear();
        }

        public void Write(BinaryWriter o)
        {
            o.Write(Version);
            o.Write(Size);
            for (int c = 0; c < m_First.Length; c++) o.Write(m_First[c]);
            o.Write(m_Months.Count);
            foreach (GrowthMonth m in m_Months)
            {
                o.Write(m.Month);
                o.Write(m.Cells);
                o.Write(m.Buildings);
            }
        }

        public void Read(BinaryReader i)
        {
            Clear();
            int version = i.ReadInt32();
            if (version < 1 || version > Version) throw new InvalidDataException($"The timelapse has layout {version}; this game reads up to {Version}.");
            int size = i.ReadInt32();
            if (size != Size) throw new InvalidDataException($"The timelapse map is {size} squares across, not {Size}.");
            for (int c = 0; c < m_First.Length; c++) m_First[c] = i.ReadUInt16();
            int count = i.ReadInt32();
            if (count < 0 || count > MaxMonths) throw new InvalidDataException($"The timelapse has {count} months (at most {MaxMonths}).");
            for (int k = 0; k < count; k++)
            {
                m_Months.Add(new GrowthMonth { Month = i.ReadInt32(), Cells = i.ReadInt32(), Buildings = i.ReadInt32() });
            }
        }
    }
}
