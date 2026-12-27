using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A heliport or vertiport built from parts (issue #1423): its number, the preset it was
    /// laid out from (empty: drawn part by part), what it cost and when it opens, and its
    /// plan of parts (<see cref="AirportPartKind.HeliPad"/> and its kin).
    /// </summary>
    public sealed class Heliport
    {
        public int Number;
        public string PresetId = string.Empty;
        public long CostCents;

        /// <summary>The calendar day the last part opens (<see cref="long.MinValue"/>: open from the start).</summary>
        public long OpensDay = long.MinValue;

        public AirportPlan Plan = new AirportPlan();

        /// <summary>The first pad's middle (the heliport's place on the map).</summary>
        public (float x, float z) At => Plan.First(AirportPartKind.HeliPad)?.At ?? (0f, 0f);
    }

    /// <summary>
    /// The city's heliports and vertiports from parts (issue #1423; docs/AVIATION.md
    /// "Heliports and vertiports"): standalone ones, with no runway, beside the airports
    /// (whose plans may hold pads too, <see cref="PadsOf"/>) and the helipads on placed
    /// buildings (#425). Their pads are what helicopter shuttle lines join
    /// (<see cref="Pads"/>). It also remembers which pads, of any kind, stand in a congested
    /// area, asked of the town once a day (<see cref="RefreshCongested"/>, issue #1444). Saved
    /// by <see cref="Write"/> in its own section.
    /// </summary>
    public sealed class HeliportBook
    {
        /// <summary>Format of <see cref="Write"/>. 2: the congested pads and the day they were asked for (issue #1444); an older save asks on its first day.</summary>
        public const int SaveVersion = 2;

        /// <summary>Most congested pads a save may hold (every rooftop helipad of a very large city).</summary>
        public const int MaxCongested = 1_000_000;

        /// <summary>Pad ids of heliports start here, above any placed asset's and below none of the airports' (which are negative).</summary>
        public const long PadIdBase = 1L << 40;

        /// <summary>Most heliports a city has (and a save may hold).</summary>
        public const int MaxHeliports = 256;

        readonly SortedDictionary<int, Heliport> m_Heliports = new SortedDictionary<int, Heliport>();

        readonly SortedSet<long> m_Congested = new SortedSet<long>();

        public int NextNumber { get; private set; } = 1;

        /// <summary>The calendar day the congested pads were last asked for (<see cref="long.MinValue"/>: never).</summary>
        public long CongestedDay { get; private set; } = long.MinValue;

        /// <summary>The pads in a congested area, by id, in order.</summary>
        public IEnumerable<long> Congested => m_Congested;

        readonly HashSet<long> m_NewlyCongested = new HashSet<long>();

        /// <summary>Whether a pad became congested in the last <see cref="RefreshCongested"/>: its lines are warned of once (issue #1728). Not saved: read on the day it is asked.</summary>
        public bool IsNewlyCongested(long padId) => m_NewlyCongested.Contains(padId);

        public bool IsCongested(long padId) => m_Congested.Contains(padId);

        /// <summary>
        /// Asks once a calendar day which pads stand in a congested area (issue #1444): the town grows round
        /// a pad, or is cleared from it, after its lines opened. Whether it asked: false on a day already done.
        /// </summary>
        public bool RefreshCongested(long day, IEnumerable<HeliPad> pads, Func<HeliPad, bool> congested)
        {
            if (day == long.MinValue || day == CongestedDay || pads == null || congested == null) return false;
            var before = new HashSet<long>(m_Congested);
            m_Congested.Clear();
            m_NewlyCongested.Clear();
            foreach (HeliPad p in pads)
            {
                if (m_Congested.Count >= MaxCongested || !congested(p)) continue;
                m_Congested.Add(p.Id);
                if (!before.Contains(p.Id)) m_NewlyCongested.Add(p.Id);
            }

            CongestedDay = day;
            return true;
        }

        /// <summary>Changes whenever a heliport is added, removed, changed or read.</summary>
        public uint Revision { get; private set; }

        public IEnumerable<Heliport> All => m_Heliports.Values;

        public int Count => m_Heliports.Count;

        public Heliport Find(int number) => m_Heliports.TryGetValue(number, out Heliport h) ? h : null;

        /// <summary>Adds a heliport, giving it the next number. Null when the city has as many as it can.</summary>
        public Heliport Add(Heliport heliport)
        {
            if (heliport == null) throw new ArgumentNullException(nameof(heliport));
            if (m_Heliports.Count >= MaxHeliports) return null;
            heliport.Number = NextNumber++;
            m_Heliports[heliport.Number] = heliport;
            Revision++;
            return heliport;
        }

        public bool Remove(int number)
        {
            if (!m_Heliports.Remove(number)) return false;
            Revision++;
            return true;
        }

        /// <summary>Finishes everything still being built on day <paramref name="today"/> (the instant-construction cheat turned on mid-game).</summary>
        public void OpenAll(long today)
        {
            bool changed = false;
            foreach (Heliport h in m_Heliports.Values)
            {
                if (!h.Plan.OpenAll(today)) continue;
                h.OpensDay = h.Plan.LastOpensDay;
                changed = true;
            }

            if (changed) Revision++;
        }

        /// <summary>Marks a heliport changed (a part added or removed).</summary>
        public void Touch() => Revision++;

        public void Clear()
        {
            m_Heliports.Clear();
            m_Congested.Clear();
            m_NewlyCongested.Clear();
            CongestedDay = long.MinValue;
            NextNumber = 1;
            Revision++;
        }

        /// <summary>The id a pad goes by in <see cref="HeliPad.Id"/> (a heliport's number and its part's id).</summary>
        public static long PadId(int heliportNumber, int partId) => PadIdBase + ((long)heliportNumber << 20) + partId;

        /// <summary>Which heliport and part a pad id is, false for an id that is not a heliport's.</summary>
        public static bool TryParsePadId(long id, out int heliportNumber, out int partId)
        {
            heliportNumber = 0;
            partId = 0;
            if (id < PadIdBase) return false;
            long rest = id - PadIdBase;
            heliportNumber = (int)(rest >> 20);
            partId = (int)(rest & 0xFFFFF);
            return true;
        }

        /// <summary>
        /// The pads of one plan open on <paramref name="day"/> (<see cref="long.MinValue"/>: all), by
        /// <paramref name="idOf"/> from a part id; at (<paramref name="padOf"/> aside) their height,
        /// the design helicopter's length, the vertiport flag and the player's cap.
        /// </summary>
        public static List<HeliPad> PadsOf(AirportPlan plan, Func<int, long> idOf, long day = long.MinValue)
        {
            var pads = new List<HeliPad>();
            if (plan == null) return pads;
            foreach (AirportPart p in plan.Of(AirportPartKind.HeliPad))
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                (float x, float z) = p.At;
                pads.Add(new HeliPad
                {
                    Id = idOf(p.Id),
                    X = x,
                    Z = z,
                    HeightM = HeliportDesign.HeightOf(p),
                    Passengers = true,
                    DesignDM = (float)HeliportDesign.DOf(p),
                    Vertiport = HeliportDesign.IsVertiport(p),
                    CapPerHour = p.Count,
                });
            }

            return pads;
        }

        /// <summary>The pads of every heliport open on <paramref name="day"/>.</summary>
        public List<HeliPad> Pads(long day = long.MinValue)
        {
            var all = new List<HeliPad>();
            foreach (Heliport h in m_Heliports.Values)
            {
                int number = h.Number;
                all.AddRange(PadsOf(h.Plan, part => PadId(number, part), day));
            }

            return all;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(NextNumber);
            w.Write(m_Heliports.Count);
            foreach (Heliport h in m_Heliports.Values)
            {
                w.Write(h.Number);
                w.Write(h.PresetId ?? string.Empty);
                w.Write(h.CostCents);
                w.Write(h.OpensDay);
                h.Plan.Write(w);
            }

            w.Write(CongestedDay);
            w.Write(m_Congested.Count);
            foreach (long id in m_Congested) w.Write(id);
        }

        public void Read(BinaryReader r, int version = SaveVersion)
        {
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"Heliports format {version} is not supported.");
            Clear();
            NextNumber = Math.Max(1, r.ReadInt32());
            int n = r.ReadInt32();
            if (n < 0 || n > MaxHeliports) throw new InvalidDataException($"Heliports: {n} is not a count a save holds.");
            for (int i = 0; i < n; i++)
            {
                var h = new Heliport { Number = r.ReadInt32(), PresetId = r.ReadString(), CostCents = r.ReadInt64(), OpensDay = r.ReadInt64(), Plan = AirportPlan.Read(r) };
                m_Heliports[h.Number] = h;
                NextNumber = Math.Max(NextNumber, h.Number + 1);
            }

            if (version < 2) return;
            CongestedDay = r.ReadInt64();
            int congested = r.ReadInt32();
            if (congested < 0 || congested > MaxCongested) throw new InvalidDataException($"Heliports: {congested} congested pads is not a count a save holds.");
            for (int i = 0; i < congested; i++) m_Congested.Add(r.ReadInt64());
        }
    }
}
