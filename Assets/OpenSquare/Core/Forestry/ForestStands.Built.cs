using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// What works take of the stands (issue #1823). Each stand is kept in 8 by 8 parts of 8 m, and the parts with a road,
    /// a plot, a runway or a reservoir on them are gone: they hold no timber, no canopy and do not grow. The timber of a
    /// part is felled once, when the part goes (<see cref="FellBuilt"/>). When what stood there goes again, natural land
    /// gets the part back as young growth (<see cref="Reconcile"/>); land planned for something else stays bare.
    /// </summary>
    public sealed partial class ForestStands
    {
        /// <summary>Parts along a stand's side, and their size, metres.</summary>
        public const int PartsPerSide = 8;
        public const float PartMetres = CellMetres / PartsPerSide;

        /// <summary>A part's area, hectares.</summary>
        public const double PartHectares = StandHectares / (PartsPerSide * PartsPerSide);

        /// <summary>A bit per part (row by row from the stand's corner) without trees: built over, or built over once on land not natural now.</summary>
        readonly ulong[] m_Gone;

        /// <summary>Stands that are only a painted wood on planned land (#698): their trees are placed things, with their own canopy and removal.</summary>
        readonly SortedSet<int> m_PaintedOnly = new SortedSet<int>();

        /// <summary>Stands the state has allowed to be felled for a work (<see cref="Permit"/>); a stand leaves once something is built on it.</summary>
        readonly SortedSet<int> m_Permits = new SortedSet<int>();

        /// <summary>Read from a save that did not tell painted woods apart: its managed stands on planned land are all painted, until the first sync.</summary>
        bool m_FromOlderSave;

        /// <summary>Whether what is built has been taken off the stands once (<see cref="Reconcile"/>): the first time costs nobody anything.</summary>
        public bool BuiltKnown { get; private set; }

        /// <summary>The last day <see cref="Reconcile"/> was due.</summary>
        public long LastBuiltDay = long.MinValue;

        /// <summary>Stands kept, with those of which nothing stands.</summary>
        int Laid
        {
            get
            {
                int c = 0;
                foreach (StandUse u in m_Use)
                {
                    if (u != StandUse.None) c++;
                }

                return c;
            }
        }

        static int Bits(ulong v)
        {
            int n = 0;
            for (; v != 0; v &= v - 1) n++;
            return n;
        }

        float StandingOf(int k) => 1f - Bits(m_Gone[k]) / (float)(PartsPerSide * PartsPerSide);

        double HectaresOf(int k) => StandHectares * StandingOf(k);

        Stand At(int k) => new Stand(m_Use[k], m_Kind[k], m_Age[k], m_Volume[k], m_Site[k], StandingOf(k));

        /// <summary>A stand that is a wild wood, or was one: the plan does not take it away.</summary>
        bool IsWood(int k) =>
            m_Use[k] != StandUse.None && !m_PaintedOnly.Contains(k) && !(m_FromOlderSave && m_Use[k] == StandUse.Managed);

        void Remove(int k)
        {
            m_Use[k] = StandUse.None;
            m_Age[k] = m_Volume[k] = m_Site[k] = 0f;
            m_Gone[k] = 0;
            m_PaintedOnly.Remove(k);
            m_Permits.Remove(k);
        }

        int PartAt(int k, float x, float z)
        {
            int a = (int)Math.Floor((x - OriginX) / PartMetres) - k % CellsX * PartsPerSide;
            int b = (int)Math.Floor((z - OriginZ) / PartMetres) - k / CellsX * PartsPerSide;
            return Math.Max(0, Math.Min(PartsPerSide - 1, b)) * PartsPerSide + Math.Max(0, Math.Min(PartsPerSide - 1, a));
        }

        bool IsGoneAt(int k, float x, float z) => (m_Gone[k] >> PartAt(k, x, z) & 1ul) != 0;

        /// <summary>The share of the stand under a point that is built over, 0 to 1 (0 where there is no stand).</summary>
        public float BuiltOverAt(float x, float z)
        {
            int k = IndexAt(x, z);
            return k < 0 || m_Use[k] == StandUse.None ? 0f : 1f - StandingOf(k);
        }

        /// <summary>Whether wild trees with timber stand at a point: a stand there, its part not built over, not one of painted trees alone.</summary>
        public bool StandsAt(float x, float z, out StandUse use)
        {
            int k = IndexAt(x, z);
            use = k < 0 ? StandUse.None : m_Use[k];
            return use != StandUse.None && m_Volume[k] > 0f && !IsGoneAt(k, x, z) && !m_PaintedOnly.Contains(k);
        }

        // ---------- Felling for a work ----------

        /// <summary>The parts of the stands some works lie on, and what they hold.</summary>
        public sealed class Felling
        {
            internal readonly List<(int stand, ulong parts)> Parts = new List<(int stand, ulong parts)>();

            /// <summary>Hectares of wood with timber among them.</summary>
            public double Hectares { get; internal set; }

            /// <summary>Of those, hectares in stands the state has not allowed to be felled (<see cref="Permit"/>).</summary>
            public double UnpermittedHectares { get; internal set; }

            /// <summary>Logs the wood gives, tonnes.</summary>
            public double Tonnes { get; internal set; }

            /// <summary>Whether no stand is touched at all, not even bare ground.</summary>
            public bool IsEmpty => Parts.Count == 0;

            /// <summary>Whether any wood is felled.</summary>
            public bool Any => Hectares > 0;

            /// <summary>The stands with timber among them that have no permit yet, a point inside each.</summary>
            public readonly List<(float x, float z)> NeedPermit = new List<(float x, float z)>();
        }

        /// <summary>
        /// The standing parts <paramref name="cleared"/> covers by their centres. <paramref name="wooded"/>: whether a point
        /// is wild land at all, for stands that lie partly on other land (null: everywhere).
        /// </summary>
        public Felling Survey(GroundClearing cleared, Func<float, float, bool> wooded = null)
        {
            var felling = new Felling();
            if (cleared == null || cleared.Count == 0) return felling;
            cleared.Bounds(out float x0, out float z0, out float x1, out float z1);
            int i0 = Math.Max(0, Cell(x0 - OriginX)), i1 = Math.Min(CellsX - 1, Cell(x1 - OriginX));
            int j0 = Math.Max(0, Cell(z0 - OriginZ)), j1 = Math.Min(CellsZ - 1, Cell(z1 - OriginZ));
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int k = j * CellsX + i;
                if (m_Use[k] == StandUse.None || m_Gone[k] == ulong.MaxValue || m_PaintedOnly.Contains(k)) continue;
                Add(felling, k, Covered(k, cleared, wooded) & ~m_Gone[k]);
            }

            return felling;
        }

        void Add(Felling felling, int k, ulong parts)
        {
            if (parts == 0) return;
            felling.Parts.Add((k, parts));
            if (m_Volume[k] <= 0f) return; // bare ground: it goes, but there is nothing to fell
            double ha = Bits(parts) * PartHectares;
            felling.Hectares += ha;
            felling.Tonnes += ha * m_Volume[k] * TonnesPerCubicMetre;
            if (m_Permits.Contains(k)) return;
            felling.UnpermittedHectares += ha;
            felling.NeedPermit.Add((CentreX(k % CellsX), CentreZ(k / CellsX)));
        }

        /// <summary>The wood of several works built together: ground two of them share is felled, and paid, once.</summary>
        public Felling Together(IEnumerable<Felling> works)
        {
            var parts = new SortedDictionary<int, ulong>();
            foreach (Felling f in works)
            {
                if (f == null) continue;
                foreach ((int k, ulong p) in f.Parts)
                {
                    parts.TryGetValue(k, out ulong had);
                    parts[k] = had | p;
                }
            }

            var all = new Felling();
            foreach (KeyValuePair<int, ulong> p in parts)
            {
                if (m_Use[p.Key] != StandUse.None) Add(all, p.Key, p.Value & ~m_Gone[p.Key]);
            }

            return all;
        }

        static int Cell(float d) => (int)Math.Floor(Math.Max(-1e6f, Math.Min(1e6f, d)) / CellMetres);

        ulong Covered(int k, GroundClearing cleared, Func<float, float, bool> wooded)
        {
            float x0 = OriginX + k % CellsX * CellMetres, z0 = OriginZ + k / CellsX * CellMetres;
            if (!cleared.Touches(x0, z0, x0 + CellMetres, z0 + CellMetres)) return 0;
            ulong parts = 0;
            for (int p = 0; p < PartsPerSide * PartsPerSide; p++)
            {
                float x = x0 + (p % PartsPerSide + 0.5f) * PartMetres, z = z0 + (p / PartsPerSide + 0.5f) * PartMetres;
                if (cleared.Covers(x, z) && (wooded == null || wooded(x, z))) parts |= 1ul << p;
            }

            return parts;
        }

        /// <summary>
        /// Fells the parts found: they are gone from now on and their logs counted (<see cref="FelledTonnes"/>), once, however
        /// often the same ground is built on. Returns the tonnes of logs, for whoever sells them.
        /// </summary>
        public double FellBuilt(Felling felling)
        {
            if (felling == null || felling.Parts.Count == 0) return 0;
            double tonnes = 0;
            foreach ((int k, ulong parts) in felling.Parts)
            {
                ulong now = parts & ~m_Gone[k];
                if (now == 0 || m_Use[k] == StandUse.None) continue;
                double logs = Bits(now) * PartHectares * m_Volume[k] * TonnesPerCubicMetre;
                tonnes += logs;
                m_Gone[k] |= now;
                Note(k, now, logs);
            }

            FelledTonnes += tonnes;
            Revision++;
            return tonnes;
        }

        /// <summary>Fells the whole stand under a point, whatever its age, to regrow from bare ground (an area cleared with a permit). Returns the tonnes of logs.</summary>
        public double ClearFell(float x, float z)
        {
            double tonnes = BurnAt(x, z, 1.0) * TonnesPerCubicMetre;
            FelledTonnes += tonnes;
            return tonnes;
        }

        /// <summary>Whether the ground at a point is built over in its stand's books, so nothing grows there (yet).</summary>
        public bool IsBuiltOver(float x, float z)
        {
            int k = IndexAt(x, z);
            return k >= 0 && m_Use[k] != StandUse.None && IsGoneAt(k, x, z);
        }

        /// <summary>
        /// Brings the stands in line with everything that stands on the map (<paramref name="cleared"/>). On natural land a
        /// part with nothing on it any more comes back as young growth, spread over the stand's age and timber; what is
        /// newly covered and was not felled by its own work is returned, not yet felled. The first time ever (a new map, or
        /// a game from before) all of it is taken off without a sale, and nothing is returned.
        /// </summary>
        public Felling Reconcile(GroundClearing cleared, Func<float, float, bool> wooded = null)
        {
            bool changed = false;
            JournalExpired = false;
            for (int k = 0; k < m_Use.Length; k++)
            {
                if (m_Gone[k] == 0 || m_Use[k] == StandUse.None || m_Use[k] == StandUse.Planned) continue;
                ulong free = m_Gone[k] & ~(cleared == null ? 0ul : Covered(k, cleared, null)) & ~Kept(k);
                if (free == 0) continue;
                int standing = PartsPerSide * PartsPerSide - Bits(m_Gone[k]), back = Bits(free);
                float share = standing / (float)(standing + back);
                m_Volume[k] *= share;
                m_Age[k] *= share;
                m_Gone[k] &= ~free;
                changed = true;
            }

            if (changed) Revision++;
            Felling left = Survey(cleared, wooded);
            if (BuiltKnown) return left;
            BuiltKnown = true;
            double before = FelledTonnes;
            FellBuilt(left);
            FelledTonnes = before; // it was gone long before
            return new Felling();
        }

        // ---------- The permit ----------

        /// <summary>The state allows the stand under a point to be felled for a work. False where there is no wood.</summary>
        public bool Permit(float x, float z)
        {
            int k = IndexAt(x, z);
            return k >= 0 && m_Use[k] != StandUse.None && !m_PaintedOnly.Contains(k) && m_Permits.Add(k);
        }

        public int PermitCount => m_Permits.Count;

        // ---------- Saving ----------

        void WriteBuilt(BinaryWriter w)
        {
            int gone = 0;
            for (int k = 0; k < m_Gone.Length; k++)
            {
                if (m_Gone[k] != 0) gone++;
            }

            w.Write(gone);
            for (int k = 0; k < m_Gone.Length; k++)
            {
                if (m_Gone[k] == 0) continue;
                w.Write(k);
                w.Write(m_Gone[k]);
            }

            WriteSet(w, m_PaintedOnly);
            WriteSet(w, m_Permits);
            w.Write(BuiltKnown);
            w.Write(LastBuiltDay);
            WriteJournal(w);
        }

        static void WriteSet(BinaryWriter w, SortedSet<int> set)
        {
            w.Write(set.Count);
            foreach (int k in set) w.Write(k);
        }

        void ReadBuilt(BinaryReader r)
        {
            int gone = Counted(r);
            for (int n = 0; n < gone; n++)
            {
                int k = Index(r);
                m_Gone[k] = r.ReadUInt64();
            }

            for (int n = Counted(r); n > 0; n--) m_PaintedOnly.Add(Index(r));
            for (int n = Counted(r); n > 0; n--) m_Permits.Add(Index(r));
            BuiltKnown = r.ReadBoolean();
            LastBuiltDay = r.ReadInt64();
            ReadJournal(r);
        }

        int Counted(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > m_Use.Length) throw new InvalidDataException("Bad count of built-over forest stands.");
            return n;
        }

        int Index(BinaryReader r)
        {
            int k = r.ReadInt32();
            if (k < 0 || k >= m_Use.Length) throw new InvalidDataException("Bad index of a built-over forest stand.");
            return k;
        }
    }
}
