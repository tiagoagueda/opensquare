using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A seaplane service (issue #1424, decision AW2), as content: the <c>seaplane-services</c>
    /// catalogue of the transport types (core.transport's transport/seaplane-services.toml). The
    /// twin of <see cref="HelicopterServiceType"/>: the same timetable, fare and cost fields, and
    /// the same economics (<see cref="ToShuttle"/> gives the helicopter type
    /// <see cref="HeliShuttles.Day"/> works with); what differs is the craft's needs of the water,
    /// which its asset gives (<c>tod50_water_m</c>, <c>min_depth_m</c>, <c>amphibian</c>), and that
    /// it flies by day unless both bases take night operations.
    /// </summary>
    public sealed class SeaplaneServiceType
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The first year it can be built, or 0 for any.</summary>
        public int FirstYear;

        /// <summary>The group its tool is listed in; left out, the air group.</summary>
        public Transport.TransportGroup Group;

        /// <summary>The craft's model and aircraft data (full asset id).</summary>
        public string VehicleAsset;

        public int Seats;

        /// <summary>Cruising speed, m/s (a floatplane about 60).</summary>
        public float CruiseSpeedMs;

        /// <summary>Furthest a flight goes, km.</summary>
        public float RangeKm = 600f;

        /// <summary>First calendar year it flies.</summary>
        public int AvailableYear = 1950;

        /// <summary>The fare: on boarding and per km of the flight, cents.</summary>
        public long FlagFallCents;
        public long PerKmCents;

        /// <summary>Minutes between departures each way, from <see cref="OpenMinute"/> to <see cref="CloseMinute"/> (minutes after midnight); the day-only hours cut it.</summary>
        public int HeadwayMinutes = 60;
        public int OpenMinute = 7 * 60;
        public int CloseMinute = 19 * 60;

        public long CostPerFlightHourCents;
        public long CostPerYearCents;

        /// <summary>Minutes on the ground at each end (boarding, refuelling).</summary>
        public int TurnaroundMinutes = 20;

        /// <summary>Noise at a take-off and landing, dB(A) at 150 m.</summary>
        public float NoiseDb = 90f;

        /// <summary>Flies on demand, a craftload at a time (see <see cref="HelicopterServiceType.Charter"/>).</summary>
        public bool Charter;

        /// <summary>
        /// The helicopter-shaped type the economics run on, its hours cut to the day-only hours
        /// unless <paramref name="night"/> (both bases take night operations): flights depart from
        /// the later of its opening and <paramref name="dayOpen"/> to the earlier of its closing and <paramref name="dayClose"/>.
        /// </summary>
        public HelicopterServiceType ToShuttle(bool night, int dayOpen, int dayClose) => new HelicopterServiceType
        {
            Id = Id, Name = Name, FirstYear = FirstYear, Group = Group, VehicleAsset = VehicleAsset, Seats = Seats, CruiseSpeedMs = CruiseSpeedMs,
            RangeKm = RangeKm, AvailableYear = AvailableYear, FlagFallCents = FlagFallCents, PerKmCents = PerKmCents, HeadwayMinutes = HeadwayMinutes,
            OpenMinute = night ? OpenMinute : Math.Max(OpenMinute, dayOpen), CloseMinute = night ? CloseMinute : Math.Min(CloseMinute, dayClose),
            CostPerFlightHourCents = CostPerFlightHourCents, CostPerYearCents = CostPerYearCents, TurnaroundMinutes = TurnaroundMinutes, NoiseDb = NoiseDb, Charter = Charter,
        };
    }

    /// <summary>
    /// What a day's flights between two seaplane bases need (issue #1424): the base, whether it is
    /// open, and its pad for the shuttle economics.
    /// </summary>
    public readonly struct SeaplaneStop
    {
        public readonly SeaplaneBase Base;
        public readonly HeliPad Pad;

        public SeaplaneStop(SeaplaneBase b)
        {
            Base = b;
            (float x, float z) = b.Middle;
            Pad = new HeliPad { Id = b.Id, X = x, Z = z, Passengers = b.Passengers };
        }
    }

    /// <summary>A seaplane line between two bases (issue #1424). Read only outside <see cref="SeaplaneLineSet"/>.</summary>
    public sealed class SeaplaneLine
    {
        public int Number { get; internal set; }
        public string TypeId { get; internal set; }
        public int FromBase { get; internal set; }
        public int ToBase { get; internal set; }

        /// <summary>The name the player gave it, cleaned like a street's; empty for none.</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Its colour, 0xRRGGBB; 0 for its number's.</summary>
        public int Colour { get; internal set; }

        public int ColourRgb => LineColours.Of(Colour, Number);

        /// <summary>Whether it flew on its last day (false: a base is gone or closed, its water no longer takes the craft, or its year has not come).</summary>
        public bool Flying { get; internal set; }

        public HeliLineStats Stats { get; internal set; } = new HeliLineStats();
    }

    /// <summary>
    /// The city's seaplane lines (issue #1424, decision AW2; docs/AVIATION.md "Seaplane bases"):
    /// each between two seaplane bases, flown on its type's timetable every calendar day, the way
    /// helicopter lines are (<see cref="HeliLineSet"/>, <see cref="HeliShuttles.Day"/>): the
    /// municipality runs them, the fares come in and the flight hours and the craft's lease go
    /// out. The water limits which types may fly a line (<see cref="SeaplaneReview.Refusal"/>);
    /// a flight takes the water-taxi legs at both ends on top of its time in the air
    /// (<see cref="WaterTaxiMinutes"/>), and flies by day unless both bases take night
    /// operations. Pure, deterministic and saved (<see cref="Write"/>).
    /// </summary>
    public sealed class SeaplaneLineSet
    {
        /// <summary>Format of <see cref="Write"/>. 1: the first.</summary>
        public const int SaveVersion = 1;

        public const int MaxLines = 64;
        public const int MaxDaysPerUpdate = 31;

        /// <summary>Changes whenever a line opens, closes, is renamed or recoloured, or the lines are cleared or read.</summary>
        public uint Version { get; private set; }

        readonly SortedDictionary<int, SeaplaneLine> m_Lines = new SortedDictionary<int, SeaplaneLine>();
        int m_NextNumber = 1;
        long m_LastDay = long.MinValue;
        long m_PendingIncome;
        long m_PendingCost;

        public IEnumerable<SeaplaneLine> Lines => m_Lines.Values;
        public int Count => m_Lines.Count;

        public SeaplaneLine Line(int number) => m_Lines.TryGetValue(number, out SeaplaneLine l) ? l : null;

        public bool SetName(int number, string name)
        {
            SeaplaneLine line = Line(number);
            if (line == null) return false;
            line.Name = Roads.StreetNames.Clean(name);
            Version++;
            return true;
        }

        public bool SetColour(int number, int colour)
        {
            SeaplaneLine line = Line(number);
            if (line == null) return false;
            line.Colour = colour & 0xFFFFFF;
            Version++;
            return true;
        }

        /// <summary>Minutes a day-only craft may fly the base's day.</summary>
        static bool Night(in SeaplaneStop a, in SeaplaneStop b) => a.Base.NightOps && b.Base.NightOps;

        /// <summary>
        /// Minutes a flight spends on the water between the berth and the end of the waterlane it
        /// takes off from, both ends together: the taxi at 20 km/h from the berths to the lane's
        /// far end (the craft takes off into the wind) and a minute of docking.
        /// </summary>
        public static float WaterTaxiMinutes(SeaplaneBase b)
        {
            AirportPart lane = null;
            foreach (AirportPart p in b.Waterlanes)
            {
                if (lane == null || p.Length > lane.Length) lane = p;
            }

            if (lane == null || lane.Points.Count < 2) return 1f;
            (float mx, float mz) = b.Middle;
            (float ax, float az) = lane.Points[0];
            (float bx, float bz) = lane.Points[lane.Points.Count - 1];
            double toA = Math.Sqrt((mx - ax) * (mx - ax) + (mz - az) * (mz - az)), toB = Math.Sqrt((mx - bx) * (mx - bx) + (mz - bz) * (mz - bz));
            double metres = Math.Max(toA, toB);
            return 1f + (float)(metres / (20.0 / 3.6) / 60.0);
        }

        /// <summary>Why a line of <paramref name="type"/> may not fly between two bases, or null: the pads' own rules (<see cref="HeliShuttles.Refusal"/>) and the water's at each (<see cref="SeaplaneReview.Refusal"/>). Marked for translation.</summary>
        public static string Refusal(in SeaplaneStop from, in SeaplaneStop to, SeaplaneServiceType type, in SeaplaneNeeds needs, long day, Func<float, float, float> depthAt, SeaplaneRules rules = null)
        {
            if (type == null) return Translations.Mark("There is no such seaplane service.");
            rules ??= SeaplaneRules.Current;
            string why = HeliShuttles.Refusal(from.Pad, to.Pad, type.ToShuttle(true, 0, 1_440));
            if (why != null) return why;
            why = SeaplaneReview.Refusal(from.Base, needs, day, depthAt, rules);
            return why ?? SeaplaneReview.Refusal(to.Base, needs, day, depthAt, rules);
        }

        /// <summary>Opens a line; its number, or 0 with why not (untranslated, marked by the caller).</summary>
        public int Add(string typeId, in SeaplaneStop from, in SeaplaneStop to, SeaplaneServiceType type, in SeaplaneNeeds needs, long day, Func<float, float, float> depthAt, out string reason,
            SeaplaneRules rules = null)
        {
            reason = m_Lines.Count >= MaxLines ? Translations.Mark("There are as many seaplane lines as a city can run.") : Refusal(from, to, type, needs, day, depthAt, rules);
            if (reason == null)
            {
                foreach (SeaplaneLine l in m_Lines.Values)
                {
                    if (l.TypeId == typeId && ((l.FromBase == from.Base.Id && l.ToBase == to.Base.Id) || (l.FromBase == to.Base.Id && l.ToBase == from.Base.Id)))
                    {
                        reason = Translations.Mark("A seaplane of that kind already flies between these bases.");
                        break;
                    }
                }
            }

            if (reason != null) return 0;
            var line = new SeaplaneLine { Number = m_NextNumber++, TypeId = typeId, FromBase = from.Base.Id, ToBase = to.Base.Id, Flying = true };
            m_Lines[line.Number] = line;
            Version++;
            return line.Number;
        }

        public bool Remove(int number)
        {
            if (!m_Lines.Remove(number)) return false;
            Version++;
            return true;
        }

        /// <summary>
        /// Flies every calendar day begun since the last update (at most <see cref="MaxDaysPerUpdate"/>):
        /// each line whose bases (<paramref name="stopOf"/>, null when gone or not yet open) and type are
        /// there, whose year has come and whose water still takes its craft (<paramref name="needsOf"/>,
        /// <paramref name="depthAt"/>) flies its day; the drive between its bases takes
        /// <paramref name="driveMinutes"/>.
        /// </summary>
        public void Update(long calendarMs, Func<int, SeaplaneStop?> stopOf, Func<HeliPad, HeliPad, float> driveMinutes, int residents,
            Func<string, SeaplaneServiceType> typeOf, Func<SeaplaneServiceType, SeaplaneNeeds> needsOf, Func<float, float, float> depthAt, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            long day = GameCalendar.DayNumber(calendarMs);
            if (m_LastDay == long.MinValue || day < m_LastDay)
            {
                m_LastDay = day;
                return;
            }

            int days = (int)Math.Min(MaxDaysPerUpdate, day - m_LastDay);
            m_LastDay = day;
            if (days <= 0) return;
            int year = GameCalendar.YearOf(calendarMs);
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                SeaplaneServiceType type = typeOf?.Invoke(l.TypeId);
                SeaplaneStop? a = stopOf?.Invoke(l.FromBase), b = stopOf?.Invoke(l.ToBase);
                l.Flying = type != null && a.HasValue && b.HasValue && year >= type.AvailableYear
                    && Refusal(a.Value, b.Value, type, needsOf?.Invoke(type) ?? default, day, depthAt, rules) == null;
                if (!l.Flying) continue;
                float drive = driveMinutes?.Invoke(a.Value.Pad, b.Value.Pad) ?? (float)(HeliShuttles.Km(a.Value.Pad, b.Value.Pad) * 1.3 / 30.0 * 60.0);
                HelicopterServiceType shuttle = type.ToShuttle(Night(a.Value, b.Value), rules.DayOpenMinute, rules.DayCloseMinute);
                // The water-taxi legs at both ends lengthen a flight, as the climb to a higher cruise does a helicopter's.
                HeliRoute route = HeliRoute.Straight(a.Value.Pad, b.Value.Pad);
                route.ExtraMinutes = WaterTaxiMinutes(a.Value.Base) + WaterTaxiMinutes(b.Value.Base);
                HeliShuttleDay d = HeliShuttles.Day(shuttle, a.Value.Pad, b.Value.Pad, drive, residents, 0, route);
                l.Stats.LastDay = d;
                l.Stats.Days += days;
                l.Stats.Flights += (long)d.Departures * days;
                l.Stats.Passengers += (long)d.Passengers * days;
                l.Stats.FareCents += d.FareCents * days;
                l.Stats.CostCents += d.CostCents * days;
                l.Stats.Movements += (long)d.Movements * days;
                m_PendingIncome += d.FareCents * days;
                m_PendingCost += d.CostCents * days;
            }
        }

        /// <summary>Take-offs and landings a day at a base, by the lines flying from it on their last day.</summary>
        public int MovementsAt(int baseId)
        {
            int n = 0;
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                if (l.Flying && (l.FromBase == baseId || l.ToBase == baseId)) n += l.Stats.LastDay.Movements / 2;
            }

            return n;
        }

        /// <summary>Closes every line that touches a base (it was removed).</summary>
        public int RemoveBase(int baseId)
        {
            var gone = new List<int>();
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                if (l.FromBase == baseId || l.ToBase == baseId) gone.Add(l.Number);
            }

            foreach (int n in gone) m_Lines.Remove(n);
            if (gone.Count > 0) Version++;
            return gone.Count;
        }

        /// <summary>The fares that came in and the costs paid since the last call.</summary>
        public void TakeMoney(out long incomeCents, out long costCents)
        {
            incomeCents = m_PendingIncome;
            costCents = m_PendingCost;
            m_PendingIncome = 0;
            m_PendingCost = 0;
        }

        public void Clear()
        {
            m_Lines.Clear();
            Version++;
            m_NextNumber = 1;
            m_LastDay = long.MinValue;
            m_PendingIncome = 0;
            m_PendingCost = 0;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(m_NextNumber);
            w.Write(m_LastDay);
            w.Write(m_PendingIncome);
            w.Write(m_PendingCost);
            w.Write(m_Lines.Count);
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                w.Write(l.Number);
                w.Write(l.TypeId);
                w.Write(l.FromBase);
                w.Write(l.ToBase);
                w.Write(l.Flying);
                w.Write(l.Name ?? string.Empty);
                w.Write(l.Colour);
                HeliLineStats s = l.Stats;
                w.Write(s.Days);
                w.Write(s.Flights);
                w.Write(s.Passengers);
                w.Write(s.FareCents);
                w.Write(s.CostCents);
                w.Write(s.Movements);
                HeliShuttleDay d = s.LastDay;
                w.Write(d.Departures);
                w.Write(d.Passengers);
                w.Write(d.FareCents);
                w.Write(d.CostCents);
                w.Write(d.FlightHours);
                w.Write(d.Movements);
            }
        }

        public void Read(BinaryReader r, int version = SaveVersion)
        {
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"Seaplane lines format {version} is not supported.");
            Clear();
            m_NextNumber = r.ReadInt32();
            m_LastDay = r.ReadInt64();
            m_PendingIncome = r.ReadInt64();
            m_PendingCost = r.ReadInt64();
            int n = r.ReadInt32();
            if (n < 0 || n > MaxLines) throw new InvalidDataException($"Seaplane lines: {n} lines is not a count a save holds.");
            for (int i = 0; i < n; i++)
            {
                var l = new SeaplaneLine { Number = r.ReadInt32(), TypeId = r.ReadString(), FromBase = r.ReadInt32(), ToBase = r.ReadInt32(), Flying = r.ReadBoolean() };
                l.Name = Roads.StreetNames.Clean(r.ReadString());
                l.Colour = r.ReadInt32() & 0xFFFFFF;
                l.Stats = new HeliLineStats
                {
                    Days = r.ReadInt64(), Flights = r.ReadInt64(), Passengers = r.ReadInt64(), FareCents = r.ReadInt64(), CostCents = r.ReadInt64(), Movements = r.ReadInt64(),
                    LastDay = new HeliShuttleDay
                    {
                        Departures = r.ReadInt32(), Passengers = r.ReadInt32(), FareCents = r.ReadInt64(), CostCents = r.ReadInt64(), FlightHours = r.ReadSingle(), Movements = r.ReadInt32(),
                    },
                };
                m_Lines[l.Number] = l;
            }
        }
    }
}
