using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// How high the decks of quays stand (#2125): one level for a whole row of sections (<see cref="PortFacilities.RowsOf"/>), a
    /// little over the highest ground under any of them, so the ground shows through none and no section steps against the next.
    /// On a slope steeper than <see cref="MostAboveMiddle"/> allows, the ground keeps the back of the deck. For drawing only:
    /// the ground is left as it is, so it is there again when the quay goes. Unity-free.
    /// </summary>
    public sealed class QuayDecks
    {
        /// <summary>How far a deck stands over the highest ground under it, metres: its rails and lines stay clear of the ground from afar too.</summary>
        public const float Lift = 0.12f;

        /// <summary>The most a deck rises over the ground at the middle of its highest section, metres.</summary>
        public const float MostAboveMiddle = 2f;

        /// <summary>The ground is read this often under a deck, metres.</summary>
        public const float SampleMetres = 2.5f;

        readonly struct Section
        {
            public readonly PortFacility Quay;

            /// <summary>The highest ground (or water) under it, and that at its middle.</summary>
            public readonly float High, Middle;

            public Section(PortFacility quay, float high, float middle)
            {
                Quay = quay;
                High = high;
                Middle = middle;
            }
        }

        sealed class Row
        {
            public float Level, MinX, MinZ, MaxX, MaxZ;
            public readonly List<PortFacility> Quays = new List<PortFacility>();
        }

        readonly List<Section> m_Sections = new List<Section>();
        readonly List<Row> m_Rows = new List<Row>();

        /// <param name="facilities">The quays among them have a deck.</param>
        /// <param name="ground">The height of the ground at a map point, or of the water where that is higher.</param>
        public QuayDecks(IEnumerable<PortFacility> facilities, Func<float, float, float> ground)
            : this(null, facilities, ground)
        {
        }

        /// <summary>The decks there would be with more quays beside those of <paramref name="standing"/>, whose ground is not read again.</summary>
        public QuayDecks(QuayDecks standing, IEnumerable<PortFacility> more, Func<float, float, float> ground)
        {
            if (standing != null) m_Sections.AddRange(standing.m_Sections);
            foreach (PortFacility f in more)
            {
                if (f?.Spec != null && f.Kind == PortKind.Quay) m_Sections.Add(Read(f, ground));
            }

            var rows = new Dictionary<int, Row>();
            var highest = new Dictionary<int, (float high, float middle)>();
            int[] rowOf = PortFacilities.RowsOf(m_Sections.Select(s => s.Quay).ToList());
            for (int i = 0; i < rowOf.Length; i++)
            {
                Section s = m_Sections[i];
                if (!rows.TryGetValue(rowOf[i], out Row row))
                {
                    rows[rowOf[i]] = row = new Row { MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue };
                    highest[rowOf[i]] = (float.MinValue, float.MinValue);
                    m_Rows.Add(row);
                }

                row.Quays.Add(s.Quay);
                (float minX, float minZ, float maxX, float maxZ) = Box(s.Quay);
                row.MinX = Math.Min(row.MinX, minX);
                row.MinZ = Math.Min(row.MinZ, minZ);
                row.MaxX = Math.Max(row.MaxX, maxX);
                row.MaxZ = Math.Max(row.MaxZ, maxZ);
                (float high, float middle) = highest[rowOf[i]];
                highest[rowOf[i]] = (Math.Max(high, s.High), Math.Max(middle, s.Middle));
                row.Level = Math.Min(highest[rowOf[i]].high, highest[rowOf[i]].middle + MostAboveMiddle) + Lift;
            }
        }

        static Section Read(PortFacility f, Func<float, float, float> ground)
        {
            int nx = Math.Max(1, (int)Math.Ceiling(f.WidthMetres / SampleMetres)), nz = Math.Max(1, (int)Math.Ceiling(f.DepthMetres / SampleMetres));
            float middle = ground(f.X, f.Z), high = middle;
            for (int i = 0; i <= nx; i++)
            {
                for (int j = 0; j <= nz; j++)
                {
                    (float x, float z) = f.ToMap(((double)i / nx - 0.5) * f.WidthMetres, ((double)j / nz - 0.5) * f.DepthMetres);
                    high = Math.Max(high, ground(x, z));
                }
            }

            return new Section(f, high, middle);
        }

        /// <summary>The map box round a facility's footprint.</summary>
        static (float minX, float minZ, float maxX, float maxZ) Box(PortFacility f)
        {
            (double rx, double rz) = f.Right;
            (double fx, double fz) = f.Front;
            double hx = (Math.Abs(rx) * f.WidthMetres + Math.Abs(fx) * f.DepthMetres) * 0.5, hz = (Math.Abs(rz) * f.WidthMetres + Math.Abs(fz) * f.DepthMetres) * 0.5;
            return ((float)(f.X - hx), (float)(f.Z - hz), (float)(f.X + hx), (float)(f.Z + hz));
        }

        /// <summary>The height of the deck at a map point; false where there is none.</summary>
        public bool TryAt(float x, float z, out float level)
        {
            level = float.MinValue;
            foreach (Row row in m_Rows)
            {
                if (x < row.MinX || x > row.MaxX || z < row.MinZ || z > row.MaxZ || row.Level <= level) continue;
                foreach (PortFacility f in row.Quays)
                {
                    if (!f.Covers(x, z)) continue;
                    level = row.Level;
                    break;
                }
            }

            return level > float.MinValue;
        }

        /// <summary>The map boxes whose ground the decks' heights come from, one a section.</summary>
        public IEnumerable<(float minX, float minZ, float maxX, float maxZ)> Boxes() => m_Sections.Select(s => Box(s.Quay));
    }
}
