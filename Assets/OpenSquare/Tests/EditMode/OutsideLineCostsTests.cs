using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a year of a line costs with each vehicle, as the lines panel, the console and the line wizard show it: the
    /// same as the accounts book (#1698), and for a line that leaves the map the run beyond it, the rest at the far town
    /// and the tickets its riders pay (#1650).
    /// </summary>
    public class OutsideLineCostsTests
    {
        static readonly TransitMode[] Modes = { TransitMode.Coach, TransitMode.CommuterRail, TransitMode.HeavyRail, TransitMode.HighSpeedRail };

        // Home, a stop, the map edge and the stop again: the third leg leaves the map.
        const int OutsideIndex = 2;
        static readonly float[] LegMetres = { 1_500f, 2_500f, 2_500f, 1_500f };

        /// <summary>The legs' seconds as a line just built has them (BusService): the run, the planned stop, and the time away on the leg from the edge (<paramref name="outsideKm"/> 0: it stays on the map).</summary>
        static float[] LegSeconds(TransitVehicleType type, int outsideKm)
        {
            var seconds = new float[LegMetres.Length];
            for (int i = 0; i < seconds.Length; i++)
            {
                seconds[i] = LegMetres[i] / 10f + DwellModel.PlannedSeconds(type) + (outsideKm > 0 && i == OutsideIndex ? OutsideLinks.OutsideSeconds(type.Mode, outsideKm) : 0);
            }

            return seconds;
        }

        static LineGeometry Geometry(TransitVehicleType type, int outsideKm) =>
            LineGeometry.FromLegs(type.Mode, LegMetres, LegSeconds(type, outsideKm), DwellModel.PlannedSeconds(type), 2, 0, OutsideIndex, outsideKm);

        static double Sum(float[] values)
        {
            double sum = 0;
            foreach (float v in values) sum += v;
            return sum;
        }

        /// <summary>A year of a line's operating costs, leg by leg as BusService.Account books them, over every departure of its timetable; <paramref name="outsideKm"/> 0 for a line that stays on the map.</summary>
        static long BookedYear(TransitVehicleType type, float[] legSeconds, int outsideKm, Timetable timetable, int fleet, out double vehicleKm)
        {
            var year = new LineMonth { Fleet = fleet * 12 };
            double departures = 0;
            for (int d = 0; d < 3; d++) departures += (double)timetable.DepartureMinutes((ServiceDay)d).Count * FleetEstimate.DaysPerYear[d];
            Assert.That(departures, Is.GreaterThan(0));
            for (int i = 0; i < LegMetres.Length; i++)
            {
                bool leavesHere = outsideKm > 0 && i == OutsideIndex;
                year.VehicleKm += departures * OutsideLinks.LegMetres(LegMetres[i], leavesHere, leavesHere ? OutsideLinks.OutsideMetres(type.Mode, outsideKm) : 0f) / 1000.0;
                year.VehicleHours += departures * legSeconds[i] / 3600.0;
            }

            vehicleKm = year.VehicleKm;
            return TransitAccounting.Settle(TransitRules.Default().Operator(TransitOperator.MunicipalId), type, year).OperatingCostCents;
        }

        [Test]
        public void ALineThatLeavesTheMapCostsAYearWhatItsAccountsBook([ValueSource(nameof(Modes))] TransitMode mode)
        {
            TransitVehicleType type = TransitVehicleCatalog.DefaultFor(mode);
            int away = OutsideLinks.DefaultDistanceKm(mode);
            Timetable timetable = LineKinds.DefaultTimetable(mode);
            FleetEstimate e = FleetEstimate.For(type, Geometry(type, away), timetable);
            long booked = BookedYear(type, LegSeconds(type, away), away, timetable, e.Fleet, out double vehicleKm);
            Assert.That(e.YearlyCents, Is.EqualTo(booked).Within(400), "to the cent of each day's rounding");
            Assert.That(e.YearlyCo2Tonnes, Is.EqualTo(vehicleKm * type.Co2GramsPerKm / 1_000_000.0).Within(1e-2));
        }

        /// <summary>The accounts book no hours for the rests at the termini, so the cards leave them out too (#1698); the vehicles they take still count.</summary>
        [Test]
        public void ALineInTownCostsAYearWhatItsAccountsBook([Values("bus.city", "tram.lowfloor", "metro.4car", "commuter.emu4", "intercity.loco")] string id)
        {
            TransitVehicleType type = TransitVehicleCatalog.Type(id);
            float dwell = DwellModel.PlannedSeconds(type);
            float[] seconds = LegSeconds(type, 0);
            // One terminus has no loop: a train hauled by a locomotive rests longer there, which costs no hours either.
            LineGeometry g = LineGeometry.FromLegs(type.Mode, LegMetres, seconds, dwell, 2, 1);
            Timetable timetable = Timetable.UrbanDefault();
            FleetEstimate e = FleetEstimate.For(type, g, timetable);
            Assert.That(e.YearlyCents, Is.EqualTo(BookedYear(type, seconds, 0, timetable, e.Fleet, out _)).Within(400), "to the cent of each day's rounding");

            var plan = new ServicePlan(type.Mode, (float)Sum(seconds), 2, RunRound.OverRound(type, 2, 1), stopSeconds: dwell);
            Assert.That(plan.CycleSeconds, Is.GreaterThan(plan.RunningSeconds));
            Assert.That(e.CycleSeconds, Is.EqualTo(plan.CycleSeconds).Within(0.1), "the rests are part of the round");
            Assert.That(e.PeakVehicles, Is.EqualTo(plan.VehiclesFor(timetable.PeakHeadwaySeconds)), "and take vehicles");
        }

        [Test]
        public void TheRunBeyondTheMapCountsInTheRoundAndTheRestThereIsNotDriving()
        {
            TransitVehicleType coach = TransitVehicleCatalog.DefaultFor(TransitMode.Coach);
            LineGeometry g = Geometry(coach, 60);
            Assert.That(g.RoundKm, Is.EqualTo(128.0).Within(1e-3));
            Assert.That(g.OnMapKm, Is.EqualTo(8.0).Within(1e-3));
            Assert.That(g.FarRestSeconds, Is.EqualTo(20 * 60));
            Assert.That(g.DrivingSeconds, Is.EqualTo(800 + 96 * 60).Within(1e-2), "8 km in town, 120 beyond at 75 km/h");
        }

        [Test]
        public void TheVehiclesNeededAreForTheWholeRound([ValueSource(nameof(Modes))] TransitMode mode)
        {
            TransitVehicleType type = TransitVehicleCatalog.DefaultFor(mode);
            int away = OutsideLinks.DefaultDistanceKm(mode);
            Timetable timetable = LineKinds.DefaultTimetable(mode);
            FleetEstimate e = FleetEstimate.For(type, Geometry(type, away), timetable);

            // The service's own plan: every leg with the time away, and no running round at the far town.
            var plan = new ServicePlan(mode, (float)Sum(LegSeconds(type, away)), 2, RunRound.AtTerminus(type, hasLoop: true), leavesMap: true, stopSeconds: DwellModel.PlannedSeconds(type));
            Assert.That(e.CycleSeconds, Is.EqualTo(plan.CycleSeconds).Within(0.1));
            Assert.That(e.PeakVehicles, Is.EqualTo(plan.VehiclesFor(timetable.PeakHeadwaySeconds)));
        }

        /// <summary>The vehicles rest at the far town in the time away: a layover at the map edge on top would count that rest twice (#1698).</summary>
        [Test]
        public void TheRestAtTheFarTownCountsOnceInTheRound([ValueSource(nameof(Modes))] TransitMode mode)
        {
            TransitVehicleType type = TransitVehicleCatalog.DefaultFor(mode);
            int away = OutsideLinks.DefaultDistanceKm(mode);
            var line = new TransitLine { Id = 1, Mode = mode };
            line.Outbound.AddRange(new long[] { 10, 11 });
            CoachLinks.LeaveFrom(line, CoachLinks.EdgeKey(1));
            float[] seconds = LegSeconds(type, away);

            ServicePlan plan = ServicePlan.Of(line, seconds, 0f);
            Assert.That(plan.LayoverSeconds, Is.EqualTo(new ServicePlan(mode, (float)Sum(seconds), 2).LayoverSeconds), "the rest in town is as long as it was");
            Assert.That(plan.CycleSeconds, Is.EqualTo(Sum(seconds) + plan.LayoverSeconds).Within(0.1), "the legs, the time away in them, and the rest in town");

            // A round of just that length is run by one vehicle; the layover counted twice asked for a second.
            int headway = (int)Math.Ceiling(plan.CycleSeconds);
            Assert.That(plan.VehiclesFor(headway), Is.EqualTo(1));
            Assert.That(plan.HeadwayWith(1, 60), Is.EqualTo(headway));
            FleetEstimate e = FleetEstimate.For(type, Geometry(type, away), Timetable.Every(headway + RunRound.AtTerminus(type, hasLoop: true) + 1));
            Assert.That(e.PeakVehicles, Is.EqualTo(1), "and on its card");
        }

        [Test]
        public void AChargeHasToLastTheRunBeyondTheMapToo()
        {
            var battery = new TransitVehicleType { Id = "test.coach", Mode = TransitMode.Coach, Energy = EnergySource.Battery, RangeKm = 300, Capacity = 50, ComfortCapacity = 50 };
            Timetable timetable = Timetable.Every(3_600);
            int departures = timetable.DepartureMinutes(ServiceDay.Weekday).Count;
            FleetEstimate e = FleetEstimate.For(battery, Geometry(battery, 60), timetable);
            Assert.That(e.WeekdayVehicleKm, Is.EqualTo(departures * 128.0).Within(0.1));
            Assert.That(e.RangeVehicles, Is.EqualTo((int)Math.Ceiling(departures * 128.0 / (300 * FleetEstimate.UsableRangeShare))));
        }

        [Test]
        public void ALineNotYetRunningCountsTheTripTheSame()
        {
            TransitVehicleType coach = TransitVehicleCatalog.DefaultFor(TransitMode.Coach);
            LineGeometry built = Geometry(coach, 60);
            LineGeometry planned = LineGeometry.FromStraightLine(TransitMode.Coach, 8_000, 4, 2, 10, detour: 1, outsideKm: 60);
            Assert.That(planned.RoundKm, Is.EqualTo(built.RoundKm).Within(1e-3));
            Assert.That(planned.DrivingSeconds, Is.EqualTo(built.DrivingSeconds).Within(1e-2));
            Assert.That(planned.FarRestSeconds, Is.EqualTo(built.FarRestSeconds));
            Assert.That(planned.OutsideKm, Is.EqualTo(built.OutsideKm));
        }

        [Test]
        public void ALineThatStaysOnTheMapCostsWhatItDid()
        {
            TransitVehicleType coach = TransitVehicleCatalog.DefaultFor(TransitMode.Coach);
            float dwell = DwellModel.PlannedSeconds(coach);
            LineGeometry g = LineGeometry.FromLegs(TransitMode.Coach, LegMetres, new[] { 150f + dwell, 250f + dwell, 250f + dwell, 150f + dwell }, dwell, 2, 0, -1, 0);
            Assert.That(g.LeavesMap, Is.False);
            Assert.That(g.RoundKm, Is.EqualTo(8.0));
            Assert.That(g.OnMapKm, Is.EqualTo(g.RoundKm));
            Assert.That(g.FarRestSeconds, Is.Zero);
            Assert.That(g.DrivingSeconds, Is.EqualTo(800).Within(1e-3));

            Timetable timetable = Timetable.UrbanDefault();
            FleetEstimate e = FleetEstimate.For(coach, g, timetable);
            var plan = new ServicePlan(TransitMode.Coach, 800f + 4 * dwell, 2, 0, stopSeconds: dwell);
            int departures = timetable.DepartureMinutes(ServiceDay.Weekday).Count;
            Assert.That(e.CycleSeconds, Is.EqualTo(plan.CycleSeconds).Within(1e-2));
            Assert.That(e.WeekdayVehicleHours, Is.EqualTo(departures * plan.RunningSeconds / 3600.0).Within(1e-3), "driving and stops: the rests at the termini are not paid (#1698)");
            Assert.That(e.YearlyOutsideRiders, Is.Zero);
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 200), Is.EqualTo(((e.YearlyCents + Days - 1) / Days + 199) / 200));
        }

        static long Days
        {
            get
            {
                long days = 0;
                foreach (int d in FleetEstimate.DaysPerYear) days += d;
                return days;
            }
        }

        [Test]
        public void RidersBeyondTheMapPayTheirTicketAndThoseInTownTheRest()
        {
            // 100 a day from beyond the map at €10; the day costs €1 500: the other €500 is 250 riders in town at €2.
            var e = new FleetEstimate { YearlyRunningCents = 150_000 * Days, YearlyOutsideRiders = 100 * Days, OutsideFareCents = 1_000 };
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 200), Is.EqualTo(100 + 250));

            e.YearlyRunningCents = 60_000 * Days;
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 200), Is.EqualTo(60), "those from beyond it cover it alone");
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 0), Is.EqualTo(60), "with free travel in town too: they still pay");

            e.YearlyRunningCents = 150_000 * Days;
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 0), Is.EqualTo(-1), "no number of riders in town pays the rest");
        }

        [Test]
        public void TheRidersFromBeyondTheMapAreThoseItsVehiclesCarry()
        {
            TransitVehicleType coach = TransitVehicleCatalog.DefaultFor(TransitMode.Coach);
            Timetable timetable = Timetable.Every(3_600);
            FleetEstimate e = FleetEstimate.For(coach, Geometry(coach, 60), timetable);
            long expected = 0;
            for (int d = 0; d < 3; d++)
            {
                foreach (int minute in timetable.DepartureMinutes((ServiceDay)d))
                {
                    expected += FleetEstimate.DaysPerYear[d] * (OutsideLinks.Passengers(TransitMode.Coach, coach.Capacity, minute / 60, true)
                                                                + OutsideLinks.Passengers(TransitMode.Coach, coach.Capacity, minute / 60, false));
                }
            }

            Assert.That(expected, Is.GreaterThan(0));
            Assert.That(e.YearlyOutsideRiders, Is.EqualTo(expected));
            Assert.That(e.OutsideFareCents, Is.EqualTo(OutsideLinks.FareCents(TransitMode.Coach, 60)));
        }

        /// <summary>The line wizard and the lines panel's card, for the same line, with fares by distance as with one price.</summary>
        [Test]
        public void TheWizardAndTheVehicleCardsNeedTheSameRiders([Values(FareKind.Flat, FareKind.Distance, FareKind.Free)] FareKind kind)
        {
            var fares = new FareRules { Kind = kind, SingleCents = 180, PerKmCents = 25 };
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            Timetable timetable = Timetable.UrbanDefault();
            const double metres = 12_000;
            WizardFigures wizard = WizardFigures.Of(bus, metres, 1_500, 20, timetable, 100, 0, 0, 0, fares.TypicalSingle(metres));

            var line = new LineGeometry { Mode = TransitMode.Bus, RoundKm = metres / 1000.0, DrivingSeconds = 1_500, Calls = 20, Termini = 2 };
            long ticket = fares.TypicalSingle(line.OnMapKm * 1000.0);

            Assert.That(ticket, Is.EqualTo(kind == FareKind.Free ? 0 : kind == FareKind.Distance ? 180 + 2 * 25 : 180));
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(FleetEstimate.For(bus, line, timetable), ticket), Is.EqualTo(wizard.BreakEvenRiders));
        }
    }
}
