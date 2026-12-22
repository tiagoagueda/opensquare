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
    /// (<see cref="Pads"/>). Saved by <see cref="Write"/> in its own section (version 1).
    /// </summary>
    public sealed class HeliportBook
    {
        /// <summary>Format of <see cref="Write"/>.</summary>
        public const int SaveVersion = 1;

        /// <summary>Pad ids of heliports start here, above any placed asset's and below none of the airports' (which are negative).</summary>
        public const long PadIdBase = 1L << 40;

        /// <summary>Most heliports a city has (and a save may hold).</summary>
        public const int MaxHeliports = 256;

        readonly SortedDictionary<int, Heliport> m_Heliports = new SortedDictionary<int, Heliport>();

        public int NextNumber { get; private set; } = 1;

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

        /// <summary>Marks a heliport changed (a part added or removed).</summary>
        public void Touch() => Revision++;

        public void Clear()
        {
            m_Heliports.Clear();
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
        }
    }
}
