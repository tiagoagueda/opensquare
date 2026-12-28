using System;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The numbers behind what happens in tunnels over the years (#1679), a ruleset's <c>tunnels.running</c>
    /// table by the keys in <see cref="Keys"/>. Estimates unless a source is named.
    /// </summary>
    public sealed class TunnelRunningRules
    {
        public static readonly string[] Keys =
        {
            "train_fires", "train_major_share", "train_fire_hours", "train_fire_damage", "rail_maintenance_from", "rail_maintenance_days_per_km",
            "breakdowns_per_year", "breakdown_hours", "renewal_days_per_km", "renewal_days_least", "renewal_days_most", "tube_leaks", "tube_valve_spacing",
            "tube_repair_hours", "tube_pump_hours_per_km", "tube_repair_cost", "tube_pump_kw_per_km", "hot_train_km", "cooling_kw_per_km", "drag_from",
            "entrance_alter_share", "entrance_days", "hood_days_per_metre",
            "rescue_platform_from", "rescue_platform_length", "rescue_platform_reach", "rescue_fire_share", "rescue_damage_share",
        };

        // Fires a hundred million train-kilometres in tunnels, and the share that damage the lining: after the Channel Tunnel,
        // four lorry-shuttle fires (1996, 2006, 2008, 2015) in some 170 million train-kilometres; two of them, the worst, closed a bore for months.
        // Passenger trains burn less often, so the share is set lower than its half.
        readonly double[] m_Values =
        {
            2.5, 0.3, 12.0,
            500.0,      // metres of lining a major train fire damages: about what the 1996 and 2008 fires did
            1_000.0,    // shorter railway tunnels are kept up in the nights, without a closure
            0.2,        // railway maintenance is mostly done at night: closed days a kilometre a year (estimate)
            0.2, 6.0,   // breakdowns a year for each year the equipment is overdue, and the hours each closes the tunnel (estimates)
            10.0, 7.0, 240.0,   // days of works to renew the equipment (estimates)
            0.5, 5_000.0,       // leaks a year in 100 km of tube, metres between safety valves (estimates: no such line runs)
            48.0, 6.0, 50_000.0, 10.0,   // hours of repairs, hours to pump out a kilometre, euros a repair, kW of pumps a kilometre (estimates)
            // Trains a day through a bore, times its kilometres, from which it needs cooling: the Channel Tunnel (some 150 a bore over 50 km)
            // has it; the Gotthard base tunnel (some 75 a bore over 57 km) is only ventilated. Between them.
            5_000.0,
            60.0,       // power of the cooling plants a kilometre of tunnel, kW (estimate)
            2_000.0,    // drag is counted in tunnels at least this long, metres (estimate)
            0.15,       // changing an entrance: clearing the old one and working beside traffic, as a share of the new one's price (estimate)
            20.0, 1.0,  // days of works on an entrance, and more for each metre of hood (estimates)
            // Rescue platforms are offered in tunnels longer than a burning train can run: 20 km (TSI SRT, trains of category B). The Gotthard
            // base tunnel (57 km) has two pairs, 450 m long (AlpTransit); the Loetschberg base tunnel (35 km) one.
            20_000.0, 450.0, 20_000.0,
            0.5, 0.5,   // hours of closure and metres of lining left of a train's fire that is fought at a platform (estimates)
        };

        public static int IndexOf(string key) => Array.IndexOf(Keys, key);

        /// <summary>Sets a number by its ruleset key; false when there is none.</summary>
        public bool Set(string key, double value)
        {
            int i = IndexOf(key);
            if (i < 0 || double.IsNaN(value) || value < 0.0) return false;
            m_Values[i] = value;
            return true;
        }

        public double Get(string key) => m_Values[IndexOf(key)];

        public double TrainFiresPer100MTrainKm => m_Values[0];
        public double TrainMajorShare => Math.Min(1.0, m_Values[1]);
        public double TrainFireHours => m_Values[2];
        public float TrainFireDamage => (float)m_Values[3];
        public float RailMaintenanceFrom => (float)m_Values[4];
        public double RailMaintenanceDaysPerKm => m_Values[5];
        public double BreakdownsPerYear => m_Values[6];
        public double BreakdownHours => m_Values[7];
        public double RenewalDaysPerKm => m_Values[8];
        public double RenewalDaysLeast => m_Values[9];
        public double RenewalDaysMost => m_Values[10];
        public double TubeLeaksPer100KmYear => m_Values[11];
        public float TubeValveSpacing => (float)Math.Max(100.0, m_Values[12]);
        public double TubeRepairHours => m_Values[13];
        public double TubePumpHoursPerKm => m_Values[14];
        public long TubeRepairCents => (long)Math.Round(m_Values[15] * 100.0);
        public double TubePumpKwPerKm => m_Values[16];
        public double HotTrainKm => m_Values[17];
        public double CoolingKwPerKm => m_Values[18];
        public float DragFrom => (float)m_Values[19];
        public double EntranceAlterShare => m_Values[20];
        public double EntranceDays => m_Values[21];
        public double HoodDaysPerMetre => m_Values[22];
        public float RescuePlatformFrom => (float)m_Values[23];
        public float RescuePlatformLength => (float)Math.Max(100.0, m_Values[24]);
        public double RescuePlatformReach => m_Values[25];
        public double RescueFireShare => m_Values[26];
        public double RescueDamageShare => m_Values[27];

        public TunnelRunningRules Clone()
        {
            var copy = new TunnelRunningRules();
            Array.Copy(m_Values, copy.m_Values, m_Values.Length);
            return copy;
        }
    }

    /// <summary>Traffic through a tunnel, from the mean vehicles on it the game counts.</summary>
    public static class TunnelTraffic
    {
        /// <summary>Vehicles or trains a day through each bore, from the vehicle-kilometres a day in all of it.</summary>
        public static double PerBoreADay(double vehicleKmPerDay, double metres, int bores) =>
            metres > 1.0 ? Math.Max(0.0, vehicleKmPerDay) / (metres / 1000.0) / Math.Max(1, bores) : 0.0;

        /// <summary>Whether trains (of any sort) run in it, on track.</summary>
        public static bool Trains(TunnelUse use) => !TunnelUses.IsRoad(use) && use != TunnelUse.FootCycle && use != TunnelUse.Canal;

        /// <summary>
        /// Town railways, whose tunnels join into one network under the city: each stretch between junctions is closed,
        /// maintained and renewed on its own, not the whole network at once.
        /// </summary>
        public static bool ByStretch(TunnelUse use) => use == TunnelUse.Tram || use == TunnelUse.LightRail || use == TunnelUse.Metro || use == TunnelUse.Monorail;
    }

    /// <summary>Getting out of a stopped train or a queue of cars.</summary>
    public static class TunnelEvacuation
    {
        /// <summary>People walk at about 1 m/s in a tunnel, half of that on stairs beside steep track, and need five minutes to be told and get off (estimates).</summary>
        public const double WalkMetresPerSecond = 1.0, StairMetresPerSecond = 0.5, StartMinutes = 5.0;

        /// <summary>Minutes until the last people are out: to the nearest exit, or to the nearest mouth where there is none.</summary>
        public static double Minutes(TunnelUseRules rules, float length)
        {
            double farthest = Math.Max(0f, length) * 0.5;
            if (!rules.StairsAlongside && length >= rules.ExitsFrom && rules.ExitSpacing > 0f) farthest = Math.Min(farthest, rules.ExitSpacing * 0.5);
            return StartMinutes + farthest / (rules.StairsAlongside ? StairMetresPerSecond : WalkMetresPerSecond) / 60.0;
        }
    }

    /// <summary>Fires on trains in tunnels (#1679), rolled as road tunnels' are (<see cref="TunnelFires"/>).</summary>
    public static class TunnelTrainFires
    {
        public static double ExpectedPerDay(TunnelRules rules, double trainKmPerDay) =>
            Math.Max(0.0, trainKmPerDay) * rules.Running.TrainFiresPer100MTrainKm / 1e8;

        public static TunnelFireKind Roll(TunnelRules rules, uint seed, long day, ulong key, double trainKmPerDay)
        {
            double expected = ExpectedPerDay(rules, trainKmPerDay);
            if (expected <= 0.0 || TunnelFires.Uniform(seed, day, key, 0) >= 1.0 - Math.Exp(-expected)) return TunnelFireKind.None;
            return TunnelFires.Uniform(seed, day, key, 2) < rules.Running.TrainMajorShare ? TunnelFireKind.Major : TunnelFireKind.Train;
        }
    }

    /// <summary>A vacuum tube losing its vacuum (#1679): one section between two safety valves is shut, filled, repaired and pumped out again.</summary>
    public static class TubeLeaks
    {
        public static bool Strikes(TunnelRules rules, uint seed, long day, ulong key, double metres)
        {
            double expected = Math.Max(0.0, metres) / 100_000.0 * rules.Running.TubeLeaksPer100KmYear / 365.25;
            return expected > 0.0 && TunnelFires.Uniform(seed, day, key, 3) < 1.0 - Math.Exp(-expected);
        }

        /// <summary>Metres of tube between the two valves that shut round a leak, never more than there is.</summary>
        public static float Section(TunnelRules rules, float tubeLength) => Math.Min(Math.Max(0f, tubeLength), rules.Running.TubeValveSpacing);

        /// <summary>Hours it stays shut: people out by the service bore, the repair, and the pumps.</summary>
        public static double ClosedHours(TunnelRules rules, float tubeLength)
        {
            float section = Section(rules, tubeLength);
            return TunnelEvacuation.Minutes(rules.For(TunnelUse.VacuumTube), section) / 60.0 + rules.Running.TubeRepairHours
                + rules.Running.TubePumpHoursPerKm * section / 1000.0;
        }
    }

    /// <summary>Heat in long, busy railway tunnels, and what cools them (#1679). A simple rule, an estimate.</summary>
    public static class TunnelHeat
    {
        /// <summary>Whether it gets hot without cooling: trains a day through a bore, times its kilometres, past the rules' limit.</summary>
        public static bool NeedsCooling(TunnelRules rules, TunnelUse use, double perBoreADay, double metres) =>
            TunnelTraffic.Trains(use) && use != TunnelUse.VacuumTube && rules.Running.HotTrainKm > 0.0
            && Math.Max(0.0, perBoreADay) * metres / 1000.0 >= rules.Running.HotTrainKm;
    }

    /// <summary>Power a railway tunnel draws beyond its lights and fans, kW as a mean over the day (#1679).</summary>
    public static class TunnelTractionPower
    {
        /// <summary>
        /// Drag area of a train in the open, m²: about 15 for a 400 m train (a drag coefficient near 1.5 on 10 m², all its
        /// length counted), and air's density. In a narrow bore the drag about doubles; ducts between the bores, or a second track
        /// beside, let the air past and leave some 30 % more. Estimates.
        /// </summary>
        public const double DragArea = 15.0, AirDensity = 1.2, WithoutDucts = 1.0, WithDucts = 0.3;

        /// <summary>The extra traction power of the trains in it: the drag's work a trip, times the trips.</summary>
        public static double DragKw(TunnelRules rules, TunnelUse use, double trainKmPerDay, double speedKmh, double metres, bool airGoesRound)
        {
            if (!TunnelTraffic.Trains(use) || use == TunnelUse.VacuumTube || metres < rules.Running.DragFrom) return 0.0;
            double v = Math.Max(0.0, speedKmh) / 3.6;
            double newtons = 0.5 * AirDensity * DragArea * v * v * (airGoesRound ? WithDucts : WithoutDucts);
            return newtons * Math.Max(0.0, trainKmPerDay) * 1000.0 / 86_400.0 / 1000.0;
        }

        /// <summary>The pumps that keep a tube empty.</summary>
        public static double PumpKw(TunnelRules rules, TunnelUse use, double boreMetres) =>
            use == TunnelUse.VacuumTube ? Math.Max(0.0, boreMetres) / 1000.0 * rules.Running.TubePumpKwPerKm : 0.0;

        public static double CoolingKw(TunnelRules rules, TunnelFittings fittings, double metres) =>
            (fittings & TunnelFittings.Cooling) != 0 ? Math.Max(0.0, metres) / 1000.0 * rules.Running.CoolingKwPerKm : 0.0;
    }

    /// <summary>The equipment's renewal and what goes wrong when it is put off (#1679).</summary>
    public static class TunnelRenewal
    {
        public const double DaysPerYear = 365.25;

        /// <summary>Years between reminders once it is due.</summary>
        public const double RemindYears = 5.0;

        /// <summary>The age of equipment, years; 0 when not yet known, or still being renewed (its day then lies ahead).</summary>
        public static double AgeYears(long equipmentDay, long today) => equipmentDay == 0 ? 0.0 : Math.Max(0.0, (today - equipmentDay) / DaysPerYear);

        /// <summary>Days the works take; a quarter longer one bore at a time (as phased road works).</summary>
        public static int Days(TunnelRules rules, double metres, bool oneBoreAtATime)
        {
            TunnelRunningRules r = rules.Running;
            double days = Math.Max(r.RenewalDaysLeast, Math.Min(Math.Max(r.RenewalDaysLeast, r.RenewalDaysMost), metres / 1000.0 * r.RenewalDaysPerKm));
            return Math.Max(1, (int)Math.Ceiling(days * (oneBoreAtATime ? 1.25 : 1.0) - 1e-6));
        }

        /// <summary>Whether to tell the player between two days that the renewal is due: when its life ends, and every <see cref="RemindYears"/> after.</summary>
        public static bool Tell(long equipmentDay, long before, long today, TunnelUseRules rules)
        {
            if (rules.RenewalYears <= 0 || equipmentDay == 0) return false;
            return Past(before) < Past(today);

            int Past(long day)
            {
                double over = (day - equipmentDay) / DaysPerYear - rules.RenewalYears;
                return over < 0.0 ? 0 : 1 + (int)(over / RemindYears);
            }
        }

        /// <summary>Whether worn-out equipment fails on a day: more often each year it is overdue, at most ten years' worth.</summary>
        public static bool BreaksDown(TunnelRules rules, TunnelUse use, uint seed, long day, ulong key, double age)
        {
            int life = rules.For(use).RenewalYears;
            double overdue = life > 0 ? Math.Min(10.0, age - life) : 0.0;
            if (overdue <= 0.0) return false;
            double expected = overdue * rules.Running.BreakdownsPerYear / DaysPerYear;
            return TunnelFires.Uniform(seed, day, key, 4) < 1.0 - Math.Exp(-expected);
        }
    }

    /// <summary>How railways and the other uses without cars are maintained: mostly at night, so fewer closed days than a road tunnel (#1679).</summary>
    public static class TunnelTrackMaintenance
    {
        public static bool Needs(TunnelRules rules, float length) => rules.MaintenanceIntervalDays > 0 && length >= rules.Running.RailMaintenanceFrom;

        public static int ClosureDays(TunnelRules rules, float length) =>
            Math.Max(1, (int)Math.Ceiling(Math.Max(0.0, length) / 1000.0 * rules.Running.RailMaintenanceDaysPerKm - 1e-4));
    }
}
