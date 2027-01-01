using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Disasters
{
    /// <summary>
    /// The stretches of a road, a track or a line that were hit (#1818), as shares of its length from 0 to 1, in order and
    /// never overlapping: what is hit bit by bit (lava creeping along a street) is charged for all of it, and nothing twice.
    /// Pure, the same on every machine.
    /// </summary>
    public sealed class LengthSpans
    {
        readonly List<(float from, float to)> m_Spans = new List<(float from, float to)>();

        /// <summary>All of it.</summary>
        public static LengthSpans Whole()
        {
            var all = new LengthSpans();
            all.Add(0f, 1f);
            return all;
        }

        public int Count => m_Spans.Count;

        /// <summary>The share of the length in the stretches, 0 to 1.</summary>
        public float Covered
        {
            get
            {
                float sum = 0f;
                foreach ((float from, float to) in m_Spans) sum += to - from;
                return Math.Min(1f, sum);
            }
        }

        /// <summary>Adds a stretch, joined with those it meets.</summary>
        public void Add(float from, float to)
        {
            from = Math.Max(0f, from);
            to = Math.Min(1f, to);
            if (!(to > from)) return;
            int i = 0;
            while (i < m_Spans.Count && m_Spans[i].to < from) i++;
            while (i < m_Spans.Count && m_Spans[i].from <= to)
            {
                from = Math.Min(from, m_Spans[i].from);
                to = Math.Max(to, m_Spans[i].to);
                m_Spans.RemoveAt(i);
            }

            m_Spans.Insert(i, (from, to));
        }

        public void Add(LengthSpans other)
        {
            foreach ((float from, float to) in other.m_Spans) Add(from, to);
        }

        /// <summary>Whether all of <paramref name="other"/> lies in these stretches.</summary>
        public bool Covers(LengthSpans other)
        {
            foreach ((float from, float to) in other.m_Spans)
            {
                bool inside = false;
                foreach ((float a, float b) in m_Spans) inside |= a <= from && b >= to;
                if (!inside) return false;
            }

            return true;
        }

        public void Write(BinaryWriter o)
        {
            o.Write(m_Spans.Count);
            foreach ((float from, float to) in m_Spans)
            {
                o.Write(from);
                o.Write(to);
            }
        }

        public static LengthSpans Read(BinaryReader i)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > LengthHit.MaxSteps) throw new InvalidDataException("damage: bad count of stretches hit");
            var spans = new LengthSpans();
            for (int k = 0; k < count; k++) spans.Add(i.ReadSingle(), i.ReadSingle());
            return spans;
        }
    }
}
