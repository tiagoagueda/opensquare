using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Supply and demand of one line, by hour of the calendar day, so peaks
    /// show. Counts are riders as simulated, one place each on the vehicle;
    /// <see cref="TransitStatsBook.TripsPerRider"/> turns them into real trips
    /// (see docs/TRANSIT.md on sampling). Kept for today and yesterday.
    /// </summary>
    public sealed class LineDayStats
    {
        public const int Hours = 24;

        public readonly int[] Departures = new int[Hours];
        public readonly int[] Boardings = new int[Hours];
        public readonly int[] Alightings = new int[Hours];

        /// <summary>People left behind at stops because the vehicle was full.</summary>
        public readonly int[] Denied = new int[Hours];

        /// <summary>Places offered and used over distance: place-km and passenger-km.</summary>
        public readonly double[] PlaceKm = new double[Hours];
        public readonly double[] PassengerKm = new double[Hours];

        /// <summary>Highest load seen leaving a stop, and the comfort capacity it was measured against.</summary>
        public readonly int[] MaxLoad = new int[Hours];

        /// <summary>Total seconds boarders waited, for the average.</summary>
        public readonly double[] WaitSeconds = new double[Hours];

        /// <summary>Calls where the vehicle left above comfort load.</summary>
        public readonly int[] CrowdedCalls = new int[Hours];
        public readonly int[] Calls = new int[Hours];

        public double VehicleKm;
        public double VehicleHours;
        public long FaresCents;

        /// <summary>Riders who came to wait for the line and found the platform (and the concourse) full, so they left (#1533).</summary>
        public long TurnedAway;

        // ---------------------------------------------------------------- per leg (#674)

        /// <summary>Most legs a line's statistics keep (a hostile save is refused, not believed).</summary>
        public const int MaxLegs = 10_000;

        /// <summary>
        /// The stops the leg figures were counted over (<see cref="LegLayouts.Key"/>); 0 before any.
        /// A line whose stops change starts its legs again, so a figure never lands on the wrong leg.
        /// </summary>
        public int LegLayout { get; private set; }

        /// <summary>
        /// Per leg, from the stop of that index in the round to the next: riders aboard as the
        /// vehicles left the stop, summed over the day (riders as simulated: times
        /// <see cref="TransitStatsBook.TripsPerRider"/> for real trips); the calls; the calls that
        /// left above comfort load; those left behind because it was full; and the highest load
        /// leaving, with the comfort places it was measured against. Empty until a call is counted.
        /// </summary>
        public int[] LegRiders = Array.Empty<int>();
        public int[] LegCalls = Array.Empty<int>();
        public int[] LegCrowded = Array.Empty<int>();
        public int[] LegLeftBehind = Array.Empty<int>();
        public int[] LegPeakLoad = Array.Empty<int>();
        public int[] LegPeakComfort = Array.Empty<int>();

        /// <summary>How many legs are counted (0 before any call).</summary>
        public int LegCount => LegRiders.Length;

        /// <summary>
        /// Makes the leg figures fit a round of <paramref name="legs"/> stops laid out as
        /// <paramref name="layout"/>: kept when they already do, started again (empty) when not.
        /// False when the request is out of range.
        /// </summary>
        public bool FitLegs(int layout, int legs)
        {
            if (legs <= 0 || legs > MaxLegs)
            {
                return false;
            }

            if (layout == LegLayout && legs == LegRiders.Length)
            {
                return true;
            }

            LegLayout = layout;
            LegRiders = new int[legs];
            LegCalls = new int[legs];
            LegCrowded = new int[legs];
            LegLeftBehind = new int[legs];
            LegPeakLoad = new int[legs];
            LegPeakComfort = new int[legs];
            return true;
        }

        public int TotalBoardings => Sum(Boardings);
        public int TotalDenied => Sum(Denied);

        /// <summary>Passenger-km over place-km, basis points: how full the line runs on average.</summary>
        public int LoadFactorBp => Ratio(Sum(PassengerKm), Sum(PlaceKm));

        public int LoadFactorBpAt(int hour) => Ratio(PassengerKm[hour], PlaceKm[hour]);

        /// <summary>Average wait of those who boarded, seconds.</summary>
        public double AverageWaitSeconds
        {
            get
            {
                int b = TotalBoardings;
                return b == 0 ? 0 : Sum(WaitSeconds) / b;
            }
        }

        /// <summary>The hour with the most boardings, or -1 on a day without riders.</summary>
        public int PeakHour
        {
            get
            {
                int best = -1, most = 0;
                for (int h = 0; h < Hours; h++)
                {
                    if (Boardings[h] > most)
                    {
                        most = Boardings[h];
                        best = h;
                    }
                }

                return best;
            }
        }

        static int Ratio(double a, double b) => b <= 0 ? 0 : (int)Math.Round(a * 10_000 / b);

        static int Sum(int[] a)
        {
            int s = 0;
            foreach (int x in a) s += x;
            return s;
        }

        static double Sum(double[] a)
        {
            double s = 0;
            foreach (double x in a) s += x;
            return s;
        }
    }

    /// <summary>
    /// The key of a round's stops in order (#674), so a line's figures per leg are
    /// started again when its stops change: a hash of the stops' keys and their
    /// count, never 0. The same on every machine.
    /// </summary>
    public static class LegLayouts
    {
        public const int Seed = unchecked((int)2166136261);

        /// <summary>The key so far with one more stop.</summary>
        public static int Add(int hash, long stopKey)
        {
            unchecked
            {
                hash = (hash ^ (int)stopKey) * 16777619;
                hash = (hash ^ (int)(stopKey >> 32)) * 16777619;
                return hash;
            }
        }

        /// <summary>The key once every stop is added: the count mixed in, never 0.</summary>
        public static int Finish(int hash, int stops)
        {
            unchecked
            {
                hash = (hash ^ stops) * 16777619;
                return hash == 0 ? 1 : hash;
            }
        }

        /// <summary>The key of a round of stops.</summary>
        public static int Key(IReadOnlyList<long> stops)
        {
            int hash = Seed;
            int n = stops?.Count ?? 0;
            for (int i = 0; i < n; i++) hash = Add(hash, stops[i]);
            return Finish(hash, n);
        }
    }

    /// <summary>How the day's trips were made: the demand side, all modes, real trips.</summary>
    public sealed class ModeSplit
    {
        public long Walk;
        public long Bike;
        public long Car;
        public long PublicTransport;

        /// <summary>Trips by taxi (issue #184).</summary>
        public long Taxi;

        /// <summary>Trips that chose a taxi but none came in time (they count under <see cref="Taxi"/> too).</summary>
        public long TaxiGaveUp;

        /// <summary>Trips on a shared bike or e-scooter (issue #175).</summary>
        public long SharedBike;

        /// <summary>Trips that drove or cycled to a station and rode on (issue #180), and their ways home fetching the vehicle.</summary>
        public long ParkAndRide;
        public long BikeAndRide;

        /// <summary>Trips in a car booked by app (ride-hailing or a robotaxi, #422, #423) and in a shared car (#424).</summary>
        public long RideHail;
        public long CarShare;

        /// <summary>Trips that wanted public transport but found no journey (no stop in reach, nothing connects).</summary>
        public long NoTransitJourney;

        /// <summary>Riders who gave up waiting.</summary>
        public long GaveUp;

        /// <summary>Trips turned away by a full platform (#1533): they never waited, so they do not count under <see cref="GaveUp"/>.</summary>
        public long TurnedAway;

        public long Total => Walk + Bike + Car + PublicTransport + Taxi + SharedBike + ParkAndRide + BikeAndRide + RideHail + CarShare;

        public void Add(TripMode mode, long weight)
        {
            switch (mode)
            {
                case TripMode.Walk: Walk += weight; break;
                case TripMode.Bike: Bike += weight; break;
                case TripMode.Car: Car += weight; break;
                case TripMode.Taxi: Taxi += weight; break;
                case TripMode.SharedBike: SharedBike += weight; break;
                case TripMode.ParkAndRide: ParkAndRide += weight; break;
                case TripMode.BikeAndRide: BikeAndRide += weight; break;
                case TripMode.RideHail: RideHail += weight; break;
                case TripMode.CarShare: CarShare += weight; break;
                default: PublicTransport += weight; break;
            }
        }

        /// <summary>Share of a mode, basis points.</summary>
        public int ShareBp(TripMode mode)
        {
            long total = Total;
            if (total == 0) return 0;
            long n = mode switch { TripMode.Walk => Walk, TripMode.Bike => Bike, TripMode.Car => Car, TripMode.Taxi => Taxi, TripMode.SharedBike => SharedBike, TripMode.ParkAndRide => ParkAndRide, TripMode.BikeAndRide => BikeAndRide, TripMode.RideHail => RideHail, TripMode.CarShare => CarShare, _ => PublicTransport };
            return (int)(n * 10_000 / total);
        }
    }

    /// <summary>One stop's or station's day (#1519, #1533), in riders as simulated (<see cref="TransitStatsBook.TripsPerRider"/> real trips each).</summary>
    public sealed class StopDayStats
    {
        /// <summary>People who got on and people who got off, together: how railways count a station's riders (a change counts at both).</summary>
        public long Riders;

        /// <summary>People who found the platform and the concourse full and left.</summary>
        public long TurnedAway;
    }

    /// <summary>
    /// The statistics of every line and of trip-making as a whole, for today
    /// and yesterday. The day turns over on the calendar clock.
    /// </summary>
    public sealed class TransitStatsBook
    {
        readonly SortedDictionary<int, LineDayStats> m_Today = new SortedDictionary<int, LineDayStats>();
        SortedDictionary<int, LineDayStats> m_Yesterday = new SortedDictionary<int, LineDayStats>();

        public int Day { get; private set; } = int.MinValue;

        // Stops and stations by stop key (#1519, #1533): today's and yesterday's counts, and each one's riders a day, smoothed.
        readonly SortedDictionary<long, StopDayStats> m_StopsToday = new SortedDictionary<long, StopDayStats>();
        SortedDictionary<long, StopDayStats> m_StopsYesterday = new SortedDictionary<long, StopDayStats>();
        readonly SortedDictionary<long, long> m_StopAverage = new SortedDictionary<long, long>();

        /// <summary>Days a stop's riders a day are smoothed over: a week, so a quiet Sunday does not send the staff home.</summary>
        public const int StopAverageDays = 7;

        public IReadOnlyDictionary<long, StopDayStats> StopsToday => m_StopsToday;
        public IReadOnlyDictionary<long, StopDayStats> StopsYesterday => m_StopsYesterday;

        /// <summary>
        /// Riders a day at a stop or station, real people getting on and off, smoothed over about a week
        /// (<see cref="StopAverageDays"/>); 0 until its first whole day is over: the day it was first used began part-way.
        /// </summary>
        public long StopRidersPerDay(long stop) => m_StopAverage.TryGetValue(stop, out long riders) ? riders * TripsPerRider : 0;

        /// <summary>People getting on and off at a stop (#1519).</summary>
        public void RecordStop(long stop, int people)
        {
            if (people > 0) StopToday(stop).Riders += people;
        }

        /// <summary>People turned away by a full platform (#1533), on the line they came for, its stop and the day's trips.</summary>
        public void RecordTurnedAway(int line, long stop, int people)
        {
            if (people <= 0) return;
            Line(line).TurnedAway += people;
            StopToday(stop).TurnedAway += people;
            Modes.TurnedAway += (long)people * TripsPerRider;
        }

        StopDayStats StopToday(long stop)
        {
            if (!m_StopsToday.TryGetValue(stop, out StopDayStats s)) m_StopsToday[stop] = s = new StopDayStats();
            return s;
        }

        /// <summary>
        /// The day just over goes into each stop's riders a day; a stop nobody uses any more fades out. A stop starts with its
        /// second day in use: the first (it opened, the game began or an older save was loaded part-way) is not a whole one.
        /// Called before today's counts become yesterday's.
        /// </summary>
        void RollStops()
        {
            var keys = new SortedSet<long>(m_StopAverage.Keys);
            keys.UnionWith(m_StopsToday.Keys);
            foreach (long key in keys)
            {
                long day = m_StopsToday.TryGetValue(key, out StopDayStats s) ? s.Riders : 0;
                if (m_StopAverage.TryGetValue(key, out long average))
                {
                    long step = (day - average) / StopAverageDays;
                    average += step != 0 ? step : Math.Sign(day - average);
                }
                else if (m_StopsYesterday.TryGetValue(key, out StopDayStats before) && before.Riders > 0)
                {
                    average = day;
                }
                else
                {
                    continue;
                }

                if (average > 0) m_StopAverage[key] = average;
                else m_StopAverage.Remove(key);
            }

            m_StopsYesterday = new SortedDictionary<long, StopDayStats>(m_StopsToday);
            m_StopsToday.Clear();
        }

        /// <summary>Real trips each simulated rider stands for (see <see cref="TransitSampling"/>).</summary>
        public int TripsPerRider = 1;
        public ModeSplit Modes { get; private set; } = new ModeSplit();
        public ModeSplit ModesYesterday { get; private set; } = new ModeSplit();

        public IReadOnlyDictionary<int, LineDayStats> Today => m_Today;
        public IReadOnlyDictionary<int, LineDayStats> Yesterday => m_Yesterday;

        public LineDayStats Line(int line)
        {
            if (!m_Today.TryGetValue(line, out LineDayStats s))
            {
                m_Today[line] = s = new LineDayStats();
            }

            return s;
        }

        /// <summary>
        /// Starts a new day when the calendar has moved on. The first roll only
        /// sets the day: anything recorded before it (a fare charged before the
        /// first tick) belongs to that day and is kept.
        /// </summary>
        public void Roll(int day)
        {
            if (day == Day)
            {
                return;
            }

            if (Day == int.MinValue)
            {
                Day = day;
                return;
            }

            m_Yesterday = new SortedDictionary<int, LineDayStats>(m_Today);
            ModesYesterday = Modes;
            m_Today.Clear();
            Modes = new ModeSplit();
            RollStops();
            Day = day;
        }

        /// <summary>
        /// Records a vehicle's call at a stop and its run to the next one. A late call (those who came while the vehicle
        /// stood at a terminus, boarding as it leaves) adds its people to the call already counted, not a call of its own (#1345),
        /// and their own kilometres of the leg to those of the people already aboard (#1707).
        /// </summary>
        public void RecordCall(int line, int hour, in StopCall call, float waitSeconds, int comfortCapacity, int capacity, float metresToNext, bool late = false)
        {
            LineDayStats s = Line(line);
            hour = Math.Max(0, Math.Min(LineDayStats.Hours - 1, hour));
            if (!late) s.Calls[hour]++;
            s.Boardings[hour] += call.Boarded;
            s.Alightings[hour] += call.Alighted;
            s.Denied[hour] += call.Denied;
            s.WaitSeconds[hour] += waitSeconds;
            s.MaxLoad[hour] = Math.Max(s.MaxLoad[hour], call.Load);
            if (LeavesCrowded(call, comfortCapacity, late))
            {
                s.CrowdedCalls[hour]++;
            }

            double km = metresToNext / 1000.0;
            if (!late) s.PlaceKm[hour] += capacity * km;
            s.PassengerKm[hour] += (late ? call.Boarded : call.Load) * km;
        }

        /// <summary>Whether a call counts as one that left above comfort load: a late one only when it is its boarders who bring the vehicle above it, as the call was counted before them.</summary>
        static bool LeavesCrowded(in StopCall call, int comfortCapacity, bool late) =>
            call.Load > comfortCapacity && (!late || call.Load - call.Boarded <= comfortCapacity);

        /// <summary>
        /// Records a call on the leg it starts (#674): the load leaving stop <paramref name="leg"/> of a
        /// round of <paramref name="legs"/> stops laid out as <paramref name="layout"/>. A late call
        /// (those who came while the vehicle stood at a terminus, boarding as it leaves) adds its
        /// boarders and those left behind to the call already counted, not a call of its own.
        /// Nothing in the simulation reads these figures.
        /// </summary>
        public void RecordLeg(int line, int layout, int legs, int leg, in StopCall call, int comfortCapacity, bool late = false)
        {
            if (leg < 0 || leg >= legs)
            {
                return;
            }

            LineDayStats s = Line(line);
            if (!s.FitLegs(layout, legs))
            {
                return;
            }

            s.LegLeftBehind[leg] += call.Denied;
            if (late)
            {
                s.LegRiders[leg] += call.Boarded;
            }
            else
            {
                s.LegRiders[leg] += call.Load;
                s.LegCalls[leg]++;
            }

            if (LeavesCrowded(call, comfortCapacity, late)) s.LegCrowded[leg]++;

            if (call.Load > s.LegPeakLoad[leg])
            {
                s.LegPeakLoad[leg] = call.Load;
                s.LegPeakComfort[leg] = comfortCapacity;
            }
        }

        // ---------------------------------------------------------------- saved games (#567)

        /// <summary>The layout of <see cref="Write"/>: 2 adds each line's figures per leg (#674); 3 the riders
        /// turned away by a full platform and the stops' figures (#1533, #1519); older ones are still read.</summary>
        public const byte SaveFormat = 3;

        /// <summary>Most lines a saved book may hold (a hostile save is refused, not believed).</summary>
        public const int MaxSavedLines = 100_000;

        /// <summary>Most stops a saved book may hold.</summary>
        public const int MaxSavedStops = 1_000_000;

        /// <summary>Back to a book that has seen no day (a new game, a save without one).</summary>
        public void Clear()
        {
            m_Today.Clear();
            m_Yesterday = new SortedDictionary<int, LineDayStats>();
            Modes = new ModeSplit();
            ModesYesterday = new ModeSplit();
            m_StopsToday.Clear();
            m_StopsYesterday = new SortedDictionary<long, StopDayStats>();
            m_StopAverage.Clear();
            Day = int.MinValue;
            TripsPerRider = 1;
        }

        /// <summary>
        /// Today's and yesterday's statistics (issue #567, saved with the transit runs): the
        /// format, the day, trips per rider, the two mode splits (a count, then that many
        /// figures, so splits that gain modes stay readable), then today's and yesterday's lines
        /// by number (number, then each hourly table and the day's totals), then the stops' days
        /// and riders a day by stop key.
        /// </summary>
        public void Write(System.IO.BinaryWriter w)
        {
            w.Write(SaveFormat);
            w.Write(Day);
            w.Write(TripsPerRider);
            WriteModes(w, Modes);
            WriteModes(w, ModesYesterday);
            WriteLines(w, m_Today);
            WriteLines(w, m_Yesterday);
            WriteStops(w, m_StopsToday);
            WriteStops(w, m_StopsYesterday);
            w.Write(m_StopAverage.Count);
            foreach (KeyValuePair<long, long> kv in m_StopAverage)
            {
                w.Write(kv.Key);
                w.Write(kv.Value);
            }
        }

        static void WriteStops(System.IO.BinaryWriter w, SortedDictionary<long, StopDayStats> stops)
        {
            w.Write(stops.Count);
            foreach (KeyValuePair<long, StopDayStats> kv in stops)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Riders);
                w.Write(kv.Value.TurnedAway);
            }
        }

        static int StopCount(System.IO.BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > MaxSavedStops) throw new System.IO.InvalidDataException("Transit statistics with too many stops.");
            return count;
        }

        static void ReadStops(System.IO.BinaryReader r, SortedDictionary<long, StopDayStats> into)
        {
            int count = StopCount(r);
            for (int i = 0; i < count; i++)
            {
                long key = r.ReadInt64();
                into[key] = new StopDayStats { Riders = Math.Max(0, r.ReadInt64()), TurnedAway = Math.Max(0, r.ReadInt64()) };
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what the book held.</summary>
        public void Read(System.IO.BinaryReader r)
        {
            byte format = r.ReadByte();
            if (format < 1 || format > SaveFormat)
            {
                throw new System.IO.InvalidDataException($"Transit statistics of format {format}, newer than this game.");
            }

            Clear();
            Day = r.ReadInt32();
            TripsPerRider = Math.Max(1, r.ReadInt32());
            Modes = ReadModes(r);
            ModesYesterday = ReadModes(r);
            ReadLines(r, m_Today, format);
            ReadLines(r, m_Yesterday, format);
            if (format < 3) return; // an older save counted nothing by stop: the figures fill from now on
            ReadStops(r, m_StopsToday);
            ReadStops(r, m_StopsYesterday);
            int averages = StopCount(r);
            for (int i = 0; i < averages; i++)
            {
                long key = r.ReadInt64();
                m_StopAverage[key] = Math.Max(0, r.ReadInt64());
            }
        }

        // The mode split's figures in their saved order; new ones go at the end.
        static long[] FiguresOf(ModeSplit m) => new[]
        {
            m.Walk, m.Bike, m.Car, m.PublicTransport, m.Taxi, m.TaxiGaveUp, m.SharedBike, m.ParkAndRide, m.BikeAndRide,
            m.NoTransitJourney, m.GaveUp, m.RideHail, m.CarShare, m.TurnedAway,
        };

        static void WriteModes(System.IO.BinaryWriter w, ModeSplit m)
        {
            long[] f = FiguresOf(m);
            w.Write(f.Length);
            foreach (long x in f) w.Write(x);
        }

        static ModeSplit ReadModes(System.IO.BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > 1_000) throw new System.IO.InvalidDataException("Transit statistics with a broken mode split.");
            var f = new long[Math.Max(n, 14)];
            for (int i = 0; i < n; i++) f[i] = r.ReadInt64();
            return new ModeSplit
            {
                Walk = f[0], Bike = f[1], Car = f[2], PublicTransport = f[3], Taxi = f[4], TaxiGaveUp = f[5], SharedBike = f[6],
                ParkAndRide = f[7], BikeAndRide = f[8], NoTransitJourney = f[9], GaveUp = f[10], RideHail = f[11], CarShare = f[12],
                TurnedAway = f[13],
            };
        }

        static void WriteLines(System.IO.BinaryWriter w, SortedDictionary<int, LineDayStats> lines)
        {
            w.Write(lines.Count);
            foreach (KeyValuePair<int, LineDayStats> kv in lines)
            {
                w.Write(kv.Key);
                LineDayStats s = kv.Value;
                foreach (int[] a in new[] { s.Departures, s.Boardings, s.Alightings, s.Denied, s.MaxLoad, s.CrowdedCalls, s.Calls })
                {
                    foreach (int x in a) w.Write(x);
                }

                foreach (double[] a in new[] { s.PlaceKm, s.PassengerKm, s.WaitSeconds })
                {
                    foreach (double x in a) w.Write(x);
                }

                w.Write(s.VehicleKm);
                w.Write(s.VehicleHours);
                w.Write(s.FaresCents);

                // Format 2 (#674): the stops the legs were counted over, how many, then each leg's figures.
                w.Write(s.LegLayout);
                w.Write(s.LegCount);
                for (int leg = 0; leg < s.LegCount; leg++)
                {
                    w.Write(s.LegRiders[leg]);
                    w.Write(s.LegCalls[leg]);
                    w.Write(s.LegCrowded[leg]);
                    w.Write(s.LegLeftBehind[leg]);
                    w.Write(s.LegPeakLoad[leg]);
                    w.Write(s.LegPeakComfort[leg]);
                }

                w.Write(s.TurnedAway); // format 3 (#1533)
            }
        }

        static void ReadLines(System.IO.BinaryReader r, SortedDictionary<int, LineDayStats> into, byte format)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > MaxSavedLines) throw new System.IO.InvalidDataException("Transit statistics with too many lines.");
            for (int i = 0; i < count; i++)
            {
                int line = r.ReadInt32();
                var s = new LineDayStats();
                foreach (int[] a in new[] { s.Departures, s.Boardings, s.Alightings, s.Denied, s.MaxLoad, s.CrowdedCalls, s.Calls })
                {
                    for (int h = 0; h < a.Length; h++) a[h] = r.ReadInt32();
                }

                foreach (double[] a in new[] { s.PlaceKm, s.PassengerKm, s.WaitSeconds })
                {
                    for (int h = 0; h < a.Length; h++) a[h] = r.ReadDouble();
                }

                s.VehicleKm = r.ReadDouble();
                s.VehicleHours = r.ReadDouble();
                s.FaresCents = r.ReadInt64();
                if (format >= 2)
                {
                    // An older save has no legs: they start empty and fill after a day.
                    int layout = r.ReadInt32();
                    int legs = r.ReadInt32();
                    if (legs < 0 || legs > LineDayStats.MaxLegs) throw new System.IO.InvalidDataException("Transit statistics with too many legs.");
                    if (legs > 0)
                    {
                        s.FitLegs(layout, legs);
                        for (int leg = 0; leg < legs; leg++)
                        {
                            s.LegRiders[leg] = r.ReadInt32();
                            s.LegCalls[leg] = r.ReadInt32();
                            s.LegCrowded[leg] = r.ReadInt32();
                            s.LegLeftBehind[leg] = r.ReadInt32();
                            s.LegPeakLoad[leg] = r.ReadInt32();
                            s.LegPeakComfort[leg] = r.ReadInt32();
                        }
                    }
                }

                if (format >= 3) s.TurnedAway = Math.Max(0, r.ReadInt64());
                into[line] = s;
            }
        }
    }
}
