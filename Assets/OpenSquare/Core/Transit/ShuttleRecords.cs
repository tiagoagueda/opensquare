using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// How the car shuttles did in one calendar month, or in several together (issue #1414): the vehicles that took them,
    /// their trains on time, the waits at the terminals, and the through traffic they shared with the ferry.
    /// </summary>
    public sealed class ShuttleMonth
    {
        /// <summary>Months since January 1970 (<see cref="Calendar.GameCalendar.MonthNumber"/>).</summary>
        public long Month;

        /// <summary>Real vehicles that took a shuttle.</summary>
        public long Cars, Coaches, Lorries;

        /// <summary>Trains due to leave a terminal, and those of them that left on time (trains as drawn, each standing for many).</summary>
        public long TrainsDue, TrainsOnTime;

        /// <summary>Vehicles that drove onto a train, and the seconds they had waited since they came to the check-in (places as drawn).</summary>
        public long Boarded, WaitSeconds;

        /// <summary>Through traffic (<see cref="CrossingDemand"/>): real vehicles by shuttle, by ferry, and turned away at a terminal.</summary>
        public long CrossedByShuttle, CrossedByFerry, TurnedAway;

        public long Vehicles => Cars + Coaches + Lorries;

        /// <summary>Trains that left on time, basis points of those due; -1 when none was.</summary>
        public int PunctualityBp => TrainsDue <= 0 ? -1 : (int)(TrainsOnTime * 10_000 / TrainsDue);

        /// <summary>Whole minutes from the check-in to driving on, on average; -1 when nobody drove on.</summary>
        public int WaitMinutes => Boarded <= 0 ? -1 : (int)(WaitSeconds / Boarded / 60);

        /// <summary>The shuttles' part of the through traffic that crossed, basis points; -1 when none did.</summary>
        public int ShareBp => CrossedByShuttle + CrossedByFerry <= 0 ? -1 : (int)(CrossedByShuttle * 10_000 / (CrossedByShuttle + CrossedByFerry));

        internal void Add(ShuttleMonth m)
        {
            Cars += m.Cars;
            Coaches += m.Coaches;
            Lorries += m.Lorries;
            TrainsDue += m.TrainsDue;
            TrainsOnTime += m.TrainsOnTime;
            Boarded += m.Boarded;
            WaitSeconds += m.WaitSeconds;
            CrossedByShuttle += m.CrossedByShuttle;
            CrossedByFerry += m.CrossedByFerry;
            TurnedAway += m.TurnedAway;
        }
    }

    /// <summary>
    /// The car shuttles' record (issue #1414, docs/TRANSIT.md "Car shuttles"): month by month for a year, for the terminal's
    /// card, the advisors and the figures scenarios set as objectives. Whole numbers, so every machine counts the same.
    /// </summary>
    public sealed class ShuttleRecords
    {
        /// <summary>The months kept: this one and the eleven before it.</summary>
        public const int KeptMonths = 12;

        /// <summary>A train is on time when it leaves no more than this many seconds after its headway is up.</summary>
        public const int OnTimeSeconds = 180;

        /// <summary>The most trains one gap counts as missing.</summary>
        const int MaxMissed = 100;

        public const byte SaveVersion = 1;

        // When a line's last train left each end, and the headway then.
        sealed class Timetable
        {
            public readonly bool[] Left = new bool[2];
            public readonly ulong[] Tick = new ulong[2];
            public readonly int[] Headway = new int[2];
        }

        readonly List<ShuttleMonth> m_Months = new List<ShuttleMonth>();
        readonly SortedDictionary<int, Timetable> m_Lines = new SortedDictionary<int, Timetable>();

        /// <summary>The months with anything to tell, oldest first.</summary>
        public IReadOnlyList<ShuttleMonth> Months => m_Months;

        /// <summary>The month being counted, set by the caller (<see cref="Keep"/>).</summary>
        public long Month { get; private set; }

        /// <summary>It is month <paramref name="month"/>: what happens from now on counts in it, and months more than a year old go.</summary>
        public void Keep(long month)
        {
            if (month == Month) return;
            Month = month;
            m_Months.RemoveAll(m => m.Month <= month - KeptMonths || m.Month > month);
        }

        /// <summary>A month's figures, or null when nothing happened in it.</summary>
        public ShuttleMonth Of(long month)
        {
            foreach (ShuttleMonth m in m_Months)
            {
                if (m.Month == month) return m;
            }

            return null;
        }

        ShuttleMonth At(long month)
        {
            ShuttleMonth found = Of(month);
            if (found != null) return found;
            found = new ShuttleMonth { Month = month };
            int i = m_Months.Count;
            while (i > 0 && m_Months[i - 1].Month > month) i--;
            m_Months.Insert(i, found);
            return found;
        }

        /// <summary>The last twelve months together, this one so far among them.</summary>
        public ShuttleMonth Year()
        {
            var sum = new ShuttleMonth { Month = Month };
            foreach (ShuttleMonth m in m_Months) sum.Add(m);
            return sum;
        }

        /// <summary>The longest average wait of any of the last twelve months, whole minutes (<see cref="ShuttleMonth.WaitMinutes"/>); 0 when nobody waited.</summary>
        public int LongestWaitMinutes()
        {
            int most = 0;
            foreach (ShuttleMonth m in m_Months) most = Math.Max(most, m.WaitMinutes);
            return most;
        }

        /// <summary>Real vehicles of a kind took a shuttle.</summary>
        public void Carry(ShuttleVehicle kind, long vehicles)
        {
            if (vehicles <= 0) return;
            ShuttleMonth m = At(Month);
            if (kind == ShuttleVehicle.Coach) m.Coaches += vehicles;
            else if (kind == ShuttleVehicle.Lorry) m.Lorries += vehicles;
            else if (kind == ShuttleVehicle.Car) m.Cars += vehicles;
        }

        /// <summary>Vehicles drove onto trains, having waited these seconds together since they came to the check-in.</summary>
        public void Waited(int vehicles, long seconds)
        {
            if (vehicles <= 0) return;
            ShuttleMonth m = At(Month);
            m.Boarded += vehicles;
            m.WaitSeconds += Math.Max(0, seconds);
        }

        /// <summary>The through traffic of a month so far, in place of what was known of it.</summary>
        public void Crossed(long month, CrossingCounts counts)
        {
            if (month != Month || counts == null) return;
            long shuttle = 0, ferry = 0, away = 0;
            foreach (ShuttleVehicle kind in CrossingDemand.AllKinds)
            {
                shuttle += counts.Shuttle(kind);
                ferry += counts.Ferry(kind);
                away += counts.TurnedAway(kind);
            }

            if (shuttle + ferry + away == 0) return;
            ShuttleMonth m = At(month);
            m.CrossedByShuttle = shuttle;
            m.CrossedByFerry = ferry;
            m.TurnedAway = away;
        }

        // ------------------------------------------------------------- punctuality

        /// <summary>
        /// A train of a line left one of its terminals (<paramref name="end"/> 0 or 1). It was due a headway after the one
        /// before it, the longer of the headway then and now (the timetable changes during the day). One that leaves
        /// headways late stands for the trains that did not run as well: each counts as due and not on time. The first
        /// train, and the first after the line stood still, is not counted.
        /// </summary>
        public void Departed(int line, int end, ulong tick, int headwaySeconds, int ticksPerSecond)
        {
            if ((uint)end > 1 || headwaySeconds <= 0) return;
            if (!m_Lines.TryGetValue(line, out Timetable t)) m_Lines[line] = t = new Timetable();
            if (t.Left[end] && tick >= t.Tick[end])
            {
                int headway = Math.Max(headwaySeconds, t.Headway[end]);
                long late = Math.Max(0, (long)(tick - t.Tick[end]) / Math.Max(1, ticksPerSecond) - headway);
                ShuttleMonth m = At(Month);
                m.TrainsDue += 1 + Math.Min(MaxMissed, late / headway);
                if (late <= OnTimeSeconds) m.TrainsOnTime++;
            }

            t.Left[end] = true;
            t.Tick[end] = tick;
            t.Headway[end] = headwaySeconds;
        }

        /// <summary>A line does not run now (no service at this hour, or it cannot): its next trains are not late for the time it stood still.</summary>
        public void Stopped(int line) => m_Lines.Remove(line);

        /// <summary>Forgets the timetables of lines that are gone.</summary>
        public void KeepLines(CarShuttles shuttles)
        {
            List<int> gone = null;
            foreach (int line in m_Lines.Keys)
            {
                if (shuttles.Find(line) == null) (gone ??= new List<int>()).Add(line);
            }

            if (gone == null) return;
            foreach (int line in gone) m_Lines.Remove(line);
        }

        // ------------------------------------------------------------------ the save

        /// <summary>
        /// The layout byte and the month being counted; each month kept, oldest first: its number, cars, coaches, lorries,
        /// trains due and on time, vehicles that drove on and the seconds they waited, and the through traffic by shuttle,
        /// by ferry and turned away; then each line by number: for each end whether a train left it, when, and the headway then.
        /// </summary>
        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(Month);
            w.Write(m_Months.Count);
            foreach (ShuttleMonth m in m_Months)
            {
                w.Write(m.Month);
                w.Write(m.Cars);
                w.Write(m.Coaches);
                w.Write(m.Lorries);
                w.Write(m.TrainsDue);
                w.Write(m.TrainsOnTime);
                w.Write(m.Boarded);
                w.Write(m.WaitSeconds);
                w.Write(m.CrossedByShuttle);
                w.Write(m.CrossedByFerry);
                w.Write(m.TurnedAway);
            }

            w.Write(m_Lines.Count);
            foreach (KeyValuePair<int, Timetable> l in m_Lines)
            {
                w.Write(l.Key);
                for (int e = 0; e < 2; e++)
                {
                    w.Write(l.Value.Left[e]);
                    w.Write(l.Value.Tick[e]);
                    w.Write(l.Value.Headway[e]);
                }
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what it holds, as untrusted bytes: a damaged save throws <see cref="InvalidDataException"/>.</summary>
        public void Read(BinaryReader r)
        {
            byte layout = r.ReadByte();
            if (layout != SaveVersion) throw new InvalidDataException($"The save is damaged (car shuttle records layout {layout}).");
            long month = r.ReadInt64();
            var months = new List<ShuttleMonth>();
            int count = BoundedRead.Count(r, 11 * 8, what: "the car shuttles' months");
            for (int i = 0; i < count; i++)
            {
                var m = new ShuttleMonth
                {
                    Month = r.ReadInt64(), Cars = Amount(r), Coaches = Amount(r), Lorries = Amount(r), TrainsDue = Amount(r), TrainsOnTime = Amount(r),
                    Boarded = Amount(r), WaitSeconds = Amount(r), CrossedByShuttle = Amount(r), CrossedByFerry = Amount(r), TurnedAway = Amount(r),
                };
                if (m.TrainsOnTime > m.TrainsDue || (months.Count > 0 && months[months.Count - 1].Month >= m.Month)) throw new InvalidDataException("The save is damaged (a car shuttle month).");
                months.Add(m);
            }

            var lines = new List<(int line, Timetable t)>();
            count = BoundedRead.Count(r, 4 + 2 * 13, what: "the car shuttles' departures");
            for (int i = 0; i < count; i++)
            {
                int line = r.ReadInt32();
                var t = new Timetable();
                for (int e = 0; e < 2; e++)
                {
                    t.Left[e] = r.ReadBoolean();
                    t.Tick[e] = r.ReadUInt64();
                    t.Headway[e] = r.ReadInt32();
                    if (t.Headway[e] < 0) throw new InvalidDataException("The save is damaged (a car shuttle's departures).");
                }

                if (lines.Count > 0 && lines[lines.Count - 1].line >= line) throw new InvalidDataException("The save is damaged (car shuttle departures out of order).");
                lines.Add((line, t));
            }

            Clear();
            Month = month;
            m_Months.AddRange(months);
            foreach ((int line, Timetable t) in lines) m_Lines[line] = t;
        }

        static long Amount(BinaryReader r)
        {
            long n = r.ReadInt64();
            // Sums and shares of a year of these must not run over.
            if (n < 0 || n > long.MaxValue / 1_000_000) throw new InvalidDataException("The save is damaged (a car shuttle month's figures).");
            return n;
        }

        /// <summary>Forgets everything (a save without it).</summary>
        public void Clear()
        {
            Month = 0;
            m_Months.Clear();
            m_Lines.Clear();
        }
    }
}
