using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What a seaplane (or amphibian) asks of the water it works from (issue #1424): taken
    /// from its asset's <c>[vehicle_aircraft]</c> table (<c>tod50_water_m</c>, <c>min_depth_m</c>,
    /// <c>max_wave_m</c>, <c>max_current_kt</c>, <c>amphibian</c>) and its wingspan (the model's <c>width_m</c>).
    /// </summary>
    public readonly struct SeaplaneNeeds
    {
        /// <summary>Take-off distance over water to 50 ft, metres (0: not a water aircraft).</summary>
        public readonly double Tod50WaterM;

        /// <summary>The shallowest water it floats in, metres.</summary>
        public readonly double MinDepthM;

        public readonly double SpanM;
        public readonly bool Amphibian;

        /// <summary>The highest waves, metres, and the strongest current, knots, it works in (issue #1439); 0: the rules' (<see cref="SeaplaneRules.WaveLimitM"/>, <see cref="SeaplaneRules.CurrentLimitKt"/>).</summary>
        public readonly double MaxWaveM, MaxCurrentKt;

        public SeaplaneNeeds(double tod50WaterM, double minDepthM, double spanM, bool amphibian, double maxWaveM = 0, double maxCurrentKt = 0)
        {
            Tod50WaterM = tod50WaterM;
            MinDepthM = minDepthM;
            SpanM = spanM;
            Amphibian = amphibian;
            MaxWaveM = maxWaveM;
            MaxCurrentKt = maxCurrentKt;
        }

        /// <summary>The needs of an aircraft asset's spec (null for none) with its wingspan.</summary>
        public static SeaplaneNeeds Of(AircraftSpec spec, double spanM) =>
            spec == null ? default : new SeaplaneNeeds(spec.Tod50WaterM, spec.MinDepthM, spanM, spec.Amphibian, spec.MaxWaveM, spec.MaxCurrentKt);

        /// <summary>Whether it can use water at all.</summary>
        public bool IsWaterAircraft => Tod50WaterM > 0;
    }

    /// <summary>
    /// A seaplane base (issue #1424; docs/AVIATION.md "Seaplane bases"): a name, a flag for
    /// night operations and its parts, an <see cref="AirportPlan"/> holding waterlanes, taxi
    /// channels, turning basins, floating berths, ramps and fuel docks
    /// (<see cref="AirportPartKind"/> 100 to 105), and the terminal, hangar and windsock
    /// kinds of airports. A base is not an airport: it has its own book
    /// (<see cref="SeaplaneBook"/>) and its own number; a line (<see cref="Transit.SeaplaneLineSet"/>)
    /// joins two bases like a helicopter line joins two pads.
    /// </summary>
    public sealed class SeaplaneBase
    {
        /// <summary>From 1, never reused in its book.</summary>
        public int Id;

        /// <summary>The name the player gave it (cleaned like a street's); empty for "seaplane base N".</summary>
        public string Name = string.Empty;

        /// <summary>The preset it was laid out from (empty: built by hand).</summary>
        public string PresetId = string.Empty;

        /// <summary>Whether it works at night (its waterlane's edge buoys are lit); off: day only (decision AW1, the research's "day only by default").</summary>
        public bool NightOps;

        /// <summary>The aircraft the base is designed for, as &lt;package id&gt;/&lt;asset id&gt; (empty: none; the checks then leave the waterlane's length alone). The largest type the player lets use it.</summary>
        public string DesignAircraft = string.Empty;

        /// <summary>Its parts.</summary>
        public AirportPlan Plan = new AirportPlan();

        /// <summary>Whether passengers may use it (an emergency or firefighting base only: false).</summary>
        public bool Passengers = true;

        /// <summary>The day all of it is built: its last part's (<see cref="long.MinValue"/>: open from the start).</summary>
        public long OpensDay => Plan.LastOpensDay;

        /// <summary>Whether it takes flights on a day: everything is built, or a waterlane and a berth or ramp are (parts added later do not close it, issue #1437).</summary>
        public bool IsOpenOn(long day)
        {
            if (OpensDay == long.MinValue || (day != long.MinValue && day >= OpensDay)) return true;
            bool lane = false, place = false;
            foreach (AirportPart p in Plan.Parts)
            {
                if (!p.IsOpenOn(day)) continue;
                lane |= p.Kind == AirportPartKind.Waterlane;
                place |= p.Kind == AirportPartKind.FloatingBerth || p.Kind == AirportPartKind.Ramp;
            }

            return lane && place;
        }

        /// <summary>Where it is for the map and the line tool: the middle of its floating berths, else of its waterlanes, else of any part.</summary>
        public (float x, float z) Middle
        {
            get
            {
                (float x, float z, int n) = Mean(AirportPartKind.FloatingBerth);
                if (n == 0) (x, z, n) = Mean(AirportPartKind.Waterlane);
                if (n == 0) (x, z, n) = Mean(null);
                return n == 0 ? (0f, 0f) : (x / n, z / n);
            }
        }

        (float x, float z, int n) Mean(AirportPartKind? kind)
        {
            float sx = 0f, sz = 0f;
            int n = 0;
            foreach (AirportPart p in Plan.Parts)
            {
                if (kind.HasValue && p.Kind != kind.Value) continue;
                foreach ((float x, float z) in p.Points)
                {
                    sx += x;
                    sz += z;
                    n++;
                }
            }

            return (sx, sz, n);
        }

        /// <summary>The waterlanes, in id order.</summary>
        public IEnumerable<AirportPart> Waterlanes => Plan.Of(AirportPartKind.Waterlane);

        /// <summary>The longest waterlane's length, metres (0: none).</summary>
        public float LongestLaneM
        {
            get
            {
                float best = 0f;
                foreach (AirportPart p in Waterlanes) best = Math.Max(best, p.Length);
                return best;
            }
        }

        /// <summary>The narrowest of the waterlanes' widths (the rules' preferred width for one with none), metres; 0 without a lane.</summary>
        public float NarrowestLaneM(SeaplaneRules rules)
        {
            float least = float.PositiveInfinity;
            foreach (AirportPart p in Waterlanes) least = Math.Min(least, p.WidthM > 0f ? p.WidthM : (rules ?? SeaplaneRules.Current).WidthPreferredM);
            return float.IsPositiveInfinity(least) ? 0f : least;
        }

        /// <summary>The floating berths (and ramps, for amphibians) an aircraft may stand at: its places.</summary>
        public int Berths => Plan.Count(AirportPartKind.FloatingBerth);

        /// <summary>The berths an aircraft of this span fits (a berth's <see cref="AirportPart.Value"/> is its widest span, 0: any).</summary>
        public int BerthsFor(double spanM)
        {
            int n = 0;
            foreach (AirportPart p in Plan.Of(AirportPartKind.FloatingBerth))
            {
                if (p.Value <= 0 || p.Value >= spanM) n++;
            }

            return n;
        }

        /// <summary>A name to show: its own, else "Seaplane base N" (English; translated by the caller).</summary>
        public string DisplayName => string.IsNullOrEmpty(Name) ? "Seaplane base " + Id : Name;

        public SeaplaneBase Clone() => new SeaplaneBase { Id = Id, Name = Name, PresetId = PresetId, DesignAircraft = DesignAircraft, NightOps = NightOps, Passengers = Passengers, Plan = Plan.Clone() };
    }

    /// <summary>What a <see cref="SeaplaneBuild"/> is of. Part of the save format (by value).</summary>
    public enum SeaplaneBuildKind : byte
    {
        Base = 0,
        Part = 1,
        Line = 2,
    }

    /// <summary>When a base, a part or a line was built and what the city paid, for undo (issue #1437; <see cref="Undo.BuildRecords"/>).</summary>
    public readonly struct SeaplaneBuild
    {
        public readonly SeaplaneBuildKind Kind;

        /// <summary>The base's number (a line's own number), and the part's id in it.</summary>
        public readonly int Number, PartId;

        public readonly long CalendarMs, PaidCents;

        /// <summary>Where it stood when built, metres: a base's middle, a part's first point, a line's two bases' middles (which move as berths are added).</summary>
        public readonly float X, Z, ToX, ToZ;

        public SeaplaneBuild(SeaplaneBuildKind kind, int number, int partId, long calendarMs, long paidCents, float x, float z, float toX = 0f, float toZ = 0f)
        {
            Kind = kind;
            Number = number;
            PartId = partId;
            CalendarMs = calendarMs;
            PaidCents = paidCents;
            X = x;
            Z = z;
            ToX = toX;
            ToZ = toZ;
        }
    }

    /// <summary>
    /// The seaplane bases of a city (issue #1424), by number. Saved by <see cref="Write"/> as its
    /// own section (<c>transport.seaplanes</c>), so the airports' save keeps its version.
    /// </summary>
    public sealed class SeaplaneBook
    {
        /// <summary>Format of <see cref="Write"/>. 1: the first. 2: the last builds, for undo (issue #1437).</summary>
        public const int SaveVersion = 2;

        /// <summary>The builds remembered for undo: the last this many.</summary>
        public const int MaxBuilds = 64;

        readonly List<SeaplaneBuild> m_Builds = new List<SeaplaneBuild>();

        /// <summary>The last builds, oldest first.</summary>
        public IReadOnlyList<SeaplaneBuild> Builds => m_Builds;

        /// <summary>Remembers a build for undo; the oldest is forgotten past <see cref="MaxBuilds"/>.</summary>
        public void Note(in SeaplaneBuild build)
        {
            m_Builds.Add(build);
            if (m_Builds.Count > MaxBuilds) m_Builds.RemoveAt(0);
        }

        /// <summary>Forgets a build (undone).</summary>
        public void Forget(in SeaplaneBuild build) => m_Builds.Remove(build);

        /// <summary>
        /// The build an undo names, by when and where it was built (<paramref name="at"/>: its place, a line's two),
        /// if what it built still stands: the last one there, as several may be built in one paused moment.
        /// </summary>
        public bool FindBuild(SeaplaneBuildKind kind, long builtMs, IReadOnlyList<(float x, float z)> at, Transit.SeaplaneLineSet lines, out SeaplaneBuild built)
        {
            built = default;
            if (at == null || at.Count != (kind == SeaplaneBuildKind.Line ? 2 : 1)) return false;
            for (int i = m_Builds.Count - 1; i >= 0; i--)
            {
                SeaplaneBuild s = m_Builds[i];
                if (s.Kind != kind || !Undo.BuildRecords.Undoable(s.CalendarMs, builtMs) || !Stands(s, lines)) continue;
                if (kind == SeaplaneBuildKind.Line
                    ? !Undo.BuildRecords.SameEnds(s.X, s.Z, s.ToX, s.ToZ, at[0].x, at[0].z, at[1].x, at[1].z)
                    : !Undo.BuildRecords.Near(s.X, s.Z, at[0].x, at[0].z)) continue;
                built = s;
                return true;
            }

            return false;
        }

        bool Stands(in SeaplaneBuild s, Transit.SeaplaneLineSet lines)
        {
            switch (s.Kind)
            {
                case SeaplaneBuildKind.Base: return Find(s.Number) != null;
                case SeaplaneBuildKind.Part: return Find(s.Number)?.Plan.Find(s.PartId) != null;
                default: return lines?.Line(s.Number) != null;
            }
        }

        /// <summary>Whether a part drawn by hand lately stands at a base: undoing the base would take that part too, unpaid.</summary>
        public bool HasLaterParts(int number)
        {
            foreach (SeaplaneBuild s in m_Builds)
            {
                if (s.Kind == SeaplaneBuildKind.Part && s.Number == number && Stands(s, null)) return true;
            }

            return false;
        }

        /// <summary>Why the city may have no more bases (marked for translation), or null.</summary>
        public string FullRefusal => m_Bases.Count >= MaxBases ? Localization.Translations.Mark("The city has as many seaplane bases as it can run.") : null;

        /// <summary>Most bases a city may have (and a save may hold).</summary>
        public const int MaxBases = 64;

        readonly SortedDictionary<int, SeaplaneBase> m_Bases = new SortedDictionary<int, SeaplaneBase>();
        int m_NextId = 1;

        /// <summary>Changes whenever a base is added, removed or changed (<see cref="Touch"/>).</summary>
        public uint Revision { get; private set; }

        public IEnumerable<SeaplaneBase> Bases => m_Bases.Values;
        public int Count => m_Bases.Count;

        public SeaplaneBase Find(int id) => m_Bases.TryGetValue(id, out SeaplaneBase b) ? b : null;

        /// <summary>Adds a base, giving it the next number; null (and <paramref name="reason"/>) when the city has as many as it may.</summary>
        public SeaplaneBase Add(SeaplaneBase b, out string reason)
        {
            if (b == null) throw new ArgumentNullException(nameof(b));
            reason = FullRefusal;
            if (reason != null) return null;

            b.Id = m_NextId++;
            m_Bases[b.Id] = b;
            Revision++;
            return b;
        }

        public bool Remove(int id)
        {
            if (!m_Bases.Remove(id)) return false;
            Revision++;
            return true;
        }

        /// <summary>Finishes everything still being built on day <paramref name="today"/> (the instant-construction cheat turned on mid-game).</summary>
        public void OpenAll(long today)
        {
            bool changed = false;
            foreach (SeaplaneBase b in m_Bases.Values) changed |= b.Plan.OpenAll(today);
            if (changed) Touch();
        }

        /// <summary>Call after changing a base's plan or name.</summary>
        public void Touch() => Revision++;

        /// <summary>The base nearest a point within <paramref name="withinMetres"/> (its middle), or null; the lowest number wins a tie.</summary>
        public SeaplaneBase Nearest(float x, float z, float withinMetres)
        {
            SeaplaneBase best = null;
            double bestD = (double)withinMetres * withinMetres;
            foreach (SeaplaneBase b in m_Bases.Values)
            {
                (float mx, float mz) = b.Middle;
                double d = (double)(mx - x) * (mx - x) + (double)(mz - z) * (mz - z);
                if (d <= bestD && (best == null || d < bestD))
                {
                    bestD = d;
                    best = b;
                }
            }

            return best;
        }

        public void Clear()
        {
            m_Bases.Clear();
            m_NextId = 1;
            m_Builds.Clear();
            Revision++;
        }

        // ---------------------------------------------------------------- save

        /// <summary>Writes the next number, then each base: number, name, preset, design aircraft, night flag, passengers flag, and its plan (<see cref="AirportPlan.Write"/>); then the last builds (format 2).</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_NextId);
            w.Write(m_Bases.Count);
            foreach (SeaplaneBase b in m_Bases.Values)
            {
                w.Write(b.Id);
                w.Write(b.Name ?? string.Empty);
                w.Write(b.PresetId ?? string.Empty);
                w.Write(b.DesignAircraft ?? string.Empty);
                w.Write(b.NightOps);
                w.Write(b.Passengers);
                b.Plan.Write(w);
            }

            w.Write(m_Builds.Count);
            foreach (SeaplaneBuild s in m_Builds)
            {
                w.Write((byte)s.Kind);
                w.Write(s.Number);
                w.Write(s.PartId);
                w.Write(s.CalendarMs);
                w.Write(s.PaidCents);
                w.Write(s.X);
                w.Write(s.Z);
                w.Write(s.ToX);
                w.Write(s.ToZ);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote (<paramref name="version"/>: the section's).</summary>
        public void Read(BinaryReader r, int version = SaveVersion)
        {
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"Seaplane bases format {version} is not supported.");
            Clear();
            m_NextId = Math.Max(1, r.ReadInt32());
            int n = r.ReadInt32();
            if (n < 0 || n > MaxBases) throw new InvalidDataException($"Seaplane bases: {n} bases is not a count a save holds.");
            for (int i = 0; i < n; i++)
            {
                var b = new SeaplaneBase
                {
                    Id = r.ReadInt32(),
                    Name = Roads.StreetNames.Clean(r.ReadString()),
                    PresetId = r.ReadString(),
                    DesignAircraft = r.ReadString(),
                    NightOps = r.ReadBoolean(),
                    Passengers = r.ReadBoolean(),
                    Plan = AirportPlan.Read(r),
                };
                m_Bases[b.Id] = b;
                m_NextId = Math.Max(m_NextId, b.Id + 1);
            }

            if (version < 2) return;
            int builds = r.ReadInt32();
            if (builds < 0 || builds > MaxBuilds) throw new InvalidDataException($"Seaplane bases: {builds} builds is not a count a save holds.");
            for (int i = 0; i < builds; i++)
            {
                m_Builds.Add(new SeaplaneBuild((SeaplaneBuildKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt64(), r.ReadInt64(),
                    r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            }
        }
    }

    /// <summary>
    /// What a seaplane base's parts cost and how long they take (issue #1424): [E] estimates
    /// from the research: marking and surveying a waterlane €400 a metre (buoys, markers, a
    /// survey), a taxi channel €120 a metre, a turning basin €60 000, a floating berth €9 000 a
    /// metre of dock (the aircraft's length and 6 m), a ramp €350 000, a fuel dock €1.2 M and
    /// €300 000 a place. Terminals, hangars and windsocks cost what an airport's do.
    /// </summary>
    public static class SeaplanePartCatalog
    {
        /// <summary>Whether a kind is one of the water parts (100 to 105).</summary>
        public static bool IsWaterPart(AirportPartKind kind) => kind >= AirportPartKind.Waterlane && kind <= AirportPartKind.FuelDock;

        /// <summary>A berth's dock length for a span, metres: a seaplane is about 0.7 of its span long, plus 6 m (AC 1B: aircraft length + 20 ft).</summary>
        public static float BerthLengthM(double spanM) => (float)(Math.Max(6.0, spanM) * 0.7 + 6.0);

        /// <summary>The widest span a berth takes when it names none, metres.</summary>
        public const int DefaultBerthSpanM = 20;

        public static long PriceCents(AirportPart p)
        {
            const long euro = 100;
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane: return (long)Math.Round(p.Length * 400.0) * euro;
                case AirportPartKind.TaxiChannel: return (long)Math.Round(p.Length * 120.0) * euro;
                case AirportPartKind.TurningBasin: return 60_000 * euro;
                case AirportPartKind.FloatingBerth: return (long)Math.Round(BerthLengthM(p.Value > 0 ? p.Value : DefaultBerthSpanM) * 9_000.0) * euro;
                case AirportPartKind.Ramp: return 350_000 * euro;
                case AirportPartKind.FuelDock: return (1_200_000 + 300_000L * Math.Max(1, p.Count)) * euro;
                default: return AirportPartCatalog.PriceCents(p);
            }
        }

        /// <summary>Days a part takes to build [E]: a waterlane 20 and a day a 100 m, a taxi channel 10, a basin 15, a berth 20, a ramp 60, a fuel dock 120.</summary>
        public static int BuildDays(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane: return 20 + (int)(p.Length / 100f);
                case AirportPartKind.TaxiChannel: return 10;
                case AirportPartKind.TurningBasin: return 15;
                case AirportPartKind.FloatingBerth: return 20;
                case AirportPartKind.Ramp: return 60;
                case AirportPartKind.FuelDock: return 120;
                default: return AirportPartCatalog.BuildDays(p);
            }
        }

        /// <summary>A part's yearly upkeep, cents: 3 % of its price for the water parts' buoys, docks and moorings (5 % for the fuel dock), the airports' rate for the rest.</summary>
        public static long UpkeepCentsPerYear(AirportPart p)
        {
            long price = p.CostCents > 0 ? p.CostCents : PriceCents(p);
            if (p.Kind == AirportPartKind.FuelDock) return price * 500 / 10_000;
            return IsWaterPart(p.Kind) ? price * 300 / 10_000 : AirportPartCatalog.UpkeepCentsPerYear(p);
        }

        /// <summary>The price of every part, cents.</summary>
        public static long PlanPriceCents(SeaplaneBase b)
        {
            long sum = 0;
            foreach (AirportPart p in b.Plan.Parts) sum += p.CostCents > 0 ? p.CostCents : PriceCents(p);
            return sum;
        }

        /// <summary>The base's yearly upkeep, cents: of the parts finished by <paramref name="day"/> (left out: of all).</summary>
        public static long UpkeepCentsPerYear(SeaplaneBase b, long day = long.MaxValue)
        {
            long sum = 0;
            foreach (AirportPart p in b.Plan.Parts)
            {
                if (p.IsOpenOn(day)) sum += UpkeepCentsPerYear(p);
            }

            return sum;
        }
    }
}
