using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The through traffic of a crossing that car shuttles serve (issue #1414, docs/TRANSIT.md "Car shuttles"): the
    /// ruleset's <c>car_shuttles.crossing</c> table. How many vehicles a year want to cross from beyond the map to beyond
    /// it, both ways together, and the ferry they may take instead. Without vehicles (the default) there is no such traffic.
    /// </summary>
    public sealed class CrossingDemandRules
    {
        /// <summary>The most vehicles of a kind a year.</summary>
        public const int MaxAYear = 100_000_000;

        /// <summary>Vehicles a year that want to cross, both ways together.</summary>
        public int CarsAYear, CoachesAYear, LorriesAYear;

        /// <summary>Minutes by ferry from the shuttle's terminal to the other one: the way to the port, check-in, the wait, the sailing and driving off.</summary>
        public int FerryMinutes = 150;

        /// <summary>The ferry's fares a vehicle, cents, its people included, and what it charges in the peak season, hundredths of them.</summary>
        public long FerryCarCents = 3_000, FerryCoachCents = 15_000, FerryLorryCents = 12_000;
        public int FerryPeakPercent = 125;

        /// <summary>What an hour is worth to a vehicle and all aboard, cents.</summary>
        public long CarHourCents = 3_000, CoachHourCents = 20_000, LorryHourCents = 4_500;

        /// <summary>What staying at home weighs: like a crossing that costs this many hundredths of the ferry's fare and time.</summary>
        public int HomePercent = 200;

        /// <summary>Whether anyone crosses at all.</summary>
        public bool Any => CarsAYear > 0 || CoachesAYear > 0 || LorriesAYear > 0;

        public int AYear(ShuttleVehicle kind) => kind switch
        {
            ShuttleVehicle.Car => CarsAYear,
            ShuttleVehicle.Coach => CoachesAYear,
            ShuttleVehicle.Lorry => LorriesAYear,
            _ => 0,
        };

        public long HourCents(ShuttleVehicle kind) => kind switch
        {
            ShuttleVehicle.Coach => CoachHourCents,
            ShuttleVehicle.Lorry => LorryHourCents,
            _ => CarHourCents,
        };

        public long FerryFareCents(ShuttleVehicle kind, bool peak)
        {
            long fare = kind switch
            {
                ShuttleVehicle.Coach => FerryCoachCents,
                ShuttleVehicle.Lorry => FerryLorryCents,
                _ => FerryCarCents,
            };
            return peak ? fare * FerryPeakPercent / 100 : fare;
        }
    }

    /// <summary>When vehicles cross (issue #1414): the season, the day of the week and the hour. Whole numbers only.</summary>
    public static class CrossingSeason
    {
        // Monday first, thousandths.
        static readonly int[] s_LeisureWeek = { 900, 800, 820, 900, 1200, 1300, 1080 };
        static readonly int[] s_LorryWeek = { 1050, 1200, 1200, 1200, 1100, 700, 550 };

        // Each hour's part of a day, from midnight.
        static readonly int[] s_LeisureHours = { 10, 6, 6, 10, 20, 35, 50, 60, 65, 68, 68, 65, 62, 60, 58, 56, 54, 50, 45, 40, 35, 28, 20, 14 };
        static readonly int[] s_LorryHours = { 38, 36, 36, 38, 42, 44, 42, 40, 38, 38, 40, 42, 42, 42, 44, 46, 48, 50, 50, 48, 46, 42, 38, 38 };

        /// <summary>
        /// How much of the year's traffic a day has, against the other days (<see cref="YearWeights"/>): cars and coaches
        /// follow leisure travel (<see cref="TourismSeason.LeisurePermille"/>) and the weekend; lorries the working week,
        /// with fewer in the summer holiday month and at Christmas.
        /// </summary>
        public static int DayWeight(bool lorry, int day, Climate climate, bool southern, bool schoolHoliday)
        {
            int dow = OutsideVisitors.DayOfWeek(day);
            return lorry
                ? (500 + TourismSeason.BusinessPermille(day, southern) / 2) * s_LorryWeek[dow] / 1000
                : TourismSeason.LeisurePermille(day, climate, southern, schoolHoliday, 1000) * s_LeisureWeek[dow] / 1000;
        }

        /// <summary>Every day of a year's weights together, for cars and coaches and for lorries.</summary>
        public static (long leisure, long lorry) YearWeights(int year, Climate climate, bool southern, Func<int, bool> schoolHoliday)
        {
            long leisure = 0, lorry = 0;
            int end = (int)GameCalendar.DaysFromCivil(year + 1, 1, 1);
            for (int day = (int)GameCalendar.DaysFromCivil(year, 1, 1); day < end; day++)
            {
                bool holiday = schoolHoliday != null && schoolHoliday(day);
                leisure += DayWeight(false, day, climate, southern, holiday);
                lorry += DayWeight(true, day, climate, southern, holiday);
            }

            return (leisure, lorry);
        }

        /// <summary>The cars a day of the month after <paramref name="day"/>'s brings, thousandths of a day of <paramref name="day"/>'s own month.</summary>
        public static int NextMonthPermille(int day, Climate climate, bool southern, Func<int, bool> schoolHoliday)
        {
            GameCalendar.CivilFromDays(day, out int year, out int month, out int _);
            long Average(int y, int m)
            {
                int first = (int)GameCalendar.DaysFromCivil(y, m, 1), days = GameCalendar.DaysInMonth(y, m);
                long sum = 0;
                for (int d = first; d < first + days; d++) sum += DayWeight(false, d, climate, southern, schoolHoliday != null && schoolHoliday(d));
                return sum / days;
            }

            long now = Average(year, month), next = month == 12 ? Average(year + 1, 1) : Average(year, month + 1);
            return now <= 0 ? 1_000 : (int)(next * 1_000 / now);
        }

        /// <summary>An hour's part of its day, and what the day's parts add up to.</summary>
        public static (int part, int all) HourPart(bool lorry, int hour)
        {
            int[] hours = lorry ? s_LorryHours : s_LeisureHours;
            int all = 0;
            foreach (int h in hours) all += h;
            return (hours[Math.Max(0, Math.Min(23, hour))], all);
        }
    }

    /// <summary>What the traffic across is worked out from now (<see cref="CrossingDemand.Step"/>).</summary>
    public struct CrossingMoment
    {
        /// <summary>The calendar, ms, and the hour and month (<see cref="GameCalendar.MonthNumber"/>) there.</summary>
        public long CalendarMs;

        /// <summary>Today's weights and the year's (<see cref="CrossingSeason"/>).</summary>
        public int LeisureDay, LorryDay;
        public long LeisureYear, LorryYear;

        /// <summary>The real vehicles a place on a train stands for (#1581).</summary>
        public int TimeScale;

        /// <summary>The movement clock and its ticks a second.</summary>
        public ulong Tick;
        public int TicksPerSecond;
    }

    /// <summary>A vehicle that sets off to cross by a shuttle line, from one of its ends; it takes one place on a train.</summary>
    public struct CrossingStart
    {
        public int Line;
        public int From;
        public ShuttleVehicle Kind;
    }

    /// <summary>
    /// What became of the vehicles that wanted to cross, by kind, in millionths of a vehicle: by shuttle, by ferry (those
    /// turned away at the shuttle's terminal among them), and not at all.
    /// </summary>
    public sealed class CrossingCounts
    {
        public const long Vehicle = 1_000_000;

        readonly long[] m_Counts = new long[4 * CrossingDemand.Kinds];

        ref long At(int what, ShuttleVehicle kind) => ref m_Counts[what * CrossingDemand.Kinds + (int)kind - (int)ShuttleVehicle.Car];

        internal ref long ShuttlePart(ShuttleVehicle kind) => ref At(0, kind);
        internal ref long FerryPart(ShuttleVehicle kind) => ref At(1, kind);
        internal ref long HomePart(ShuttleVehicle kind) => ref At(2, kind);
        internal ref long TurnedAwayPart(ShuttleVehicle kind) => ref At(3, kind);

        /// <summary>Vehicles checked in at a shuttle terminal.</summary>
        public long Shuttle(ShuttleVehicle kind) => At(0, kind) / Vehicle;

        /// <summary>Vehicles that took the ferry.</summary>
        public long Ferry(ShuttleVehicle kind) => At(1, kind) / Vehicle;

        /// <summary>Vehicles that did not cross.</summary>
        public long Home(ShuttleVehicle kind) => At(2, kind) / Vehicle;

        /// <summary>Vehicles that found the shuttle's lanes full, or the shuttle not running, when they got there.</summary>
        public long TurnedAway(ShuttleVehicle kind) => At(3, kind) / Vehicle;

        /// <summary>The shuttle's part of those that crossed, thousandths; -1 while nobody has.</summary>
        public int SharePermille(ShuttleVehicle kind)
        {
            double all = (double)At(0, kind) + At(1, kind);
            return all <= 0 ? -1 : (int)(At(0, kind) * 1000.0 / all);
        }

        internal void Take(CrossingCounts from)
        {
            Array.Copy(from.m_Counts, m_Counts, m_Counts.Length);
            from.Clear();
        }

        internal void Clear() => Array.Clear(m_Counts, 0, m_Counts.Length);

        internal void Write(BinaryWriter w)
        {
            foreach (long n in m_Counts) w.Write(n);
        }

        internal static CrossingCounts Read(BinaryReader r)
        {
            var c = new CrossingCounts();
            for (int i = 0; i < c.m_Counts.Length; i++)
            {
                c.m_Counts[i] = r.ReadInt64();
                if (c.m_Counts[i] < 0) throw new InvalidDataException("The save is damaged (the vehicles that crossed).");
            }

            return c;
        }
    }

    /// <summary>
    /// The through traffic over a crossing (issue #1414, docs/TRANSIT.md "Car shuttles"): vehicles from beyond the map that
    /// want to reach the other side and go on beyond it. They come by season, day and hour (<see cref="CrossingSeason"/>),
    /// half each way, and share out between the car shuttle, a ferry and staying at home, by fare and time
    /// (<see cref="Shares"/>): a dear shuttle, or one with long queues, loses them to the ferry. The ferry is a figure in the
    /// rules, not ships. Pure and in a fixed order, so every machine of a multiplayer game does the same.
    /// </summary>
    public sealed class CrossingDemand
    {
        /// <summary>Kinds of vehicles that cross: cars, coaches, lorries.</summary>
        public const int Kinds = 3;

        /// <summary>Shuttle lines whose ends lie this near the crossing's, metres, serve it.</summary>
        public const float SideMetres = 5000f;

        /// <summary>The longest time worked out at once: after a longer gap the rest is forgotten.</summary>
        const long MaxStepMs = 6 * 3_600_000L;

        /// <summary>The most vehicles of a kind that set off from a side in one step; the rest follow.</summary>
        const int MaxStarts = 20;

        const long Million = 1_000_000;

        public const byte SaveVersion = 1;

        static readonly ShuttleVehicle[] s_Kinds = { ShuttleVehicle.Car, ShuttleVehicle.Coach, ShuttleVehicle.Lorry };

        /// <summary>The kinds, in the order they are counted.</summary>
        public static IReadOnlyList<ShuttleVehicle> AllKinds => s_Kinds;

        /// <summary>The month <see cref="ThisMonth"/> counts (<see cref="GameCalendar.MonthNumber"/>).</summary>
        public long Month => m_Month;

        /// <summary>The crossing's two sides: the ends of the first shuttle line found. Kept while a line serves them (saved).</summary>
        public bool HasSides { get; private set; }

        float m_X0, m_Z0, m_X1, m_Z1;

        // Calendar time worked out so far; and the shuttle's vehicles that do not make up a place yet, by side and kind, millionths.
        long m_DoneMs = long.MinValue;
        readonly long[] m_Pending = new long[2 * Kinds];
        long m_Month = long.MinValue;

        /// <summary>No ferry sails now (a strike, a storm): its vehicles take the shuttle or stay at home. Set by the caller, saved.</summary>
        public bool FerryStopped;

        /// <summary>What became of them this month so far, and last month.</summary>
        public CrossingCounts ThisMonth { get; private set; } = new CrossingCounts();
        public CrossingCounts LastMonth { get; private set; } = new CrossingCounts();

        // -------------------------------------------------------------- the choice

        /// <summary>What a crossing costs a vehicle, cents: its fare, and its time at what an hour is worth to it.</summary>
        public static double Cost(long fareCents, double seconds, long hourCents) => Math.Max(1.0, fareCents + seconds / 3600.0 * hourCents);

        /// <summary>
        /// How those who want to cross share out, millionths by shuttle and by ferry, the rest staying at home: each choice
        /// weighs one over the fourth power of its cost, so at the same cost they share evenly, and one a fifth dearer draws
        /// half as many. A cost of infinity: not to be had. Multiplications and divisions only, the same on every machine.
        /// </summary>
        public static (long shuttle, long ferry) Shares(double shuttleCost, double ferryCost, double homeCost)
        {
            double s = Weight(shuttleCost), f = Weight(ferryCost), h = Weight(homeCost);
            double all = s + f + h;
            return all <= 0 ? (0, 0) : ((long)(s / all * Million), (long)(f / all * Million));
        }

        static double Weight(double cost)
        {
            if (double.IsInfinity(cost)) return 0;
            double w = 1000.0 / Math.Max(1.0, cost);
            return w * w * w * w;
        }

        // -------------------------------------------------------------- the lines

        /// <summary>Which end of a line is at side <paramref name="side"/> of the crossing (0 or 1); -1 when the line does not serve it.</summary>
        public int EndAt(ShuttleLine line, int side)
        {
            if (!HasSides || line == null) return -1;
            if (Near(line.X0, line.Z0, m_X0, m_Z0) && Near(line.X1, line.Z1, m_X1, m_Z1)) return side;
            if (Near(line.X1, line.Z1, m_X0, m_Z0) && Near(line.X0, line.Z0, m_X1, m_Z1)) return 1 - side;
            return -1;
        }

        static bool Near(float ax, float az, float bx, float bz)
        {
            double dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= (double)SideMetres * SideMetres;
        }

        static bool Serves(ShuttleLine l) => l.Ends[0].IsTerminal && l.Ends[1].IsTerminal;

        // The crossing's sides: kept while a line serves them, else those of the lowest-numbered line between two terminals. False: none.
        bool KeepSides(CarShuttles shuttles)
        {
            ShuttleLine first = null;
            foreach (ShuttleLine l in shuttles.Lines)
            {
                if (!Serves(l)) continue;
                if (EndAt(l, 0) >= 0) return true;
                first ??= l;
            }

            if (first == null) return false;
            HasSides = true;
            m_X0 = first.X0;
            m_Z0 = first.Z0;
            m_X1 = first.X1;
            m_Z1 = first.Z1;
            Array.Clear(m_Pending, 0, m_Pending.Length);
            return true;
        }

        /// <summary>
        /// The cheapest way over by shuttle now for a vehicle of a kind at a side of the crossing: the line, the end it boards
        /// at, and its <see cref="Cost"/>, infinity when no line takes it. <paramref name="onTheWay"/>: for a line's end, the
        /// vehicles driving there now and how many seconds such a drive takes; those the trains do not take away in that
        /// time will be ahead of it.
        /// </summary>
        public (int line, int from, double cost) BestShuttle(CarShuttles shuttles, CrossingDemandRules rules, int side, ShuttleVehicle kind,
            Func<int, int, (int vehicles, float seconds)> onTheWay, ulong tick, int ticksPerSecond)
        {
            (int line, int from, double cost) best = (0, -1, double.PositiveInfinity);
            foreach (ShuttleLine l in shuttles.Lines)
            {
                int from = EndAt(l, side);
                if (from < 0) continue;
                ShuttleQuote q = shuttles.Quote(l, from, kind, 1, tick, ticksPerSecond);
                if (!q.Ok) continue;
                double seconds = q.Seconds;
                if (onTheWay != null)
                {
                    (int vehicles, float drive) = onTheWay(l.Number, from);
                    double trains = vehicles / (double)Math.Max(1, l.Train.PlacesFor(kind)) - drive / Math.Max(1, l.HeadwaySeconds);
                    if (trains > 0) seconds += trains * l.HeadwaySeconds;
                }

                double cost = Cost(q.FareCents, seconds, rules.HourCents(kind));
                if (cost < best.cost) best = (l.Number, from, cost);
            }

            return best;
        }

        // -------------------------------------------------------------- each step

        /// <summary>
        /// The traffic since the last step: those who want to cross choose, and the vehicles that set off for a shuttle
        /// terminal now are added to <paramref name="starts"/>, one for each place on a train. The caller drives them there
        /// and says how it went (<see cref="CheckedIn"/>, <see cref="TurnedAway"/>).
        /// </summary>
        public void Step(CarShuttles shuttles, CrossingDemandRules rules, in CrossingMoment now, Func<int, int, (int vehicles, float seconds)> onTheWay, List<CrossingStart> starts)
        {
            long month = GameCalendar.MonthNumber(now.CalendarMs);
            if (month != m_Month)
            {
                // Months nobody saw (the crossing was closed) leave nothing to compare with.
                if (month == m_Month + 1) LastMonth.Take(ThisMonth);
                else LastMonth.Clear();
                ThisMonth.Clear();
                m_Month = month;
            }

            long elapsed = m_DoneMs == long.MinValue ? 0 : Math.Max(0, Math.Min(MaxStepMs, now.CalendarMs - m_DoneMs));
            m_DoneMs = now.CalendarMs;
            if (rules == null || !rules.Any || !KeepSides(shuttles)) return;
            int hour = (int)((now.CalendarMs - GameCalendar.DayNumber(now.CalendarMs) * GameCalendar.MsPerDay) / 3_600_000L);
            long place = Math.Max(1, now.TimeScale) * Million;
            foreach (ShuttleVehicle kind in s_Kinds)
            {
                bool lorry = kind == ShuttleVehicle.Lorry;
                long coming = Coming(rules.AYear(kind), lorry ? now.LorryDay : now.LeisureDay, lorry ? now.LorryYear : now.LeisureYear, CrossingSeason.HourPart(lorry, hour), elapsed);
                double sailing = rules.FerryMinutes * 60.0;
                double home = Cost(rules.FerryFareCents(kind, false), sailing, rules.HourCents(kind)) * rules.HomePercent / 100.0;
                double ferry = FerryStopped ? double.PositiveInfinity : Cost(rules.FerryFareCents(kind, shuttles.Peak), sailing, rules.HourCents(kind));
                for (int side = 0; side < 2; side++)
                {
                    long wanting = side == 0 ? coming / 2 : coming - coming / 2;
                    ref long pending = ref m_Pending[side * Kinds + (int)kind - (int)ShuttleVehicle.Car];
                    if (wanting <= 0 && pending < place) continue;
                    (int line, int from, double cost) = BestShuttle(shuttles, rules, side, kind, onTheWay, now.Tick, now.TicksPerSecond);
                    (long byShuttle, long byFerry) = Shares(cost, ferry, home);
                    long shuttle = Part(wanting, byShuttle), sails = Part(wanting, byFerry);
                    pending += shuttle;
                    ThisMonth.FerryPart(kind) += sails;
                    ThisMonth.HomePart(kind) += wanting - shuttle - sails;
                    if (from < 0) continue;
                    for (int n = 0; n < MaxStarts && pending >= place; n++)
                    {
                        pending -= place;
                        starts.Add(new CrossingStart { Line = line, From = from, Kind = kind });
                    }
                }
            }
        }

        /// <summary>
        /// Millionths of a vehicle that come to cross in <paramref name="elapsedMs"/>: the year's, by the day's weight in the
        /// year's and the hour's part of the day.
        /// </summary>
        public static long Coming(int aYear, int dayWeight, long yearWeight, (int part, int all) hour, long elapsedMs)
        {
            if (aYear <= 0 || dayWeight <= 0 || yearWeight <= 0 || hour.all <= 0 || elapsedMs <= 0) return 0;
            long day = Math.Min(aYear, CrossingDemandRules.MaxAYear) * Million / yearWeight * dayWeight;
            long inHour = day / hour.all * hour.part;
            return (long)(inHour * (elapsedMs / 3_600_000.0));
        }

        // A share in millionths of an amount.
        static long Part(long amount, long millionths) => (long)(amount * (millionths / (double)Million));

        /// <summary>A vehicle that set off checked in at the terminal: as many as a place stands for take the shuttle.</summary>
        public void CheckedIn(ShuttleVehicle kind, int timeScale) => ThisMonth.ShuttlePart(kind) += Math.Max(1, timeScale) * Million;

        /// <summary>A vehicle that set off found no room at the terminal: as many as a place stands for go to the ferry, or home when none sails.</summary>
        public void TurnedAway(ShuttleVehicle kind, int timeScale)
        {
            long vehicles = Math.Max(1, timeScale) * Million;
            ThisMonth.TurnedAwayPart(kind) += vehicles;
            if (FerryStopped) ThisMonth.HomePart(kind) += vehicles;
            else ThisMonth.FerryPart(kind) += vehicles;
        }

        // -------------------------------------------------------------- the save

        /// <summary>
        /// The layout byte, whether the crossing has sides (then their x and z), the calendar time worked out, the shuttle's
        /// vehicles that do not make up a place yet (by side: cars, coaches, lorries), whether the ferry is stopped, the
        /// month, and its counts and the last month's (by shuttle, by ferry, at home, turned away; each cars, coaches, lorries).
        /// </summary>
        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(HasSides);
            if (HasSides)
            {
                w.Write(m_X0);
                w.Write(m_Z0);
                w.Write(m_X1);
                w.Write(m_Z1);
            }

            w.Write(m_DoneMs);
            foreach (long p in m_Pending) w.Write(p);
            w.Write(FerryStopped);
            w.Write(m_Month);
            ThisMonth.Write(w);
            LastMonth.Write(w);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what it holds, as untrusted bytes: a damaged save throws <see cref="InvalidDataException"/>.</summary>
        public void Read(BinaryReader r)
        {
            byte layout = r.ReadByte();
            if (layout != SaveVersion) throw new InvalidDataException($"The save is damaged (crossing traffic layout {layout}).");
            bool sides = r.ReadBoolean();
            var at = new float[4];
            for (int i = 0; sides && i < 4; i++)
            {
                at[i] = r.ReadSingle();
                if (float.IsNaN(at[i]) || float.IsInfinity(at[i])) throw new InvalidDataException("The save is damaged (the sides of a crossing).");
            }

            long done = r.ReadInt64();
            var pending = new long[m_Pending.Length];
            for (int i = 0; i < pending.Length; i++)
            {
                pending[i] = r.ReadInt64();
                if (pending[i] < 0) throw new InvalidDataException("The save is damaged (the vehicles that set off to cross).");
            }

            bool stopped = r.ReadBoolean();
            long month = r.ReadInt64();
            CrossingCounts now = CrossingCounts.Read(r), last = CrossingCounts.Read(r);

            HasSides = sides;
            (m_X0, m_Z0, m_X1, m_Z1) = (at[0], at[1], at[2], at[3]);
            m_DoneMs = done;
            Array.Copy(pending, m_Pending, pending.Length);
            FerryStopped = stopped;
            m_Month = month;
            ThisMonth = now;
            LastMonth = last;
        }

        /// <summary>Forgets everything (a save without it).</summary>
        public void Clear()
        {
            HasSides = false;
            m_X0 = m_Z0 = m_X1 = m_Z1 = 0f;
            m_DoneMs = long.MinValue;
            Array.Clear(m_Pending, 0, m_Pending.Length);
            FerryStopped = false;
            m_Month = long.MinValue;
            ThisMonth.Clear();
            LastMonth.Clear();
        }
    }
}
