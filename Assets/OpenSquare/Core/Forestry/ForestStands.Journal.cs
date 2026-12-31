using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// What each player's command felled a moment ago (issue #1823), so that undoing it puts the very same wood back and
    /// the money with it. Kept for as long as an undo may arrive, on every machine alike, and saved. While a felling is
    /// kept its parts do not grow back: only what is removed later leaves young growth (<see cref="Reconcile"/>).
    /// </summary>
    public sealed partial class ForestStands
    {
        /// <summary>The issuer of the once-a-day bill for works without one of their own: no player's.</summary>
        public const int DailyBill = int.MinValue;

        sealed class Entry
        {
            public int Issuer;
            public long Ms;
            public ulong Tick;
            public long FeeCents, TimberCents, StateCents;
            public double Tonnes;
            public readonly SortedDictionary<int, ulong> Parts = new SortedDictionary<int, ulong>();

            /// <summary>The stands whose permit it used.</summary>
            public readonly SortedSet<int> Permits = new SortedSet<int>();
        }

        /// <summary>Money that moved with some felling, cents: the city's fee, its timber, the state's fee.</summary>
        public struct FellingMoney
        {
            public long FeeCents, TimberCents, StateCents;

            /// <summary>What the city gets back when it is undone.</summary>
            public long NetCents => FeeCents - TimberCents;
        }

        readonly List<Entry> m_Journal = new List<Entry>();
        Entry m_Open;

        /// <summary>Some felling left the journal since the last <see cref="Reconcile"/>: ground freed meanwhile may grow back now.</summary>
        public bool JournalExpired { get; private set; }

        public int JournalCount => m_Journal.Count;

        /// <summary>A command begins: what it fells is noted as its issuer's.</summary>
        public void OpenJournal(int issuer, long calendarMs, ulong tick) => m_Open = new Entry { Issuer = issuer, Ms = calendarMs, Tick = tick };

        /// <summary>The command is done: the permits for the stands it felled in are used up.</summary>
        public void CloseJournal()
        {
            Entry e = m_Open;
            m_Open = null;
            if (e == null || e.Parts.Count == 0) return;
            foreach (int k in e.Parts.Keys)
            {
                if (m_Permits.Remove(k)) e.Permits.Add(k);
            }

            m_Journal.Add(e);
        }

        void Note(int k, ulong parts, double tonnes)
        {
            if (m_Open == null) return;
            m_Open.Parts.TryGetValue(k, out ulong had);
            m_Open.Parts[k] = had | parts;
            m_Open.Tonnes += tonnes;
        }

        /// <summary>The money that moved for what was just felled.</summary>
        public void NoteMoney(long feeCents, long timberCents, long stateCents)
        {
            if (m_Open == null) return;
            m_Open.FeeCents += feeCents;
            m_Open.TimberCents += timberCents;
            m_Open.StateCents += stateCents;
        }

        /// <summary>Forgets fellings no undo can reach any more.</summary>
        public void ExpireJournal(ulong tick, ulong maxTicks)
        {
            int before = m_Journal.Count;
            m_Journal.RemoveAll(e => tick > e.Tick && tick - e.Tick > maxTicks);
            JournalExpired |= m_Journal.Count < before;
        }

        /// <summary>The net price of what an issuer's command felled at a moment, cents (for the undo button).</summary>
        public long JournalNetCents(int issuer, long calendarMs, ulong tick)
        {
            for (int i = m_Journal.Count - 1; i >= 0; i--)
            {
                Entry e = m_Journal[i];
                if (e.Issuer == issuer && e.Ms == calendarMs && e.Tick == tick) return e.FeeCents - e.TimberCents;
            }

            return 0;
        }

        // ---------- Works to come ----------

        /// <summary>
        /// Ground felled for a work that does not stand yet, by the work's number: a dam's reservoir from the order until it
        /// is there. It is paid once, at the order, and does not grow back meanwhile.
        /// </summary>
        readonly SortedDictionary<int, SortedDictionary<int, ulong>> m_Held = new SortedDictionary<int, SortedDictionary<int, ulong>>();

        public void Hold(int work, Felling felling)
        {
            if (felling == null || felling.IsEmpty) return;
            var parts = new SortedDictionary<int, ulong>();
            foreach ((int k, ulong p) in felling.Parts) parts[k] = p;
            m_Held[work] = parts;
        }

        /// <summary>The works held for.</summary>
        public IReadOnlyCollection<int> Held => m_Held.Keys;

        /// <summary>The work stands now, or never will: from here on what stands decides.</summary>
        public void Release(int work) => m_Held.Remove(work);

        ulong Kept(int k)
        {
            ulong parts = 0;
            foreach (SortedDictionary<int, ulong> held in m_Held.Values)
            {
                if (held.TryGetValue(k, out ulong p)) parts |= p;
            }

            foreach (Entry e in m_Journal)
            {
                if (e.Parts.TryGetValue(k, out ulong p)) parts |= p;
            }

            return parts;
        }

        /// <summary>What an undo is about to take back: fellings that may be part of it, and what stood on their ground before.</summary>
        public sealed class TakingBack
        {
            internal readonly List<(object entry, Dictionary<int, ulong> covered)> Entries = new List<(object, Dictionary<int, ulong>)>();
            public bool Any => Entries.Count > 0;

            /// <summary>The box round all of it: works that do not reach into it do not matter.</summary>
            public LayerArea Area { get; internal set; } = new LayerArea(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        }

        /// <summary>
        /// Before a command's work is taken away: the fellings of <paramref name="issuer"/>'s command at
        /// <paramref name="calendarMs"/> (or at <paramref name="tick"/>, where that is all the undo knows), the daily bills
        /// since, and those of the command applying now. <paramref name="ground"/> gives everything that stands, asked for only when there is any.
        /// </summary>
        public TakingBack BeginTakingBack(int issuer, long? calendarMs, ulong? tick, Func<LayerArea, GroundClearing> ground)
        {
            var taking = new TakingBack();
            void Add(Entry e)
            {
                taking.Entries.Add((e, new Dictionary<int, ulong>()));
                foreach (int k in e.Parts.Keys)
                {
                    float x = OriginX + k % CellsX * CellMetres, z = OriginZ + k / CellsX * CellMetres;
                    LayerArea a = taking.Area;
                    taking.Area = new LayerArea(Math.Min(a.MinX, x), Math.Min(a.MinZ, z), Math.Max(a.MaxX, x + CellMetres), Math.Max(a.MaxZ, z + CellMetres));
                }
            }

            foreach (Entry e in m_Journal)
            {
                bool own = e.Issuer == issuer && (calendarMs == null || e.Ms == calendarMs) && (tick == null || e.Tick == tick);
                bool billedSince = e.Issuer == DailyBill && (calendarMs == null || e.Ms >= calendarMs) && (tick == null || e.Tick >= tick);
                if (own || billedSince) Add(e);
            }

            if (m_Open != null && m_Open.Parts.Count > 0) Add(m_Open);
            if (!taking.Any) return taking;
            GroundClearing now = ground(taking.Area);
            foreach ((object entry, Dictionary<int, ulong> covered) in taking.Entries)
            {
                foreach (KeyValuePair<int, ulong> p in ((Entry)entry).Parts) covered[p.Key] = p.Value & Covered(p.Key, now);
            }

            return taking;
        }

        /// <summary>
        /// After it: every part whose work went stands again as it did, with its permit, and its share of the money is returned
        /// for the caller to give back; the last part gives back the last cent.
        /// </summary>
        public FellingMoney EndTakingBack(TakingBack taking, GroundClearing ground)
        {
            var money = new FellingMoney();
            if (taking == null) return money;
            foreach ((object entry, Dictionary<int, ulong> covered) in taking.Entries)
            {
                var e = (Entry)entry;
                bool any = false;
                var free = new List<(int k, ulong parts)>();
                foreach (KeyValuePair<int, ulong> p in e.Parts)
                {
                    ulong open = p.Value & ~Covered(p.Key, ground);
                    covered.TryGetValue(p.Key, out ulong before);
                    ulong freed = open & before;
                    any |= freed != 0;
                    // The edges its own work felled but never stood on go with it; a daily bill's may be of something else.
                    ulong back = e.Issuer == DailyBill ? freed : open;
                    if (back != 0) free.Add((p.Key, back));
                }

                if (!any) continue;
                int left = 0, given = 0;
                foreach (ulong p in e.Parts.Values) left += Bits(p);
                foreach ((int k, ulong parts) in free)
                {
                    given += Bits(parts);
                    ulong rest = e.Parts[k] & ~parts;
                    if (rest == 0) e.Parts.Remove(k);
                    else e.Parts[k] = rest;
                    if (m_Use[k] == StandUse.None) continue;
                    m_Gone[k] &= ~parts;
                    Touch(k);
                    if (e.Permits.Remove(k)) m_Permits.Add(k);
                }

                long Share(ref long cents)
                {
                    long back = given == left ? cents : (long)((decimal)cents * given / left);
                    cents -= back;
                    return back;
                }

                money.FeeCents += Share(ref e.FeeCents);
                money.TimberCents += Share(ref e.TimberCents);
                money.StateCents += Share(ref e.StateCents);
                double tonnes = given == left ? e.Tonnes : e.Tonnes * given / left;
                e.Tonnes -= tonnes;
                FelledTonnes -= tonnes;
                Raise(everywhere: false);
                if (e.Parts.Count == 0 && e != m_Open) m_Journal.Remove(e);
            }

            if (FelledTonnes < 0) FelledTonnes = 0;
            return money;
        }

        // ---------- Saving ----------

        void WriteJournal(BinaryWriter w)
        {
            w.Write(JournalExpired);
            w.Write(m_Journal.Count);
            foreach (Entry e in m_Journal)
            {
                w.Write(e.Issuer);
                w.Write(e.Ms);
                w.Write(e.Tick);
                w.Write(e.FeeCents);
                w.Write(e.TimberCents);
                w.Write(e.StateCents);
                w.Write(e.Tonnes);
                WriteParts(w, e.Parts);
                WriteSet(w, e.Permits);
            }

            w.Write(m_Held.Count);
            foreach (KeyValuePair<int, SortedDictionary<int, ulong>> work in m_Held)
            {
                w.Write(work.Key);
                WriteParts(w, work.Value);
            }
        }

        static void WriteParts(BinaryWriter w, SortedDictionary<int, ulong> parts)
        {
            w.Write(parts.Count);
            foreach (KeyValuePair<int, ulong> p in parts)
            {
                w.Write(p.Key);
                w.Write(p.Value);
            }
        }

        void ReadParts(BinaryReader r, SortedDictionary<int, ulong> parts)
        {
            for (int p = Counted(r); p > 0; p--)
            {
                int k = Index(r);
                parts[k] = r.ReadUInt64();
            }
        }

        /// <summary>The most fellings a save may hold: far more than two minutes of building by every player.</summary>
        const int MaxJournal = 1 << 16;

        void ReadJournal(BinaryReader r)
        {
            JournalExpired = r.ReadBoolean();
            int n = r.ReadInt32();
            if (n < 0 || n > MaxJournal) throw new InvalidDataException("Bad count of fellings.");
            for (int i = 0; i < n; i++)
            {
                var e = new Entry
                {
                    Issuer = r.ReadInt32(), Ms = r.ReadInt64(), Tick = r.ReadUInt64(), FeeCents = r.ReadInt64(), TimberCents = r.ReadInt64(),
                    StateCents = r.ReadInt64(), Tonnes = r.ReadDouble(),
                };
                ReadParts(r, e.Parts);
                for (int p = Counted(r); p > 0; p--) e.Permits.Add(Index(r));
                m_Journal.Add(e);
            }

            n = r.ReadInt32();
            if (n < 0 || n > MaxJournal) throw new InvalidDataException("Bad count of works to come.");
            for (int i = 0; i < n; i++)
            {
                var parts = new SortedDictionary<int, ulong>();
                int work = r.ReadInt32();
                ReadParts(r, parts);
                m_Held[work] = parts;
            }
        }
    }
}
