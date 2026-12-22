using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>One changed area of the ground, world X/Z, inclusive edges.</summary>
    public readonly struct ChangedArea
    {
        public readonly float MinX, MinZ, MaxX, MaxZ;

        public ChangedArea(float minX, float minZ, float maxX, float maxZ)
        {
            MinX = Math.Min(minX, maxX);
            MinZ = Math.Min(minZ, maxZ);
            MaxX = Math.Max(minX, maxX);
            MaxZ = Math.Max(minZ, maxZ);
        }

        /// <summary>Whether this area and the box from (minX, minZ) to (maxX, maxZ) share any ground, edges included.</summary>
        public bool Meets(float minX, float minZ, float maxX, float maxZ) =>
            MinX <= maxX && minX <= MaxX && MinZ <= maxZ && minZ <= MaxZ;
    }

    /// <summary>
    /// The areas of the latest ground changes, by revision (issue #1028), so a view that drapes
    /// on the ground rebuilds only what meets them instead of everything on any change. Keeps the
    /// last <see cref="Capacity"/> revisions; a view further behind than that is told it cannot
    /// know, and rebuilds the lot. Unity-free; main thread only, like the map.
    /// </summary>
    public sealed class TerrainChanges
    {
        /// <summary>How many revisions are remembered.</summary>
        public const int Capacity = 256;

        readonly uint[] m_Revisions = new uint[Capacity];
        readonly ChangedArea[] m_Areas = new ChangedArea[Capacity];
        int m_Count;
        int m_Next;

        /// <summary>The newest revision recorded, 0 for none.</summary>
        public uint Latest { get; private set; }

        /// <summary>Remembers that <paramref name="revision"/> changed this area. Revisions come in rising order.</summary>
        public void Record(uint revision, ChangedArea area)
        {
            m_Revisions[m_Next] = revision;
            m_Areas[m_Next] = area;
            m_Next = (m_Next + 1) % Capacity;
            if (m_Count < Capacity) m_Count++;
            Latest = revision;
        }

        /// <summary>Forgets every change: a view behind now must rebuild everything.</summary>
        public void Clear()
        {
            m_Count = 0;
            m_Next = 0;
        }

        /// <summary>
        /// The areas changed after <paramref name="since"/> up to <paramref name="now"/>, added to <paramref name="into"/>.
        /// False when they are no longer all remembered (or <paramref name="now"/> is not what was recorded last),
        /// so the caller must treat the whole map as changed.
        /// </summary>
        public bool Since(uint since, uint now, List<ChangedArea> into)
        {
            if (now == since) return true;
            if (now != Latest || now < since) return false;
            uint wanted = now - since;
            if (wanted > (uint)m_Count) return false;
            for (int k = 1; k <= (int)wanted; k++)
            {
                int slot = ((m_Next - k) % Capacity + Capacity) % Capacity;
                // Revisions are counted one at a time; a gap means something was not recorded.
                if (m_Revisions[slot] != now - (uint)(k - 1)) return false;
                into.Add(m_Areas[slot]);
            }

            return true;
        }

        /// <summary>Whether any of <paramref name="areas"/> meets the box from (minX, minZ) to (maxX, maxZ).</summary>
        public static bool AnyMeets(List<ChangedArea> areas, float minX, float minZ, float maxX, float maxZ)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Meets(minX, minZ, maxX, maxZ)) return true;
            }

            return false;
        }
    }
}
