using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A line as the fleet planner sees it: how long one round is, how long
    /// vehicles spend driving it, and how many stops they call at. The same
    /// for every vehicle; what a vehicle changes is the dwell at each stop.
    /// </summary>
    public struct LineGeometry
    {
        public TransitMode Mode;

        /// <summary>Length of one round, km, the run beyond the map included (<see cref="OutsideLinks.LegMetres"/>, as the accounts have it).</summary>
        public double RoundKm;

        /// <summary>Seconds of driving over one round, beyond the map too, without stopping or the rest at the far town (<see cref="FarRestSeconds"/>).</summary>
        public double DrivingSeconds;

        /// <summary>How far beyond the map the line's far town is, km (<see cref="OutsideLinks"/>); 0 for a line that stays on it.</summary>
        public int OutsideKm;

        /// <summary>The same at the near end of a line with both ends beyond the map (#1414, <see cref="ThroughLines"/>); 0 for every other line.</summary>
        public int NearKm;

        /// <summary>Whether such a line calls at a stop on the map.</summary>
        public readonly bool CallsOnMap => Calls > 2;

        /// <summary>Seconds a vehicle rests at the far town (at both, on a line with both ends beyond the map): part of the round, and paid, but not driving (#1650).</summary>
        public double FarRestSeconds;

        public readonly bool LeavesMap => OutsideKm > 0;

        /// <summary>Length of one round on the map only, km: what riders in town may ride.</summary>
        public readonly double OnMapKm => LeavesMap
            ? Math.Max(0, RoundKm - (OutsideLinks.OutsideMetres(Mode, OutsideKm) + ThroughLines.NearMetres(Mode, NearKm)) / 1000.0) : RoundKm;

        /// <summary>Stops called at over one round, and termini where vehicles rest.</summary>
        public int Calls;
        public int Termini;

        /// <summary>Termini with no run-round track, where a hauled train waits longer (<see cref="RunRound"/>); 0 when not known.</summary>
        public int TerminiWithoutLoop;

        /// <summary>The line's fare check (#1556): each vehicle's planned stops are as long as it makes them; unset for an old save's line.</summary>
        public LineFareCheck Fare;

        /// <summary>
        /// From a line's legs as a running service knows them: metres and
        /// expected seconds (dwell included) of each, and the dwell it planned
        /// per stop. The leg <paramref name="outsideIndex"/> (-1: none) leaves the
        /// map for a town <paramref name="outsideKm"/> beyond it: its metres are
        /// those on the map, its seconds have the time away in them. With <paramref name="nearKm"/> above 0 the first leg
        /// comes from a town that far beyond the near end, likewise (#1414).
        /// </summary>
        public static LineGeometry FromLegs(TransitMode mode, IReadOnlyList<float> legMetres, IReadOnlyList<float> legSeconds, float plannedDwell, int termini, int terminiWithoutLoop = 0,
            int outsideIndex = -1, int outsideKm = 0, int nearKm = 0)
        {
            bool leaves = outsideKm > 0 && outsideIndex >= 0 && outsideIndex < legMetres.Count;
            bool through = leaves && nearKm > 0 && outsideIndex > 0;
            float outsideMetres = leaves ? OutsideLinks.OutsideMetres(mode, outsideKm) : 0f, nearMetres = through ? ThroughLines.NearMetres(mode, nearKm) : 0f;
            double metres = 0, seconds = 0, farRest = 0;
            for (int i = 0; i < legMetres.Count; i++)
            {
                bool nearHere = through && i == 0, leavesHere = nearHere || (leaves && i == outsideIndex);
                metres += OutsideLinks.LegMetres(legMetres[i], leavesHere, nearHere ? nearMetres : outsideMetres);
                double driving = Math.Max(0, legSeconds[i] - plannedDwell);
                if (leavesHere)
                {
                    double rest = Math.Min(driving, OutsideLinks.FarLayoverSeconds(mode));
                    farRest += rest;
                    driving -= rest;
                }

                seconds += driving;
            }

            return new LineGeometry
            {
                Mode = mode, RoundKm = metres / 1000.0, DrivingSeconds = seconds, Calls = legMetres.Count, Termini = Math.Max(1, termini),
                TerminiWithoutLoop = Math.Max(0, terminiWithoutLoop), OutsideKm = leaves ? OutsideLinks.ClampKm(mode, outsideKm) : 0, FarRestSeconds = farRest,
                NearKm = through ? OutsideLinks.ClampKm(mode, nearKm) : 0,
            };
        }

        /// <summary>
        /// From straight-line stop spacing (before any vehicle has run it): streets a quarter longer, at <paramref name="metresPerSecond"/>;
        /// with <paramref name="outsideKm"/> above 0, the trip to a town that far beyond the map and back too, and with
        /// <paramref name="nearKm"/> the one to a town beyond its other end (#1414).
        /// </summary>
        public static LineGeometry FromStraightLine(TransitMode mode, double roundMetres, int calls, int termini, double metresPerSecond, double detour = 1.25, int outsideKm = 0, int nearKm = 0)
        {
            double metres = roundMetres * detour;
            var line = new LineGeometry { Mode = mode, RoundKm = metres / 1000.0, DrivingSeconds = metres / Math.Max(0.1, metresPerSecond), Calls = calls, Termini = Math.Max(1, termini) };
            if (outsideKm > 0)
            {
                line.OutsideKm = OutsideLinks.ClampKm(mode, outsideKm);
                line.RoundKm = OutsideLinks.LegMetres((float)metres, true, OutsideLinks.OutsideMetres(mode, outsideKm)) / 1000.0;
                line.FarRestSeconds = OutsideLinks.FarLayoverSeconds(mode);
                line.DrivingSeconds += OutsideLinks.OutsideSeconds(mode, outsideKm) - line.FarRestSeconds;
                if (nearKm > 0)
                {
                    line.NearKm = OutsideLinks.ClampKm(mode, nearKm);
                    line.RoundKm += ThroughLines.NearMetres(mode, nearKm) / 1000.0;
                    line.DrivingSeconds += OutsideLinks.OutsideSeconds(mode, nearKm) - OutsideLinks.FarLayoverSeconds(mode);
                    line.FarRestSeconds += OutsideLinks.FarLayoverSeconds(mode);
                }
            }

            return line;
        }
    }

    /// <summary>
    /// What running a line with one vehicle type takes and costs on its
    /// timetable: the fleet, the places it offers, the kilometres and hours,
    /// money and CO₂. The lines panel shows one per vehicle the line could
    /// choose, so a player sees what changing the vehicle means before doing it.
    /// </summary>
    public sealed class FleetEstimate
    {
        public TransitVehicleType Type;

        /// <summary>Seconds of one round with stops and rests.</summary>
        public double CycleSeconds;

        /// <summary>Vehicles in service at the busiest headway.</summary>
        public int PeakVehicles;

        /// <summary>Vehicles needed so none runs out of charge or fuel in a weekday, at <see cref="UsableRangeShare"/> of its range (0 when not limited).</summary>
        public int RangeVehicles;

        /// <summary>In service at once (the larger of the two), and with spares.</summary>
        public int Vehicles;
        public int Fleet;

        /// <summary>Comfortable places an hour past a stop in one direction at the busiest headway.</summary>
        public int PeakPlacesPerHour;

        /// <summary>A weekday's departures, vehicle-km and vehicle-hours (those its crew is paid for: without the rests at the termini, as the accounts book them, #1698).</summary>
        public int WeekdayDepartures;
        public double WeekdayVehicleKm;
        public double WeekdayVehicleHours;

        /// <summary>Running costs over a weekday (energy, maintenance, crew), cents.</summary>
        public long WeekdayRunningCents;

        /// <summary>Over a year: running costs on every kind of day, plus the fleet's fixed costs, cents.</summary>
        public long YearlyRunningCents;
        public long YearlyFixedCents;
        public long YearlyCents => YearlyRunningCents + YearlyFixedCents;

        /// <summary>What buying the fleet new costs, cents.</summary>
        public long FleetPurchaseCents;

        /// <summary>Exhaust CO₂ over a year, tonnes.</summary>
        public double YearlyCo2Tonnes;

        /// <summary>
        /// A line that leaves the map: the passengers to and from beyond it over a year (<see cref="OutsideLinks.Passengers"/>,
        /// by the hour each vehicle sets off) and the ticket each pays (<see cref="OutsideLinks.FareCents"/>); 0 for others,
        /// and for a car shuttle, which takes nobody on foot.
        /// </summary>
        public long YearlyOutsideRiders;
        public long OutsideFareCents;

        /// <summary>Cost per place-km offered over the year, cents (what a seat or standing place costs to run a kilometre).</summary>
        public double CentsPerPlaceKm;

        /// <summary>Share of a full charge or tank a vehicle may use in a day, leaving a reserve.</summary>
        public const double UsableRangeShare = 0.85;

        /// <summary>
        /// Days of each kind in a year (weekdays, Saturdays, and Sundays with
        /// the public holidays), from the holidays in force
        /// (<c>PublicHolidayCalendar.ServiceDaysPerYear</c>, issue #829).
        /// </summary>
        public static int[] DaysPerYear => Core.People.PublicHolidayCalendar.Current.ServiceDaysPerYear();

        public static FleetEstimate For(TransitVehicleType type, in LineGeometry line, Timetable timetable)
        {
            float dwell = DwellModel.PlannedSeconds(type, new StopBoarding(false, false, fareCheck: FareChecks.At(line.Fare, StopFareEquipment.Unknown))); // by the line's fare check (#1556)
            // A hauled train's locomotive runs round its coaches at the termini: more trains for the same headway.
            // Not at the far town, whose own loop is in the time away.
            int runRound = line.NearKm > 0 ? 0 : line.LeavesMap ? RunRound.AtTerminus(type, line.TerminiWithoutLoop == 0) : RunRound.OverRound(type, line.Termini, line.TerminiWithoutLoop);
            // The whole round, the rest at the far town too, as the service plans it (BusService.Line.Plan): what the headway takes in vehicles.
            var plan = new ServicePlan(line.Mode, (float)(line.DrivingSeconds + line.FarRestSeconds + line.Calls * dwell), line.Termini, runRound, line.LeavesMap, dwell, bothEnds: line.NearKm > 0);
            var e = new FleetEstimate { Type = type, CycleSeconds = plan.CycleSeconds };
            // The crew's hours are those the accounts book (BusService.Account): driving, stops and the time away beyond the map,
            // not the rests and running round at the termini, which only take more vehicles (#1698).
            double crewSeconds = plan.RunningSeconds;
            bool outsideRiders = line.LeavesMap && ShuttleTrain.Of(Core.Assets.AssetCatalog.Current, type) == null;
            if (outsideRiders)
            {
                e.OutsideFareCents = line.NearKm > 0 ? ThroughLines.AverageFareCents(line.Mode, line.NearKm, line.OutsideKm, line.CallsOnMap) : OutsideLinks.FareCents(line.Mode, line.OutsideKm);
            }

            int peak = timetable.PeakHeadwaySeconds;
            e.PeakVehicles = plan.VehiclesFor(peak);
            e.PeakPlacesPerHour = peak > 0 ? (int)(3600L * type.ComfortCapacity / peak) : 0;

            int[] daysPerYear = DaysPerYear;
            long yearlyRunning = 0;
            double yearlyKm = 0, placeKm = 0;
            for (int d = 0; d < 3; d++)
            {
                List<int> minutes = timetable.DepartureMinutes((ServiceDay)d);
                int departures = minutes.Count;
                double km = departures * line.RoundKm;
                double hours = departures * crewSeconds / 3600.0;
                long running = (long)Math.Round(type.CostPerKmCents * km + type.HourCostCents * hours);
                if (d == 0)
                {
                    e.WeekdayDepartures = departures;
                    e.WeekdayVehicleKm = km;
                    e.WeekdayVehicleHours = hours;
                    e.WeekdayRunningCents = running;
                }

                yearlyRunning += running * daysPerYear[d];
                yearlyKm += km * daysPerYear[d];
                placeKm += km * type.Capacity * daysPerYear[d];
                if (!outsideRiders) continue;
                foreach (int minute in minutes)
                {
                    int hour = minute / 60;
                    if (line.NearKm > 0)
                    {
                        e.YearlyOutsideRiders += (long)daysPerYear[d] * ThroughLines.RidersARound(line.Mode, type.Capacity, hour, line.CallsOnMap);
                        continue;
                    }

                    e.YearlyOutsideRiders += (long)daysPerYear[d]
                        * (OutsideLinks.Passengers(line.Mode, type.Capacity, hour, intoTown: false) + OutsideLinks.Passengers(line.Mode, type.Capacity, hour, intoTown: true));
                }
            }

            if (type.RangeLimited && e.WeekdayVehicleKm > 0)
            {
                e.RangeVehicles = (int)Math.Ceiling(e.WeekdayVehicleKm / (type.RangeKm * UsableRangeShare) - 1e-6);
            }

            e.Vehicles = Math.Max(e.PeakVehicles, e.RangeVehicles);
            e.Fleet = e.Vehicles + ServicePlan.Spares(e.Vehicles);
            e.YearlyRunningCents = yearlyRunning;
            e.YearlyFixedCents = type.CostPerYearCents * e.Fleet;
            e.FleetPurchaseCents = type.PurchaseCents * e.Fleet;
            e.YearlyCo2Tonnes = yearlyKm * type.Co2GramsPerKm / 1_000_000.0;
            e.CentsPerPlaceKm = placeKm > 0 ? e.YearlyCents / placeKm : 0;
            return e;
        }

        /// <summary>One estimate for each vehicle a line of the mode may choose, in catalog order.</summary>
        public static List<FleetEstimate> Compare(in LineGeometry line, Timetable timetable) => Compare(line, timetable, TransitVehicleCatalog.ChoicesFor(line.Mode));

        /// <summary>One estimate for each of <paramref name="types"/>, in order (a bus depot's line may also run trolleybuses or coaches).</summary>
        public static List<FleetEstimate> Compare(in LineGeometry line, Timetable timetable, IEnumerable<TransitVehicleType> types)
        {
            var list = new List<FleetEstimate>();
            foreach (TransitVehicleType t in types)
            {
                list.Add(For(t, line, timetable));
            }

            return list;
        }
    }

    /// <summary>How a line did over a day, for the lines panel.</summary>
    public struct LineDayReport
    {
        /// <summary>Simulated riders who got on, and those a full vehicle left behind; <see cref="Riders"/> and <see cref="RidersLeftBehind"/> are the real ones.</summary>
        public int Boardings;
        public int LeftBehind;

        /// <summary>Real trips each simulated rider stands for (<see cref="TransitStatsBook.TripsPerRider"/>); 0 counts as 1.</summary>
        public int TripsPerRider;

        /// <summary>The day's riders, and those left behind, as real trips: what a player is shown, and what fares and costs are for.</summary>
        public long Riders => (long)Boardings * Math.Max(1, TripsPerRider);
        public long RidersLeftBehind => (long)LeftBehind * Math.Max(1, TripsPerRider);

        /// <summary>Riders turned away by a full platform (#1533).</summary>
        public long TurnedAway;

        /// <summary>Passenger-km over place-km, basis points.</summary>
        public int LoadFactorBp;

        public double AverageWaitSeconds;
        public int PeakHour;

        public long FaresCents;

        /// <summary>What the day cost the operator: running plus a day's share of the fleet's fixed costs, cents.</summary>
        public long CostCents;

        /// <summary>Fares over costs, basis points (10 000 pays its way); 0 with no costs.</summary>
        public int CostRecoveryBp => CostCents <= 0 ? 0 : (int)Math.Min(int.MaxValue, FaresCents * 10_000 / CostCents);

        /// <summary>
        /// Real riders a day would take for fares to cover the day's costs, at the average fare this
        /// day brought in (issue #725): the day's <see cref="Riders"/> scaled by costs over fares.
        /// <paramref name="fallbackFareCents"/> is the fare to use before anyone has paid (a quiet
        /// day); -1 when there is no fare to go by (free travel, or nobody rode and no fallback).
        /// Fares and costs are for real trips, so both ways answer in them: compare with
        /// <see cref="Riders"/>, never <see cref="Boardings"/>, and do not scale again (#1627).
        /// </summary>
        public long BreakEvenBoardings(long fallbackFareCents = 0)
        {
            if (CostCents <= 0)
            {
                return 0;
            }

            if (HasAverageFare)
            {
                // Rounded up: one rider fewer would still leave the day short.
                return (CostCents * Riders + FaresCents - 1) / FaresCents;
            }

            return fallbackFareCents > 0 ? (CostCents + fallbackFareCents - 1) / fallbackFareCents : -1;
        }

        /// <summary>Whether the day had riders and fares, so <see cref="BreakEvenBoardings"/> goes by their average fare and not the fallback.</summary>
        public bool HasAverageFare => Boardings > 0 && FaresCents > 0;

        /// <summary>
        /// Whether the day had fewer riders than <see cref="BreakEvenBoardings"/> asks for, both in real trips; false when
        /// there is no fare to go by, and when fares cover the costs already (few ride as simulated riders, and the cars
        /// on a car shuttle never do, so fares can come in before any rider is counted).
        /// </summary>
        public bool ShortOfBreakEven(long fallbackFareCents = 0) => FaresCents < CostCents && Riders < BreakEvenBoardings(fallbackFareCents);

        /// <summary>
        /// The same for a plan: real riders a weekday must bring, at <paramref name="averageFareCents"/> each, to
        /// cover a weekday's share of the year's costs (running and fixed, over the days of a year); -1
        /// when the fare is nothing. On a line that leaves the map those to and from beyond it come first, as
        /// many as its vehicles carry and at their own ticket (<see cref="FleetEstimate.OutsideFareCents"/>); riders in
        /// town, at <paramref name="averageFareCents"/>, pay the rest. That fare is
        /// <see cref="FareRules.TypicalSingle"/> in the lines panel and the line wizard alike.
        /// </summary>
        public static long BreakEvenRidersPerWeekday(FleetEstimate estimate, long averageFareCents)
        {
            if (estimate == null || (averageFareCents <= 0 && estimate.OutsideFareCents <= 0))
            {
                return -1;
            }

            long days = 0;
            foreach (int d in FleetEstimate.DaysPerYear)
            {
                days += d;
            }

            long perDay = days > 0 ? (estimate.YearlyCents + days - 1) / days : estimate.WeekdayRunningCents;
            long outside = estimate.OutsideFareCents > 0 && days > 0 ? estimate.YearlyOutsideRiders / days : 0;
            long left = perDay - outside * estimate.OutsideFareCents;
            if (outside > 0 && left <= 0)
            {
                return (perDay + estimate.OutsideFareCents - 1) / estimate.OutsideFareCents;
            }

            return averageFareCents > 0 ? outside + (left + averageFareCents - 1) / averageFareCents : -1;
        }

        /// <summary>The report of <paramref name="day"/>, whose riders each stand for <paramref name="tripsPerRider"/> real trips (<see cref="TransitStatsBook.TripsPerRider"/>).</summary>
        public static LineDayReport Of(LineDayStats day, TransitVehicleType type, int fleet, int tripsPerRider)
        {
            var r = new LineDayReport { TripsPerRider = tripsPerRider };
            if (day == null)
            {
                return r;
            }

            r.Boardings = day.TotalBoardings;
            r.LeftBehind = day.TotalDenied;
            r.TurnedAway = day.TurnedAway;
            r.LoadFactorBp = day.LoadFactorBp;
            r.AverageWaitSeconds = day.AverageWaitSeconds;
            r.PeakHour = day.PeakHour;
            r.FaresCents = day.FaresCents;
            if (type != null)
            {
                r.CostCents = (long)Math.Round(type.CostPerKmCents * day.VehicleKm + type.HourCostCents * day.VehicleHours)
                    + type.CostPerYearCents * fleet / 365;
            }

            return r;
        }
    }
}
