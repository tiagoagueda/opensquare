using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// How an airport's traffic is spread over the day (issue #1436): the
    /// share of its busy hour's movements each hour of the day flies. Two
    /// peaks, morning and early evening, and a quiet night; the shares add up
    /// to <see cref="FlightPlans.FlyingHoursPerDay"/> busy hours, the number the
    /// movements a day were always divided by. The shape is an estimate [E]
    /// of a passenger airport's day.
    /// </summary>
    public static class DailyTraffic
    {
        static readonly double[] s_Shares =
        {
            0.15, 0.10, 0.08, 0.08, 0.15, 0.45, 0.80, 1.00, 1.00, 0.95, 0.90, 0.90,
            0.88, 0.86, 0.86, 0.88, 0.92, 0.97, 0.95, 0.90, 0.80, 0.66, 0.48, 0.28,
        };

        /// <summary>
        /// The 24 shares (0 to 1) with <paramref name="strengthBp"/> of the
        /// profile applied, basis points: 10 000 the whole curve, 0 the same
        /// traffic every hour (the ruleset's <see cref="NoiseRules.DailyProfileBp"/>).
        /// </summary>
        public static double[] Profile(int strengthBp = 10_000)
        {
            double strength = Math.Max(0, Math.Min(10_000, strengthBp)) / 10_000.0;
            var shares = new double[24];
            for (int h = 0; h < 24; h++) shares[h] = 1 - strength * (1 - s_Shares[h]);
            return shares;
        }
    }

    /// <summary>
    /// A runway's movements by aircraft type, hour of the day, take-off or
    /// landing (issue #1436), and how long each hour of the day was watched,
    /// in seconds of the movement clock: the calendar runs faster than the
    /// planes, so an hour's rate is its movements over the time watched, not
    /// over the calendar's hour. Saved with the flights.
    /// </summary>
    public sealed class MovementLog
    {
        /// <summary>Cells of a type: 24 hours of take-offs, then 24 of landings.</summary>
        public const int Cells = 48;

        /// <summary>Seconds of the movement clock watched in each hour of the day.</summary>
        public readonly double[] Seconds = new double[24];

        /// <summary>By type key: the movements in each cell.</summary>
        public readonly SortedDictionary<uint, double[]> Counts = new SortedDictionary<uint, double[]>();

        static int CellOf(int hour, bool takeOff) => (takeOff ? 0 : 24) + hour;

        public void Add(uint type, int hour, bool takeOff)
        {
            if (!Counts.TryGetValue(type, out double[] cells)) Counts[type] = cells = new double[Cells];
            cells[CellOf(hour, takeOff)]++;
        }

        public double Count(uint type, int hour, bool takeOff) => Counts.TryGetValue(type, out double[] cells) ? cells[CellOf(hour, takeOff)] : 0;

        /// <summary>Every movement logged.</summary>
        public double Total
        {
            get
            {
                double sum = 0;
                foreach (double[] cells in Counts.Values)
                {
                    foreach (double c in cells) sum += c;
                }

                return sum;
            }
        }

        public void Clear()
        {
            Array.Clear(Seconds, 0, 24);
            Counts.Clear();
        }

        /// <summary>Takes in a period's log, what was here before counting half (so the last few periods are heard, the latest most), and empties it.</summary>
        public void Fold(MovementLog period)
        {
            for (int h = 0; h < 24; h++) Seconds[h] = Seconds[h] * 0.5 + period.Seconds[h];
            var faded = new List<uint>();
            foreach (KeyValuePair<uint, double[]> kv in Counts)
            {
                bool any = false;
                for (int k = 0; k < Cells; k++)
                {
                    kv.Value[k] = kv.Value[k] < 0.02 ? 0 : kv.Value[k] * 0.5;
                    any |= kv.Value[k] > 0;
                }

                if (!any) faded.Add(kv.Key);
            }

            foreach (uint key in faded) Counts.Remove(key);
            foreach (KeyValuePair<uint, double[]> kv in period.Counts)
            {
                if (!Counts.TryGetValue(kv.Key, out double[] cells)) Counts[kv.Key] = cells = new double[Cells];
                for (int k = 0; k < Cells; k++) cells[k] += kv.Value[k];
            }

            period.Clear();
        }

        /// <summary>Writes the seconds, then each type's key and its cells that are not empty.</summary>
        public void Write(BinaryWriter w)
        {
            for (int h = 0; h < 24; h++) w.Write(Seconds[h]);
            w.Write(Counts.Count);
            foreach (KeyValuePair<uint, double[]> kv in Counts)
            {
                w.Write(kv.Key);
                int filled = 0;
                foreach (double c in kv.Value) filled += c > 0 ? 1 : 0;
                w.Write((byte)filled);
                for (int k = 0; k < Cells; k++)
                {
                    if (!(kv.Value[k] > 0)) continue;
                    w.Write((byte)k);
                    w.Write(kv.Value[k]);
                }
            }
        }

        public void Read(BinaryReader r)
        {
            Clear();
            for (int h = 0; h < 24; h++) Seconds[h] = r.ReadDouble();
            int types = r.ReadInt32();
            for (int i = 0; i < types; i++)
            {
                var cells = new double[Cells];
                Counts[r.ReadUInt32()] = cells;
                int filled = r.ReadByte();
                for (int n = 0; n < filled; n++)
                {
                    int k = r.ReadByte();
                    double count = r.ReadDouble();
                    if (k >= Cells) throw new InvalidDataException("The save is damaged (a movement outside the day's hours).");
                    cells[k] = count;
                }
            }
        }
    }

    /// <summary>One type's take-offs and landings an hour, in each hour of the day (24 numbers each).</summary>
    public sealed class TypeMovements
    {
        public AircraftType Type;
        public readonly double[] TakeOffs = new double[24], Landings = new double[24];
    }

    /// <summary>
    /// What the noise contours hear of an airport (issue #1436): its movements
    /// logged by hour and type on each runway, and until enough is logged the
    /// estimate (the busy hour's movements over the daily profile, every type
    /// the airport takes as often as another, spread over the runways).
    /// </summary>
    public static class AirportMovements
    {
        /// <summary>The estimate counts as this much watching of each hour of the day, seconds of the movement clock: a full log (two periods, <see cref="AirTraffic.LogPeriodS"/>) outweighs it two to one.</summary>
        public const double EstimateSeconds = AirTraffic.LogPeriodS / 24;

        static bool Flies(Airfield f, int runway, AircraftType t) =>
            t.Suits(f.Runways[runway]) && f.Takes(t) && (f.AdmitsOn == null || f.AdmitsOn(t, runway));

        /// <summary>
        /// The sources of an airport's contours, one for each runway with movements.
        /// <paramref name="state"/>: its logs (null: the estimate alone);
        /// <paramref name="fromAShare"/>: the share of the time a runway is used
        /// from end A (null: half). The hours a curfew bans have none and a cap
        /// or a quota holds at once, whatever was logged before it.
        /// </summary>
        public static List<AirportNoiseSource> Sources(Airfield f, IReadOnlyList<AircraftType> types, AirportCurfew curfew, double[] profile,
            AirTraffic.AirfieldState state = null, Func<Runway, double> fromAShare = null)
        {
            var sources = new List<AirportNoiseSource>();
            int runways = f.Runways.Count;
            if (runways == 0) return sources;
            double[] hours = AirportNoise.HourlyMovements(f, curfew, profile);

            // The estimate's types: those the airport takes on any of its runways.
            var all = new List<AircraftType>();
            var byKey = new Dictionary<uint, AircraftType>();
            if (types != null)
            {
                foreach (AircraftType t in types)
                {
                    byKey[t.Key] = t;
                    for (int r = 0; r < runways; r++)
                    {
                        if (!Flies(f, r, t)) continue;
                        all.Add(t);
                        break;
                    }
                }
            }

            // Freighters on stands of their own (issue #1421) share those stands' movements, as much of them as carried goods; the others the rest.
            double freight = f.FreighterMovementsPerHour > 0 ? f.FreighterMovementsPerHour / f.MovementsPerHourOrDefault : 0, flown = freight > 0 ? state?.FreightFlown ?? AirportCargo.ShareFlown(f) : 0;
            bool apart = freight > 0 || f.HasFreighterStands;   // none of the passengers' movements are freighters'
            int freighters = apart ? all.FindAll(t => t.Design.Freighter).Count : 0;

            // Types logged that are not offered or taken any more were heard all the same.
            int flying = all.Count;
            for (int r = 0; r < runways; r++)
            {
                MovementLog log = LogOf(f, state, r);
                if (log == null) continue;
                var keys = new List<uint>(log.Counts.Keys);
                keys.AddRange(LogOf(f, state, r, true).Counts.Keys);   // a night wave's (issue #1421)
                foreach (uint key in keys)
                {
                    if (all.Exists(t => t.Key == key)) continue;
                    if (!byKey.TryGetValue(key, out AircraftType known))
                    {
                        known = AircraftType.Typical;
                        known.Key = key;
                    }

                    all.Add(known);
                }
            }

            for (int r = 0; r < runways; r++)
            {
                sources.Add(new AirportNoiseSource { Field = f, Runway = r, Types = types, Movements = new List<TypeMovements>(), FromAShare = ShareFromA(f, r, fromAShare) });
            }

            for (int i = 0; i < all.Count; i++)
            {
                AircraftType t = all[i];
                double each = i < flying ? 0.5 / flying : 0;   // half the movements are take-offs, half landings
                if (apart && i < flying) each = t.Design.Freighter ? 0.5 * freight * flown / freighters : 0.5 * (1 - freight) / (flying - freighters);
                double takeOffs = each / Sharing(f, t, true), landings = each / Sharing(f, t, false);
                for (int r = 0; r < runways; r++)
                {
                    var m = new TypeMovements { Type = t };
                    MovementLog log = LogOf(f, state, r);
                    double up = each > 0 && Uses(f, r, t, true) ? takeOffs : 0, down = each > 0 && Uses(f, r, t, false) ? landings : 0;
                    for (int h = 0; h < 24; h++)
                    {
                        m.TakeOffs[h] = Blend(log, t.Key, h, true, hours[h] * up);
                        m.Landings[h] = Blend(log, t.Key, h, false, hours[h] * down);
                    }

                    sources[r].Movements.Add(m);
                }
            }

            KeepTo(curfew, f.MovementsPerHourOrDefault, profile, sources);
            AddWave(f, all, flying, curfew, state, sources);
            sources.RemoveAll(s => !s.Movements.Exists(m => Array.Exists(m.TakeOffs, v => v > 0) || Array.Exists(m.Landings, v => v > 0)));
            return sources;
        }

        /// <summary>
        /// Adds an integrator's night wave (issue #1421): what was logged of it, with the estimate (its freighters in the
        /// wave's hours) for the rest. A curfew takes only the hours it bans for it; the cap leaves it what the others do not fly.
        /// </summary>
        static void AddWave(Airfield f, List<AircraftType> all, int flying, AirportCurfew curfew, AirTraffic.AirfieldState state, List<AirportNoiseSource> sources)
        {
            var types = new List<(AircraftType type, bool flies)>();
            int freighters = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].Design.Freighter && !Logs(f, state, all[i].Key)) continue;
                bool flies = i < flying && all[i].Design.Freighter;
                types.Add((all[i], flies));
                freighters += flies ? 1 : 0;
            }

            var wave = new List<TypeMovements>();
            foreach ((AircraftType t, bool flies) in types)
            {
                double each = flies ? f.NightWavePerHour * 0.5 / freighters : 0;
                double takeOffs = each / Sharing(f, t, true), landings = each / Sharing(f, t, false);
                for (int r = 0; r < f.Runways.Count; r++)
                {
                    var m = new TypeMovements { Type = t };
                    MovementLog log = LogOf(f, state, r, true);
                    bool any = false;
                    for (int h = 0; h < 24; h++)
                    {
                        if (curfew != null && !curfew.Allows(h, MovementClass.NightWave)) continue;
                        bool now = AirportIntegrator.InWave(h);
                        m.TakeOffs[h] = Blend(log, t.Key, h, true, now && each > 0 && Uses(f, r, t, true) ? takeOffs : 0);
                        m.Landings[h] = Blend(log, t.Key, h, false, now && each > 0 && Uses(f, r, t, false) ? landings : 0);
                        any |= m.TakeOffs[h] > 0 || m.Landings[h] > 0;
                    }

                    if (!any) continue;
                    wave.Add(m);
                    sources[r].Movements.Add(m);
                }
            }

            if (wave.Count == 0 || curfew == null || curfew.CapPerHour <= 0) return;
            for (int h = 0; h < 24; h++)
            {
                double sum = 0, waves = 0;
                foreach (AirportNoiseSource s in sources)
                {
                    foreach (TypeMovements m in s.Movements) sum += m.TakeOffs[h] + m.Landings[h];
                }

                foreach (TypeMovements m in wave) waves += m.TakeOffs[h] + m.Landings[h];
                if (sum <= curfew.CapPerHour || waves <= 0) continue;
                double keep = Math.Max(0, waves - (sum - curfew.CapPerHour)) / waves;
                foreach (TypeMovements m in wave)
                {
                    m.TakeOffs[h] *= keep;
                    m.Landings[h] *= keep;
                }
            }
        }

        /// <summary>Whether a type was logged in a night wave.</summary>
        static bool Logs(Airfield f, AirTraffic.AirfieldState state, uint key)
        {
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if (LogOf(f, state, r, true)?.Counts.ContainsKey(key) ?? false) return true;
            }

            return false;
        }

        static MovementLog LogOf(Airfield f, AirTraffic.AirfieldState state, int runway, bool wave = false)
        {
            if (state == null) return null;
            foreach (AirTraffic.RunwayState rs in state.Runways)
            {
                if (rs.Id == f.RunwayId(runway)) return wave ? rs.WaveLogged : rs.Logged;
            }

            return null;
        }

        /// <summary>Movements an hour: what was logged over the time watched, with the estimate for the rest.</summary>
        static double Blend(MovementLog log, uint type, int hour, bool takeOff, double estimate)
        {
            // Nothing watched yet: the estimate to the last bit, as before the airport had a log (a loaded game always has one).
            if (log == null || !(log.Seconds[hour] > 0)) return estimate;
            return (log.Count(type, hour, takeOff) * 3600 + estimate * EstimateSeconds) / (log.Seconds[hour] + EstimateSeconds);
        }

        /// <summary>Whether the estimate has a type take off from (or land on) a runway: those meant for it, or any it may use when none is (as the flights pick theirs).</summary>
        static bool Uses(Airfield f, int runway, AircraftType t, bool takeOff)
        {
            if (!Flies(f, runway, t)) return false;
            if (takeOff ? f.Runways[runway].TakesDepartures : f.Runways[runway].TakesArrivals) return true;
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if ((takeOff ? f.Runways[r].TakesDepartures : f.Runways[r].TakesArrivals) && Flies(f, r, t)) return false;
            }

            return true;
        }

        static int Sharing(Airfield f, AircraftType t, bool takeOff)
        {
            int n = 0;
            for (int r = 0; r < f.Runways.Count; r++) n += Uses(f, r, t, takeOff) ? 1 : 0;
            return Math.Max(1, n);
        }

        /// <summary>Brings each hour under what the curfew lets fly.</summary>
        static void KeepTo(AirportCurfew curfew, double usual, double[] profile, List<AirportNoiseSource> sources)
        {
            if (curfew == null || !curfew.IsAny) return;
            for (int h = 0; h < 24; h++)
            {
                double most = curfew.CapPerHour > 0 ? curfew.CapPerHour : double.PositiveInfinity;
                if (curfew.ShareAt(h) < 1) most = Math.Min(most, curfew.AllowedPerHour(h, usual * (profile != null ? profile[h] : 1)));
                double sum = 0;
                foreach (AirportNoiseSource s in sources)
                {
                    foreach (TypeMovements m in s.Movements) sum += m.TakeOffs[h] + m.Landings[h];
                }

                if (sum <= most) continue;
                double keep = most / sum;
                foreach (AirportNoiseSource s in sources)
                {
                    foreach (TypeMovements m in s.Movements)
                    {
                        m.TakeOffs[h] *= keep;
                        m.Landings[h] *= keep;
                    }
                }
            }
        }

        /// <summary>A runway's share from end A; one parallel to the longest is used the way that one is (<see cref="AirTraffic"/>), so it takes its share.</summary>
        public static double ShareFromA(Airfield f, int runway, Func<Runway, double> fromAShare)
        {
            if (fromAShare == null) return 0.5;
            int longest = f.LongestRunway;
            if (runway == longest || !RunwayLayout.AreParallel(f.Runways[runway], f.Runways[longest])) return fromAShare(f.Runways[runway]);
            f.Runways[runway].Direction(true, out double ux, out double uz);
            f.Runways[longest].Direction(true, out double mx, out double mz);
            double share = fromAShare(f.Runways[longest]);
            return ux * mx + uz * mz >= 0 ? share : 1 - share;
        }
    }

    /// <summary>The flights' movement log (issue #1436): each take-off and landing by runway, hour of the day and type.</summary>
    public sealed partial class AirTraffic
    {
        /// <summary>The logs are handed to the noise contours every so many seconds of the movement clock (six hours), so the contours are built again rarely.</summary>
        public const double LogPeriodS = 21_600;

        /// <summary>The calendar's hour of the day (0 to 23) for the log; -1 (not known): nothing is logged. Not saved: whoever steps the traffic sets it.</summary>
        public int HourOfDay = -1;

        /// <summary>
        /// The share (0 to 1) of an airport's busy-hour arrivals that come now (issue
        /// #1436: the daily profile, less the curfew's quota and the cap), by its id;
        /// null for all of them. Not saved: worked out from the calendar and the policies.
        /// </summary>
        public Func<long, double> ArrivalShare;

        /// <summary>Seconds of the movement clock logged since the logs were last handed over.</summary>
        public double LogSeconds { get; private set; }

        /// <summary>Changes when the logs the contours read (<see cref="RunwayState.Logged"/>) do; not saved.</summary>
        public int LogsPublished { get; private set; }

        void WatchMovements(double seconds)
        {
            if (HourOfDay < 0 || HourOfDay > 23) return;
            foreach (AirfieldState s in m_States.Values)
            {
                foreach (RunwayState rs in s.Runways)
                {
                    rs.Log.Seconds[HourOfDay] += seconds;
                    rs.WaveLog.Seconds[HourOfDay] += seconds;
                }
            }

            LogSeconds += seconds;
        }

        void PublishMovements()
        {
            if (LogSeconds < LogPeriodS) return;
            LogSeconds = 0;
            LogsPublished++;
            foreach (AirfieldState s in m_States.Values)
            {
                // As it is now, for the contours may be built at any time, on another machine or after a load (issue #1421).
                s.FreightFlown = m_Airfields.TryGetValue(s.Id, out Airfield f) ? AirportCargo.ShareFlown(f) : 0;
                foreach (RunwayState rs in s.Runways)
                {
                    rs.Logged.Fold(rs.Log);
                    rs.WaveLogged.Fold(rs.WaveLog);
                }
            }
        }

        /// <summary>Whether the arrival due now comes, or falls to a quieter hour's share (one draw).</summary>
        bool ArrivalComes(AirfieldState s)
        {
            double share = ArrivalShare?.Invoke(s.Id) ?? 1;
            return share >= 1 || Draw(s) < share;
        }

        void WriteMovements(BinaryWriter w)
        {
            w.Write(LogSeconds);
            foreach (AirfieldState s in m_States.Values)
            {
                foreach (RunwayState rs in s.Runways)
                {
                    rs.Log.Write(w);
                    rs.Logged.Write(w);
                }
            }
        }

        void ReadMovements(BinaryReader r)
        {
            LogSeconds = r.ReadDouble();
            foreach (AirfieldState s in m_States.Values)
            {
                foreach (RunwayState rs in s.Runways)
                {
                    rs.Log.Read(r);
                    rs.Logged.Read(r);
                }
            }
        }
    }
}
