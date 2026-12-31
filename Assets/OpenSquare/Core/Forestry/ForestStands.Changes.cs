using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// Which stands changed at which <see cref="Revision"/>, so that the tree cover and the map's tint are worked out again
    /// only there: a road through a wood is a few stands of the million and a half on a large map (issue #1823). Not saved.
    /// </summary>
    public sealed partial class ForestStands
    {
        /// <summary>The most stands remembered; more, and everything counts as changed.</summary>
        const int MaxChanges = 4096;

        readonly List<(uint revision, int stand)> m_Changes = new List<(uint revision, int stand)>();

        /// <summary>Stands whose trees changed, not told yet: the next revision, whatever raises it, tells of them.</summary>
        readonly HashSet<int> m_Untold = new HashSet<int>();

        /// <summary>The changes since this revision are all known one by one.</summary>
        uint m_KnownFrom = 1;

        void Touch(int k) => m_Untold.Add(k);

        /// <summary>Raises the revision for the stands touched; <paramref name="everywhere"/>: for all of them.</summary>
        void Raise(bool everywhere)
        {
            Revision++;
            if (everywhere || m_Changes.Count + m_Untold.Count > MaxChanges)
            {
                m_Changes.Clear();
                m_KnownFrom = Revision;
            }
            else
            {
                foreach (int k in m_Untold) m_Changes.Add((Revision, k));
            }

            m_Untold.Clear();
        }

        /// <summary>The ground of the stands that changed after a revision; false when that is not known one by one, and everything may have.</summary>
        public bool ChangedSince(uint revision, List<LayerArea> areas)
        {
            areas.Clear();
            if (revision < m_KnownFrom || revision > Revision) return false;
            var seen = new HashSet<int>();
            for (int i = m_Changes.Count - 1; i >= 0 && m_Changes[i].revision > revision; i--)
            {
                int k = m_Changes[i].stand;
                if (!seen.Add(k)) continue;
                float x = OriginX + k % CellsX * CellMetres, z = OriginZ + k / CellsX * CellMetres;
                areas.Add(new LayerArea(x, z, x + CellMetres, z + CellMetres));
            }

            return true;
        }

        // ---------- The ground covered, all stands at once ----------

        /// <summary>The parts covered per stand, and the stands with any: scratch, all clear between uses.</summary>
        ulong[] m_Covered;
        readonly List<int> m_CoveredStands = new List<int>();

        /// <summary>Fills <see cref="m_Covered"/> with the parts of the stands <paramref name="cleared"/> covers by their centres. End with <see cref="Uncover"/>.</summary>
        void Cover(GroundClearing cleared)
        {
            m_Covered ??= new ulong[m_Use.Length];
            cleared?.Mark(OriginX, OriginZ, CellMetres, CellsX, CellsZ, m_Covered, m_CoveredStands, k => m_Use[k] != StandUse.None);
            m_CoveredStands.Sort();
        }

        void Uncover()
        {
            foreach (int k in m_CoveredStands) m_Covered[k] = 0;
            m_CoveredStands.Clear();
        }

        /// <summary>What is covered and still stands, stand by stand in their order.</summary>
        Felling StandingOnCovered(Func<float, float, bool> wooded)
        {
            var felling = new Felling();
            foreach (int k in m_CoveredStands)
            {
                if (m_Use[k] == StandUse.None) continue;
                ulong parts = m_Covered[k] & ~m_Gone[k];
                if (parts == 0 || m_PaintedOnly.Contains(k)) continue;
                if (wooded != null)
                {
                    float x0 = OriginX + k % CellsX * CellMetres, z0 = OriginZ + k / CellsX * CellMetres;
                    for (ulong rest = parts; rest != 0; rest &= rest - 1)
                    {
                        ulong bit = rest & (~rest + 1);
                        int p = Bits(bit - 1);
                        if (!wooded(x0 + (p % PartsPerSide + 0.5f) * PartMetres, z0 + (p / PartsPerSide + 0.5f) * PartMetres)) parts &= ~bit;
                    }
                }

                Add(felling, k, parts);
            }

            return felling;
        }
    }
}
