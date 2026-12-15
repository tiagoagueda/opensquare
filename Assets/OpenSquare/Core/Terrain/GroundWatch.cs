using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The ground a view stands on, as square cells of <see cref="CellMetres"/> (issue #1028): what it built
    /// adds itself here, so a change of the ground elsewhere leaves it be. Unity-free.
    /// </summary>
    public sealed class GroundFootprint
    {
        public const float CellMetres = 32f;

        readonly HashSet<long> m_Cells = new HashSet<long>();

        /// <summary>How many cells it covers.</summary>
        public int CellCount => m_Cells.Count;

        static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;

        static int Cell(float metres) => (int)Math.Floor(metres / CellMetres);

        /// <summary>Adds the ground of the box from (minX, minZ) to (maxX, maxZ).</summary>
        public void AddBox(float minX, float minZ, float maxX, float maxZ)
        {
            if (float.IsNaN(minX) || float.IsNaN(minZ) || float.IsNaN(maxX) || float.IsNaN(maxZ)) return;
            int i0 = Cell(Math.Min(minX, maxX)), i1 = Cell(Math.Max(minX, maxX));
            int j0 = Cell(Math.Min(minZ, maxZ)), j1 = Cell(Math.Max(minZ, maxZ));
            // A box wider than the map's cells can hold is kept whole by its corner cells and a flag.
            if ((long)(i1 - i0 + 1) * (j1 - j0 + 1) > 4096)
            {
                Everywhere = true;
                return;
            }

            for (int i = i0; i <= i1; i++)
            {
                for (int j = j0; j <= j1; j++) m_Cells.Add(Key(i, j));
            }
        }

        long m_LastNoted = long.MinValue;

        /// <summary>Adds the cell of the point (x, z): a place the ground was read. Repeats in one cell cost little.</summary>
        public void Note(float x, float z)
        {
            if (float.IsNaN(x) || float.IsNaN(z)) return;
            long key = Key(Cell(x), Cell(z));
            if (key == m_LastNoted) return;
            m_LastNoted = key;
            m_Cells.Add(key);
        }

        /// <summary>Adds the ground within <paramref name="radius"/> of (x, z).</summary>
        public void AddPoint(float x, float z, float radius) => AddBox(x - radius, z - radius, x + radius, z + radius);

        /// <summary>Adds the ground within <paramref name="radius"/> of the straight line from (x0, z0) to (x1, z1).</summary>
        public void AddLine(float x0, float z0, float x1, float z1, float radius)
        {
            float dx = x1 - x0, dz = z1 - z0;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            int steps = Math.Max(1, (int)Math.Ceiling(length / (CellMetres * 0.5f)));
            if (steps > 100000)
            {
                Everywhere = true;
                return;
            }

            for (int k = 0; k <= steps; k++)
            {
                float t = (float)k / steps;
                AddPoint(x0 + dx * t, z0 + dz * t, radius + CellMetres * 0.25f);
            }
        }

        /// <summary>Set when something too big to list was added: every change meets it.</summary>
        public bool Everywhere { get; private set; }

        /// <summary>Forgets every cell and <see cref="Everywhere"/>.</summary>
        public void Reset()
        {
            m_Cells.Clear();
            m_LastNoted = long.MinValue;
            Everywhere = false;
        }

        /// <summary>Whether any of <paramref name="areas"/> meets a cell of the footprint.</summary>
        public bool Meets(List<ChangedArea> areas)
        {
            if (areas.Count == 0) return false;
            if (Everywhere) return true;
            if (m_Cells.Count == 0) return false;
            foreach (ChangedArea a in areas)
            {
                int i0 = Cell(a.MinX), i1 = Cell(a.MaxX), j0 = Cell(a.MinZ), j1 = Cell(a.MaxZ);
                long span = (long)(i1 - i0 + 1) * (j1 - j0 + 1);
                if (span > m_Cells.Count)
                {
                    // A wide change (a whole map's load): test the footprint's cells against it instead.
                    foreach (long key in m_Cells)
                    {
                        int i = (int)(key >> 32), j = (int)(uint)key;
                        if (i >= i0 && i <= i1 && j >= j0 && j <= j1) return true;
                    }

                    continue;
                }

                for (int i = i0; i <= i1; i++)
                {
                    for (int j = j0; j <= j1; j++)
                    {
                        if (m_Cells.Contains(Key(i, j))) return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Whether a view built on the ground must be built again because the ground moved under it
    /// (issue #1028): on another map, or after a change that meets its <see cref="Footprint"/>, or when
    /// the changes are no longer all known. A change elsewhere is taken without a rebuild. Unity-free.
    /// </summary>
    public sealed class GroundWatch
    {
        public readonly GroundFootprint Footprint = new GroundFootprint();

        readonly List<ChangedArea> m_Areas = new List<ChangedArea>();
        object m_Map;
        uint m_Revision;
        bool m_Built;

        /// <summary>The ground revision the view stands on now.</summary>
        public uint Revision => m_Revision;

        /// <summary>
        /// True when the view must be built again for the ground; false when the ground is the same or
        /// changed only away from it (the new revision is then taken as seen).
        /// </summary>
        public bool Moved(object map, uint revision, TerrainChanges changes)
        {
            if (!m_Built || !ReferenceEquals(map, m_Map)) return true;
            if (revision == m_Revision) return false;
            m_Areas.Clear();
            if (changes == null || !changes.Since(m_Revision, revision, m_Areas) || Footprint.Meets(m_Areas)) return true;
            m_Revision = revision;
            return false;
        }

        /// <summary>Starts a build on this ground: the footprint is empty until the build adds to it.</summary>
        public void Building(object map, uint revision)
        {
            m_Map = map;
            m_Revision = revision;
            m_Built = true;
            Footprint.Reset();
        }

        /// <summary>Forgets the build: the next <see cref="Moved"/> says true.</summary>
        public void Forget() => m_Built = false;
    }
}
