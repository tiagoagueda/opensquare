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

        /// <summary>Passengers a day of the airport the base lies in (issue #1438); 0: it is in none.</summary>
        public readonly int AirportPassengersPerDay;

        /// <summary>Take-offs and landings an hour its air traffic control takes (its tier's cap, issue #1438); 0: no cap.</summary>
        public readonly int CapPerHour;

        public SeaplaneStop(SeaplaneBase b, int airportPassengersPerDay = 0, int capPerHour = 0)
        {
            Base = b;
            AirportPassengersPerDay = Math.Max(0, airportPassengersPerDay);
            CapPerHour = Math.Max(0, capPerHour);
            (float x, float z) = b.Middle;
            Pad = new HeliPad { Id = b.Id, X = x, Z = z, Passengers = b.Passengers, Airport = AirportPassengersPerDay > 0 };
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

        /// <summary>The share of its last day's hours the water and the weather at both bases let it fly (issue #1439), 0 to 1, and what stopped it most of the rest.</summary>
        public float OpenShare { get; internal set; } = 1f;
        public SeaplaneShut Shut { get; internal set; }

        /// <summary>Today's hours so far: flown, and stopped by each reason (by <see cref="SeaplaneShut"/>, from 1).</summary>
        internal int OpenHours;
        internal readonly int[] ShutHours = new int[Reasons];
        internal const int Reasons = 4;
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
        /// <summary>Format of <see cref="Write"/>. 1: the first. 2: the airport's passengers, and the hours the water let each line fly (issues #1438 and #1439).</summary>
        public const int SaveVersion = 2;

        public const int MaxLines = 64;
        public const int MaxDaysPerUpdate = 31;

        /// <summary>Changes whenever a line opens, closes, is renamed or recoloured, or the lines are cleared or read.</summary>
        public uint Version { get; private set; }

        readonly SortedDictionary<int, SeaplaneLine> m_Lines = new SortedDictionary<int, SeaplaneLine>();
        int m_NextNumber = 1;
        long m_LastDay = long.MinValue;
        long m_LastHour = long.MinValue;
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

        /// <summary>Why the lines there are leave no room for this one (marked for translation), or null: as many as a city can run, or the same line already.</summary>
        public string TakenRefusal(string typeId, int fromBase, int toBase)
        {
            if (m_Lines.Count >= MaxLines) return Translations.Mark("There are as many seaplane lines as a city can run.");
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                if (l.TypeId == typeId && ((l.FromBase == fromBase && l.ToBase == toBase) || (l.FromBase == toBase && l.ToBase == fromBase)))
                    return Translations.Mark("A seaplane of that kind already flies between these bases.");
            }

            return null;
        }

        /// <summary>Opens a line; its number, or 0 with why not (untranslated, marked by the caller).</summary>
        public int Add(string typeId, in SeaplaneStop from, in SeaplaneStop to, SeaplaneServiceType type, in SeaplaneNeeds needs, long day, Func<float, float, float> depthAt, out string reason,
            SeaplaneRules rules = null)
        {
            reason = TakenRefusal(typeId, from.Base.Id, to.Base.Id) ?? Refusal(from, to, type, needs, day, depthAt, rules);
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
        /// Notes, once in each calendar hour, whether the water and the weather let each line fly it
        /// (issue #1439): <paramref name="nowAt"/> is what stops the line's type at a base this hour. Only the
        /// hours of its timetable count; the day's flights are then cut to the share it could fly
        /// (<see cref="Update"/>, called first so a day's last hours count in it).
        /// </summary>
        public void SampleHour(long calendarMs, Func<int, SeaplaneStop?> stopOf, Func<string, SeaplaneServiceType> typeOf, Func<SeaplaneBase, SeaplaneServiceType, SeaplaneShut> nowAt, SeaplaneRules rules = null)
        {
            long hour = GameCalendar.FloorDiv(calendarMs, GameCalendar.MsPerHour);
            if (hour == m_LastHour || nowAt == null) return;
            m_LastHour = hour;
            rules ??= SeaplaneRules.Current;
            int minute = (int)(hour - GameCalendar.FloorDiv(hour, 24) * 24) * 60 + 30;
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                SeaplaneServiceType type = typeOf?.Invoke(l.TypeId);
                SeaplaneStop? a = stopOf?.Invoke(l.FromBase), b = stopOf?.Invoke(l.ToBase);
                if (type == null || !a.HasValue || !b.HasValue) continue;
                HelicopterServiceType t = type.ToShuttle(Night(a.Value, b.Value), rules.DayOpenMinute, rules.DayCloseMinute);
                if (minute < t.OpenMinute || minute >= t.CloseMinute) continue;
                SeaplaneShut shut = nowAt(a.Value.Base, type);
                if (shut == SeaplaneShut.None) shut = nowAt(b.Value.Base, type);
                int k = (int)shut;
                if (k <= 0 || k > SeaplaneLine.Reasons) l.OpenHours++;
                else l.ShutHours[k - 1]++;
            }
        }

        /// <summary>Closes a line's day of hours: its share and what stopped it most, and starts the next.</summary>
        static void CloseDay(SeaplaneLine l)
        {
            int shut = 0, most = 0;
            l.Shut = SeaplaneShut.None;
            for (int i = 0; i < SeaplaneLine.Reasons; i++)
            {
                shut += l.ShutHours[i];
                if (l.ShutHours[i] > most)
                {
                    most = l.ShutHours[i];
                    l.Shut = (SeaplaneShut)(i + 1);
                }

                l.ShutHours[i] = 0;
            }

            l.OpenShare = shut == 0 ? 1f : l.OpenHours / (float)(l.OpenHours + shut);
            l.OpenHours = 0;
        }

        /// <summary>A line that flies today: what its day is worked out from.</summary>
        struct Flight
        {
            public SeaplaneLine Line;
            public HelicopterServiceType Shuttle;
            public SeaplaneStop From, To;
            public HeliRoute Route;
            public float Drive;

            public HeliShuttleDay Day(int residents) =>
                HeliShuttles.Day(Shuttle, From.Pad, To.Pad, Drive, residents, From.AirportPassengersPerDay + To.AirportPassengersPerDay, Route);

            /// <summary>
            /// Take-offs and landings an hour it asks of each of its bases, before any cap: one each way a
            /// departure; a charter's as many as are booked (never what a cap left it the day before).
            /// </summary>
            public double AskedPerHour(int residents) => Shuttle.Charter
                ? Day(residents).Movements / 2 / (Math.Max(1, Shuttle.CloseMinute - Shuttle.OpenMinute) / 60.0)
                : 2.0 * 60 / Math.Max(1, Shuttle.HeadwayMinutes);
        }

        /// <summary>The headway, minutes, that lets a type leave this many times a day each way, at least once and no oftener than its own.</summary>
        static int Headway(HelicopterServiceType t, int departures) =>
            Math.Max(t.HeadwayMinutes, Math.Max(1, t.CloseMinute - t.OpenMinute) / Math.Max(1, departures) + 1);

        /// <summary>
        /// Flies every calendar day begun since the last update (at most <see cref="MaxDaysPerUpdate"/>):
        /// each line whose bases (<paramref name="stopOf"/>, null when gone or not yet open) and type are
        /// there, whose year has come and whose water still takes its craft (<paramref name="needsOf"/>,
        /// <paramref name="depthAt"/>) flies its day; the drive between its bases takes
        /// <paramref name="driveMinutes"/>. The hours the water stopped it are flights not flown
        /// (<see cref="SampleHour"/>), a base's air traffic control spreads the departures to its cap, a
        /// base in an airport takes that airport's passengers too, and the way is
        /// <paramref name="routeOf"/>'s (null: straight; <see cref="SeaplaneAirspace.Route"/>).
        /// </summary>
        public void Update(long calendarMs, Func<int, SeaplaneStop?> stopOf, Func<HeliPad, HeliPad, float> driveMinutes, int residents,
            Func<string, SeaplaneServiceType> typeOf, Func<SeaplaneServiceType, SeaplaneNeeds> needsOf, Func<float, float, float> depthAt, SeaplaneRules rules = null,
            Func<HeliPad, HeliPad, HeliRoute> routeOf = null)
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
            // Who flies today, and what they ask of each base's air traffic control, together.
            var flights = new List<Flight>();
            var asked = new Dictionary<int, double>();
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                CloseDay(l);
                SeaplaneServiceType type = typeOf?.Invoke(l.TypeId);
                SeaplaneStop? a = stopOf?.Invoke(l.FromBase), b = stopOf?.Invoke(l.ToBase);
                l.Flying = type != null && a.HasValue && b.HasValue && year >= type.AvailableYear
                    && Refusal(a.Value, b.Value, type, needsOf?.Invoke(type) ?? default, day, depthAt, rules) == null;
                if (!l.Flying) continue;
                HeliRoute route = routeOf?.Invoke(a.Value.Pad, b.Value.Pad) ?? HeliRoute.Straight(a.Value.Pad, b.Value.Pad);
                l.Flying = route.Ok;
                if (!l.Flying) continue;
                // The water-taxi legs at both ends lengthen a flight, as the climb to a higher cruise does a helicopter's.
                route.ExtraMinutes = WaterTaxiMinutes(a.Value.Base) + WaterTaxiMinutes(b.Value.Base);
                var f = new Flight
                {
                    Line = l, From = a.Value, To = b.Value, Route = route,
                    Shuttle = type.ToShuttle(Night(a.Value, b.Value), rules.DayOpenMinute, rules.DayCloseMinute),
                    Drive = driveMinutes?.Invoke(a.Value.Pad, b.Value.Pad) ?? (float)(HeliShuttles.Km(a.Value.Pad, b.Value.Pad) * 1.3 / 30.0 * 60.0),
                };
                flights.Add(f);
                double perHour = f.AskedPerHour(residents);
                foreach (int id in new[] { l.FromBase, l.ToBase }) asked[id] = (asked.TryGetValue(id, out double n) ? n : 0) + perHour;
            }

            double Granted(in SeaplaneStop s) => s.CapPerHour <= 0 || !asked.TryGetValue(s.Base.Id, out double n) || n <= s.CapPerHour ? 1 : s.CapPerHour / n;

            foreach (Flight f in flights)
            {
                SeaplaneLine l = f.Line;
                HelicopterServiceType shuttle = f.Shuttle;
                double granted = Math.Min(Granted(f.From), Granted(f.To));
                // A charter's flights are its bookings: those are cut to the share, not its timetable.
                if (granted < 1) shuttle.HeadwayMinutes = shuttle.Charter ? Headway(shuttle, (int)(f.Day(residents).Departures / 2 * granted)) : (int)Math.Ceiling(shuttle.HeadwayMinutes / granted);
                if (l.OpenShare < 1f) shuttle.CloseMinute = shuttle.OpenMinute + (int)((shuttle.CloseMinute - shuttle.OpenMinute) * l.OpenShare);
                HeliShuttleDay d = f.Day(residents);
                l.Stats.LastDay = d;
                l.Stats.Days += days;
                l.Stats.Flights += (long)d.Departures * days;
                l.Stats.Passengers += (long)d.Passengers * days;
                l.Stats.AirportPassengers += (long)d.AirportPassengers * days;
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

        /// <summary>
        /// The take-offs and landings at a base in each hour of the day (24 numbers), by service type
        /// and in its id's order, as flown on the lines' last day: each line's spread over its timetable
        /// (<paramref name="nightAt"/>: whether a base is lit). For the noise contours (issue #1438), which hear
        /// them <paramref name="stepped"/>, so that what they hear changes only with <see cref="NoiseStamp"/>.
        /// </summary>
        public SortedDictionary<string, double[]> HourlyAt(int baseId, Func<string, SeaplaneServiceType> typeOf, Func<int, bool> nightAt, SeaplaneRules rules = null, bool stepped = false)
        {
            rules ??= SeaplaneRules.Current;
            var byType = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int[]> k in DayAndNight(baseId, typeOf, nightAt))
            {
                SeaplaneServiceType type = typeOf(k.Key);
                var hours = new double[24];
                for (int lit = 0; lit < 2; lit++)
                {
                    HelicopterServiceType t = type.ToShuttle(lit == 1, rules.DayOpenMinute, rules.DayCloseMinute);
                    double minutes = Math.Max(1, t.CloseMinute - t.OpenMinute), movements = stepped ? Stepped(k.Value[lit]) : k.Value[lit];
                    for (int h = 0; h < 24; h++) hours[h] += movements * Math.Max(0, Math.Min(t.CloseMinute, h * 60 + 60) - Math.Max(t.OpenMinute, h * 60)) / minutes;
                }

                byType[k.Key] = hours;
            }

            return byType;
        }

        /// <summary>The take-offs and landings of a day at a base by service type: first those of the lines kept to the daylight, then those of the lines lit at both ends.</summary>
        SortedDictionary<string, int[]> DayAndNight(int baseId, Func<string, SeaplaneServiceType> typeOf, Func<int, bool> nightAt)
        {
            var byType = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
            foreach (SeaplaneLine l in m_Lines.Values)
            {
                int movements = l.Stats.LastDay.Movements / 2;
                if (!l.Flying || movements <= 0 || (l.FromBase != baseId && l.ToBase != baseId) || typeOf?.Invoke(l.TypeId) == null) continue;
                bool lit = nightAt != null && nightAt(l.FromBase) && nightAt(l.ToBase);
                if (!byType.TryGetValue(l.TypeId, out int[] n)) byType[l.TypeId] = n = new int[2];
                n[lit ? 1 : 0] += movements;
            }

            return byType;
        }

        /// <summary>A number of movements in steps of a quarter of a doubling (under 1 dB), so the contours are not built again for a flight more or less.</summary>
        static double Stepped(double movements) => movements <= 0 ? 0 : Math.Pow(2, Math.Round(4 * Math.Log(movements, 2)) / 4);

        /// <summary>What the noise contours hear of the lines at the bases, as a text that changes when <see cref="HourlyAt"/>'s stepped numbers do; empty with no base.</summary>
        public string NoiseStamp(IEnumerable<SeaplaneBase> bases, Func<string, SeaplaneServiceType> typeOf)
        {
            var night = new HashSet<int>();
            foreach (SeaplaneBase b in bases)
            {
                if (b.NightOps) night.Add(b.Id);
            }

            var stamp = new System.Text.StringBuilder();
            foreach (SeaplaneBase b in bases)
            {
                stamp.Append(b.Id).Append(':');
                foreach (KeyValuePair<string, int[]> k in DayAndNight(b.Id, typeOf, night.Contains))
                {
                    stamp.Append(k.Key);
                    foreach (int movements in k.Value) stamp.Append(' ').Append(Stepped(movements).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                    stamp.Append(',');
                }

                stamp.Append(';');
            }

            return stamp.ToString();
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
            m_LastHour = long.MinValue;
            m_PendingIncome = 0;
            m_PendingCost = 0;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(m_NextNumber);
            w.Write(m_LastDay);
            w.Write(m_PendingIncome);
            w.Write(m_PendingCost);
            w.Write(m_LastHour);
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
                w.Write(s.AirportPassengers);
                w.Write(d.AirportPassengers);
                w.Write(l.OpenShare);
                w.Write((byte)l.Shut);
                w.Write(l.OpenHours);
                foreach (int hours in l.ShutHours) w.Write(hours);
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
            if (version >= 2) m_LastHour = r.ReadInt64();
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
                if (version >= 2)
                {
                    l.Stats.AirportPassengers = r.ReadInt64();
                    HeliShuttleDay d = l.Stats.LastDay;
                    d.AirportPassengers = r.ReadInt32();
                    l.Stats.LastDay = d;
                    l.OpenShare = Math.Max(0f, Math.Min(1f, r.ReadSingle()));
                    l.Shut = (SeaplaneShut)r.ReadByte();
                    l.OpenHours = r.ReadInt32();
                    for (int k = 0; k < SeaplaneLine.Reasons; k++) l.ShutHours[k] = r.ReadInt32();
                }

                m_Lines[l.Number] = l;
            }
        }
    }
}
